// MIT License - Ported from battery-hub/battery-hub (razer.js, razer-devices.js, table.js)
using PecoBatteryDaemon.Native;

namespace PecoBatteryDaemon.Drivers;

public sealed class RazerDriver : IHidBatteryDriver
{
    public string DriverId => "razer";
    private const int RazerVid = 0x1532;
    private const int ReportSize = 90;
    private const byte ClassMisc = 0x07;
    private const byte CmdBattery = 0x80;
    private const byte CmdCharging = 0x84;
    private const byte StatusNew = 0x00;
    private const byte StatusBusy = 0x01;
    private const byte StatusOk = 0x02;
    private const byte StatusTimeout = 0x04;

    private static readonly Dictionary<int, (byte Tid, string Name, string Kind, bool Wired)> FeatureDevices = new()
    {
        [0x001f] = (0xff, "Razer Naga Epic", "mouse", false),
        [0x0024] = (0xff, "Razer Mamba 2012 (Wired)", "mouse", true),
        [0x0025] = (0xff, "Razer Mamba 2012 Wireless", "mouse", false),
        [0x0032] = (0xff, "Razer Ouroboros", "mouse", false),
        [0x003e] = (0xff, "Razer Naga Epic Chroma", "mouse", false),
        [0x003f] = (0xff, "Razer Naga Epic Chroma Dock", "mouse", false),
        [0x0044] = (0xff, "Razer Mamba (Wired)", "mouse", true),
        [0x0045] = (0xff, "Razer Mamba Wireless", "mouse", false),
        [0x0059] = (0x3f, "Razer Lancehead (Wired)", "mouse", true),
        [0x005a] = (0x3f, "Razer Lancehead Wireless", "mouse", false),
        [0x0062] = (0x1f, "Razer Atheris Receiver", "mouse", false),
        [0x006f] = (0x3f, "Razer Lancehead Wireless Receiver", "mouse", false),
        [0x0070] = (0x3f, "Razer Lancehead Wireless (Wired)", "mouse", true),
        [0x0072] = (0x3f, "Razer Mamba Wireless Receiver", "mouse", false),
        [0x0073] = (0x3f, "Razer Mamba Wireless (Wired)", "mouse", true),
        [0x0077] = (0x1f, "Razer Pro Click Receiver", "mouse", false),
        [0x007a] = (0xff, "Razer Viper Ultimate (Wired)", "mouse", true),
        [0x007b] = (0xff, "Razer Viper Ultimate Wireless", "mouse", false),
        [0x007c] = (0x3f, "Razer DeathAdder V2 Pro (Wired)", "mouse", true),
        [0x007d] = (0x3f, "Razer DeathAdder V2 Pro Wireless", "mouse", false),
        [0x0080] = (0x1f, "Razer Pro Click (Wired)", "mouse", true),
        [0x0083] = (0xff, "Razer Basilisk X HyperSpeed", "mouse", false),
        [0x0086] = (0x1f, "Razer Basilisk Ultimate (Wired)", "mouse", true),
        [0x0088] = (0x1f, "Razer Basilisk Ultimate Receiver", "mouse", false),
        [0x008f] = (0x1f, "Razer Naga Pro (Wired)", "mouse", true),
        [0x0090] = (0x1f, "Razer Naga Pro Wireless", "mouse", false),
        [0x0094] = (0x1f, "Razer Orochi V2 Receiver", "mouse", false),
        [0x0095] = (0x1f, "Razer Orochi V2 Bluetooth", "mouse", false),
        [0x009a] = (0x1f, "Razer Pro Click Mini Receiver", "mouse", false),
        [0x009c] = (0x1f, "Razer DeathAdder V2 X HyperSpeed", "mouse", false),
        [0x009e] = (0x1f, "Razer Viper Mini SE (Wired)", "mouse", true),
        [0x009f] = (0x1f, "Razer Viper Mini SE Wireless", "mouse", false),
        [0x00a4] = (0x1f, "Razer Mouse Dock Pro", "mouse", false),
        [0x00a5] = (0x1f, "Razer Viper V2 Pro (Wired)", "mouse", true),
        [0x00a6] = (0x1f, "Razer Viper V2 Pro Wireless", "mouse", false),
        [0x00a7] = (0x1f, "Razer Naga V2 Pro (Wired)", "mouse", true),
        [0x00a8] = (0x1f, "Razer Naga V2 Pro Wireless", "mouse", false),
        [0x00aa] = (0x1f, "Razer Basilisk V3 Pro (Wired)", "mouse", true),
        [0x00ab] = (0x1f, "Razer Basilisk V3 Pro Wireless", "mouse", false),
        [0x00af] = (0x1f, "Razer Cobra Pro (Wired)", "mouse", true),
        [0x00b0] = (0x1f, "Razer Cobra Pro Wireless", "mouse", false),
        [0x00b3] = (0x1f, "Razer HyperPolling Wireless Dongle", "mouse", false),
        [0x00b4] = (0x1f, "Razer Naga V2 HyperSpeed Receiver", "mouse", false),
        [0x00b6] = (0x1f, "Razer DeathAdder V3 Pro (Wired)", "mouse", true),
        [0x00b7] = (0x1f, "Razer DeathAdder V3 Pro Wireless", "mouse", false),
        [0x00b8] = (0x1f, "Razer Viper V3 HyperSpeed", "mouse", false),
        [0x00b9] = (0x1f, "Razer Basilisk V3 X HyperSpeed", "mouse", false),
        [0x00be] = (0x1f, "Razer DeathAdder V4 Pro (Wired)", "mouse", true),
        [0x00bf] = (0x1f, "Razer DeathAdder V4 Pro Wireless", "mouse", false),
        [0x00c0] = (0x1f, "Razer Viper V3 Pro (Wired)", "mouse", true),
        [0x00c1] = (0x1f, "Razer Viper V3 Pro Wireless", "mouse", false),
        [0x00c2] = (0x1f, "Razer DeathAdder V3 Pro (Wired)", "mouse", true),
        [0x00c3] = (0x1f, "Razer DeathAdder V3 Pro Wireless", "mouse", false),
        [0x00c4] = (0x1f, "Razer DeathAdder V3 HyperSpeed (Wired)", "mouse", true),
        [0x00c5] = (0x1f, "Razer DeathAdder V3 HyperSpeed Wireless", "mouse", false),
        [0x00cc] = (0x1f, "Razer Basilisk V3 Pro 35K (Wired)", "mouse", true),
        [0x00cd] = (0x1f, "Razer Basilisk V3 Pro 35K Wireless", "mouse", false),
        [0x00d0] = (0x1f, "Razer Pro Click V2 (Wired)", "mouse", true),
        [0x00d1] = (0x1f, "Razer Pro Click V2 Wireless", "mouse", false),
        [0x00da] = (0x1f, "Razer Cobra HyperSpeed (Wired)", "mouse", true),
        [0x00db] = (0x1f, "Razer Cobra HyperSpeed Wireless", "mouse", false),
        [0x00de] = (0x1f, "Razer Viper V3 Pro SE (Wired)", "mouse", true),
        [0x00df] = (0x1f, "Razer Viper V3 Pro SE Wireless", "mouse", false),
        [0x00e2] = (0x1f, "Razer Basilisk V4 Pro (Wired)", "mouse", true),
        [0x00e3] = (0x1f, "Razer Basilisk V4 Pro Receiver", "mouse", false),
        [0x00e5] = (0x1f, "Razer Viper V4 Pro (Wired)", "mouse", true),
        [0x00e6] = (0x1f, "Razer Viper V4 Pro Wireless", "mouse", false),
        [0x00e7] = (0x1f, "Razer Naga V3 Pro (Wired)", "mouse", true),
        [0x00e8] = (0x1f, "Razer Naga V3 Pro HyperSpeed", "mouse", false),
        [0x0258] = (0x1f, "Razer BlackWidow V3 Mini (Wired)", "keyboard", true),
        [0x025a] = (0x3f, "Razer BlackWidow V3 Pro (Wired)", "keyboard", true),
        [0x025c] = (0x9f, "Razer BlackWidow V3 Pro Wireless", "keyboard", false),
        [0x0271] = (0x9f, "Razer BlackWidow V3 Mini Wireless", "keyboard", false),
        [0x0290] = (0x9f, "Razer DeathStalker V2 Pro Wireless", "keyboard", false),
        [0x0296] = (0x9f, "Razer DeathStalker V2 Pro TKL Wireless", "keyboard", false),
        [0x02ba] = (0x9f, "Razer BlackWidow V4 Mini Wireless", "keyboard", false),
        [0x02d2] = (0x9f, "Razer BlackWidow V4 LP TKL Wireless", "keyboard", false),
        [0x02d5] = (0x9f, "Razer BlackWidow V4 TKL Wireless", "keyboard", false),
    };

