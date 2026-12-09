// MIT License - Ported from battery-hub/battery-hub hidpp.js
using PecoBatteryDaemon.Native;

namespace PecoBatteryDaemon.Drivers;

public sealed class LogitechHidppDriver : IHidBatteryDriver
{
    public string DriverId => "hidpp";
    private const int LogitechVid = 0x046d;
    private const byte LongReport = 0x11;
    private const int LongLength = 20;
    private const byte SoftwareId = 0x0b;
    private const byte RootIndex = 0x00;
    private const byte ErrorIndex = 0xff;
    private const byte OldErrorIndex = 0x8f;
    private const byte DirectDevice = 0xff;

    private const ushort UnifiedBattery = 0x1004;
    private const ushort BatteryStatus = 0x1000;
    private const ushort BatteryVoltage = 0x1001;

    private static readonly (int Mv, int Pct)[] CellCurve =
    {
        (4190, 100), (4060, 90), (3980, 80), (3920, 70), (3870, 60),
        (3830, 50), (3790, 40), (3760, 30), (3730, 20), (3690, 10), (3500, 0)
    };

    public bool Matches(HidLogicalDevice device) =>
        device.VendorId == LogitechVid && FindChannel(device) != null;

    private static HidChannelInfo? FindChannel(HidLogicalDevice device) =>
        device.Channels.FirstOrDefault(c => c.UsagePage == 0xff00 && c.Usage == 0x02)
        ?? device.Channels.FirstOrDefault(c => c.UsagePage == 0xff43 && c.Usage == 0x0202)
        ?? device.Channels.FirstOrDefault(c => c.UsagePage == 0xff43 && c.Usage == 0x0302);

    public async Task<HidDriverOutcome> ReadBatteryAsync(HidLogicalDevice device, CancellationToken ct)
    {
        var ch = FindChannel(device);
        var name = string.IsNullOrWhiteSpace(device.Product) ? "Logitech Wireless Device" : device.Product;
        var kind = name.Contains("keyboard", StringComparison.OrdinalIgnoreCase) ? "keyboard" : "mouse";

        if (ch == null)
            return new HidDriverOutcome { Success = false, DisplayName = name, Kind = kind, Vendor = "Logitech", Note = "no hidpp channel" };

        using var handle = HidDeviceSession.OpenReadWrite(ch.Path);
        if (handle == null)
            return new HidDriverOutcome { Success = false, DisplayName = name, Kind = kind, Vendor = "Logitech", Note = "cannot open channel" };

        byte[] slots = name.Contains("receiver", StringComparison.OrdinalIgnoreCase)
            ? new byte[] { 1, 2, 3, 4, 5, 6 }
            : new byte[] { DirectDevice, 1, 2, 3, 4, 5, 6 };

        foreach (byte slot in slots)
        {
            if (ct.IsCancellationRequested) break;
            foreach (var feature in new[] { UnifiedBattery, BatteryStatus, BatteryVoltage })
            {
                var idxReply = Exchange(handle, ch, BuildRequest(slot, RootIndex, 0, new byte[] { (byte)(feature >> 8), (byte)(feature & 0xff) }), slot, RootIndex, 0);
                if (idxReply.Off)
                    return new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = name, Kind = kind, Vendor = "Logitech", Transport = "2.4g", Note = "device is off" };
                if (idxReply.Params == null || idxReply.Params[0] == 0) continue;

                byte fIdx = idxReply.Params[0];
                byte fn = feature == UnifiedBattery ? (byte)1 : (byte)0;
                var valReply = Exchange(handle, ch, BuildRequest(slot, fIdx, fn, Array.Empty<byte>()), slot, fIdx, fn);
                if (valReply.Params == null) continue;

                var parsed = feature switch
                {
                    UnifiedBattery => ParseUnified(valReply.Params),
                    BatteryStatus => ParseStatus(valReply.Params),
                    _ => ParseVoltage(valReply.Params)
                };
                if (parsed.Capacity > 0)
                {
                    return new HidDriverOutcome
                    {
                        Success = true,
                        Capacity = parsed.Capacity,
                        Charging = parsed.Charging,
                        DisplayName = name,
                        Kind = kind,
                        Vendor = "Logitech",
                        Transport = device.IsBluetooth ? "bluetooth" : "2.4g"
                    };
                }
            }
        }

