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
    /// <summary>Accepts 22:00, 2200, 10pm, 10:30 PM — people type times many ways.</summary>
    public static bool TryParse(string? input, out TimeSpan value)
    {
        value = default;
        var s = (input ?? "").Trim();
        if (s.Length == 0) return false;

        string[] formats = { @"h\:mm", @"hh\:mm", @"H\:mm", @"HH\:mm", "hhmm", "HHmm" };
        if (TimeSpan.TryParseExact(s, formats, CultureInfo.InvariantCulture, out value))
            return value < TimeSpan.FromDays(1);

        if (DateTime.TryParse(s, CultureInfo.CurrentCulture, DateTimeStyles.NoCurrentDateDefault, out var dt))
        {
            value = dt.TimeOfDay;
            return true;
        }
        if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.NoCurrentDateDefault, out dt))
        {
            value = dt.TimeOfDay;
            return true;
        }
        return false;
    }

    /// <summary>"22:00": the form the editor's boxes hold and its caption asks for.</summary>
    public static string Format(TimeSpan t) =>
        string.Create(CultureInfo.InvariantCulture, $"{(int)t.TotalHours:00}:{t.Minutes:00}");

    /// <summary>
    /// Why these two typed times cannot be saved, or null when they can. The
    /// same sentences whether Save window or Done found the problem.
    /// </summary>
    public static string? Problem(string? startText, string? endText, out TimeSpan start, out TimeSpan end)
    {
        end = default;
        if (!TryParse(startText, out start))
            return $"\"{(startText ?? "").Trim()}\" isn't a valid time. Use HH:mm, e.g. 22:00.";
        if (!TryParse(endText, out end))
            return $"\"{(endText ?? "").Trim()}\" isn't a valid time. Use HH:mm, e.g. 06:00.";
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
    public static SleepWindowEditResult OnDone(string? startText, string? endText, TimeSpan savedStart, TimeSpan savedEnd)
    {
        if (Problem(startText, endText, out var start, out var end) is not null)
        {
            return new SleepWindowEditResult(SleepWindowEditOutcome.Revert, savedStart, savedEnd,
                $"Those times weren't saved. The sleep window is still {Format(savedStart)} to {Format(savedEnd)}.");
        }
        if (start == savedStart && end == savedEnd)
            return new SleepWindowEditResult(SleepWindowEditOutcome.Unchanged, savedStart, savedEnd, "");

        return new SleepWindowEditResult(SleepWindowEditOutcome.Save, start, end,
            $"Sleep window saved: {Format(start)} to {Format(end)}.");
    }
}
