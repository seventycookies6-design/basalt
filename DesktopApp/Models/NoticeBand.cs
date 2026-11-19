namespace FlowShield.Models;

/// <summary>What the small on-screen band can say (overhaul item 24).</summary>
public enum NoticeBandKind
{
    /// <summary>A blocked app is about to be closed: the one with a live countdown.</summary>
    AppClosing,

    /// <summary>It has gone.</summary>
    AppClosed,

    /// <summary>Basalt tried and it is still running (an app run as administrator).</summary>
    CouldNotClose,

    SprintComplete,
    BreakOver,
}

/// <summary>
/// One message for the band. <paramref name="Text"/> is what it says first;
/// for <see cref="NoticeBandKind.AppClosing"/> the band rewrites it every
/// second from <paramref name="AppName"/> and <paramref name="Grace"/>.
/// <paramref name="ProcessName"/> is how the band finds the app's screen and
/// notices that the app has already gone.
/// </summary>
public sealed record NoticeBandRequest(
    NoticeBandKind Kind, string Text, string AppName = "", string ProcessName = "", TimeSpan Grace = default);

/// <summary>
/// The band's words. One line each, in the voice DESIGN_SYSTEM.md asks for:
/// the fact, when, and the one useful thing to do about it. Pure, so tier 1
/// can pin every line.
/// </summary>
public static class NoticeBandCopy
{
    /// <summary>
    /// Under "Show notices on screen" in Settings. The last sentence is the
    /// honest limit: a game in exclusive full screen draws over every window,
    /// so the band is not promised there.
    /// </summary>
    public const string SwitchCaption =
        "A small line at the top of the screen before a blocked app is closed, and when a sprint or a break ends. "
        + "Do Not Disturb does not hide it. A game in exclusive full screen draws over every window, so it cannot appear there.";

    /// <summary>"Discord closes in 10 seconds. Save your work."</summary>
    public static string Closing(string displayName, int secondsLeft)
    {
        var seconds = Math.Max(1, secondsLeft);
        return $"{displayName} closes in {seconds} second{(seconds == 1 ? "" : "s")}. Save your work.";
    }

    /// <summary>The countdown has run out and the shield is closing it on its next look.</summary>
    public static string ClosingNow(string displayName) => $"{displayName} is closing.";

    /// <summary>"Discord was closed."</summary>
    public static string Closed(string displayName) => $"{displayName} was closed.";

    /// <summary>The same sentence the toast uses, so the two can't drift apart.</summary>
    public static string CouldNotClose(string displayName) => CloseAttempt.Message(displayName);

    /// <summary>"Sprint complete. 45 minutes focused."</summary>
    /// <param name="minutesFocused">"45 minutes focused", as <see cref="TodayCopy.MinutesFocused"/> writes it.</param>
    public static string SprintComplete(string minutesFocused) =>
        string.IsNullOrWhiteSpace(minutesFocused) ? "Sprint complete." : $"Sprint complete. {minutesFocused.Trim()}.";

    /// <summary>
    /// "Break over. Sprint 2 of 3 is starting." when a cycle carries on by
    /// itself, and "Break over." when nothing starts: the band never says a
    /// sprint is starting unless one is.
    /// </summary>
    /// <param name="startingCycleLabel">"Sprint 2 of 3", or empty when no sprint starts by itself.</param>
    public static string BreakOver(string startingCycleLabel) =>
        string.IsNullOrWhiteSpace(startingCycleLabel)
            ? "Break over."
            : $"Break over. {startingCycleLabel.Trim()} is starting.";
}

/// <summary>Where a close countdown stands.</summary>
public enum NoticeBandCountdown
{
    /// <summary>Time left: "closes in 7 seconds".</summary>
    Counting,

    /// <summary>The time is up and the app is still there: the shield closes it on its next look.</summary>
    Finishing,

    /// <summary>The app has gone, by itself or closed: say so and stop counting.</summary>
    Gone,

    /// <summary>Nothing more to say: the shield came down, or the close never reported back.</summary>
    Over,
}

/// <summary>
/// When the band shows, what it shows and for how long (overhaul item 24).
///
/// The band exists because a Windows notification can be hidden by Do Not
/// Disturb, and then a blocked app vanished ten seconds later with no word.
/// It is shown as well as the notification, has one switch of its own, and
/// never sits over the full-screen Soft notice. Pure, so tier 1 can run it.
/// </summary>
public static class NoticeBandPolicy
{
    /// <summary>The band's width in device-independent pixels; a longer line wraps.</summary>
    public const double Width = 420;

    /// <summary>
    /// How long a countdown waits past zero for the shield to report the
    /// close. The shield looks every couple of seconds, so the close lands
    /// just after the grace period, not on it.
    /// </summary>
    public static readonly TimeSpan FinishingLimit = TimeSpan.FromSeconds(5);

    /// <summary>Off with its switch, and never during the full-screen Soft notice.</summary>
    public static bool ShouldShow(bool switchOn, bool softNoticeUp) => switchOn && !softNoticeUp;

