#pragma once
#include "providers.hpp"
#include <future>
#include <fstream>
#include <sstream>

namespace peco {

// ===========================================================================
// 1. HistoryEstimator (7 天 / 300 点 / 20 min 去重 / 线性回归续航估算)
// ===========================================================================
class HistoryEstimator {
public:
    static constexpr size_t MaxPoints = 300;
    static constexpr int64_t MaxAgeMs = 7LL * 24 * 60 * 60 * 1000;
    static constexpr int64_t MinGapMs = 20LL * 60 * 1000;

    static std::vector<HistoryPoint> PushSample(const std::vector<HistoryPoint>& existing, int capacity, bool charging, int64_t nowMs) {
        std::vector<HistoryPoint> hist = existing;
        int chFlag = charging ? 1 : 0;
        if (hist.empty() || hist.back().c != capacity || hist.back().ch != chFlag || (nowMs - hist.back().t) >= MinGapMs) {
            hist.push_back(HistoryPoint{nowMs, std::clamp(capacity, 0, 100), chFlag});
        }
        int64_t cutoff = nowMs - MaxAgeMs;
        std::vector<HistoryPoint> pruned;
        pruned.reserve(hist.size());
        for (const auto& p : hist) if (p.t >= cutoff) pruned.push_back(p);
        if (pruned.size() > MaxPoints) {
            pruned.erase(pruned.begin(), pruned.end() - static_cast<ptrdiff_t>(MaxPoints));
        }
        return pruned;
    }

    static std::vector<HistoryPoint> FilterByRange(const std::vector<HistoryPoint>& points, const std::string& range, int64_t nowMs) {
        int64_t spanMs = (ToLowerAscii(range) == "7d") ? MaxAgeMs : (24LL * 60 * 60 * 1000);
        int64_t cutoff = nowMs - spanMs;
        std::vector<HistoryPoint> out;
        for (const auto& p : points) if (p.t >= cutoff) out.push_back(p);
        return out;
    }

    struct EstResult {
        std::optional<double> drainPerHour;
        std::optional<int> etaMinutes;
        std::optional<int64_t> lastChargedAt;
    };

    static EstResult Estimate(const std::vector<HistoryPoint>& points, std::optional<int> currentCap, std::optional<bool> currentCharging) {
        EstResult res;
        if (points.empty()) return res;

        for (size_t i = points.size(); i-- > 0;) {
            if (points[i].ch == 1 || points[i].c >= 98) {
                res.lastChargedAt = points[i].t;
                break;
            }
        }

        if (currentCharging == true || !currentCap.has_value()) return res;

        size_t startIdx = points.size() - 1;
        while (startIdx > 0 && points[startIdx - 1].ch == 0) {
            if (points[startIdx].c - points[startIdx - 1].c >= 8) break;
            startIdx--;
        }
        if (points.size() - startIdx < 2) return res;

        int64_t spanMs = points.back().t - points[startIdx].t;
        if (spanMs < 15LL * 60 * 1000) return res;

        double t0 = static_cast<double>(points[startIdx].t);
        double sumX = 0, sumY = 0, sumXX = 0, sumXY = 0;
        size_t n = points.size() - startIdx;
        for (size_t i = startIdx; i < points.size(); i++) {
            double x = (static_cast<double>(points[i].t) - t0) / 3600000.0;
            double y = static_cast<double>(points[i].c);
            sumX += x; sumY += y; sumXX += x * x; sumXY += x * y;
        }
        double denom = static_cast<double>(n) * sumXX - sumX * sumX;
        if (std::abs(denom) < 1e-9) return res;
        double slope = (static_cast<double>(n) * sumXY - sumX * sumY) / denom;
        double drain = -slope;
        if (drain <= 0.05) return res;

        drain = std::round(drain * 100.0) / 100.0;
        int etaMin = std::clamp(static_cast<int>(std::lround((static_cast<double>(*currentCap) / drain) * 60.0)), 1, 99999);
        res.drainPerHour = drain;
        res.etaMinutes = etaMin;
        return res;
    }

