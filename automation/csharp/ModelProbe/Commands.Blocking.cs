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
        "close-attempt" => CloseAttemptRule(request),
        "stopped-apps-honest" => StoppedAppsHonest(request),
        "game-steam-libraries" => new JsonObject
        {
            ["folders"] = new JsonArray(GameLibraries.SteamLibraryFolders((string?)request["vdf"])
                .Select(f => (JsonNode)f).ToArray()),
        },
        "game-steam-manifest" => GameJson(GameLibraries.SteamGame((string?)request["acf"], (string)request["library"]!)),
        "game-epic-manifest" => GameJson(GameLibraries.EpicGame((string?)request["json"])),
        "game-picker" => GamePicker(request),
        "folder-block" => FolderBlockRule(request),
        "folder-entry-settings" => FolderEntrySettings(request),
        _ => null,
    };

    private static JsonNode GameJson(InstalledGame? game) => new JsonObject
    {
        ["game"] = game is null
            ? null
            : new JsonObject
            {
                ["store"] = game.Store, ["id"] = game.Id, ["name"] = game.Name,
                ["folder"] = game.Folder, ["key"] = game.Key,
            },
    };

    private static GameLibraryScan ScanFrom(JsonObject request) => new(
        request["steamFolders"]?.AsArray().Select(f => (string)f!).ToList() ?? new List<string>(),
        request["games"]?.AsArray().Select(g => new InstalledGame(
            (string)g!["store"]!, (string)g["id"]!, (string)g["name"]!, (string)g["folder"]!)).ToList()
        ?? new List<InstalledGame>());

    /// <summary>{"steamFolders": [...], "games": [...]} -> the picker's Games entries, in the order Find an app lists them.</summary>
    private static JsonNode GamePicker(JsonObject request)
    {
        var entries = AppPicker.Filter(GameLibraries.PickerEntries(ScanFrom(request)), (string?)request["query"]);
        return new JsonObject
        {
            ["entries"] = new JsonArray(entries.Select(e => (JsonNode)new JsonObject
            {
                ["name"] = e.Name, ["key"] = e.Key, ["group"] = e.Group, ["library"] = e.Library,
                ["label"] = e.SourceLabel, ["note"] = e.Note, ["id"] = e.AutomationId,
                ["folders"] = new JsonArray(e.Folders.Select(f => (JsonNode)f).ToArray()),
                ["processes"] = e.Processes.Count,
            }).ToArray()),
        };
    }

    /// <summary>
    /// The folder rule. {"exe", "process", "folders": [...], "critical": [...], "keepWhole": [...], "neverInside": [...]}
    /// -> which folder claims the process (after the too-broad ones are dropped), and the pieces of the rule.
    /// </summary>
    private static JsonNode FolderBlockRule(JsonObject request)
    {
        static List<string> Strings(JsonNode? node) =>
            node?.AsArray().Select(x => (string)x!).ToList() ?? new List<string>();

        var exe = (string?)request["exe"];
        var process = (string?)request["process"] ?? "game";
        var critical = Strings(request["critical"]);
        // "libraryToday": for a whole-library entry, the folders its library has now.
        var blockedBy = request["libraryToday"] is null
            ? Strings(request["folders"])
            : FolderBlock.WithLibrary(Strings(request["folders"]), Strings(request["libraryToday"]));
        var usable = FolderBlock.Usable(blockedBy, Strings(request["keepWhole"]),
            Strings(request["neverInside"]));
        var targets = usable.Select(f => (f, f)).ToList();
        var claimed = FolderBlock.TargetFor(process, exe, targets,
            name => critical.Contains(name, StringComparer.OrdinalIgnoreCase));
        return new JsonObject
        {
            ["blockedBy"] = claimed,
            ["usable"] = new JsonArray(usable.Select(f => (JsonNode)f).ToArray()),
            ["normalized"] = FolderBlock.Normalize(exe),
            ["child"] = claimed is null ? null : FolderBlock.ChildFolderName(exe, claimed),
        };
    }

    /// <summary>
    /// {"settings": {...}} -> the settings as loaded, cloned and saved again: each app of the active
    /// blocklist with what it blocks by. Proves a file from before folder entries still loads, and
    /// that one with them survives the round trip.
    /// </summary>
    private static JsonNode FolderEntrySettings(JsonObject request)
    {
        var loaded = request["settings"].Deserialize<AppSettings>()!;
        var settings = loaded.Clone();
        var copy = settings.DuplicateProfile(settings.ActiveProfile.Id);
        static JsonArray Apps(BlocklistProfile profile) => new(profile.Apps.Select(a => (JsonNode)new JsonObject
        {
            ["name"] = a.DisplayName, ["process"] = a.ProcessName, ["library"] = a.Library,
            ["isFolderEntry"] = a.IsFolderEntry, ["summary"] = a.ProcessSummary, ["category"] = a.Category,
            ["folders"] = new JsonArray(a.Folders.Select(f => (JsonNode)f).ToArray()),
            ["processes"] = new JsonArray(a.AllProcessNames.Select(n => (JsonNode)n).ToArray()),
        }).ToArray());
        return new JsonObject
        {
            ["apps"] = Apps(settings.ActiveProfile),
            ["duplicate"] = copy is null ? null : Apps(copy),
            ["saved"] = JsonSerializer.SerializeToNode(settings),
        };
    }

    /// <summary>
    /// {"tries": [{"denied", "running"}...]} -> the verdict of each try at closing one app, in order,
    /// carrying "already reported" and the count of unconfirmed tries forward as the blocker does.
    /// </summary>
    private static JsonNode CloseAttemptRule(JsonObject request)
    {
        var verdicts = new JsonArray();
        var reported = false;
        var attempts = 0;
        foreach (var step in request["tries"]!.AsArray())
        {
            attempts++;
            var verdict = CloseAttempt.Decide((bool)step!["denied"]!, (bool)step["running"]!, attempts, reported);
            if (verdict == CloseVerdict.CouldNotClose) reported = true;
            if (verdict != CloseVerdict.Wait) attempts = 0;
            verdicts.Add(verdict.ToString());
        }
        return new JsonObject
        {
            ["verdicts"] = verdicts,
            ["message"] = CloseAttempt.Message((string?)request["app"] ?? "Steam"),
        };
    }

    /// <summary>
    /// {"steps": [{"app", "closed": bool} | {"app", "couldNotClose": true}]} -> the summary card's list,
    /// and how many closed counts were taken back.
    /// </summary>
    private static JsonNode StoppedAppsHonest(JsonObject request)
    {
        var stopped = new StoppedApps();
        var takenBack = 0;
        foreach (var step in request["steps"]!.AsArray())
        {
            var app = (string?)step!["app"];
            if (step["couldNotClose"] is { } failed && (bool)failed)
            {
                if (stopped.RecordCouldNotClose(app)) takenBack++;
            }
            else stopped.Record(app, (bool)step["closed"]!);
        }
        return new JsonObject
        {
            ["any"] = stopped.Any, ["title"] = stopped.Title, ["text"] = stopped.Text, ["takenBack"] = takenBack,
        };
    }

    /// <summary>The blocker's never-close names the probe knows, standing in for AppBlockerService.CriticalProcesses.</summary>
    private static bool ProbeIsProtected(JsonObject request, string name) =>
        request["protected"]!.AsArray().Any(p => string.Equals((string)p!, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>{"typed": ..., "protected": [...]} -> the problem with the text, and the reason a protected name is refused.</summary>
    private static JsonNode PickerTypedName(JsonObject request)
    {
        var typed = (string?)request["typed"];
        // "known": the program names the page would recognise (its suggestions, what is running).
        var known = request["known"]?.AsArray().Select(k => (string)k!).ToList() ?? new List<string>();
        var (problem, message) = AppPicker.CheckTypedName(typed,
            name => known.Contains(name, StringComparer.OrdinalIgnoreCase));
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
