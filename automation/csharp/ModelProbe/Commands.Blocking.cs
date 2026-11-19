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
        _ => null,
    };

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