    static std::vector<int> BuildSparkline(const std::vector<HistoryPoint>& points, size_t maxPoints = 16) {
        std::vector<int> out;
        if (points.empty()) return out;
        if (points.size() <= maxPoints) {
            for (const auto& p : points) out.push_back(p.c);
            return out;
        }
        double step = static_cast<double>(points.size() - 1) / static_cast<double>(maxPoints - 1);
        for (size_t i = 0; i < maxPoints; i++) {
            size_t idx = std::min<size_t>(points.size() - 1, static_cast<size_t>(std::lround(i * step)));
            out.push_back(points[idx].c);
        }
        return out;
    }
};

// ===========================================================================
// 2. UnknownDeviceScanner (未知设备 30 秒扫描校准器)
// ===========================================================================
class UnknownDeviceScanner {
    HidDriverManager& _hidManager;
    std::mutex _mu;
    std::thread _worker;
    std::atomic<bool> _cancel{false};
    std::string _sessionId;
    int64_t _endsAtMs = 0;
    int _probedDevices = 0;
    std::map<std::string, ScanCandidate> _candidates;

    struct CandTrack { ScanCandidate cand; std::vector<int> observed; };
    std::map<std::string, CandTrack> _tracks;

public:
    explicit UnknownDeviceScanner(HidDriverManager& mgr) : _hidManager(mgr) {}
    ~UnknownDeviceScanner() { Stop(); }

    void Stop() {
        _cancel = true;
        if (_worker.joinable()) _worker.join();
    }

    std::pair<std::string, int> StartScan(const std::vector<CustomProfile>& profiles, int durationSec = 30) {
        Stop();
        std::lock_guard<std::mutex> lk(_mu);
        _cancel = false;
        char sid[24];
        std::snprintf(sid, sizeof(sid), "%llx", static_cast<unsigned long long>(NowUnixMs()));
        _sessionId = sid;
        _endsAtMs = NowUnixMs() + static_cast<int64_t>(durationSec) * 1000LL;
        _tracks.clear();

        auto targets = _hidManager.GetUnrecognizedVendorDevices(profiles);
        _probedDevices = static_cast<int>(targets.size());
        int64_t endsAt = _endsAtMs;
        _worker = std::thread([this, targets, endsAt]() { RunLoop(targets, endsAt); });
        return {_sessionId, durationSec};
    }

