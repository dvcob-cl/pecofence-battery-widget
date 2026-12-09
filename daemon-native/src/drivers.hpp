#pragma once
#include "hid_native.hpp"
#include <unordered_map>
#include <unordered_set>
#include <cmath>

namespace peco {

inline std::vector<uint8_t> PadBytes(std::initializer_list<uint8_t> prefix, int targetLen) {
    std::vector<uint8_t> arr(static_cast<size_t>(std::max(targetLen, static_cast<int>(prefix.size()))), 0);
    std::copy(prefix.begin(), prefix.end(), arr.begin());
    return arr;
}

inline std::string GuessKindByName(const std::string& name) {
    std::string n = ToLowerAscii(name);
    if (n.find("mouse") != std::string::npos || n.find("viper") != std::string::npos ||
        n.find("basilisk") != std::string::npos || n.find("deathadder") != std::string::npos ||
        n.find("orochi") != std::string::npos || n.find("鼠标") != std::string::npos)
        return "mouse";
    if (n.find("keyboard") != std::string::npos || n.find("blackwidow") != std::string::npos ||
        n.find("deathstalker") != std::string::npos || n.find("keychron") != std::string::npos ||
        n.find("evo") != std::string::npos || n.find("rainy") != std::string::npos ||
        n.find("键盘") != std::string::npos)
        return "keyboard";
    if (n.find("headset") != std::string::npos || n.find("headphone") != std::string::npos ||
        n.find("airpods") != std::string::npos || n.find("buds") != std::string::npos ||
        n.find("blackshark") != std::string::npos || n.find("barracuda") != std::string::npos ||
        n.find("kraken") != std::string::npos || n.find("hecate") != std::string::npos ||
        n.find("耳机") != std::string::npos)
        return "headset";
    if (n.find("controller") != std::string::npos || n.find("gamepad") != std::string::npos ||
        n.find("xbox") != std::string::npos || n.find("dualsense") != std::string::npos ||
        n.find("dualshock") != std::string::npos || n.find("joy-con") != std::string::npos ||
        n.find("flydigi") != std::string::npos || n.find("手柄") != std::string::npos)
        return "controller";
    return "other";
}

class IHidBatteryDriver {
public:
    virtual ~IHidBatteryDriver() = default;
    virtual std::string DriverId() const = 0;
    virtual bool Matches(const HidLogicalDevice& device) const = 0;
    virtual HidDriverOutcome ReadBattery(const HidLogicalDevice& device) = 0;
};

// ===========================================================================
// 1. RazerDriver (90B Feature + BlackShark PA/PI + MediaTek + Avnera + 通用兜底)
// ===========================================================================
class RazerDriver final : public IHidBatteryDriver {
    static constexpr int RazerVid = 0x1532;
    static constexpr int ReportSize = 90;
    static constexpr uint8_t ClassMisc = 0x07;
    static constexpr uint8_t CmdBattery = 0x80;
    static constexpr uint8_t CmdCharging = 0x84;
    static constexpr uint8_t StatusNew = 0x00;
    static constexpr uint8_t StatusBusy = 0x01;
    static constexpr uint8_t StatusOk = 0x02;
    static constexpr uint8_t StatusTimeout = 0x04;

    struct FeatureSpec { uint8_t tid; const char* name; const char* kind; bool wired; };
    enum class HeadsetProto { MediaTek, Avnera, BlackSharkPa };
    struct HeadsetSpec { const char* name; uint8_t domain; HeadsetProto proto; };

    std::unordered_map<std::string, std::wstring> _workingChannelPath;

    static const std::unordered_map<int, FeatureSpec>& FeatureTable() {
        static const std::unordered_map<int, FeatureSpec> t = {
            {0x001f, {0xff, "Razer Naga Epic", "mouse", false}},
            {0x0024, {0xff, "Razer Mamba 2012 (Wired)", "mouse", true}},
            {0x0025, {0xff, "Razer Mamba 2012 Wireless", "mouse", false}},
            {0x0032, {0xff, "Razer Ouroboros", "mouse", false}},
            {0x003e, {0xff, "Razer Naga Epic Chroma", "mouse", false}},
            {0x003f, {0xff, "Razer Naga Epic Chroma Dock", "mouse", false}},
            {0x0044, {0xff, "Razer Mamba (Wired)", "mouse", true}},
            {0x0045, {0xff, "Razer Mamba Wireless", "mouse", false}},
            {0x0059, {0x3f, "Razer Lancehead (Wired)", "mouse", true}},
            {0x005a, {0x3f, "Razer Lancehead Wireless", "mouse", false}},
            {0x0062, {0x1f, "Razer Atheris Receiver", "mouse", false}},
            {0x006f, {0x3f, "Razer Lancehead Wireless Receiver", "mouse", false}},
            {0x0070, {0x3f, "Razer Lancehead Wireless (Wired)", "mouse", true}},
            {0x0072, {0x3f, "Razer Mamba Wireless Receiver", "mouse", false}},
            {0x0073, {0x3f, "Razer Mamba Wireless (Wired)", "mouse", true}},
            {0x0077, {0x1f, "Razer Pro Click Receiver", "mouse", false}},
            {0x007a, {0xff, "Razer Viper Ultimate (Wired)", "mouse", true}},
            {0x007b, {0xff, "Razer Viper Ultimate Wireless", "mouse", false}},
            {0x007c, {0x3f, "Razer DeathAdder V2 Pro (Wired)", "mouse", true}},
            {0x007d, {0x3f, "Razer DeathAdder V2 Pro Wireless", "mouse", false}},
            {0x0080, {0x1f, "Razer Pro Click (Wired)", "mouse", true}},
            {0x0083, {0xff, "Razer Basilisk X HyperSpeed", "mouse", false}},
            {0x0086, {0x1f, "Razer Basilisk Ultimate (Wired)", "mouse", true}},
            {0x0088, {0x1f, "Razer Basilisk Ultimate Receiver", "mouse", false}},
            {0x008f, {0x1f, "Razer Naga Pro (Wired)", "mouse", true}},
            {0x0090, {0x1f, "Razer Naga Pro Wireless", "mouse", false}},
            {0x0094, {0x1f, "Razer Orochi V2 Receiver", "mouse", false}},
            {0x0095, {0x1f, "Razer Orochi V2 Bluetooth", "mouse", false}},
            {0x009a, {0x1f, "Razer Pro Click Mini Receiver", "mouse", false}},
            {0x009c, {0x1f, "Razer DeathAdder V2 X HyperSpeed", "mouse", false}},
            {0x009e, {0x1f, "Razer Viper Mini SE (Wired)", "mouse", true}},
            {0x009f, {0x1f, "Razer Viper Mini SE Wireless", "mouse", false}},
            {0x00a4, {0x1f, "Razer Mouse Dock Pro", "mouse", false}},
            {0x00a5, {0x1f, "Razer Viper V2 Pro (Wired)", "mouse", true}},
            {0x00a6, {0x1f, "Razer Viper V2 Pro Wireless", "mouse", false}},
            {0x00a7, {0x1f, "Razer Naga V2 Pro (Wired)", "mouse", true}},
            {0x00a8, {0x1f, "Razer Naga V2 Pro Wireless", "mouse", false}},
            {0x00aa, {0x1f, "Razer Basilisk V3 Pro (Wired)", "mouse", true}},
            {0x00ab, {0x1f, "Razer Basilisk V3 Pro Wireless", "mouse", false}},
            {0x00af, {0x1f, "Razer Cobra Pro (Wired)", "mouse", true}},
            {0x00b0, {0x1f, "Razer Cobra Pro Wireless", "mouse", false}},
            {0x00b3, {0x1f, "Razer HyperPolling Wireless Dongle", "mouse", false}},
            {0x00b4, {0x1f, "Razer Naga V2 HyperSpeed Receiver", "mouse", false}},
            {0x00b6, {0x1f, "Razer DeathAdder V3 Pro (Wired)", "mouse", true}},
            {0x00b7, {0x1f, "Razer DeathAdder V3 Pro Wireless", "mouse", false}},
            {0x00b8, {0x1f, "Razer Viper V3 HyperSpeed", "mouse", false}},
            {0x00b9, {0x1f, "Razer Basilisk V3 X HyperSpeed", "mouse", false}},
            {0x00be, {0x1f, "Razer DeathAdder V4 Pro (Wired)", "mouse", true}},
            {0x00bf, {0x1f, "Razer DeathAdder V4 Pro Wireless", "mouse", false}},
            {0x00c0, {0x1f, "Razer Viper V3 Pro (Wired)", "mouse", true}},
            {0x00c1, {0x1f, "Razer Viper V3 Pro Wireless", "mouse", false}},
            {0x00c2, {0x1f, "Razer DeathAdder V3 Pro (Wired)", "mouse", true}},
            {0x00c3, {0x1f, "Razer DeathAdder V3 Pro Wireless", "mouse", false}},
            {0x00c4, {0x1f, "Razer DeathAdder V3 HyperSpeed (Wired)", "mouse", true}},
            {0x00c5, {0x1f, "Razer DeathAdder V3 HyperSpeed Wireless", "mouse", false}},
            {0x00cc, {0x1f, "Razer Basilisk V3 Pro 35K (Wired)", "mouse", true}},
            {0x00cd, {0x1f, "Razer Basilisk V3 Pro 35K Wireless", "mouse", false}},
            {0x00d0, {0x1f, "Razer Pro Click V2 (Wired)", "mouse", true}},
            {0x00d1, {0x1f, "Razer Pro Click V2 Wireless", "mouse", false}},
            {0x00da, {0x1f, "Razer Cobra HyperSpeed (Wired)", "mouse", true}},
            {0x00db, {0x1f, "Razer Cobra HyperSpeed Wireless", "mouse", false}},
            {0x00de, {0x1f, "Razer Viper V3 Pro SE (Wired)", "mouse", true}},
            {0x00df, {0x1f, "Razer Viper V3 Pro SE Wireless", "mouse", false}},
            {0x00e2, {0x1f, "Razer Basilisk V4 Pro (Wired)", "mouse", true}},
            {0x00e3, {0x1f, "Razer Basilisk V4 Pro Receiver", "mouse", false}},
            {0x00e5, {0x1f, "Razer Viper V4 Pro (Wired)", "mouse", true}},
            {0x00e6, {0x1f, "Razer Viper V4 Pro Wireless", "mouse", false}},
            {0x00e7, {0x1f, "Razer Naga V3 Pro (Wired)", "mouse", true}},
            {0x00e8, {0x1f, "Razer Naga V3 Pro HyperSpeed", "mouse", false}},
            {0x0258, {0x1f, "Razer BlackWidow V3 Mini (Wired)", "keyboard", true}},
            {0x025a, {0x3f, "Razer BlackWidow V3 Pro (Wired)", "keyboard", true}},
            {0x025c, {0x9f, "Razer BlackWidow V3 Pro Wireless", "keyboard", false}},
            {0x0271, {0x9f, "Razer BlackWidow V3 Mini Wireless", "keyboard", false}},
            {0x0290, {0x9f, "Razer DeathStalker V2 Pro Wireless", "keyboard", false}},
            {0x0296, {0x9f, "Razer DeathStalker V2 Pro TKL Wireless", "keyboard", false}},
            {0x02ba, {0x9f, "Razer BlackWidow V4 Mini Wireless", "keyboard", false}},
            {0x02d2, {0x9f, "Razer BlackWidow V4 LP TKL Wireless", "keyboard", false}},
            {0x02d5, {0x9f, "Razer BlackWidow V4 TKL Wireless", "keyboard", false}},
        };
        return t;
    }

