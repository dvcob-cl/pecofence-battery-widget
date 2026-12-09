// MIT License - Ported from battery-hub/battery-hub (playstation.js, nintendo.js, controllers.js)
using PecoBatteryDaemon.Native;

namespace PecoBatteryDaemon.Drivers;

public sealed class ControllersDriver : IHidBatteryDriver
{
    public string DriverId => "controllers";

    private const int SonyVid = 0x054c;
    private static readonly HashSet<int> DualSensePids = new() { 0x0ce6, 0x0df2 };
    private static readonly HashSet<int> DualShock4Pids = new() { 0x05c4, 0x09cc, 0x0ba0 };

    private const int NintendoVid = 0x057e;
    private static readonly HashSet<int> NintendoPids = new() { 0x2009, 0x2006, 0x2007 };

    private const int EightBitDoVid = 0x2dc8;
    private static readonly HashSet<int> EightBitDoPids = new() { 0x6012, 0x6011, 0x202f, 0x310b };

    private byte _switchCounter;

    public bool Matches(HidLogicalDevice device)
    {
        if (device.VendorId == SonyVid && (DualSensePids.Contains(device.ProductId) || DualShock4Pids.Contains(device.ProductId)))
            return FindPadChannel(device) != null;
        if (device.VendorId == NintendoVid && NintendoPids.Contains(device.ProductId))
            return FindPadChannel(device) != null;
        if (device.VendorId == EightBitDoVid && EightBitDoPids.Contains(device.ProductId))
            return true;
        if (device.VendorId == 0x28de && (device.ProductId == 0x1142 || (device.ProductId >= 0x1302 && device.ProductId <= 0x1305)))
            return true;
        return false;
    }

    private static HidChannelInfo? FindPadChannel(HidLogicalDevice d) =>
        d.Channels.FirstOrDefault(c => c.UsagePage == 0x01 && (c.Usage == 0x05 || c.Usage == 0x04));

    public Task<HidDriverOutcome> ReadBatteryAsync(HidLogicalDevice device, CancellationToken ct)
    {
        if (device.VendorId == SonyVid) return Task.FromResult(ReadSony(device, ct));
        if (device.VendorId == NintendoVid) return Task.FromResult(ReadNintendo(device));
        if (device.VendorId == EightBitDoVid) return Task.FromResult(Read8BitDo(device, ct));
        return Task.FromResult(ReadSteam(device, ct));
    }

    private static HidDriverOutcome ReadSony(HidLogicalDevice device, CancellationToken ct)
    {
        var ch = FindPadChannel(device);
        string name = string.IsNullOrWhiteSpace(device.Product)
            ? (DualSensePids.Contains(device.ProductId) ? "PlayStation DualSense" : "PlayStation DualShock 4")
            : device.Product;
        if (ch == null) return new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = name, Kind = "controller", Vendor = "Sony" };