    private enum HeadsetProtocol
    {
        MediaTek,
        Avnera,
        BlackSharkPa
    }

    // MediaTek / BlackShark / Avnera 耳机 PID 表（涵盖 BlackShark V2 Pro 2023 0x0555 PA/PI 协议、V2 HyperSpeed 0x0565 等）
    private static readonly Dictionary<int, (string Name, byte Domain, HeadsetProtocol Protocol)> HeadsetDevices = new()
    {
        [0x0555] = ("Razer BlackShark V2 Pro (2023)", 0x80, HeadsetProtocol.BlackSharkPa),
        [0x0565] = ("Razer BlackShark V2 HyperSpeed", 0x80, HeadsetProtocol.MediaTek),
        [0x056c] = ("Razer Kraken V4", 0x80, HeadsetProtocol.MediaTek),
        [0x056e] = ("Razer BlackShark V2 HyperSpeed (Cable)", 0x00, HeadsetProtocol.MediaTek),
        [0x056b] = ("Razer Kraken V4 (Cable)", 0x00, HeadsetProtocol.MediaTek),
        [0x0567] = ("Razer Kraken V4 Pro (Cable)", 0x00, HeadsetProtocol.MediaTek),
        [0x0574] = ("Razer Barracuda X Chroma", 0x80, HeadsetProtocol.MediaTek),
        [0x0528] = ("Razer BlackShark V2 Pro (2020)", 0x80, HeadsetProtocol.Avnera),
        [0x051c] = ("Razer Nari", 0x80, HeadsetProtocol.Avnera),
        [0x0536] = ("Razer Barracuda X (2021)", 0x80, HeadsetProtocol.Avnera),
    };

