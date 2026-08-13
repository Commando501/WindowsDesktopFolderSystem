using System.Runtime.InteropServices;
using System.Windows;

namespace DesktopFolders.App.Services;

public static class DesktopCompanionPositioning
{
    private const uint MonitorDefaultToNearest = 2;
    private const int EffectiveDpi = 0;

    public static Point GetInitialPosition(Size windowSizeDips)
    {
        if (GetCursorPos(out var cursor))
        {
            var monitor = MonitorFromPoint(cursor, MonitorDefaultToNearest);
            var monitorInfo = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref monitorInfo))
            {
                var dpiX = 96u;
                var dpiY = 96u;
                try
                {
                    if (GetDpiForMonitor(monitor, EffectiveDpi, out var measuredX, out var measuredY) == 0)
                    {
                        dpiX = measuredX;
                        dpiY = measuredY;
                    }
                }
                catch (Exception exception) when (
                    exception is DllNotFoundException or EntryPointNotFoundException)
                {
                    // Windows versions without per-monitor DPI reporting use the 96-DPI fallback.
                }

                var work = monitorInfo.WorkArea;
                return CalculateTopRight(
                    new Rect(work.Left, work.Top, work.Right - work.Left, work.Bottom - work.Top),
                    dpiX,
                    dpiY,
                    windowSizeDips);
            }
        }

        var fallback = SystemParameters.WorkArea;
        return new(
            Math.Max(fallback.Left + 24, fallback.Right - windowSizeDips.Width - 36),
            fallback.Top + 36);
    }

    public static Point CalculateTopRight(
        Rect workAreaPixels,
        double dpiX,
        double dpiY,
        Size windowSizeDips)
    {
        if (!double.IsFinite(dpiX) || dpiX <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(dpiX));
        }
        if (!double.IsFinite(dpiY) || dpiY <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(dpiY));
        }
        if (!double.IsFinite(workAreaPixels.Left)
            || !double.IsFinite(workAreaPixels.Top)
            || !double.IsFinite(workAreaPixels.Width)
            || !double.IsFinite(workAreaPixels.Height)
            || workAreaPixels.Width <= 0
            || workAreaPixels.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(workAreaPixels));
        }
        if (!double.IsFinite(windowSizeDips.Width)
            || !double.IsFinite(windowSizeDips.Height)
            || windowSizeDips.Width <= 0
            || windowSizeDips.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(windowSizeDips));
        }

        var scaleX = 96d / dpiX;
        var scaleY = 96d / dpiY;
        var left = workAreaPixels.Left * scaleX;
        var top = workAreaPixels.Top * scaleY;
        var right = workAreaPixels.Right * scaleX;
        return new(
            Math.Max(left + 24, right - windowSizeDips.Width - 36),
            top + 36);
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(NativePoint point, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo monitorInfo);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(
        IntPtr monitor,
        int dpiType,
        out uint dpiX,
        out uint dpiY);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect MonitorArea;
        public NativeRect WorkArea;
        public uint Flags;
    }
}
