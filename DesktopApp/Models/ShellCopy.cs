using System.Globalization;

namespace FlowShield.Models;

/// <summary>
/// Sentences the shell says that used to be untrue as written (overhaul item
/// 21). Pure, so tier 1 checks each through the model probe.
/// </summary>
public static class ShellCopy
{
    /// <summary>
    /// The tray balloon when the window is closed to the tray. It said "Still
    /// guarding" whether or not anything was being guarded; it claims that
    /// only while a sprint or the sleep window is running.
    /// </summary>
    public static string ClosedToTray(bool sprintRunning, bool sleepWindowOpen) =>
        sprintRunning ? "Your sprint is still running. Double-click the tray icon to reopen Basalt."
        : sleepWindowOpen ? "The sleep window is still open. Double-click the tray icon to reopen Basalt."
        : "Basalt is still running in the tray. Double-click its icon to reopen it.";

    /// <summary>
    /// The trial's one notice, sent in its last 24 hours. It always said
    /// "tomorrow", also at 9 in the morning of a trial ending that afternoon.
    /// </summary>
    public static string TrialEndingTitle(DateTime endsLocal, DateTime nowLocal, CultureInfo? culture = null)
    {
        var at = TimeText.Time(endsLocal, culture);
        return endsLocal.Date <= nowLocal.Date
            ? $"Your free trial ends today at {at}"
            : $"Your free trial ends tomorrow at {at}";
    }

    /// <summary>"45 minutes done. Momentum 196." The score is a whole number everywhere else, so here too.</summary>
    public static string SprintComplete(int plannedMinutes, double momentum) =>
        $"{plannedMinutes} minutes done. Momentum {Math.Round(momentum, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture)}.";

    /// <summary>
    /// Delete everything's extra line on a licensed PC. The dialog said the
    /// seat "is freed for another device first", which is only true online.
    /// </summary>
    public const string DeleteWillTryToFreeSeat =
        "Basalt is licensed on this PC. Basalt will try to free this PC's seat first, which needs the internet, "
        + "and tells you whether it worked.";

    /// <summary>What happened to the seat, said after everything was deleted and before Basalt restarts.</summary>
    public static string SeatAfterDelete(bool seatReleased) => seatReleased
        ? "Everything was deleted. This PC's seat was freed, so another device can use it."
        : "Everything was deleted, but the license server could not be reached, so this PC still holds one of "
          + "your license's seats. If your license runs out of devices, Basalt lists them when you activate "
          + "on another device and lets you release this one.";
}