    private readonly Dictionary<string, string> _workingChannelPath = new(StringComparer.OrdinalIgnoreCase);

    public bool Matches(HidLogicalDevice device)
    {
        if (device.VendorId != RazerVid) return false;
        if (FeatureDevices.ContainsKey(device.ProductId) || HeadsetDevices.ContainsKey(device.ProductId))
            return true;
        // 通用兜底：任何未收录 PID 的雷蛇设备，只要暴露标准控制通道也纳入多策略链探测
        return device.Channels.Any(c =>
            c.FeatureReportLength >= ReportSize ||
            c.UsagePage == 0xff14 ||
            (c.UsagePage == 0xff00 && c.OutputReportLength >= 64 && c.InputReportLength >= 64));
    }

    public static byte[] BuildFeatureRequest(byte transactionId, byte commandId)
    {
        var report = new byte[ReportSize];
        report[1] = transactionId;
        report[5] = 0x02;
        report[6] = ClassMisc;
        report[7] = commandId;
        byte xor = 0;
        for (int i = 2; i < 88; i++) xor ^= report[i];
        report[88] = xor;
        return report;
    }

    public static byte[]? ParseFeatureReply(byte[] report, byte commandId)
    {
        if (report.Length < ReportSize) return null;
        if (report[0] != StatusOk || report[6] != ClassMisc || report[7] != commandId) return null;
        return report[8..88];
    }

