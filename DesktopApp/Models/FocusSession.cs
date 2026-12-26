using System.Text.Json.Serialization;

namespace FlowShield.Models;

/// <summary>A completed or abandoned focus sprint.</summary>
public class FocusSession
{
    public DateTime StartedUtc { get; set; }
    public DateTime? EndedUtc { get; set; }
    public int PlannedMinutes { get; set; }
    public ShieldLevel Shield { get; set; } = ShieldLevel.Firm;
    public bool Completed { get; set; }
    public int BlocksEnforced { get; set; }

    /// <summary>Blocked apps the shield closed during the sprint (the firm side of BlocksEnforced).</summary>
    public int AppsClosed { get; set; }

    /// <summary>Nudges the shield sent during the sprint (the soft side of BlocksEnforced).</summary>
    public int NudgesSent { get; set; }

    /// <summary>
    /// Times the Soft notice was answered with Close or Back to work (1.0.10).
    /// A count only: which app is never recorded.
    /// </summary>
    public int TurnedBack { get; set; }

    /// <summary>Momentum when the sprint started, so the summary can show what changed.</summary>
    public double MomentumAtStart { get; set; }

    /// <summary>Optional one-line intention set before the sprint (F13). Empty when skipped.</summary>
    public string Intention { get; set; } = "";

    /// <summary>The one-line "what moved?" answer captured when a sprint ends.</summary>
    public string Journal { get; set; } = "";

    /// <summary>
    /// Basalt was closed for most of this sprint (a crash, a reboot, or
    /// quitting from Task Manager), so it was neither finished nor given up.
    /// Interrupted sprints don't change momentum.
    /// </summary>
    public bool Interrupted { get; set; }

    /// <summary>Ended by the user before its time was up (after the grace period).</summary>
    [JsonIgnore]
    public bool EndedEarly => EndedUtc.HasValue && !Completed && !Interrupted;

    [JsonIgnore]
    public double ActualMinutes =>
        EndedUtc.HasValue ? Math.Round((EndedUtc.Value - StartedUtc).TotalMinutes, 1) : 0;
}
