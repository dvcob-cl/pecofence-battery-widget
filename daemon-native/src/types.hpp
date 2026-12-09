#pragma once
#ifndef NOMINMAX
#define NOMINMAX
#endif
#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <windows.h>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <string>
#include <vector>
#include <map>
#include <optional>
#include <algorithm>
#include <chrono>

namespace peco {

inline int64_t NowUnixMs() {
    auto now = std::chrono::system_clock::now().time_since_epoch();
    return std::chrono::duration_cast<std::chrono::milliseconds>(now).count();
}

inline std::string ToLowerAscii(std::string s) {
    for (char& c : s) {
        if (c >= 'A' && c <= 'Z') c = static_cast<char>(c - 'A' + 'a');
    }
    return s;
}

inline std::string ToUpperAscii(std::string s) {
    for (char& c : s) {
        if (c >= 'a' && c <= 'z') c = static_cast<char>(c - 'a' + 'A');
    }
    return s;
}

inline bool ContainsICase(const std::string& haystack, const char* needle) {
    std::string h = ToLowerAscii(haystack);
    std::string n = ToLowerAscii(needle);
    return h.find(n) != std::string::npos;
}

inline std::string TrimAscii(const std::string& s) {
    size_t a = 0, b = s.size();
    while (a < b && (s[a] == ' ' || s[a] == '\t' || s[a] == '\r' || s[a] == '\n')) a++;
    while (b > a && (s[b - 1] == ' ' || s[b - 1] == '\t' || s[b - 1] == '\r' || s[b - 1] == '\n')) b--;
    return s.substr(a, b - a);
}

inline std::string Hex4Lower(int v) {
    char buf[8];
    std::snprintf(buf, sizeof(buf), "%04x", v & 0xffff);
    return std::string(buf);
}

inline std::string Hex4Upper(int v) {
    char buf[8];
    std::snprintf(buf, sizeof(buf), "%04X", v & 0xffff);
    return std::string(buf);
}

inline std::string WideToUtf8(const wchar_t* ws) {
    if (!ws || !*ws) return {};
    int len = WideCharToMultiByte(CP_UTF8, 0, ws, -1, nullptr, 0, nullptr, nullptr);
    if (len <= 1) return {};
    std::string out(static_cast<size_t>(len - 1), '\0');
    WideCharToMultiByte(CP_UTF8, 0, ws, -1, out.data(), len, nullptr, nullptr);
    return out;
}

inline std::wstring Utf8ToWide(const std::string& s) {
    if (s.empty()) return {};
    int len = MultiByteToWideChar(CP_UTF8, 0, s.c_str(), -1, nullptr, 0);
    if (len <= 1) return {};
    std::wstring out(static_cast<size_t>(len - 1), L'\0');
    MultiByteToWideChar(CP_UTF8, 0, s.c_str(), -1, out.data(), len);
    return out;
}

// ---------------------------------------------------------------------------
// 极简零依赖 JSON 构造与读取辅助
// ---------------------------------------------------------------------------
inline std::string JsonEscape(const std::string& s) {
    std::string out;
    out.reserve(s.size() + 8);
    out.push_back('"');
    for (unsigned char c : s) {
        switch (c) {
            case '"': out += "\\\""; break;
            case '\\': out += "\\\\"; break;
            case '\b': out += "\\b"; break;
            case '\f': out += "\\f"; break;
            case '\n': out += "\\n"; break;
            case '\r': out += "\\r"; break;
            case '\t': out += "\\t"; break;
            default:
                if (c < 0x20) {
                    char buf[8];
                    std::snprintf(buf, sizeof(buf), "\\u%04x", c);
                    out += buf;
                } else {
                    out.push_back(static_cast<char>(c));
                }
                break;
        }
    }
    out.push_back('"');
    return out;
}

inline std::string JsonOptStr(const std::optional<std::string>& v) {
    return v.has_value() ? JsonEscape(*v) : "null";
}
inline std::string JsonOptInt(const std::optional<int>& v) {
    return v.has_value() ? std::to_string(*v) : "null";
}
inline std::string JsonOptInt64(const std::optional<int64_t>& v) {
    return v.has_value() ? std::to_string(*v) : "null";
}
inline std::string JsonOptBool(const std::optional<bool>& v) {
    return v.has_value() ? (*v ? "true" : "false") : "null";
}
inline std::string JsonOptDouble(const std::optional<double>& v) {
    if (!v.has_value()) return "null";
    char buf[32];
    std::snprintf(buf, sizeof(buf), "%.2f", *v);
    return std::string(buf);
}

// 极简 JSON 值树（用于读取 state.json / PecoBleReader / POST 请求体）
struct JVal {
    enum Type { Null, Bool, Number, String, Array, Object } type = Null;
    bool b = false;
    double num = 0.0;
    std::string str;
    std::vector<JVal> arr;
    std::map<std::string, JVal> obj;

