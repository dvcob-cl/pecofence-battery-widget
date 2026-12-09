// MIT License - Ported from battery-hub/battery-hub (table.js, compx.js, mchose.js, mchose-mouse.js, rog-omni.js)
using PecoBatteryDaemon.Native;

namespace PecoBatteryDaemon.Drivers;

/// <summary>
/// 主流无线外设数据驱动表：
/// 涵盖 HECATE (0x35bb)、SteelSeries (0x1038)、HyperX (0x03f0 / 0x0951)、Corsair (0x1b1c)、
/// ASUS ROG (0x0b05)、ATK/VXE Compx (0x3554 / 0x373b)、MCHOSE (0x36a7)。
/// </summary>
public sealed class TabledHidDriver : IHidBatteryDriver
{
    public string DriverId => "tabled";

    private sealed class ProtocolSpec
    {
        public string Name { get; init; } = "";
        public string Vendor { get; init; } = "";
        public string Kind { get; init; } = "other";
        public int VendorId { get; init; }
        public int[] ProductIds { get; init; } = Array.Empty<int>();
        public Func<HidLogicalDevice, HidChannelInfo?> ChannelSelector { get; init; } = _ => null;
        public Func<HidLogicalDevice, HidChannelInfo, CancellationToken, Task<HidDriverOutcome>> Reader { get; init; } =
            (_, _, _) => Task.FromResult(new HidDriverOutcome());
    }

    private readonly List<ProtocolSpec> _specs;
    private readonly Dictionary<string, DateTime> _lastWakeUtc = new(StringComparer.OrdinalIgnoreCase);

    public TabledHidDriver()
    {
        _specs = BuildSpecs();
    }

    public bool Matches(HidLogicalDevice device) => FindSpec(device) != null;

    private ProtocolSpec? FindSpec(HidLogicalDevice d) =>
        _specs.FirstOrDefault(s => s.VendorId == d.VendorId && (s.ProductIds.Length == 0 || s.ProductIds.Contains(d.ProductId)) && s.ChannelSelector(d) != null);

    public async Task<HidDriverOutcome> ReadBatteryAsync(HidLogicalDevice device, CancellationToken ct)
    {
        var spec = FindSpec(device);
        if (spec == null) return new HidDriverOutcome { Success = false, Note = "unsupported" };
        var ch = spec.ChannelSelector(device);
        if (ch == null) return new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = spec.Name, Kind = spec.Kind, Vendor = spec.Vendor };

