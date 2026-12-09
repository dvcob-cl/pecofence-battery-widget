#pragma once
#include "drivers.hpp"
#include <cfgmgr32.h>
#include <devpkey.h>
#include <mutex>
#include <thread>
#include <atomic>

#pragma comment(lib, "cfgmgr32.lib")

namespace peco {

// ===========================================================================
// 1. BluetoothClassicProvider & XInput
// ===========================================================================
class BluetoothClassicProvider {
    static constexpr const wchar_t* BLUETOOTH_CLASS = L"{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}";
    static constexpr const wchar_t* KEYBOARD_CLASS = L"{4d36e96b-e325-11ce-bfc1-08002be10318}";
    static constexpr const wchar_t* MOUSE_CLASS = L"{4d36e96f-e325-11ce-bfc1-08002be10318}";
    static constexpr const wchar_t* SYSTEM_CLASS = L"{4d36e97d-e325-11ce-bfc1-08002be10318}";

    static std::vector<std::wstring> GetDeviceIds(const wchar_t* classGuid) {
        std::vector<std::wstring> list;
        ULONG len = 0;
        ULONG flags = CM_GETIDLIST_FILTER_CLASS | CM_GETIDLIST_FILTER_PRESENT;
        if (CM_Get_Device_ID_List_SizeW(&len, classGuid, flags) != CR_SUCCESS || len <= 1)
            return list;
        std::vector<wchar_t> buf(len, L'\0');
        if (CM_Get_Device_ID_ListW(classGuid, buf.data(), len, flags) != CR_SUCCESS)
            return list;
        const wchar_t* p = buf.data();
        while (*p) {
            std::wstring s(p);
            list.push_back(s);
            p += s.size() + 1;
        }
        return list;
    }

    static std::optional<std::vector<uint8_t>> ReadProperty(DEVINST node, const DEVPROPKEY& key) {
        DEVPROPTYPE type = 0;
        ULONG size = 512;
        std::vector<uint8_t> buf(size, 0);
        if (CM_Get_DevNode_PropertyW(node, &key, &type, buf.data(), &size, 0) != CR_SUCCESS)
            return std::nullopt;
        buf.resize(size);
        return buf;
    }

    static std::optional<std::string> ReadStringProp(DEVINST node, const DEVPROPKEY& key) {
        auto bytes = ReadProperty(node, key);
        if (!bytes.has_value() || bytes->size() < 2) return std::nullopt;
        const wchar_t* ws = reinterpret_cast<const wchar_t*>(bytes->data());
        std::string s = TrimAscii(WideToUtf8(ws));
        if (s.empty()) return std::nullopt;
        return s;
    }

    static DEVPROPKEY MakeKey(uint32_t d1, uint16_t d2, uint16_t d3,
                              uint8_t b0, uint8_t b1, uint8_t b2, uint8_t b3, uint8_t b4, uint8_t b5, uint8_t b6, uint8_t b7, ULONG pid) {
        DEVPROPKEY k{};
        k.fmtid = {d1, d2, d3, {b0, b1, b2, b3, b4, b5, b6, b7}};
        k.pid = pid;
        return k;
    }

    static std::string ExtractBtDevMac(const std::wstring& id) {
        std::string s = ToUpperAscii(WideToUtf8(id.c_str()));
        if (s.rfind("BTHENUM\\DEV_", 0) != 0) return {};
        size_t pos = 12;
        if (pos + 12 <= s.size() && s[pos + 12] == '\\') return s.substr(pos, 12);
        return {};
    }