    std::string GetStatusJson() {
        std::lock_guard<std::mutex> lk(_mu);
        int64_t now = NowUnixMs();
        int rem = static_cast<int>(std::max<int64_t>(0, (_endsAtMs - now + 999) / 1000));
        bool active = !_cancel && rem > 0;
        std::vector<const CandTrack*> list;
        for (const auto& [k, v] : _tracks) list.push_back(&v);
        std::sort(list.begin(), list.end(), [](const CandTrack* a, const CandTrack* b) {
            if (a->observed.size() != b->observed.size()) return a->observed.size() > b->observed.size();
            return a->cand.changeCount > b->cand.changeCount;
        });
        if (list.size() > 40) list.resize(40);

        std::string out = "{\"active\":";
        out += active ? "true" : "false";
        out += ",\"sessionId\":" + (_sessionId.empty() ? std::string("null") : JsonEscape(_sessionId));
        out += ",\"remainingSec\":" + std::to_string(active ? rem : 0);
        out += ",\"probedDevices\":" + std::to_string(_probedDevices);
        out += ",\"candidates\":[";
        for (size_t i = 0; i < list.size(); i++) {
            if (i > 0) out.push_back(',');
            const auto& c = list[i]->cand;
            out += "{";
            out += "\"candidateId\":" + JsonEscape(Hex4Lower(c.vendorId) + ":" + Hex4Lower(c.productId) + ":" + Hex4Lower(c.usagePage) + ":" + c.reportKind + ":" + std::to_string(c.reportId) + ":" + std::to_string(c.byteOffset));
            out += ",\"deviceKey\":" + JsonEscape("hid:" + Hex4Lower(c.vendorId) + ":" + Hex4Lower(c.productId));
            out += ",\"name\":" + JsonEscape(c.deviceName);
            out += ",\"vendorId\":" + std::to_string(c.vendorId);
            out += ",\"productId\":" + std::to_string(c.productId);
            out += ",\"usagePage\":" + std::to_string(c.usagePage);
            out += ",\"usage\":" + std::to_string(c.usage);
            out += ",\"reportKind\":" + JsonEscape(c.reportKind);
            out += ",\"reportId\":" + std::to_string(c.reportId);
            out += ",\"readLength\":" + std::to_string(c.readLength);
            out += ",\"byteOffset\":" + std::to_string(c.byteOffset);
            out += ",\"rawValue\":" + std::to_string(c.latestRaw);
            out += ",\"observedValues\":[";
            for (size_t j = 0; j < list[i]->observed.size(); j++) {
                if (j > 0) out.push_back(',');
                out += std::to_string(list[i]->observed[j]);
            }
            out += "]}";
        }
        out += "]}";
        return out;
    }

private:
    void RunLoop(const std::vector<HidLogicalDevice>& targets, int64_t endsAtMs) {
        std::map<std::string, std::vector<uint8_t>> baselines;
        while (!_cancel && NowUnixMs() < endsAtMs) {
            for (const auto& dev : targets) {
                if (_cancel || NowUnixMs() >= endsAtMs) break;
                for (const auto& ch : dev.channels) {
                    if (_cancel || NowUnixMs() >= endsAtMs) break;
                    if (ch.usagePage < 0xff00 && ch.featureReportLength == 0) continue;
                    auto h = HidDeviceSession::OpenReadWrite(ch.path);
                    if (!h.IsValid()) continue;
                    if (ch.featureReportLength > 1) {
                        int len = std::max(2, ch.featureReportLength);
                        for (uint8_t rid : {0x00, 0x01, 0x06, 0x07}) {
                            auto f = HidDeviceSession::GetFeatureReport(h.Get(), rid, len);
                            if (f.has_value()) InspectFrame(dev, ch, "feature", rid, len, *f, baselines);
                        }
                    }
                    if (ch.inputReportLength > 1) {
                        auto f = HidDeviceSession::ReadInputReport(h.Get(), std::max(64, ch.inputReportLength), 60);
                        if (f.has_value() && f->size() > 1) InspectFrame(dev, ch, "input", (*f)[0], static_cast<int>(f->size()), *f, baselines);
                    }
                }
            }
            for (int i = 0; i < 7 && !_cancel && NowUnixMs() < endsAtMs; i++) Sleep(100);
        }
    }

    void InspectFrame(const HidLogicalDevice& dev, const HidChannelInfo& ch, const std::string& kind, uint8_t rid, int readLen,
                      const std::vector<uint8_t>& frame, std::map<std::string, std::vector<uint8_t>>& baselines) {
        std::string bkey = WideToUtf8(ch.path.c_str()) + "|" + kind + "|" + std::to_string(rid);
        auto it = baselines.find(bkey);
        if (it == baselines.end()) {
            baselines[bkey] = frame;
            it = baselines.find(bkey);
        }
        const auto& base = it->second;
        size_t lim = std::min<size_t>(frame.size(), 32);
        std::lock_guard<std::mutex> lk(_mu);
        for (size_t idx = 1; idx < lim; idx++) {
            uint8_t val = frame[idx];
            bool changed = idx < base.size() && base[idx] != val;
            bool inPct = val >= 5 && val <= 100;
            if (!changed && !inPct) continue;
            std::string cid = Hex4Lower(dev.vendorId) + ":" + Hex4Lower(dev.productId) + ":" + Hex4Lower(ch.usagePage) + ":" + kind + ":" + std::to_string(rid) + ":" + std::to_string(idx);
            auto& tr = _tracks[cid];
            if (tr.observed.empty()) {
                tr.cand.vendorId = dev.vendorId;
                tr.cand.productId = dev.productId;
                tr.cand.deviceName = dev.product.empty() ? ("USB HID " + Hex4Upper(dev.vendorId) + ":" + Hex4Upper(dev.productId)) : dev.product;
                tr.cand.usagePage = ch.usagePage;
                tr.cand.usage = ch.usage;
                tr.cand.reportKind = kind;
                tr.cand.reportId = rid;
                tr.cand.readLength = readLen;
                tr.cand.byteOffset = static_cast<int>(idx);
                tr.cand.minRaw = val;
                tr.cand.maxRaw = val;
            }
            tr.cand.latestRaw = val;
            if (changed) tr.cand.changeCount++;
            if (std::find(tr.observed.begin(), tr.observed.end(), val) == tr.observed.end() && tr.observed.size() < 8) {
                tr.observed.push_back(val);
            }
        }
    }
};

// ===========================================================================
// 3. DeviceCoordinator (四态状态机 + 持久化 + API 快照组装)
// ===========================================================================
class DeviceCoordinator {
    std::wstring _dataDir;
    std::wstring _stateFile;
    BleGattProvider _bleProvider;
    HidDriverManager _hidManager;
    UnknownDeviceScanner _scanner;
    HidActivityMonitor* _activityMonitor = nullptr;

