// MIT License - Ported from battery-hub/battery-hub controllers.js (Flydigi)
using PecoBatteryDaemon.Native;

namespace PecoBatteryDaemon.Drivers;

public sealed class FlydigiDriver : IHidBatteryDriver
{
    public string DriverId => "flydigi";
    private const int FlydigiVid = 0x37d7;
    private static readonly HashSet<int> KnownPids = new() { 0x2401, 0x2501, 0x2502 };

    public bool Matches(HidLogicalDevice device) =>
        device.VendorId == FlydigiVid &&
        (KnownPids.Contains(device.ProductId) ||
         (HasGamepadOrControllerInterface(device) && device.Channels.Any(c => c.UsagePage == 0xffa0)));

    private static bool HasGamepadOrControllerInterface(HidLogicalDevice d)
    {
        var text = (d.Product + " " + d.Manufacturer).ToLowerInvariant();
        if (text.Contains("dock") || text.Contains("cd2") || text.Contains("charger") || text.Contains("cradle"))
            return false;
        if (d.Channels.Any(c => c.UsagePage == 0x01 && (c.Usage == 0x04 || c.Usage == 0x05)))
            return true;
        if (d.Channels.Any(c => c.Path.Contains("&ig_", StringComparison.OrdinalIgnoreCase)))
            return true;
        return text.Contains("apex") || text.Contains("vader") || text.Contains("direwolf") ||
               text.Contains("controller") || text.Contains("gamepad");
    }

    public Task<HidDriverOutcome> ReadBatteryAsync(HidLogicalDevice device, CancellationToken ct)
    {
        var channel = device.Channels.FirstOrDefault(c => c.UsagePage == 0xffa0 && c.Usage == 0x01)
                      ?? device.Channels.FirstOrDefault(c => c.UsagePage >= 0xff00);

        string name = string.IsNullOrWhiteSpace(device.Product)
            ? $"Flydigi Controller ({device.ProductId:X4})"
            : device.Product;

        if (channel == null)
        {
            return Task.FromResult(new HidDriverOutcome
            {
                IsAsleepOrOff = true,
                DisplayName = name,
                Kind = "controller",
                Vendor = "Flydigi",
                Transport = "2.4g",
                Note = "no vendor channel"
            });
        }

        using var handle = HidDeviceSession.OpenReadWrite(channel.Path);
        if (handle == null)
        {
            return Task.FromResult(new HidDriverOutcome
            {
                IsAsleepOrOff = true,
                DisplayName = name,
                Kind = "controller",
                Vendor = "Flydigi",
                Transport = "2.4g",
                Note = "cannot open channel"
            });
        }

        HidDeviceSession.DrainInputReports(handle, Math.Max(64, channel.InputReportLength));
        byte reportId = device.ProductId == 0x2501 ? (byte)0x03 : (byte)0x00;
        var req1 = PadToLength(new byte[] { reportId, 0x5a, 0xa5, 0x01, 0x02, 0x03 }, Math.Max(32, channel.OutputReportLength));
        var req2 = PadToLength(new byte[] { reportId, 0x5a, 0xa5, 0x01, 0x02, 0x00 }, Math.Max(32, channel.OutputReportLength));

        var deadline = DateTime.UtcNow.AddMilliseconds(1500);
        int turn = 0;
        var nextPoke = DateTime.MinValue;

        while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
        {
            if (DateTime.UtcNow >= nextPoke)
            {
                HidDeviceSession.WriteOutputReport(handle, (turn++ % 2 == 0) ? req1 : req2, 200);
                nextPoke = DateTime.UtcNow.AddMilliseconds(500);
            }
            var frame = HidDeviceSession.ReadInputReport(handle, Math.Max(64, channel.InputReportLength), 120);
            if (frame == null) continue;

            var parsed = ParseFlydigiFrame(frame, device.ProductId);
            if (parsed != null)
            {
                return Task.FromResult(new HidDriverOutcome
                {
                    Success = true,
                    Capacity = parsed.Value.Capacity,
                    Charging = parsed.Value.Charging,
                    DisplayName = name,
                    Kind = "controller",
                    Vendor = "Flydigi",
                    Transport = "2.4g"
                });
            }
        }

        return Task.FromResult(new HidDriverOutcome
        {
            IsAsleepOrOff = true,
            DisplayName = name,
            Kind = "controller",
            Vendor = "Flydigi",
            Transport = "2.4g",
            Note = "controller is asleep or off"
        });
    }

    public static (int Capacity, bool Charging)? ParseFlydigiFrame(byte[] f, int productId)
    {
        ReadOnlySpan<byte> r = (f.Length >= 3 && f[1] == 0x5a && f[2] == 0xa5) ? f.AsSpan(1) : f.AsSpan();
        if (r.Length < 12 || r[0] != 0x5a || r[1] != 0xa5 || r[2] != 0x01) return null;
        int status = r[11] >> 4;
        if (status > 2) return null;
        if (status == 2) return (100, false);
        int mult = productId == 0x2502 ? 10 : 20;
        int level = (r[11] & 0x0f) * mult;
        if (level < 1 || level > 100) return null;
        return (level, status == 1);
    }

    private static byte[] PadToLength(byte[] src, int len)
    {
        if (src.Length >= len) return src;
        var dst = new byte[len];
        Buffer.BlockCopy(src, 0, dst, 0, src.Length);
        return dst;
    }
}
