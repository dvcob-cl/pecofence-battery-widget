using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace PecoBatteryDaemon.Native;

public sealed class HidChannelInfo
{
    public string Path { get; init; } = string.Empty;
    public int VendorId { get; init; }
    public int ProductId { get; init; }
    public int UsagePage { get; init; }
    public int Usage { get; init; }
    public int InterfaceNumber { get; init; } = -1;
    public int InputReportLength { get; init; }
    public int OutputReportLength { get; init; }
    public int FeatureReportLength { get; init; }
    public string Product { get; init; } = string.Empty;
    public string Manufacturer { get; init; } = string.Empty;
    public string GroupKey { get; init; } = string.Empty;
}

public sealed class HidLogicalDevice
{
    public string Id { get; init; } = string.Empty;
    public int VendorId { get; init; }
    public int ProductId { get; init; }
    public string Product { get; init; } = string.Empty;
    public string Manufacturer { get; init; } = string.Empty;
    public bool IsBluetooth { get; init; }
    public List<HidChannelInfo> Channels { get; init; } = new();
}

public static class HidDeviceSession
{
    private static readonly Regex MiRegex = new(@"&mi_([0-9a-f]{2})", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex BtHidRegex = new(@"00001124-0000-1000-8000-00805f9b34fb|bthledevice", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static List<HidChannelInfo> EnumerateChannels()
    {
        var list = new List<HidChannelInfo>();
        HidNative.HidD_GetHidGuid(out var hidGuid);
        var infoSet = HidNative.SetupDiGetClassDevs(ref hidGuid, null, IntPtr.Zero,
            HidNative.DIGCF_PRESENT | HidNative.DIGCF_DEVICEINTERFACE);

        if (infoSet == IntPtr.Zero || infoSet == new IntPtr(-1))
            return list;

        try
        {
            var data = new HidNative.SP_DEVICE_INTERFACE_DATA
            {
                cbSize = Marshal.SizeOf<HidNative.SP_DEVICE_INTERFACE_DATA>()
            };

            for (int i = 0; HidNative.SetupDiEnumDeviceInterfaces(infoSet, IntPtr.Zero, ref hidGuid, i, ref data); i++)
            {
                HidNative.SetupDiGetDeviceInterfaceDetail(infoSet, ref data, IntPtr.Zero, 0, out int reqSize, IntPtr.Zero);
                if (reqSize <= 4) continue;

                var detailBuf = Marshal.AllocHGlobal(reqSize);
                try
                {
                    Marshal.WriteInt32(detailBuf, IntPtr.Size == 8 ? 8 : 6);
                    if (!HidNative.SetupDiGetDeviceInterfaceDetail(infoSet, ref data, detailBuf, reqSize, out _, IntPtr.Zero))
                        continue;

                    var pathPtr = IntPtr.Add(detailBuf, 4);
                    var path = Marshal.PtrToStringUni(pathPtr);
                    if (string.IsNullOrEmpty(path)) continue;

                    var info = InspectChannel(path);
                    if (info != null) list.Add(info);
                }
                finally
                {
                    Marshal.FreeHGlobal(detailBuf);
                }
            }
        }
        finally
        {
            HidNative.SetupDiDestroyDeviceInfoList(infoSet);
        }

        return list;
    }

    public static List<HidLogicalDevice> GroupLogicalDevices(IEnumerable<HidChannelInfo> channels)
    {
        var groups = new Dictionary<string, List<HidChannelInfo>>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in channels)
        {
            var key = $"{c.VendorId:x4}:{c.ProductId:x4}";
            if (!groups.TryGetValue(key, out var list))
            {
                list = new List<HidChannelInfo>();
                groups[key] = list;
            }
            list.Add(c);
        }

        var result = new List<HidLogicalDevice>();
        foreach (var (key, chs) in groups)
        {
            var first = chs[0];
            var name = chs.Select(x => x.Product)
                           .Where(p => !string.IsNullOrWhiteSpace(p))
                           .OrderBy(p => p.StartsWith("Controller (", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                           .FirstOrDefault()
                       ?? $"HID {first.VendorId:X4}:{first.ProductId:X4}";
            var mfg = chs.Select(x => x.Manufacturer).FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)) ?? "";
            bool isBt = chs.Any(x => BtHidRegex.IsMatch(x.Path));
            result.Add(new HidLogicalDevice
            {
                Id = $"hid:{first.VendorId:x4}:{first.ProductId:x4}",
                VendorId = first.VendorId,
                ProductId = first.ProductId,
                Product = name,
                Manufacturer = mfg,
                IsBluetooth = isBt,
                Channels = chs
            });
        }
        return result;
    }

    private static HidChannelInfo? InspectChannel(string path)
    {
        // 查询元数据仅需 0 访问权限（避免被独占键盘/鼠标拒绝）
        using var handle = OpenHandle(path, 0, overlapped: false);
        if (handle == null || handle.IsInvalid) return null;

        var attr = new HidNative.HIDD_ATTRIBUTES { Size = Marshal.SizeOf<HidNative.HIDD_ATTRIBUTES>() };
        if (!HidNative.HidD_GetAttributes(handle, ref attr)) return null;

        if (!HidNative.HidD_GetPreparsedData(handle, out var ppData)) return null;
        HidNative.HIDP_CAPS caps;
        try
        {
            if (HidNative.HidP_GetCaps(ppData, out caps) < 0) return null;
        }
        finally
        {
            HidNative.HidD_FreePreparsedData(ppData);
        }

        var prod = HidNative.ReadProductString(handle) ?? string.Empty;
        var mfg = HidNative.ReadManufacturerString(handle) ?? string.Empty;
        int iface = -1;
        var m = MiRegex.Match(path);
        if (m.Success) iface = Convert.ToInt32(m.Groups[1].Value, 16);

        return new HidChannelInfo
        {
            Path = path,
            VendorId = attr.VendorID,
            ProductId = attr.ProductID,
            UsagePage = caps.UsagePage,
            Usage = caps.Usage,
            InterfaceNumber = iface,
            InputReportLength = caps.InputReportByteLength,
            OutputReportLength = caps.OutputReportByteLength,
            FeatureReportLength = caps.FeatureReportByteLength,
            Product = prod,
            Manufacturer = mfg,
            GroupKey = ExtractContainerToken(path)
        };
    }

    private static string ExtractContainerToken(string path)
    {
        // 提取同一物理复合设备共用的父实例标识（移除 &mi_xx / &colxx）
        var idx = path.IndexOf("#{", StringComparison.OrdinalIgnoreCase);
        var core = idx > 0 ? path[..idx] : path;
        core = Regex.Replace(core, @"&mi_[0-9a-f]{2}", "", RegexOptions.IgnoreCase);
        core = Regex.Replace(core, @"&col[0-9a-f]{2}", "", RegexOptions.IgnoreCase);
        return core.ToLowerInvariant();
    }

    public static SafeFileHandle? OpenHandle(string path, uint desiredAccess, bool overlapped)
    {
        uint flags = overlapped ? HidNative.FILE_FLAG_OVERLAPPED : 0;
        var handle = HidNative.CreateFile(
            path,
            desiredAccess,
            HidNative.FILE_SHARE_READ | HidNative.FILE_SHARE_WRITE,
            IntPtr.Zero,
            HidNative.OPEN_EXISTING,
            flags,
            IntPtr.Zero);
        return handle.IsInvalid ? null : handle;
    }

    public static SafeFileHandle? OpenReadWrite(string path)
    {
        return OpenHandle(path, HidNative.GENERIC_READ | HidNative.GENERIC_WRITE, overlapped: true)
            ?? OpenHandle(path, HidNative.GENERIC_WRITE, overlapped: true)
            ?? OpenHandle(path, HidNative.GENERIC_READ, overlapped: true)
            ?? OpenHandle(path, 0, overlapped: false);
    }

    public static bool SendFeatureReport(SafeFileHandle handle, byte[] data)
    {
        return HidNative.HidD_SetFeature(handle, data, data.Length);
    }

    public static byte[]? GetFeatureReport(SafeFileHandle handle, byte reportId, int length)
    {
        var buf = new byte[Math.Max(2, length)];
        buf[0] = reportId;
        if (!HidNative.HidD_GetFeature(handle, buf, buf.Length)) return null;
        return buf;
    }

    public static bool WriteOutputReport(SafeFileHandle handle, byte[] data, int timeoutMs = 400)
    {
        using var evt = new ManualResetEvent(false);
        var ov = new NativeOverlapped { EventHandle = evt.SafeWaitHandle.DangerousGetHandle() };
        if (HidNative.WriteFile(handle, data, data.Length, out _, ref ov))
            return true;

        int err = Marshal.GetLastWin32Error();
        if (err != HidNative.ERROR_IO_PENDING) return false;

        if (!evt.WaitOne(timeoutMs))
        {
            HidNative.CancelIoEx(handle, IntPtr.Zero);
            return false;
        }
        return HidNative.GetOverlappedResult(handle, ref ov, out _, false);
    }

    public static byte[]? ReadInputReport(SafeFileHandle handle, int bufferLength, int timeoutMs = 200)
    {
        int len = Math.Max(64, bufferLength);
        var buf = new byte[len];
        using var evt = new ManualResetEvent(false);
        var ov = new NativeOverlapped { EventHandle = evt.SafeWaitHandle.DangerousGetHandle() };

        if (HidNative.ReadFile(handle, buf, buf.Length, out int read, ref ov))
        {
            return read > 0 ? buf[..read] : null;
        }

        int err = Marshal.GetLastWin32Error();
        if (err != HidNative.ERROR_IO_PENDING) return null;

        if (!evt.WaitOne(timeoutMs))
        {
            HidNative.CancelIoEx(handle, IntPtr.Zero);
            return null;
        }

        if (!HidNative.GetOverlappedResult(handle, ref ov, out int bytes, false) || bytes <= 0)
            return null;

        return buf[..bytes];
    }

    public static void DrainInputReports(SafeFileHandle handle, int bufferLength, int maxFrames = 12)
    {
        for (int i = 0; i < maxFrames; i++)
        {
            var f = ReadInputReport(handle, bufferLength, 5);
            if (f == null || f.Length == 0) break;
        }
    }
}
