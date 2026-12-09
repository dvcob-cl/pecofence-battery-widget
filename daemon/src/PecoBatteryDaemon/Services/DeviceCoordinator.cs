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
    private readonly HidDriverManager _hidManager = new();
    private readonly UnknownDeviceScanner _scanner;

    private readonly object _lock = new();
    private PersistedState _state = new();
    private HostBatterySnapshot? _hostBattery;
    private long _updatedAtMs;
    private bool _isRefreshing;

    public UnknownDeviceScanner Scanner => _scanner;

    public DeviceCoordinator(string dataDir)
    {
        _dataDir = dataDir;
        _stateFile = Path.Combine(dataDir, "state.json");
        _bleProvider = new BleGattProvider(dataDir);
        _scanner = new UnknownDeviceScanner(_hidManager);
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
            var hidTask = _hidManager.PollAsync(profiles, ct);
            await Task.WhenAll(btTask, bleTask, hidTask);

            var allReadings = new List<BatteryReading>();
            allReadings.AddRange(btTask.Result);
            allReadings.AddRange(bleTask.Result);
            allReadings.AddRange(hidTask.Result);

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
                    int? effectiveCap = r.Capacity ?? prev?.Capacity;
                    bool? effectiveChg = r.Charging ?? prev?.Charging;
                    long lastSeen = (r.Status == "online" || r.Status == "charging") ? now : (prev?.LastSeenAt ?? now);

                    var (drain, eta, lastCharged) = HistoryEstimator.Estimate(hist, effectiveCap, r.Charging ?? false);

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
                        Status = r.Status,
                        LastSeenAt = lastSeen,
                        ReadingAgeSec = Math.Max(0, (int)((now - lastSeen) / 1000)),
                        DrainRatePerHour = drain,
                        EstimatedMinutesLeft = eta,
                        LastChargedAt = lastCharged,
                        Sparkline = HistoryEstimator.BuildSparkline(hist),
                        Note = r.Note
                    };
                }

                // 未在本次枚举到的历史设备标记为 offline
                foreach (var (id, dev) in _state.Devices)
                {
                    if (!seenIds.Contains(id))
                    {
                        dev.Status = "offline";
                        dev.ReadingAgeSec = Math.Max(0, (int)((now - dev.LastSeenAt) / 1000));
                    }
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
                dev.ReadingAgeSec = Math.Max(0, (int)((now - dev.LastSeenAt) / 1000));
            }
            return GetSnapshotUnsafe();
        }
    }

    private DevicesResponse GetSnapshotUnsafe() => new()
    {
        UpdatedAt = _updatedAtMs,
        Devices = _state.Devices.Values
            .OrderByDescending(d => d.Status is "online" or "charging" ? 2 : d.Status == "asleep" ? 1 : 0)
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