    public async Task<HidDriverOutcome> ReadBatteryAsync(HidLogicalDevice device, CancellationToken ct)
    {
        if (HeadsetDevices.TryGetValue(device.ProductId, out var hs))
            return await ReadHeadsetAsync(device, hs, ct);

        if (FeatureDevices.TryGetValue(device.ProductId, out var spec))
            return await ReadFeatureDeviceAsync(device, spec.Tid, spec.Name, spec.Kind, spec.Wired, ct);

        // 未收录 PID 的 Razer 通用通道策略链探测：
        // 1) 若存在 90B Feature 通道，先探测标准 Razer Feature 协议 (常见 tid 0x1f / 0x3f / 0xff)
        if (device.Channels.Any(c => c.FeatureReportLength >= ReportSize))
        {
            string fallbackName = string.IsNullOrWhiteSpace(device.Product) ? $"Razer {device.ProductId:X4}" : device.Product;
            string fallbackKind = InferRazerKind(device);
            foreach (byte tid in new byte[] { 0x1f, 0x3f, 0xff })
            {
                var r = await ReadFeatureDeviceAsync(device, tid, fallbackName, fallbackKind, false, ct);
                if (r.Success || r.IsConfirmedOff) return r;
            }
        }

        // 2) 若存在 0xFF14/0x01，尝试 MediaTek 耳机协议
        if (device.Channels.Any(c => c.UsagePage == 0xff14))
        {
            string hsName = string.IsNullOrWhiteSpace(device.Product) ? $"Razer Headset {device.ProductId:X4}" : device.Product;
            var r = await ReadHeadsetAsync(device, (hsName, 0x80, HeadsetProtocol.MediaTek), ct);
            if (r.Success || r.IsConfirmedOff) return r;
        }

        // 3) 若存在 0xFF00 64B 通道，尝试 BlackShark PA/PI 协议
        if (device.Channels.Any(c => c.UsagePage == 0xff00 && c.OutputReportLength >= 64 && c.InputReportLength >= 64))
        {
            string hsName = string.IsNullOrWhiteSpace(device.Product) ? $"Razer Headset {device.ProductId:X4}" : device.Product;
            var r = await ReadBlackSharkPaAsync(device, hsName, ct);
            if (r.Success || r.IsConfirmedOff) return r;
        }

        return new HidDriverOutcome
        {
            Success = false,
            IsAsleepOrOff = true,
            IsConfirmedOff = false,
            DisplayName = string.IsNullOrWhiteSpace(device.Product) ? $"Razer {device.ProductId:X4}" : device.Product,
            Kind = InferRazerKind(device),
            Vendor = "Razer",
            Transport = "2.4g",
            Note = "razer generic probe no answer"
        };
    }

    private static string InferRazerKind(HidLogicalDevice device)
    {
        var n = (device.Product ?? "").ToLowerInvariant();
        if (n.Contains("blackshark") || n.Contains("kraken") || n.Contains("barracuda") || n.Contains("headset") || n.Contains("nari"))
            return "headset";
        if (n.Contains("blackwidow") || n.Contains("deathstalker") || n.Contains("keyboard") || n.Contains("huntsman"))
            return "keyboard";
        if (device.Channels.Any(c => c.UsagePage == 0x01 && c.Usage == 0x06) && !device.Channels.Any(c => c.UsagePage == 0x01 && c.Usage == 0x02))
            return "keyboard";
        return "mouse";
    }

    private async Task<HidDriverOutcome> ReadFeatureDeviceAsync(
        HidLogicalDevice device, byte tid, string name, string kind, bool wired, CancellationToken ct)
    {
        var channels = OrderChannels(device);
        HidDriverOutcome? bestFailure = null;
        int bestWeight = 0;

        foreach (var ch in channels)
        {
            if (ct.IsCancellationRequested) break;
            var outcome = await TryReadFeatureChannelAsync(ch, tid, name, kind, wired, ct);
            if (outcome.Success)
            {
                _workingChannelPath[device.Id] = ch.Path;
                return outcome;
            }
            if (outcome.IsConfirmedOff)
            {
                _workingChannelPath[device.Id] = ch.Path;
                return outcome;
            }
            int w = outcome.Note == "timeout" ? 2 : 1;
            if (w > bestWeight) { bestWeight = w; bestFailure = outcome; }
        }

        _workingChannelPath.Remove(device.Id);
        return bestFailure ?? new HidDriverOutcome
        {
            Success = false,
            IsConfirmedOff = false,
            DisplayName = name,
            Kind = kind,
            Vendor = "Razer",
            Transport = wired ? "usb" : "2.4g",
            Note = "no command channel"
        };
    }

