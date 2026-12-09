using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace PecoBatteryDaemon.Services;

/// <summary>
/// 只读设备输入活跃度追踪器：
/// 仅通过 Win32 Raw Input (RIDEV_INPUTSINK + RID_HEADER) 读取触发输入事件的设备句柄（hDevice）并映射到 hid:vid:pid，
/// 绝不读取任何键码、字符或坐标，零隐私风险。用于在无电量接口时区分「真正已接入在用」与「仅插着空闲接收器」。
/// </summary>
public sealed class HidActivityMonitor : IDisposable
{
    private static readonly Regex VidPidRegex = new(@"vid[_&]([0-9a-f]{4,8})&pid[_&]([0-9a-f]{4,8})", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly ConcurrentDictionary<string, long> _lastActivityMs = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<IntPtr, string?> _handleToDeviceId = new();

    private Thread? _thread;
    private uint _threadId;
    private IntPtr _hwnd = IntPtr.Zero;
    private WndProcDelegate? _wndProcDelegate;
    private volatile bool _disposed;

    private const int WM_INPUT = 0x00FF;
    private const int WM_DESTROY = 0x0002;
    private const int WM_QUIT = 0x0012;
    private const uint RID_HEADER = 0x10000005;
    private const uint RIDI_DEVICENAME = 0x20000007;
    private const uint RIDEV_INPUTSINK = 0x00000100;
    private static readonly IntPtr HWND_MESSAGE = new(-3);

    private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEX
    {
        public uint cbSize;
        public uint style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTDEVICE
    {
        public ushort usUsagePage;
        public ushort usUsage;
        public uint dwFlags;
        public IntPtr hwndTarget;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTHEADER
    {
        public uint dwType;
        public uint dwSize;
        public IntPtr hDevice;
        public IntPtr wParam;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int ptX;
        public int ptY;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClassEx(ref WNDCLASSEX lpwcx);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(
        uint dwExStyle, string lpClassName, string lpWindowName, uint dwStyle,
        int x, int y, int nWidth, int nHeight, IntPtr hWndParent, IntPtr hMenu, IntPtr hInstance, IntPtr lpParam);

    [DllImport("user32.dll")]
    private static extern IntPtr DefWindowProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] pRawInputDevices, uint uiNumDevices, uint cbSize);

    [DllImport("user32.dll")]
    private static extern uint GetRawInputData(IntPtr hRawInput, uint uiCommand, out RAWINPUTHEADER pData, ref uint pcbSize, uint cbSizeHeader);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint GetRawInputDeviceInfo(IntPtr hDevice, uint uiCommand, IntPtr pData, ref uint pcbSize);

    [DllImport("user32.dll")]
    private static extern int GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref MSG lpMsg);

    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessage(ref MSG lpMsg);

    [DllImport("user32.dll")]
    private static extern bool PostThreadMessage(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);

    public static string? ExtractDeviceIdFromRawPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        var m = VidPidRegex.Match(path);
        if (!m.Success) return null;
        string vid = m.Groups[1].Value;
        string pid = m.Groups[2].Value;
        if (vid.Length > 4) vid = vid[^4..];
        if (pid.Length > 4) pid = pid[^4..];
        return $"hid:{vid.ToLowerInvariant()}:{pid.ToLowerInvariant()}";
    }

    public long? GetLastActivityMs(string deviceId) =>
        _lastActivityMs.TryGetValue(deviceId, out var ts) ? ts : null;

    public void Start()
    {
        if (_disposed || _thread != null) return;
        _thread = new Thread(MessageLoop)
        {
            IsBackground = true,
            Name = "PecoHidActivityPump"
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    private void MessageLoop()
    {
        try
        {
            _threadId = GetCurrentThreadId();
            _wndProcDelegate = WndProc;
            string clsName = $"PecoRawInputSink_{_threadId}_{Environment.TickCount}";
            var hInst = GetModuleHandle(null);
            var wc = new WNDCLASSEX
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate),
                hInstance = hInst,
                lpszClassName = clsName
            };

            if (RegisterClassEx(ref wc) == 0) return;

            _hwnd = CreateWindowEx(0, clsName, "", 0, 0, 0, 0, 0, HWND_MESSAGE, IntPtr.Zero, hInst, IntPtr.Zero);
            if (_hwnd == IntPtr.Zero) return;

            var rids = new[]
            {
                new RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x06, dwFlags = RIDEV_INPUTSINK, hwndTarget = _hwnd }, // Keyboard
                new RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x02, dwFlags = RIDEV_INPUTSINK, hwndTarget = _hwnd }, // Mouse
                new RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x04, dwFlags = RIDEV_INPUTSINK, hwndTarget = _hwnd }, // Joystick
                new RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x05, dwFlags = RIDEV_INPUTSINK, hwndTarget = _hwnd }, // Gamepad
            };

            if (!RegisterRawInputDevices(rids, (uint)rids.Length, (uint)Marshal.SizeOf<RAWINPUTDEVICE>()))
            {
                DestroyWindow(_hwnd);
                _hwnd = IntPtr.Zero;
                return;
            }

            while (!_disposed && GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
            {
                TranslateMessage(ref msg);
                DispatchMessage(ref msg);
            }
        }
        catch
        {
            // 非交互式会话或沙箱失败时静默降级，不影响主采集服务
        }
    }

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == WM_INPUT)
        {
            RecordRawHeader(lParam);
        }
        else if (msg == WM_DESTROY)
        {
            _hwnd = IntPtr.Zero;
        }
        return DefWindowProc(hWnd, msg, wParam, lParam);
    }

    private void RecordRawHeader(IntPtr hRawInput)
    {
        uint hdrSize = (uint)Marshal.SizeOf<RAWINPUTHEADER>();
        uint sz = hdrSize;
        if (GetRawInputData(hRawInput, RID_HEADER, out var header, ref sz, hdrSize) == uint.MaxValue)
            return;

        if (header.hDevice == IntPtr.Zero) return;

        string? id = _handleToDeviceId.GetOrAdd(header.hDevice, ResolveDeviceId);
        if (id != null)
        {
            _lastActivityMs[id] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }
    }

    private static string? ResolveDeviceId(IntPtr hDevice)
    {
        uint chars = 0;
        GetRawInputDeviceInfo(hDevice, RIDI_DEVICENAME, IntPtr.Zero, ref chars);
        if (chars == 0 || chars > 2048) return null;

        IntPtr buf = Marshal.AllocHGlobal((int)(chars * 2 + 4));
        try
        {
            if (GetRawInputDeviceInfo(hDevice, RIDI_DEVICENAME, buf, ref chars) == uint.MaxValue)
                return null;
            string? path = Marshal.PtrToStringUni(buf);
            return ExtractDeviceIdFromRawPath(path);
        }
        finally
        {
            Marshal.FreeHGlobal(buf);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            if (_hwnd != IntPtr.Zero) DestroyWindow(_hwnd);
            if (_threadId != 0) PostThreadMessage(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        }
        catch { }
    }
}
