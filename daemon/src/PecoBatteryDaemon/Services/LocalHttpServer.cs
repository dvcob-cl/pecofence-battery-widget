using System.Net;
using System.Text;
using System.Text.Json;
using PecoBatteryDaemon.Models;

namespace PecoBatteryDaemon.Services;

public sealed class LocalHttpServer
{
    private readonly HttpListener _listener = new();
    private readonly DeviceCoordinator _coordinator;
    private readonly int _port;
    private readonly DateTime _startedAtUtc = DateTime.UtcNow;

    public LocalHttpServer(DeviceCoordinator coordinator, int port = 19215)
    {
        _coordinator = coordinator;
        _port = port;
        _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
    }

    public async Task RunAsync(CancellationToken ct)
    {
        _listener.Start();
        try
        {
            while (!ct.IsCancellationRequested)
            {
                HttpListenerContext ctx;
                try
                {
                    ctx = await _listener.GetContextAsync().WaitAsync(ct);
                }
                catch (OperationCanceledException) { break; }
                catch (HttpListenerException) { break; }

                _ = Task.Run(() => HandleRequestAsync(ctx, ct), ct);
            }
        }
        finally
        {
            try { _listener.Stop(); } catch { }
            try { _listener.Close(); } catch { }
        }
    }

    private async Task HandleRequestAsync(HttpListenerContext ctx, CancellationToken ct)
    {
        var req = ctx.Request;
        var res = ctx.Response;
        res.Headers["Access-Control-Allow-Origin"] = "*";
        res.Headers["Access-Control-Allow-Methods"] = "GET, POST, DELETE, OPTIONS";
        res.Headers["Access-Control-Allow-Headers"] = "Content-Type";

        if (req.HttpMethod == "OPTIONS")
        {
            res.StatusCode = 204;
            res.Close();
            return;
        }

        try
        {
            string path = (req.Url?.AbsolutePath ?? "/").TrimEnd('/');
            if (string.IsNullOrEmpty(path)) path = "/";

            if (req.HttpMethod == "GET" && path == "/api/health")
            {
                await WriteJsonAsync(res, 200, new
                {
                    ok = true,
                    version = "1.2.0",
                    port = _port,
                    uptimeSec = (int)(DateTime.UtcNow - _startedAtUtc).TotalSeconds,
                    providers = new[] { "bluetooth-classic-xinput", "ble-gatt", "windows-hid-battery", "hid-drivers", "raw-input-activity", "host-battery" }
                });
                return;
            }

            if (req.HttpMethod == "GET" && path == "/api/devices")
            {
                await WriteJsonAsync(res, 200, _coordinator.GetSnapshot());
                return;
            }

            if (req.HttpMethod == "POST" && path == "/api/devices/refresh")
            {
                var snap = await _coordinator.RefreshOnceAsync(ct);
                await WriteJsonAsync(res, 200, snap);
                return;
            }

            if (req.HttpMethod == "GET" && path.StartsWith("/api/devices/") && path.EndsWith("/history"))
            {
                string encodedId = path["/api/devices/".Length..^"/history".Length];
                string id = Uri.UnescapeDataString(encodedId);
                string range = req.QueryString["range"] ?? "24h";
                var hist = _coordinator.GetHistory(id, range);
                if (hist == null)
                    await WriteJsonAsync(res, 404, new { error = "device not found", id });
                else
                    await WriteJsonAsync(res, 200, hist);
                return;
            }

            if (req.HttpMethod == "POST" && path == "/api/scan/start")
            {
                var (sid, dur) = _coordinator.Scanner.StartScan(_coordinator.GetProfiles());
                await WriteJsonAsync(res, 200, new { ok = true, sessionId = sid, durationSec = dur });
                return;
            }

            if (req.HttpMethod == "GET" && path == "/api/scan/status")
            {
                await WriteJsonAsync(res, 200, _coordinator.Scanner.GetStatus());
                return;
            }

            if (req.HttpMethod == "POST" && path == "/api/scan/calibrate")
            {
                using var reader = new StreamReader(req.InputStream, Encoding.UTF8);
                var body = await reader.ReadToEndAsync();
                var cal = JsonSerializer.Deserialize<CalibrateRequest>(body);
                if (cal == null)
                {
                    await WriteJsonAsync(res, 400, new { error = "invalid payload" });
                    return;
                }
                var prof = _coordinator.SaveCalibratedProfile(cal);
                await _coordinator.RefreshOnceAsync(ct);
                await WriteJsonAsync(res, 200, new { ok = true, profile = prof });
                return;
            }

            if (req.HttpMethod == "DELETE" && path.StartsWith("/api/scan/profiles/"))
            {
                string id = Uri.UnescapeDataString(path["/api/scan/profiles/".Length..]);
                bool removed = _coordinator.DeleteProfile(id);
                await WriteJsonAsync(res, removed ? 200 : 404, new { ok = removed, id });
                return;
            }

            await WriteJsonAsync(res, 404, new { error = "not found", path });
        }
        catch (Exception ex)
        {
            await WriteJsonAsync(res, 500, new { error = ex.Message });
        }
    }

    private static async Task WriteJsonAsync(HttpListenerResponse res, int statusCode, object payload)
    {
        var json = JsonSerializer.Serialize(payload);
        var bytes = Encoding.UTF8.GetBytes(json);
        res.StatusCode = statusCode;
        res.ContentType = "application/json; charset=utf-8";
        res.ContentLength64 = bytes.Length;
        await res.OutputStream.WriteAsync(bytes);
        res.Close();
    }
}