    std::mutex _mu;
    std::map<std::string, std::vector<HistoryPoint>> _histories;
    std::map<std::string, DeviceSnapshot> _devices;
    std::vector<CustomProfile> _customProfiles;
    std::optional<HostBatterySnapshot> _hostBattery;
    int64_t _updatedAtMs = 0;
    bool _isRefreshing = false;

public:
    DeviceCoordinator(const std::wstring& dataDir, HidActivityMonitor* activityMonitor = nullptr)
        : _dataDir(dataDir),
          _stateFile(dataDir + L"\\state.json"),
          _bleProvider(dataDir),
          _scanner(_hidManager),
          _activityMonitor(activityMonitor) {
        LoadState();
    }

    UnknownDeviceScanner& Scanner() { return _scanner; }

    static std::string ResolveEffectiveStatus(const std::string& rawStatus, bool isConfirmedOff, bool hasEverReported,
                                              const std::string& kind, int64_t lastOnlineAtMs, int64_t nowMs) {
        if (rawStatus == "online" || rawStatus == "charging") return rawStatus;
        if (rawStatus == "unsupported") return "unsupported";
        constexpr int64_t NapGraceMs = 120000LL;
        bool isHeadset = ToLowerAscii(kind) == "headset";
        if (isConfirmedOff) {
            if (!isHeadset && hasEverReported && (nowMs - lastOnlineAtMs) < NapGraceMs) return "online";
            return "asleep";
        }
        if (!hasEverReported) return "unsupported";
        if (!isHeadset && (nowMs - lastOnlineAtMs) < NapGraceMs) return "online";
        return "asleep";
    }

    static std::string ResolveConnectionState(const std::string& effectiveStatus, std::optional<int64_t> lastActivityAtMs, int64_t nowMs) {
        if (effectiveStatus == "online" || effectiveStatus == "charging") return "connected";
        if (effectiveStatus == "asleep") return "asleep";
        if (effectiveStatus == "offline") return "disconnected";
        if (effectiveStatus == "unsupported") {
            constexpr int64_t ActiveWindowMs = 600000LL;
            if (lastActivityAtMs.has_value() && (nowMs - *lastActivityAtMs) <= ActiveWindowMs) return "active";
            return "dongle_idle";
        }
        return "disconnected";
    }

