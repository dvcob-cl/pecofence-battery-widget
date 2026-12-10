#include "http_server.hpp"
#include <shlobj.h>
#include <cstdio>

#pragma comment(lib, "shell32.lib")

using namespace peco;

static std::atomic<bool> g_quit{false};
static LocalHttpServer* g_server = nullptr;

static BOOL WINAPI ConsoleCtrlHandler(DWORD) {
    g_quit = true;
    if (g_server) g_server->Stop();
    return TRUE;
}

static void AttachConsoleIfUnredirected() {
    HANDLE hOut = GetStdHandle(STD_OUTPUT_HANDLE);
    DWORD outType = (hOut && hOut != INVALID_HANDLE_VALUE) ? GetFileType(hOut) : FILE_TYPE_UNKNOWN;
    if (outType != FILE_TYPE_UNKNOWN) return; // Already redirected to pipe/file

    if (AttachConsole(ATTACH_PARENT_PROCESS)) {
        FILE* fOut = nullptr;
        FILE* fErr = nullptr;
        freopen_s(&fOut, "CONOUT$", "w", stdout);
        freopen_s(&fErr, "CONOUT$", "w", stderr);
    }
}

static std::wstring GetDataDir() {
    wchar_t* appData = nullptr;
    if (SUCCEEDED(SHGetKnownFolderPath(FOLDERID_LocalAppData, 0, nullptr, &appData)) && appData) {
        std::wstring dir = std::wstring(appData) + L"\\PecoBatteryDaemon";
        CoTaskMemFree(appData);
        CreateDirectoryW(dir.c_str(), nullptr);
        return dir;
    }
    return L".";
}

static void RemoveLegacyStartupVbs() {
    wchar_t* startupDir = nullptr;
    if (SUCCEEDED(SHGetKnownFolderPath(FOLDERID_Startup, 0, nullptr, &startupDir)) && startupDir) {
        std::wstring vbs = std::wstring(startupDir) + L"\\PecoBatteryDaemon.vbs";
        CoTaskMemFree(startupDir);
        DeleteFileW(vbs.c_str());
    }
}

static void EnsureAutostartRegistered(const std::wstring& dataDir, int port, int intervalSec) {
    wchar_t selfPath[MAX_PATH]{};
    DWORD len = GetModuleFileNameW(nullptr, selfPath, MAX_PATH);
    std::wstring targetExe = dataDir + L"\\PecoBatteryDaemonNative.exe";
    if (len > 0 && _wcsicmp(selfPath, targetExe.c_str()) != 0) {
        CopyFileW(selfPath, targetExe.c_str(), FALSE);
    }
    std::wstring runExe = (GetFileAttributesW(targetExe.c_str()) != INVALID_FILE_ATTRIBUTES)
        ? targetExe
        : std::wstring(selfPath);

    std::wstring cmd = L"\"" + runExe + L"\" --port " + std::to_wstring(port) +
                       L" --interval " + std::to_wstring(intervalSec);

    HKEY hKey = nullptr;
    if (RegCreateKeyExW(HKEY_CURRENT_USER, L"Software\\Microsoft\\Windows\\CurrentVersion\\Run",
                        0, nullptr, 0, KEY_SET_VALUE, nullptr, &hKey, nullptr) == ERROR_SUCCESS) {
        RegSetValueExW(hKey, L"PecoBatteryDaemon", 0, REG_SZ,
                       reinterpret_cast<const BYTE*>(cmd.c_str()),
                       static_cast<DWORD>((cmd.size() + 1) * sizeof(wchar_t)));
        RegCloseKey(hKey);
    }
    RemoveLegacyStartupVbs();
}

static void UninstallAutostart() {
    HKEY hKey = nullptr;
    if (RegOpenKeyExW(HKEY_CURRENT_USER, L"Software\\Microsoft\\Windows\\CurrentVersion\\Run",
                      0, KEY_SET_VALUE, &hKey) == ERROR_SUCCESS) {
        RegDeleteValueW(hKey, L"PecoBatteryDaemon");
        RegCloseKey(hKey);
    }
    RemoveLegacyStartupVbs();
}