    private IEnumerable<HidChannelInfo> OrderChannels(HidLogicalDevice device)
    {
        if (_workingChannelPath.TryGetValue(device.Id, out var known))
        {
            var found = device.Channels.FirstOrDefault(c => string.Equals(c.Path, known, StringComparison.OrdinalIgnoreCase));
            if (found != null) return new[] { found };
        }
        return device.Channels
            .OrderByDescending(c => c.FeatureReportLength >= ReportSize ? 1 : 0)
            .ThenBy(c => c.InterfaceNumber)
            .ThenByDescending(c => c.UsagePage == 0x01 && c.Usage == 0x02 ? 1 : 0);
    }

    private static async Task<HidDriverOutcome> TryReadFeatureChannelAsync(
        HidChannelInfo ch, byte tid, string name, string kind, bool wired, CancellationToken ct)
    {
        using var handle = HidDeviceSession.OpenReadWrite(ch.Path);
        if (handle == null)
            return new HidDriverOutcome { Success = false, Note = "cannot open" };

        var lvlResult = await AskFeatureAsync(handle, tid, CmdBattery, ct);
        if (lvlResult.Status == StatusTimeout)
        {
            return new HidDriverOutcome
            {
                Success = false,
                IsAsleepOrOff = true,
                IsConfirmedOff = true,
                DisplayName = name,
                Kind = kind,
                Vendor = "Razer",
                Transport = wired ? "usb" : "2.4g",
                Note = "device is not answering"
            };
        }
        if (lvlResult.Args == null)
            return new HidDriverOutcome { Success = false, Note = lvlResult.Note };

        byte rawLevel = lvlResult.Args[1];
        if (rawLevel == 0)
        {
            return new HidDriverOutcome
            {
                Success = false,
                IsAsleepOrOff = true,
                IsConfirmedOff = true,
                DisplayName = name,
                Kind = kind,
                Vendor = "Razer",
                Transport = wired ? "usb" : "2.4g",
                Note = "device is off"
            };
        }

        bool? charging = null;
        var chgResult = await AskFeatureAsync(handle, tid, CmdCharging, ct);
        if (chgResult.Args != null)
            charging = chgResult.Args[1] != 0;

        int percent = Math.Clamp((int)Math.Round((rawLevel * 100.0) / 255.0), 1, 100);
        return new HidDriverOutcome
        {
            Success = true,
            Capacity = percent,
            Charging = charging ?? wired,
            DisplayName = name,
            Kind = kind,
            Vendor = "Razer",
            Transport = wired ? "usb" : "2.4g"
        };
    }

    private static async Task<(byte Status, byte[]? Args, string Note)> AskFeatureAsync(
        Microsoft.Win32.SafeHandles.SafeFileHandle handle, byte tid, byte cmd, CancellationToken ct)
    {
        var req = new byte[ReportSize + 1];
        req[0] = 0x00;
        var payload = BuildFeatureRequest(tid, cmd);
        Buffer.BlockCopy(payload, 0, req, 1, ReportSize);

        if (!HidDeviceSession.SendFeatureReport(handle, req))
            return (0xff, null, "set-feature failed");

        for (int i = 0; i < 8; i++)
        {
            await Task.Delay(40, ct);
            var raw = HidDeviceSession.GetFeatureReport(handle, 0x00, ReportSize + 1);
            if (raw == null || raw.Length < ReportSize + 1) continue;
            var report = raw[1..];
            if (report[0] == StatusBusy || report[0] == StatusNew) continue;
            if (report[0] == StatusTimeout && report[6] == ClassMisc && report[7] == cmd)
                return (StatusTimeout, null, "timeout");
            var args = ParseFeatureReply(report, cmd);
            if (args != null) return (StatusOk, args, "ok");
            return (report[0], null, "rejected");
        }
        return (0xff, null, "timeout");
    }

