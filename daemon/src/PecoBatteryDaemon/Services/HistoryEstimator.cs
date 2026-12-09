// MIT License - Adapted from battery-hub/battery-hub history.js
using PecoBatteryDaemon.Models;

namespace PecoBatteryDaemon.Services;

public static class HistoryEstimator
{
    public const int MaxPoints = 300;
    public const long MaxAgeMs = 7L * 24 * 60 * 60 * 1000;
    public const long MinGapMs = 20L * 60 * 1000;

    public static List<HistoryPoint> PushSample(List<HistoryPoint>? existing, int capacity, bool charging, long nowMs)
    {
        var hist = existing != null ? new List<HistoryPoint>(existing) : new List<HistoryPoint>();
        var last = hist.Count > 0 ? hist[^1] : null;
        int chFlag = charging ? 1 : 0;

        if (last == null || last.Capacity != capacity || last.Charging != chFlag || (nowMs - last.TimestampMs) >= MinGapMs)
        {
            hist.Add(new HistoryPoint
            {
                TimestampMs = nowMs,
                Capacity = Math.Clamp(capacity, 0, 100),
                Charging = chFlag
            });
        }

        long cutoff = nowMs - MaxAgeMs;
        var pruned = hist.Where(p => p.TimestampMs >= cutoff).ToList();
        if (pruned.Count > MaxPoints)
        {
            pruned = pruned.GetRange(pruned.Count - MaxPoints, MaxPoints);
        }
        return pruned;
    }

    public static List<HistoryPoint> FilterByRange(IReadOnlyList<HistoryPoint> points, string range, long nowMs)
    {
        long spanMs = string.Equals(range, "7d", StringComparison.OrdinalIgnoreCase)
            ? MaxAgeMs
            : 24L * 60 * 60 * 1000;
        long cutoff = nowMs - spanMs;
        return points.Where(p => p.TimestampMs >= cutoff).ToList();
    }

    public static (double? DrainPerHour, int? EtaMinutes, long? LastChargedAt) Estimate(
        IReadOnlyList<HistoryPoint> points, int? currentCapacity, bool? currentCharging)
    {
        if (points.Count == 0) return (null, null, null);

        long? lastCharged = null;
        for (int i = points.Count - 1; i >= 0; i--)
        {
            if (points[i].Charging == 1 || points[i].Capacity >= 98)
            {
                lastCharged = points[i].TimestampMs;
                break;
            }
        }

        if (currentCharging == true || currentCapacity == null)
            return (null, null, lastCharged);

        // 寻找最近一段连续未充电区间的起始点
        int startIdx = points.Count - 1;
        while (startIdx > 0 && points[startIdx - 1].Charging == 0)
        {
            // 若电量大幅上升（>= 8%）说明中间可能充过电，截断窗口
            if (points[startIdx].Capacity - points[startIdx - 1].Capacity >= 8) break;
            startIdx--;
        }

        var window = points.Skip(startIdx).ToList();
        if (window.Count < 2) return (null, null, lastCharged);

        long spanMs = window[^1].TimestampMs - window[0].TimestampMs;
        if (spanMs < 15 * 60 * 1000) return (null, null, lastCharged);

        // 简单线性回归计算每小时掉电速率
        double t0 = window[0].TimestampMs;
        double sumX = 0, sumY = 0, sumXX = 0, sumXY = 0;
        foreach (var p in window)
        {
            double x = (p.TimestampMs - t0) / 3600000.0; // hours
            double y = p.Capacity;
            sumX += x;
            sumY += y;
            sumXX += x * x;
            sumXY += x * y;
        }
        int n = window.Count;
        double denom = n * sumXX - sumX * sumX;
        if (Math.Abs(denom) < 1e-9) return (null, null, lastCharged);

        double slope = (n * sumXY - sumX * sumY) / denom; // % per hour
        double drain = -slope;
        if (drain <= 0.05) return (null, null, lastCharged);

        drain = Math.Round(drain, 2);
        int etaMin = (int)Math.Clamp(Math.Round((currentCapacity.Value / drain) * 60.0), 1, 99999);
        return (drain, etaMin, lastCharged);
    }

    public static List<int> BuildSparkline(IReadOnlyList<HistoryPoint> points, int maxPoints = 16)
    {
        if (points.Count == 0) return new List<int>();
        if (points.Count <= maxPoints) return points.Select(p => p.Capacity).ToList();

        var result = new List<int>(maxPoints);
        double step = (double)(points.Count - 1) / (maxPoints - 1);
        for (int i = 0; i < maxPoints; i++)
        {
            int idx = Math.Clamp((int)Math.Round(i * step), 0, points.Count - 1);
            result.Add(points[idx].Capacity);
        }
        return result;
    }
}