    static std::string ExtractSvcMac(const std::wstring& id) {
        std::string s = ToUpperAscii(WideToUtf8(id.c_str()));
        size_t amp = s.rfind('&');
        if (amp == std::string::npos || amp + 14 >= s.size()) return {};
        std::string candidate = s.substr(amp + 1, 12);
        for (char c : candidate) {
            if (!((c >= '0' && c <= '9') || (c >= 'A' && c <= 'F'))) return {};
        }
        return candidate;
    }

public:
    static std::vector<BatteryReading> Poll() {
        std::vector<BatteryReading> results;
        const auto pkBattery = MakeKey(0x104EA319, 0x6EE2, 0x4701, 0xBD, 0x47, 0x8D, 0xDB, 0xF4, 0x25, 0xBB, 0xE5, 2);
        const auto pkConnected = MakeKey(0x83DA6326, 0x97A6, 0x4088, 0x94, 0x53, 0xA1, 0x92, 0x3F, 0x57, 0x3B, 0x29, 15);
        const auto pkName = MakeKey(0xB725F130, 0x47EF, 0x101A, 0xA5, 0xF1, 0x02, 0x60, 0x8C, 0x9E, 0xEB, 0xAC, 10);
        const auto pkContainer = MakeKey(0x8C7ED206, 0x3F8A, 0x4827, 0xB3, 0xAB, 0xAE, 0x9E, 0x1F, 0xAE, 0xFC, 0x6C, 2);

        std::map<std::string, int> containerKinds;
        auto addClass = [&](const wchar_t* cls, int bit) {
            for (const auto& id : GetDeviceIds(cls)) {
                DEVINST node = 0;
                if (CM_Locate_DevNodeW(&node, const_cast<wchar_t*>(id.c_str()), 0) != CR_SUCCESS) continue;
                auto ct = ReadProperty(node, pkContainer);
                if (!ct.has_value() || ct->size() != 16) continue;
                std::string g(reinterpret_cast<const char*>(ct->data()), 16);
                containerKinds[g] |= bit;
            }
        };
        addClass(KEYBOARD_CLASS, 1);
        addClass(MOUSE_CLASS, 2);

        auto inferKind = [&](DEVINST node, const std::string& label) -> std::string {
            auto ct = ReadProperty(node, pkContainer);
            if (ct.has_value() && ct->size() == 16) {
                std::string g(reinterpret_cast<const char*>(ct->data()), 16);
                auto it = containerKinds.find(g);
                if (it != containerKinds.end()) {
                    if (it->second == 1) return "keyboard";
                    if (it->second == 2) return "mouse";
                }
            }
            return GuessKindByName(label);
        };

        std::map<std::string, DEVINST> byMac;
        for (const auto& id : GetDeviceIds(BLUETOOTH_CLASS)) {
            DEVINST node = 0;
            if (CM_Locate_DevNodeW(&node, const_cast<wchar_t*>(id.c_str()), 0) != CR_SUCCESS) continue;
            std::string mac = ExtractBtDevMac(id);
            if (!mac.empty()) byMac[mac] = node;

            auto bat = ReadProperty(node, pkBattery);
            if (!bat.has_value() || bat->empty()) continue;
            auto conn = ReadProperty(node, pkConnected);
            bool connected = !conn.has_value() || conn->empty() || (*conn)[0] != 0;
            std::string label = ReadStringProp(node, pkName).value_or("Bluetooth Device");
            int level = std::clamp(static_cast<int>((*bat)[0]), 0, 100);

            BatteryReading r;
            r.id = "bt:" + WideToUtf8(id.c_str());
            r.name = label;
            r.vendor = "Bluetooth";
            r.kind = inferKind(node, label);
            r.transport = "bluetooth";
            r.driver = "windows-bt";
            if (connected) r.capacity = level;
            r.charging = false;
            r.isConfirmedOff = !connected;
            r.status = connected ? "online" : "asleep";
            results.push_back(std::move(r));
        }

        for (const auto& id : GetDeviceIds(SYSTEM_CLASS)) {
            std::string u8 = WideToUtf8(id.c_str());
            if (ToUpperAscii(u8).rfind("BTHENUM\\", 0) != 0) continue;
            DEVINST node = 0;
            if (CM_Locate_DevNodeW(&node, const_cast<wchar_t*>(id.c_str()), 0) != CR_SUCCESS) continue;
            auto bat = ReadProperty(node, pkBattery);
            if (!bat.has_value() || bat->empty()) continue;
            std::string mac = ExtractSvcMac(id);
            if (mac.empty() || !byMac.count(mac)) continue;
            DEVINST devNode = byMac[mac];
            if (ReadProperty(devNode, pkBattery).has_value()) continue;

            auto conn = ReadProperty(devNode, pkConnected);
            bool connected = !conn.has_value() || conn->empty() || (*conn)[0] != 0;
            std::string label = ReadStringProp(devNode, pkName).value_or(ReadStringProp(node, pkName).value_or("Bluetooth Headset"));
            int level = std::clamp(static_cast<int>((*bat)[0]), 0, 100);

            BatteryReading r;
            r.id = "bt:" + u8;
            r.name = label;
            r.vendor = "Bluetooth";
            r.kind = "headset";
            r.transport = "bluetooth";
            r.driver = "windows-bt-hfp";
            if (connected) r.capacity = level;
            r.charging = false;
            r.isConfirmedOff = !connected;
            r.status = connected ? "online" : "asleep";
            results.push_back(std::move(r));
        }

        // XInput (动态加载 xinput1_4.dll / xinput9_1_0.dll)
        struct XINPUT_BATTERY_INFORMATION { uint8_t BatteryType; uint8_t BatteryLevel; };
        using FnXInputGetBat = DWORD(WINAPI*)(DWORD, uint8_t, XINPUT_BATTERY_INFORMATION*);
        HMODULE xmod = LoadLibraryW(L"xinput1_4.dll");
        if (xmod) {
            auto fn = reinterpret_cast<FnXInputGetBat>(GetProcAddress(xmod, "XInputGetBatteryInformation"));
            if (fn) {
                static const int lvls[] = {5, 35, 65, 100};
                for (DWORD slot = 0; slot < 4; slot++) {
                    XINPUT_BATTERY_INFORMATION info{};
                    if (fn(slot, 0x00, &info) != 0) continue;
                    if (info.BatteryType != 0x02 && info.BatteryType != 0x03) continue;
                    BatteryReading r;
                    r.id = "xinput:" + std::to_string(slot);
                    r.name = "Xbox Controller " + std::to_string(slot + 1);
                    r.vendor = "Microsoft";
                    r.kind = "controller";
                    r.transport = "xinput";
                    r.driver = "xinput";
                    r.capacity = lvls[std::min<int>(info.BatteryLevel, 3)];
                    r.charging = false;
                    r.status = "online";
                    results.push_back(std::move(r));
                }
            }
            FreeLibrary(xmod);
        }
        return results;
    }

