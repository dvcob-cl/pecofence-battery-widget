// MIT License - Adapted from battery-hub/battery-hub generic.js & scale.js
using PecoBatteryDaemon.Models;
using PecoBatteryDaemon.Native;

namespace PecoBatteryDaemon.Drivers;

public static class GenericCalibratedDriver
{
    public static int? MapRawToPercent(int raw, int scaleMin, int scaleMax)
    {
        if (scaleMax == scaleMin) return null;
        double ratio = (double)(raw - scaleMin) / (scaleMax - scaleMin);
        int pct = (int)Math.Round(ratio * 100.0);
        if (pct < 0 || pct > 100) return Math.Clamp(pct, 0, 100);
        return pct;
    }

    public static async Task<HidDriverOutcome> ReadProfileAsync(
        HidLogicalDevice device, CustomProfile profile, CancellationToken ct)
    {
        var ch = device.Channels.FirstOrDefault(c =>
            c.UsagePage == profile.UsagePage && (profile.Usage == 0 || c.Usage == profile.Usage));
        if (ch == null)
        {
            return new HidDriverOutcome
            {
                IsAsleepOrOff = true,
                DisplayName = profile.Name,
                Kind = profile.Kind,
                Vendor = "Custom",
                Transport = "2.4g",
                Note = "channel unavailable"
            };
        }

        using var handle = HidDeviceSession.OpenReadWrite(ch.Path);
        if (handle == null)
        {
            return new HidDriverOutcome
            {
                IsAsleepOrOff = true,
                DisplayName = profile.Name,
                Kind = profile.Kind,
                Vendor = "Custom",
                Note = "cannot open"
            };
        }

        if (string.Equals(profile.ReportKind, "feature", StringComparison.OrdinalIgnoreCase))
        {
            var raw = HidDeviceSession.GetFeatureReport(handle, (byte)profile.ReportId, Math.Max(2, profile.ReadLength));
            if (raw != null && profile.ByteOffset < raw.Length)
            {
                int val = raw[profile.ByteOffset];
                if (val == 0 && profile.ScaleMin == 0)
                {
                    return new HidDriverOutcome { IsAsleepOrOff = true, DisplayName = profile.Name, Kind = profile.Kind, Vendor = "Custom", Note = "zero reading" };
                }
                var pct = MapRawToPercent(val, profile.ScaleMin, profile.ScaleMax);
                if (pct.HasValue)
                {
                    return new HidDriverOutcome
                    {
                        Success = true,
                        Capacity = pct.Value,
                        Charging = false,
                        DisplayName = profile.Name,
                        Kind = profile.Kind,
                        Vendor = "Custom",
                        Transport = "2.4g"
                    };
                }
            }
        }
        else
        {
            if (profile.Trigger != null && profile.Trigger.Length > 0)
                HidDeviceSession.WriteOutputReport(handle, profile.Trigger, 200);

            var deadline = DateTime.UtcNow.AddMilliseconds(1800);
            while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
            {
                var f = HidDeviceSession.ReadInputReport(handle, Math.Max(64, ch.InputReportLength), 120);
                if (f != null && f[0] == (byte)profile.ReportId && profile.ByteOffset < f.Length)
                {
                    var pct = MapRawToPercent(f[profile.ByteOffset], profile.ScaleMin, profile.ScaleMax);
                    if (pct.HasValue)
                    {
                        return new HidDriverOutcome
                        {
                            Success = true,
                            Capacity = pct.Value,
                            Charging = false,
                            DisplayName = profile.Name,
                            Kind = profile.Kind,
                            Vendor = "Custom",
                            Transport = "2.4g"
                        };
                    }
                }
                await Task.Delay(30, ct);
            }
        }

        return new HidDriverOutcome
        {
            IsAsleepOrOff = true,
            DisplayName = profile.Name,
            Kind = profile.Kind,
            Vendor = "Custom",
            Transport = "2.4g",
            Note = "timeout"
        };
    }
}
