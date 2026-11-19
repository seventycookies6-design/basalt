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
        "sprint-clock" => SprintClockReads(request),
        _ => null,
    };

    /// <summary>
    /// SprintClock, read at a list of moments (overhaul item 8). Every time is
    /// in seconds: "wall" after the probe's epoch (the PC's clock), "mono" on
    /// the monotonic count.
    /// {"minutes", "shield", "start": {"wall", "mono"},
    ///  "resume"?: {"wall", "mono", "watched"}, "reads": [{"wall", "mono"}]}
    /// -> {"resume_decision"?: what RunningSprint.Decide says at the restart,
    ///     "reads": [{"elapsed", "remaining", "over", "now", "display_end",
    ///                "moved", "flow"}]}
    /// With "resume" the clock read is the one a restart builds; without it,
    /// the one the sprint started with.
    /// </summary>
    private static JsonNode SprintClockReads(JsonObject request)
    {
        var minutes = (int)request["minutes"]!;
        var shield = Enum.Parse<ShieldLevel>((string?)request["shield"] ?? "Firm");
        var length = TimeSpan.FromMinutes(minutes);
        var start = request["start"]!.AsObject();
        var startedUtc = Epoch.AddSeconds((double)start["wall"]!);
        var clock = SprintClock.Started(startedUtc, length, Ms(start["mono"]));

        var answer = new JsonObject();
        if (request["resume"] is JsonObject resume)
        {
            var watched = TimeSpan.FromSeconds((double)resume["watched"]!);
            var wallNow = Epoch.AddSeconds((double)resume["wall"]!);
            var saved = new RunningSprint
            {
                StartedUtc = startedUtc,
                PlannedMinutes = minutes,
                Shield = shield,
                LastSeenUtc = startedUtc + watched,
                WatchedMinutes = watched.TotalMinutes,
            };
            answer["resume_decision"] = saved.Decide(wallNow).ToString();
            clock = SprintClock.Resumed(startedUtc, length, TimeSpan.FromMinutes(saved.WatchedSoFar),
                wallNow, Ms(resume["mono"]));
        }

        var reads = new JsonArray();
        foreach (var node in request["reads"]!.AsArray())
        {
            var mono = Ms(node!["mono"]);
            var wall = Epoch.AddSeconds((double)node["wall"]!);
            var elapsed = clock.Elapsed(mono);
            reads.Add(new JsonObject
            {
                ["elapsed"] = elapsed.TotalSeconds,
                ["remaining"] = clock.Remaining(mono).TotalSeconds,
                ["over"] = clock.IsOver(mono),
                ["now"] = (clock.Now(mono) - Epoch).TotalSeconds,
                ["display_end"] = (clock.DisplayEndUtc(mono, wall) - Epoch).TotalSeconds,
                ["moved"] = clock.ClockMovedBy(mono, wall).TotalSeconds,
                ["flow"] = EndSprintPolicy.FlowFor(shield, elapsed).ToString(),
            });
        }
        answer["reads"] = reads;
        return answer;
    }

    private static long Ms(JsonNode? seconds) => (long)Math.Round((double)seconds! * 1000);

    /// <summary>{"planned", "done", "phase"?}: a cycle part-way through, between sprints unless a phase is given.</summary>
    private static CycleState CycleOf(JsonObject request) => new(
        Enum.Parse<CyclePhase>((string?)request["phase"] ?? "Break"),
        (int?)request["planned"] ?? 0,
        (int?)request["done"] ?? 0);
}