    const JVal* Get(const char* k) const {
        if (type != Object) return nullptr;
        auto it = obj.find(k);
        return it == obj.end() ? nullptr : &it->second;
    }
    std::string Str(const char* k, const std::string& def = "") const {
        auto* v = Get(k);
        return (v && v->type == String) ? v->str : def;
    }
    std::optional<std::string> OptStr(const char* k) const {
        auto* v = Get(k);
        if (v && v->type == String) return v->str;
        return std::nullopt;
    }
    int Int(const char* k, int def = 0) const {
        auto* v = Get(k);
        return (v && v->type == Number) ? static_cast<int>(v->num) : def;
    }
    std::optional<int> OptInt(const char* k) const {
        auto* v = Get(k);
        if (v && v->type == Number) return static_cast<int>(v->num);
        return std::nullopt;
    }
    int64_t Int64(const char* k, int64_t def = 0) const {
        auto* v = Get(k);
        return (v && v->type == Number) ? static_cast<int64_t>(v->num) : def;
    }
    std::optional<int64_t> OptInt64(const char* k) const {
        auto* v = Get(k);
        if (v && v->type == Number) return static_cast<int64_t>(v->num);
        return std::nullopt;
    }
    bool BoolVal(const char* k, bool def = false) const {
        auto* v = Get(k);
        return (v && v->type == Bool) ? v->b : def;
    }
    std::optional<bool> OptBool(const char* k) const {
        auto* v = Get(k);
        if (v && v->type == Bool) return v->b;
        return std::nullopt;
    }
    std::optional<double> OptDouble(const char* k) const {
        auto* v = Get(k);
        if (v && v->type == Number) return v->num;
        return std::nullopt;
    }
};

class JParser {
    const std::string& _s;
    size_t _p = 0;

    void SkipWs() {
        while (_p < _s.size() && (_s[_p] == ' ' || _s[_p] == '\t' || _s[_p] == '\r' || _s[_p] == '\n')) _p++;
    }

    static void AppendUtf8(std::string& out, uint32_t cp) {
        if (cp <= 0x7F) {
            out.push_back(static_cast<char>(cp));
        } else if (cp <= 0x7FF) {
            out.push_back(static_cast<char>(0xC0 | ((cp >> 6) & 0x1F)));
            out.push_back(static_cast<char>(0x80 | (cp & 0x3F)));
        } else if (cp <= 0xFFFF) {
            out.push_back(static_cast<char>(0xE0 | ((cp >> 12) & 0x0F)));
            out.push_back(static_cast<char>(0x80 | ((cp >> 6) & 0x3F)));
            out.push_back(static_cast<char>(0x80 | (cp & 0x3F)));
        } else {
            out.push_back(static_cast<char>(0xF0 | ((cp >> 18) & 0x07)));
            out.push_back(static_cast<char>(0x80 | ((cp >> 12) & 0x3F)));
            out.push_back(static_cast<char>(0x80 | ((cp >> 6) & 0x3F)));
            out.push_back(static_cast<char>(0x80 | (cp & 0x3F)));
        }
    }

    bool ParseString(std::string& out) {
        if (_p >= _s.size() || _s[_p] != '"') return false;
        _p++;
        out.clear();
        while (_p < _s.size()) {
            char c = _s[_p++];
            if (c == '"') return true;
            if (c == '\\') {
                if (_p >= _s.size()) return false;
                char e = _s[_p++];
                switch (e) {
                    case '"': out.push_back('"'); break;
                    case '\\': out.push_back('\\'); break;
                    case '/': out.push_back('/'); break;
                    case 'b': out.push_back('\b'); break;
                    case 'f': out.push_back('\f'); break;
                    case 'n': out.push_back('\n'); break;
                    case 'r': out.push_back('\r'); break;
                    case 't': out.push_back('\t'); break;
                    case 'u': {
                        if (_p + 4 > _s.size()) return false;
                        uint32_t cp = static_cast<uint32_t>(std::strtoul(_s.substr(_p, 4).c_str(), nullptr, 16));
                        _p += 4;
                        if (cp >= 0xD800 && cp <= 0xDBFF && _p + 6 <= _s.size() && _s[_p] == '\\' && _s[_p + 1] == 'u') {
                            uint32_t low = static_cast<uint32_t>(std::strtoul(_s.substr(_p + 2, 4).c_str(), nullptr, 16));
                            if (low >= 0xDC00 && low <= 0xDFFF) {
                                cp = 0x10000 + (((cp - 0xD800) << 10) | (low - 0xDC00));
                                _p += 6;
                            }
                        }
                        AppendUtf8(out, cp);
                        break;
                    }
                    default: out.push_back(e); break;
                }
            } else {
                out.push_back(c);
            }
        }
        return false;
    }

public:
    explicit JParser(const std::string& s) : _s(s) {}

