#pragma once
#include "types.hpp"
#include <setupapi.h>
#include <hidsdi.h>

#pragma comment(lib, "setupapi.lib")
#pragma comment(lib, "hid.lib")

namespace peco {

class ScopedHandle {
    HANDLE _h = INVALID_HANDLE_VALUE;
public:
    ScopedHandle() = default;
    explicit ScopedHandle(HANDLE h) : _h(h) {}
    ~ScopedHandle() { Reset(); }
    ScopedHandle(const ScopedHandle&) = delete;
    ScopedHandle& operator=(const ScopedHandle&) = delete;
    ScopedHandle(ScopedHandle&& other) noexcept : _h(other._h) { other._h = INVALID_HANDLE_VALUE; }
    ScopedHandle& operator=(ScopedHandle&& other) noexcept {
        if (this != &other) { Reset(); _h = other._h; other._h = INVALID_HANDLE_VALUE; }
        return *this;
    }
    void Reset(HANDLE h = INVALID_HANDLE_VALUE) {
        if (_h != INVALID_HANDLE_VALUE && _h != nullptr) CloseHandle(_h);
        _h = h;
    }
    bool IsValid() const { return _h != INVALID_HANDLE_VALUE && _h != nullptr; }
    HANDLE Get() const { return _h; }
};

class HidDeviceSession {
public:
    static HANDLE OpenHandle(const std::wstring& path, DWORD desiredAccess, bool overlapped) {
        DWORD flags = overlapped ? FILE_FLAG_OVERLAPPED : 0;
        HANDLE h = CreateFileW(
            path.c_str(),
            desiredAccess,
            FILE_SHARE_READ | FILE_SHARE_WRITE,
            nullptr,
            OPEN_EXISTING,
            flags,
            nullptr);
        return h;
    }

    static ScopedHandle OpenReadWrite(const std::wstring& path) {
        HANDLE h = OpenHandle(path, GENERIC_READ | GENERIC_WRITE, true);
        if (h != INVALID_HANDLE_VALUE) return ScopedHandle(h);
        h = OpenHandle(path, GENERIC_WRITE, true);
        if (h != INVALID_HANDLE_VALUE) return ScopedHandle(h);
        h = OpenHandle(path, GENERIC_READ, true);
        if (h != INVALID_HANDLE_VALUE) return ScopedHandle(h);
        h = OpenHandle(path, 0, false);
        return ScopedHandle(h);
    }

    static bool SendFeatureReport(HANDLE h, const std::vector<uint8_t>& data) {
        if (h == INVALID_HANDLE_VALUE || data.empty()) return false;
        std::vector<uint8_t> buf = data;
        return HidD_SetFeature(h, buf.data(), static_cast<ULONG>(buf.size())) != FALSE;
    }

    static std::optional<std::vector<uint8_t>> GetFeatureReport(HANDLE h, uint8_t reportId, int length) {
        if (h == INVALID_HANDLE_VALUE) return std::nullopt;
        int sz = std::max(2, length);
        std::vector<uint8_t> buf(static_cast<size_t>(sz), 0);
        buf[0] = reportId;
        if (!HidD_GetFeature(h, buf.data(), static_cast<ULONG>(buf.size()))) return std::nullopt;
        return buf;
    }

    static bool WriteOutputReport(HANDLE h, const std::vector<uint8_t>& data, int timeoutMs = 400) {
        if (h == INVALID_HANDLE_VALUE || data.empty()) return false;
        ScopedHandle evt(CreateEventW(nullptr, TRUE, FALSE, nullptr));
        if (!evt.IsValid()) return false;
        OVERLAPPED ov{};
        ov.hEvent = evt.Get();
        DWORD written = 0;
        if (WriteFile(h, data.data(), static_cast<DWORD>(data.size()), &written, &ov))
            return true;
        if (GetLastError() != ERROR_IO_PENDING)
            return false;
        DWORD wait = WaitForSingleObject(evt.Get(), static_cast<DWORD>(timeoutMs));
        if (wait != WAIT_OBJECT_0) {
            CancelIoEx(h, nullptr);
            return false;
        }
        return GetOverlappedResult(h, &ov, &written, FALSE) != FALSE;
    }

