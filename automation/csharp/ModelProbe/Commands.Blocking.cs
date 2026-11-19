using System.Text.Json;
using System.Text.Json.Nodes;
using FlowShield.Models;

namespace FlowShield.ModelProbe;

/// <summary>The blocking engine's and the blocklist editor's rules (overhaul items 5, 15, 16, 19, 25).</summary>
internal static partial class Commands
{
    private static JsonNode? BlockingAreaCommands(string cmd, JsonObject request) => cmd switch
    {
        "blocklist-edited" => BlocklistEdited(request),
        "picker-typed-name" => PickerTypedName(request),
        "picker-notice" => PickerNotice(request),
        _ => null,
    };

    /// <summary>The blocker's never-close names the probe knows, standing in for AppBlockerService.CriticalProcesses.</summary>
    private static bool ProbeIsProtected(JsonObject request, string name) =>
        request["protected"]!.AsArray().Any(p => string.Equals((string)p!, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>{"typed": ..., "protected": [...]} -> the problem with the text, and the reason a protected name is refused.</summary>
    private static JsonNode PickerTypedName(JsonObject request)
    {
        var typed = (string?)request["typed"];
        var (problem, message) = AppPicker.CheckTypedName(typed);
        var name = (string?)request["name"] ?? typed ?? "";
        var kind = AppPicker.KindOfProtected(name, n => ProbeIsProtected(request, n));
        return new JsonObject
        {
            ["problem"] = problem.ToString(),
            ["message"] = message,
            ["kind"] = kind.ToString(),
            ["reason"] = AppPicker.ProtectedReason(name, kind),
        };
    }

    /// <summary>{"query", "results", "scanned", "protected": [...]} -> the line under Find an app.</summary>
    private static JsonNode PickerNotice(JsonObject request)
    {
        var query = (string?)request["query"] ?? "";
        var kind = AppPicker.KindOfProtected(query.Trim(), n => ProbeIsProtected(request, n));
        return new JsonObject
        {
            ["notice"] = AppPicker.SearchNotice(query, (int)request["results"]!, (bool)request["scanned"]!, kind),
        };
    }

    /// <summary>
    /// Which blocklist the editor shows, and what it says about sprints.
    /// "names": every blocklist; "opened": the one Edit was pressed on, or
    /// null; "inUse": the one sprints use.
    /// </summary>
    private static JsonNode BlocklistEdited(JsonObject request)
    {
        var profiles = request["names"]!.AsArray()
            .Select(n => new BlocklistProfile { Name = (string)n! }).ToList();
        var inUse = profiles.First(p => p.Name == (string)request["inUse"]!);
        var openedName = (string?)request["opened"];
        // An opened blocklist that is not among the names stands for one deleted since.
        var opened = openedName is null
            ? null
            : profiles.FirstOrDefault(p => p.Name == openedName) ?? new BlocklistProfile { Name = openedName };

        var edited = BlocklistProfile.EditedOf(profiles, opened, inUse);
        return new JsonObject
        {
            ["edited"] = edited.Name,
            ["inUse"] = inUse.Name,
            ["text"] = BlocklistProfile.EditedUseText(ReferenceEquals(edited, inUse), inUse.Name),
        };
    }
}
