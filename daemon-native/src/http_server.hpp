#pragma once
#ifndef NOMINMAX
#define NOMINMAX
#endif
#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#define _WINSOCK_DEPRECATED_NO_WARNINGS
#include <winsock2.h>
#include <ws2tcpip.h>
#ifdef min
#undef min
#endif
#ifdef max
#undef max
#endif
#include "coordinator.hpp"

#pragma comment(lib, "ws2_32.lib")

namespace peco {

class LocalHttpServer {
    DeviceCoordinator& _coord;
    int _port;
    int64_t _startedAtSec;
    SOCKET _listenSock = INVALID_SOCKET;
    std::atomic<bool> _stop{false};

    static std::string UrlDecode(const std::string& in) {
        std::string out;
        out.reserve(in.size());
        for (size_t i = 0; i < in.size(); i++) {
            if (in[i] == '%' && i + 2 < in.size()) {
                char hex[3] = {in[i + 1], in[i + 2], 0};
                out.push_back(static_cast<char>(std::strtoul(hex, nullptr, 16)));
                i += 2;
            } else if (in[i] == '+') {
                out.push_back(' ');
            } else {
                out.push_back(in[i]);
            }
        }
        return out;
    }

    static std::string ExtractQueryParam(const std::string& query, const char* key) {
        std::string k = std::string(key) + "=";
        size_t pos = 0;
        while (pos < query.size()) {
            size_t amp = query.find('&', pos);
            std::string part = (amp == std::string::npos) ? query.substr(pos) : query.substr(pos, amp - pos);
            if (part.rfind(k, 0) == 0) return UrlDecode(part.substr(k.size()));
            if (amp == std::string::npos) break;
            pos = amp + 1;
        }
        return {};
    }

    static void SendResponse(SOCKET client, int status, const std::string& body) {
        const char* statusText = (status == 200) ? "OK" : (status == 204) ? "No Content" : (status == 400) ? "Bad Request" : (status == 404) ? "Not Found" : "Internal Server Error";
        std::string hdr = "HTTP/1.1 " + std::to_string(status) + " " + statusText + "\r\n";
        hdr += "Access-Control-Allow-Origin: *\r\n";
        hdr += "Access-Control-Allow-Methods: GET, POST, DELETE, OPTIONS\r\n";
        hdr += "Access-Control-Allow-Headers: Content-Type\r\n";
        hdr += "Connection: close\r\n";
        if (status != 204) {
            hdr += "Content-Type: application/json; charset=utf-8\r\n";
            hdr += "Content-Length: " + std::to_string(body.size()) + "\r\n";
        }
        hdr += "\r\n";
        if (status != 204) hdr += body;

        size_t sent = 0;
        while (sent < hdr.size()) {
            int n = send(client, hdr.data() + sent, static_cast<int>(hdr.size() - sent), 0);
            if (n <= 0) break;
            sent += static_cast<size_t>(n);
        }
    }

