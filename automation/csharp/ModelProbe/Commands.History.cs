using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using FlowShield.Models;

namespace FlowShield.ModelProbe;

/// <summary>
/// The History page's rules (overhaul item 26): dates in the PC's format, any
/// week's figures, the all-time line, the whole-week heatmap and the paged
/// sprint list. Times are local ISO strings, as "history-week" takes them.
/// </summary>
internal static partial class Commands
{
    private static JsonNode? HistoryAreaCommands(string cmd, JsonObject request) => cmd switch
    {
        "history-dates" => HistoryDateText(request),
        "history-week-back" => HistoryWeekBack(request),
        "history-all-time" => HistoryAllTime(request),
        _ => null,
    };

    private static DateTime HistoryLocal(JsonObject request, string name) =>
        DateTime.Parse((string)request[name]!, CultureInfo.InvariantCulture);

    private static List<FocusSession> HistorySessions(JsonObject request) =>
        request["sessions"].Deserialize<List<FocusSession>>() ?? new List<FocusSession>();

    /// <summary>
    /// {"when", "now", "end"?, "culture"} -> every string HistoryDates writes for
    /// that moment in that culture.
    /// </summary>
    private static JsonNode HistoryDateText(JsonObject request)
    {
        var culture = CultureInfo.GetCultureInfo((string)request["culture"]!);
        var when = HistoryLocal(request, "when");
        var now = HistoryLocal(request, "now");
        var end = request["end"] is null ? when.AddDays(6) : HistoryLocal(request, "end");
        return new JsonObject
        {
            ["time"] = HistoryDates.Time(when, culture),
            ["date"] = HistoryDates.Date(when, culture),
            ["weekday"] = HistoryDates.Weekday(when, culture),
            ["day_month"] = HistoryDates.DayMonth(when, culture),
            ["day"] = HistoryDates.Day(when, now, culture),
            ["day_time"] = HistoryDates.DayTime(when, now, culture),
            ["range"] = HistoryDates.Range(when, end, now, culture),
        };
    }

    /// <summary>
    /// {"sessions", "now", "weeks_back"} -> that week's figures, what the card
    /// calls it, and how far back Previous week can go.
    /// </summary>
    private static JsonNode HistoryWeekBack(JsonObject request)
    {
        var sessions = HistorySessions(request);
        var now = HistoryLocal(request, "now");
        var back = (int?)request["weeks_back"] ?? 0;
        var week = HistoryStats.ForWeekBack(sessions, now, back);
        return new JsonObject
        {
            ["start"] = week.Start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["end"] = week.End.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["minutes"] = week.FocusMinutes,
            ["completed"] = week.SprintsCompleted,
            ["blocks"] = week.Distractions,
            ["turned_back"] = week.TurnedBack,
            ["title"] = HistoryStats.WeekTitle(back),
            ["limit"] = HistoryStats.WeeksBackToFirst(sessions, now),
        };
    }

    /// <summary>
    /// {"sessions", "now", "culture"?} -> HistoryStats.Overall's figures and the
    /// two lines the page writes from them.
    /// </summary>
    private static JsonNode HistoryAllTime(JsonObject request)
    {
        var culture = CultureInfo.GetCultureInfo((string?)request["culture"] ?? "en-GB");
        var all = HistoryStats.Overall(HistorySessions(request));
        string? Day(DateTime? d) => d?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return new JsonObject
        {
            ["minutes"] = all.FocusMinutes,
            ["completed"] = all.SprintsCompleted,
            ["first_day"] = Day(all.FirstDay),
            ["best_week_start"] = Day(all.BestWeekStart),
            ["best_week_minutes"] = all.BestWeekMinutes,
            ["text"] = HistoryStats.AllTimeText(all, culture),
            ["best_text"] = HistoryStats.BestWeekText(all, HistoryLocal(request, "now"), culture),
        };
    }
}
