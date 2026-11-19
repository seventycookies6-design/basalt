using System.Globalization;

namespace FlowShield.Models;

/// <summary>What Done did with the times typed into the sleep window's editor.</summary>
public enum SleepWindowEditOutcome
{
    /// <summary>The typed times are the saved ones.</summary>
    Unchanged,
    /// <summary>Both times were valid and differ from the saved window: save them.</summary>
    Save,
    /// <summary>A time could not be read, or start equals end: keep the saved window.</summary>
    Revert,
}

/// <summary>The decision, the window to keep or save, and the sentence that says which happened.</summary>
public sealed record SleepWindowEditResult(SleepWindowEditOutcome Outcome, TimeSpan Start, TimeSpan End, string Message);

/// <summary>
/// The sleep window editor's rules, kept out of the view model so tier 1 can
/// run them: how a typed time is read, why a pair of times is refused, and
/// what closing the editor does with edits that were never saved. Before
/// this, Done only hid the editor: typed times stayed in the boxes, and the
/// status line described them as though they were in force.
/// </summary>
public static class SleepWindowEdit
{
    /// <summary>
    /// Accepts the PC's own format and 24-hour 22:00, plus 2200 and 10pm:
    /// people type times many ways. The rule is <see cref="TimeText.TryParseTime"/>.
    /// </summary>
    public static bool TryParse(string? input, out TimeSpan value, CultureInfo? culture = null) =>
        TimeText.TryParseTime(input, out value, culture);

    /// <summary>"22:00", always 24-hour: for the log, never for the screen.</summary>
    public static string Format(TimeSpan t) =>
        string.Create(CultureInfo.InvariantCulture, $"{(int)t.TotalHours:00}:{t.Minutes:00}");

    /// <summary>"22:00" or "10:00 PM": what the editor's boxes hold, as the PC writes a time.</summary>
    public static string Shown(TimeSpan t, CultureInfo? culture = null) => TimeText.Typed(t, culture);

    /// <summary>The caption under the boxes: "Type a time such as 10:00 PM."</summary>
    public static string Hint(CultureInfo? culture = null) => TimeText.Hint(new TimeSpan(22, 0, 0), culture);

    /// <summary>
    /// Why these two typed times cannot be saved, or null when they can. The
    /// same sentences whether Save window or Done found the problem.
    /// </summary>
    public static string? Problem(string? startText, string? endText, out TimeSpan start, out TimeSpan end,
                                  CultureInfo? culture = null)
    {
        end = default;
        if (!TryParse(startText, out start, culture))
            return TimeText.NotATime(startText, new TimeSpan(22, 0, 0), culture);
        if (!TryParse(endText, out end, culture))
            return TimeText.NotATime(endText, new TimeSpan(6, 0, 0), culture);
        if (start == end)
            return "Start and end can't be the same time. That window would never open.";
        return null;
    }

    /// <summary>
    /// What Done does. Valid times that differ from the saved window are
    /// saved; times that cannot be saved are dropped and the saved window
    /// stays. Either way the message says which, so nobody leaves the editor
    /// believing in a window that is not the one in force.
    /// </summary>
    public static SleepWindowEditResult OnDone(string? startText, string? endText, TimeSpan savedStart, TimeSpan savedEnd,
                                               CultureInfo? culture = null)
    {
        if (Problem(startText, endText, out var start, out var end, culture) is not null)
        {
            return new SleepWindowEditResult(SleepWindowEditOutcome.Revert, savedStart, savedEnd,
                $"Those times weren't saved. The sleep window is still {Shown(savedStart, culture)} to {Shown(savedEnd, culture)}.");
        }
        if (start == savedStart && end == savedEnd)
            return new SleepWindowEditResult(SleepWindowEditOutcome.Unchanged, savedStart, savedEnd, "");

        return new SleepWindowEditResult(SleepWindowEditOutcome.Save, start, end,
            $"Sleep window saved: {Shown(start, culture)} to {Shown(end, culture)}.");
    }
}
