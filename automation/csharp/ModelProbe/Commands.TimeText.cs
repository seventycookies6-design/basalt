using System.Globalization;
using System.Text.Json.Nodes;
using FlowShield.Models;

namespace FlowShield.ModelProbe;

/// <summary>One time format, the PC's own (overhaul item 20): what TimeText writes and reads.</summary>
internal static partial class Commands
{
    private static JsonNode? TimeTextAreaCommands(string cmd, JsonObject request) => cmd switch
    {
        "time-text" => TimeTextRules(request),
        "time-text-parse" => TimeTextParse(request),
        "schedule-text-in" => ScheduleTextIn(request),
        _ => null,
    };

    private static CultureInfo CultureOf(JsonObject request) =>
        CultureInfo.GetCultureInfo((string?)request["culture"] ?? "en-US");

    /// <summary>{"when", "culture"} -> every string TimeText writes for that moment in that culture.</summary>
    private static JsonNode TimeTextRules(JsonObject request)
    {
        var culture = CultureOf(request);
        var when = DateTime.Parse((string)request["when"]!, CultureInfo.InvariantCulture);
        return new JsonObject
        {
            ["time"] = TimeText.Time(when, culture),
            ["time_of_day"] = TimeText.Time(when.TimeOfDay, culture),
            ["minute_of_day"] = TimeText.Time((int)when.TimeOfDay.TotalMinutes, culture),
            ["date"] = TimeText.Date(when, culture),
            ["date_and_time"] = TimeText.DateAndTime(when, culture),
            ["day_and_month"] = TimeText.DayAndMonth(when, culture),
            ["typed"] = TimeText.Typed(when.TimeOfDay, culture),
            ["hint"] = TimeText.Hint(when.TimeOfDay, culture),
            ["not_a_time"] = TimeText.NotATime((string?)request["typedText"] ?? "soon", when.TimeOfDay, culture),
            ["sleep_hint"] = SleepWindowEdit.Hint(culture),
            // The History helper must agree with it: one format, not two.
            ["history_time"] = HistoryDates.Time(when, culture),
            ["history_date"] = HistoryDates.Date(when, culture),
        };
    }

    /// <summary>{"text", "culture"} -> whether it reads as a time of day, and which minute.</summary>
    private static JsonNode TimeTextParse(JsonObject request)
    {
        var ok = TimeText.TryParseTime((string?)request["text"], out var value, CultureOf(request));
        return new JsonObject { ["ok"] = ok, ["minutes"] = ok ? (int)value.TotalMinutes : null };
    }

    /// <summary>A schedule's start and its "Next:" line, written for a named culture.</summary>
    private static JsonNode ScheduleTextIn(JsonObject request)
    {
        var culture = CultureOf(request);
        var start = DateTime.Parse((string)request["start"]!, CultureInfo.InvariantCulture);
        var now = DateTime.Parse((string?)request["now"] ?? (string)request["start"]!, CultureInfo.InvariantCulture);
        return new JsonObject
        {
            ["time"] = ScheduleText.Time((int)start.TimeOfDay.TotalMinutes, culture),
            ["next_up"] = ScheduleText.NextUp((string?)request["name"] ?? "Homework evening", start, now, culture),
        };
    }
}