        return await Task.FromResult(new HidDriverOutcome
        {
            IsAsleepOrOff = true,
            DisplayName = name,
            Kind = kind,
            Vendor = "Logitech",
            Transport = device.IsBluetooth ? "bluetooth" : "2.4g",
            Note = "device is not answering"
        });
    }

    public static byte[] BuildRequest(byte device, byte index, byte fn, byte[] parms)
    {
        var req = new byte[LongLength];
        req[0] = LongReport;
        req[1] = device;
        req[2] = index;
        req[3] = (byte)((fn << 4) | SoftwareId);
        Buffer.BlockCopy(parms, 0, req, 4, Math.Min(parms.Length, LongLength - 4));
        return req;
    }

    public static (int Capacity, bool Charging) ParseUnified(byte[] p)
    {
        int cap = p[0];
        if (cap == 0 && p.Length > 1)
        {
            if ((p[1] & 8) != 0) cap = 100;
            else if ((p[1] & 4) != 0) cap = 50;
            else if ((p[1] & 2) != 0) cap = 20;
            else if ((p[1] & 1) != 0) cap = 5;
        }
        bool full = p.Length > 2 && p[2] == 3;
        bool chg = p.Length > 2 && (p[2] == 1 || p[2] == 2 || full);
        return (full ? 100 : cap, chg);
    }

    public static (int Capacity, bool Charging) ParseStatus(byte[] p)
    {
        bool full = p.Length > 2 && p[2] == 3;
        bool chg = p.Length > 2 && (p[2] == 1 || p[2] == 2 || p[2] == 4 || full);
        return (full ? 100 : p[0], chg);
    }

    public static (int Capacity, bool Charging) ParseVoltage(byte[] p)
    {
        int mv = (p[0] << 8) | p[1];
        bool chg = p.Length > 2 && (p[2] & 0x80) != 0 && (p[2] & 0x07) < 2;
        if (chg && (p[2] & 0x07) == 1) return (100, true);
        if (mv >= CellCurve[0].Mv) return (100, chg);
        if (mv <= CellCurve[^1].Mv) return (0, chg);
        for (int i = 0; i < CellCurve.Length - 1; i++)
        {
            if (mv >= CellCurve[i + 1].Mv)
            {
                double t = (double)(mv - CellCurve[i + 1].Mv) / (CellCurve[i].Mv - CellCurve[i + 1].Mv);
                return ((int)Math.Round(CellCurve[i + 1].Pct + t * (CellCurve[i].Pct - CellCurve[i + 1].Pct)), chg);
            }
        }
        return (0, chg);
    }

    private static (byte[]? Params, bool Off) Exchange(
        Microsoft.Win32.SafeHandles.SafeFileHandle handle, HidChannelInfo ch,
        byte[] req, byte slot, byte index, byte fn)
    {
        HidDeviceSession.DrainInputReports(handle, Math.Max(LongLength, ch.InputReportLength), 6);
        if (!HidDeviceSession.WriteOutputReport(handle, req, 250)) return (null, false);
        var deadline = DateTime.UtcNow.AddMilliseconds(400);
        while (DateTime.UtcNow < deadline)
        {
            var f = HidDeviceSession.ReadInputReport(handle, Math.Max(LongLength, ch.InputReportLength), 100);
            if (f == null || f.Length < 6 || f[1] != slot) continue;
            if (f[2] == ErrorIndex || f[2] == OldErrorIndex)
            {
                if (f[3] != index || f[4] != (byte)((fn << 4) | SoftwareId)) continue;
                bool off = f[2] == OldErrorIndex && (f[5] == 0x04 || f[5] == 0x08 || f[5] == 0x09);
                return (null, off);
            }
            if (f[2] == index && f[3] == (byte)((fn << 4) | SoftwareId))
                return (f[4..], false);
        }
        return (null, false);
    }
}