    static std::optional<std::vector<uint8_t>> ReadInputReport(HANDLE h, int bufferLength, int timeoutMs = 200) {
        if (h == INVALID_HANDLE_VALUE) return std::nullopt;
        int len = std::max(64, bufferLength);
        std::vector<uint8_t> buf(static_cast<size_t>(len), 0);
        ScopedHandle evt(CreateEventW(nullptr, TRUE, FALSE, nullptr));
        if (!evt.IsValid()) return std::nullopt;
        OVERLAPPED ov{};
        ov.hEvent = evt.Get();
        DWORD bytes = 0;
        if (ReadFile(h, buf.data(), static_cast<DWORD>(buf.size()), &bytes, &ov)) {
            if (bytes == 0) return std::nullopt;
            buf.resize(bytes);
            return buf;
        }
        if (GetLastError() != ERROR_IO_PENDING)
            return std::nullopt;
        DWORD wait = WaitForSingleObject(evt.Get(), static_cast<DWORD>(timeoutMs));
        if (wait != WAIT_OBJECT_0) {
            CancelIoEx(h, nullptr);
            return std::nullopt;
        }
        if (!GetOverlappedResult(h, &ov, &bytes, FALSE) || bytes == 0)
            return std::nullopt;
        buf.resize(bytes);
        return buf;
    }

    static void DrainInputReports(HANDLE h, int bufferLength, int maxFrames = 12) {
        for (int i = 0; i < maxFrames; i++) {
            auto f = ReadInputReport(h, bufferLength, 5);
            if (!f.has_value() || f->empty()) break;
        }
    }

