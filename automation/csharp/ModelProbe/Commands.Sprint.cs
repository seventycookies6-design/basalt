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
        // {"seed", "count"} -> that many Sealed sentences in a row, each told the one before it.
        "sealed-sentence" => SealedSentences(request),
        // {} -> every word a Sealed sentence can use.
        "sealed-words" => new JsonObject
        {
            ["words"] = new JsonArray(SealedSentence.AllWords.Select(w => (JsonNode?)JsonValue.Create(w)).ToArray()),
            ["word_count"] = SealedSentence.WordCount,
        },
        // {"typed", "phrase"} -> does what was typed confirm the sentence shown?
        "phrase-matches" => new JsonObject
        {
            ["matches"] = EndSprintPolicy.PhraseMatches((string?)request["typed"], (string?)request["phrase"]),
        },
        // {"seconds", "grown"} -> the line under the shield selector when Sealed is picked.
        "sealed-cost" => new JsonObject
        {
            ["text"] = ShieldCopy.SealedCost(TimeSpan.FromSeconds((double)request["seconds"]!),
                (bool?)request["grown"] ?? false),
        },
        // {"ended_early": n, "short"?: bool} -> Sealed's wait, and the countdown line at "left" seconds.
        "sealed-wait" => SealedWaitFor(request),
        // {"now": seconds, "sessions": [{"ended": seconds, "completed", "interrupted", "shield"}]}
        // -> how many count as ended early in the last seven days.
        "ended-early-recently" => new JsonObject
        {
            ["count"] = EndSprintPolicy.EndedEarlyRecently(
                request["sessions"]!.AsArray().Select(SessionOf).ToList(),
                Epoch.AddSeconds((double)request["now"]!)),
        },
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

    private static JsonNode SealedSentences(JsonObject request)
    {
        var random = new Random((int?)request["seed"] ?? 0);
        var sentences = new JsonArray();
        string? previous = null;
        for (var i = 0; i < ((int?)request["count"] ?? 1); i++)
        {
            previous = SealedSentence.Generate(random, previous);
            sentences.Add(previous);
        }
        return new JsonObject { ["sentences"] = sentences };
    }

    private static JsonNode SealedWaitFor(JsonObject request)
    {
        // The flag is static: reset it even when the request is malformed.
        EndSprintPolicy.UseShortTimers = (bool?)request["short"] ?? false;
        try
        {
            var n = (int)request["ended_early"]!;
            return new JsonObject
            {
                ["seconds"] = EndSprintPolicy.SealedWait(n).TotalSeconds,
                ["sealed_delay"] = EndSprintPolicy.DelayFor(EndFlow.Sealed, n).TotalSeconds,
                ["firm_delay"] = EndSprintPolicy.DelayFor(EndFlow.Confirm, n).TotalSeconds,
                ["cap_seconds"] = EndSprintPolicy.SealedWaitCap.TotalSeconds,
                ["window_days"] = EndSprintPolicy.SealedWaitWindow.TotalDays,
                ["wait_text"] = EndSprintPolicy.WaitText(TimeSpan.FromSeconds((double?)request["left"] ?? 0)),
            };
        }
        finally
        {
            EndSprintPolicy.UseShortTimers = false;
        }
    }

    /// <summary>{"ended": seconds|null, "completed", "interrupted", "shield"}: a recorded sprint.</summary>
    private static FocusSession SessionOf(JsonNode? node)
    {
        var ended = node!["ended"] is { } e ? Epoch.AddSeconds((double)e) : (DateTime?)null;
        return new FocusSession
        {
            StartedUtc = (ended ?? Epoch).AddMinutes(-10),
            EndedUtc = ended,
            PlannedMinutes = 25,
            Shield = Enum.Parse<ShieldLevel>((string?)node["shield"] ?? "Firm"),
            Completed = (bool?)node["completed"] ?? false,
            Interrupted = (bool?)node["interrupted"] ?? false,
        };
    }

    /// <summary>{"planned", "done", "phase"?}: a cycle part-way through, between sprints unless a phase is given.</summary>
    private static CycleState CycleOf(JsonObject request) => new(
        Enum.Parse<CyclePhase>((string?)request["phase"] ?? "Break"),
        (int?)request["planned"] ?? 0,
        (int?)request["done"] ?? 0);
}
