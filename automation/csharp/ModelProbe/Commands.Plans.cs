using System.Text.Json.Nodes;
using FlowShield.Models;

namespace FlowShield.ModelProbe;

/// <summary>The rules Plans' inline editors share (overhaul item 29).</summary>
internal static partial class Commands
{
    private static JsonNode? PlansAreaCommands(string cmd, JsonObject request) => cmd switch
    {
        "plans-can-rename" => new JsonObject
        {
            ["can"] = PlanEditors.CanRename((string?)request["typed"], (string?)request["current"]),
        },
        "plans-new-blocklist" => PlansNewBlocklist(request),
        "plans-save-reason" => new JsonObject
        {
            ["schedule"] = PlanEditors.ScheduleSaveReason((bool)request["hasTemplate"]!, (int)request["days"]!),
            ["template"] = PlanEditors.TemplateSaveReason((string?)request["name"]),
        },
        "plans-editors-to-close" => new JsonObject
        {
            ["close"] = new JsonArray(PlanEditors.ToClose(
                    Enum.Parse<PlanEditor>((string)request["opening"]!),
                    request["open"]!.AsArray().Select(e => Enum.Parse<PlanEditor>((string)e!)))
                .Select(e => (JsonNode)e.ToString()).ToArray()),
        },
        "plans-editor-scroll" => new JsonObject
        {
            ["offset"] = PlanEditors.ScrollOffsetFor((double)request["offset"]!, (double)request["viewport"]!,
                (double)request["cardTop"]!, (double)request["editorTop"]!, (double)request["editorHeight"]!),
        },
        _ => null,
    };

    /// <summary>
    /// {"apps": [...], "sites": [...]} -> what New blocklist (an empty one) and
    /// Duplicate (a copy) each add beside a blocklist holding those.
    /// </summary>
    private static JsonNode PlansNewBlocklist(JsonObject request)
    {
        var settings = new AppSettings();
        settings.EnsureProfiles();
        var source = settings.ActiveProfile;
        foreach (var app in request["apps"]!.AsArray())
            source.Apps.Add(new BlockedApp { ProcessName = (string)app! });
        foreach (var site in request["sites"]!.AsArray()) source.Sites.Add((string)site!);

        var fresh = settings.AddProfile("New blocklist");
        var copy = settings.DuplicateProfile(source.Id)!;
        JsonObject Describe(BlocklistProfile p) => new()
        {
            ["name"] = p.Name,
            ["apps"] = new JsonArray(p.Apps.Select(a => (JsonNode)a.ProcessName).ToArray()),
            ["sites"] = new JsonArray(p.Sites.Select(s => (JsonNode)s).ToArray()),
        };
        return new JsonObject
        {
            ["new"] = Describe(fresh),
            ["duplicate"] = Describe(copy),
            ["inUse"] = settings.ActiveProfile.Name,
        };
    }
}
