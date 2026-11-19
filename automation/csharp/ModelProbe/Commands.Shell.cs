using System.Globalization;
using System.Text.Json.Nodes;
using FlowShield.Models;

namespace FlowShield.ModelProbe;

/// <summary>Shell, schedules and housekeeping: the overhaul's shell area.</summary>
internal static partial class Commands
{
    private static JsonNode? ShellAreaCommands(string cmd, JsonObject request) => cmd switch
    {
        "sleep-window-done" => SleepWindowDone(request),
        "log-files" => LogFileRules(request),
        _ => null,
    };

    private static TimeSpan Minutes(JsonNode? node) => TimeSpan.FromMinutes((int)node!);

    /// <summary>What Done on the sleep editor does with the typed times.</summary>
    private static JsonNode SleepWindowDone(JsonObject request)
    {
        var result = SleepWindowEdit.OnDone((string?)request["start"], (string?)request["end"],
            Minutes(request["savedStart"]), Minutes(request["savedEnd"]));
        return new JsonObject
        {
            ["outcome"] = result.Outcome.ToString(),
            ["start"] = (int)result.Start.TotalMinutes,
            ["end"] = (int)result.End.TotalMinutes,
            ["message"] = result.Message,
            ["problem"] = SleepWindowEdit.Problem((string?)request["start"], (string?)request["end"], out _, out _),
        };
    }

    private static DateTime LocalTime(JsonNode? node) =>
        DateTime.Parse((string)node!, CultureInfo.InvariantCulture, DateTimeStyles.None);

    /// <summary>The log's file name for a moment, which of a folder's files have expired, and what an error logs.</summary>
    private static JsonNode LogFileRules(JsonObject request)
    {
        var now = LocalTime(request["now"]);
        var names = (request["names"] as JsonArray ?? new JsonArray()).Select(n => (string)n!).ToList();

        string described;
        try
        {
            try { ThrowsDeep(); }
            catch (Exception inner) { throw new InvalidOperationException("outer problem", inner); }
            described = "";
        }
        catch (Exception ex)
        {
            described = LogFiles.Describe(ex);
        }

        return new JsonObject
        {
            ["name"] = LogFiles.NameFor(now),
            ["expired"] = new JsonArray(LogFiles.Expired(names, now).Select(n => (JsonNode)n).ToArray()),
            ["keepDays"] = LogFiles.KeepDays,
            ["described"] = described,
        };
    }

    private static void ThrowsDeep() => throw new FormatException("inner problem");
}