    static std::vector<HidChannelInfo> EnumerateChannels() {
        std::vector<HidChannelInfo> list;
        GUID hidGuid{};
        HidD_GetHidGuid(&hidGuid);
        HDEVINFO infoSet = SetupDiGetClassDevsW(&hidGuid, nullptr, nullptr, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
        if (infoSet == INVALID_HANDLE_VALUE) return list;

        SP_DEVICE_INTERFACE_DATA ifData{};
        ifData.cbSize = sizeof(SP_DEVICE_INTERFACE_DATA);
        for (DWORD i = 0; SetupDiEnumDeviceInterfaces(infoSet, nullptr, &hidGuid, i, &ifData); i++) {
            DWORD reqSize = 0;
            SetupDiGetDeviceInterfaceDetailW(infoSet, &ifData, nullptr, 0, &reqSize, nullptr);
            if (reqSize <= sizeof(DWORD)) continue;
            std::vector<uint8_t> buf(reqSize, 0);
            auto* detail = reinterpret_cast<SP_DEVICE_INTERFACE_DETAIL_DATA_W*>(buf.data());
            detail->cbSize = sizeof(SP_DEVICE_INTERFACE_DETAIL_DATA_W);
            if (!SetupDiGetDeviceInterfaceDetailW(infoSet, &ifData, detail, reqSize, nullptr, nullptr))
                continue;
            std::wstring path = detail->DevicePath;
            if (path.empty()) continue;
            auto ch = InspectChannel(path);
            if (ch.has_value()) list.push_back(std::move(*ch));
        }

        SetupDiDestroyDeviceInfoList(infoSet);
        return list;
    }

    static std::vector<HidLogicalDevice> GroupLogicalDevices(const std::vector<HidChannelInfo>& channels) {
        std::map<std::string, std::vector<HidChannelInfo>> groups;
        for (const auto& c : channels) {
            std::string key = Hex4Lower(c.vendorId) + ":" + Hex4Lower(c.productId);
            groups[key].push_back(c);
        }

        std::vector<HidLogicalDevice> result;
        result.reserve(groups.size());
        for (auto& [key, chs] : groups) {
            const auto& first = chs[0];
            std::string name;
            std::string fallbackName;
            for (const auto& x : chs) {
                if (!x.product.empty()) {
                    if (fallbackName.empty()) fallbackName = x.product;
                    std::string low = ToLowerAscii(x.product);
                    if (low.rfind("controller (", 0) != 0) {
                        name = x.product;
                        break;
                    }
                }
            }
            if (name.empty()) name = fallbackName;
            if (name.empty()) name = "HID " + Hex4Upper(first.vendorId) + ":" + Hex4Upper(first.productId);

            std::string mfg;
            for (const auto& x : chs) {
                if (!x.manufacturer.empty()) { mfg = x.manufacturer; break; }
            }

            bool isBt = false;
            for (const auto& x : chs) {
                std::string up = ToLowerAscii(WideToUtf8(x.path.c_str()));
                if (up.find("00001124-0000-1000-8000-00805f9b34fb") != std::string::npos ||
                    up.find("bthledevice") != std::string::npos) {
                    isBt = true;
                    break;
                }
            }

            HidLogicalDevice dev;
            dev.id = "hid:" + Hex4Lower(first.vendorId) + ":" + Hex4Lower(first.productId);
            dev.vendorId = first.vendorId;
            dev.productId = first.productId;
            dev.product = std::move(name);
            dev.manufacturer = std::move(mfg);
            dev.isBluetooth = isBt;
            dev.channels = std::move(chs);
            result.push_back(std::move(dev));
        }
        return result;
    }

private:
    static std::optional<HidChannelInfo> InspectChannel(const std::wstring& path) {
        ScopedHandle h(OpenHandle(path, 0, false));
        if (!h.IsValid()) return std::nullopt;

        HIDD_ATTRIBUTES attr{};
        attr.Size = sizeof(HIDD_ATTRIBUTES);
        if (!HidD_GetAttributes(h.Get(), &attr)) return std::nullopt;

        PHIDP_PREPARSED_DATA ppData = nullptr;
        if (!HidD_GetPreparsedData(h.Get(), &ppData)) return std::nullopt;

        HIDP_CAPS caps{};
        NTSTATUS st = HidP_GetCaps(ppData, &caps);
        HidD_FreePreparsedData(ppData);
        if (st < 0) return std::nullopt;

        wchar_t strBuf[256]{};
        std::string prod;
        if (HidD_GetProductString(h.Get(), strBuf, sizeof(strBuf))) {
            prod = TrimAscii(WideToUtf8(strBuf));
        }
        std::memset(strBuf, 0, sizeof(strBuf));
        std::string mfg;
        if (HidD_GetManufacturerString(h.Get(), strBuf, sizeof(strBuf))) {
            mfg = TrimAscii(WideToUtf8(strBuf));
        }

        int iface = -1;
        std::string utf8Path = ToLowerAscii(WideToUtf8(path.c_str()));
        size_t pos = utf8Path.find("&mi_");
        if (pos != std::string::npos && pos + 6 <= utf8Path.size()) {
            iface = static_cast<int>(std::strtol(utf8Path.substr(pos + 4, 2).c_str(), nullptr, 16));
        }

        HidChannelInfo info;
        info.path = path;
        info.vendorId = attr.VendorID;
        info.productId = attr.ProductID;
        info.usagePage = caps.UsagePage;
        info.usage = caps.Usage;
        info.interfaceNumber = iface;
        info.inputReportLength = caps.InputReportByteLength;
        info.outputReportLength = caps.OutputReportByteLength;
        info.featureReportLength = caps.FeatureReportByteLength;
        info.product = std::move(prod);
        info.manufacturer = std::move(mfg);
        return info;
    }
};

} // namespace peco