    bool Parse(JVal& v, int depth = 0) {
        if (depth > 32) return false;
        SkipWs();
        if (_p >= _s.size()) return false;
        char c = _s[_p];
        if (c == 'n' && _s.compare(_p, 4, "null") == 0) { _p += 4; v = JVal{}; v.type = JVal::Null; return true; }
        if (c == 't' && _s.compare(_p, 4, "true") == 0) { _p += 4; v = JVal{}; v.type = JVal::Bool; v.b = true; return true; }
        if (c == 'f' && _s.compare(_p, 5, "false") == 0) { _p += 5; v = JVal{}; v.type = JVal::Bool; v.b = false; return true; }
        if (c == '"') {
            v = JVal{}; v.type = JVal::String;
            return ParseString(v.str);
        }
        if (c == '-' || (c >= '0' && c <= '9')) {
            const char* start = _s.c_str() + _p;
            char* endp = nullptr;
            double d = std::strtod(start, &endp);
            if (endp == start) return false;
            _p = static_cast<size_t>(endp - _s.c_str());
            v = JVal{}; v.type = JVal::Number; v.num = d;
            return true;
        }
        if (c == '[') {
            _p++;
            v = JVal{}; v.type = JVal::Array;
            SkipWs();
            if (_p < _s.size() && _s[_p] == ']') { _p++; return true; }
            while (_p < _s.size()) {
                JVal elem;
                if (!Parse(elem, depth + 1)) return false;
                v.arr.push_back(std::move(elem));
                SkipWs();
                if (_p < _s.size() && _s[_p] == ',') { _p++; continue; }
                if (_p < _s.size() && _s[_p] == ']') { _p++; return true; }
                return false;
            }
            return false;
        }
        if (c == '{') {
            _p++;
            v = JVal{}; v.type = JVal::Object;
            SkipWs();
            if (_p < _s.size() && _s[_p] == '}') { _p++; return true; }
            while (_p < _s.size()) {
                SkipWs();
                std::string k;
                if (!ParseString(k)) return false;
                SkipWs();
                if (_p >= _s.size() || _s[_p] != ':') return false;
                _p++;
                JVal val;
                if (!Parse(val, depth + 1)) return false;
                v.obj[std::move(k)] = std::move(val);
                SkipWs();
                if (_p < _s.size() && _s[_p] == ',') { _p++; continue; }
                if (_p < _s.size() && _s[_p] == '}') { _p++; return true; }
                return false;
            }
            return false;
        }
        return false;
    }
};

// ---------------------------------------------------------------------------
// 核心领域模型（与原 .NET 6 HTTP API 100% 兼容）
// ---------------------------------------------------------------------------
struct HidChannelInfo {
    std::wstring path;
    int vendorId = 0;
    int productId = 0;
    int usagePage = 0;
    int usage = 0;
    int interfaceNumber = -1;
    int inputReportLength = 0;
    int outputReportLength = 0;
    int featureReportLength = 0;
    std::string product;
    std::string manufacturer;
};

struct HidLogicalDevice {
    std::string id;
    int vendorId = 0;
    int productId = 0;
    std::string product;
    std::string manufacturer;
    bool isBluetooth = false;
    std::vector<HidChannelInfo> channels;
};

struct HistoryPoint {
    int64_t t = 0;
    int c = 0;
    int ch = 0;
};

struct BatteryReading {
    std::string id;
    std::string name;
    std::string vendor;
    std::string kind = "other";
    std::string transport = "2.4g";
    std::string driver;
    std::optional<int> capacity;
    std::optional<bool> charging;
    bool isConfirmedOff = false;
    std::string status = "online";
    std::optional<std::string> note;
};

struct HidDriverOutcome {
    bool success = false;
    bool isAsleepOrOff = false;
    bool isConfirmedOff = false;
    std::optional<int> capacity;
    std::optional<bool> charging;
    std::optional<std::string> displayName;
    std::optional<std::string> kind;
    std::optional<std::string> vendor;
    std::optional<std::string> transport;
    std::optional<std::string> note;
};

struct CustomProfile {
    std::string id;
    std::string name;
    std::string kind = "other";
    int vendorId = 0;
    int productId = 0;
    int usagePage = 0;
    int usage = 0;
    std::string reportKind = "feature";
    int reportId = 0;
    int readLength = 64;
    int byteOffset = 0;
    int scaleMin = 0;
    int scaleMax = 100;
};

struct DeviceSnapshot {
    std::string id;
    std::string name;
    std::string vendor;
    std::string kind = "other";
    std::string transport = "2.4g";
    std::string driver = "unknown";
    std::optional<int> capacity;
    std::optional<bool> charging;
    std::string status = "offline";
    bool hasEverReported = false;
    std::string connectionState = "disconnected";
    std::optional<int64_t> lastActivityAt;
    int64_t lastSeenAt = 0;
    int readingAgeSec = 0;
    std::optional<double> drainRatePerHour;
    std::optional<int> estimatedMinutesLeft;
    std::optional<int64_t> lastChargedAt;
    std::vector<int> sparkline;
    std::optional<std::string> note;
    std::optional<std::string> diagnostic;
};

struct HostBatterySnapshot {
    std::string id = "host:battery";
    std::string name = "System Battery";
    int capacity = 0;
    bool charging = false;
    std::string status = "online";
};

struct ScanCandidate {
    int vendorId = 0;
    int productId = 0;
    std::string deviceName;
    int usagePage = 0;
    int usage = 0;
    std::string reportKind = "input";
    int reportId = 0;
    int readLength = 64;
    int byteOffset = 0;
    int minRaw = 0;
    int maxRaw = 0;
    int latestRaw = 0;
    int changeCount = 0;
    std::string sampleHex;
};

inline std::string SerializeDeviceSnapshot(const DeviceSnapshot& d) {
    std::string out = "{";
    out += "\"id\":" + JsonEscape(d.id);
    out += ",\"name\":" + JsonEscape(d.name);
    out += ",\"vendor\":" + JsonEscape(d.vendor);
    out += ",\"kind\":" + JsonEscape(d.kind);
    out += ",\"transport\":" + JsonEscape(d.transport);
    out += ",\"driver\":" + JsonEscape(d.driver);
    out += ",\"capacity\":" + JsonOptInt(d.capacity);
    out += ",\"charging\":" + JsonOptBool(d.charging);
    out += ",\"status\":" + JsonEscape(d.status);
    out += ",\"hasEverReported\":" + std::string(d.hasEverReported ? "true" : "false");
    out += ",\"connectionState\":" + JsonEscape(d.connectionState);
    out += ",\"lastActivityAt\":" + JsonOptInt64(d.lastActivityAt);
    out += ",\"lastSeenAt\":" + std::to_string(d.lastSeenAt);
    out += ",\"readingAgeSec\":" + std::to_string(d.readingAgeSec);
    out += ",\"drainRatePerHour\":" + JsonOptDouble(d.drainRatePerHour);
    out += ",\"estimatedMinutesLeft\":" + JsonOptInt(d.estimatedMinutesLeft);
    out += ",\"lastChargedAt\":" + JsonOptInt64(d.lastChargedAt);
    out += ",\"sparkline\":[";
    for (size_t i = 0; i < d.sparkline.size(); i++) {
        if (i > 0) out.push_back(',');
        out += std::to_string(d.sparkline[i]);
    }
    out += "]";
    out += ",\"note\":" + JsonOptStr(d.note);
    out += ",\"diagnostic\":" + JsonOptStr(d.diagnostic);
    out.push_back('}');
    return out;
}

inline std::string SerializeCustomProfile(const CustomProfile& p) {
    std::string out = "{";
    out += "\"id\":" + JsonEscape(p.id);
    out += ",\"name\":" + JsonEscape(p.name);
    out += ",\"kind\":" + JsonEscape(p.kind);
    out += ",\"vendorId\":" + std::to_string(p.vendorId);
    out += ",\"productId\":" + std::to_string(p.productId);
    out += ",\"usagePage\":" + std::to_string(p.usagePage);
    out += ",\"usage\":" + std::to_string(p.usage);
    out += ",\"reportKind\":" + JsonEscape(p.reportKind);
    out += ",\"reportId\":" + std::to_string(p.reportId);
    out += ",\"readLength\":" + std::to_string(p.readLength);
    out += ",\"byteOffset\":" + std::to_string(p.byteOffset);
    out += ",\"scaleMin\":" + std::to_string(p.scaleMin);
    out += ",\"scaleMax\":" + std::to_string(p.scaleMax);
    out.push_back('}');
    return out;
}

} // namespace peco
