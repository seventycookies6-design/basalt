namespace FlowShield.Models;

/// <summary>
/// What the shield stopped during one sprint, app by app, for the summary
/// card's "What Basalt stopped this sprint" list (#349, competitor gap 7).
///
/// Held in memory only and cleared when the next sprint starts. Nothing here
/// is saved with the session or sent anywhere: the names are the blocklist's
/// own, and the card is the only place they are shown. A sprint resumed after
/// a restart starts again from an empty list, like TurnedBack.
/// </summary>
public sealed class StoppedApps
{
    /// <summary>Lines shown before the rest fold into "and N more".</summary>
    public const int MaxLines = 5;

    private sealed class Entry
    {
        public string Name = "";
        public int Closed;
        public int Nudged;
        public int NotClosed;
        public int Total => Closed + Nudged + NotClosed;
    }

    // In order of first sighting, so ties keep the order they happened in.
    private readonly List<Entry> _entries = new();

    /// <summary>
    /// Counts one distraction against <paramref name="name"/>: closed when the
    /// shield closed it (or began to), a nudge when it only noticed it.
    /// The same app is one line whatever the capitalisation.
    /// </summary>
    public void Record(string? name, bool closed)
    {
        var trimmed = name?.Trim() ?? "";
        if (trimmed.Length == 0) return;

        var entry = _entries.FirstOrDefault(e =>
            string.Equals(e.Name, trimmed, StringComparison.OrdinalIgnoreCase));
        if (entry is null)
        {
            entry = new Entry { Name = trimmed };
            _entries.Add(entry);
        }

        if (closed) entry.Closed++;
        else entry.Nudged++;
    }

    /// <summary>
    /// Corrects the list when an app the shield moved to close is still
    /// running (overhaul item 5): the sighting was counted as closed when the
    /// close began, and it was not one. Its line says "could not be closed".
    /// Returns whether a closed count was taken back, so the sprint's own
    /// "apps closed" number can follow.
    /// </summary>
    public bool RecordCouldNotClose(string? name)
    {
        var trimmed = name?.Trim() ?? "";
        if (trimmed.Length == 0) return false;

        var entry = _entries.FirstOrDefault(e =>
            string.Equals(e.Name, trimmed, StringComparison.OrdinalIgnoreCase));
        if (entry is null)
        {
            entry = new Entry { Name = trimmed };
            _entries.Add(entry);
        }

        entry.NotClosed++;
        if (entry.Closed == 0) return false;
        entry.Closed--;
        return true;
    }

    public void Clear() => _entries.Clear();

    /// <summary>True when there is something to list.</summary>
    public bool Any => _entries.Count > 0;

    /// <summary>
    /// "What Basalt stopped this sprint" when anything was closed, and
    /// "caught" when the sprint only nudged, so a Soft sprint never claims a
    /// close that didn't happen. Empty when there is nothing to list.
    /// </summary>
    public string Title =>
        !Any ? ""
        : _entries.Any(e => e.Closed > 0) ? "What Basalt stopped this sprint"
        : "What Basalt caught this sprint";

    /// <summary>One app per line, most-stopped first, then "and N more apps".</summary>
    public string Text
    {
        get
        {
            var ordered = _entries
                .Select((e, i) => (e, i))
                .OrderByDescending(x => x.e.Total)
                .ThenBy(x => x.i)
                .Select(x => x.e)
                .ToList();

            var lines = ordered.Take(MaxLines).Select(Line).ToList();
            var rest = ordered.Count - MaxLines;
            if (rest > 0) lines.Add(rest == 1 ? "and 1 more app" : $"and {rest} more apps");
            return string.Join("\n", lines);
        }
    }

    private static string Line(Entry e)
    {
        var parts = new List<string>();
        if (e.Closed > 0) parts.Add(e.Closed == 1 ? "closed once" : $"closed {e.Closed} times");
        if (e.Nudged > 0) parts.Add(e.Nudged == 1 ? "1 nudge" : $"{e.Nudged} nudges");
        if (e.NotClosed > 0) parts.Add("could not be closed");
        return $"{e.Name} · {string.Join(", ", parts)}";
    }
}

/// <summary>What one try at closing a blocked app came to.</summary>
public enum CloseVerdict
{
    /// <summary>Its processes are gone.</summary>
    Closed,

    /// <summary>The close went through but it is still there: look again next sweep, say nothing yet.</summary>
    Wait,

    /// <summary>Still running after the close: say so, once.</summary>
    CouldNotClose,

    /// <summary>Still running, and that has been said already: keep trying without repeating it.</summary>
    KeepTrying,
}

/// <summary>
/// The rule that keeps "closed by the shield" true (overhaul item 5). An app
/// running as administrator refuses the close, the refusal used to be
/// swallowed, and Basalt reported it closed every twelve seconds. Closed now
/// means gone; a refusal is reported once and retried in silence.
/// Kept free of processes so tier 1 can run it.
/// </summary>
public static class CloseAttempt
{
    /// <summary>Tries a close may go through with the app still running before it is called not closed.</summary>
    public const int MaxUnconfirmed = 3;

    /// <param name="denied">Windows refused to end a process that is still running.</param>
    /// <param name="stillRunning">A process of the app is left after the short wait.</param>
    /// <param name="attempts">How many tries in a row, this one included, left it running without a refusal.</param>
    /// <param name="alreadyReported">"Could not close" has been said about this app this sprint.</param>
    public static CloseVerdict Decide(bool denied, bool stillRunning, int attempts, bool alreadyReported)
    {
        if (!stillRunning) return CloseVerdict.Closed;
        if (!denied && attempts < MaxUnconfirmed) return CloseVerdict.Wait;
        return alreadyReported ? CloseVerdict.KeepTrying : CloseVerdict.CouldNotClose;
    }

    /// <summary>
    /// The one message about an app that would not close. It gives the
    /// likely reason and states the limit plainly: Basalt never runs as
    /// administrator, so it cannot end a program that does.
    /// </summary>
    public static string Message(string displayName) =>
        $"Basalt could not close {displayName}. It may be running as administrator, which Basalt never does.";
}
