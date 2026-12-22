using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using FlowShield.Services;

namespace FlowShield.Infrastructure;

/// <summary>
/// Asks Windows for a dark or light title bar, so a window's standard chrome
/// matches the app's theme. Harmless on Windows builds that don't support it.
/// </summary>
public static class TitleBar
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>Matches the theme from the moment the window exists. Call it in a dialog's constructor.</summary>
    public static void FollowTheme(Window window) =>
        window.SourceInitialized += (_, _) => Apply(window);

    /// <summary>Matches the theme now; nothing happens before the window exists.</summary>
    public static void Apply(Window window)
    {
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;
            int dark = ThemeService.IsLight ? 0 : 1;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        }
        catch (Exception ex)
        {
            Log.Warn($"title bar theme unavailable: {ex.Message}");
        }
    }
}