    /// <summary>
    /// The band for a notification, or null when that kind has none. Five
    /// minutes left has none on purpose: it would interrupt the sprint it is
    /// about. Only a sprint that finished in front of you gets one; "finished
    /// while Basalt was closed" is old news by the time it is said.
    /// </summary>
    /// <param name="title">The notification's title; a paused cycle's is <see cref="BreakCopy.PausedTitle"/>.</param>
    /// <param name="sprintJustEnded">The end-of-sprint card is up, so the sprint ended just now.</param>
    /// <param name="minutesFocused">"45 minutes focused", from that card.</param>
    /// <param name="cycleLabel">"Sprint 2 of 3" while a cycle has sprints left, otherwise empty.</param>
    public static NoticeBandRequest? ForNotification(NotificationKind kind, string title, bool sprintJustEnded,
                                                     string minutesFocused, string cycleLabel) => kind switch
    {
        NotificationKind.SprintComplete when sprintJustEnded =>
            new NoticeBandRequest(NoticeBandKind.SprintComplete, NoticeBandCopy.SprintComplete(minutesFocused)),
        // A paused cycle starts nothing by itself, so its band does not say it does.
        NotificationKind.BreakOver =>
            new NoticeBandRequest(NoticeBandKind.BreakOver,
                NoticeBandCopy.BreakOver(title == BreakCopy.PausedTitle ? "" : cycleLabel)),
        _ => null,
    };

    /// <summary>The warning before a close, counting down from <paramref name="grace"/>.</summary>
    public static NoticeBandRequest Closing(string displayName, string processName, TimeSpan grace) =>
        new(NoticeBandKind.AppClosing, NoticeBandCopy.Closing(displayName, SecondsLeft(grace)),
            displayName, processName, grace);

    /// <summary>"Discord was closed."</summary>
    public static NoticeBandRequest Closed(string displayName, string processName) =>
        new(NoticeBandKind.AppClosed, NoticeBandCopy.Closed(displayName), displayName, processName);

    /// <summary>The could-not-close sentence.</summary>
    public static NoticeBandRequest CouldNotClose(string displayName, string processName) =>
        new(NoticeBandKind.CouldNotClose, NoticeBandCopy.CouldNotClose(displayName), displayName, processName);

    /// <summary>
    /// How long a message stays before it goes away by itself. The countdown
    /// is not timed here: it lasts as long as the close does.
    /// </summary>
    public static TimeSpan Stay(NoticeBandKind kind) => kind switch
    {
        NoticeBandKind.AppClosed => TimeSpan.FromSeconds(4),
        NoticeBandKind.CouldNotClose => TimeSpan.FromSeconds(10),   // two sentences to read
        _ => TimeSpan.FromSeconds(6),
    };

    /// <summary>Whole seconds left, rounded up and never below one: "0 seconds" is not a warning.</summary>
    public static int SecondsLeft(TimeSpan left) =>
        Math.Max(1, (int)Math.Ceiling(left.TotalSeconds));

    /// <summary>
    /// Where a countdown stands. It never outlives the close: an app that has
    /// gone ends it at once, and so does the shield coming down (the sprint
    /// ended, so nothing will be closed).
    /// </summary>
    /// <param name="left">Time until the grace period ends; negative once it has.</param>
    public static NoticeBandCountdown Countdown(TimeSpan left, bool appRunning, bool enforcing)
    {
        if (!enforcing) return NoticeBandCountdown.Over;
        if (!appRunning) return NoticeBandCountdown.Gone;
        if (left > TimeSpan.Zero) return NoticeBandCountdown.Counting;
        return left > -FinishingLimit ? NoticeBandCountdown.Finishing : NoticeBandCountdown.Over;
    }

    /// <summary>
    /// One band at a time: a newer message replaces the one on screen. The
    /// one exception is a running countdown, which another app's "was closed"
    /// does not take away: the seconds you still have matter more than a
    /// close that has already happened.
    /// </summary>
    /// <param name="shown">What is on screen, or null when the band is down.</param>
    public static bool Replaces(NoticeBandRequest? shown, NoticeBandRequest incoming)
    {
        if (shown is null) return true;
        var countingDown = shown.Kind == NoticeBandKind.AppClosing;
        var otherAppsNews = incoming.Kind == NoticeBandKind.AppClosed
            && !string.Equals(shown.AppName, incoming.AppName, StringComparison.OrdinalIgnoreCase);
        return !(countingDown && otherAppsNews);
    }

    /// <summary>
    /// Whether a message appears on the screen the last one was on. The
    /// follow-up to a warning stays where the warning was, because the app's
    /// window, which is how its screen is found, has gone by then.
    /// </summary>
    public static bool KeepsScreen(NoticeBandRequest? shown, NoticeBandRequest incoming) =>
        shown is not null && incoming.AppName.Length > 0
        && incoming.Kind != NoticeBandKind.AppClosing
        && string.Equals(shown.AppName, incoming.AppName, StringComparison.OrdinalIgnoreCase);

    /// <summary>Sprint and break messages are not about any app's window: they go to the primary screen.</summary>
    public static bool UsesPrimaryScreen(NoticeBandKind kind) =>
        kind is NoticeBandKind.SprintComplete or NoticeBandKind.BreakOver;
}