int wmain(int argc, wchar_t** argv) {
    int port = 19215;
    int intervalSec = 15;
    bool once = false;
    bool listHid = false;
    bool noAutostart = false;
    bool uninstallAutostart = false;
    bool showHelp = false;

    for (int i = 1; i < argc; i++) {
        if (wcscmp(argv[i], L"--once") == 0) once = true;
        else if (wcscmp(argv[i], L"--list-hid") == 0) listHid = true;
        else if (wcscmp(argv[i], L"--no-autostart") == 0) noAutostart = true;
        else if (wcscmp(argv[i], L"--uninstall-autostart") == 0) uninstallAutostart = true;
        else if (wcscmp(argv[i], L"--help") == 0 || wcscmp(argv[i], L"-h") == 0) showHelp = true;
        else if (wcscmp(argv[i], L"--port") == 0 && i + 1 < argc) port = _wtoi(argv[++i]);
        else if (wcscmp(argv[i], L"--interval") == 0 && i + 1 < argc) intervalSec = std::max(5, _wtoi(argv[++i]));
    }

    if (once || listHid || showHelp || uninstallAutostart) {
        AttachConsoleIfUnredirected();
        SetConsoleOutputCP(CP_UTF8);
    }

    if (showHelp) {
        printf("PecoBatteryDaemonNative.exe [--port 19215] [--interval 15] [--once] [--list-hid] [--no-autostart] [--uninstall-autostart]\n");
        return 0;
    }

    if (uninstallAutostart) {
        UninstallAutostart();
        printf("Uninstalled PecoBatteryDaemon autostart entry.\n");
        return 0;
    }

    if (listHid) {
        auto devs = HidDeviceSession::GroupLogicalDevices(HidDeviceSession::EnumerateChannels());
        std::string out = "[";
        for (size_t i = 0; i < devs.size(); i++) {
            if (i > 0) out.push_back(',');
            out += "{\"id\":" + JsonEscape(devs[i].id) + ",\"product\":" + JsonEscape(devs[i].product) +
                   ",\"manufacturer\":" + JsonEscape(devs[i].manufacturer) +
                   ",\"summary\":" + JsonEscape(HidDriverManager::BuildChannelSummary(devs[i])) + "}";
        }
        out += "]\n";
        fwrite(out.data(), 1, out.size(), stdout);
        fflush(stdout);
        return 0;
    }

    std::wstring dataDir = GetDataDir();
    if (once) {
        DeviceCoordinator coord(dataDir, nullptr);
        std::string json = coord.RefreshOnceJson(true);
        fwrite(json.data(), 1, json.size(), stdout);
        fwrite("\n", 1, 1, stdout);
        fflush(stdout);
        return 0;
    }

    if (!noAutostart) {
        EnsureAutostartRegistered(dataDir, port, intervalSec);
    }

    std::wstring mtxName = L"Local\\PecoBatteryDaemon_" + std::to_wstring(port);
    ScopedHandle mtx(CreateMutexW(nullptr, TRUE, mtxName.c_str()));
    if (!mtx.IsValid() || GetLastError() == ERROR_ALREADY_EXISTS) {
        return 0;
    }

    SetConsoleCtrlHandler(ConsoleCtrlHandler, TRUE);

    HidActivityMonitor activityMonitor;
    activityMonitor.Start();

    DeviceCoordinator coord(dataDir, &activityMonitor);
    LocalHttpServer server(coord, port);
    g_server = &server;

    std::thread poller([&]() {
        while (!g_quit) {
            try {
                coord.RefreshOnceJson(false);
            } catch (...) {}
            SetProcessWorkingSetSize(GetCurrentProcess(), static_cast<SIZE_T>(-1), static_cast<SIZE_T>(-1));
            for (int i = 0; i < intervalSec * 5 && !g_quit; i++) Sleep(200);
        }
    });

    server.Run();
    g_quit = true;
    if (poller.joinable()) poller.join();
    activityMonitor.Stop();
    return 0;
}