        var res = await spec.Reader(device, ch, ct);
        return new HidDriverOutcome
        {
            Success = res.Success,
            IsAsleepOrOff = res.IsAsleepOrOff,
            Capacity = res.Capacity,
            Charging = res.Charging,
            DisplayName = res.DisplayName ?? spec.Name,
            Kind = res.Kind ?? spec.Kind,
            Vendor = res.Vendor ?? spec.Vendor,
            Transport = res.Transport ?? (device.IsBluetooth ? "bluetooth" : "2.4g"),
            Note = res.Note
        };
    }

    private List<ProtocolSpec> BuildSpecs() => new()
    {
        // 1. HECATE G5 Max / B001 音频设备 (VID 0x35BB)
        new ProtocolSpec
        {
            Name = "HECATE Wireless Headset",
            Vendor = "HECATE",
            Kind = "headset",
            VendorId = 0x35bb,
            ProductIds = new[] { 0xa00b, 0xa228, 0xa23f, 0xa211, 0xa229, 0xa23e },
            ChannelSelector = d => d.Channels.FirstOrDefault(c => c.UsagePage == 0xff02 && c.Usage == 0x02)
                                   ?? d.Channels.FirstOrDefault(c => c.UsagePage >= 0xff00),
            Reader = ReadHecateAsync
        },

        // 2. ASUS ROG OMNI / 鼠键耳机 (VID 0x0B05)
        new ProtocolSpec
        {
            Name = "ASUS ROG Wireless",
            Vendor = "ASUS",
            Kind = "mouse",
            VendorId = 0x0b05,
            ProductIds = new[] { 0x1ace, 0x1a72, 0x1a70, 0x1a32, 0x1a68, 0x1949, 0x1947, 0x1a89 },
            ChannelSelector = d => d.Channels.FirstOrDefault(c => c.UsagePage == 0xff00 && c.Usage == 0x01)
                                   ?? d.Channels.FirstOrDefault(c => c.UsagePage >= 0xff00),
            Reader = ReadAsusRogAsync
        },

        // 3. SteelSeries 无线鼠键耳机 (VID 0x1038)
        new ProtocolSpec
        {
            Name = "SteelSeries Wireless",
            Vendor = "SteelSeries",
            Kind = "headset",
            VendorId = 0x1038,
            ProductIds = new[] { 0x12ad, 0x12d7, 0x2202, 0x2238, 0x2258, 0x1830, 0x183a, 0x1890, 0x1726, 0x1880 },
            ChannelSelector = d => d.Channels.FirstOrDefault(c => c.UsagePage == 0xffc0)
                                   ?? d.Channels.FirstOrDefault(c => c.UsagePage >= 0xff00)
                                   ?? d.Channels.FirstOrDefault(c => c.InterfaceNumber == 3 || c.InterfaceNumber == 0),
            Reader = ReadSteelSeriesAsync
        },

        // 4. HyperX 无线耳机/鼠标 (VID 0x03F0 / 0x0951)
        new ProtocolSpec
        {
            Name = "HyperX Wireless",
            Vendor = "HyperX",
            Kind = "headset",
            VendorId = 0x03f0,
            ProductIds = new[] { 0x098d, 0x0696, 0x0b92, 0x05b7, 0x0f98, 0x0d97, 0x0ab5 },
            ChannelSelector = d => d.Channels.FirstOrDefault(c => c.UsagePage == 0xff00 && c.Usage == 0x01)
                                   ?? d.Channels.FirstOrDefault(c => c.UsagePage >= 0xff00),
            Reader = ReadHyperXAlphaAsync
        },

        // 5. Corsair Slipstream / Bragi (VID 0x1B1C)
        new ProtocolSpec
        {
            Name = "Corsair Wireless",
            Vendor = "Corsair",
            Kind = "headset",
            VendorId = 0x1b1c,
            ProductIds = new[] { 0x0a69, 0x0a62, 0x0a78, 0x0a6b, 0x1b96, 0x1b7c, 0x1b64, 0x2b42 },
            ChannelSelector = d => d.Channels.FirstOrDefault(c => c.UsagePage == 0xff42 && c.Usage == 0x01)
                                   ?? d.Channels.FirstOrDefault(c => c.UsagePage >= 0xff00),
            Reader = ReadCorsairBragiAsync
        },

        // 6. VXE / ATK / Compx 接收器与鼠标 (VID 0x3554 / 0x373B)
        new ProtocolSpec
        {
            Name = "ATK / VXE Wireless",
            Vendor = "ATK / VXE",
            Kind = "mouse",
            VendorId = 0x3554,
            ProductIds = Array.Empty<int>(),
            ChannelSelector = d => d.Channels.FirstOrDefault(c => c.UsagePage == 0xff02 && c.Usage == 0x02)
                                   ?? d.Channels.FirstOrDefault(c => c.UsagePage == 0xffb2)
                                   ?? d.Channels.FirstOrDefault(c => c.UsagePage >= 0xff00),
            Reader = ReadCompxAsync
        },

        // 7. MCHOSE 鼠键耳机 (VID 0x36A7)
        new ProtocolSpec
        {
            Name = "MCHOSE Wireless",
            Vendor = "MCHOSE",
            Kind = "mouse",
            VendorId = 0x36a7,
            ProductIds = Array.Empty<int>(),
            ChannelSelector = d => d.Channels.FirstOrDefault(c => c.UsagePage == 0xff01 || c.UsagePage == 0xff0b || c.UsagePage == 0xff90)
                                   ?? d.Channels.FirstOrDefault(c => c.UsagePage >= 0xff00),
            Reader = ReadMchoseAsync
        }
    };

    private async Task<HidDriverOutcome> ReadHecateAsync(HidLogicalDevice d, HidChannelInfo ch, CancellationToken ct)
    {
        bool wired = d.ProductId is 0xa211 or 0xa229 or 0xa23e;
        byte report = wired ? (byte)0xe0 : (byte)0xd0;
        string name = string.IsNullOrWhiteSpace(d.Product) ? "HECATE Wireless Headset" : d.Product;

        var res = QueryHecateOnce(ch, report, name, wired);
        if (res.Success || res.IsAsleepOrOff) return res;

        // 若未应答，尝试 ED 01 唤醒帧（每 5 分钟最多一次）
        var wakeCh = d.Channels.FirstOrDefault(c => c.Path.Contains("col04", StringComparison.OrdinalIgnoreCase)
                                                    || c.Path.Contains("col03", StringComparison.OrdinalIgnoreCase))
                     ?? d.Channels.LastOrDefault(c => c.UsagePage >= 0xff00);
        if (wakeCh != null && (!_lastWakeUtc.TryGetValue(wakeCh.Path, out var last) || (DateTime.UtcNow - last).TotalMinutes >= 5))
        {
            _lastWakeUtc[wakeCh.Path] = DateTime.UtcNow;
            using var wh = HidDeviceSession.OpenReadWrite(wakeCh.Path);
            if (wh != null) HidDeviceSession.WriteOutputReport(wh, new byte[] { 0xed, 0x01 }, 200);
            await Task.Delay(200, ct);
            res = QueryHecateOnce(ch, report, name, wired);
            if (res.Success || res.IsAsleepOrOff) return res;
        }

        return new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = name, Kind = "headset", Vendor = "HECATE", Transport = wired ? "usb" : "2.4g", Note = "headset asleep or unsupported cmd" };
    }

    private static HidDriverOutcome QueryHecateOnce(HidChannelInfo ch, byte report, string name, bool wired)
    {
        using var handle = HidDeviceSession.OpenReadWrite(ch.Path);
        if (handle == null) return new HidDriverOutcome { Note = "cannot open" };

        HidDeviceSession.DrainInputReports(handle, Math.Max(64, ch.InputReportLength), 6);
        if (!HidDeviceSession.WriteOutputReport(handle, new byte[] { report, 0x35, 0xbb, 0x01, 0x00 }, 250))
            return new HidDriverOutcome { Note = "write failed" };

        var deadline = DateTime.UtcNow.AddMilliseconds(900);
        while (DateTime.UtcNow < deadline)
        {
            var f = HidDeviceSession.ReadInputReport(handle, Math.Max(64, ch.InputReportLength), 120);
            if (f == null || f.Length < 8 || f[0] != report || f[1] != 0x35 || f[2] != 0xbb || f[3] < 3 || f[4] != 0)
                continue;
            if (report == 0xd0 && f[5] != 1)
                return new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = name, Kind = "headset", Vendor = "HECATE" };
            int lvl = f[6] % 101;
            if (lvl < 1) continue;
            bool chg = f[3] >= 4 && (f[7] % 3 == 1);
            return new HidDriverOutcome
            {
                Success = true,
                Capacity = lvl,
                Charging = chg,
                DisplayName = name,
                Kind = "headset",
                Vendor = "HECATE",
                Transport = wired ? "usb" : "2.4g"
            };
        }
        return new HidDriverOutcome { Note = "timeout" };
    }

    private static Task<HidDriverOutcome> ReadAsusRogAsync(HidLogicalDevice d, HidChannelInfo ch, CancellationToken ct)
    {
        string name = string.IsNullOrWhiteSpace(d.Product) ? "ASUS ROG Wireless" : d.Product;
        using var handle = HidDeviceSession.OpenReadWrite(ch.Path);
        if (handle == null)
            return Task.FromResult(new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = name, Kind = "mouse", Vendor = "ASUS" });

        // ROG OMNI / Gladius / Harpe / Azoth 通用电池请求 0x00 0x12 0x07 ...
        var req = new byte[Math.Max(65, ch.OutputReportLength)];
        req[1] = 0x12;
        req[2] = 0x07;
        HidDeviceSession.DrainInputReports(handle, Math.Max(65, ch.InputReportLength), 4);
        HidDeviceSession.WriteOutputReport(handle, req, 250);

        var deadline = DateTime.UtcNow.AddMilliseconds(1000);
        while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
        {
            var f = HidDeviceSession.ReadInputReport(handle, Math.Max(65, ch.InputReportLength), 120);
            if (f != null && f.Length >= 6 && f[0] == 0x12 && f[1] == 0x07 && f[4] >= 1 && f[4] <= 100)
            {
                return Task.FromResult(new HidDriverOutcome
                {
                    Success = true,
                    Capacity = f[4],
                    Charging = f.Length > 5 && f[5] == 1,
                    DisplayName = name,
                    Kind = "mouse",
                    Vendor = "ASUS"
                });
            }
        }
        return Task.FromResult(new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = name, Kind = "mouse", Vendor = "ASUS" });
    }

    private static Task<HidDriverOutcome> ReadSteelSeriesAsync(HidLogicalDevice d, HidChannelInfo ch, CancellationToken ct)
    {
        string name = string.IsNullOrWhiteSpace(d.Product) ? "SteelSeries Wireless" : d.Product;
        string kind = d.ProductId is 0x1830 or 0x183a or 0x1890 or 0x1726 or 0x1880 ? "mouse" : "headset";
        using var handle = HidDeviceSession.OpenReadWrite(ch.Path);
        if (handle == null)
            return Task.FromResult(new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = name, Kind = kind, Vendor = "SteelSeries" });

        var req = new byte[Math.Max(64, ch.OutputReportLength)];
        if (kind == "mouse")
        {
            req[0] = 0x00;
            req[1] = 0xd2;
        }
        else
        {
            req[0] = 0x00;
            req[1] = 0xb0;
        }
        HidDeviceSession.DrainInputReports(handle, Math.Max(64, ch.InputReportLength), 4);
        HidDeviceSession.WriteOutputReport(handle, req, 250);

        var deadline = DateTime.UtcNow.AddMilliseconds(1000);
        while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
        {
            var f = HidDeviceSession.ReadInputReport(handle, Math.Max(64, ch.InputReportLength), 120);
            if (f == null || f.Length < 4) continue;
            if (kind == "mouse" && f[0] == 0xd2 && f[2] >= 1 && f[2] <= 100)
                return Task.FromResult(new HidDriverOutcome { Success = true, Capacity = f[2], Charging = f[1] == 1, DisplayName = name, Kind = "mouse", Vendor = "SteelSeries" });
            if (kind == "headset" && f[0] == 0xb0 && f[2] >= 1 && f[2] <= 100)
                return Task.FromResult(new HidDriverOutcome { Success = true, Capacity = f[2], Charging = f.Length > 3 && f[3] == 1, DisplayName = name, Kind = "headset", Vendor = "SteelSeries" });
        }
        return Task.FromResult(new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = name, Kind = kind, Vendor = "SteelSeries" });
    }

    private static Task<HidDriverOutcome> ReadHyperXAlphaAsync(HidLogicalDevice d, HidChannelInfo ch, CancellationToken ct)
    {
        string name = string.IsNullOrWhiteSpace(d.Product) ? "HyperX Wireless" : d.Product;
        using var handle = HidDeviceSession.OpenReadWrite(ch.Path);
        if (handle == null) return Task.FromResult(new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = name, Kind = "headset", Vendor = "HyperX" });

        var req = new byte[31];
        req[0] = 0x21; req[1] = 0xbb; req[2] = 0x0b;
        HidDeviceSession.DrainInputReports(handle, Math.Max(64, ch.InputReportLength), 4);
        HidDeviceSession.WriteOutputReport(handle, req, 250);

        var deadline = DateTime.UtcNow.AddMilliseconds(1000);
        while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
        {
            var f = HidDeviceSession.ReadInputReport(handle, Math.Max(64, ch.InputReportLength), 120);
            if (f != null && f.Length >= 8 && f[0] == 0x21 && f[1] == 0xbb && f[2] == 0x0b && f[7] >= 1 && f[7] <= 100)
                return Task.FromResult(new HidDriverOutcome { Success = true, Capacity = f[7], Charging = false, DisplayName = name, Kind = "headset", Vendor = "HyperX" });
        }
        return Task.FromResult(new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = name, Kind = "headset", Vendor = "HyperX" });
    }

    private static Task<HidDriverOutcome> ReadCorsairBragiAsync(HidLogicalDevice d, HidChannelInfo ch, CancellationToken ct)
    {
        string name = string.IsNullOrWhiteSpace(d.Product) ? "Corsair Wireless" : d.Product;
        using var handle = HidDeviceSession.OpenReadWrite(ch.Path);
        if (handle == null) return Task.FromResult(new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = name, Kind = "headset", Vendor = "Corsair" });

        var req = new byte[65];
        req[1] = 0x09; req[2] = 0x02; req[3] = 0x0f;
        HidDeviceSession.DrainInputReports(handle, Math.Max(65, ch.InputReportLength), 4);
        HidDeviceSession.WriteOutputReport(handle, req, 250);

        var deadline = DateTime.UtcNow.AddMilliseconds(1000);
        while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
        {
            var f = HidDeviceSession.ReadInputReport(handle, Math.Max(65, ch.InputReportLength), 120);
            if (f != null && f.Length >= 5 && f[1] == 0x02 && f[2] == 0x00)
            {
                int val = f[3] | (f[4] << 8);
                if (val >= 1 && val <= 1000)
                    return Task.FromResult(new HidDriverOutcome { Success = true, Capacity = Math.Clamp((int)Math.Round(val / 10.0), 1, 100), Charging = false, DisplayName = name, Kind = "headset", Vendor = "Corsair" });
            }
        }
        return Task.FromResult(new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = name, Kind = "headset", Vendor = "Corsair" });
    }

    private static Task<HidDriverOutcome> ReadCompxAsync(HidLogicalDevice d, HidChannelInfo ch, CancellationToken ct)
    {
        string name = string.IsNullOrWhiteSpace(d.Product) ? "ATK / VXE Wireless Mouse" : d.Product;
        using var handle = HidDeviceSession.OpenReadWrite(ch.Path);
        if (handle == null) return Task.FromResult(new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = name, Kind = "mouse", Vendor = "ATK / VXE" });

        // Compx 经典查询帧 08 00 00 00 00 04 ... 校验 0x49
        var req = new byte[Math.Max(17, ch.OutputReportLength)];
        req[0] = 0x08; req[5] = 0x04; req[16] = 0x49;
        HidDeviceSession.DrainInputReports(handle, Math.Max(64, ch.InputReportLength), 4);
        HidDeviceSession.WriteOutputReport(handle, req, 250);

        var deadline = DateTime.UtcNow.AddMilliseconds(1000);
        while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
        {
            var f = HidDeviceSession.ReadInputReport(handle, Math.Max(64, ch.InputReportLength), 120);
            if (f != null && f.Length >= 8 && f[0] == 0x08 && f[6] >= 1 && f[6] <= 100)
                return Task.FromResult(new HidDriverOutcome { Success = true, Capacity = f[6], Charging = f[7] == 1, DisplayName = name, Kind = "mouse", Vendor = "ATK / VXE" });
        }
        return Task.FromResult(new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = name, Kind = "mouse", Vendor = "ATK / VXE" });
    }

    private static Task<HidDriverOutcome> ReadMchoseAsync(HidLogicalDevice d, HidChannelInfo ch, CancellationToken ct)
    {
        string name = string.IsNullOrWhiteSpace(d.Product) ? "MCHOSE Wireless" : d.Product;
        using var handle = HidDeviceSession.OpenReadWrite(ch.Path);
        if (handle == null) return Task.FromResult(new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = name, Kind = "mouse", Vendor = "MCHOSE" });

        var req = new byte[64];
        req[0] = 0x4d; req[1] = 0x01; req[2] = 0x01; req[5] = 0x09; req[8] = 0x08;
        HidDeviceSession.DrainInputReports(handle, Math.Max(64, ch.InputReportLength), 4);
        HidDeviceSession.WriteOutputReport(handle, req, 250);

        var deadline = DateTime.UtcNow.AddMilliseconds(1000);
        while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
        {
            var f = HidDeviceSession.ReadInputReport(handle, Math.Max(64, ch.InputReportLength), 120);
            if (f != null && f.Length >= 21 && f[0] == 0x4d && f[4] == 0x00 && f[5] == 0x09 && f[20] >= 1 && f[20] <= 100)
                return Task.FromResult(new HidDriverOutcome { Success = true, Capacity = f[20], Charging = f[19] == 1, DisplayName = name, Kind = "mouse", Vendor = "MCHOSE" });
        }
        return Task.FromResult(new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = name, Kind = "mouse", Vendor = "MCHOSE" });
    }
}
