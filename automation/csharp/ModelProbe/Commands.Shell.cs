using System.Globalization;
using System.Text.Json;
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
        "schedule-refusal" => ScheduleRefusalRules(request),
        "app-addresses" => AppAddressRules(request),
        "window-placement" => WindowPlacementRules(request),
        _ => null,
    };

    private static TimeSpan Minutes(JsonNode? node) => TimeSpan.FromMinutes((int)node!);

    /// <summary>What Done on the sleep editor does with the typed times.</summary>
    private static JsonNode SleepWindowDone(JsonObject request)
    {
        // The messages name times as the PC writes them; the probe is told which PC.
        var culture = CultureInfo.GetCultureInfo((string?)request["culture"] ?? "en-US");
        var result = SleepWindowEdit.OnDone((string?)request["start"], (string?)request["end"],
            Minutes(request["savedStart"]), Minutes(request["savedEnd"]), culture);
        return new JsonObject
        {
            ["outcome"] = result.Outcome.ToString(),
            ["start"] = (int)result.Start.TotalMinutes,
            ["end"] = (int)result.End.TotalMinutes,
            ["message"] = result.Message,
            ["problem"] = SleepWindowEdit.Problem((string?)request["start"], (string?)request["end"], out _, out _, culture),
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

    /// <summary>Whether a refused schedule action is reported, in what words, and what happens to it later.</summary>
    private static JsonNode ScheduleRefusalRules(JsonObject request)
    {
        bool Flag(string name) => (bool?)request[name] ?? false;

        var reason = ScheduleRefusal.Why(Flag("gated"), Flag("sprintRunning"), Flag("onBreak"), Flag("openAppsQuestion"));
        var kind = Enum.Parse<ScheduleActionKind>((string?)request["kind"] ?? "Start");
        var startLocal = LocalTime(request["startLocal"] ?? "2026-11-18T17:00:00");
        var culture = CultureInfo.GetCultureInfo((string?)request["culture"] ?? "en-US");
        var startUtc = Epoch;
        var nowUtc = Epoch.AddMinutes((double?)request["minutesSinceStart"] ?? 0);

        return new JsonObject
        {
            ["reason"] = reason.ToString(),
            ["reported"] = ScheduleRefusal.IsReported(kind, reason, Flag("cardWasShown")),
            ["title"] = ScheduleRefusal.Title,
            ["sentence"] = ScheduleRefusal.Sentence((string?)request["template"] ?? "Homework evening",
                                                    startLocal, reason, culture),
            ["next"] = ScheduleRefusal.Next((bool?)request["stillWanted"] ?? true, Flag("busy"), startUtc, nowUtc).ToString(),
            ["lateWindowMinutes"] = SchedulePlanner.LateWindow.TotalMinutes,
        };
    }

    /// <summary>
    /// Reads a settings file's JSON as the app does, then reports the
    /// addresses in force and what a save would write back. "moved" runs the
    /// override rule as a later build would, with a new default and this
    /// build's address among the earlier ones.
    /// </summary>
    private static JsonNode AppAddressRules(JsonObject request)
    {
        var settings = JsonSerializer.Deserialize<AppSettings>((string?)request["settingsJson"] ?? "{}") ?? new AppSettings();
        if ((string?)request["setServer"] is { } server) settings.LicenseServerUrl = server;
        if ((string?)request["setWebsite"] is { } website) settings.WebsiteUrl = website;

        var saved = JsonNode.Parse(JsonSerializer.Serialize(settings))!.AsObject();
        var reread = settings.Clone();

        var newDefault = (string?)request["newDefault"] ?? "https://license.example.test";
        var stored = (string?)request["stored"];
        return new JsonObject
        {
            ["server"] = settings.LicenseServerUrl,
            ["website"] = settings.WebsiteUrl,
            ["savedServer"] = saved.TryGetPropertyValue("LicenseServerUrl", out var s1) ? s1?.DeepClone() : null,
            ["savedWebsite"] = saved.TryGetPropertyValue("WebsiteUrl", out var s2) ? s2?.DeepClone() : null,
            ["savesServerKey"] = saved.ContainsKey("LicenseServerUrl"),
            ["savesWebsiteKey"] = saved.ContainsKey("WebsiteUrl"),
            ["rereadServer"] = reread.LicenseServerUrl,
            ["rereadWebsite"] = reread.WebsiteUrl,
            ["defaultServer"] = AppAddresses.LicenseServer,
            ["defaultWebsite"] = AppAddresses.Website,
            ["supportPage"] = AppAddresses.SupportPage(settings.WebsiteUrl),
            ["moved"] = AppAddresses.Effective(
                AppAddresses.AsOverride(stored, newDefault, new[] { AppAddresses.LicenseServer }), newDefault),
        };
    }

    private static ScreenRect? RectOf(JsonNode? node) =>
        node is JsonArray { Count: 4 } a
            ? new ScreenRect(Number(a[0]), Number(a[1]), Number(a[2]), Number(a[3]))
            : null;

    /// <summary>A JSON number, or NaN for null and "inf" / "nan" strings, which JSON cannot carry as numbers.</summary>
    private static double Number(JsonNode? node)
    {
        if (node is null) return double.NaN;
        if (node.GetValueKind() == JsonValueKind.String)
            return (string)node! == "inf" ? double.PositiveInfinity : double.NaN;
        return (double)node;
    }

    /// <summary>Where a saved window opens on the given work areas; "settings" reads the rectangle from a settings file.</summary>
    private static JsonNode WindowPlacementRules(JsonObject request)
    {
        var saved = RectOf(request["saved"]);
        var maximized = false;
        if ((string?)request["settingsJson"] is { } json)
        {
            var settings = (JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings()).Clone();
            saved = WindowPlacement.FromSaved(settings.WindowLeft, settings.WindowTop,
                                              settings.WindowWidth, settings.WindowHeight);
            maximized = settings.WindowMaximized;
        }

        var areas = (request["workAreas"] as JsonArray ?? new JsonArray())
            .Select(RectOf).OfType<ScreenRect>().ToList();
        var place = WindowPlacement.Restore(saved, areas,
            (double?)request["minWidth"] ?? 800, (double?)request["minHeight"] ?? 540);

        return new JsonObject
        {
            ["place"] = place is { } p ? new JsonArray(p.Left, p.Top, p.Width, p.Height) : null,
            ["maximized"] = maximized,
        };
    }
}