    std::string RefreshOnceJson(bool resetBackoff = false) {
        std::vector<CustomProfile> profiles;
        {
            std::lock_guard<std::mutex> lk(_mu);
            if (_isRefreshing) return BuildSnapshotJsonUnsafe();
            _isRefreshing = true;
            profiles = _customProfiles;
            if (resetBackoff) _hidManager.ResetBackoffs();
        }

        struct ResetFlag { bool& f; std::mutex& m; ~ResetFlag() { std::lock_guard<std::mutex> l(m); f = false; } } guard{_isRefreshing, _mu};

        auto btFut = std::async(std::launch::async, []() { return BluetoothClassicProvider::Poll(); });
        auto bleFut = std::async(std::launch::async, [this]() { return _bleProvider.Poll(); });
        auto whbFut = std::async(std::launch::async, []() { return WindowsHidBatteryProvider::Poll(); });
        auto hidRes = _hidManager.Poll(profiles);

        auto btRes = btFut.get();
        auto bleRes = bleFut.get();
        auto whbRes = whbFut.get();

        std::map<std::string, BatteryReading> byId;
        for (auto& r : hidRes) byId[ToLowerAscii(r.id)] = std::move(r);
        for (auto& r : whbRes) {
            std::string k = ToLowerAscii(r.id);
            auto it = byId.find(k);
            if (it == byId.end() || it->second.status == "unsupported" || !it->second.capacity.has_value())
                byId[k] = std::move(r);
        }
        for (auto& r : btRes) byId[ToLowerAscii(r.id)] = std::move(r);
        for (auto& r : bleRes) byId[ToLowerAscii(r.id)] = std::move(r);

        auto hostBat = ReadHostBattery();
        int64_t now = NowUnixMs();

        std::lock_guard<std::mutex> lk(_mu);
        std::map<std::string, bool> seenIds;
        for (const auto& [k, r] : byId) {
            seenIds[r.id] = true;
            auto& hist = _histories[r.id];
            bool nowOnline = (r.status == "online" || r.status == "charging");
            if (r.capacity.has_value() && nowOnline) {
                hist = HistoryEstimator::PushSample(hist, *r.capacity, r.charging == true, now);
            }

            auto pit = _devices.find(r.id);
            const DeviceSnapshot* prev = (pit != _devices.end()) ? &pit->second : nullptr;
            bool prevEver = prev && (prev->hasEverReported || prev->capacity.has_value() || !hist.empty());
            bool hasEver = prevEver || nowOnline;
            int64_t lastSeen = nowOnline ? now : (prev ? prev->lastSeenAt : now);
            std::string effStatus = ResolveEffectiveStatus(r.status, r.isConfirmedOff, hasEver, r.kind, lastSeen, now);

            std::optional<int64_t> liveAct = _activityMonitor ? _activityMonitor->GetLastActivityMs(r.id) : std::nullopt;
            std::optional<int64_t> lastAct;
            if (liveAct.has_value() && prev && prev->lastActivityAt.has_value())
                lastAct = std::max(*liveAct, *prev->lastActivityAt);
            else
                lastAct = liveAct.has_value() ? liveAct : (prev ? prev->lastActivityAt : std::nullopt);

            std::string connState = ResolveConnectionState(effStatus, lastAct, now);
            std::optional<int> effCap = r.capacity.has_value() ? r.capacity : (prev ? prev->capacity : std::nullopt);
            std::optional<bool> effChg = r.charging.has_value() ? r.charging : (prev ? prev->charging : std::nullopt);
            auto est = HistoryEstimator::Estimate(hist, effCap, effChg.value_or(false));

            std::optional<std::string> diag;
            if (effStatus == "unsupported") {
                if (connState == "active") {
                    diag = "已确认该设备正在实时输入（活跃），当前 2.4G 接收器未开放电量查询接口；若支持三模可切换蓝牙模式读取电量，或用 30 秒扫描探测";
                } else {
                    diag = !r.note.has_value() || r.note->empty()
                        ? "仅检测到无线接收器且近期无输入活动，可能未开机或未开放电量接口"
                        : (*r.note + "（若设备已开机输入但仍无电量，可切蓝牙模式或运行 30 秒扫描）");
                }
            }

            DeviceSnapshot snap;
            snap.id = r.id;
            snap.name = !r.name.empty() ? r.name : (prev ? prev->name : r.id);
            snap.vendor = !r.vendor.empty() ? r.vendor : (prev ? prev->vendor : "");
            snap.kind = r.kind;
            snap.transport = r.transport;
            snap.driver = r.driver;
            snap.capacity = effCap;
            snap.charging = effChg;
            snap.status = effStatus;
            snap.hasEverReported = hasEver;
            snap.connectionState = connState;
            snap.lastActivityAt = lastAct;
            snap.lastSeenAt = lastSeen;
            snap.readingAgeSec = static_cast<int>(std::max<int64_t>(0, (now - lastSeen) / 1000));
            snap.drainRatePerHour = est.drainPerHour;
            snap.estimatedMinutesLeft = est.etaMinutes;
            snap.lastChargedAt = est.lastChargedAt;
            snap.sparkline = HistoryEstimator::BuildSparkline(hist);
            snap.note = r.note;
            snap.diagnostic = diag;
            _devices[r.id] = std::move(snap);
        }

        std::vector<std::string> toRemove;
        for (auto& [id, dev] : _devices) {
            if (!seenIds.count(id)) {
                if (!dev.hasEverReported && (dev.status == "unsupported" || ContainsICase(dev.name, "CD2"))) {
                    toRemove.push_back(id);
                } else {
                    dev.status = "offline";
                    dev.connectionState = "disconnected";
                    dev.readingAgeSec = static_cast<int>(std::max<int64_t>(0, (now - dev.lastSeenAt) / 1000));
                }
            }
        }
        for (const auto& id : toRemove) _devices.erase(id);

        _hostBattery = hostBat;
        _updatedAtMs = now;
        SaveStateUnsafe();
        return BuildSnapshotJsonUnsafe();
    }

