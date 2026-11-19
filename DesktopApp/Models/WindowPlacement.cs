namespace FlowShield.Models;

/// <summary>A rectangle in device-independent pixels: a window, or a monitor's work area.</summary>
public readonly record struct ScreenRect(double Left, double Top, double Width, double Height)
{
    public double Right => Left + Width;
    public double Bottom => Top + Height;
}

/// <summary>
/// Where the main window opens (overhaul item 28). It used to open centred at
/// its default size on every launch. The size, position and maximised state
/// are now saved, and this decides what to do with them on the next launch,
/// when the monitors may not be the ones the window was last on: a laptop
/// undocked, a screen unplugged, a resolution changed. Pure, so tier 1 can
/// run it; the window supplies the work areas.
/// </summary>
public static class WindowPlacement
{
    /// <summary>
    /// The rectangle to open at, or null to open as a first launch does
    /// (nothing saved, a saved value that is not a real rectangle, or no
    /// monitor reported).
    ///
    /// The window goes to the work area holding most of it; when it lies on
    /// none (its monitor is gone), to the nearest one. There it is shrunk to
    /// the work area, never below the minimum size, and moved fully inside.
    /// When even the minimum does not fit, the top-left corner wins, so the
    /// title bar can always be reached.
    /// </summary>
    public static ScreenRect? Restore(ScreenRect? saved, IReadOnlyList<ScreenRect> workAreas,
                                      double minWidth, double minHeight)
    {
        if (saved is not { } window || !IsUsable(window)) return null;
        var areas = workAreas.Where(IsUsable).ToList();
        if (areas.Count == 0) return null;

        var home = areas
            .OrderByDescending(area => Overlap(window, area))
            .ThenBy(area => DistanceSquared(window, area))
            .First();
        return Fit(window, home, minWidth, minHeight);
    }

    /// <summary>The same arithmetic as Infrastructure/WindowFit, on plain numbers.</summary>
    public static ScreenRect Fit(ScreenRect window, ScreenRect workArea, double minWidth, double minHeight)
    {
        var width = Math.Max(minWidth, Math.Min(window.Width, workArea.Width));
        var height = Math.Max(minHeight, Math.Min(window.Height, workArea.Height));
        var left = Math.Max(workArea.Left, Math.Min(window.Left, workArea.Right - width));
        var top = Math.Max(workArea.Top, Math.Min(window.Top, workArea.Bottom - height));
        return new ScreenRect(left, top, width, height);
    }

    /// <summary>A rectangle from saved numbers, or null when any is missing.</summary>
    public static ScreenRect? FromSaved(double? left, double? top, double? width, double? height) =>
        left is { } l && top is { } t && width is { } w && height is { } h ? new ScreenRect(l, t, w, h) : null;

    /// <summary>Finite, with a real size: a settings file edited by hand or damaged can hold anything.</summary>
    public static bool IsUsable(ScreenRect rect) =>
        double.IsFinite(rect.Left) && double.IsFinite(rect.Top)
        && double.IsFinite(rect.Width) && double.IsFinite(rect.Height)
        && rect.Width > 0 && rect.Height > 0;

    private static double Overlap(ScreenRect a, ScreenRect b)
    {
        var width = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left);
        var height = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);
        return width > 0 && height > 0 ? width * height : 0;
    }

    private static double DistanceSquared(ScreenRect a, ScreenRect b)
    {
        var dx = (a.Left + a.Width / 2) - (b.Left + b.Width / 2);
        var dy = (a.Top + a.Height / 2) - (b.Top + b.Height / 2);
        return dx * dx + dy * dy;
    }
}
