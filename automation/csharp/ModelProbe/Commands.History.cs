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
        "history-heatmap" => HistoryHeatmap(request),
        "history-legend" => HistoryLegend(request),
        "history-page" => HistoryPage(request),
        _ => null,
    };

    private static DateTime HistoryLocal(JsonObject request, string name) =>
        DateTime.Parse((string)request[name]!, CultureInfo.InvariantCulture);

    private static string HistoryUtcText(DateTime utc) =>
        utc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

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

    /// <summary>
    /// {"sessions", "today"} -> {"cells": [{"day", "weekday" (0 = Monday),
    /// "minutes", "step", "future"}], "peak"}.
    /// </summary>
    private static JsonNode HistoryHeatmap(JsonObject request)
    {
        var cells = HistoryStats.Heatmap(HistorySessions(request), HistoryLocal(request, "today"));
        return new JsonObject
        {
            ["peak"] = HistoryStats.Peak(cells),
            ["cells"] = new JsonArray(cells.Select(c => (JsonNode?)new JsonObject
            {
                ["day"] = c.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                ["weekday"] = ((int)c.Day.DayOfWeek + 6) % 7,
                ["minutes"] = c.Minutes,
                ["step"] = c.Step,
                ["future"] = c.Future,
            }).ToArray()),
        };
    }

    /// <summary>
    /// {"peak", "minutes"?: [...]} -> the legend's text for each step, both end
    /// captions, the sentence, and the step HistoryStats.Step gives each of
    /// "minutes", so a test can hold the legend against the colouring.
    /// </summary>
    private static JsonNode HistoryLegend(JsonObject request)
    {
        var peak = (int)request["peak"]!;
        var minutes = request["minutes"]?.AsArray().Select(m => (int)m!).ToList() ?? new List<int>();
        return new JsonObject
        {
            ["steps"] = new JsonArray(Enumerable.Range(0, HistoryStats.Steps)
                .Select(step => (JsonNode?)JsonValue.Create(HistoryStats.LegendText(step, peak))).ToArray()),
            ["low"] = HistoryStats.LegendText(0, peak),
            ["high"] = HistoryStats.LegendHigh(peak),
            ["description"] = HistoryStats.LegendDescription(peak),
            ["step_of"] = new JsonArray(minutes
                .Select(m => (JsonNode?)JsonValue.Create(HistoryStats.Step(m, peak))).ToArray()),
        };
    }

    /// <summary>
    /// {"sessions", "pages"} -> what the sprint list holds after "Show earlier
    /// sprints" has been pressed pages - 1 times: {"total", "shown", "text",
    /// "more", "started": [UTC ISO of each row, in order], "stored": the
    /// sessions' own order afterwards, to show nothing was moved or dropped}.
    /// </summary>
    private static JsonNode HistoryPage(JsonObject request)
    {
        var sessions = HistorySessions(request);
        var newest = HistoryStats.NewestFirst(sessions);
        var shown = 0;
        for (var i = 0; i < ((int?)request["pages"] ?? 1); i++)
            shown = HistoryStats.NextShown(shown, newest.Count);
        return new JsonObject
        {
            ["total"] = newest.Count,
            ["shown"] = shown,
            ["more"] = shown < newest.Count,
            ["text"] = HistoryStats.ShownText(shown, newest.Count, CultureInfo.GetCultureInfo("en-GB")),
            ["started"] = new JsonArray(newest.Take(shown)
                .Select(s => (JsonNode?)JsonValue.Create(HistoryUtcText(s.StartedUtc))).ToArray()),
            ["stored"] = new JsonArray(sessions
                .Select(s => (JsonNode?)JsonValue.Create(HistoryUtcText(s.StartedUtc))).ToArray()),
        };
    }
}