    static const std::unordered_map<int, HeadsetSpec>& HeadsetTable() {
        static const std::unordered_map<int, HeadsetSpec> t = {
            {0x0555, {"Razer BlackShark V2 Pro (2023)", 0x80, HeadsetProto::BlackSharkPa}},
            {0x0565, {"Razer BlackShark V2 HyperSpeed", 0x80, HeadsetProto::MediaTek}},
            {0x056c, {"Razer Kraken V4", 0x80, HeadsetProto::MediaTek}},
            {0x056e, {"Razer BlackShark V2 HyperSpeed (Cable)", 0x00, HeadsetProto::MediaTek}},
            {0x056b, {"Razer Kraken V4 (Cable)", 0x00, HeadsetProto::MediaTek}},
            {0x0567, {"Razer Kraken V4 Pro (Cable)", 0x00, HeadsetProto::MediaTek}},
            {0x0574, {"Razer Barracuda X Chroma", 0x80, HeadsetProto::MediaTek}},
            {0x0528, {"Razer BlackShark V2 Pro (2020)", 0x80, HeadsetProto::Avnera}},
            {0x051c, {"Razer Nari", 0x80, HeadsetProto::Avnera}},
            {0x0536, {"Razer Barracuda X (2021)", 0x80, HeadsetProto::Avnera}},
        };
        return t;
    }

public:
    std::string DriverId() const override { return "razer"; }

    bool Matches(const HidLogicalDevice& device) const override {
        if (device.vendorId != RazerVid) return false;
        if (FeatureTable().count(device.productId) || HeadsetTable().count(device.productId))
            return true;
        for (const auto& c : device.channels) {
            if (c.featureReportLength >= ReportSize || c.usagePage == 0xff14 ||
                (c.usagePage == 0xff00 && c.outputReportLength >= 64 && c.inputReportLength >= 64))
                return true;
        }
        return false;
    }

    static std::vector<uint8_t> BuildFeatureRequest(uint8_t transactionId, uint8_t commandId) {
        std::vector<uint8_t> report(ReportSize, 0);
        report[1] = transactionId;
        report[5] = 0x02;
        report[6] = ClassMisc;
        report[7] = commandId;
        uint8_t xr = 0;
        for (int i = 2; i < 88; i++) xr ^= report[i];
        report[88] = xr;
        return report;
    }

    static std::optional<std::vector<uint8_t>> ParseFeatureReply(const std::vector<uint8_t>& report, uint8_t commandId) {
        if (static_cast<int>(report.size()) < ReportSize) return std::nullopt;
        if (report[0] != StatusOk || report[6] != ClassMisc || report[7] != commandId) return std::nullopt;
        return std::vector<uint8_t>(report.begin() + 8, report.begin() + 88);
    }

    static std::vector<uint8_t> BuildBlackSharkPaRemote(bool enable) {
        std::vector<uint8_t> r(64, 0);
        r[0] = 0x02; r[1] = 0x80; r[2] = 0x07;
        r[5] = 0x50; r[6] = 0x41; r[7] = 0x0e;
        r[9] = 0x02; r[10] = 0xe1; r[11] = enable ? 1 : 0;
        return r;
    }

    static std::vector<uint8_t> BuildBlackSharkPaQuery(uint8_t cmdId) {
        std::vector<uint8_t> r(64, 0);
        r[0] = 0x02; r[1] = 0x80; r[2] = 0x08;
        r[5] = 0x50; r[6] = 0x41; r[7] = 0x08;
        r[9] = 0x03; r[10] = cmdId;
        return r;
    }

    static std::optional<uint8_t> ParseBlackSharkPaReply(const std::vector<uint8_t>& report, uint8_t cmdId) {
        if (report.size() < 16 || report[0] != 0x02) return std::nullopt;
        int end = std::min(2 + static_cast<int>(report[1]), static_cast<int>(report.size()));
        int pos = 2;
        while (pos + 10 <= end) {
            if (report[pos] != 0x50 || report[pos + 1] != 0x49) break;
            int payloadLen = report[pos + 8] | (report[pos + 9] << 8);
            int frameEnd = pos + 10 + payloadLen;
            if (payloadLen < 0 || frameEnd > end) break;
            if (frameEnd - pos >= 14 &&
                report[pos + 2] == 0x08 &&
                report[pos + 10] == cmdId &&
                report[pos + 11] == 0x01 &&
                report[pos + 12] >= 1 &&
                pos + 13 + report[pos + 12] <= frameEnd) {
                return report[pos + 13];
            }
            pos = frameEnd;
        }
        return std::nullopt;
    }

    static std::optional<bool> ParseBlackSharkPaRemoteAck(const std::vector<uint8_t>& report) {
        if (report.size() < 15 || report[0] != 0x02) return std::nullopt;
        int end = std::min(2 + static_cast<int>(report[1]), static_cast<int>(report.size()));
        int pos = 2;
        while (pos + 10 <= end) {
            if (report[pos] != 0x50 || report[pos + 1] != 0x49) break;
            int payloadLen = report[pos + 8] | (report[pos + 9] << 8);
            int frameEnd = pos + 10 + payloadLen;
            if (payloadLen < 0 || frameEnd > end) break;
            if (frameEnd - pos >= 13 &&
                report[pos + 10] == 0x0e &&
                (report[pos + 11] & 0x80) != 0) {
                return report[pos + 12] == 0x00;
            }
            pos = frameEnd;
        }
        return std::nullopt;
    }

    HidDriverOutcome ReadBattery(const HidLogicalDevice& device) override {
        auto itHs = HeadsetTable().find(device.productId);
        if (itHs != HeadsetTable().end()) {
            return ReadHeadset(device, itHs->second);
        }
        auto itFt = FeatureTable().find(device.productId);
        if (itFt != FeatureTable().end()) {
            return ReadFeatureDevice(device, itFt->second.tid, itFt->second.name, itFt->second.kind, itFt->second.wired);
        }

        // 未收录 PID 通用通道策略链
        bool hasFeat90 = false, hasFf14 = false, hasFf00 = false;
        for (const auto& c : device.channels) {
            if (c.featureReportLength >= ReportSize) hasFeat90 = true;
            if (c.usagePage == 0xff14) hasFf14 = true;
            if (c.usagePage == 0xff00 && c.outputReportLength >= 64 && c.inputReportLength >= 64) hasFf00 = true;
        }
        std::string fallbackName = device.product.empty() ? ("Razer " + Hex4Upper(device.productId)) : device.product;
        std::string kind = InferRazerKind(device);

        if (hasFeat90) {
            for (uint8_t tid : {0x1f, 0x3f, 0xff}) {
                auto r = ReadFeatureDevice(device, tid, fallbackName, kind, false);
                if (r.success || r.isConfirmedOff) return r;
            }
        }
        if (hasFf14) {
            auto r = ReadHeadset(device, {fallbackName.c_str(), 0x80, HeadsetProto::MediaTek});
            if (r.success || r.isConfirmedOff) return r;
        }
        if (hasFf00) {
            auto r = ReadBlackSharkPa(device, fallbackName);
            if (r.success || r.isConfirmedOff) return r;
        }

        HidDriverOutcome out;
        out.isAsleepOrOff = true;
        out.isConfirmedOff = false;
        out.displayName = fallbackName;
        out.kind = kind;
        out.vendor = "Razer";
        out.transport = "2.4g";
        out.note = "razer generic probe no answer";
        return out;
    }

private:
    static std::string InferRazerKind(const HidLogicalDevice& d) {
        std::string n = ToLowerAscii(d.product);
        if (n.find("blackshark") != std::string::npos || n.find("kraken") != std::string::npos ||
            n.find("barracuda") != std::string::npos || n.find("headset") != std::string::npos || n.find("nari") != std::string::npos)
            return "headset";
        if (n.find("blackwidow") != std::string::npos || n.find("deathstalker") != std::string::npos ||
            n.find("keyboard") != std::string::npos || n.find("huntsman") != std::string::npos)
            return "keyboard";
        bool hasKbd = false, hasMouse = false;
        for (const auto& c : d.channels) {
            if (c.usagePage == 0x01 && c.usage == 0x06) hasKbd = true;
            if (c.usagePage == 0x01 && c.usage == 0x02) hasMouse = true;
        }
        if (hasKbd && !hasMouse) return "keyboard";
        return "mouse";
    }

    HidDriverOutcome ReadFeatureDevice(const HidLogicalDevice& device, uint8_t tid, const std::string& name, const std::string& kind, bool wired) {
        std::vector<const HidChannelInfo*> ordered;
        auto itKnown = _workingChannelPath.find(device.id);
        if (itKnown != _workingChannelPath.end()) {
            for (const auto& c : device.channels) {
                if (_wcsicmp(c.path.c_str(), itKnown->second.c_str()) == 0) {
                    ordered.push_back(&c);
                    break;
                }
            }
        }
        if (ordered.empty()) {
            for (const auto& c : device.channels) ordered.push_back(&c);
            std::sort(ordered.begin(), ordered.end(), [](const HidChannelInfo* a, const HidChannelInfo* b) {
                int af = a->featureReportLength >= ReportSize ? 1 : 0;
                int bf = b->featureReportLength >= ReportSize ? 1 : 0;
                if (af != bf) return af > bf;
                if (a->interfaceNumber != b->interfaceNumber) return a->interfaceNumber < b->interfaceNumber;
                int am = (a->usagePage == 0x01 && a->usage == 0x02) ? 1 : 0;
                int bm = (b->usagePage == 0x01 && b->usage == 0x02) ? 1 : 0;
                return am > bm;
            });
        }

        HidDriverOutcome bestFailure;
        int bestWeight = 0;
        for (const auto* ch : ordered) {
            auto outcome = TryReadFeatureChannel(*ch, tid, name, kind, wired);
            if (outcome.success || outcome.isConfirmedOff) {
                _workingChannelPath[device.id] = ch->path;
                return outcome;
            }
            int w = (outcome.note.has_value() && *outcome.note == "timeout") ? 2 : 1;
            if (w > bestWeight) { bestWeight = w; bestFailure = outcome; }
        }
        _workingChannelPath.erase(device.id);
        if (bestWeight > 0) return bestFailure;

        HidDriverOutcome out;
        out.displayName = name;
        out.kind = kind;
        out.vendor = "Razer";
        out.transport = wired ? "usb" : "2.4g";
        out.note = "no command channel";
        return out;
    }

    static std::pair<uint8_t, std::optional<std::vector<uint8_t>>> AskFeature(HANDLE h, uint8_t tid, uint8_t cmd, std::string& noteOut) {
        std::vector<uint8_t> req(ReportSize + 1, 0);
        auto payload = BuildFeatureRequest(tid, cmd);
        std::copy(payload.begin(), payload.end(), req.begin() + 1);
        if (!HidDeviceSession::SendFeatureReport(h, req)) {
            noteOut = "set-feature failed";
            return {0xff, std::nullopt};
        }
        for (int i = 0; i < 8; i++) {
            Sleep(40);
            auto raw = HidDeviceSession::GetFeatureReport(h, 0x00, ReportSize + 1);
            if (!raw.has_value() || static_cast<int>(raw->size()) < ReportSize + 1) continue;
            std::vector<uint8_t> report(raw->begin() + 1, raw->end());
            if (report[0] == StatusBusy || report[0] == StatusNew) continue;
            if (report[0] == StatusTimeout && report[6] == ClassMisc && report[7] == cmd) {
                noteOut = "timeout";
                return {StatusTimeout, std::nullopt};
            }
            auto args = ParseFeatureReply(report, cmd);
            if (args.has_value()) { noteOut = "ok"; return {StatusOk, args}; }
            noteOut = "rejected";
            return {report[0], std::nullopt};
        }
        noteOut = "timeout";
        return {0xff, std::nullopt};
    }

