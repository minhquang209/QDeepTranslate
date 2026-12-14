using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace QDeepTranslate.Native;

public readonly record struct PhysicalPoint(int X, int Y);

public readonly record struct MonitorRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
}

public sealed record MonitorDescriptor(
    string DeviceName,
    MonitorRect Bounds,
    MonitorRect WorkArea,
    double DpiScale,
    bool IsPrimary);

public static class MonitorDpiHelper
{
    /// <summary>
    /// Computes physical screen coordinates for a WPF window of size (widthDip, heightDip)
    /// anchored near a physical cursor/target point, flipping and clamping inside monitor workArea.
    /// </summary>
    public static PhysicalPoint ComputeClampedPhysicalPosition(
        PhysicalPoint anchor,
        double widthDip,
        double heightDip,
        double dpiScale,
        MonitorRect workArea,
        int offsetX = 12,
        int offsetY = 16)
    {
        if (dpiScale <= 0) dpiScale = 1.0;
        int wPx = (int)Math.Ceiling(widthDip * dpiScale);
        int hPx = (int)Math.Ceiling(heightDip * dpiScale);
        int offXPx = (int)Math.Round(offsetX * dpiScale);
        int offYPx = (int)Math.Round(offsetY * dpiScale);

        int x = anchor.X + offXPx;
        int y = anchor.Y + offYPx;

        // Flip horizontally if overflowing right edge
        if (x + wPx > workArea.Right)
            x = anchor.X - wPx - offXPx;

        // Flip vertically if overflowing bottom edge
        if (y + hPx > workArea.Bottom)
            y = anchor.Y - hPx - offYPx;

        // Clamp strictly inside work area (supports negative coords on secondary monitors)
        int maxX = Math.Max(workArea.Left, workArea.Right - wPx);
        int maxY = Math.Max(workArea.Top, workArea.Bottom - hPx);

        x = Math.Clamp(x, workArea.Left, maxX);
        y = Math.Clamp(y, workArea.Top, maxY);

        return new PhysicalPoint(x, y);
    }

    public static MonitorDescriptor GetMonitorAtPhysicalPoint(int physicalX, int physicalY)
    {
        var pt = new Win32Api.POINT { X = physicalX, Y = physicalY };
        var hMon = Win32Api.MonitorFromPoint(pt, Win32Api.MONITOR_DEFAULTTONEAREST);

        var mi = new Win32Api.MONITORINFO { cbSize = Marshal.SizeOf<Win32Api.MONITORINFO>() };
        Win32Api.GetMonitorInfo(hMon, ref mi);

        double scale = GetDpiScaleForMonitor(hMon);

        return new MonitorDescriptor(
            DeviceName: "Monitor",
            Bounds: new MonitorRect(mi.rcMonitor.Left, mi.rcMonitor.Top, mi.rcMonitor.Right, mi.rcMonitor.Bottom),
            WorkArea: new MonitorRect(mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right, mi.rcWork.Bottom),
            DpiScale: scale,
            IsPrimary: (mi.dwFlags & 1) != 0);
    }

    public static double GetDpiScaleForMonitor(IntPtr hMonitor)
    {
        try
        {
            if (Win32Api.GetDpiForMonitor(hMonitor, Win32Api.MDT_EFFECTIVE_DPI, out uint dpiX, out _) == 0 && dpiX > 0)
                return dpiX / 96.0;
        }
        catch
        {
            // Fallback on older systems
        }
        return 1.0;
    }

    public static PhysicalPoint GetCursorPhysicalPosition()
    {
        if (Win32Api.GetCursorPos(out var pt))
            return new PhysicalPoint(pt.X, pt.Y);
        return new PhysicalPoint(100, 100);
    }

    public static IReadOnlyList<MonitorDescriptor> EnumerateMonitors()
    {
        var list = new List<MonitorDescriptor>();
        foreach (var screen in Forms.Screen.AllScreens)
        {
            var centerPt = new Win32Api.POINT
            {
                X = screen.Bounds.Left + screen.Bounds.Width / 2,
                Y = screen.Bounds.Top + screen.Bounds.Height / 2
            };
            var hMon = Win32Api.MonitorFromPoint(centerPt, Win32Api.MONITOR_DEFAULTTONEAREST);
            double scale = GetDpiScaleForMonitor(hMon);
            list.Add(new MonitorDescriptor(
                DeviceName: screen.DeviceName,
                Bounds: new MonitorRect(screen.Bounds.Left, screen.Bounds.Top, screen.Bounds.Right, screen.Bounds.Bottom),
                WorkArea: new MonitorRect(screen.WorkingArea.Left, screen.WorkingArea.Top, screen.WorkingArea.Right, screen.WorkingArea.Bottom),
                DpiScale: scale,
                IsPrimary: screen.Primary));
        }
        return list;
    }

    /// <summary>
    /// Positions a WPF window cleanly at a physical screen coordinate using SetWindowPos,
    /// bypassing WPF cross-monitor DIP miscalculations.
    /// </summary>
    public static void PositionWindowAtPhysicalPoint(
        Window window,
        int physicalX,
        int physicalY,
        double estimatedWidthDip,
        double estimatedHeightDip,
        int offsetX = 12,
        int offsetY = 16,
        bool noActivate = true)
    {
        var mon = GetMonitorAtPhysicalPoint(physicalX, physicalY);
        double wDip = window.ActualWidth > 10 ? window.ActualWidth : estimatedWidthDip;
        double hDip = window.ActualHeight > 10 ? window.ActualHeight : estimatedHeightDip;

        var pos = ComputeClampedPhysicalPosition(
            new PhysicalPoint(physicalX, physicalY),
            wDip,
            hDip,
            mon.DpiScale,
            mon.WorkArea,
            offsetX,
            offsetY);

        var hwnd = new WindowInteropHelper(window).EnsureHandle();
        uint flags = Win32Api.SWP_NOSIZE | (noActivate ? Win32Api.SWP_NOACTIVATE : 0);
        Win32Api.SetWindowPos(hwnd, Win32Api.HWND_TOPMOST, pos.X, pos.Y, 0, 0, flags);
    }

    public static void PositionWindowOnPhysicalBounds(Window window, MonitorRect bounds)
    {
        var hwnd = new WindowInteropHelper(window).EnsureHandle();
        Win32Api.SetWindowPos(
            hwnd,
            Win32Api.HWND_TOPMOST,
            bounds.Left,
            bounds.Top,
            bounds.Width,
            bounds.Height,
            Win32Api.SWP_SHOWWINDOW);
    }
}
