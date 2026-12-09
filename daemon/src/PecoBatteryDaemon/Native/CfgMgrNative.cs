// MIT License - Adapted from battery-hub/battery-hub SystemBatteries.cs
using System.Runtime.InteropServices;
using System.Text;

namespace PecoBatteryDaemon.Native;

public static class CfgMgrNative
{
    public const uint CM_GETIDLIST_FILTER_PRESENT = 0x100;
    public const uint CM_GETIDLIST_FILTER_CLASS = 0x200;

    public const string BLUETOOTH_CLASS = "{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}";
    public const string SYSTEM_CLASS = "{4d36e97d-e325-11ce-bfc1-08002be10318}";
    public const string KEYBOARD_CLASS = "{4d36e96b-e325-11ce-bfc1-08002be10318}";
    public const string MOUSE_CLASS = "{4d36e96f-e325-11ce-bfc1-08002be10318}";

    [StructLayout(LayoutKind.Sequential)]
    public struct PropertyKey
    {
        public Guid Fmtid;
        public uint Pid;
    }

    public static PropertyKey Key(string guid, uint pid) => new() { Fmtid = new Guid(guid), Pid = pid };

    public static readonly PropertyKey DEVPKEY_Bluetooth_Battery = Key("104EA319-6EE2-4701-BD47-8DDBF425BBE5", 2);
    public static readonly PropertyKey DEVPKEY_Device_Connected = Key("83DA6326-97A6-4088-9453-A1923F573B29", 15);
    public static readonly PropertyKey DEVPKEY_NAME = Key("b725f130-47ef-101a-a5f1-02608c9eebac", 10);
    public static readonly PropertyKey DEVPKEY_Device_ContainerId = Key("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c", 2);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_ID_List_SizeW(out int length, string filter, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_Device_ID_ListW(string filter, char[] buffer, int length, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    public static extern int CM_Locate_DevNodeW(out uint node, string id, uint flags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_DevNode_PropertyW(
        uint node, ref PropertyKey key, out uint type, byte[] buffer, ref int size, uint flags);

    public static string[] GetDeviceIds(string classGuid)
    {
        uint flags = CM_GETIDLIST_FILTER_CLASS | CM_GETIDLIST_FILTER_PRESENT;
        if (CM_Get_Device_ID_List_SizeW(out int length, classGuid, flags) != 0 || length <= 0)
            return Array.Empty<string>();
        var buf = new char[length];
        if (CM_Get_Device_ID_ListW(classGuid, buf, length, flags) != 0)
            return Array.Empty<string>();
        return new string(buf).Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }

    public static byte[]? ReadProperty(uint node, PropertyKey key)
    {
        int size = 512;
        var buf = new byte[size];
        if (CM_Get_DevNode_PropertyW(node, ref key, out _, buf, ref size, 0) != 0)
            return null;
        Array.Resize(ref buf, size);
        return buf;
    }

    public static string? ReadStringProperty(uint node, PropertyKey key)
    {
        var raw = ReadProperty(node, key);
        if (raw == null) return null;
        return Encoding.Unicode.GetString(raw).TrimEnd('\0').Trim();
    }
}