    std::string GetSnapshotJson() {
        std::lock_guard<std::mutex> lk(_mu);
        int64_t now = NowUnixMs();
        for (auto& [id, dev] : _devices) {
            if (_activityMonitor) {
                auto liveAct = _activityMonitor->GetLastActivityMs(dev.id);
                if (liveAct.has_value() && (!dev.lastActivityAt.has_value() || *liveAct > *dev.lastActivityAt)) {
                    dev.lastActivityAt = liveAct;
                }
            }
            dev.connectionState = ResolveConnectionState(dev.status, dev.lastActivityAt, now);
            if (dev.status == "unsupported" && dev.connectionState == "active") {
                dev.diagnostic = "已确认该设备正在实时输入（活跃），当前 2.4G 接收器未开放电量查询接口；若支持三模可切换蓝牙模式读取电量，或用 30 秒扫描探测";
            }
            dev.readingAgeSec = static_cast<int>(std::max<int64_t>(0, (now - dev.lastSeenAt) / 1000));
        }
        return BuildSnapshotJsonUnsafe();
    }

    std::optional<std::string> GetHistoryJson(const std::string& id, const std::string& range) {
        std::lock_guard<std::mutex> lk(_mu);
        auto it = _devices.find(id);
        if (it == _devices.end()) return std::nullopt;
        const auto& dev = it->second;
        const auto& pts = _histories[id];
        int64_t now = NowUnixMs();
        auto filtered = HistoryEstimator::FilterByRange(pts, range, now);
        auto est = HistoryEstimator::Estimate(pts, dev.capacity, dev.charging);

        std::string out = "{\"id\":" + JsonEscape(id);
        out += ",\"range\":" + JsonEscape(ToLowerAscii(range) == "7d" ? "7d" : "24h");
        out += ",\"points\":[";
        for (size_t i = 0; i < filtered.size(); i++) {
            if (i > 0) out.push_back(',');
            out += "{\"t\":" + std::to_string(filtered[i].t) + ",\"c\":" + std::to_string(filtered[i].c) + ",\"ch\":" + std::to_string(filtered[i].ch) + "}";
        }
        out += "]";
        out += ",\"drainPerHour\":" + JsonOptDouble(est.drainPerHour);
        out += ",\"etaMinutes\":" + JsonOptInt(est.etaMinutes);
        out += ",\"lastChargedAt\":" + JsonOptInt64(est.lastChargedAt);
        out += "}";
        return out;
    }

    std::vector<CustomProfile> GetProfiles() {
        std::lock_guard<std::mutex> lk(_mu);
        return _customProfiles;
    }