    static HidDriverOutcome TryReadFeatureChannel(const HidChannelInfo& ch, uint8_t tid, const std::string& name, const std::string& kind, bool wired) {
        auto handle = HidDeviceSession::OpenReadWrite(ch.path);
        if (!handle.IsValid()) {
            return HidDriverOutcome{false, false, false, std::nullopt, std::nullopt, std::nullopt, std::nullopt, std::nullopt, std::nullopt, std::string("cannot open")};
        }
        std::string note;
        auto [st, args] = AskFeature(handle.Get(), tid, CmdBattery, note);
        if (st == StatusTimeout) {
            return HidDriverOutcome{false, true, true, std::nullopt, std::nullopt, name, kind, std::string("Razer"), std::string(wired ? "usb" : "2.4g"), std::string("device is not answering")};
        }
        if (!args.has_value() || args->size() < 2) {
            return HidDriverOutcome{false, false, false, std::nullopt, std::nullopt, std::nullopt, std::nullopt, std::nullopt, std::nullopt, note};
        }
        uint8_t rawLevel = (*args)[1];
        if (rawLevel == 0) {
            return HidDriverOutcome{false, true, true, std::nullopt, std::nullopt, name, kind, std::string("Razer"), std::string(wired ? "usb" : "2.4g"), std::string("device is off")};
        }
        bool charging = wired;
        std::string chgNote;
        auto [cst, cargs] = AskFeature(handle.Get(), tid, CmdCharging, chgNote);
        if (cargs.has_value() && cargs->size() >= 2) charging = ((*cargs)[1] != 0);
        int pct = std::clamp(static_cast<int>(std::lround((rawLevel * 100.0) / 255.0)), 1, 100);
        return HidDriverOutcome{true, false, false, pct, charging, name, kind, std::string("Razer"), std::string(wired ? "usb" : "2.4g"), std::nullopt};
    }

    static int MillivoltsToPercent(int mv) {
        static const int volts[] = {4150, 4000, 3900, 3800, 3700, 3600, 3500, 3320};
        static const int pcts[]  = {100,  85,   70,   55,   35,   20,   8,    0};
        if (mv >= volts[0]) return 100;
        if (mv <= volts[7]) return 0;
        for (int i = 0; i < 7; i++) {
            if (mv >= volts[i + 1]) {
                double t = static_cast<double>(mv - volts[i + 1]) / (volts[i] - volts[i + 1]);
                return static_cast<int>(std::lround(pcts[i + 1] + t * (pcts[i] - pcts[i + 1])));
            }
        }
        return 0;
    }

    HidDriverOutcome ReadHeadset(const HidLogicalDevice& device, const HeadsetSpec& hs) {
        if (hs.proto == HeadsetProto::BlackSharkPa)
            return ReadBlackSharkPa(device, hs.name);

        if (hs.proto == HeadsetProto::Avnera) {
            const HidChannelInfo* avCh = nullptr;
            for (const auto& c : device.channels) {
                if (c.usagePage == 0xff00 && c.usage == 0x01) { avCh = &c; break; }
                if (!avCh && c.usagePage >= 0xff00) avCh = &c;
            }
            if (avCh) {
                auto handle = HidDeviceSession::OpenReadWrite(avCh->path);
                if (handle.IsValid()) {
                    std::vector<uint8_t> req = {0xff, 0x0a, 0x00, 0xfd, 0x04, 0x12, 0xf1, 0x02, 0x05};
                    req.resize(64, 0);
                    HidDeviceSession::SendFeatureReport(handle.Get(), req);
                    for (int i = 0; i < 5; i++) {
                        Sleep(50);
                        auto f = HidDeviceSession::GetFeatureReport(handle.Get(), 0xff, 64);
                        if (f.has_value() && f->size() >= 14 && (*f)[0] == 0xff && (*f)[1] == 0x0f && (*f)[3] == 0xfe) {
                            int mv = ((*f)[12] << 8) | (*f)[13];
                            if (mv <= 0)
                                return HidDriverOutcome{false, true, true, std::nullopt, std::nullopt, std::string(hs.name), std::string("headset"), std::string("Razer"), std::string("2.4g"), std::string("off")};
                            return HidDriverOutcome{true, false, false, MillivoltsToPercent(mv), (*f)[11] == 0x09, std::string(hs.name), std::string("headset"), std::string("Razer"), std::string("2.4g"), std::nullopt};
                        }
                    }
                }
            }
        }

        // MediaTek (0xFF14 / 0x01)
        std::vector<const HidChannelInfo*> cands;
        for (const auto& c : device.channels) {
            if (c.usagePage >= 0xff00) cands.push_back(&c);
        }
        std::sort(cands.begin(), cands.end(), [](const HidChannelInfo* a, const HidChannelInfo* b) {
            auto score = [](const HidChannelInfo* c) { return (c->usagePage == 0xff14 && c->usage == 0x01) ? 3 : (c->usagePage == 0xff82 ? 2 : 1); };
            return score(a) > score(b);
        });

        for (const auto* ch : cands) {
            auto handle = HidDeviceSession::OpenReadWrite(ch->path);
            if (!handle.IsValid()) continue;
            if (ch->outputReportLength >= 16 || ch->usagePage == 0xff14) {
                int inLen = std::max(64, ch->inputReportLength);
                HidDeviceSession::DrainInputReports(handle.Get(), inLen);
                std::vector<uint8_t> req(64, 0);
                req[0] = 0x02; req[2] = 0x60; req[6] = 0x04; req[9] = hs.domain; req[10] = 0x21;
                uint8_t xr = 0;
                for (int i = 0; i < 62; i++) xr ^= req[i];
                req[62] = xr;

                if (HidDeviceSession::WriteOutputReport(handle.Get(), req, 300)) {
                    int64_t dl = NowUnixMs() + 900;
                    while (NowUnixMs() < dl) {
                        auto f = HidDeviceSession::ReadInputReport(handle.Get(), inLen, 150);
                        if (f.has_value() && f->size() >= 14 && (*f)[0] == 0x02 && ((*f)[2] & 0xe0) == 0x60 &&
                            ((*f)[9] == hs.domain || (*f)[9] == 0x80) && (*f)[10] == 0x21 &&
                            ((*f)[11] == 0x01 || (*f)[11] == 0x02) && (*f)[12] == 0x01) {
                            if ((*f)[13] == 0 || (*f)[13] > 100)
                                return HidDriverOutcome{false, true, true, std::nullopt, std::nullopt, std::string(hs.name), std::string("headset"), std::string("Razer"), std::string("2.4g"), std::string("headset off")};
                            return HidDriverOutcome{true, false, false, static_cast<int>((*f)[13]), hs.domain == 0x00, std::string(hs.name), std::string("headset"), std::string("Razer"), std::string("2.4g"), std::nullopt};
                        }
                    }
                }
            }
        }

        return HidDriverOutcome{false, true, false, std::nullopt, std::nullopt, std::string(hs.name), std::string("headset"), std::string("Razer"), std::string(hs.domain == 0x00 ? "usb" : "2.4g"), std::string("headset is off or not answering")};
    }

    static HidDriverOutcome ReadBlackSharkPa(const HidLogicalDevice& device, const std::string& name) {
        std::vector<const HidChannelInfo*> channels;
        for (const auto& c : device.channels) {
            if (c.usagePage == 0xff00 && c.outputReportLength >= 64 && c.inputReportLength >= 64)
                channels.push_back(&c);
        }
        if (channels.empty()) {
            for (const auto& c : device.channels) {
                if (c.usagePage >= 0xff00 && c.outputReportLength >= 64) channels.push_back(&c);
            }
        }

        for (const auto* ch : channels) {
            auto handle = HidDeviceSession::OpenReadWrite(ch->path);
            if (!handle.IsValid()) continue;
            int inLen = std::max(64, ch->inputReportLength);
            HidDeviceSession::DrainInputReports(handle.Get(), inLen);

            struct RemoteGuard {
                HANDLE h;
                ~RemoteGuard() { HidDeviceSession::WriteOutputReport(h, BuildBlackSharkPaRemote(false), 200); }
            } guard{handle.Get()};

            for (int attempt = 0; attempt < 2; attempt++) {
                if (!HidDeviceSession::WriteOutputReport(handle.Get(), BuildBlackSharkPaRemote(true), 300))
                    continue;
                Sleep(45);
                std::optional<bool> remoteOk;
                for (int i = 0; i < 2; i++) {
                    auto ack = HidDeviceSession::ReadInputReport(handle.Get(), inLen, 90);
                    if (!ack.has_value()) break;
                    remoteOk = ParseBlackSharkPaRemoteAck(*ack);
                    if (remoteOk.has_value()) break;
                }
                if (remoteOk.has_value() && !*remoteOk && attempt > 0) {
                    return HidDriverOutcome{false, true, true, std::nullopt, std::nullopt, name, std::string("headset"), std::string("Razer"), std::string("2.4g"), std::string("headset is off")};
                }

                if (!HidDeviceSession::WriteOutputReport(handle.Get(), BuildBlackSharkPaQuery(0x21), 300))
                    continue;
                std::optional<uint8_t> cap;
                int64_t capDl = NowUnixMs() + 800;
                while (NowUnixMs() < capDl) {
                    auto f = HidDeviceSession::ReadInputReport(handle.Get(), inLen, 160);
                    if (!f.has_value()) continue;
                    cap = ParseBlackSharkPaReply(*f, 0x21);
                    if (cap.has_value()) break;
                }
                if (!cap.has_value()) continue;
                if (*cap == 0 || *cap > 100) {
                    return HidDriverOutcome{false, true, true, std::nullopt, std::nullopt, name, std::string("headset"), std::string("Razer"), std::string("2.4g"), std::string("headset is off or asleep")};
                }

                bool charging = false;
                if (HidDeviceSession::WriteOutputReport(handle.Get(), BuildBlackSharkPaQuery(0x2a), 300)) {
                    int64_t chgDl = NowUnixMs() + 600;
                    while (NowUnixMs() < chgDl) {
                        auto f = HidDeviceSession::ReadInputReport(handle.Get(), inLen, 160);
                        if (!f.has_value()) continue;
                        auto chgVal = ParseBlackSharkPaReply(*f, 0x2a);
                        if (chgVal.has_value()) { charging = (*chgVal != 0); break; }
                    }
                }
                return HidDriverOutcome{true, false, false, static_cast<int>(*cap), charging, name, std::string("headset"), std::string("Razer"), std::string("2.4g"), std::nullopt};
            }
        }
        return HidDriverOutcome{false, true, false, std::nullopt, std::nullopt, name, std::string("headset"), std::string("Razer"), std::string("2.4g"), std::string("headset is off or not answering")};
    }
};

// ===========================================================================
// 2. FlydigiDriver (严格排除 0x6001 CD2 纯底座)
// ===========================================================================
class FlydigiDriver final : public IHidBatteryDriver {
    static constexpr int FlydigiVid = 0x37d7;
    static bool IsKnownPid(int pid) { return pid == 0x2401 || pid == 0x2501 || pid == 0x2502; }

    static bool HasGamepadInterface(const HidLogicalDevice& d) {
        std::string text = ToLowerAscii(d.product + " " + d.manufacturer);
        if (text.find("dock") != std::string::npos || text.find("cd2") != std::string::npos ||
            text.find("charger") != std::string::npos || text.find("cradle") != std::string::npos)
            return false;
        for (const auto& c : d.channels) {
            if (c.usagePage == 0x01 && (c.usage == 0x04 || c.usage == 0x05)) return true;
            std::string p = ToLowerAscii(WideToUtf8(c.path.c_str()));
            if (p.find("&ig_") != std::string::npos) return true;
        }
        return text.find("apex") != std::string::npos || text.find("vader") != std::string::npos ||
               text.find("direwolf") != std::string::npos || text.find("controller") != std::string::npos ||
               text.find("gamepad") != std::string::npos;
    }

public:
    std::string DriverId() const override { return "flydigi"; }

    bool Matches(const HidLogicalDevice& d) const override {
        if (d.vendorId != FlydigiVid) return false;
        if (IsKnownPid(d.productId)) return true;
        bool hasFfa0 = false;
        for (const auto& c : d.channels) if (c.usagePage == 0xffa0) { hasFfa0 = true; break; }
        return hasFfa0 && HasGamepadInterface(d);
    }

