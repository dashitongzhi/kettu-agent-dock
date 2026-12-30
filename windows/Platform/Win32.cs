using System.Runtime.InteropServices;

namespace AgentDock.Platform;

public sealed record DisplayInfo(
    string DeviceName,
    int WorkLeft,
    int WorkTop,
    int WorkRight,
    int WorkBottom,
    uint DpiX,
    uint DpiY,
    bool IsPrimary)
{
    public double ScaleX => DpiX > 0 ? DpiX / 96.0 : 1.0;
    public double ScaleY => DpiY > 0 ? DpiY / 96.0 : 1.0;

    /// <summary>Work area expressed in device-independent pixels (DIPs) for this monitor's DPI.</summary>
    public double DipLeft => WorkLeft / ScaleX;
    public double DipTop => WorkTop / ScaleY;
    public double DipRight => WorkRight / ScaleX;
    public double DipBottom => WorkBottom / ScaleY;
    public double DipWidth => DipRight - DipLeft;
    public double DipHeight => DipBottom - DipTop;
}

public static class Win32
{
    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_TOPMOST = 0x00000008;
    public const int WS_EX_TRANSPARENT = 0x00000020;
    public const int WS_EX_TOOLWINDOW = 0x00000080;
    public const int WS_EX_NOACTIVATE = 0x08000000;

    private const int MDT_EFFECTIVE_DPI = 0;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private static readonly IntPtr HWND_TOPMOST = new(-1);

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }

    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, ref RECT lprcMonitor, IntPtr dwData);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    public static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    public static bool WindowContainsScreenPoint(IntPtr hwnd, int screenX, int screenY)
    {
        if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var rect)) return false;
        return screenX >= rect.Left && screenX <= rect.Right
            && screenY >= rect.Top && screenY <= rect.Bottom;
    }

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    public static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX lpmi);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hMonitor, int dpiType, out uint dpiX, out uint dpiY);

    public const int VK_LBUTTON = 0x01;
    public const int VK_RBUTTON = 0x02;

    public static void ApplyDockWindowStyles(IntPtr hwnd, bool noActivate = true)
    {
        if (hwnd == IntPtr.Zero) return;
        var exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
        exStyle |= WS_EX_TOPMOST | WS_EX_TOOLWINDOW;
        if (noActivate) exStyle |= WS_EX_NOACTIVATE;
        else exStyle &= ~WS_EX_NOACTIVATE;
        _ = SetWindowLong(hwnd, GWL_EXSTYLE, exStyle);
    }

    public static void SetClickThrough(IntPtr hwnd, bool clickThrough)
    {
        if (hwnd == IntPtr.Zero) return;
        var exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
        if (clickThrough) exStyle |= WS_EX_TRANSPARENT;
        else exStyle &= ~WS_EX_TRANSPARENT;
        _ = SetWindowLong(hwnd, GWL_EXSTYLE, exStyle);
    }

    /// <summary>
    /// Moves and resizes a window in physical screen pixels without activating it,
    /// avoiding WPF's mixed-DPI Left/Top conversion issues across monitors.
    /// </summary>
    public static void MoveWindowPhysical(IntPtr hwnd, int x, int y, int width, int height, bool show = false)
    {
        if (hwnd == IntPtr.Zero) return;
        uint flags = SWP_NOACTIVATE;
        if (show) flags |= SWP_SHOWWINDOW;
        _ = SetWindowPos(hwnd, HWND_TOPMOST, x, y, Math.Max(1, width), Math.Max(1, height), flags);
    }

    public static void EnsureTopmostNoActivate(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        _ = SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    public static bool IsMouseButtonDown() =>
        (GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0 || (GetAsyncKeyState(VK_RBUTTON) & 0x8000) != 0;

    public static IReadOnlyList<DisplayInfo> GetDisplays()
    {
        var list = new List<DisplayInfo>();
        MonitorEnumProc callback = (IntPtr hMon, IntPtr _, ref RECT _, IntPtr _) =>
        {
            var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            if (GetMonitorInfo(hMon, ref info))
            {
                uint dpiX = 96, dpiY = 96;
                try
                {
                    if (GetDpiForMonitor(hMon, MDT_EFFECTIVE_DPI, out var dx, out var dy) == 0 && dx > 0 && dy > 0)
                    {
                        dpiX = dx;
                        dpiY = dy;
                    }
                }
                catch
                {
                    // Fallback to 96 DPI on systems without shcore.dll
                }

                list.Add(new DisplayInfo(
                    DeviceName: info.szDevice,
                    WorkLeft: info.rcWork.Left,
                    WorkTop: info.rcWork.Top,
                    WorkRight: info.rcWork.Right,
                    WorkBottom: info.rcWork.Bottom,
                    DpiX: dpiX,
                    DpiY: dpiY,
                    IsPrimary: (info.dwFlags & 1) != 0));
            }
            return true;
        };
        _ = EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero);
        return list;
    }

    public static DisplayInfo? SelectDisplay(IReadOnlyList<DisplayInfo> displays, string? deviceName)
    {
        if (!string.IsNullOrEmpty(deviceName))
        {
            var exact = displays.FirstOrDefault(d =>
                string.Equals(d.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase));
            if (exact is not null) return exact;
        }
        return displays.FirstOrDefault(d => d.IsPrimary) ?? displays.FirstOrDefault();
    }
}
