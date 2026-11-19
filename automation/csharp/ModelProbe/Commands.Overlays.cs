using System.Text.Json.Nodes;
using FlowShield.Models;

namespace FlowShield.ModelProbe;

/// <summary>
/// Basalt's small windows over other apps: the on-screen band (overhaul item
/// 24) and the mini timer (item 23). Their words and rules, run for real.
/// </summary>
internal static partial class Commands
{
    private static JsonNode? OverlaysAreaCommands(string cmd, JsonObject request) => cmd switch
    {
        "notice-band-copy" => NoticeBandWords(request),
        "notice-band-notification" => NoticeBandForNotification(request),
        "notice-band-countdown" => NoticeBandCountdownRules(request),
        "notice-band-rules" => NoticeBandRules(request),
        _ => null,
    };

    private static JsonNode? BandJson(NoticeBandRequest? band) => band is null
        ? null
        : new JsonObject
        {
            ["kind"] = band.Kind.ToString(),
            ["text"] = band.Text,
            ["app"] = band.AppName,
            ["process"] = band.ProcessName,
            ["graceSeconds"] = band.Grace.TotalSeconds,
        };

    /// <summary>{"name", "seconds", "minutesFocused", "cycleLabel"} -> every line the band can say.</summary>
    private static JsonNode NoticeBandWords(JsonObject request)
    {
        var name = (string?)request["name"] ?? "Discord";
        return new JsonObject
        {
            ["closing"] = NoticeBandCopy.Closing(name, (int?)request["seconds"] ?? 10),
            ["closingNow"] = NoticeBandCopy.ClosingNow(name),
            ["closed"] = NoticeBandCopy.Closed(name),
            ["couldNotClose"] = NoticeBandCopy.CouldNotClose(name),
            ["toastCouldNotClose"] = CloseAttempt.Message(name),
            ["sprintComplete"] = NoticeBandCopy.SprintComplete((string?)request["minutesFocused"] ?? ""),
            ["breakOver"] = NoticeBandCopy.BreakOver((string?)request["cycleLabel"] ?? ""),
            ["switchCaption"] = NoticeBandCopy.SwitchCaption,
            ["width"] = NoticeBandPolicy.Width,
        };
    }

    /// <summary>
    /// {"kind", "title", "sprintJustEnded", "minutesFocused", "cycleLabel"} ->
    /// the band a notification brings with it, or null when it has none.
    /// </summary>
    private static JsonNode NoticeBandForNotification(JsonObject request)
    {
        var kind = Enum.Parse<NotificationKind>((string)request["kind"]!);
        var band = NoticeBandPolicy.ForNotification(kind,
            (string?)request["title"] ?? "",
            (bool?)request["sprintJustEnded"] ?? false,
            (string?)request["minutesFocused"] ?? "",
            (string?)request["cycleLabel"] ?? "");
        return new JsonObject { ["band"] = BandJson(band), ["pausedTitle"] = BreakCopy.PausedTitle };
    }

    /// <summary>{"leftMs", "appRunning", "enforcing"} -> where the countdown stands and the seconds it shows.</summary>
    private static JsonNode NoticeBandCountdownRules(JsonObject request)
    {
        var left = TimeSpan.FromMilliseconds((double)request["leftMs"]!);
        return new JsonObject
        {
            ["phase"] = NoticeBandPolicy.Countdown(left,
                (bool?)request["appRunning"] ?? true, (bool?)request["enforcing"] ?? true).ToString(),
            ["seconds"] = NoticeBandPolicy.SecondsLeft(left),
            ["finishingLimitSeconds"] = NoticeBandPolicy.FinishingLimit.TotalSeconds,
        };
    }

    private static NoticeBandRequest? BandOf(JsonNode? node)
    {
        if (node is not JsonObject band) return null;
        var kind = Enum.Parse<NoticeBandKind>((string)band["kind"]!);
        var app = (string?)band["app"] ?? "";
        return kind switch
        {
            NoticeBandKind.AppClosing => NoticeBandPolicy.Closing(app, app, GracefulClose.Grace),
            NoticeBandKind.AppClosed => NoticeBandPolicy.Closed(app, app),
            NoticeBandKind.CouldNotClose => NoticeBandPolicy.CouldNotClose(app, app),
            _ => new NoticeBandRequest(kind, ""),
        };
    }

    /// <summary>
    /// {"shown"?: {"kind", "app"}, "incoming": {"kind", "app"}, "switchOn", "softNoticeUp"} ->
    /// whether the newer message takes the band, which screen it uses, and how
    /// long each kind stays.
    /// </summary>
    private static JsonNode NoticeBandRules(JsonObject request)
    {
        var shown = BandOf(request["shown"]);
        var incoming = BandOf(request["incoming"]) ?? new NoticeBandRequest(NoticeBandKind.BreakOver, "");
        var stays = new JsonObject();
        foreach (var kind in Enum.GetValues<NoticeBandKind>())
            stays[kind.ToString()] = NoticeBandPolicy.Stay(kind).TotalSeconds;

        return new JsonObject
        {
            ["shouldShow"] = NoticeBandPolicy.ShouldShow(
                (bool?)request["switchOn"] ?? true, (bool?)request["softNoticeUp"] ?? false),
            ["replaces"] = NoticeBandPolicy.Replaces(shown, incoming),
            ["keepsScreen"] = NoticeBandPolicy.KeepsScreen(shown, incoming),
            ["usesPrimaryScreen"] = NoticeBandPolicy.UsesPrimaryScreen(incoming.Kind),
            ["incoming"] = BandJson(incoming),
            ["staySeconds"] = stays,
            ["defaultOn"] = new AppSettings().ShowNoticesOnScreen,
        };
    }
}