    static std::optional<std::pair<int, bool>> ParseFlydigiFrame(const std::vector<uint8_t>& f, int productId) {
        size_t off = (f.size() >= 3 && f[1] == 0x5a && f[2] == 0xa5) ? 1 : 0;
        if (f.size() < off + 12) return std::nullopt;
        const uint8_t* r = f.data() + off;
        if (r[0] != 0x5a || r[1] != 0xa5 || r[2] != 0x01) return std::nullopt;
        int status = r[11] >> 4;
        if (status > 2) return std::nullopt;
        if (status == 2) return std::make_pair(100, false);
        int mult = (productId == 0x2502) ? 10 : 20;
        int level = (r[11] & 0x0f) * mult;
        if (level < 1 || level > 100) return std::nullopt;
        return std::make_pair(level, status == 1);
    }

    HidDriverOutcome ReadBattery(const HidLogicalDevice& device) override {
        const HidChannelInfo* ch = nullptr;
        for (const auto& c : device.channels) {
            if (c.usagePage == 0xffa0 && c.usage == 0x01) { ch = &c; break; }
            if (!ch && c.usagePage >= 0xff00) ch = &c;
        }
        std::string name = device.product.empty() ? ("Flydigi Controller (" + Hex4Upper(device.productId) + ")") : device.product;
        if (!ch)
            return HidDriverOutcome{false, true, false, std::nullopt, std::nullopt, name, std::string("controller"), std::string("Flydigi"), std::string("2.4g"), std::string("no vendor channel")};

        auto handle = HidDeviceSession::OpenReadWrite(ch->path);
        if (!handle.IsValid())
            return HidDriverOutcome{false, true, false, std::nullopt, std::nullopt, name, std::string("controller"), std::string("Flydigi"), std::string("2.4g"), std::string("cannot open channel")};

        int inLen = std::max(64, ch->inputReportLength);
        int outLen = std::max(32, ch->outputReportLength);
        HidDeviceSession::DrainInputReports(handle.Get(), inLen);
        uint8_t rid = (device.productId == 0x2501) ? 0x03 : 0x00;
        auto req1 = PadBytes({rid, 0x5a, 0xa5, 0x01, 0x02, 0x03}, outLen);
        auto req2 = PadBytes({rid, 0x5a, 0xa5, 0x01, 0x02, 0x00}, outLen);

        int64_t dl = NowUnixMs() + 1500;
        int64_t nextPoke = 0;
        int turn = 0;
        while (NowUnixMs() < dl) {
            int64_t now = NowUnixMs();
            if (now >= nextPoke) {
                HidDeviceSession::WriteOutputReport(handle.Get(), (turn++ % 2 == 0) ? req1 : req2, 200);
                nextPoke = now + 500;
            }
            auto f = HidDeviceSession::ReadInputReport(handle.Get(), inLen, 120);
            if (!f.has_value()) continue;
            auto parsed = ParseFlydigiFrame(*f, device.productId);
            if (parsed.has_value()) {
                return HidDriverOutcome{true, false, false, parsed->first, parsed->second, name, std::string("controller"), std::string("Flydigi"), std::string("2.4g"), std::nullopt};
            }
        }
        return HidDriverOutcome{false, true, false, std::nullopt, std::nullopt, name, std::string("controller"), std::string("Flydigi"), std::string("2.4g"), std::string("controller is asleep or off")};
    }
};

// ===========================================================================
// 3. LogitechHidppDriver (HID++ 2.0)
// ===========================================================================
class LogitechHidppDriver final : public IHidBatteryDriver {
    static constexpr int LogitechVid = 0x046d;
    static constexpr uint8_t LongReport = 0x11;
    static constexpr int LongLength = 20;
    static constexpr uint8_t SoftwareId = 0x0b;

    static const HidChannelInfo* FindChannel(const HidLogicalDevice& d) {
        for (const auto& c : d.channels) if (c.usagePage == 0xff00 && c.usage == 0x02) return &c;
        for (const auto& c : d.channels) if (c.usagePage == 0xff43 && c.usage == 0x0202) return &c;
        for (const auto& c : d.channels) if (c.usagePage == 0xff43 && c.usage == 0x0302) return &c;
        return nullptr;
    }

public:
    std::string DriverId() const override { return "hidpp"; }
    bool Matches(const HidLogicalDevice& d) const override { return d.vendorId == LogitechVid && FindChannel(d) != nullptr; }

    static std::pair<int, bool> ParseUnified(const std::vector<uint8_t>& p) {
        if (p.empty()) return {0, false};
        int cap = p[0];
        if (cap == 0 && p.size() > 1) {
            if (p[1] & 8) cap = 100;
            else if (p[1] & 4) cap = 50;
            else if (p[1] & 2) cap = 20;
            else if (p[1] & 1) cap = 5;
        }
        bool full = p.size() > 2 && p[2] == 3;
        bool chg = p.size() > 2 && (p[2] == 1 || p[2] == 2 || full);
        return {full ? 100 : cap, chg};
    }

    static std::pair<int, bool> ParseVoltage(const std::vector<uint8_t>& p) {
        if (p.size() < 2) return {0, false};
        static const int mvs[] = {4190, 4060, 3980, 3920, 3870, 3830, 3790, 3760, 3730, 3690, 3500};
        static const int pct[] = {100,  90,   80,   70,   60,   50,   40,   30,   20,   10,   0};
        int mv = (p[0] << 8) | p[1];
        bool chg = p.size() > 2 && (p[2] & 0x80) != 0 && (p[2] & 0x07) < 2;
        if (chg && (p[2] & 0x07) == 1) return {100, true};
        if (mv >= mvs[0]) return {100, chg};
        if (mv <= mvs[10]) return {0, chg};
        for (int i = 0; i < 10; i++) {
            if (mv >= mvs[i + 1]) {
                double t = static_cast<double>(mv - mvs[i + 1]) / (mvs[i] - mvs[i + 1]);
                return {static_cast<int>(std::lround(pct[i + 1] + t * (pct[i] - pct[i + 1]))), chg};
            }
        }
        return {0, chg};
    }

    HidDriverOutcome ReadBattery(const HidLogicalDevice& device) override {
        const auto* ch = FindChannel(device);
        std::string name = device.product.empty() ? "Logitech Wireless Device" : device.product;
        std::string kind = ContainsICase(name, "keyboard") ? "keyboard" : "mouse";
        if (!ch) return HidDriverOutcome{false, false, false, std::nullopt, std::nullopt, name, kind, std::string("Logitech"), std::nullopt, std::string("no hidpp channel")};

        auto handle = HidDeviceSession::OpenReadWrite(ch->path);
        if (!handle.IsValid()) return HidDriverOutcome{false, false, false, std::nullopt, std::nullopt, name, kind, std::string("Logitech"), std::nullopt, std::string("cannot open channel")};

        std::vector<uint8_t> slots = ContainsICase(name, "receiver")
            ? std::vector<uint8_t>{1, 2, 3, 4, 5, 6}
            : std::vector<uint8_t>{0xff, 1, 2, 3, 4, 5, 6};

        for (uint8_t slot : slots) {
            for (uint16_t feat : {uint16_t(0x1004), uint16_t(0x1000), uint16_t(0x1001)}) {
                auto [idxP, off] = Exchange(handle.Get(), *ch, BuildReq(slot, 0, 0, {static_cast<uint8_t>(feat >> 8), static_cast<uint8_t>(feat & 0xff)}), slot, 0, 0);
                if (off)
                    return HidDriverOutcome{false, true, true, std::nullopt, std::nullopt, name, kind, std::string("Logitech"), std::string("2.4g"), std::string("device is off")};
                if (!idxP.has_value() || idxP->empty() || (*idxP)[0] == 0) continue;
                uint8_t fIdx = (*idxP)[0];
                uint8_t fn = (feat == 0x1004) ? 1 : 0;
                auto [valP, voff] = Exchange(handle.Get(), *ch, BuildReq(slot, fIdx, fn, {}), slot, fIdx, fn);
                if (!valP.has_value() || valP->size() < 3) continue;
                std::pair<int, bool> parsed{0, false};
                if (feat == 0x1004) parsed = ParseUnified(*valP);
                else if (feat == 0x1000) {
                    bool full = (*valP)[2] == 3;
                    bool chg = (*valP)[2] == 1 || (*valP)[2] == 2 || (*valP)[2] == 4 || full;
                    parsed = {full ? 100 : (*valP)[0], chg};
                } else parsed = ParseVoltage(*valP);
                if (parsed.first > 0) {
                    return HidDriverOutcome{true, false, false, parsed.first, parsed.second, name, kind, std::string("Logitech"), std::string(device.isBluetooth ? "bluetooth" : "2.4g"), std::nullopt};
                }
            }
        }
        return HidDriverOutcome{false, true, false, std::nullopt, std::nullopt, name, kind, std::string("Logitech"), std::string(device.isBluetooth ? "bluetooth" : "2.4g"), std::string("device is not answering")};
    }

private:
    static std::vector<uint8_t> BuildReq(uint8_t dev, uint8_t idx, uint8_t fn, std::initializer_list<uint8_t> parms) {
        std::vector<uint8_t> r(LongLength, 0);
        r[0] = LongReport; r[1] = dev; r[2] = idx; r[3] = static_cast<uint8_t>((fn << 4) | SoftwareId);
        std::copy(parms.begin(), parms.end(), r.begin() + 4);
        return r;
    }

    static std::pair<std::optional<std::vector<uint8_t>>, bool> Exchange(HANDLE h, const HidChannelInfo& ch, const std::vector<uint8_t>& req, uint8_t slot, uint8_t idx, uint8_t fn) {
        int inLen = std::max(LongLength, ch.inputReportLength);
        HidDeviceSession::DrainInputReports(h, inLen, 6);
        if (!HidDeviceSession::WriteOutputReport(h, req, 250)) return {std::nullopt, false};
        int64_t dl = NowUnixMs() + 400;
        while (NowUnixMs() < dl) {
            auto f = HidDeviceSession::ReadInputReport(h, inLen, 100);
            if (!f.has_value() || f->size() < 6 || (*f)[1] != slot) continue;
            if ((*f)[2] == 0xff || (*f)[2] == 0x8f) {
                if ((*f)[3] != idx || (*f)[4] != static_cast<uint8_t>((fn << 4) | SoftwareId)) continue;
                bool off = (*f)[2] == 0x8f && ((*f)[5] == 0x04 || (*f)[5] == 0x08 || (*f)[5] == 0x09);
                return {std::nullopt, off};
            }
            if ((*f)[2] == idx && (*f)[3] == static_cast<uint8_t>((fn << 4) | SoftwareId))
                return {std::vector<uint8_t>(f->begin() + 4, f->end()), false};
        }
        return {std::nullopt, false};
    }
};

// ===========================================================================
// 4. ControllersDriver (DualSense / DS4 / Switch / 8BitDo)
// ===========================================================================
class ControllersDriver final : public IHidBatteryDriver {
    uint8_t _switchCounter = 0;
    static const HidChannelInfo* FindPad(const HidLogicalDevice& d) {
        for (const auto& c : d.channels) if (c.usagePage == 0x01 && (c.usage == 0x05 || c.usage == 0x04)) return &c;
        return nullptr;
    }
    static bool IsDualSense(int pid) { return pid == 0x0ce6 || pid == 0x0df2; }
    static bool IsDs4(int pid) { return pid == 0x05c4 || pid == 0x09cc || pid == 0x0ba0; }
    static bool IsNintendo(int pid) { return pid == 0x2009 || pid == 0x2006 || pid == 0x2007; }
    static bool Is8BitDo(int pid) { return pid == 0x6012 || pid == 0x6011 || pid == 0x202f || pid == 0x310b; }

public:
    std::string DriverId() const override { return "controllers"; }
    bool Matches(const HidLogicalDevice& d) const override {
        if (d.vendorId == 0x054c && (IsDualSense(d.productId) || IsDs4(d.productId))) return FindPad(d) != nullptr;
        if (d.vendorId == 0x057e && IsNintendo(d.productId)) return FindPad(d) != nullptr;
        if (d.vendorId == 0x2dc8 && Is8BitDo(d.productId)) return true;
        return false;
    }

