using System.Collections.Concurrent;
using PecoBatteryDaemon.Models;
using PecoBatteryDaemon.Native;
using PecoBatteryDaemon.Providers;

namespace PecoBatteryDaemon.Services;

/// <summary>
/// 未知设备 30 秒扫描器：在扫描窗口内探测未内置驱动的无线 HID 通道，
/// 捕获数值位于 1..100（或发生变化）的 Feature / Input 字节偏移作为候选电量字段。
/// </summary>
public sealed class UnknownDeviceScanner
{
    private readonly HidDriverManager _hidManager;
    private readonly object _gate = new();
    private CancellationTokenSource? _cts;
    private string? _sessionId;
    private DateTime _endsAtUtc;
    private int _probedDevices;
    private readonly ConcurrentDictionary<string, ScanCandidate> _candidates = new();

    public UnknownDeviceScanner(HidDriverManager hidManager)
    {
        _hidManager = hidManager;
    }

    public (string SessionId, int DurationSec) StartScan(IReadOnlyList<CustomProfile> existingProfiles, int durationSec = 30)
    {
        lock (_gate)
        {
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = new CancellationTokenSource(TimeSpan.FromSeconds(durationSec));
            _sessionId = Guid.NewGuid().ToString("N")[..12];
            _endsAtUtc = DateTime.UtcNow.AddSeconds(durationSec);
            _probedDevices = 0;
            _candidates.Clear();

            var token = _cts.Token;
            var targets = _hidManager.GetUnrecognizedVendorDevices(existingProfiles);
            _probedDevices = targets.Count;
            _ = Task.Run(() => RunScanLoopAsync(targets, token), token);
            return (_sessionId, durationSec);
        }
    }

    public ScanStatusResponse GetStatus()
    {
        lock (_gate)
        {
            int rem = Math.Max(0, (int)Math.Ceiling((_endsAtUtc - DateTime.UtcNow).TotalSeconds));
            bool active = _cts != null && !_cts.IsCancellationRequested && rem > 0;
            return new ScanStatusResponse
            {
                Active = active,
                SessionId = _sessionId,
                RemainingSec = active ? rem : 0,
                ProbedDevices = _probedDevices,
                Candidates = _candidates.Values
                    .OrderByDescending(c => c.ObservedValues.Count)
                    .ThenBy(c => c.VendorId)
                    .ThenBy(c => c.ByteOffset)
                    .Take(40)
                    .ToList()
            };
        }
    }

    private async Task RunScanLoopAsync(List<HidLogicalDevice> targets, CancellationToken ct)
    {
        var baselines = new Dictionary<string, byte[]>();

        while (!ct.IsCancellationRequested)
        {
            foreach (var dev in targets)
            {
                if (ct.IsCancellationRequested) break;
                foreach (var ch in dev.Channels.Where(c => c.UsagePage >= 0xff00 || c.FeatureReportLength > 0))
                {
                    if (ct.IsCancellationRequested) break;
                    try
                    {
                        using var handle = HidDeviceSession.OpenReadWrite(ch.Path);
                        if (handle == null) continue;

                        if (ch.FeatureReportLength > 1)
                        {
                            int len = Math.Max(2, ch.FeatureReportLength);
                            foreach (byte rid in new byte[] { 0x00, 0x01, 0x06, 0x07 })
                            {
                                var frame = HidDeviceSession.GetFeatureReport(handle, rid, len);
                                if (frame != null)
                                    InspectFrame(dev, ch, "feature", rid, len, frame, baselines);
                            }
                        }

                        if (ch.InputReportLength > 1)
                        {
                            var frame = HidDeviceSession.ReadInputReport(handle, Math.Max(64, ch.InputReportLength), 60);
                            if (frame != null && frame.Length > 1)
                                InspectFrame(dev, ch, "input", frame[0], frame.Length, frame, baselines);
                        }
                    }
                    catch { /* 跳过不可读通道 */ }
                }
            }

            try { await Task.Delay(700, ct); }
            catch (OperationCanceledException) { break; }
        }
    }

    private void InspectFrame(
        HidLogicalDevice dev, HidChannelInfo ch, string kind, byte reportId, int readLen,
        byte[] frame, Dictionary<string, byte[]> baselines)
    {
        string baseKey = $"{ch.Path}|{kind}|{reportId}";
        baselines.TryGetValue(baseKey, out var baseline);
        if (baseline == null) baselines[baseKey] = frame.ToArray();

        for (int idx = 1; idx < Math.Min(frame.Length, 32); idx++)
        {
            byte val = frame[idx];
            bool changed = baseline != null && idx < baseline.Length && baseline[idx] != val;
            bool inPercentRange = val >= 5 && val <= 100;
            if (!changed && !inPercentRange) continue;

            string cid = $"{dev.VendorId:x4}:{dev.ProductId:x4}:{ch.UsagePage:x4}:{kind}:{reportId}:{idx}";
            var cand = _candidates.GetOrAdd(cid, _ => new ScanCandidate
            {
                CandidateId = cid,
                DeviceKey = $"hid:{dev.VendorId:x4}:{dev.ProductId:x4}",
                Name = string.IsNullOrWhiteSpace(dev.Product) ? $"USB HID {dev.VendorId:X4}:{dev.ProductId:X4}" : dev.Product,
                VendorId = dev.VendorId,
                ProductId = dev.ProductId,
                UsagePage = ch.UsagePage,
                Usage = ch.Usage,
                ReportKind = kind,
                ReportId = reportId,
                ReadLength = readLen,
                ByteOffset = idx,
                RawValue = val
            });

            cand.RawValue = val;
            lock (cand.ObservedValues)
            {
                if (!cand.ObservedValues.Contains(val) && cand.ObservedValues.Count < 8)
                    cand.ObservedValues.Add(val);
            }
        }
    }
}