    void HandleClient(SOCKET client) {
        DWORD tv = 3000;
        setsockopt(client, SOL_SOCKET, SO_RCVTIMEO, reinterpret_cast<const char*>(&tv), sizeof(tv));
        setsockopt(client, SOL_SOCKET, SO_SNDTIMEO, reinterpret_cast<const char*>(&tv), sizeof(tv));

        std::string req;
        char buf[2048];
        int contentLen = -1;
        size_t hdrEnd = std::string::npos;

        while (req.size() < 65536) {
            int n = recv(client, buf, sizeof(buf), 0);
            if (n <= 0) break;
            req.append(buf, n);
            if (hdrEnd == std::string::npos) {
                hdrEnd = req.find("\r\n\r\n");
                if (hdrEnd != std::string::npos) {
                    std::string lowHdr = ToLowerAscii(req.substr(0, hdrEnd));
                    size_t clPos = lowHdr.find("content-length:");
                    if (clPos != std::string::npos) {
                        contentLen = std::atoi(lowHdr.c_str() + clPos + 15);
                    } else {
                        contentLen = 0;
                    }
                }
            }
            if (hdrEnd != std::string::npos && contentLen >= 0) {
                if (req.size() >= hdrEnd + 4 + static_cast<size_t>(contentLen)) break;
            }
        }

        if (hdrEnd == std::string::npos) { closesocket(client); return; }

        std::string firstLine = req.substr(0, req.find("\r\n"));
        size_t sp1 = firstLine.find(' ');
        size_t sp2 = (sp1 == std::string::npos) ? std::string::npos : firstLine.find(' ', sp1 + 1);
        if (sp1 == std::string::npos || sp2 == std::string::npos) {
            SendResponse(client, 400, "{\"error\":\"bad request\"}");
            closesocket(client);
            return;
        }
        std::string method = firstLine.substr(0, sp1);
        std::string target = firstLine.substr(sp1 + 1, sp2 - sp1 - 1);
        std::string body = (contentLen > 0 && req.size() >= hdrEnd + 4) ? req.substr(hdrEnd + 4, static_cast<size_t>(contentLen)) : "";

        if (method == "OPTIONS") {
            SendResponse(client, 204, "");
            closesocket(client);
            return;
        }

        std::string path = target;
        std::string query;
        size_t qPos = target.find('?');
        if (qPos != std::string::npos) {
            path = target.substr(0, qPos);
            query = target.substr(qPos + 1);
        }
        while (path.size() > 1 && path.back() == '/') path.pop_back();

        if (method == "GET" && path == "/api/health") {
            int64_t up = NowUnixMs() / 1000 - _startedAtSec;
            std::string json = "{\"ok\":true,\"version\":\"2.0.1\",\"runtime\":\"native-cpp\",\"port\":" + std::to_string(_port) +
                               ",\"uptimeSec\":" + std::to_string(std::max<int64_t>(0, up)) +
                               ",\"providers\":[\"bluetooth-classic-xinput\",\"ble-gatt\",\"windows-hid-battery\",\"hid-drivers\",\"raw-input-activity\",\"host-battery\"]}";
            SendResponse(client, 200, json);
        } else if (method == "GET" && path == "/api/devices") {
            SendResponse(client, 200, _coord.GetSnapshotJson());
        } else if (method == "POST" && path == "/api/devices/refresh") {
            SendResponse(client, 200, _coord.RefreshOnceJson(true));
        } else if (method == "GET" && path.rfind("/api/devices/", 0) == 0 && path.size() > 21 && path.substr(path.size() - 8) == "/history") {
            std::string encId = path.substr(13, path.size() - 13 - 8);
            std::string id = UrlDecode(encId);
            std::string range = ExtractQueryParam(query, "range");
            if (range.empty()) range = "24h";
            auto hist = _coord.GetHistoryJson(id, range);
            if (!hist.has_value()) SendResponse(client, 404, "{\"error\":\"device not found\"}");
            else SendResponse(client, 200, *hist);
        } else if (method == "POST" && path == "/api/scan/start") {
            auto [sid, dur] = _coord.Scanner().StartScan(_coord.GetProfiles(), 30);
            SendResponse(client, 200, "{\"ok\":true,\"sessionId\":" + JsonEscape(sid) + ",\"durationSec\":" + std::to_string(dur) + "}");
        } else if (method == "GET" && path == "/api/scan/status") {
            SendResponse(client, 200, _coord.Scanner().GetStatusJson());
        } else if (method == "POST" && path == "/api/scan/calibrate") {
            JVal jreq;
            JParser jp(body);
            if (!jp.Parse(jreq) || jreq.type != JVal::Object) {
                SendResponse(client, 400, "{\"error\":\"invalid payload\"}");
            } else {
                auto prof = _coord.SaveCalibratedProfile(jreq);
                _coord.RefreshOnceJson(true);
                SendResponse(client, 200, "{\"ok\":true,\"profile\":" + SerializeCustomProfile(prof) + "}");
            }
        } else if (method == "DELETE" && path.rfind("/api/scan/profiles/", 0) == 0) {
            std::string id = UrlDecode(path.substr(19));
            bool ok = _coord.DeleteProfile(id);
            SendResponse(client, ok ? 200 : 404, "{\"ok\":" + std::string(ok ? "true" : "false") + ",\"id\":" + JsonEscape(id) + "}");
        } else {
            SendResponse(client, 404, "{\"error\":\"not found\"}");
        }

        closesocket(client);
    }

public:
    LocalHttpServer(DeviceCoordinator& coord, int port = 19215)
        : _coord(coord), _port(port), _startedAtSec(NowUnixMs() / 1000) {}

    ~LocalHttpServer() { Stop(); }

    void Stop() {
        _stop = true;
        if (_listenSock != INVALID_SOCKET) {
            closesocket(_listenSock);
            _listenSock = INVALID_SOCKET;
        }
    }

    bool Run() {
        WSADATA wsa{};
        if (WSAStartup(MAKEWORD(2, 2), &wsa) != 0) return false;

        _listenSock = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
        if (_listenSock == INVALID_SOCKET) { WSACleanup(); return false; }

        int yes = 1;
        setsockopt(_listenSock, SOL_SOCKET, SO_REUSEADDR, reinterpret_cast<const char*>(&yes), sizeof(yes));

        sockaddr_in addr{};
        addr.sin_family = AF_INET;
        addr.sin_addr.s_addr = inet_addr("127.0.0.1");
        addr.sin_port = htons(static_cast<u_short>(_port));

        if (bind(_listenSock, reinterpret_cast<sockaddr*>(&addr), sizeof(addr)) == SOCKET_ERROR ||
            listen(_listenSock, SOMAXCONN) == SOCKET_ERROR) {
            Stop();
            WSACleanup();
            return false;
        }

        while (!_stop) {
            SOCKET client = accept(_listenSock, nullptr, nullptr);
            if (client == INVALID_SOCKET) {
                if (_stop) break;
                Sleep(20);
                continue;
            }
            std::thread([this, client]() { HandleClient(client); }).detach();
        }
        WSACleanup();
        return true;
    }
};

} // namespace peco