    private static async Task<HidDriverOutcome> ReadHeadsetAsync(
        HidLogicalDevice device, (string Name, byte Domain, HeadsetProtocol Protocol) hs, CancellationToken ct)
    {
        if (hs.Protocol == HeadsetProtocol.BlackSharkPa)
            return await ReadBlackSharkPaAsync(device, hs.Name, ct);

        if (hs.Protocol == HeadsetProtocol.Avnera)
        {
            var avneraCh = device.Channels.FirstOrDefault(c => c.UsagePage == 0xff00 && c.Usage == 0x01)
                           ?? device.Channels.FirstOrDefault(c => c.UsagePage >= 0xff00);
            if (avneraCh != null)
            {
                using var handle = HidDeviceSession.OpenReadWrite(avneraCh.Path);
                if (handle != null)
                {
                    var req = new byte[64];
                    byte[] cmd = { 0xff, 0x0a, 0x00, 0xfd, 0x04, 0x12, 0xf1, 0x02, 0x05 };
                    Buffer.BlockCopy(cmd, 0, req, 0, cmd.Length);
                    HidDeviceSession.SendFeatureReport(handle, req);
                    for (int i = 0; i < 5; i++)
                    {
                        await Task.Delay(50, ct);
                        var f = HidDeviceSession.GetFeatureReport(handle, 0xff, 64);
                        if (f != null && f.Length >= 14 && f[0] == 0xff && f[1] == 0x0f && f[3] == 0xfe)
                        {
                            int mv = (f[12] << 8) | f[13];
                            if (mv <= 0)
                                return new HidDriverOutcome { IsAsleepOrOff = true, IsConfirmedOff = true, DisplayName = hs.Name, Kind = "headset", Vendor = "Razer", Transport = "2.4g", Note = "off" };
                            int pct = MillivoltsToPercent(mv);
                            return new HidDriverOutcome { Success = true, Capacity = pct, Charging = f[11] == 0x09, DisplayName = hs.Name, Kind = "headset", Vendor = "Razer", Transport = "2.4g" };
                        }
                    }
                }
            }
        }

        // MediaTek / BlackShark V2 HyperSpeed / Kraken V4:
        // 优先尝试 0xFF14/0x01 或 供应商集合上的 0x02 0x00 0x60 ... 0x21 帧
        var candidates = device.Channels
            .Where(c => c.UsagePage >= 0xff00)
            .OrderByDescending(c => c.UsagePage == 0xff14 && c.Usage == 0x01 ? 3 : c.UsagePage == 0xff82 ? 2 : 1)
            .ToList();

        foreach (var ch in candidates)
        {
            using var handle = HidDeviceSession.OpenReadWrite(ch.Path);
            if (handle == null) continue;

            // MediaTek Output + Input 轮询
            if (ch.OutputReportLength >= 16 || ch.UsagePage == 0xff14)
            {
                HidDeviceSession.DrainInputReports(handle, Math.Max(64, ch.InputReportLength));
                var req = BuildMediaTekRequest(0x21, hs.Domain);
                if (HidDeviceSession.WriteOutputReport(handle, req, 300))
                {
                    var deadline = DateTime.UtcNow.AddMilliseconds(900);
                    while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
                    {
                        var f = HidDeviceSession.ReadInputReport(handle, Math.Max(64, ch.InputReportLength), 150);
                        if (f != null && f.Length >= 14 && f[0] == 0x02 && (f[2] & 0xe0) == 0x60 &&
                            (f[9] == hs.Domain || f[9] == 0x80) && f[10] == 0x21 &&
                            (f[11] == 0x01 || f[11] == 0x02) && f[12] == 0x01)
                        {
                            if (f[13] == 0 || f[13] > 100)
                                return new HidDriverOutcome { IsAsleepOrOff = true, IsConfirmedOff = true, DisplayName = hs.Name, Kind = "headset", Vendor = "Razer", Transport = "2.4g", Note = "headset off" };
                            return new HidDriverOutcome { Success = true, Capacity = f[13], Charging = hs.Domain == 0x00, DisplayName = hs.Name, Kind = "headset", Vendor = "Razer", Transport = "2.4g" };
                        }
                    }
                }
            }
        }

        return new HidDriverOutcome
        {
            Success = false,
            IsAsleepOrOff = true,
            IsConfirmedOff = false,
            DisplayName = hs.Name,
            Kind = "headset",
            Vendor = "Razer",
            Transport = hs.Domain == 0x00 ? "usb" : "2.4g",
            Note = "headset is off or not answering"
        };
    }

