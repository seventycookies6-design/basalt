namespace FlowShield.Models;

/// <summary>
/// How far into a sprint Basalt is, measured so that changing the PC's clock
/// changes nothing (overhaul item 8).
///
/// Elapsed time used to be "the PC's clock now, minus the clock when the
/// sprint started". Setting the clock back an hour made that negative, which
/// read as "inside the two-minute grace period" and re-opened the free Cancel
/// on any sprint, Sealed included. Setting it forward past the sprint's end
/// finished the sprint on the next tick, with full credit once half of it had
/// been watched.
///
/// So a running sprint is timed on a monotonic count: one that only goes
/// forward, at one second per second, whatever the clock in the corner is set
/// to. The view model passes <c>Environment.TickCount64</c>. That count was
/// chosen over <c>Stopwatch</c> because Windows documents it (GetTickCount64)
/// as including the time the PC spends asleep or hibernating, and a sprint's
/// time does run out while the lid is shut (#203): the first tick after waking
/// must see the whole nap. Stopwatch runs on the performance counter, which
/// makes no such promise.
///
/// The count means nothing outside the process that read it (it restarts with
/// Windows), so it is anchored: read once when the sprint starts, or when it
/// is picked up again after Basalt restarts, and only differences from that
/// anchor are used. At a restart the PC's clock is all there is to say how
/// long Basalt was closed, so it is used there once, bounded on both sides:
/// never less than the time Basalt already watched (a clock set back before a
/// restart must not re-open Cancel), never more than the sprint's length. What
/// a restarted sprint can be credited with is still decided by the watched
/// time and its capped heartbeat (<see cref="RunningSprint.Decide"/>).
///
/// The PC's clock is otherwise used only to show times: <see cref="DisplayEndUtc"/>.
/// Pure: every method takes the monotonic count and the clock as arguments.
/// </summary>
public sealed class SprintClock
{
    /// <summary>
    /// How far the PC's clock may sit from the sprint's own before the shown
    /// end time follows it. Small corrections (time sync) stay inside this, so
    /// "until 10:19 PM" does not flicker around a minute boundary.
    /// </summary>
    public static readonly TimeSpan ClockStepTolerance = TimeSpan.FromSeconds(5);

    private readonly long _anchorMs;
    private readonly TimeSpan _elapsedAtAnchor;

    private SprintClock(DateTime startedUtc, TimeSpan length, long anchorMs, TimeSpan elapsedAtAnchor)
    {
        StartedUtc = startedUtc;
        Length = length < TimeSpan.Zero ? TimeSpan.Zero : length;
        _anchorMs = anchorMs;
        _elapsedAtAnchor = elapsedAtAnchor;
    }

    /// <summary>When the sprint started, by the PC's clock at that moment. Shown, and saved for a restart.</summary>
    public DateTime StartedUtc { get; }

    /// <summary>How long the sprint runs.</summary>
    public TimeSpan Length { get; }

    /// <summary>The sprint's end on its own timeline: <see cref="StartedUtc"/> plus <see cref="Length"/>.</summary>
    public DateTime EndsUtc => StartedUtc + Length;

    /// <summary>A sprint starting now.</summary>
    public static SprintClock Started(DateTime startedUtc, TimeSpan length, long monotonicMs) =>
        new(startedUtc, length, monotonicMs, TimeSpan.Zero);

    /// <summary>
    /// A sprint picked up after Basalt restarted. The monotonic count from
    /// before the restart is gone, so the PC's clock says how far in the
    /// sprint is, within two bounds: at least <paramref name="watched"/> (time
    /// Basalt itself counted, so a clock set back cannot rewind the sprint),
    /// at most the sprint's length.
    /// </summary>
    public static SprintClock Resumed(DateTime startedUtc, TimeSpan length, TimeSpan watched,
                                      DateTime wallNowUtc, long monotonicMs)
    {
        var clock = new SprintClock(startedUtc, length, monotonicMs, TimeSpan.Zero);
        var byWallClock = wallNowUtc - startedUtc;
        var elapsed = byWallClock > watched ? byWallClock : watched;
        if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
        if (elapsed > clock.Length) elapsed = clock.Length;
        return new SprintClock(startedUtc, length, monotonicMs, elapsed);
    }

    /// <summary>Time into the sprint. Never negative, and never moved by the PC's clock.</summary>
    public TimeSpan Elapsed(long monotonicMs)
    {
        var sinceAnchor = monotonicMs - _anchorMs;
        return _elapsedAtAnchor + TimeSpan.FromMilliseconds(sinceAnchor > 0 ? sinceAnchor : 0);
    }

    /// <summary>Time left. Zero or less once the sprint's time is up.</summary>
    public TimeSpan Remaining(long monotonicMs) => Length - Elapsed(monotonicMs);

    public bool IsOver(long monotonicMs) => Remaining(monotonicMs) <= TimeSpan.Zero;

    /// <summary>
    /// "Now" on the sprint's own timeline: the start plus the time elapsed.
    /// This is the instant every rule about the sprint is asked about (the
    /// heartbeat, the half-watched rule, when it is recorded as ending). It
    /// equals the PC's clock unless that clock has been changed since the
    /// sprint started or resumed.
    /// </summary>
    public DateTime Now(long monotonicMs) => StartedUtc + Elapsed(monotonicMs);

    /// <summary>How far the PC's clock has moved against the sprint's since the anchor.</summary>
    public TimeSpan ClockMovedBy(long monotonicMs, DateTime wallNowUtc) => wallNowUtc - Now(monotonicMs);

    /// <summary>
    /// The end time to show ("until 10:19 PM"), by the PC's clock as it now
    /// reads: when the clock has been changed, the sprint still ends when its
    /// time is up, and the time shown for that moves with the clock.
    /// </summary>
    public DateTime DisplayEndUtc(long monotonicMs, DateTime wallNowUtc)
    {
        var moved = ClockMovedBy(monotonicMs, wallNowUtc);
        return moved.Duration() <= ClockStepTolerance ? EndsUtc : EndsUtc + moved;
    }
}