    HidDriverOutcome ReadBattery(const HidLogicalDevice& d) override {
        const auto* ch = FindPad(d);
        std::string name = d.product.empty() ? "Game Controller" : d.product;
        if (!ch) return HidDriverOutcome{false, true, false, std::nullopt, std::nullopt, name, std::string("controller"), std::nullopt, std::nullopt, std::string("no pad channel")};
        auto h = HidDeviceSession::OpenReadWrite(ch->path);
        if (!h.IsValid()) return HidDriverOutcome{false, true, false, std::nullopt, std::nullopt, name, std::string("controller"), std::nullopt, std::nullopt, std::string("cannot open")};

        int inLen = std::max(78, ch->inputReportLength);
        HidDeviceSession::DrainInputReports(h.Get(), inLen);
        if (d.vendorId == 0x057e) {
            _switchCounter = static_cast<uint8_t>((_switchCounter + 1) & 0x0f);
            std::vector<uint8_t> req = {0x01, _switchCounter, 0x00, 0x01, 0x40, 0x40, 0x00, 0x01, 0x40, 0x40, 0x02};
            HidDeviceSession::WriteOutputReport(h.Get(), req, 250);
            static const int lvls[] = {10, 25, 50, 75, 100};
            int64_t dl = NowUnixMs() + 1400;
            while (NowUnixMs() < dl) {
                auto f = HidDeviceSession::ReadInputReport(h.Get(), inLen, 120);
                if (!f.has_value() || f->size() < 3 || ((*f)[0] != 0x21 && (*f)[0] != 0x30)) continue;
                int lvl = (*f)[2] >> 5;
                if (lvl <= 4) return HidDriverOutcome{true, false, false, lvls[lvl], ((*f)[2] & 0x10) != 0, name, std::string("controller"), std::string("Nintendo"), std::string("bluetooth"), std::nullopt};
            }
            return HidDriverOutcome{false, true, false, std::nullopt, std::nullopt, name, std::string("controller"), std::string("Nintendo"), std::string("bluetooth"), std::nullopt};
        }

        int64_t dl = NowUnixMs() + 1400;
        bool askedFull = false;
        while (NowUnixMs() < dl) {
            auto f = HidDeviceSession::ReadInputReport(h.Get(), inLen, 100);
            if (!f.has_value() || f->empty()) continue;
            if (d.vendorId == 0x054c) {
                if (d.isBluetooth && (*f)[0] == 0x01 && !askedFull) { askedFull = true; HidDeviceSession::GetFeatureReport(h.Get(), 0x05, 41); }
                if (IsDualSense(d.productId)) {
                    if ((*f)[0] != (d.isBluetooth ? 0x31 : 0x01)) continue;
                    size_t idx = d.isBluetooth ? 54 : 53;
                    if (f->size() <= idx) continue;
                    uint8_t st = (*f)[idx];
                    int units = st & 0x0f, state = st >> 4;
                    if (state > 2) continue;
                    int cap = state == 2 ? 100 : std::min(100, units * 10 + 5);
                    return HidDriverOutcome{true, false, false, cap, state == 1 || state == 2, name, std::string("controller"), std::string("Sony"), std::string(d.isBluetooth ? "bluetooth" : "usb"), std::nullopt};
                } else {
                    if ((*f)[0] != (d.isBluetooth ? 0x11 : 0x01)) continue;
                    size_t idx = d.isBluetooth ? 32 : 30;
                    if (f->size() <= idx) continue;
                    uint8_t st = (*f)[idx];
                    int units = st & 0x0f;
                    bool cable = (st & 0x10) != 0;
                    int cap = (cable && units == 11) ? 100 : std::min(100, std::min(units, 10) * 10 + 5);
                    return HidDriverOutcome{true, false, false, cap, cable, name, std::string("controller"), std::string("Sony"), std::string(d.isBluetooth ? "bluetooth" : "usb"), std::nullopt};
                }
            } else if (d.vendorId == 0x2dc8 && f->size() >= 15 && ((*f)[0] == 0x01 || (*f)[0] == 0x03 || (*f)[0] == 0x04)) {
                int lvl = (*f)[14] & 0x7f;
                if (lvl >= 1 && lvl <= 100)
                    return HidDriverOutcome{true, false, false, lvl, lvl < 100 && ((*f)[14] & 0x80) != 0, name, std::string("controller"), std::string("8BitDo"), std::string(d.isBluetooth ? "bluetooth" : "2.4g"), std::nullopt};
            }
        }
        return HidDriverOutcome{false, true, false, std::nullopt, std::nullopt, name, std::string("controller"), std::nullopt, std::nullopt, std::string("controller not answering")};
    }
};

// ===========================================================================
// 5. TabledHidDriver (HECATE / ASUS ROG / SteelSeries / HyperX / Corsair / ATK / MCHOSE)
// ===========================================================================
class TabledHidDriver final : public IHidBatteryDriver {
    static const HidChannelInfo* FindTabledChannel(const HidLogicalDevice& d, int& outSpecIdx) {
        outSpecIdx = -1;
        if (d.vendorId == 0x35bb) {
            for (int p : {0xa00b, 0xa228, 0xa23f, 0xa211, 0xa229, 0xa23e}) {
                if (d.productId == p) {
                    outSpecIdx = 0;
                    for (const auto& c : d.channels) if (c.usagePage == 0xff02 && c.usage == 0x02) return &c;
                    for (const auto& c : d.channels) if (c.usagePage >= 0xff00) return &c;
                }
            }
        }
        if (d.vendorId == 0x0b05) {
            for (int p : {0x1ace, 0x1a72, 0x1a70, 0x1a32, 0x1a68, 0x1949, 0x1947, 0x1a89}) {
                if (d.productId == p) {
                    outSpecIdx = 1;
                    for (const auto& c : d.channels) if (c.usagePage == 0xff00 && c.usage == 0x01) return &c;
                    for (const auto& c : d.channels) if (c.usagePage >= 0xff00) return &c;
                }
            }
        }
        if (d.vendorId == 0x3554) {
            outSpecIdx = 2;
            for (const auto& c : d.channels) if (c.usagePage == 0xff02 && c.usage == 0x02) return &c;
            for (const auto& c : d.channels) if (c.usagePage == 0xffb2) return &c;
            for (const auto& c : d.channels) if (c.usagePage >= 0xff00) return &c;
        }
        if (d.vendorId == 0x36a7) {
            outSpecIdx = 3;
            for (const auto& c : d.channels) if (c.usagePage == 0xff01 || c.usagePage == 0xff0b || c.usagePage == 0xff90) return &c;
            for (const auto& c : d.channels) if (c.usagePage >= 0xff00) return &c;
        }
        return nullptr;
    }

public:
    std::string DriverId() const override { return "tabled"; }
    bool Matches(const HidLogicalDevice& d) const override { int idx = -1; return FindTabledChannel(d, idx) != nullptr; }

    HidDriverOutcome ReadBattery(const HidLogicalDevice& d) override {
        int spec = -1;
        const auto* ch = FindTabledChannel(d, spec);
        if (!ch) return HidDriverOutcome{false, false, false};
        auto h = HidDeviceSession::OpenReadWrite(ch->path);
        if (!h.IsValid()) return HidDriverOutcome{false, true, false, std::nullopt, std::nullopt, d.product};
        int inLen = std::max(65, ch->inputReportLength);
        HidDeviceSession::DrainInputReports(h.Get(), inLen, 4);

        if (spec == 0) {
            bool wired = d.productId == 0xa211 || d.productId == 0xa229 || d.productId == 0xa23e;
            uint8_t rep = wired ? 0xe0 : 0xd0;
            HidDeviceSession::WriteOutputReport(h.Get(), {rep, 0x35, 0xbb, 0x01, 0x00}, 250);
            int64_t dl = NowUnixMs() + 900;
            while (NowUnixMs() < dl) {
                auto f = HidDeviceSession::ReadInputReport(h.Get(), inLen, 120);
                if (!f.has_value() || f->size() < 8 || (*f)[0] != rep || (*f)[1] != 0x35 || (*f)[2] != 0xbb || (*f)[3] < 3 || (*f)[4] != 0) continue;
                if (rep == 0xd0 && (*f)[5] != 1) return HidDriverOutcome{false, true, true, std::nullopt, std::nullopt, d.product, std::string("headset"), std::string("HECATE")};
                int lvl = (*f)[6] % 101;
                if (lvl >= 1) return HidDriverOutcome{true, false, false, lvl, (*f)[3] >= 4 && ((*f)[7] % 3 == 1), d.product, std::string("headset"), std::string("HECATE"), std::string(wired ? "usb" : "2.4g")};
            }
        } else if (spec == 1) {
            auto req = PadBytes({0x00, 0x12, 0x07}, std::max(65, ch->outputReportLength));
            HidDeviceSession::WriteOutputReport(h.Get(), req, 250);
            int64_t dl = NowUnixMs() + 1000;
            while (NowUnixMs() < dl) {
                auto f = HidDeviceSession::ReadInputReport(h.Get(), inLen, 120);
                if (f.has_value() && f->size() >= 6 && (*f)[0] == 0x12 && (*f)[1] == 0x07 && (*f)[4] >= 1 && (*f)[4] <= 100)
                    return HidDriverOutcome{true, false, false, static_cast<int>((*f)[4]), f->size() > 5 && (*f)[5] == 1, d.product, std::string("mouse"), std::string("ASUS")};
            }
        } else if (spec == 2) {
            auto req = PadBytes({0x08, 0, 0, 0, 0, 0x04}, std::max(17, ch->outputReportLength));
            req[16] = 0x49;
            HidDeviceSession::WriteOutputReport(h.Get(), req, 250);
            int64_t dl = NowUnixMs() + 1000;
            while (NowUnixMs() < dl) {
                auto f = HidDeviceSession::ReadInputReport(h.Get(), inLen, 120);
                if (f.has_value() && f->size() >= 8 && (*f)[0] == 0x08 && (*f)[6] >= 1 && (*f)[6] <= 100)
                    return HidDriverOutcome{true, false, false, static_cast<int>((*f)[6]), (*f)[7] == 1, d.product, std::string("mouse"), std::string("ATK / VXE")};
            }
        } else if (spec == 3) {
            auto req = PadBytes({0x4d, 0x01, 0x01, 0, 0, 0x09, 0, 0, 0x08}, 64);
            HidDeviceSession::WriteOutputReport(h.Get(), req, 250);
            int64_t dl = NowUnixMs() + 1000;
            while (NowUnixMs() < dl) {
                auto f = HidDeviceSession::ReadInputReport(h.Get(), inLen, 120);
                if (f.has_value() && f->size() >= 21 && (*f)[0] == 0x4d && (*f)[4] == 0x00 && (*f)[5] == 0x09 && (*f)[20] >= 1 && (*f)[20] <= 100)
                    return HidDriverOutcome{true, false, false, static_cast<int>((*f)[20]), (*f)[19] == 1, d.product, std::string("mouse"), std::string("MCHOSE")};
            }
        }
        return HidDriverOutcome{false, true, false, std::nullopt, std::nullopt, d.product};
    }
};

// ===========================================================================
// 6. UniversalChipsetDriver (跨品牌 5 大芯片方案族 + 指数退避)
// ===========================================================================
class UniversalChipsetDriver final : public IHidBatteryDriver {
    enum class Family { AkkoTelink, CompxKb20, SonixOrVia, YjxMouse, Sinowealth };
    struct BackoffState { int misses = 0; int64_t nextTryMs = 0; };

    std::unordered_map<std::string, Family> _working;
    std::unordered_map<std::string, BackoffState> _backoff;

