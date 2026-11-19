using System.Text.Json.Nodes;
using FlowShield.Models;

namespace FlowShield.ModelProbe;

/// <summary>
/// The sprint area's probe commands (the overhaul's sprint items): cycle
/// decisions, the note kept when a card closes, and the paused cycle's words.
/// Found by name from <c>Commands.RunAreaCommand</c>.
/// </summary>
internal static partial class Commands
{
    private static JsonNode? SprintAreaCommands(string cmd, JsonObject request) => cmd switch
    {
        // {"planned", "done"} -> does Start ask about open blocked apps?
        "cycle-open-apps" => new JsonObject
        {
            ["asks"] = CycleOf(request).AsksAboutOpenApps,
        },
        // {"planned", "done", "late_seconds"} -> what follows a break whose time is up.
        "cycle-break-run-out" => new JsonObject
        {
            ["decision"] = CycleOf(request)
                .WhenBreakRunsOut(TimeSpan.FromSeconds((double)request["late_seconds"]!)).ToString(),
            ["limit_seconds"] = CycleState.LateStartLimit.TotalSeconds,
        },
        // {"visible", "typed"} -> the note kept when the summary card closes by itself.
        "journal-kept" => new JsonObject
        {
            ["note"] = JournalNote.KeptWhenTheCardCloses((bool)request["visible"]!, (string?)request["typed"]),
            ["toast"] = JournalNote.KeptToast,
        },
        // {"label", "closes"} -> the paused cycle's card and notification.
        "break-paused-copy" => new JsonObject
        {
            ["title"] = BreakCopy.PausedTitle,
            ["text"] = BreakCopy.PausedText((string)request["label"]!, (bool)request["closes"]!),
            ["notice"] = BreakCopy.PausedNotice((string)request["label"]!),
            ["status"] = RingCaption.Status(RingCaption.CyclePaused, inSleepWindow: false),
        },
        _ => null,
    };

    /// <summary>{"planned", "done", "phase"?}: a cycle part-way through, between sprints unless a phase is given.</summary>
    private static CycleState CycleOf(JsonObject request) => new(
        Enum.Parse<CyclePhase>((string?)request["phase"] ?? "Break"),
        (int?)request["planned"] ?? 0,
        (int?)request["done"] ?? 0);
}
