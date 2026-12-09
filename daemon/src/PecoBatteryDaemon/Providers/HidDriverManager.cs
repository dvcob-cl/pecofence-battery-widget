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
        new TabledHidDriver()
    };

    public async Task<IReadOnlyList<BatteryReading>> PollAsync(
        IReadOnlyList<CustomProfile> customProfiles, CancellationToken ct)
    {
        var channels = HidDeviceSession.EnumerateChannels();
        var logicalDevices = HidDeviceSession.GroupLogicalDevices(channels);
        var results = new List<BatteryReading>();

        foreach (var dev in logicalDevices)
        {
            if (ct.IsCancellationRequested) break;

            // 1. 优先检查内置驱动
            var driver = _drivers.FirstOrDefault(d => d.Matches(dev));
            if (driver != null)
            {
                try
                {
                    var outcome = await driver.ReadBatteryAsync(dev, ct);
                    results.Add(ToReading(dev, driver.DriverId, outcome));
                }
                catch (Exception ex)
                {
                    results.Add(new BatteryReading
                    {
                        Id = dev.Id,
                        Name = dev.Product,
                        Vendor = dev.Manufacturer,
                        Kind = BluetoothClassicProvider.GuessKindByName(dev.Product),
                        Transport = dev.IsBluetooth ? "bluetooth" : "2.4g",
                        Driver = driver.DriverId,
                        Status = "asleep",
                        Note = ex.Message
                    });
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
                        Status = "asleep",
                        Note = ex.Message
                    });
                }
            }
        }

        return results;
    }

    public List<HidLogicalDevice> GetUnrecognizedVendorDevices(IReadOnlyList<CustomProfile> customProfiles)
    {
        var channels = HidDeviceSession.EnumerateChannels();
        var logicalDevices = HidDeviceSession.GroupLogicalDevices(channels);
        return logicalDevices.Where(dev =>
            !_drivers.Any(d => d.Matches(dev)) &&
            !customProfiles.Any(p => p.VendorId == dev.VendorId && p.ProductId == dev.ProductId) &&
            dev.Channels.Any(c => c.UsagePage >= 0xff00 || c.FeatureReportLength > 0))
            .ToList();
    }

    private static BatteryReading ToReading(HidLogicalDevice dev, string driverId, HidDriverOutcome o, string? overrideId = null)
    {
        string status = o.Success
            ? (o.Charging == true ? "charging" : "online")
            : (o.IsAsleepOrOff ? "asleep" : "offline");

        return new BatteryReading
        {
            Id = overrideId ?? dev.Id,
            Name = o.DisplayName ?? dev.Product,
            Vendor = o.Vendor ?? dev.Manufacturer,
            Kind = o.Kind ?? BluetoothClassicProvider.GuessKindByName(dev.Product),
            Transport = o.Transport ?? (dev.IsBluetooth ? "bluetooth" : "2.4g"),
            Driver = driverId,
            Capacity = o.Success ? o.Capacity : null,
            Charging = o.Success ? o.Charging : null,
            Status = status,
            Note = o.Note
        };
    }
}
