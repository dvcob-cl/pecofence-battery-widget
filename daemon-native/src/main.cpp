#include "http_server.hpp"
#include <shlobj.h>

#pragma comment(lib, "shell32.lib")

using namespace peco;

static std::atomic<bool> g_quit{false};
static LocalHttpServer* g_server = nullptr;

static BOOL WINAPI ConsoleCtrlHandler(DWORD) {
    g_quit = true;
    if (g_server) g_server->Stop();
    return TRUE;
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

int wmain(int argc, wchar_t** argv) {
    SetConsoleOutputCP(CP_UTF8);
    int port = 19215;
    int intervalSec = 15;
    bool once = false;
    bool listHid = false;

    for (int i = 1; i < argc; i++) {
        if (wcscmp(argv[i], L"--once") == 0) once = true;
        else if (wcscmp(argv[i], L"--list-hid") == 0) listHid = true;
        else if (wcscmp(argv[i], L"--port") == 0 && i + 1 < argc) port = _wtoi(argv[++i]);
        else if (wcscmp(argv[i], L"--interval") == 0 && i + 1 < argc) intervalSec = std::max(5, _wtoi(argv[++i]));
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
        return 0;
    }

    std::wstring dataDir = GetDataDir();
    if (once) {
        DeviceCoordinator coord(dataDir, nullptr);
        std::string json = coord.RefreshOnceJson(true);
        fwrite(json.data(), 1, json.size(), stdout);
        fwrite("\n", 1, 1, stdout);
        return 0;
    }

    std::wstring mtxName = L"Local\\PecoBatteryDaemon_" + std::to_wstring(port);
    ScopedHandle mtx(CreateMutexW(nullptr, TRUE, mtxName.c_str()));
    if (!mtx.IsValid() || GetLastError() == ERROR_ALREADY_EXISTS) {
        fprintf(stderr, "PecoBatteryDaemon already running on port %d.\n", port);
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
