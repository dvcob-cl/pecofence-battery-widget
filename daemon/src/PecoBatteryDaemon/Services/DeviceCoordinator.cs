using System.Text.Json;
using System.Text.Json.Serialization;
using PecoBatteryDaemon.Models;
using PecoBatteryDaemon.Providers;

namespace PecoBatteryDaemon.Services;

public sealed class PersistedState
{
    [JsonPropertyName("histories")]
    public Dictionary<string, List<HistoryPoint>> Histories { get; set; } = new();

    [JsonPropertyName("devices")]
    public Dictionary<string, DeviceSnapshot> Devices { get; set; } = new();

    [JsonPropertyName("customProfiles")]
    public List<CustomProfile> CustomProfiles { get; set; } = new();
}

public sealed class DeviceCoordinator
{
    private readonly string _dataDir;
    private readonly string _stateFile;
    private readonly BluetoothClassicProvider _btProvider = new();
    private readonly BleGattProvider _bleProvider;
    private readonly WindowsHidBatteryProvider _winHidBatteryProvider = new();
    private readonly HidDriverManager _hidManager = new();
    private readonly UnknownDeviceScanner _scanner;
    private readonly HidActivityMonitor? _activityMonitor;

    private readonly object _lock = new();
    private PersistedState _state = new();
    private HostBatterySnapshot? _hostBattery;
    private long _updatedAtMs;
    private bool _isRefreshing;

    public UnknownDeviceScanner Scanner => _scanner;

    public DeviceCoordinator(string dataDir, HidActivityMonitor? activityMonitor = null)
    {
        _dataDir = dataDir;
        _stateFile = Path.Combine(dataDir, "state.json");
        _bleProvider = new BleGattProvider(dataDir);
        _scanner = new UnknownDeviceScanner(_hidManager);
        _activityMonitor = activityMonitor;
        LoadState();
    }