    public static byte[] BuildBlackSharkPaRemote(bool enable)
    {
        var r = new byte[64];
        r[0] = 0x02;
        r[1] = 0x80;
        r[2] = 0x07;
        r[5] = 0x50; // 'P'
        r[6] = 0x41; // 'A'
        r[7] = 0x0E;
        r[9] = 0x02;
        r[10] = 0xE1;
        r[11] = (byte)(enable ? 1 : 0);
        return r;
    }

    public static byte[] BuildBlackSharkPaQuery(byte cmdId)
    {
        var r = new byte[64];
        r[0] = 0x02;
        r[1] = 0x80;
        r[2] = 0x08;
        r[5] = 0x50; // 'P'
        r[6] = 0x41; // 'A'
        r[7] = 0x08;
        r[9] = 0x03;
        r[10] = cmdId;
        r[11] = 0x00;
        r[12] = 0x00;
        return r;
    }

    public static byte? ParseBlackSharkPaReply(byte[]? report, byte cmdId)
    {
        if (report == null || report.Length < 16 || report[0] != 0x02) return null;
        int end = Math.Min(2 + report[1], report.Length);
        int pos = 2;
        while (pos + 10 <= end)
        {
            if (report[pos] != 0x50 || report[pos + 1] != 0x49) break;
            int payloadLen = report[pos + 8] | (report[pos + 9] << 8);
            int frameEnd = pos + 10 + payloadLen;
            if (payloadLen < 0 || frameEnd > end) break;
            if (frameEnd - pos >= 14 &&
                report[pos + 2] == 0x08 &&
                report[pos + 10] == cmdId &&
                report[pos + 11] == 0x01 &&
                report[pos + 12] >= 1 &&
                pos + 13 + report[pos + 12] <= frameEnd)
            {
                return report[pos + 13];
            }
            pos = frameEnd;
        }
        return null;
    }

    public static bool? ParseBlackSharkPaRemoteAck(byte[]? report)
    {
        if (report == null || report.Length < 15 || report[0] != 0x02) return null;
        int end = Math.Min(2 + report[1], report.Length);
        int pos = 2;
        while (pos + 10 <= end)
        {
            if (report[pos] != 0x50 || report[pos + 1] != 0x49) break;
            int payloadLen = report[pos + 8] | (report[pos + 9] << 8);
            int frameEnd = pos + 10 + payloadLen;
            if (payloadLen < 0 || frameEnd > end) break;
            if (frameEnd - pos >= 13 &&
                report[pos + 10] == 0x0E &&
                (report[pos + 11] & 0x80) != 0)
            {
                return report[pos + 12] == 0x00;
            }
            pos = frameEnd;
        }
        return null;
    }

