// MIT License - Adapted from battery-hub/battery-hub SystemBatteries.cs
using System.Text.RegularExpressions;
using PecoBatteryDaemon.Native;

namespace PecoBatteryDaemon.Providers;

public sealed class BluetoothClassicProvider : IBatteryProvider
{
    public string Name => "bluetooth-classic-xinput";

    private static readonly Regex BtMacRegex = new(
        @"^BTHENUM\\DEV_([0-9A-F]{12})\\", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex SvcMacRegex = new(
        @"&([0-9A-F]{12})_C[0-9A-F]+$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public Task<IReadOnlyList<BatteryReading>> PollAsync(CancellationToken ct)
    {
        var results = new List<BatteryReading>();
        try
        {
            ReadBluetoothDevices(results);
        }
        catch { /* 蓝牙栈异常时不阻断其余 Provider */ }

        try
        {
            ReadXInputControllers(results);
        }
        catch { /* XInput 异常时不阻断其余 Provider */ }

        return Task.FromResult<IReadOnlyList<BatteryReading>>(results);
    }

    private static Dictionary<Guid, int> BuildContainerKinds()
    {
        var kinds = new Dictionary<Guid, int>();
        AddClassKind(kinds, CfgMgrNative.KEYBOARD_CLASS, 1);
        AddClassKind(kinds, CfgMgrNative.MOUSE_CLASS, 2);
        return kinds;
    }

    private static void AddClassKind(Dictionary<Guid, int> kinds, string classGuid, int bit)
    {
        foreach (var id in CfgMgrNative.GetDeviceIds(classGuid))
        {
            if (CfgMgrNative.CM_Locate_DevNodeW(out uint node, id, 0) != 0) continue;
            var container = CfgMgrNative.ReadProperty(node, CfgMgrNative.DEVPKEY_Device_ContainerId);
            if (container == null || container.Length != 16) continue;
            var g = new Guid(container);
            kinds.TryGetValue(g, out int prev);
            kinds[g] = prev | bit;
        }
    }

    private static string InferKind(uint node, Dictionary<Guid, int> kinds, string name)
    {
        var container = CfgMgrNative.ReadProperty(node, CfgMgrNative.DEVPKEY_Device_ContainerId);
        if (container != null && container.Length == 16 && kinds.TryGetValue(new Guid(container), out int k))
        {
            if (k == 1) return "keyboard";
            if (k == 2) return "mouse";
        }
        return GuessKindByName(name);
    }

    public static string GuessKindByName(string name)
    {
        var n = name.ToLowerInvariant();
        if (n.Contains("mouse") || n.Contains("viper") || n.Contains("basilisk") || n.Contains("deathadder") || n.Contains("orochi") || n.Contains("鼠标"))
            return "mouse";
        if (n.Contains("keyboard") || n.Contains("blackwidow") || n.Contains("deathstalker") || n.Contains("keychron") || n.Contains("键盘"))
            return "keyboard";
        if (n.Contains("headset") || n.Contains("headphone") || n.Contains("airpods") || n.Contains("buds") || n.Contains("blackshark") || n.Contains("barracuda") || n.Contains("kraken") || n.Contains("hecate") || n.Contains("耳机"))
            return "headset";
        if (n.Contains("controller") || n.Contains("gamepad") || n.Contains("xbox") || n.Contains("dualsense") || n.Contains("dualshock") || n.Contains("joy-con") || n.Contains("flydigi") || n.Contains("手柄"))
            return "controller";
        return "other";
    }

    private static void ReadBluetoothDevices(List<BatteryReading> results)
    {
        var kinds = BuildContainerKinds();
        var devicesByMac = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);

        foreach (var id in CfgMgrNative.GetDeviceIds(CfgMgrNative.BLUETOOTH_CLASS))
        {
            if (CfgMgrNative.CM_Locate_DevNodeW(out uint node, id, 0) != 0) continue;
            var m = BtMacRegex.Match(id);
            if (m.Success) devicesByMac[m.Groups[1].Value.ToUpperInvariant()] = node;

            var bat = CfgMgrNative.ReadProperty(node, CfgMgrNative.DEVPKEY_Bluetooth_Battery);
            if (bat == null || bat.Length < 1) continue;

            var conn = CfgMgrNative.ReadProperty(node, CfgMgrNative.DEVPKEY_Device_Connected);
            bool connected = conn == null || conn.Length == 0 || conn[0] != 0;
            var label = CfgMgrNative.ReadStringProperty(node, CfgMgrNative.DEVPKEY_NAME) ?? "Bluetooth Device";
            int level = Math.Clamp((int)bat[0], 0, 100);

            results.Add(new BatteryReading
            {
                Id = "bt:" + id,
                Name = label,
                Vendor = "Bluetooth",
                Kind = InferKind(node, kinds, label),
                Transport = "bluetooth",
                Driver = "windows-bt",
                Capacity = connected ? level : null,
                Charging = false,
                Status = connected ? "online" : "asleep"
            });
        }

        // 蓝牙经典耳机：Windows 将电量挂在 Hands-Free System 节点
        foreach (var id in CfgMgrNative.GetDeviceIds(CfgMgrNative.SYSTEM_CLASS))
        {
            if (!id.StartsWith(@"BTHENUM\", StringComparison.OrdinalIgnoreCase)) continue;
            if (CfgMgrNative.CM_Locate_DevNodeW(out uint node, id, 0) != 0) continue;
            var bat = CfgMgrNative.ReadProperty(node, CfgMgrNative.DEVPKEY_Bluetooth_Battery);
            if (bat == null || bat.Length < 1) continue;

            var mac = SvcMacRegex.Match(id);
            if (!mac.Success || !devicesByMac.TryGetValue(mac.Groups[1].Value.ToUpperInvariant(), out uint devNode))
                continue;
            if (CfgMgrNative.ReadProperty(devNode, CfgMgrNative.DEVPKEY_Bluetooth_Battery) != null)
                continue;

            var conn = CfgMgrNative.ReadProperty(devNode, CfgMgrNative.DEVPKEY_Device_Connected);
            bool connected = conn == null || conn.Length == 0 || conn[0] != 0;
            var label = CfgMgrNative.ReadStringProperty(devNode, CfgMgrNative.DEVPKEY_NAME)
                        ?? CfgMgrNative.ReadStringProperty(node, CfgMgrNative.DEVPKEY_NAME)
                        ?? "Bluetooth Headset";
            int level = Math.Clamp((int)bat[0], 0, 100);

            results.Add(new BatteryReading
            {
                Id = "bt:" + id,
                Name = label,
                Vendor = "Bluetooth",
                Kind = "headset",
                Transport = "bluetooth",
                Driver = "windows-bt-hfp",
                Capacity = connected ? level : null,
                Charging = false,
                Status = connected ? "online" : "asleep"
            });
        }
    }

    private static void ReadXInputControllers(List<BatteryReading> results)
    {
        int[] levels = { 5, 35, 65, 100 };
        for (uint slot = 0; slot < 4; slot++)
        {
            if (XInputNative.XInputGetBatteryInformation(slot, XInputNative.BATTERY_DEVTYPE_GAMEPAD, out var info) != 0)
                continue;
            if (info.BatteryType != XInputNative.BATTERY_TYPE_ALKALINE && info.BatteryType != XInputNative.BATTERY_TYPE_NIMH)
                continue;
            int cap = levels[Math.Min(info.BatteryLevel, (byte)3)];
            results.Add(new BatteryReading
            {
                Id = $"xinput:{slot}",
                Name = $"Xbox Controller {slot + 1}",
                Vendor = "Microsoft",
                Kind = "controller",
                Transport = "xinput",
                Driver = "xinput",
                Capacity = cap,
                Charging = false,
                Status = "online"
            });
        }
    }
}