    static const HidChannelInfo* FindAkko(const HidLogicalDevice& d) {
        for (const auto& c : d.channels) if (c.usagePage == 0xff1c && c.usage == 0x0092 && (c.outputReportLength >= 8 || c.inputReportLength >= 10)) return &c;
        return nullptr;
    }
    static const HidChannelInfo* FindCompx(const HidLogicalDevice& d) {
        for (const auto& c : d.channels) if (c.usagePage == 0xff02 && c.usage == 0x0002 && (c.outputReportLength == 20 || c.inputReportLength == 20)) return &c;
        return nullptr;
    }
    static const HidChannelInfo* FindSonix(const HidLogicalDevice& d) {
        for (const auto& c : d.channels) if (c.usagePage == 0xff60 && c.usage == 0x0061 && c.inputReportLength >= 32) return &c;
        for (const auto& c : d.channels) if (c.usagePage == 0xff80 && c.usage == 0x0001 && c.inputReportLength >= 32) return &c;
        return nullptr;
    }
    static const HidChannelInfo* FindYjx(const HidLogicalDevice& d) {
        for (const auto& c : d.channels) if (c.usagePage == 0xff01 && c.usage == 0x0010 && (c.outputReportLength >= 64 || c.inputReportLength >= 10)) return &c;
        return nullptr;
    }
    static const HidChannelInfo* FindSinowealth(const HidLogicalDevice& d) {
        bool hasA0 = false;
        for (const auto& c : d.channels) if (c.usagePage == 0xffa0) { hasA0 = true; break; }
        if (!hasA0) return nullptr;
        for (const auto& c : d.channels) if (c.usagePage == 0xffff && c.featureReportLength >= 65) return &c;
        return nullptr;
    }

    static std::string ResolveKind(const HidLogicalDevice& d, const std::string& fallback) {
        for (const auto& c : d.channels) if (c.usagePage == 0x01 && c.usage == 0x06) return "keyboard";
        for (const auto& c : d.channels) if (c.usagePage == 0x01 && c.usage == 0x02) return "mouse";
        for (const auto& c : d.channels) if (c.usagePage == 0x01 && (c.usage == 0x04 || c.usage == 0x05)) return "controller";
        auto k = GuessKindByName(d.product + " " + d.manufacturer);
        return k == "other" ? fallback : k;
    }

public:
    std::string DriverId() const override { return "universal-chipset"; }

    bool Matches(const HidLogicalDevice& d) const override {
        return FindAkko(d) || FindCompx(d) || FindSonix(d) || FindYjx(d) || FindSinowealth(d);
    }

    void ResetBackoff(const std::string& id = "") {
        if (id.empty()) _backoff.clear();
        else _backoff.erase(id);
    }

    static int ComputeBackoffSeconds(bool hadKnown, int missCount) {
        if (hadKnown) return 20;
        int shift = std::clamp(missCount - 1, 0, 4);
        return std::min(300, 30 << shift);
    }

    static std::tuple<bool, bool, int, bool> ParseAkkoTelinkReply(const std::vector<uint8_t>& f) {
        if (f.size() < 10 || f[0] != 0x04 || f[3] != 0x1a) return {false, false, 0, false};
        int lvl = f[8];
        if (lvl == 0) return {true, true, 0, false};
        if (lvl > 100) return {false, false, 0, false};
        return {true, false, lvl, f[9] == 0x01 || f[9] == 0x03};
    }

    static std::vector<uint8_t> BuildCompxKbFrame(uint8_t cmd, uint8_t arg) {
        std::vector<uint8_t> f(20, 0);
        f[0] = 0x13; f[1] = cmd; f[2] = arg;
        int sum = 0;
        for (int i = 0; i < 19; i++) sum += f[i];
        f[19] = static_cast<uint8_t>(sum & 0xff);
        return f;
    }

    static std::tuple<bool, bool, int, bool> ParseCompxKbReply(const std::vector<uint8_t>& f) {
        if (f.size() < 8 || f[0] != 0x13) return {false, false, 0, false};
        if (f[1] == 0x0a && f[4] == 0x04 && f[5] == 0x02 && f[6] == 0x00) return {true, true, 0, false};
        if (f[1] == 0x0a && f[4] == 0x04 && f[5] == 0x05 && f[6] >= 1 && f[6] <= 100)
            return {true, false, f[6], (f[7] & 0xf0) != 0 && (f[7] & 0x0f) == 0};
        if (f[1] == 0x4a && f[4] == 0x02 && f[5] >= 1 && f[5] <= 100)
            return {true, false, f[5], (f[6] & 0xf0) != 0 && (f[6] & 0x0f) == 0};
        return {false, false, 0, false};
    }

    static std::tuple<bool, bool, int> ParseSonix2001Reply(const std::vector<uint8_t>& f) {
        if (f.size() < 4) return {false, false, 0};
        size_t o = (f.size() >= 5 && f[0] == 0x00 && f[1] == 0x20) ? 1 : 0;
        if (f[o] != 0x20 || f[o + 1] != 0x01 || f[o + 2] != 0x00) return {false, false, 0};
        int lvl = f[o + 3];
        if (lvl == 0) return {true, true, 0};
        return {true, false, std::min(lvl, 100)};
    }

    static std::tuple<bool, int, bool> ParseSonixDeviceInfoReply(const std::vector<uint8_t>& f) {
        if (f.size() < 27) return {false, 0, false};
        size_t o = (f[0] == 0x00 && f[1] == 0x55) ? 1 : 0;
        if (f.size() < o + 27 || f[o] != 0x55 || f[o + 1] != 0x10) return {false, 0, false};
        int lvl = f[o + 25];
        if (lvl < 1 || lvl > 100) return {false, 0, false};
        return {true, lvl, f[o + 26] == 0x01 || f[o + 26] == 0x02};
    }

    static std::tuple<bool, bool, int> ParseViaCustomBatteryReply(const std::vector<uint8_t>& f) {
        if (f.size() < 4) return {false, false, 0};
        size_t o = (f.size() >= 5 && f[0] == 0x00 && f[1] == 0x08) ? 1 : 0;
        if (f[o] != 0x08 || f[o + 1] != 0x00 || f[o + 2] != 0x07) return {false, false, 0};
        int lvl = f[o + 3];
        if (lvl == 0) return {true, true, 0};
        if (lvl > 100) return {false, false, 0};
        return {true, false, lvl};
    }

    static std::optional<int> ParsePmoBatteryReply(const std::vector<uint8_t>& f) {
        size_t o = (f.size() >= 2 && f[0] == 0x00 && f[1] == 0xaa) ? 1 : 0;
        if (f.size() <= o + 8 || f[o] != 0xaa || f[o + 1] != 0x30 || f[o + 2] != 0x00 || f[o + 3] != 0x00) return std::nullopt;
        if (f[o + 7] != 0x55) return std::nullopt;
        int lvl = f[o + 8];
        if (lvl >= 1 && lvl <= 100) return lvl;
        return std::nullopt;
    }

    static std::tuple<bool, int, bool> ParseRainy75V2Reply(const std::vector<uint8_t>& f) {
        if (f.size() < 6) return {false, 0, false};
        size_t o = (f.size() >= 7 && f[0] == 0x00 && f[1] == 0xbe && f[2] == 0xbb) ? 1 : 0;
        if (f.size() < o + 6 || f[o] != 0xbe || f[o + 1] != 0xbb) return {false, 0, false};
        int len = f[o + 2];
        if (len != 0x06 && len != 0x0a && len != 0x0e) return {false, 0, false};
        if (f.size() < o + len || f[o + len - 1] != 0xed) return {false, 0, false};
        int pct = f[o + 3], st = f[o + 4];
        if (pct < 1 || pct > 100 || st > 2) return {false, 0, false};
        return {true, pct, st == 2};
    }

    static std::tuple<bool, bool, int, bool> ParseYjxReply(const std::vector<uint8_t>& f) {
        if (f.size() < 10) return {false, false, 0, false};
        if ((f[0] != 0xaa && f[0] != 0xf0) || f[1] != 0x30) {
            if (f.size() >= 9 && f[0] == 0xaa && f[1] == 0xed && f[8] == 0x02) return {true, true, 0, false};
            return {false, false, 0, false};
        }
        int lvl = f[8];
        if (lvl == 0 || lvl > 100) return {true, true, 0, false};
        return {true, false, lvl, f[9] == 1};
    }

    HidDriverOutcome ReadBattery(const HidLogicalDevice& d) override {
        std::vector<Family> cands;
        if (FindAkko(d)) cands.push_back(Family::AkkoTelink);
        if (FindCompx(d)) cands.push_back(Family::CompxKb20);
        if (FindSonix(d)) cands.push_back(Family::SonixOrVia);
        if (FindYjx(d)) cands.push_back(Family::YjxMouse);
        if (FindSinowealth(d)) cands.push_back(Family::Sinowealth);

        bool hasWorking = false;
        auto wit = _working.find(d.id);
        if (wit != _working.end()) {
            hasWorking = true;
            auto it = std::find(cands.begin(), cands.end(), wit->second);
            if (it != cands.end()) { cands.erase(it); cands.insert(cands.begin(), wit->second); }
        }

        int64_t now = NowUnixMs();
        auto bit = _backoff.find(d.id);
        if (bit != _backoff.end() && now < bit->second.nextTryMs) {
            return HidDriverOutcome{false, true, false, std::nullopt, std::nullopt, d.product, ResolveKind(d, "keyboard"), d.manufacturer, std::string("2.4g"), std::string("chipset protocol no answer (backoff)")};
        }

        std::optional<HidDriverOutcome> lastFailure;
        for (Family fam : cands) {
            HidDriverOutcome o;
            switch (fam) {
                case Family::AkkoTelink: o = ReadAkko(d); break;
                case Family::CompxKb20: o = ReadCompx(d); break;
                case Family::SonixOrVia: o = ReadSonix(d); break;
                case Family::YjxMouse: o = ReadYjx(d); break;
                case Family::Sinowealth: o = ReadSinowealth(d); break;
            }
            if (o.success || o.isConfirmedOff) {
                _working[d.id] = fam;
                _backoff.erase(d.id);
                return o;
            }
            if (!lastFailure.has_value()) lastFailure = o;
        }

        int misses = (bit != _backoff.end() ? bit->second.misses : 0) + 1;
        int waitSec = ComputeBackoffSeconds(hasWorking, misses);
        _backoff[d.id] = BackoffState{misses, now + static_cast<int64_t>(waitSec) * 1000LL};

        if (lastFailure.has_value()) return *lastFailure;
        return HidDriverOutcome{false, true, false, std::nullopt, std::nullopt, d.product, ResolveKind(d, "other"), d.manufacturer, std::string("2.4g"), std::string("chipset protocol no answer")};
    }

private:
    static HidDriverOutcome ReadAkko(const HidLogicalDevice& d) {
        const auto* ch = FindAkko(d);
        if (!ch) return {};
        std::string kind = ResolveKind(d, "mouse");
        std::string name = d.product.empty() ? "Wireless Peripheral" : d.product;
        std::string vendor = d.manufacturer.empty() ? "Telink / Akko" : d.manufacturer;
        auto h = HidDeviceSession::OpenReadWrite(ch->path);
        if (!h.IsValid()) return {false, false, false, std::nullopt, std::nullopt, name, kind, vendor, std::nullopt, std::string("cannot open")};
        int outLen = std::max(8, ch->outputReportLength), inLen = std::max(64, ch->inputReportLength);
        bool isKb = kind == "keyboard";
        HidDeviceSession::DrainInputReports(h.Get(), inLen, 6);
        for (auto req : {PadBytes({0x04, 0x00, 0x00, 0x1a, 0x06}, outLen), PadBytes({0x04, 0x20, 0x00, 0x1a, 0x06}, outLen)}) {
            int bursts = isKb ? 5 : 1;
            for (int b = 0; b < bursts; b++) {
                if (!HidDeviceSession::WriteOutputReport(h.Get(), req, 200)) break;
                int64_t dl = NowUnixMs() + (isKb ? 150 : 500);
                while (NowUnixMs() < dl) {
                    auto f = HidDeviceSession::ReadInputReport(h.Get(), inLen, 80);
                    if (!f.has_value()) continue;
                    auto [m, off, cap, chg] = ParseAkkoTelinkReply(*f);
                    if (!m) continue;
                    if (off) return {false, true, true, std::nullopt, std::nullopt, name, kind, vendor, std::string("2.4g"), std::string(kind + " is off")};
                    return {true, false, false, cap, chg, name, kind, vendor, std::string("2.4g"), std::nullopt};
                }
                if (isKb) Sleep(120);
            }
        }
        return {false, true, false, std::nullopt, std::nullopt, name, kind, vendor, std::string("2.4g"), std::string("akko/telink no answer")};
    }