    private static async Task<HidDriverOutcome> ReadBlackSharkPaAsync(
        HidLogicalDevice device, string name, CancellationToken ct)
    {
        var channels = device.Channels
            .Where(c => c.UsagePage == 0xff00 && c.OutputReportLength >= 64 && c.InputReportLength >= 64)
            .ToList();
        if (channels.Count == 0)
        {
            channels = device.Channels
                .Where(c => c.UsagePage >= 0xff00 && c.OutputReportLength >= 64)
                .ToList();
        }

        foreach (var ch in channels)
        {
            using var handle = HidDeviceSession.OpenReadWrite(ch.Path);
            if (handle == null) continue;

            int inLen = Math.Max(64, ch.InputReportLength);
            HidDeviceSession.DrainInputReports(handle, inLen);

            try
            {
                for (int attempt = 0; attempt < 2 && !ct.IsCancellationRequested; attempt++)
                {
                    if (!HidDeviceSession.WriteOutputReport(handle, BuildBlackSharkPaRemote(true), 300))
                        continue;

                    await Task.Delay(45, ct);
                    bool? remoteOk = null;
                    for (int i = 0; i < 2; i++)
                    {
                        var ackFrame = HidDeviceSession.ReadInputReport(handle, inLen, 90);
                        if (ackFrame == null) break;
                        remoteOk = ParseBlackSharkPaRemoteAck(ackFrame);
                        if (remoteOk.HasValue) break;
                    }

                    if (remoteOk == false && attempt > 0)
                    {
                        return new HidDriverOutcome
                        {
                            Success = false,
                            IsAsleepOrOff = true,
                            IsConfirmedOff = true,
                            DisplayName = name,
                            Kind = "headset",
                            Vendor = "Razer",
                            Transport = "2.4g",
                            Note = "headset is off"
                        };
                    }

                    if (!HidDeviceSession.WriteOutputReport(handle, BuildBlackSharkPaQuery(0x21), 300))
                        continue;

                    byte? cap = null;
                    var capDeadline = DateTime.UtcNow.AddMilliseconds(800);
                    while (DateTime.UtcNow < capDeadline && !ct.IsCancellationRequested)
                    {
                        var f = HidDeviceSession.ReadInputReport(handle, inLen, 160);
                        if (f == null) continue;
                        cap = ParseBlackSharkPaReply(f, 0x21);
                        if (cap.HasValue) break;
                    }

                    if (!cap.HasValue) continue;

                    if (cap.Value == 0 || cap.Value > 100)
                    {
                        return new HidDriverOutcome
                        {
                            Success = false,
                            IsAsleepOrOff = true,
                            IsConfirmedOff = true,
                            DisplayName = name,
                            Kind = "headset",
                            Vendor = "Razer",
                            Transport = "2.4g",
                            Note = "headset is off or asleep"
                        };
                    }

                    bool charging = false;
                    if (HidDeviceSession.WriteOutputReport(handle, BuildBlackSharkPaQuery(0x2a), 300))
                    {
                        var chgDeadline = DateTime.UtcNow.AddMilliseconds(600);
                        while (DateTime.UtcNow < chgDeadline && !ct.IsCancellationRequested)
                        {
                            var f = HidDeviceSession.ReadInputReport(handle, inLen, 160);
                            if (f == null) continue;
                            var chgVal = ParseBlackSharkPaReply(f, 0x2a);
                            if (chgVal.HasValue)
                            {
                                charging = chgVal.Value != 0;
                                break;
                            }
                        }
                    }

                    return new HidDriverOutcome
                    {
                        Success = true,
                        Capacity = cap.Value,
                        Charging = charging,
                        DisplayName = name,
                        Kind = "headset",
                        Vendor = "Razer",
                        Transport = "2.4g"
                    };
                }
            }
            finally
            {
                HidDeviceSession.WriteOutputReport(handle, BuildBlackSharkPaRemote(false), 200);
            }
        }

        return new HidDriverOutcome
        {
            Success = false,
            IsAsleepOrOff = true,
            IsConfirmedOff = false,
            DisplayName = name,
            Kind = "headset",
            Vendor = "Razer",
            Transport = "2.4g",
            Note = "headset is off or not answering"
        };
    }

    private static byte[] BuildMediaTekRequest(byte command, byte domain)
    {
        var r = new byte[64];
        r[0] = 0x02;
        r[2] = 0x60;
        r[6] = 0x04;
        r[9] = domain;
        r[10] = command;
        byte xor = 0;
        for (int i = 0; i < 62; i++) xor ^= r[i];
        r[62] = xor;
        return r;
    }

    private static int MillivoltsToPercent(int mv)
    {
        int[] volts = { 4150, 4000, 3900, 3800, 3700, 3600, 3500, 3320 };
        int[] pcts = { 100, 85, 70, 55, 35, 20, 8, 0 };
        if (mv >= volts[0]) return 100;
        if (mv <= volts[^1]) return 0;
        for (int i = 0; i < volts.Length - 1; i++)
        {
            if (mv >= volts[i + 1])
            {
                double t = (double)(mv - volts[i + 1]) / (volts[i] - volts[i + 1]);
                return (int)Math.Round(pcts[i + 1] + t * (pcts[i] - pcts[i + 1]));
            }
        }
        return 0;
    }
}
