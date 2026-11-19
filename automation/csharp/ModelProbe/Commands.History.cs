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
}