    static HidDriverOutcome ReadCompx(const HidLogicalDevice& d) {
        const auto* ch = FindCompx(d);
        if (!ch) return {};
        std::string kind = ResolveKind(d, "keyboard");
        std::string name = d.product.empty() ? "Wireless Keyboard" : d.product;
        std::string vendor = d.manufacturer.empty() ? "Compx" : d.manufacturer;
        auto h = HidDeviceSession::OpenReadWrite(ch->path);
        if (!h.IsValid()) return {false, false, false, std::nullopt, std::nullopt, name, kind, vendor, std::nullopt, std::string("cannot open")};
        int inLen = std::max(20, ch->inputReportLength);
        HidDeviceSession::DrainInputReports(h.Get(), inLen, 6);
        for (auto req : {BuildCompxKbFrame(0x05, 0x01), BuildCompxKbFrame(0x4a, 0x01), BuildCompxKbFrame(0x4a, 0x00)}) {
            if (!HidDeviceSession::WriteOutputReport(h.Get(), req, 200)) continue;
            Sleep(50);
            int64_t dl = NowUnixMs() + 450;
            while (NowUnixMs() < dl) {
                auto f = HidDeviceSession::ReadInputReport(h.Get(), inLen, 100);
                if (!f.has_value()) continue;
                auto [m, off, cap, chg] = ParseCompxKbReply(*f);
                if (!m) continue;
                if (off) return {false, true, true, std::nullopt, std::nullopt, name, kind, vendor, std::string("2.4g"), std::string("keyboard is off")};
                return {true, false, false, cap, chg, name, kind, vendor, std::string("2.4g"), std::nullopt};
            }
        }
        return {false, true, false, std::nullopt, std::nullopt, name, kind, vendor, std::string("2.4g"), std::string("compx 20B no answer")};
    }

    static HidDriverOutcome ReadSonix(const HidLogicalDevice& d) {
        const auto* ch = FindSonix(d);
        if (!ch) return {};
        std::string kind = ResolveKind(d, "keyboard");
        std::string name = d.product.empty() ? "Wireless Keyboard" : d.product;
        std::string vendor = d.manufacturer.empty() ? "SONiX / VIA" : d.manufacturer;
        auto h = HidDeviceSession::OpenReadWrite(ch->path);
        if (!h.IsValid()) return {false, false, false, std::nullopt, std::nullopt, name, kind, vendor, std::nullopt, std::string("cannot open")};
        int outLen = std::max(33, ch->outputReportLength), inLen = std::max(33, ch->inputReportLength);
        auto sonix2001 = PadBytes({0x00, 0x20, 0x01}, outLen);
        if (outLen >= 33) sonix2001[32] = 0x21;
        auto sonixInfo = PadBytes({0x00, 0xaa, 0x10, 0x18}, outLen);
        auto viaCustom = PadBytes({0x00, 0x08, 0x00, 0x07}, outLen);
        HidDeviceSession::DrainInputReports(h.Get(), inLen, 4);

        for (int idx = 0; idx < 3; idx++) {
            const auto& req = (idx == 0) ? sonix2001 : (idx == 1 ? sonixInfo : viaCustom);
            if (!HidDeviceSession::WriteOutputReport(h.Get(), req, 200)) continue;
            int64_t dl = NowUnixMs() + 260;
            while (NowUnixMs() < dl) {
                auto f = HidDeviceSession::ReadInputReport(h.Get(), inLen, 90);
                if (!f.has_value()) continue;
                if (idx == 0) {
                    auto [m, off, cap] = ParseSonix2001Reply(*f);
                    if (m) return off ? HidDriverOutcome{false, true, true, std::nullopt, std::nullopt, name, kind, vendor, std::string("2.4g"), std::string("keyboard is off")} : HidDriverOutcome{true, false, false, cap, false, name, kind, vendor, std::string("2.4g"), std::nullopt};
                } else if (idx == 1) {
                    auto [m, cap, chg] = ParseSonixDeviceInfoReply(*f);
                    if (m) return {true, false, false, cap, chg, name, kind, vendor, std::string("2.4g"), std::nullopt};
                } else {
                    auto [m, off, cap] = ParseViaCustomBatteryReply(*f);
                    if (m) return off ? HidDriverOutcome{false, true, true, std::nullopt, std::nullopt, name, kind, vendor, std::string("2.4g"), std::string("keyboard is off")} : HidDriverOutcome{true, false, false, cap, false, name, kind, vendor, std::string("2.4g"), std::nullopt};
                }
            }
        }

        if (ch->usagePage == 0xff60 && ch->usage == 0x0061 && (outLen == 33 || outLen == 65)) {
            uint8_t pLen = static_cast<uint8_t>(outLen - 1 - 8);
            bool started = false;
            if (HidDeviceSession::WriteOutputReport(h.Get(), PadBytes({0x00, 0xaa, 0x10, 0x00, 0x00, pLen}, outLen), 200)) {
                int64_t sdl = NowUnixMs() + 260;
                while (NowUnixMs() < sdl) {
                    auto f = HidDeviceSession::ReadInputReport(h.Get(), inLen, 90);
                    if (f.has_value()) {
                        size_t o = (f->size() >= 2 && (*f)[0] == 0x00 && (*f)[1] == 0xaa) ? 1 : 0;
                        if (f->size() > o + 7 && (*f)[o] == 0xaa && (*f)[o + 7] == 0x55) { started = true; break; }
                    }
                }
            }
            if (started) {
                std::optional<int> lvl;
                if (HidDeviceSession::WriteOutputReport(h.Get(), PadBytes({0x00, 0xaa, 0x30, 0x00, 0x00, 0x18}, outLen), 200)) {
                    int64_t bdl = NowUnixMs() + 300;
                    while (NowUnixMs() < bdl) {
                        auto f = HidDeviceSession::ReadInputReport(h.Get(), inLen, 90);
                        if (f.has_value()) { lvl = ParsePmoBatteryReply(*f); if (lvl.has_value()) break; }
                    }
                }
                HidDeviceSession::WriteOutputReport(h.Get(), PadBytes({0x00, 0xaa, 0x11, 0x00, 0x00, pLen}, outLen), 150);
                if (lvl.has_value()) return {true, false, false, *lvl, false, name, kind, vendor, std::string("2.4g"), std::nullopt};
            }
        }

        if (ch->usagePage == 0xff60 && ch->usage == 0x0061 && outLen >= 65) {
            if (HidDeviceSession::WriteOutputReport(h.Get(), PadBytes({0x00, 0xbe, 0xbb, 0x04, 0xed}, outLen), 200)) {
                int64_t rdl = NowUnixMs() + 260;
                while (NowUnixMs() < rdl) {
                    auto f = HidDeviceSession::ReadInputReport(h.Get(), inLen, 90);
                    if (!f.has_value()) continue;
                    auto [m, cap, chg] = ParseRainy75V2Reply(*f);
                    if (m) return {true, false, false, cap, chg, name, kind, vendor, std::string("2.4g"), std::nullopt};
                }
            }
        }

        return {false, true, false, std::nullopt, std::nullopt, name, kind, vendor, std::string("2.4g"), std::string("ff60/ff80 protocol no answer")};
    }

    static HidDriverOutcome ReadYjx(const HidLogicalDevice& d) {
        const auto* ch = FindYjx(d);
        if (!ch) return {};
        std::string kind = ResolveKind(d, "mouse");
        std::string name = d.product.empty() ? "Wireless Mouse" : d.product;
        std::string vendor = d.manufacturer.empty() ? "YJX" : d.manufacturer;
        auto h = HidDeviceSession::OpenReadWrite(ch->path);
        if (!h.IsValid()) return {false, false, false, std::nullopt, std::nullopt, name, kind, vendor, std::nullopt, std::string("cannot open")};
        int inLen = std::max(64, ch->inputReportLength);
        HidDeviceSession::DrainInputReports(h.Get(), inLen, 4);
        for (auto req : {PadBytes({0x00, 0x55, 0x30, 0xa5, 0x0b, 0x2e, 0x01, 0x01, 0x01}, std::max(65, ch->outputReportLength)), PadBytes({0xf0, 0x30, 0x01}, std::max(64, ch->outputReportLength))}) {
            if (!HidDeviceSession::WriteOutputReport(h.Get(), req, 200)) continue;
            int64_t dl = NowUnixMs() + 450;
            while (NowUnixMs() < dl) {
                auto f = HidDeviceSession::ReadInputReport(h.Get(), inLen, 100);
                if (!f.has_value()) continue;
                auto [m, off, cap, chg] = ParseYjxReply(*f);
                if (!m) continue;
                if (off) return {false, true, true, std::nullopt, std::nullopt, name, kind, vendor, std::string("2.4g"), std::string(kind + " is off")};
                return {true, false, false, cap, chg, name, kind, vendor, std::string("2.4g"), std::nullopt};
            }
        }
        return {false, true, false, std::nullopt, std::nullopt, name, kind, vendor, std::string("2.4g"), std::string("yjx no answer")};
    }

    static HidDriverOutcome ReadSinowealth(const HidLogicalDevice& d) {
        const auto* ch = FindSinowealth(d);
        if (!ch) return {};
        std::string kind = ResolveKind(d, "mouse");
        std::string name = d.product.empty() ? "Wireless Mouse" : d.product;
        std::string vendor = d.manufacturer.empty() ? "Sinowealth" : d.manufacturer;
        auto h = HidDeviceSession::OpenReadWrite(ch->path);
        if (!h.IsValid()) return {false, false, false, std::nullopt, std::nullopt, name, kind, vendor, std::nullopt, std::string("cannot open")};
        auto req = PadBytes({0x00, 0x00, 0x00, 0x02, 0x02, 0x00, 0x83}, 65);
        if (!HidDeviceSession::SendFeatureReport(h.Get(), req))
            return {false, true, false, std::nullopt, std::nullopt, name, kind, vendor, std::string("2.4g"), std::string("set-feature failed")};
        for (int i = 0; i < 6; i++) {
            Sleep(50);
            auto f = HidDeviceSession::GetFeatureReport(h.Get(), 0x00, 65);
            if (!f.has_value() || f->size() < 9) continue;
            uint8_t st = (*f)[1];
            if (st == 0xa4) return {false, true, true, std::nullopt, std::nullopt, name, kind, vendor, std::string("2.4g"), std::string(kind + " is asleep or off")};
            if (st == 0xa1 && (*f)[4] == 0x02 && (*f)[6] == 0x83 && (*f)[8] >= 1 && (*f)[8] <= 100)
                return {true, false, false, static_cast<int>((*f)[8]), (*f)[7] == 1, name, kind, vendor, std::string("2.4g"), std::nullopt};
        }
        return {false, true, false, std::nullopt, std::nullopt, name, kind, vendor, std::string("2.4g"), std::string("sinowealth no answer")};
    }
};

// ===========================================================================
// 7. GenericCalibratedDriver & HidDriverManager
// ===========================================================================
class GenericCalibratedDriver {
public:
    static int MapRawToPercent(int raw, int minRaw, int maxRaw) {
        if (maxRaw <= minRaw) return std::clamp(raw, 0, 100);
        double ratio = static_cast<double>(raw - minRaw) / (maxRaw - minRaw);
        return std::clamp(static_cast<int>(std::lround(ratio * 100.0)), 0, 100);
    }

