// MIT License - Adapted from Wireless-Device-Battery-Monitor (hid_battery.rs)
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;
using PecoBatteryDaemon.Native;

namespace PecoBatteryDaemon.Providers;

/// <summary>
/// 读取 Windows 原生 HID Battery Class 设备（如部分直连 USB / 蓝牙 HID++ / 标准 HID 电池驱动上报的外设电量），
/// 严格过滤系统 ACPI 电池（acpi#pnp0c0a），避免与本机电池重复。
/// </summary>
public sealed class WindowsHidBatteryProvider : IBatteryProvider
{
    public string Name => "windows-hid-battery";

    private static readonly Guid BatteryClassGuid = new("72631e54-78a4-11d0-bcf7-00aa00b7b32a");
    private static readonly Regex VidPidRegex = new(@"vid_([0-9a-f]{4})&pid_([0-9a-f]{4})", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private const uint IOCTL_BATTERY_QUERY_TAG = 0x00294040;
    private const uint IOCTL_BATTERY_QUERY_INFORMATION = 0x00294044;
    private const uint IOCTL_BATTERY_QUERY_STATUS = 0x0029404C;
    private const uint BATTERY_CHARGING = 0x00000004;

    [StructLayout(LayoutKind.Sequential)]
    private struct BATTERY_QUERY_INFORMATION
    {
        public uint BatteryTag;
        public int InformationLevel;
        public uint AtRate;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BATTERY_INFORMATION
    {
        public uint Capabilities;
        public byte Technology;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)]
        public byte[] Reserved;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
        public byte[] Chemistry;
        public uint DesignedCapacity;
        public uint FullChargedCapacity;
        public uint DefaultAlert1;
        public uint DefaultAlert2;
        public uint CriticalBias;
        public uint CycleCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BATTERY_WAIT_STATUS
    {
        public uint BatteryTag;
        public uint Timeout;
        public uint PowerState;
        public uint LowCapacity;
        public uint HighCapacity;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BATTERY_STATUS
    {
        public uint PowerState;
        public uint Capacity;
        public uint Voltage;
        public int Rate;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(
        SafeFileHandle hDevice,
        uint dwIoControlCode,
        IntPtr lpInBuffer,
        int nInBufferSize,
        IntPtr lpOutBuffer,
        int nOutBufferSize,
        out int lpBytesReturned,
        IntPtr lpOverlapped);

    public Task<IReadOnlyList<BatteryReading>> PollAsync(CancellationToken ct)
    {
        var results = new List<BatteryReading>();
        try
        {
            foreach (var path in EnumerateBatteryDevicePaths())
            {
                if (ct.IsCancellationRequested) break;
                string low = path.ToLowerInvariant();
                if (!low.Contains("hid#")) continue;
                var m = VidPidRegex.Match(low);
                if (!m.Success) continue;

                var read = ReadSingleBattery(path);
                if (read == null) continue;

                string vidHex = m.Groups[1].Value.ToLowerInvariant();
                string pidHex = m.Groups[2].Value.ToLowerInvariant();
                string id = $"hid:{vidHex}:{pidHex}";

                results.Add(new BatteryReading
                {
                    Id = id,
                    Name = $"HID Device {vidHex.ToUpperInvariant()}:{pidHex.ToUpperInvariant()}",
                    Vendor = "HID Battery",
                    Kind = "other",
                    Transport = "usb",
                    Driver = Name,
                    Capacity = read.Value.Capacity,
                    Charging = read.Value.Charging,
                    Status = read.Value.Charging ? "charging" : "online"
                });
            }
        }
        catch
        {
            // 降级忽略单次 IOCTL 异常
        }
        return Task.FromResult<IReadOnlyList<BatteryReading>>(results);
    }

    public static int? ComputeBatteryPercent(uint capacity, uint fullCharged)
    {
        if (fullCharged == 0 || fullCharged == uint.MaxValue || capacity == uint.MaxValue)
            return null;
        long pct = ((long)capacity * 100L + (long)fullCharged / 2L) / (long)fullCharged;
        return (int)Math.Clamp(pct, 0L, 100L);
    }

    private static List<string> EnumerateBatteryDevicePaths()
    {
        var list = new List<string>();
        var guid = BatteryClassGuid;
        var infoSet = HidNative.SetupDiGetClassDevs(ref guid, null, IntPtr.Zero,
            HidNative.DIGCF_PRESENT | HidNative.DIGCF_DEVICEINTERFACE);
        if (infoSet == IntPtr.Zero || infoSet == new IntPtr(-1))
            return list;

        try
        {
            var data = new HidNative.SP_DEVICE_INTERFACE_DATA
            {
                cbSize = Marshal.SizeOf<HidNative.SP_DEVICE_INTERFACE_DATA>()
            };
            for (int i = 0; HidNative.SetupDiEnumDeviceInterfaces(infoSet, IntPtr.Zero, ref guid, i, ref data); i++)
            {
                HidNative.SetupDiGetDeviceInterfaceDetail(infoSet, ref data, IntPtr.Zero, 0, out int reqSize, IntPtr.Zero);
                if (reqSize <= 4) continue;
                var buf = Marshal.AllocHGlobal(reqSize);
                try
                {
                    Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                    if (!HidNative.SetupDiGetDeviceInterfaceDetail(infoSet, ref data, buf, reqSize, out _, IntPtr.Zero))
                        continue;
                    var path = Marshal.PtrToStringUni(IntPtr.Add(buf, 4));
                    if (!string.IsNullOrEmpty(path)) list.Add(path);
                }
                finally
                {
                    Marshal.FreeHGlobal(buf);
                }
            }
        }
        finally
        {
            HidNative.SetupDiDestroyDeviceInfoList(infoSet);
        }
        return list;
    }

    private static (int Capacity, bool Charging)? ReadSingleBattery(string path)
    {
        using var handle = HidDeviceSession.OpenHandle(path, HidNative.GENERIC_READ | HidNative.GENERIC_WRITE, overlapped: false);
        if (handle == null) return null;

        uint timeoutZero = 0;
        if (!Ioctl(handle, IOCTL_BATTERY_QUERY_TAG, ref timeoutZero, out uint tag) || tag == 0)
            return null;

        var query = new BATTERY_QUERY_INFORMATION { BatteryTag = tag, InformationLevel = 0, AtRate = 0 };
        if (!Ioctl(handle, IOCTL_BATTERY_QUERY_INFORMATION, ref query, out BATTERY_INFORMATION info))
            return null;

        var wait = new BATTERY_WAIT_STATUS { BatteryTag = tag };
        if (!Ioctl(handle, IOCTL_BATTERY_QUERY_STATUS, ref wait, out BATTERY_STATUS status))
            return null;

        int? pct = ComputeBatteryPercent(status.Capacity, info.FullChargedCapacity);
        if (!pct.HasValue) return null;

        return (pct.Value, (status.PowerState & BATTERY_CHARGING) != 0);
    }

    private static bool Ioctl<TIn, TOut>(SafeFileHandle handle, uint code, ref TIn input, out TOut output)
        where TIn : struct
        where TOut : struct
    {
        int inSize = Marshal.SizeOf<TIn>();
        int outSize = Marshal.SizeOf<TOut>();
        IntPtr inPtr = Marshal.AllocHGlobal(inSize);
        IntPtr outPtr = Marshal.AllocHGlobal(outSize);
        try
        {
            Marshal.StructureToPtr(input, inPtr, false);
            if (!DeviceIoControl(handle, code, inPtr, inSize, outPtr, outSize, out _, IntPtr.Zero))
            {
                output = default;
                return false;
            }
            output = Marshal.PtrToStructure<TOut>(outPtr);
            return true;
        }
        finally
        {
            Marshal.FreeHGlobal(inPtr);
            Marshal.FreeHGlobal(outPtr);
        }
    }
}