        using var handle = HidDeviceSession.OpenReadWrite(ch.Path);
        if (handle == null) return new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = name, Kind = "controller", Vendor = "Sony" };

        HidDeviceSession.DrainInputReports(handle, Math.Max(64, ch.InputReportLength));
        var deadline = DateTime.UtcNow.AddMilliseconds(1500);
        bool askedFull = false;
        bool isDs = DualSensePids.Contains(device.ProductId);

        while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
        {
            var f = HidDeviceSession.ReadInputReport(handle, Math.Max(78, ch.InputReportLength), 100);
            if (f == null || f.Length == 0) continue;

            if (device.IsBluetooth && f[0] == 0x01 && !askedFull)
            {
                askedFull = true;
                HidDeviceSession.GetFeatureReport(handle, 0x05, 41);
            }

            if (isDs)
            {
                if (f[0] != (device.IsBluetooth ? 0x31 : 0x01)) continue;
                int idx = device.IsBluetooth ? 54 : 53;
                if (f.Length <= idx) continue;
                byte st = f[idx];
                int units = st & 0x0f;
                int state = st >> 4;
                if (state > 2) continue;
                int cap = state == 2 ? 100 : Math.Min(100, units * 10 + 5);
                return new HidDriverOutcome
                {
                    Success = true,
                    Capacity = cap,
                    Charging = state == 1 || state == 2,
                    DisplayName = name,
                    Kind = "controller",
                    Vendor = "Sony",
                    Transport = device.IsBluetooth ? "bluetooth" : "usb"
                };
            }
            else
            {
                if (f[0] != (device.IsBluetooth ? 0x11 : 0x01)) continue;
                if (device.ProductId == 0x0ba0 && !device.IsBluetooth && f.Length > 31 && (f[31] & 0x04) != 0)
                    return new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = name, Kind = "controller", Vendor = "Sony" };
                int idx = device.IsBluetooth ? 32 : 30;
                if (f.Length <= idx) continue;
                byte st = f[idx];
                int units = st & 0x0f;
                bool cable = (st & 0x10) != 0;
                int cap = cable && units == 11 ? 100 : Math.Min(100, Math.Min(units, 10) * 10 + 5);
                return new HidDriverOutcome
                {
                    Success = true,
                    Capacity = cap,
                    Charging = cable,
                    DisplayName = name,
                    Kind = "controller",
                    Vendor = "Sony",
                    Transport = device.IsBluetooth ? "bluetooth" : "usb"
                };
            }
        }

        return new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = name, Kind = "controller", Vendor = "Sony", Transport = device.IsBluetooth ? "bluetooth" : "usb" };
    }

    private HidDriverOutcome ReadNintendo(HidLogicalDevice device)
    {
        var ch = FindPadChannel(device);
        string name = string.IsNullOrWhiteSpace(device.Product) ? "Nintendo Switch Controller" : device.Product;
        if (ch == null) return new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = name, Kind = "controller", Vendor = "Nintendo" };

        using var handle = HidDeviceSession.OpenReadWrite(ch.Path);
        if (handle == null) return new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = name, Kind = "controller", Vendor = "Nintendo" };

        _switchCounter = (byte)((_switchCounter + 1) & 0x0f);
        byte[] req = { 0x01, _switchCounter, 0x00, 0x01, 0x40, 0x40, 0x00, 0x01, 0x40, 0x40, 0x02 };
        HidDeviceSession.DrainInputReports(handle, Math.Max(64, ch.InputReportLength), 6);
        HidDeviceSession.WriteOutputReport(handle, req, 250);

        int[] levels = { 10, 25, 50, 75, 100 };
        var deadline = DateTime.UtcNow.AddMilliseconds(1800);
        while (DateTime.UtcNow < deadline)
        {
            var f = HidDeviceSession.ReadInputReport(handle, Math.Max(64, ch.InputReportLength), 120);
            if (f == null || f.Length < 3 || (f[0] != 0x21 && f[0] != 0x30)) continue;
            int lvl = f[2] >> 5;
            if (lvl > 4) continue;
            return new HidDriverOutcome
            {
                Success = true,
                Capacity = levels[lvl],
                Charging = (f[2] & 0x10) != 0,
                DisplayName = name,
                Kind = "controller",
                Vendor = "Nintendo",
                Transport = "bluetooth"
            };
        }

        return new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = name, Kind = "controller", Vendor = "Nintendo", Transport = "bluetooth" };
    }

    private static HidDriverOutcome Read8BitDo(HidLogicalDevice device, CancellationToken ct)
    {
        string name = string.IsNullOrWhiteSpace(device.Product) ? "8BitDo Controller" : device.Product;
        var pad = FindPadChannel(device);
        if (device.ProductId != 0x310b && pad != null)
        {
            using var handle = HidDeviceSession.OpenReadWrite(pad.Path);
            if (handle != null)
            {
                var deadline = DateTime.UtcNow.AddMilliseconds(1200);
                while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
                {
                    var f = HidDeviceSession.ReadInputReport(handle, Math.Max(64, pad.InputReportLength), 100);
                    if (f != null && f.Length >= 15 && (f[0] == 0x01 || f[0] == 0x03 || f[0] == 0x04))
                    {
                        int lvl = f[14] & 0x7f;
                        if (lvl >= 1 && lvl <= 100)
                        {
                            return new HidDriverOutcome
                            {
                                Success = true,
                                Capacity = lvl,
                                Charging = lvl < 100 && (f[14] & 0x80) != 0,
                                DisplayName = name,
                                Kind = "controller",
                                Vendor = "8BitDo",
                                Transport = device.IsBluetooth ? "bluetooth" : "2.4g"
                            };
                        }
                    }
                }
            }
        }

        var cfg = device.Channels.FirstOrDefault(c => c.UsagePage == 0xff7a && c.Usage == 0x01);
        if (cfg != null)
        {
            using var handle = HidDeviceSession.OpenReadWrite(cfg.Path);
            if (handle != null)
            {
                HidDeviceSession.WriteOutputReport(handle, new byte[] { 0x81, 0x04, 0x21, 0x01, 0x00, 0x00, 0x06 }, 250);
                var deadline = DateTime.UtcNow.AddMilliseconds(1200);
                while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
                {
                    var f = HidDeviceSession.ReadInputReport(handle, Math.Max(64, cfg.InputReportLength), 100);
                    if (f != null && f.Length >= 19 && f[0] == 0x02 && f[1] == 0x04 && f[4] == 0x21 && f[5] == 0x01)
                    {
                        int lvl = f[18] & 0x7f;
                        if (lvl >= 1 && lvl <= 100)
                        {
                            return new HidDriverOutcome
                            {
                                Success = true,
                                Capacity = lvl,
                                Charging = lvl < 100 && (f[18] & 0x80) != 0,
                                DisplayName = name,
                                Kind = "controller",
                                Vendor = "8BitDo",
                                Transport = "2.4g"
                            };
                        }
                    }
                }
            }
        }

        return new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = name, Kind = "controller", Vendor = "8BitDo" };
    }

    private static HidDriverOutcome ReadSteam(HidLogicalDevice device, CancellationToken ct)
    {
        var ch = device.Channels.FirstOrDefault(c => c.UsagePage >= 0xff00) ?? FindPadChannel(device);
        string name = string.IsNullOrWhiteSpace(device.Product) ? "Steam Controller" : device.Product;
        if (ch == null) return new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = name, Kind = "controller", Vendor = "Valve" };

        using var handle = HidDeviceSession.OpenReadWrite(ch.Path);
        if (handle == null) return new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = name, Kind = "controller", Vendor = "Valve" };

        var deadline = DateTime.UtcNow.AddMilliseconds(1500);
        while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
        {
            var f = HidDeviceSession.ReadInputReport(handle, Math.Max(64, ch.InputReportLength), 120);
            if (f == null) continue;
            if (device.ProductId == 0x1142 && f.Length >= 15 && f[0] == 0x01 && f[1] == 0x00)
            {
                if (f[2] == 0x03 && f[4] == 0x01)
                    return new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = name, Kind = "controller", Vendor = "Valve" };
                if (f[2] == 0x04 && f[14] >= 1 && f[14] <= 100)
                    return new HidDriverOutcome { Success = true, Capacity = f[14], Charging = false, DisplayName = name, Kind = "controller", Vendor = "Valve" };
            }
            if (device.ProductId != 0x1142 && f.Length >= 3 && f[0] == 0x43 && f[2] >= 1 && f[2] <= 100)
            {
                return new HidDriverOutcome { Success = true, Capacity = f[2], Charging = f[1] == 2, DisplayName = name, Kind = "controller", Vendor = "Valve" };
            }
        }
        return new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = name, Kind = "controller", Vendor = "Valve" };
    }
}