    static bool HasAnyPairedBleDevice() {
        for (const auto& id : GetDeviceIds(BLUETOOTH_CLASS)) {
            std::string u8 = ToUpperAscii(WideToUtf8(id.c_str()));
            if (u8.rfind("BTHLE\\DEV_", 0) == 0) return true;
        }
        return false;
    }
};

// ===========================================================================
// 2. WindowsHidBatteryProvider (GUID_DEVINTERFACE_BATTERY)
// ===========================================================================
class WindowsHidBatteryProvider {
    static constexpr uint32_t IOCTL_BAT_TAG  = 0x00294040;
    static constexpr uint32_t IOCTL_BAT_INFO = 0x00294044;
    static constexpr uint32_t IOCTL_BAT_STAT = 0x0029404C;
    static constexpr uint32_t BAT_CHARGING   = 0x00000004;

    struct BAT_QUERY_INFO { uint32_t BatteryTag; int32_t InformationLevel; uint32_t AtRate; };
    struct BAT_INFO { uint32_t Capabilities; uint8_t Technology; uint8_t Reserved[3]; uint8_t Chemistry[4]; uint32_t DesignedCap; uint32_t FullChargedCap; uint32_t Alert1; uint32_t Alert2; uint32_t CriticalBias; uint32_t CycleCount; };
    struct BAT_WAIT_STAT { uint32_t BatteryTag; uint32_t Timeout; uint32_t PowerState; uint32_t LowCap; uint32_t HighCap; };
    struct BAT_STAT { uint32_t PowerState; uint32_t Capacity; uint32_t Voltage; int32_t Rate; };

public:
    static std::optional<int> ComputeBatteryPercent(uint32_t capacity, uint32_t fullCharged) {
        if (fullCharged == 0 || fullCharged == UINT32_MAX || capacity == UINT32_MAX) return std::nullopt;
        uint64_t pct = (static_cast<uint64_t>(capacity) * 100ULL + fullCharged / 2ULL) / fullCharged;
        return static_cast<int>(std::min<uint64_t>(100ULL, pct));
    }

