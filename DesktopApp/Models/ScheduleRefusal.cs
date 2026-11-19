using System.Globalization;

namespace FlowShield.Models;

/// <summary>Why a schedule's moment could not be acted on.</summary>
public enum ScheduleRefusalReason
{
    None,
    /// <summary>The trial has ended, the terms are not accepted, or first run is up: nothing can start at all.</summary>
    Gated,
    SprintRunning,
    OnBreak,
    /// <summary>The open-apps question is up for a Start pressed by hand.</summary>
    OpenAppsQuestion,
}

/// <summary>What to do, on a scheduler tick, with a start that was refused earlier.</summary>
public enum DeferredStartStep { Wait, Offer, Drop }

/// <summary>
/// A scheduled start that meets a running sprint, a break or the open-apps
/// question is refused. That used to leave one log line and nothing else, so
/// a planned sprint could vanish without a word. These are the rules for
/// saying so and for offering the start once the way is clear. Pure, so
/// tier 1 can run them.
/// </summary>
public static class ScheduleRefusal
{
    /// <summary>A gate outranks the rest: behind one, nothing could have started anyway.</summary>
    public static ScheduleRefusalReason Why(bool gated, bool sprintRunning, bool onBreak, bool openAppsQuestion) =>
        gated ? ScheduleRefusalReason.Gated
        : sprintRunning ? ScheduleRefusalReason.SprintRunning
        : onBreak ? ScheduleRefusalReason.OnBreak
        : openAppsQuestion ? ScheduleRefusalReason.OpenAppsQuestion
        : ScheduleRefusalReason.None;

    /// <summary>
    /// Whether the refusal is reported and the start kept to offer later.
    /// Only a start, never a heads-up (its start will speak for itself) and
    /// never behind a gate. And not when this start's heads-up card was shown:
    /// the person was asked and then started a sprint, with Start now or by
    /// hand, so the start that arrives minutes later has nothing to tell them.
    /// </summary>
    public static bool IsReported(ScheduleActionKind kind, ScheduleRefusalReason reason, bool cardWasShown) =>
        kind == ScheduleActionKind.Start
        && !cardWasShown
        && reason is ScheduleRefusalReason.SprintRunning
                  or ScheduleRefusalReason.OnBreak
                  or ScheduleRefusalReason.OpenAppsQuestion;

    public const string Title = "A scheduled sprint did not start";

    /// <summary>
    /// "Homework evening did not start at 5:00 PM because a sprint was already
    /// running." The time is written as the PC writes times.
    /// </summary>
    public static string Sentence(string templateName, DateTime startLocal, ScheduleRefusalReason reason,
                                  CultureInfo? culture = null)
    {
        var at = startLocal.ToString("t", culture ?? CultureInfo.CurrentCulture);
        var because = reason switch
        {
            ScheduleRefusalReason.OnBreak => "a break was running",
            ScheduleRefusalReason.OpenAppsQuestion => "Basalt was waiting for your answer about open apps",
            _ => "a sprint was already running",
        };
        return $"{templateName} did not start at {at} because {because}.";
    }

    /// <summary>
    /// The refused start is offered, as a missed start is, once nothing is in
    /// the way. It is dropped when its schedule is gone, off or skipped for
    /// that day, or when the late window has passed: the same clock that ends
    /// any missed start's offer (<see cref="SchedulePlanner.CardHasExpired"/>).
    /// </summary>
    public static DeferredStartStep Next(bool stillWanted, bool busy, DateTime startUtc, DateTime nowUtc)
    {
        if (!stillWanted || SchedulePlanner.CardHasExpired(startUtc, nowUtc)) return DeferredStartStep.Drop;
        return busy ? DeferredStartStep.Wait : DeferredStartStep.Offer;
    }
}
