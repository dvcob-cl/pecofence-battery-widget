using System.Text;
using System.Text.Json;
using PecoBatteryDaemon.Native;
using PecoBatteryDaemon.Services;

namespace PecoBatteryDaemon;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        int port = 19215;
        int intervalSec = 15;
        bool once = false;
        bool listHid = false;

        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--once") once = true;
            else if (args[i] == "--list-hid") listHid = true;
            else if (args[i] == "--port" && i + 1 < args.Length && int.TryParse(args[i + 1], out int p)) port = p;
            else if (args[i] == "--interval" && i + 1 < args.Length && int.TryParse(args[i + 1], out int sec)) intervalSec = Math.Max(5, sec);
        }

        if (listHid)
        {
            var chs = HidDeviceSession.EnumerateChannels();
            var devs = HidDeviceSession.GroupLogicalDevices(chs);
            Console.WriteLine(JsonSerializer.Serialize(devs, new JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }

        string dataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PecoBatteryDaemon");

        if (once)
        {
            var onceCoordinator = new DeviceCoordinator(dataDir);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var snap = await onceCoordinator.RefreshOnceAsync(cts.Token);
            Console.WriteLine(JsonSerializer.Serialize(snap, new JsonSerializerOptions { WriteIndented = true }));
            return 0;
        }

        using var mutex = new Mutex(true, $"Local\\PecoBatteryDaemon_{port}", out bool createdNew);
        if (!createdNew)
        {
            Console.Error.WriteLine($"PecoBatteryDaemon is already running on port {port}.");
            return 0;
        }

        using var activityMonitor = new HidActivityMonitor();
        activityMonitor.Start();
        var coordinator = new DeviceCoordinator(dataDir, activityMonitor);

        using var appCts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            appCts.Cancel();
        };

        // 先执行首轮异步采集，确保接口就绪即可返回数据
        _ = Task.Run(async () =>
        {
            while (!appCts.IsCancellationRequested)
            {
                try { await coordinator.RefreshOnceAsync(appCts.Token); }
                catch { }

                try { await Task.Delay(TimeSpan.FromSeconds(intervalSec), appCts.Token); }
                catch (OperationCanceledException) { break; }
            }
        }, appCts.Token);

        var server = new LocalHttpServer(coordinator, port);
        await server.RunAsync(appCts.Token);
        return 0;
    }
}