    static std::vector<BatteryReading> Poll() {
        std::vector<BatteryReading> results;
        GUID batGuid = {0x72631e54, 0x78a4, 0x11d0, {0xbc, 0xf7, 0x00, 0xaa, 0x00, 0xb7, 0xb3, 0x2a}};
        HDEVINFO infoSet = SetupDiGetClassDevsW(&batGuid, nullptr, nullptr, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
        if (infoSet == INVALID_HANDLE_VALUE) return results;

        SP_DEVICE_INTERFACE_DATA ifData{};
        ifData.cbSize = sizeof(SP_DEVICE_INTERFACE_DATA);
        for (DWORD i = 0; SetupDiEnumDeviceInterfaces(infoSet, nullptr, &batGuid, i, &ifData); i++) {
            DWORD req = 0;
            SetupDiGetDeviceInterfaceDetailW(infoSet, &ifData, nullptr, 0, &req, nullptr);
            if (req <= sizeof(DWORD)) continue;
            std::vector<uint8_t> buf(req, 0);
            auto* det = reinterpret_cast<SP_DEVICE_INTERFACE_DETAIL_DATA_W*>(buf.data());
            det->cbSize = sizeof(SP_DEVICE_INTERFACE_DETAIL_DATA_W);
            if (!SetupDiGetDeviceInterfaceDetailW(infoSet, &ifData, det, req, nullptr, nullptr)) continue;

            std::wstring wpath = det->DevicePath;
            std::string low = ToLowerAscii(WideToUtf8(wpath.c_str()));
            if (low.find("hid#") == std::string::npos) continue;
            size_t vp = low.find("vid_");
            size_t pp = low.find("&pid_");
            if (vp == std::string::npos || pp == std::string::npos || vp + 8 > low.size() || pp + 9 > low.size()) continue;
            std::string vidHex = low.substr(vp + 4, 4);
            std::string pidHex = low.substr(pp + 5, 4);

            ScopedHandle h(HidDeviceSession::OpenHandle(wpath, GENERIC_READ | GENERIC_WRITE, false));
            if (!h.IsValid()) continue;
            uint32_t zero = 0, tag = 0;
            DWORD bytes = 0;
            if (!DeviceIoControl(h.Get(), IOCTL_BAT_TAG, &zero, sizeof(zero), &tag, sizeof(tag), &bytes, nullptr) || tag == 0) continue;
            BAT_QUERY_INFO q{tag, 0, 0};
            BAT_INFO info{};
            if (!DeviceIoControl(h.Get(), IOCTL_BAT_INFO, &q, sizeof(q), &info, sizeof(info), &bytes, nullptr)) continue;
            BAT_WAIT_STAT w{tag, 0, 0, 0, 0};
            BAT_STAT st{};
            if (!DeviceIoControl(h.Get(), IOCTL_BAT_STAT, &w, sizeof(w), &st, sizeof(st), &bytes, nullptr)) continue;
            auto pct = ComputeBatteryPercent(st.Capacity, info.FullChargedCap);
            if (!pct.has_value()) continue;

            BatteryReading r;
            r.id = "hid:" + vidHex + ":" + pidHex;
            r.name = "HID Device " + ToUpperAscii(vidHex) + ":" + ToUpperAscii(pidHex);
            r.vendor = "HID Battery";
            r.kind = "other";
            r.transport = "usb";
            r.driver = "windows-hid-battery";
            r.capacity = *pct;
            r.charging = (st.PowerState & BAT_CHARGING) != 0;
            r.status = (*r.charging) ? "charging" : "online";
            results.push_back(std::move(r));
        }
        SetupDiDestroyDeviceInfoList(infoSet);
        return results;
    }
};

// ===========================================================================
// 3. BleGattProvider（按需调用现有轻量 PecoBleReader.exe，零常驻托管内存）
// ===========================================================================
class BleGattProvider {
    std::wstring _helperExe;
    int64_t _lastPollMs = 0;
    std::vector<BatteryReading> _cached;

public:
    explicit BleGattProvider(const std::wstring& dataDir) {
        _helperExe = dataDir + L"\\PecoBleReader.exe";
    }

