using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using FlowShield.Models;

namespace FlowShield.ModelProbe;

/// <summary>
/// The probe's commands for the record Basalt keeps: the day streak and the
/// figures on History (overhaul items 6 and 26). Kept apart from
/// <see cref="Commands"/> because nothing here needs a window, a control or a
/// dispatcher: every answer is a pure function of the request.
/// </summary>
internal static class RecordCommands
{
    /// <summary>A local calendar day, "2026-09-18", at midnight.</summary>
    private static DateTime LocalDay(string text) =>
        DateTime.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// A sprint that started at <paramref name="hour"/> local time on
    /// <paramref name="day"/> and ran for <paramref name="minutes"/>. Built
    /// from the local day here, so the day it counts on is the same in every
    /// time zone a test runs in.
    /// </summary>
    private static FocusSession SessionOn(DateTime day, double minutes, bool completed, double hour = 12)
    {
        var start = DateTime.SpecifyKind(day.Date.AddHours(hour), DateTimeKind.Local).ToUniversalTime();
        return new FocusSession
        {
            StartedUtc = start,
            EndedUtc = start.AddMinutes(minutes),
            PlannedMinutes = completed ? (int)Math.Round(minutes) : Math.Max(25, (int)Math.Round(minutes)),
            Completed = completed,
        };
    }

    /// <summary>
    /// The day streak, driven the way the app drives it (overhaul item 6).
    /// {"settings"?, "steps": [...]} -> {"streak": [after each step],
    /// "changed": [what each step returned], "settled", "met", "final"}.
    ///
    /// A step is one of: {"op": "settle", "day"} (launch, midnight, any
    /// refresh), {"op": "note", "day"} (a sprint just completed),
    /// {"op": "sprint", "day", "minutes"?, "completed"?} (a sprint is recorded),
    /// {"op": "skip", "day"} (a planned day off), {"op": "goal", "kind",
    /// "target"}, {"op": "start", "day"} (a sprint begins and is still
    /// running), {"op": "stop"} (it is no longer running), and
    /// {"op": "restart"} (the settings are written out and read back, which
    /// is all a restart is to a rule that keeps no state of its own).
    /// </summary>
    public static JsonNode StreakSteps(JsonObject request)
    {
        var s = request["settings"]?.Deserialize<AppSettings>() ?? new AppSettings();
        var streaks = new JsonArray();
        var changed = new JsonArray();

        foreach (var node in request["steps"]!.AsArray())
        {
            var step = node!.AsObject();
            var day = step["day"] is { } d ? LocalDay((string)d!) : default;
            var result = false;

            switch ((string)step["op"]!)
            {
                case "settle":
                    result = DailyGoal.Settle(s, day);
                    break;
                case "note":
                    result = DailyGoal.NoteProgress(s, day);
                    break;
                case "sprint":
                    s.Sessions.Add(SessionOn(day, (double?)step["minutes"] ?? 25, (bool?)step["completed"] ?? true,
                        (double?)step["hour"] ?? 12));
                    break;
                case "skip":
                    result = DailyGoal.Skip(s, day);
                    break;
                case "goal":
                    s.DailyGoalKind = Enum.Parse<DailyGoalKind>((string)step["kind"]!);
                    s.DailyGoalTarget = (int?)step["target"] ?? 0;
                    break;
                case "start":
                    s.ActiveSprint = new RunningSprint
                    {
                        StartedUtc = DateTime.SpecifyKind(day.AddHours((double?)step["hour"] ?? 23.75), DateTimeKind.Local)
                            .ToUniversalTime(),
                        PlannedMinutes = 25,
                    };
                    break;
                case "stop":
                    s.ActiveSprint = null;
                    break;
                case "restart":
                    s = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(s))!;
                    break;
                default:
                    throw new ArgumentException($"unknown streak step '{step["op"]}'");
            }

            streaks.Add(s.CurrentStreak);
            changed.Add(result);
        }

        return new JsonObject
        {
            ["streak"] = streaks,
            ["changed"] = changed,
            ["final"] = s.CurrentStreak,
            ["settled"] = s.StreakSettledDayLocal?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["met"] = s.GoalMetDayLocal?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        };
    }
}