    CustomProfile SaveCalibratedProfile(const JVal& req) {
        int vid = req.Int("vendorId");
        int pid = req.Int("productId");
        int sMin = req.Int("scaleMin", 0);
        int sMax = req.Int("scaleMax", 100);
        int rawVal = req.Int("rawValue", 0);
        auto actual = req.OptInt("actualPercent");
        if (actual.has_value() && *actual > 0 && *actual <= 100 && rawVal > 0) {
            sMin = 0;
            sMax = std::max(1, static_cast<int>(std::lround(rawVal * 100.0 / *actual)));
        }

        CustomProfile prof;
        prof.id = "custom:" + Hex4Lower(vid) + ":" + Hex4Lower(pid);
        std::string nm = TrimAscii(req.Str("name"));
        prof.name = nm.empty() ? ("Custom Device " + Hex4Upper(vid) + ":" + Hex4Upper(pid)) : nm;
        std::string kd = req.Str("kind", "other");
        prof.kind = kd.empty() ? "other" : kd;
        prof.vendorId = vid;
        prof.productId = pid;
        prof.usagePage = req.Int("usagePage");
        prof.usage = req.Int("usage");
        prof.reportKind = req.Str("reportKind", "feature");
        prof.reportId = req.Int("reportId");
        prof.readLength = std::max(2, req.Int("readLength", 64));
        prof.byteOffset = req.Int("byteOffset");
        prof.scaleMin = sMin;
        prof.scaleMax = sMax;

        std::lock_guard<std::mutex> lk(_mu);
        _customProfiles.erase(
            std::remove_if(_customProfiles.begin(), _customProfiles.end(), [&](const CustomProfile& x) { return x.id == prof.id; }),
            _customProfiles.end());
        _customProfiles.push_back(prof);
        SaveStateUnsafe();
        return prof;
    }

    bool DeleteProfile(const std::string& id) {
        std::lock_guard<std::mutex> lk(_mu);
        auto before = _customProfiles.size();
        _customProfiles.erase(
            std::remove_if(_customProfiles.begin(), _customProfiles.end(), [&](const CustomProfile& x) { return x.id == id; }),
            _customProfiles.end());
        if (_customProfiles.size() < before) {
            _devices.erase(id);
            SaveStateUnsafe();
            return true;
        }
        return false;
    }

private:
    std::string BuildSnapshotJsonUnsafe() const {
        std::vector<const DeviceSnapshot*> list;
        list.reserve(_devices.size());
        for (const auto& [id, d] : _devices) list.push_back(&d);
        auto prio = [](const DeviceSnapshot* d) {
            if (d->status == "online" || d->status == "charging") return 4;
            if (d->status == "unsupported" && d->connectionState == "active") return 3;
            if (d->status == "asleep") return 2;
            if (d->status == "unsupported") return 1;
            return 0;
        };
        std::sort(list.begin(), list.end(), [&](const DeviceSnapshot* a, const DeviceSnapshot* b) {
            int pa = prio(a), pb = prio(b);
            if (pa != pb) return pa > pb;
            return ToLowerAscii(a->name) < ToLowerAscii(b->name);
        });

        std::string out = "{\"updatedAt\":" + std::to_string(_updatedAtMs) + ",\"devices\":[";
        for (size_t i = 0; i < list.size(); i++) {
            if (i > 0) out.push_back(',');
            out += SerializeDeviceSnapshot(*list[i]);
        }
        out += "],\"hostBattery\":";
        if (_hostBattery.has_value()) {
            const auto& h = *_hostBattery;
            out += "{\"id\":" + JsonEscape(h.id) + ",\"name\":" + JsonEscape(h.name) +
                   ",\"capacity\":" + std::to_string(h.capacity) +
                   ",\"charging\":" + (h.charging ? "true" : "false") +
                   ",\"status\":" + JsonEscape(h.status) + "}";
        } else {
            out += "null";
        }
        out += "}";
        return out;
    }