    static HidDriverOutcome ReadProfile(const HidLogicalDevice& d, const CustomProfile& prof) {
        const HidChannelInfo* ch = nullptr;
        for (const auto& c : d.channels) if (c.usagePage == prof.usagePage && (prof.usage == 0 || c.usage == prof.usage)) { ch = &c; break; }
        if (!ch) for (const auto& c : d.channels) if (c.usagePage == prof.usagePage) { ch = &c; break; }
        if (!ch) return {false, true, false, std::nullopt, std::nullopt, prof.name, prof.kind, std::string("Custom"), std::string("2.4g"), std::string("channel missing")};

        auto h = HidDeviceSession::OpenReadWrite(ch->path);
        if (!h.IsValid()) return {false, true, false, std::nullopt, std::nullopt, prof.name, prof.kind, std::string("Custom"), std::string("2.4g"), std::string("cannot open")};

        std::optional<std::vector<uint8_t>> frame;
        if (prof.reportKind == "feature") {
            frame = HidDeviceSession::GetFeatureReport(h.Get(), static_cast<uint8_t>(prof.reportId), prof.readLength);
        } else {
            frame = HidDeviceSession::ReadInputReport(h.Get(), std::max(64, prof.readLength), 250);
        }
        if (!frame.has_value() || prof.byteOffset < 0 || static_cast<size_t>(prof.byteOffset) >= frame->size())
            return {false, true, false, std::nullopt, std::nullopt, prof.name, prof.kind, std::string("Custom"), std::string("2.4g"), std::string("no frame")};

        int pct = MapRawToPercent((*frame)[prof.byteOffset], prof.scaleMin, prof.scaleMax);
        return {true, false, false, pct, false, prof.name, prof.kind, std::string("Custom"), std::string("2.4g"), std::nullopt};
    }
};

class HidDriverManager {
    RazerDriver _razer;
    FlydigiDriver _flydigi;
    LogitechHidppDriver _hidpp;
    ControllersDriver _controllers;
    TabledHidDriver _tabled;
    UniversalChipsetDriver _universal;
    std::vector<IHidBatteryDriver*> _drivers;
    std::unordered_map<std::string, std::string> _workingDriverId;

public:
    HidDriverManager() {
        _drivers = {&_razer, &_flydigi, &_hidpp, &_controllers, &_tabled, &_universal};
    }

    void ResetBackoffs() { _universal.ResetBackoff(); }

    static std::string InferDeviceKind(const HidLogicalDevice& dev) {
        std::string text = ToLowerAscii(dev.product + " " + dev.manufacturer);
        if (text.find("headset") != std::string::npos || text.find("headphone") != std::string::npos ||
            text.find("earbud") != std::string::npos || text.find("blackshark") != std::string::npos ||
            text.find("kraken") != std::string::npos || text.find("barracuda") != std::string::npos)
            return "headset";
        if (text.find("controller") != std::string::npos || text.find("gamepad") != std::string::npos ||
            text.find("dualsense") != std::string::npos || text.find("dualshock") != std::string::npos ||
            text.find("apex") != std::string::npos || text.find("vader") != std::string::npos)
            return "controller";
        if (text.find("keyboard") != std::string::npos || text.find("kbd") != std::string::npos ||
            text.find("evo") != std::string::npos || text.find("rainy") != std::string::npos ||
            text.find("keychron") != std::string::npos || text.find("nuphy") != std::string::npos)
            return "keyboard";
        if (text.find("mouse") != std::string::npos || text.find("viper") != std::string::npos ||
            text.find("deathadder") != std::string::npos || text.find("basilisk") != std::string::npos)
            return "mouse";

        bool hasKbd = false, hasMouse = false, hasPad = false;
        for (const auto& c : dev.channels) {
            if (c.usagePage == 0x01 && c.usage == 0x06) hasKbd = true;
            if (c.usagePage == 0x01 && c.usage == 0x02) hasMouse = true;
            if (c.usagePage == 0x01 && (c.usage == 0x04 || c.usage == 0x05)) hasPad = true;
        }
        if (hasPad) return "controller";
        if (hasKbd && !hasMouse) return "keyboard";
        if (hasMouse && !hasKbd) return "mouse";
        if (hasKbd) return "keyboard";
        return GuessKindByName(dev.product);
    }

    static bool IsLikelyWirelessPeripheral(const HidLogicalDevice& dev) {
        std::string text = ToLowerAscii(dev.product + " " + dev.manufacturer);
        static const char* noise[] = {"aura", "led controller", "rgb", "lighting", "hid i2c", "monitor", "display", "g1500 bar", "soundbar", "virtual", "vjoy", "vigem", "touchpad", "trackpad"};
        for (const char* kw : noise) if (text.find(kw) != std::string::npos) return false;

        bool hasStdInput = false, hasVendorCh = false;
        for (const auto& c : dev.channels) {
            if (c.usagePage == 0x01 && (c.usage == 0x02 || c.usage == 0x04 || c.usage == 0x05 || c.usage == 0x06)) hasStdInput = true;
            if (c.usagePage >= 0xff00) hasVendorCh = true;
        }
        if (!hasStdInput) {
            static const char* dockNoise[] = {"dock", "cd2", "charging base", "charger", "cradle"};
            for (const char* kw : dockNoise) if (text.find(kw) != std::string::npos) return false;
        }

        std::string kind = InferDeviceKind(dev);
        if (kind != "keyboard" && kind != "mouse" && kind != "headset" && kind != "controller") return false;

        bool hasAudioHint = kind == "headset" && (text.find("headset") != std::string::npos || text.find("headphone") != std::string::npos ||
            text.find("earbud") != std::string::npos || text.find("blackshark") != std::string::npos || text.find("kraken") != std::string::npos || text.find("barracuda") != std::string::npos);
        if (!hasStdInput && !hasAudioHint) return false;
        if (dev.isBluetooth) return true;

        static const char* wirelessKw[] = {"2.4g", "wireless", "dongle", "receiver", "无线", "接收器", "bluetooth", "tri-mode", "三模"};
        for (const char* kw : wirelessKw) if (text.find(kw) != std::string::npos) return true;
        return hasStdInput && hasVendorCh;
    }

    static std::string BuildChannelSummary(const HidLogicalDevice& dev) {
        std::vector<std::string> parts;
        for (const auto& c : dev.channels) {
            if (c.usagePage < 0xff00) continue;
            std::string s = "0x" + Hex4Upper(c.usagePage) + "/0x" + Hex4Upper(c.usage);
            if (std::find(parts.begin(), parts.end(), s) == parts.end()) {
                parts.push_back(std::move(s));
                if (parts.size() >= 3) break;
            }
        }
        std::string chStr;
        if (parts.empty()) chStr = "标准 HID";
        else {
            for (size_t i = 0; i < parts.size(); i++) {
                if (i > 0) chStr += ", ";
                chStr += parts[i];
            }
        }
        return Hex4Upper(dev.vendorId) + ":" + Hex4Upper(dev.productId) + " · 通道 " + chStr;
    }

    std::vector<BatteryReading> Poll(const std::vector<CustomProfile>& customProfiles) {
        auto channels = HidDeviceSession::EnumerateChannels();
        auto logicalDevices = HidDeviceSession::GroupLogicalDevices(channels);
        std::vector<BatteryReading> results;

        for (const auto& dev : logicalDevices) {
            std::vector<IHidBatteryDriver*> cands;
            for (auto* d : _drivers) if (d->Matches(dev)) cands.push_back(d);
            auto wit = _workingDriverId.find(dev.id);
            if (wit != _workingDriverId.end()) {
                for (size_t i = 0; i < cands.size(); i++) {
                    if (cands[i]->DriverId() == wit->second) {
                        std::rotate(cands.begin(), cands.begin() + static_cast<ptrdiff_t>(i), cands.begin() + static_cast<ptrdiff_t>(i) + 1);
                        break;
                    }
                }
            }

            if (!cands.empty()) {
                std::optional<HidDriverOutcome> best;
                std::string bestId = cands[0]->DriverId();
                for (auto* drv : cands) {
                    HidDriverOutcome o = drv->ReadBattery(dev);
                    if (o.success || o.isConfirmedOff) {
                        _workingDriverId[dev.id] = drv->DriverId();
                        best = std::move(o);
                        bestId = drv->DriverId();
                        break;
                    }
                    if (!best.has_value()) best = std::move(o);
                }
                if (best.has_value()) results.push_back(ToReading(dev, bestId, *best));
                continue;
            }

            const CustomProfile* prof = nullptr;
            for (const auto& p : customProfiles) {
                if (p.vendorId == dev.vendorId && p.productId == dev.productId) { prof = &p; break; }
            }
            if (prof) {
                auto o = GenericCalibratedDriver::ReadProfile(dev, *prof);
                results.push_back(ToReading(dev, "custom", o, prof->id));
                continue;
            }

            if (IsLikelyWirelessPeripheral(dev)) {
                BatteryReading r;
                r.id = dev.id;
                r.name = dev.product.empty() ? ("USB Device " + Hex4Upper(dev.vendorId) + ":" + Hex4Upper(dev.productId)) : dev.product;
                r.vendor = dev.manufacturer.empty() ? "Unknown" : dev.manufacturer;
                r.kind = InferDeviceKind(dev);
                r.transport = dev.isBluetooth ? "bluetooth" : "2.4g";
                r.driver = "unrecognized";
                r.isConfirmedOff = false;
                r.status = "unsupported";
                r.note = BuildChannelSummary(dev) + " · 当前 2.4G 接收器未响应已知电量协议；若支持三模可切换蓝牙模式读取标准电量，或使用 30 秒扫描校准";
                results.push_back(std::move(r));
            }
        }
        return results;
    }

    std::vector<HidLogicalDevice> GetUnrecognizedVendorDevices(const std::vector<CustomProfile>& customProfiles) const {
        auto logicalDevices = HidDeviceSession::GroupLogicalDevices(HidDeviceSession::EnumerateChannels());
        std::vector<HidLogicalDevice> out;
        for (const auto& dev : logicalDevices) {
            bool matched = false;
            for (auto* d : _drivers) if (d->Matches(dev)) { matched = true; break; }
            if (matched && !IsLikelyWirelessPeripheral(dev)) continue;
            bool hasProf = false;
            for (const auto& p : customProfiles) if (p.vendorId == dev.vendorId && p.productId == dev.productId) { hasProf = true; break; }
            if (hasProf) continue;
            bool hasVendor = false;
            for (const auto& c : dev.channels) if (c.usagePage >= 0xff00 || c.featureReportLength > 0) { hasVendor = true; break; }
            if (hasVendor) out.push_back(dev);
        }
        return out;
    }

private:
    static BatteryReading ToReading(const HidLogicalDevice& dev, const std::string& driverId, const HidDriverOutcome& o, const std::string& overrideId = "") {
        std::string st = o.success ? ((o.charging == true) ? "charging" : "online") : (o.isAsleepOrOff ? "asleep" : "offline");
        std::string note = o.note.value_or("");
        if (!o.success && !o.isConfirmedOff) {
            std::string sum = BuildChannelSummary(dev);
            note = note.empty() ? sum : (sum + " · " + note);
        }
        BatteryReading r;
        r.id = overrideId.empty() ? dev.id : overrideId;
        r.name = (o.displayName.has_value() && !o.displayName->empty()) ? *o.displayName : (dev.product.empty() ? ("HID " + Hex4Upper(dev.vendorId) + ":" + Hex4Upper(dev.productId)) : dev.product);
        r.vendor = (o.vendor.has_value() && !o.vendor->empty()) ? *o.vendor : dev.manufacturer;
        r.kind = o.kind.value_or(InferDeviceKind(dev));
        r.transport = o.transport.value_or(dev.isBluetooth ? "bluetooth" : "2.4g");
        r.driver = driverId;
        if (o.success) { r.capacity = o.capacity; r.charging = o.charging; }
        r.isConfirmedOff = o.isConfirmedOff;
        r.status = st;
        if (!note.empty()) r.note = note;
        return r;
    }
};

} // namespace peco
