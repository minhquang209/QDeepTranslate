using System.Runtime.InteropServices;

namespace QDeepTranslate.Native;

/// <summary>
/// Lets Windows (DWM) draw rounded corners, the thin border and the drop shadow of a borderless window.
/// The window itself then stays opaque, so WPF renders it on the GPU instead of the slow software path
/// used by AllowsTransparency="True" windows.
/// </summary>
public static class DwmWindowStyle
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_BORDER_COLOR = 34;
    private const int DWMWCP_ROUND = 2;

    /// <summary>Windows 11 (build 22000+) supports DWM rounded corners and border colours.</summary>
    public static bool IsWindows11 => Environment.OSVersion.Version.Build >= 22000;

    public static void ApplyRoundedCorners(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !IsWindows11) return;
        try
        {
            int preference = DWMWCP_ROUND;
            DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref preference, sizeof(int));
        }
        catch
        {
            // Older Windows: square corners, nothing else changes.
        }
    }

    public static void SetBorderColor(IntPtr hwnd, System.Windows.Media.Color color)
    {
        if (hwnd == IntPtr.Zero || !IsWindows11) return;
        try
        {
            int colorRef = color.R | (color.G << 8) | (color.B << 16); // COLORREF = 0x00BBGGRR
            DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref colorRef, sizeof(int));
        }
        catch
        {
        }
    }
}
