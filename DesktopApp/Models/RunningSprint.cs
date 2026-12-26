using System.Text.Json.Serialization;

namespace FlowShield.Models;

/// <summary>
/// The sprint that is running right now, saved the moment it starts.
///
/// A sprint used to live only in memory, so a crash, a reboot or ending
/// Basalt from Task Manager quietly ended it, which made even a Sealed
/// sprint trivially escapable. On the next launch this is read back and the
/// sprint resumes with its shield (and a Sealed blocklist lock) intact.
/// </summary>
public class RunningSprint
{
    public DateTime StartedUtc { get; set; }
    public int PlannedMinutes { get; set; }
    public ShieldLevel Shield { get; set; } = ShieldLevel.Firm;

    /// <summary>Momentum when the sprint started, restored if the sprint resumes (F12).</summary>
    public double MomentumAtStart { get; set; }

    /// <summary>The sprint's intention, kept so a resumed sprint can still show it (F13).</summary>
    public string Intention { get; set; } = "";

    /// <summary>
    /// The blocklist profile this sprint is enforcing (F9). Empty in settings
    /// files written before profiles existed, and empty is safe: resolution
    /// falls back to the stored active profile.
    ///
    /// Recorded per sprint so the templates F6 will add can pick a profile
    /// without changing what a running sprint is enforcing.
    /// </summary>
    public string ActiveProfileId { get; set; } = "";

    /// <summary>The cycle this sprint belongs to, so "Sprint 2 of 3" survives a restart (F5).</summary>
    public int CycleSprintsPlanned { get; set; }

    /// <summary>Sprints of that cycle already finished when this one started (F5).</summary>
    public int CycleSprintsDone { get; set; }

    /// <summary>
    /// The break length of the template this cycle was started from (F6), or
    /// null for a hand-started sprint, which uses the global break settings.
    /// Saved with the sprint so a restart mid-cycle keeps the template's breaks.
    /// </summary>
    public int? TemplateBreakMinutes { get; set; }

    /// <summary>Last time Basalt confirmed it was still running this sprint.</summary>
    public DateTime LastSeenUtc { get; set; }

    /// <summary>
    /// Minutes Basalt has actually been running this sprint, accumulated
    /// across restarts.
    ///
    /// Kept as a running total rather than inferred from
    /// <see cref="LastSeenUtc"/> minus <see cref="StartedUtc"/>, because
    /// resuming refreshes LastSeenUtc — so that subtraction counted every
    /// minute Basalt was *closed* before the resume as watched, and
    /// reopening the app for a second near the end turned any abandoned sprint
    /// into a completed one.
    ///
    /// Null in settings files written before this existed; <see cref="Decide"/>
    /// falls back to the old estimate for those.
    /// </summary>
    public double? WatchedMinutes { get; set; }

    [JsonIgnore]
    public DateTime EndsUtc => StartedUtc.AddMinutes(PlannedMinutes);

    /// <summary>
    /// Records another stretch of Basalt watching this sprint, and moves
    /// <see cref="LastSeenUtc"/> up to <paramref name="nowUtc"/>.
    ///
    /// The stretch is capped: if the heartbeat did not fire for an hour the
    /// machine was suspended, not watching, and the uncapped gap would credit
    /// the sprint with time nothing was enforced for.
    /// </summary>
    public void NoteStillWatching(DateTime nowUtc, TimeSpan cap)
    {
        var stretch = nowUtc - LastSeenUtc;
        if (stretch > TimeSpan.Zero)
            WatchedMinutes = (WatchedMinutes ?? 0) + Min(stretch, cap).TotalMinutes;
        LastSeenUtc = nowUtc;
    }

    /// <summary>
    /// Minutes Basalt has watched this sprint, as every judgement of it
    /// should read them. Falls back to the old LastSeenUtc estimate for a
    /// sprint saved before <see cref="WatchedMinutes"/> existed, and is clamped
    /// to 0..PlannedMinutes so a hand-edited or damaged file can't produce a
    /// sprint that ended before it started or watched longer than it ran.
    /// </summary>
    [JsonIgnore]
    public double WatchedSoFar => Math.Clamp(
        WatchedMinutes ?? (Min(LastSeenUtc, EndsUtc) - StartedUtc).TotalMinutes,
        0, Math.Max(PlannedMinutes, 0));

    /// <summary>What to do with this sprint when Basalt starts again.</summary>
    public SprintResume Decide(DateTime nowUtc)
    {
        if (PlannedMinutes <= 0) return SprintResume.Discard;
        if (nowUtc < EndsUtc) return SprintResume.Resume;

        // The time ran out while Basalt was closed. It counts as finished
        // only if Basalt was watching for at least half of it; otherwise
        // nothing was actually enforced, so it's recorded as interrupted.
        var watched = WatchedSoFar;
        return watched >= PlannedMinutes * CompletedIfWatchedFraction
            ? SprintResume.RecordCompleted
            : SprintResume.RecordInterrupted;
    }

    /// <summary>Share of a sprint Basalt must have been running for it to count as finished.</summary>
    public const double CompletedIfWatchedFraction = 0.5;

    /// <summary>
    /// When a sprint that has just ended is recorded as ending, which is all
    /// <see cref="FocusSession.ActualMinutes"/> — the summary card, the minutes
    /// goal, History, the heatmap and the journal export — measures.
    ///
    /// An interrupted sprint ends where Basalt stopped watching it (#203).
    /// Any other end is now, but never after the planned end: a
    /// DispatcherTimer doesn't tick while the PC sleeps, so the tick that
    /// finishes a sprint can come hours late, and the nap would count as focus
    /// (#300). The cap doesn't ask whether the sprint finished, because an End
    /// click can still be handled after waking before that first tick (the
    /// tick runs at Normal priority since #319, but input already queued can
    /// come first): it ends the sprint early with now hours past the planned
    /// end too. The caller still records that as ended early, momentum
    /// and all; only the minutes are capped. A real early end is before the
    /// planned end, so now is already right. Sessions saved before #300 keep
    /// the end they were saved with.
    /// </summary>
    public static DateTime RecordedEnd(DateTime startedUtc, DateTime plannedEndUtc,
                                       double watchedMinutes, DateTime nowUtc,
                                       bool completed, bool interrupted)
    {
        if (interrupted) return startedUtc + TimeSpan.FromMinutes(watchedMinutes);
        return nowUtc > plannedEndUtc ? plannedEndUtc : nowUtc;
    }

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;
}

public enum SprintResume
{
    /// <summary>Time is left: carry on with the same shield and lock.</summary>
    Resume,
    /// <summary>Ended while closed, but Basalt ran for most of it.</summary>
    RecordCompleted,
    /// <summary>Ended while closed, and Basalt wasn't running for most of it.</summary>
    RecordInterrupted,
    /// <summary>Unreadable record; drop it.</summary>
    Discard,
}
