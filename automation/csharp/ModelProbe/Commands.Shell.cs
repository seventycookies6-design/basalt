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
}
