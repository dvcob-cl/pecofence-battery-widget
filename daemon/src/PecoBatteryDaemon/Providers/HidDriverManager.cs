using PecoBatteryDaemon.Drivers;
using PecoBatteryDaemon.Models;
using PecoBatteryDaemon.Native;

namespace PecoBatteryDaemon.Providers;

public sealed class HidDriverManager
{
    private readonly List<IHidBatteryDriver> _drivers = new()
    {
        new RazerDriver(),
        new FlydigiDriver(),
        new LogitechHidppDriver(),
        new ControllersDriver(),
        new TabledHidDriver(),
        new UniversalChipsetDriver()
    };

    private readonly Dictionary<string, string> _workingDriverIdByDevice = new(StringComparer.OrdinalIgnoreCase);

    private static readonly string[] IgnoredNoiseKeywords =
    {
        "aura", "led controller", "rgb", "lighting", "hid i2c", "monitor", "display",
        "g1500 bar", "soundbar", "virtual", "vjoy", "vigem", "touchpad", "trackpad"
    };

    private static readonly string[] DockNoiseKeywords =
    {
        "dock", "cd2", "charging base", "charger", "cradle"
    };

    private static readonly string[] WirelessNameKeywords =
    {
        "2.4g", "wireless", "dongle", "receiver", "无线", "接收器", "bluetooth", "tri-mode", "三模"
    };

    public void ResetBackoffs()
    {
        foreach (var d in _drivers)
        {
            if (d is UniversalChipsetDriver uc)
                uc.ResetBackoff();
        }
    }

    public async Task<IReadOnlyList<BatteryReading>> PollAsync(
        IReadOnlyList<CustomProfile> customProfiles, CancellationToken ct)
    {
        var channels = HidDeviceSession.EnumerateChannels();
        var logicalDevices = HidDeviceSession.GroupLogicalDevices(channels);
        var results = new List<BatteryReading>();

        foreach (var dev in logicalDevices)
        {
            if (ct.IsCancellationRequested) break;

            // 1. 收集所有匹配的候选驱动，若有已缓存成功过的驱动则置顶优先尝试
            var candidates = _drivers.Where(d => d.Matches(dev)).ToList();
            if (_workingDriverIdByDevice.TryGetValue(dev.Id, out var cachedId))
            {
                var hit = candidates.FirstOrDefault(d => d.DriverId == cachedId);
                if (hit != null)
                {
                    candidates.Remove(hit);
                    candidates.Insert(0, hit);
                }
            }

            if (candidates.Count > 0)
            {
                HidDriverOutcome? bestOutcome = null;
                string bestDriverId = candidates[0].DriverId;

                foreach (var driver in candidates)
                {
                    if (ct.IsCancellationRequested) break;
                    try
                    {
                        var outcome = await driver.ReadBatteryAsync(dev, ct);
                        if (outcome.Success)
                        {
                            _workingDriverIdByDevice[dev.Id] = driver.DriverId;
                            bestOutcome = outcome;
                            bestDriverId = driver.DriverId;
                            break;
                        }

                        if (outcome.IsConfirmedOff)
                        {
                            _workingDriverIdByDevice[dev.Id] = driver.DriverId;
                            bestOutcome = outcome;
                            bestDriverId = driver.DriverId;
                            break;
                        }

                        bestOutcome ??= outcome;
                    }
                    catch (Exception ex)
                    {
                        bestOutcome ??= new HidDriverOutcome
                        {
                            IsAsleepOrOff = true,
                            IsConfirmedOff = false,
                            Note = ex.Message
                        };
                    }
                }

                if (bestOutcome != null)
                {
                    results.Add(ToReading(dev, bestDriverId, bestOutcome));
                }
                continue;
            }

            // 2. 其次检查用户校准的未知设备 Profile
            var profile = customProfiles.FirstOrDefault(p => p.VendorId == dev.VendorId && p.ProductId == dev.ProductId);
            if (profile != null)
            {
                try
                {
                    var outcome = await GenericCalibratedDriver.ReadProfileAsync(dev, profile, ct);
                    results.Add(ToReading(dev, "custom", outcome, profile.Id));
                }
                catch (Exception ex)
                {
                    results.Add(new BatteryReading
                    {
                        Id = profile.Id,
                        Name = profile.Name,
                        Vendor = "Custom",
                        Kind = profile.Kind,
                        Transport = "2.4g",
                        Driver = "custom",
                        IsConfirmedOff = false,
                        Status = "asleep",
                        Note = ex.Message
                    });
                }
                continue;
            }

            // 3. 通用无线外设兜底发现：不再静默丢弃未知的无线键鼠/耳机/手柄
            if (IsLikelyWirelessPeripheral(dev))
            {
                string kind = InferDeviceKind(dev);
                string summary = BuildChannelSummary(dev);
                results.Add(new BatteryReading
                {
                    Id = dev.Id,
                    Name = string.IsNullOrWhiteSpace(dev.Product) ? $"USB Device {dev.VendorId:X4}:{dev.ProductId:X4}" : dev.Product,
                    Vendor = string.IsNullOrWhiteSpace(dev.Manufacturer) ? "Unknown" : dev.Manufacturer,
                    Kind = kind,
                    Transport = dev.IsBluetooth ? "bluetooth" : "2.4g",
                    Driver = "unrecognized",
                    IsConfirmedOff = false,
                    Status = "unsupported",
                    Note = $"{summary} · 当前 2.4G 接收器未响应已知电量协议；若支持三模可切换蓝牙模式读取标准电量，或使用 30 秒扫描校准"
                });
            }
        }

        return results;
    }

