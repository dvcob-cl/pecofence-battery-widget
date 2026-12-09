// MIT License - Adapted from battery-hub/battery-hub BleBatteries.cs
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PecoBatteryDaemon.Providers;

/// <summary>
/// 通过 Windows 内置 csc.exe + System32\WinMetadata 动态编译零 NuGet 依赖的 BLE GATT 0x180F 读取器。
/// 若系统无 WinMetadata 或编译器，自动静默跳过而不影响守护进程主体。
/// </summary>
public sealed class BleGattProvider : IBatteryProvider
{
    public string Name => "ble-gatt";

    private readonly string _helperDir;
    private readonly string _helperExe;
    private bool _initAttempted;
    private bool _helperReady;
    private DateTime _lastPollUtc = DateTime.MinValue;
    private List<BatteryReading> _cached = new();

    public BleGattProvider(string dataDir)
    {
        _helperDir = dataDir;
        _helperExe = Path.Combine(dataDir, "PecoBleReader.exe");
    }

    public async Task<IReadOnlyList<BatteryReading>> PollAsync(CancellationToken ct)
    {
        // BLE 读取相对耗时，节流至每 45 秒一次，期间返回最近缓存
        if ((DateTime.UtcNow - _lastPollUtc).TotalSeconds < 45 && _cached.Count > 0)
            return _cached;

        if (!EnsureHelperBuilt())
            return Array.Empty<BatteryReading>();

        try
        {
            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = _helperExe,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                }
            };
            proc.Start();

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(15));
            var json = await proc.StandardOutput.ReadToEndAsync();
            await proc.WaitForExitAsync(timeoutCts.Token);

            var items = JsonSerializer.Deserialize<List<BleItem>>(json) ?? new List<BleItem>();
            var list = items.Select(x => new BatteryReading
            {
                Id = x.Id,
                Name = x.Name,
                Vendor = "Bluetooth LE",
                Kind = BluetoothClassicProvider.GuessKindByName(x.Name),
                Transport = "ble",
                Driver = "ble-gatt-180f",
                Capacity = Math.Clamp(x.Capacity, 0, 100),
                Charging = false,
                Status = x.Connected ? "online" : "asleep"
            }).ToList();

            _cached = list;
            _lastPollUtc = DateTime.UtcNow;
            return list;
        }
        catch
        {
            return _cached;
        }
    }

    private bool EnsureHelperBuilt()
    {
        if (_initAttempted) return _helperReady;
        _initAttempted = true;

        try
        {
            if (File.Exists(_helperExe))
            {
                _helperReady = true;
                return true;
            }

            var winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var csc = Path.Combine(winDir, @"Microsoft.NET\Framework64\v4.0.30319\csc.exe");
            var winMd = Path.Combine(winDir, @"System32\WinMetadata");
            if (!File.Exists(csc) || !Directory.Exists(winMd))
                return false;

            var devMd = Path.Combine(winMd, "Windows.Devices.winmd");
            var fndMd = Path.Combine(winMd, "Windows.Foundation.winmd");
            var stoMd = Path.Combine(winMd, "Windows.Storage.winmd");
            var sysRt = Path.Combine(Path.GetDirectoryName(csc)!, "System.Runtime.dll");
            if (!File.Exists(devMd) || !File.Exists(fndMd) || !File.Exists(stoMd))
                return false;

            Directory.CreateDirectory(_helperDir);
            var srcPath = Path.Combine(_helperDir, "PecoBleReader.cs");
            File.WriteAllText(srcPath, BleSourceCode);

            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = csc,
                Arguments = $"/nologo /optimize+ /target:exe /platform:anycpu \"/out:{_helperExe}\" " +
                            $"\"/r:{devMd}\" \"/r:{fndMd}\" \"/r:{stoMd}\" \"/r:{sysRt}\" \"{srcPath}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            if (proc == null) return false;
            proc.WaitForExit(15000);
            _helperReady = proc.ExitCode == 0 && File.Exists(_helperExe);
            return _helperReady;
        }
        catch
        {
            return false;
        }
    }

    private sealed class BleItem
    {
        [JsonPropertyName("id")] public string Id { get; set; } = "";
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("capacity")] public int Capacity { get; set; }
        [JsonPropertyName("connected")] public bool Connected { get; set; }
    }

    private const string BleSourceCode = @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Windows.Foundation;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Storage.Streams;

static class Program
{
    const uint FILTER_PRESENT = 0x100, FILTER_CLASS = 0x200;
    const string BLUETOOTH_CLASS = ""{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}"";

    [StructLayout(LayoutKind.Sequential)]
    struct PropertyKey { public Guid Fmtid; public uint Pid; }
    static PropertyKey Key(string guid, uint pid) { PropertyKey k; k.Fmtid = new Guid(guid); k.Pid = pid; return k; }
    static readonly PropertyKey BATTERY = Key(""104EA319-6EE2-4701-BD47-8DDBF425BBE5"", 2);
    static readonly PropertyKey NAME = Key(""b725f130-47ef-101a-a5f1-02608c9eebac"", 10);