    std::vector<BatteryReading> Poll() {
        int64_t now = NowUnixMs();
        if (now - _lastPollMs < 45000 && !_cached.empty()) return _cached;
        if (!BluetoothClassicProvider::HasAnyPairedBleDevice()) {
            _lastPollMs = now;
            _cached.clear();
            return {};
        }
        DWORD attrs = GetFileAttributesW(_helperExe.c_str());
        if (attrs == INVALID_FILE_ATTRIBUTES) return _cached;

        SECURITY_ATTRIBUTES sa{sizeof(SECURITY_ATTRIBUTES), nullptr, TRUE};
        HANDLE hRead = nullptr, hWrite = nullptr;
        if (!CreatePipe(&hRead, &hWrite, &sa, 0)) return _cached;
        SetHandleInformation(hRead, HANDLE_FLAG_INHERIT, 0);

        STARTUPINFOW si{};
        si.cb = sizeof(si);
        si.dwFlags = STARTF_USESTDHANDLES | STARTF_USESHOWWINDOW;
        si.wShowWindow = SW_HIDE;
        si.hStdOutput = hWrite;
        si.hStdError = hWrite;

        PROCESS_INFORMATION pi{};
        std::wstring cmd = L"\"" + _helperExe + L"\"";
        BOOL ok = CreateProcessW(nullptr, cmd.data(), nullptr, nullptr, TRUE, CREATE_NO_WINDOW, nullptr, nullptr, &si, &pi);
        CloseHandle(hWrite);
        if (!ok) {
            CloseHandle(hRead);
            return _cached;
        }

        std::string json;
        char buf[1024];
        DWORD n = 0;
        while (ReadFile(hRead, buf, sizeof(buf), &n, nullptr) && n > 0) {
            json.append(buf, n);
            if (json.size() > 65536) break;
        }
        WaitForSingleObject(pi.hProcess, 8000);
        CloseHandle(pi.hProcess);
        CloseHandle(pi.hThread);
        CloseHandle(hRead);

        JVal arr;
        JParser p(json);
        if (p.Parse(arr) && arr.type == JVal::Array) {
            std::vector<BatteryReading> list;
            for (const auto& it : arr.arr) {
                if (it.type != JVal::Object) continue;
                BatteryReading r;
                r.id = it.Str("id");
                r.name = it.Str("name", "Bluetooth LE device");
                r.vendor = "Bluetooth LE";
                r.kind = GuessKindByName(r.name);
                r.transport = "ble";
                r.driver = "ble-gatt-180f";
                r.capacity = std::clamp(it.Int("capacity", 0), 0, 100);
                r.charging = false;
                bool conn = it.BoolVal("connected", true);
                r.isConfirmedOff = !conn;
                r.status = conn ? "online" : "asleep";
                if (!r.id.empty()) list.push_back(std::move(r));
            }
            _cached = std::move(list);
            _lastPollMs = now;
        }
        return _cached;
    }
};

// ===========================================================================
// 4. HostBatteryProvider (GetSystemPowerStatus)
// ===========================================================================
inline std::optional<HostBatterySnapshot> ReadHostBattery() {
    SYSTEM_POWER_STATUS sps{};
    if (!GetSystemPowerStatus(&sps)) return std::nullopt;
    if ((sps.BatteryFlag & 128) != 0 || sps.BatteryLifePercent > 100) return std::nullopt;
    HostBatterySnapshot h;
    h.capacity = sps.BatteryLifePercent;
    h.charging = (sps.ACLineStatus == 1) || ((sps.BatteryFlag & 8) != 0);
    h.status = h.charging ? "charging" : "online";
    return h;
}

// ===========================================================================
// 5. HidActivityMonitor (只读 Win32 RawInput RID_HEADER 活跃度追踪，零隐私风险)
// ===========================================================================
class HidActivityMonitor {
    std::mutex _mu;
    std::unordered_map<std::string, int64_t> _lastActivityMs;
    std::unordered_map<HANDLE, std::string> _handleCache;
    std::thread _thread;
    std::atomic<bool> _disposed{false};
    DWORD _threadId = 0;
    HWND _hwnd = nullptr;

public:
    ~HidActivityMonitor() { Stop(); }

    static std::optional<std::string> ExtractDeviceIdFromRawPath(const std::string& path) {
        std::string low = ToLowerAscii(path);
        auto findHex4 = [&](const char* prefix) -> std::string {
            size_t p = low.find(prefix);
            if (p == std::string::npos) return {};
            p += std::strlen(prefix);
            std::string hex;
            while (p < low.size() && ((low[p] >= '0' && low[p] <= '9') || (low[p] >= 'a' && low[p] <= 'f'))) {
                hex.push_back(low[p++]);
            }
            if (hex.size() < 4) return {};
            return hex.size() > 4 ? hex.substr(hex.size() - 4) : hex;
        };
        std::string vid = findHex4("vid_");
        if (vid.empty()) vid = findHex4("vid&");
        std::string pid = findHex4("pid_");
        if (pid.empty()) pid = findHex4("pid&");
        if (vid.empty() || pid.empty()) return std::nullopt;
        return "hid:" + vid + ":" + pid;
    }