    public List<HidLogicalDevice> GetUnrecognizedVendorDevices(IReadOnlyList<CustomProfile> customProfiles)
    {
        var channels = HidDeviceSession.EnumerateChannels();
        var logicalDevices = HidDeviceSession.GroupLogicalDevices(channels);
        return logicalDevices.Where(dev =>
            (!_drivers.Any(d => d.Matches(dev)) || IsLikelyWirelessPeripheral(dev)) &&
            !customProfiles.Any(p => p.VendorId == dev.VendorId && p.ProductId == dev.ProductId) &&
            dev.Channels.Any(c => c.UsagePage >= 0xff00 || c.FeatureReportLength > 0))
            .ToList();
    }

    public static string InferDeviceKind(HidLogicalDevice dev)
    {
        var text = (dev.Product + " " + dev.Manufacturer).ToLowerInvariant();
        if (text.Contains("headset") || text.Contains("headphone") || text.Contains("earbud") ||
            text.Contains("blackshark") || text.Contains("kraken") || text.Contains("barracuda"))
            return "headset";
        if (text.Contains("controller") || text.Contains("gamepad") || text.Contains("dualsense") ||
            text.Contains("dualshock") || text.Contains("apex") || text.Contains("vader"))
            return "controller";
        if (text.Contains("keyboard") || text.Contains("kbd") || text.Contains("evo") ||
            text.Contains("rainy") || text.Contains("keychron") || text.Contains("nuphy"))
            return "keyboard";
        if (text.Contains("mouse") || text.Contains("viper") || text.Contains("deathadder") || text.Contains("basilisk"))
            return "mouse";

        bool hasKbd = dev.Channels.Any(c => c.UsagePage == 0x01 && c.Usage == 0x06);
        bool hasMouse = dev.Channels.Any(c => c.UsagePage == 0x01 && c.Usage == 0x02);
        bool hasPad = dev.Channels.Any(c => c.UsagePage == 0x01 && (c.Usage == 0x04 || c.Usage == 0x05));

        if (hasPad) return "controller";
        if (hasKbd && !hasMouse) return "keyboard";
        if (hasMouse && !hasKbd) return "mouse";
        if (hasKbd) return "keyboard";

        return BluetoothClassicProvider.GuessKindByName(dev.Product);
    }

