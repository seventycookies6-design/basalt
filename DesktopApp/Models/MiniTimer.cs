namespace FlowShield.Models;

/// <summary>
/// Whether the mini timer is on screen, and why (overhaul item 23). A small
/// value moved along by what happens: a sprint or break starting and ending,
/// the main window going out of the way and coming back, someone asking for
/// it, and its own close button. Pure, so tier 1 can walk every path.
///
/// The rules, in one place:
/// <list type="bullet">
/// <item>It is only ever open while a sprint or a break runs, and closes by itself when neither does.</item>
/// <item>Asked for (Today's button, the tray), it opens and stays until the sprint and its break are over.</item>
/// <item>With its switch on, it opens by itself when the main window is minimised or hidden, and goes
/// again when the main window comes back: one countdown on screen is enough.</item>
/// <item>Its close button hides it for the rest of that sprint: it does not come back by itself until
/// the next sprint starts. Asking for it still opens it.</item>
/// </list>
/// </summary>
/// <param name="Open">The mini timer is on screen.</param>
/// <param name="ByItself">It opened because the main window went out of the way, not because it was asked for.</param>
/// <param name="Dismissed">Its close button was pressed during this sprint.</param>
/// <param name="SprintRunning">A sprint was running when this was last looked at, so a new one can be told apart.</param>
public readonly record struct MiniTimerState(bool Open, bool ByItself, bool Dismissed, bool SprintRunning)
{
    /// <summary>Nothing running, nothing shown.</summary>
    public static MiniTimerState Closed => default;

    /// <summary>
    /// The one question every change asks again: a sprint or break started or
    /// ended, the main window moved out of the way or came back, or the
    /// switch was flipped.
    /// </summary>
    /// <param name="sprintRunning">A sprint is running.</param>
    /// <param name="onBreak">A break is running.</param>
    /// <param name="mainWindowAway">The main window is minimised or hidden to the tray.</param>
    /// <param name="switchOn">"Show the mini timer when Basalt is out of the way" is on.</param>
    public MiniTimerState Refresh(bool sprintRunning, bool onBreak, bool mainWindowAway, bool switchOn)
    {
        if (!sprintRunning && !onBreak) return Closed;

        // A new sprint is a new start: the close button only spoke for the last one.
        var dismissed = Dismissed && !(sprintRunning && !SprintRunning);
        var next = this with { Dismissed = dismissed, SprintRunning = sprintRunning };

        if (next.Open && !next.ByItself) return next;                       // asked for: it stays
        var byItself = switchOn && mainWindowAway && !dismissed;
        return next with { Open = byItself, ByItself = byItself };
    }

    /// <summary>Today's "Mini timer" button or the tray's item. Nothing to show when nothing is running.</summary>
    public MiniTimerState Ask(bool sprintRunning, bool onBreak) =>
        sprintRunning || onBreak
            ? this with { Open = true, ByItself = false, SprintRunning = sprintRunning }
            : Closed;

    /// <summary>Its close button: hidden for the rest of this sprint.</summary>
    public MiniTimerState Dismiss() => this with { Open = false, ByItself = false, Dismissed = true };
}

/// <summary>The mini timer's few words. It names the shield or the break; the countdown is Today's own text.</summary>
public static class MiniTimerCopy
{
    /// <summary>Today's button and the tray's item.</summary>
    public const string OpenLabel = "Mini timer";

    /// <summary>Under the switch in Settings &gt; App.</summary>
    public const string SwitchLabel = "Show the mini timer when Basalt is out of the way";

    public const string SwitchCaption =
        "A small countdown that stays on top while a sprint or a break runs and Basalt is minimized or in the tray. "
        + "Its close button hides it until the next sprint.";

    /// <summary>The mark's button and a double-click.</summary>
    public const string OpenBasalt = "Open Basalt";

    /// <summary>The close button. It hides the timer; it has no way to end the sprint.</summary>
    public const string Hide = "Hide the mini timer for this sprint";

    /// <summary>"Firm" during a sprint, "Break" during a break: during one the sprint's shield is down.</summary>
    public static string Title(bool onBreak, ShieldLevel shield) => onBreak ? "Break" : shield.ToString();

    /// <summary>The plan for this sprint, on one line; a break shows none.</summary>
    public static string PlanLine(bool onBreak, string? plan) =>
        onBreak || string.IsNullOrWhiteSpace(plan) ? "" : plan.Trim();

    /// <summary>What a screen reader says for the countdown: the figures alone do not say of what.</summary>
    public static string CountdownName(bool onBreak, TimeSpan remaining) =>
        onBreak ? NotificationPolicy.BreakLabel(remaining) : SoftOverlayCopy.TimeLeft(remaining);
}

/// <summary>
/// Where the mini timer opens (overhaul item 23). It remembers where it was
/// dragged to, and that position is checked against today's screens every
/// time it opens, so it can never open off screen: a laptop undocked, a
/// screen unplugged, a resolution changed. The arithmetic is
/// <see cref="WindowPlacement"/>'s, at a fixed size. Pure; the window
/// supplies the rectangles, all in the same units.
/// </summary>
public static class MiniTimerPlacement
{
    /// <summary>The card's size in device-independent pixels.</summary>
    public const double Width = 230;
    public const double Height = 76;

    /// <summary>How far from the corner of the screen it first opens, in the window's own units.</summary>
    public const double CornerGap = 24;

    /// <summary>
    /// The top-left corner to open at, or null when no screen was reported.
    /// A saved position that is still on a screen is used, pulled fully
    /// inside; one that is on no screen any more goes to the nearest. With
    /// nothing saved it opens in the bottom-right corner of the primary
    /// screen's work area, clear of the taskbar.
    /// </summary>
    /// <param name="savedLeft">Where it was left, or null if it was never moved.</param>
    /// <param name="size">The window's size now, in the same units as the work areas.</param>
    /// <param name="primary">The primary screen's work area.</param>
    /// <param name="workAreas">Every screen's work area.</param>
    public static ScreenRect? Place(double? savedLeft, double? savedTop, ScreenRect size,
                                    ScreenRect primary, IReadOnlyList<ScreenRect> workAreas, double gap = CornerGap)
    {
        if (!WindowPlacement.IsUsable(size)) return null;
        var areas = workAreas.Where(WindowPlacement.IsUsable).ToList();
        if (WindowPlacement.IsUsable(primary) && !areas.Contains(primary)) areas.Insert(0, primary);
        if (areas.Count == 0) return null;

        var saved = WindowPlacement.FromSaved(savedLeft, savedTop, size.Width, size.Height);
        if (saved is { } rect && WindowPlacement.IsUsable(rect))
        {
            var placed = WindowPlacement.Restore(rect, areas, size.Width, size.Height);
            if (placed is not null) return placed;
        }

        var home = WindowPlacement.IsUsable(primary) ? primary : areas[0];
        var corner = new ScreenRect(home.Right - size.Width - gap, home.Bottom - size.Height - gap,
                                    size.Width, size.Height);
        return WindowPlacement.Fit(corner, home, size.Width, size.Height);
    }
}