    std::optional<int64_t> GetLastActivityMs(const std::string& deviceId) {
        std::lock_guard<std::mutex> lk(_mu);
        auto it = _lastActivityMs.find(deviceId);
        return it == _lastActivityMs.end() ? std::nullopt : std::optional<int64_t>(it->second);
    }

    void Start() {
        if (_disposed || _thread.joinable()) return;
        _thread = std::thread([this]() { MessageLoop(); });
    }

    void Stop() {
        if (_disposed.exchange(true)) return;
        if (_hwnd) PostMessageW(_hwnd, WM_CLOSE, 0, 0);
        if (_threadId) PostThreadMessageW(_threadId, WM_QUIT, 0, 0);
        if (_thread.joinable()) _thread.join();
    }

private:
    static LRESULT CALLBACK StaticWndProc(HWND hWnd, UINT msg, WPARAM wParam, LPARAM lParam) {
        auto* self = reinterpret_cast<HidActivityMonitor*>(GetWindowLongPtrW(hWnd, GWLP_USERDATA));
        if (msg == WM_INPUT && self) {
            self->OnRawInput(reinterpret_cast<HRAWINPUT>(lParam));
        } else if (msg == WM_DESTROY && self) {
            self->_hwnd = nullptr;
        }
        return DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    void OnRawInput(HRAWINPUT hRaw) {
        RAWINPUTHEADER hdr{};
        UINT sz = sizeof(RAWINPUTHEADER);
        if (GetRawInputData(hRaw, RID_HEADER, &hdr, &sz, sizeof(RAWINPUTHEADER)) == static_cast<UINT>(-1))
            return;
        if (!hdr.hDevice) return;

        std::string devId;
        {
            std::lock_guard<std::mutex> lk(_mu);
            auto it = _handleCache.find(hdr.hDevice);
            if (it != _handleCache.end()) devId = it->second;
        }
        if (devId.empty()) {
            UINT chars = 0;
            GetRawInputDeviceInfoW(hdr.hDevice, RIDI_DEVICENAME, nullptr, &chars);
            if (chars > 0 && chars < 2048) {
                std::wstring buf(chars + 1, L'\0');
                if (GetRawInputDeviceInfoW(hdr.hDevice, RIDI_DEVICENAME, buf.data(), &chars) != static_cast<UINT>(-1)) {
                    auto parsed = ExtractDeviceIdFromRawPath(WideToUtf8(buf.c_str()));
                    if (parsed.has_value()) devId = *parsed;
                }
            }
            if (!devId.empty()) {
                std::lock_guard<std::mutex> lk(_mu);
                _handleCache[hdr.hDevice] = devId;
            }
        }
        if (!devId.empty()) {
            std::lock_guard<std::mutex> lk(_mu);
            _lastActivityMs[devId] = NowUnixMs();
        }
    }

    void MessageLoop() {
        _threadId = GetCurrentThreadId();
        HINSTANCE hInst = GetModuleHandleW(nullptr);
        std::wstring clsName = L"PecoRawInputSinkNative_" + std::to_wstring(_threadId);

        WNDCLASSEXW wc{};
        wc.cbSize = sizeof(WNDCLASSEXW);
        wc.lpfnWndProc = StaticWndProc;
        wc.hInstance = hInst;
        wc.lpszClassName = clsName.c_str();
        if (!RegisterClassExW(&wc)) return;

        _hwnd = CreateWindowExW(0, clsName.c_str(), L"", 0, 0, 0, 0, 0, HWND_MESSAGE, nullptr, hInst, nullptr);
        if (!_hwnd) return;
        SetWindowLongPtrW(_hwnd, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(this));

        RAWINPUTDEVICE rids[4] = {
            {0x01, 0x06, RIDEV_INPUTSINK, _hwnd},
            {0x01, 0x02, RIDEV_INPUTSINK, _hwnd},
            {0x01, 0x04, RIDEV_INPUTSINK, _hwnd},
            {0x01, 0x05, RIDEV_INPUTSINK, _hwnd},
        };
        if (!RegisterRawInputDevices(rids, 4, sizeof(RAWINPUTDEVICE))) {
            DestroyWindow(_hwnd);
            _hwnd = nullptr;
            return;
        }

        MSG msg{};
        while (!_disposed && GetMessageW(&msg, nullptr, 0, 0) > 0) {
            TranslateMessage(&msg);
            DispatchMessageW(&msg);
        }
    }
};

} // namespace peco