    public static bool IsLikelyWirelessPeripheral(HidLogicalDevice dev)
    {
        var text = (dev.Product + " " + dev.Manufacturer).ToLowerInvariant();
        foreach (var noise in IgnoredNoiseKeywords)
        {
            if (text.Contains(noise, StringComparison.OrdinalIgnoreCase))
                return false;
        }

        bool hasStandardInput = dev.Channels.Any(c =>
            c.UsagePage == 0x01 && c.Usage is 0x02 or 0x04 or 0x05 or 0x06);

        if (!hasStandardInput)
        {
            foreach (var dockKw in DockNoiseKeywords)
            {
                if (text.Contains(dockKw, StringComparison.OrdinalIgnoreCase))
                    return false;
            }
        }

        string kind = InferDeviceKind(dev);
        if (kind is not ("keyboard" or "mouse" or "headset" or "controller"))
            return false;

        // 严格门槛：必须具备标准输入接口或明确音频耳机标识，杜绝孤立供应商集合节点（如充电底座/杂项控制器）被误报
        bool hasAudioHeadsetHint = kind == "headset" && (
            text.Contains("headset") || text.Contains("headphone") || text.Contains("earbud") ||
            text.Contains("blackshark") || text.Contains("kraken") || text.Contains("barracuda"));
        if (!hasStandardInput && !hasAudioHeadsetHint)
            return false;

        if (dev.IsBluetooth)
            return true;

        foreach (var kw in WirelessNameKeywords)
        {
            if (text.Contains(kw, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        bool hasVendorChannel = dev.Channels.Any(c => c.UsagePage >= 0xff00);
        return hasStandardInput && hasVendorChannel;
    }

    public static string BuildChannelSummary(HidLogicalDevice dev)
    {
        var vendorPages = dev.Channels
            .Where(c => c.UsagePage >= 0xff00)
            .Select(c => $"0x{c.UsagePage:X4}/0x{c.Usage:X4}")
            .Distinct()
            .Take(3)
            .ToList();
        string chPart = vendorPages.Count > 0 ? string.Join(", ", vendorPages) : "标准 HID";
        return $"{dev.VendorId:X4}:{dev.ProductId:X4} · 通道 {chPart}";
    }

    private static BatteryReading ToReading(HidLogicalDevice dev, string driverId, HidDriverOutcome o, string? overrideId = null)
    {
        string status = o.Success
            ? (o.Charging == true ? "charging" : "online")
            : (o.IsAsleepOrOff ? "asleep" : "offline");

        string kind = o.Kind ?? InferDeviceKind(dev);
        string note = o.Note ?? string.Empty;
        if (!o.Success && !o.IsConfirmedOff)
        {
            string summary = BuildChannelSummary(dev);
            note = string.IsNullOrEmpty(note) ? summary : $"{summary} · {note}";
        }

        return new BatteryReading
        {
            Id = overrideId ?? dev.Id,
            Name = string.IsNullOrWhiteSpace(o.DisplayName)
                ? (string.IsNullOrWhiteSpace(dev.Product) ? $"HID {dev.VendorId:X4}:{dev.ProductId:X4}" : dev.Product)
                : o.DisplayName,
            Vendor = string.IsNullOrWhiteSpace(o.Vendor) ? dev.Manufacturer : o.Vendor,
            Kind = kind,
            Transport = o.Transport ?? (dev.IsBluetooth ? "bluetooth" : "2.4g"),
            Driver = driverId,
            Capacity = o.Success ? o.Capacity : null,
            Charging = o.Success ? o.Charging : null,
            IsConfirmedOff = o.IsConfirmedOff,
            Status = status,
            Note = string.IsNullOrWhiteSpace(note) ? null : note
        };
    }
}
