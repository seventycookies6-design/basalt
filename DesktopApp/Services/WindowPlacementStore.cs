using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using FlowShield.Infrastructure;
using FlowShield.Models;

namespace FlowShield.Services;

/// <summary>
/// Saves and restores the main window's placement across launches, checked
/// against the current monitor work areas so it never opens off-screen or
/// taller than a laptop display (#296, item 28).
/// </summary>
public static class WindowPlacementStore
{
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int cbSize;
        public NativeRect rcMonitor;
        public NativeRect rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfo lpmi);

    private const uint MONITOR_DEFAULTTONEAREST = 2;

    private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, ref NativeRect rect, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc callback, IntPtr data);

    /// <summary>Every monitor's work area, in the window's device-independent pixels.</summary>
    public static List<ScreenRect> WorkAreas(Window window)
    {
        var areas = new List<ScreenRect>();
        var fromDevice = PresentationSource.FromVisual(window)?.CompositionTarget?.TransformFromDevice;
        if (fromDevice is not { } transform) return areas;

        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr monitor, IntPtr _, ref NativeRect _, IntPtr _) =>
        {
            var info = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfo(monitor, ref info))
            {
                var topLeft = transform.Transform(new System.Windows.Point(info.rcWork.Left, info.rcWork.Top));
                var bottomRight = transform.Transform(new System.Windows.Point(info.rcWork.Right, info.rcWork.Bottom));
                areas.Add(new ScreenRect(topLeft.X, topLeft.Y,
                                         bottomRight.X - topLeft.X, bottomRight.Y - topLeft.Y));
            }
            return true;
        }, IntPtr.Zero);
        return areas;
    }

    /// <summary>
    /// Applies saved bounds if they still fit a connected monitor. Returns true
    /// when the window should open maximised.
    /// </summary>
    public static bool Restore(Window window, AppSettings settings)
    {
        try
        {
            var saved = WindowPlacement.FromSaved(
                settings.WindowLeft, settings.WindowTop, settings.WindowWidth, settings.WindowHeight);
            if (WindowPlacement.Restore(saved, WorkAreas(window), window.MinWidth, window.MinHeight) is not { } place)
                return false;

            window.Left = place.Left;
            window.Top = place.Top;
            window.Width = place.Width;
            window.Height = place.Height;
            var maximized = settings.WindowMaximized;
            Log.Info($"window placed where it was: {place.Left:0},{place.Top:0} {place.Width:0}x{place.Height:0}"
                     + (maximized ? ", maximised" : ""));
            return maximized;
        }
        catch (Exception ex)
        {
            Log.Error("could not restore the window's placement", ex);
            return false;
        }
    }

    /// <summary>
    /// Notes the window's size, position and maximised state in settings for
    /// the next launch, preserving un-maximised bounds via RestoreBounds.
    /// </summary>
    public static void Remember(Window window, AppSettings settings, WindowState stateBeforeMinimize)
    {
        try
        {
            if (!window.IsLoaded) return;

            var bounds = window.WindowState == WindowState.Normal
                ? new Rect(window.Left, window.Top, window.ActualWidth, window.ActualHeight)
                : window.RestoreBounds;
            if (bounds.IsEmpty) return;
            var rect = new ScreenRect(bounds.Left, bounds.Top, bounds.Width, bounds.Height);
            if (!WindowPlacement.IsUsable(rect)) return;

            settings.WindowLeft = rect.Left;
            settings.WindowTop = rect.Top;
            settings.WindowWidth = rect.Width;
            settings.WindowHeight = rect.Height;
            settings.WindowMaximized =
                (window.WindowState == WindowState.Minimized ? stateBeforeMinimize : window.WindowState)
                == WindowState.Maximized;
        }
        catch (Exception ex)
        {
            Log.Error("could not note the window's placement", ex);
        }
    }

    /// <summary>
    /// Keeps the whole window, title bar included, inside the work area of the
    /// monitor it currently sits on.
    /// </summary>
    public static void FitToWorkArea(Window window)
    {
        if (window.WindowState != WindowState.Normal) return;

        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        var info = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
        var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return;

        var fromDevice = PresentationSource.FromVisual(window)?.CompositionTarget?.TransformFromDevice;
        if (fromDevice is not { } transform) return;
        var topLeft = transform.Transform(new System.Windows.Point(info.rcWork.Left, info.rcWork.Top));
        var bottomRight = transform.Transform(new System.Windows.Point(info.rcWork.Right, info.rcWork.Bottom));
        var workArea = new Rect(topLeft, bottomRight);

        var current = new Rect(
            window.Left,
            window.Top,
            window.ActualWidth > 0 ? window.ActualWidth : window.Width,
            window.ActualHeight > 0 ? window.ActualHeight : window.Height);
        var fitted = WindowFit.Fit(current, workArea, window.MinWidth, window.MinHeight);
        if (fitted == current) return;

        Log.Info($"window fitted to work area {workArea}: {current} -> {fitted}");
        window.Width = fitted.Width;
        window.Height = fitted.Height;
        window.Left = fitted.Left;
        window.Top = fitted.Top;
    }
}