    public async Task<DevicesResponse> RefreshOnceAsync(CancellationToken ct)
    {
        lock (_lock)
        {
            if (_isRefreshing) return GetSnapshotUnsafe();
            _isRefreshing = true;
        }

        try
        {
            List<CustomProfile> profiles;
            lock (_lock) { profiles = _state.CustomProfiles.ToList(); }

            var btTask = _btProvider.PollAsync(ct);
            var bleTask = _bleProvider.PollAsync(ct);
            var winHidBattTask = _winHidBatteryProvider.PollAsync(ct);
            var hidTask = _hidManager.PollAsync(profiles, ct);
            await Task.WhenAll(btTask, bleTask, winHidBattTask, hidTask);

            var byId = new Dictionary<string, BatteryReading>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in hidTask.Result) byId[r.Id] = r;
            foreach (var r in winHidBattTask.Result)
            {
                if (!byId.TryGetValue(r.Id, out var existing) || existing.Status == "unsupported" || !existing.Capacity.HasValue)
                    byId[r.Id] = r;
            }
            foreach (var r in btTask.Result) byId[r.Id] = r;
            foreach (var r in bleTask.Result) byId[r.Id] = r;
            var allReadings = byId.Values.ToList();

            var hostBat = HostBatteryProvider.Read();
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            lock (_lock)
            {
                var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var r in allReadings)
                {
                    seenIds.Add(r.Id);
                    _state.Histories.TryGetValue(r.Id, out var hist);
                    if (r.Capacity.HasValue && (r.Status == "online" || r.Status == "charging"))
                    {
                        hist = HistoryEstimator.PushSample(hist, r.Capacity.Value, r.Charging == true, now);
                        _state.Histories[r.Id] = hist;
                    }
                    else
                    {
                        hist ??= new List<HistoryPoint>();
                    }

                    _state.Devices.TryGetValue(r.Id, out var prev);
                    bool prevEverReported = prev != null && (prev.HasEverReported || prev.Capacity.HasValue || (hist != null && hist.Count > 0));
                    bool nowOnline = r.Status is "online" or "charging";
                    bool hasEverReported = prevEverReported || nowOnline;

                    long lastSeen = nowOnline ? now : (prev?.LastSeenAt ?? now);
                    string effectiveStatus = ResolveEffectiveStatus(r.Status, r.IsConfirmedOff, hasEverReported, r.Kind, lastSeen, now);

                    long? liveAct = _activityMonitor?.GetLastActivityMs(r.Id);
                    long? lastActivityAt = (liveAct.HasValue && prev?.LastActivityAt.HasValue == true)
                        ? Math.Max(liveAct.Value, prev.LastActivityAt.Value)
                        : (liveAct ?? prev?.LastActivityAt);
                    string connState = ResolveConnectionState(effectiveStatus, lastActivityAt, now);

                    int? effectiveCap = r.Capacity ?? prev?.Capacity;
                    bool? effectiveChg = r.Charging ?? prev?.Charging;
                    var safeHist = hist ?? new List<HistoryPoint>();
                    var (drain, eta, lastCharged) = HistoryEstimator.Estimate(safeHist, effectiveCap, effectiveChg ?? false);

                    string? diagnostic = null;
                    if (effectiveStatus == "unsupported")
                    {
                        diagnostic = connState == "active"
                            ? $"已确认该设备正在实时输入（活跃），当前 2.4G 接收器未开放电量查询接口；若支持三模可切换蓝牙模式读取电量，或用 30 秒扫描探测"
                            : (string.IsNullOrWhiteSpace(r.Note)
                                ? "仅检测到无线接收器且近期无输入活动，可能未开机或未开放电量接口"
                                : $"{r.Note}（若设备已开机输入但仍无电量，可切蓝牙模式或运行 30 秒扫描）");
                    }

                    _state.Devices[r.Id] = new DeviceSnapshot
                    {
                        Id = r.Id,
                        Name = string.IsNullOrWhiteSpace(r.Name) ? (prev?.Name ?? r.Id) : r.Name,
                        Vendor = string.IsNullOrWhiteSpace(r.Vendor) ? (prev?.Vendor ?? "") : r.Vendor,
                        Kind = r.Kind,
                        Transport = r.Transport,
                        Driver = r.Driver,
                        Capacity = effectiveCap,
                        Charging = effectiveChg,
                        Status = effectiveStatus,
                        HasEverReported = hasEverReported,
                        ConnectionState = connState,
                        LastActivityAt = lastActivityAt,
                        LastSeenAt = lastSeen,
                        ReadingAgeSec = Math.Max(0, (int)((now - lastSeen) / 1000)),
                        DrainRatePerHour = drain,
                        EstimatedMinutesLeft = eta,
                        LastChargedAt = lastCharged,
                        Sparkline = HistoryEstimator.BuildSparkline(safeHist),
                        Note = r.Note,
                        Diagnostic = diagnostic
                    };
                }

                // 未在本次枚举到的历史设备：从未成功汇报过电量的 unsupported 或已被移除的纯底座类设备直接清理，其余标 offline
                var toRemove = new List<string>();
                foreach (var (id, dev) in _state.Devices)
                {
                    if (!seenIds.Contains(id))
                    {
                        if (!dev.HasEverReported && (dev.Status == "unsupported" || dev.Name.Contains("CD2", StringComparison.OrdinalIgnoreCase)))
                        {
                            toRemove.Add(id);
                        }
                        else
                        {
                            dev.Status = "offline";
                            dev.ConnectionState = "disconnected";
                            dev.ReadingAgeSec = Math.Max(0, (int)((now - dev.LastSeenAt) / 1000));
                        }
                    }
                }
                foreach (var id in toRemove)
                {
                    _state.Devices.Remove(id);
                }

                _hostBattery = hostBat;
                _updatedAtMs = now;
                SaveStateUnsafe();
                return GetSnapshotUnsafe();
            }
        }
        finally
        {
            lock (_lock) { _isRefreshing = false; }
        }
    }

    public DevicesResponse GetSnapshot()
    {
        lock (_lock)
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            foreach (var dev in _state.Devices.Values)
            {
                long? liveAct = _activityMonitor?.GetLastActivityMs(dev.Id);
                if (liveAct.HasValue && (!dev.LastActivityAt.HasValue || liveAct.Value > dev.LastActivityAt.Value))
                {
                    dev.LastActivityAt = liveAct.Value;
                }
                dev.ConnectionState = ResolveConnectionState(dev.Status, dev.LastActivityAt, now);
                if (dev.Status == "unsupported" && dev.ConnectionState == "active")
                {
                    dev.Diagnostic = "已确认该设备正在实时输入（活跃），当前 2.4G 接收器未开放电量查询接口；若支持三模可切换蓝牙模式读取电量，或用 30 秒扫描探测";
                }
                dev.ReadingAgeSec = Math.Max(0, (int)((now - dev.LastSeenAt) / 1000));
            }
            return GetSnapshotUnsafe();
        }
    }

    public static string ResolveConnectionState(string effectiveStatus, long? lastActivityAtMs, long nowMs)
    {
        if (effectiveStatus is "online" or "charging") return "connected";
        if (effectiveStatus == "asleep") return "asleep";
        if (effectiveStatus == "offline") return "disconnected";
        if (effectiveStatus == "unsupported")
        {
            const long ActiveWindowMs = 600_000L; // 10 分钟内有真实按键/移动输入
            if (lastActivityAtMs.HasValue && (nowMs - lastActivityAtMs.Value) <= ActiveWindowMs)
                return "active";
            return "dongle_idle";
        }
        return "disconnected";
    }

    public static string ResolveEffectiveStatus(
        string rawStatus, bool isConfirmedOff, bool hasEverReported, string kind, long lastOnlineAtMs, long nowMs)
    {
        if (rawStatus is "online" or "charging") return rawStatus;
        if (rawStatus == "unsupported") return "unsupported";

        const long NapGraceMs = 120_000L;
        bool isHeadset = string.Equals(kind, "headset", StringComparison.OrdinalIgnoreCase);

        if (isConfirmedOff)
        {
            if (!isHeadset && hasEverReported && (nowMs - lastOnlineAtMs) < NapGraceMs)
                return "online";
            return "asleep";
        }

        // 未确认关机（纯无应答/协议不匹配）：从未成功上报过电量的设备不伪装为休眠，而是标记为 unsupported
        if (!hasEverReported)
            return "unsupported";

        if (!isHeadset && (nowMs - lastOnlineAtMs) < NapGraceMs)
            return "online";

        return "asleep";
    }

    private DevicesResponse GetSnapshotUnsafe() => new()
    {
        UpdatedAt = _updatedAtMs,
        Devices = _state.Devices.Values
            .OrderByDescending(d => d.Status is "online" or "charging" ? 4 : (d.Status == "unsupported" && d.ConnectionState == "active") ? 3 : d.Status == "asleep" ? 2 : d.Status == "unsupported" ? 1 : 0)
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToList(),
        HostBattery = _hostBattery
    };

    public DeviceHistoryResponse? GetHistory(string id, string range)
    {
        lock (_lock)
        {
            if (!_state.Devices.TryGetValue(id, out var dev)) return null;
            _state.Histories.TryGetValue(id, out var pts);
            pts ??= new List<HistoryPoint>();
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var filtered = HistoryEstimator.FilterByRange(pts, range, now);
            var (drain, eta, lastCharged) = HistoryEstimator.Estimate(pts, dev.Capacity, dev.Charging);

            return new DeviceHistoryResponse
            {
                Id = id,
                Range = string.Equals(range, "7d", StringComparison.OrdinalIgnoreCase) ? "7d" : "24h",
                Points = filtered,
                DrainPerHour = drain,
                EtaMinutes = eta,
                LastChargedAt = lastCharged
            };
        }
    }

    public IReadOnlyList<CustomProfile> GetProfiles()
    {
        lock (_lock) { return _state.CustomProfiles.ToList(); }
    }

    public CustomProfile SaveCalibratedProfile(CalibrateRequest req)
    {
        int scaleMin = req.ScaleMin;
        int scaleMax = req.ScaleMax;

        // 若用户直接填写了当前实际电量且原始值不成比例，按 0..raw*(100/actual) 推导上限
        if (req.ActualPercent.HasValue && req.ActualPercent.Value is > 0 and <= 100 && req.RawValue > 0)
        {
            scaleMin = 0;
            scaleMax = Math.Max(1, (int)Math.Round(req.RawValue * 100.0 / req.ActualPercent.Value));
        }

        string id = $"custom:{req.VendorId:x4}:{req.ProductId:x4}";
        var profile = new CustomProfile
        {
            Id = id,
            Name = string.IsNullOrWhiteSpace(req.Name) ? $"Custom Device {req.VendorId:X4}:{req.ProductId:X4}" : req.Name.Trim(),
            Kind = string.IsNullOrWhiteSpace(req.Kind) ? "other" : req.Kind,
            VendorId = req.VendorId,
            ProductId = req.ProductId,
            UsagePage = req.UsagePage,
            Usage = req.Usage,
            ReportKind = req.ReportKind,
            ReportId = req.ReportId,
            ReadLength = Math.Max(2, req.ReadLength),
            ByteOffset = req.ByteOffset,
            ScaleMin = scaleMin,
            ScaleMax = scaleMax
        };

        lock (_lock)
        {
            _state.CustomProfiles.RemoveAll(p => p.Id == id);
            _state.CustomProfiles.Add(profile);
            SaveStateUnsafe();
        }
        return profile;
    }

    public bool DeleteProfile(string id)
    {
        lock (_lock)
        {
            int removed = _state.CustomProfiles.RemoveAll(p => p.Id == id);
            if (removed > 0)
            {
                _state.Devices.Remove(id);
                SaveStateUnsafe();
                return true;
            }
            return false;
        }
    }

    private void LoadState()
    {
        try
        {
            if (!File.Exists(_stateFile)) return;
            var json = File.ReadAllText(_stateFile);
            _state = JsonSerializer.Deserialize<PersistedState>(json) ?? new PersistedState();
        }
        catch
        {
            _state = new PersistedState();
        }
    }

    private void SaveStateUnsafe()
    {
        try
        {
            Directory.CreateDirectory(_dataDir);
            var tmp = _stateFile + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_state));
            File.Move(tmp, _stateFile, overwrite: true);
        }
        catch { /* 忽略持久化写入瞬间冲突 */ }
    }
}