    [DllImport(""cfgmgr32.dll"", CharSet = CharSet.Unicode)]
    static extern int CM_Get_Device_ID_List_SizeW(out int length, string filter, uint flags);
    [DllImport(""cfgmgr32.dll"", CharSet = CharSet.Unicode)]
    static extern int CM_Get_Device_ID_ListW(string filter, char[] buffer, int length, uint flags);
    [DllImport(""cfgmgr32.dll"", CharSet = CharSet.Unicode)]
    static extern int CM_Locate_DevNodeW(out uint node, string id, uint flags);
    [DllImport(""cfgmgr32.dll"", CharSet = CharSet.Unicode)]
    static extern int CM_Get_DevNode_PropertyW(uint node, ref PropertyKey key, out uint type, byte[] buffer, ref int size, uint flags);

    static byte[] Read(uint node, PropertyKey key)
    {
        uint type; int size = 512; byte[] buffer = new byte[size];
        if (CM_Get_DevNode_PropertyW(node, ref key, out type, buffer, ref size, 0) != 0) return null;
        Array.Resize(ref buffer, size);
        return buffer;
    }

    static string[] Ids()
    {
        uint flags = FILTER_CLASS | FILTER_PRESENT; int length;
        if (CM_Get_Device_ID_List_SizeW(out length, BLUETOOTH_CLASS, flags) != 0) return new string[0];
        char[] ids = new char[length];
        if (CM_Get_Device_ID_ListW(BLUETOOTH_CLASS, ids, length, flags) != 0) return new string[0];
        return new string(ids).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
    }

    static T Wait<T>(IAsyncOperation<T> op, int timeoutMs)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (op.Status == AsyncStatus.Started)
        {
            if (DateTime.UtcNow > deadline) { op.Cancel(); throw new TimeoutException(); }
            Thread.Sleep(10);
        }
        if (op.Status != AsyncStatus.Completed) throw new InvalidOperationException(op.Status.ToString());
        return op.GetResults();
    }

    static int Level(ulong address)
    {
        using (var device = Wait(BluetoothLEDevice.FromBluetoothAddressAsync(address), 2500))
        {
            if (device == null) return -1;
            var services = Wait(device.GetGattServicesForUuidAsync(GattServiceUuids.Battery, BluetoothCacheMode.Uncached), 3500);
            if (services.Status != GattCommunicationStatus.Success) return -1;
            foreach (var service in services.Services)
            {
                using (service)
                {
                    var chars = Wait(service.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel, BluetoothCacheMode.Uncached), 2500);
                    if (chars.Status != GattCommunicationStatus.Success) continue;
                    foreach (var c in chars.Characteristics)
                    {
                        var value = Wait(c.ReadValueAsync(BluetoothCacheMode.Uncached), 2500);
                        if (value.Status != GattCommunicationStatus.Success || value.Value.Length < 1) continue;
                        byte level = DataReader.FromBuffer(value.Value).ReadByte();
                        if (level <= 100) return level;
                    }
                }
            }
        }
        return -1;
    }

    static string Quote(string s)
    {
        var sb = new StringBuilder(""\"""");
        foreach (char c in s)
        {
            if (c == '""' || c == '\\') sb.Append('\\').Append(c);
            else if (c < 0x20) sb.Append(""\\u"").Append(((int)c).ToString(""x4""));
            else sb.Append(c);
        }
        return sb.Append('""').ToString();
    }

    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        var found = new List<string>();
        var seen = new HashSet<string>();
        var stopAt = DateTime.UtcNow.AddSeconds(12);
        foreach (string id in Ids())
        {
            if (DateTime.UtcNow > stopAt) break;
            var m = System.Text.RegularExpressions.Regex.Match(id, @""^BTHLE\\DEV_([0-9A-F]{12})\\"", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (!m.Success) continue;
            string mac = m.Groups[1].Value.ToUpperInvariant();
            if (!seen.Add(mac)) continue;
            uint node;
            if (CM_Locate_DevNodeW(out node, id, 0) != 0) continue;
            if (Read(node, BATTERY) != null) continue;
            int level;
            try { level = Level(Convert.ToUInt64(mac, 16)); }
            catch (Exception) { level = -1; }
            if (level < 0) continue;
            byte[] name = Read(node, NAME);
            string label = name == null ? ""Bluetooth LE device"" : Encoding.Unicode.GetString(name).TrimEnd('\0');
            found.Add(""{\""id\"":"" + Quote(""ble:"" + mac) + "",\""name\"":"" + Quote(label) + "",\""capacity\"":"" + level + "",\""connected\"":true}"");
        }
        Console.Out.WriteLine(""["" + string.Join("","", found.ToArray()) + ""]"");
        return 0;
    }
}";
}