    void LoadState() {
        std::ifstream ifs(_stateFile, std::ios::binary);
        if (!ifs) return;
        std::ostringstream ss;
        ss << ifs.rdbuf();
        JVal root;
        JParser p(ss.str());
        if (!p.Parse(root) || root.type != JVal::Object) return;

        if (auto* hists = root.Get("histories"); hists && hists->type == JVal::Object) {
            for (const auto& [id, arr] : hists->obj) {
                if (arr.type != JVal::Array) continue;
                auto& vec = _histories[id];
                for (const auto& pt : arr.arr) {
                    if (pt.type == JVal::Object) {
                        vec.push_back(HistoryPoint{pt.Int64("t"), pt.Int("c"), pt.Int("ch")});
                    }
                }
            }
        }
        if (auto* devs = root.Get("devices"); devs && devs->type == JVal::Object) {
            for (const auto& [id, dv] : devs->obj) {
                if (dv.type != JVal::Object) continue;
                DeviceSnapshot d;
                d.id = dv.Str("id", id);
                d.name = dv.Str("name");
                d.vendor = dv.Str("vendor");
                d.kind = dv.Str("kind", "other");
                d.transport = dv.Str("transport", "2.4g");
                d.driver = dv.Str("driver", "unknown");
                d.capacity = dv.OptInt("capacity");
                d.charging = dv.OptBool("charging");
                d.status = dv.Str("status", "offline");
                d.hasEverReported = dv.BoolVal("hasEverReported", false);
                d.connectionState = dv.Str("connectionState", "disconnected");
                d.lastActivityAt = dv.OptInt64("lastActivityAt");
                d.lastSeenAt = dv.Int64("lastSeenAt");
                d.readingAgeSec = dv.Int("readingAgeSec");
                d.drainRatePerHour = dv.OptDouble("drainRatePerHour");
                d.estimatedMinutesLeft = dv.OptInt("estimatedMinutesLeft");
                d.lastChargedAt = dv.OptInt64("lastChargedAt");
                if (auto* sp = dv.Get("sparkline"); sp && sp->type == JVal::Array) {
                    for (const auto& x : sp->arr) if (x.type == JVal::Number) d.sparkline.push_back(static_cast<int>(x.num));
                }
                d.note = dv.OptStr("note");
                d.diagnostic = dv.OptStr("diagnostic");
                _devices[d.id] = std::move(d);
            }
        }
        if (auto* profs = root.Get("customProfiles"); profs && profs->type == JVal::Array) {
            for (const auto& pv : profs->arr) {
                if (pv.type != JVal::Object) continue;
                CustomProfile cp;
                cp.id = pv.Str("id");
                cp.name = pv.Str("name");
                cp.kind = pv.Str("kind", "other");
                cp.vendorId = pv.Int("vendorId");
                cp.productId = pv.Int("productId");
                cp.usagePage = pv.Int("usagePage");
                cp.usage = pv.Int("usage");
                cp.reportKind = pv.Str("reportKind", "feature");
                cp.reportId = pv.Int("reportId");
                cp.readLength = std::max(2, pv.Int("readLength", 64));
                cp.byteOffset = pv.Int("byteOffset");
                cp.scaleMin = pv.Int("scaleMin", 0);
                cp.scaleMax = pv.Int("scaleMax", 100);
                if (!cp.id.empty()) _customProfiles.push_back(std::move(cp));
            }
        }
    }

    void SaveStateUnsafe() const {
        CreateDirectoryW(_dataDir.c_str(), nullptr);
        std::string out = "{\"histories\":{";
        bool firstH = true;
        for (const auto& [id, vec] : _histories) {
            if (!firstH) out.push_back(',');
            firstH = false;
            out += JsonEscape(id) + ":[";
            for (size_t i = 0; i < vec.size(); i++) {
                if (i > 0) out.push_back(',');
                out += "{\"t\":" + std::to_string(vec[i].t) + ",\"c\":" + std::to_string(vec[i].c) + ",\"ch\":" + std::to_string(vec[i].ch) + "}";
            }
            out.push_back(']');
        }
        out += "},\"devices\":{";
        bool firstD = true;
        for (const auto& [id, d] : _devices) {
            if (!firstD) out.push_back(',');
            firstD = false;
            out += JsonEscape(id) + ":" + SerializeDeviceSnapshot(d);
        }
        out += "},\"customProfiles\":[";
        for (size_t i = 0; i < _customProfiles.size(); i++) {
            if (i > 0) out.push_back(',');
            out += SerializeCustomProfile(_customProfiles[i]);
        }
        out += "]}";

        std::wstring tmp = _stateFile + L".tmp";
        {
            std::ofstream ofs(tmp, std::ios::binary | std::ios::trunc);
            if (!ofs) return;
            ofs.write(out.data(), static_cast<std::streamsize>(out.size()));
        }
        MoveFileExW(tmp.c_str(), _stateFile.c_str(), MOVEFILE_REPLACE_EXISTING);
    }
};

} // namespace peco
