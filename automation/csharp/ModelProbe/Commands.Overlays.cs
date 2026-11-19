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
        "mini-timer-state" => MiniTimerStates(request),
        "mini-timer-place" => MiniTimerPlace(request),
        "mini-timer-copy" => MiniTimerWords(request),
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

    private static JsonObject MiniStateJson(MiniTimerState state) => new()
    {
        ["open"] = state.Open,
        ["byItself"] = state.ByItself,
        ["dismissed"] = state.Dismissed,
    };

    /// <summary>
    /// {"steps": [{"op": "refresh", "sprint", "break", "away", "switch"} | {"op": "ask", "sprint", "break"} |
    /// {"op": "dismiss"}]} -> the mini timer's state after each step, starting closed.
    /// </summary>
    private static JsonNode MiniTimerStates(JsonObject request)
    {
        var state = MiniTimerState.Closed;
        var after = new JsonArray();
        foreach (var node in request["steps"] as JsonArray ?? new JsonArray())
        {
            var step = node!.AsObject();
            var sprint = (bool?)step["sprint"] ?? false;
            var onBreak = (bool?)step["break"] ?? false;
            state = (string)step["op"]! switch
            {
                "refresh" => state.Refresh(sprint, onBreak, (bool?)step["away"] ?? false, (bool?)step["switch"] ?? true),
                "ask" => state.Ask(sprint, onBreak),
                "dismiss" => state.Dismiss(),
                var op => throw new ArgumentException($"unknown mini timer step '{op}'"),
            };
            after.Add(MiniStateJson(state));
        }
        return new JsonObject { ["after"] = after };
    }

    /// <summary>
    /// {"savedLeft"?, "savedTop"?, "size": [w, h], "primary": rect, "workAreas": [rect], "gap"?} ->
    /// the corner the mini timer opens at, or null. Rectangles are [left, top, width, height].
    /// </summary>
    private static JsonNode MiniTimerPlace(JsonObject request)
    {
        // Null is "never moved"; "inf" and "nan" are a damaged settings file (see Number).
        static double? Saved(JsonNode? node) => node is null ? null : Number(node);

        var size = request["size"] as JsonArray;
        var card = new ScreenRect(0, 0,
            Saved(size?[0]) ?? MiniTimerPlacement.Width, Saved(size?[1]) ?? MiniTimerPlacement.Height);
        var areas = (request["workAreas"] as JsonArray ?? new JsonArray())
            .Select(RectOf).OfType<ScreenRect>().ToList();
        var primary = RectOf(request["primary"]) ?? default;
        var place = MiniTimerPlacement.Place(Saved(request["savedLeft"]), Saved(request["savedTop"]), card,
            primary, areas, Saved(request["gap"]) ?? MiniTimerPlacement.CornerGap);

        var settings = new AppSettings();
        return new JsonObject
        {
            ["place"] = place is { } p ? new JsonArray(p.Left, p.Top, p.Width, p.Height) : null,
            ["width"] = MiniTimerPlacement.Width,
            ["height"] = MiniTimerPlacement.Height,
            ["savedByDefault"] = settings.MiniTimerLeft is not null || settings.MiniTimerTop is not null,
        };
    }

    /// <summary>{"onBreak", "shield", "plan", "remainingSeconds"} -> what the mini timer says, and its labels.</summary>
    private static JsonNode MiniTimerWords(JsonObject request)
    {
        var onBreak = (bool?)request["onBreak"] ?? false;
        var shield = Enum.Parse<ShieldLevel>((string?)request["shield"] ?? "Firm");
        var remaining = TimeSpan.FromSeconds((double?)request["remainingSeconds"] ?? 1500);
        return new JsonObject
        {
            ["title"] = MiniTimerCopy.Title(onBreak, shield),
            ["planLine"] = MiniTimerCopy.PlanLine(onBreak, (string?)request["plan"]),
            ["countdownName"] = MiniTimerCopy.CountdownName(onBreak, remaining),
            ["openLabel"] = MiniTimerCopy.OpenLabel,
            ["switchLabel"] = MiniTimerCopy.SwitchLabel,
            ["switchCaption"] = MiniTimerCopy.SwitchCaption,
            ["openBasalt"] = MiniTimerCopy.OpenBasalt,
            ["hide"] = MiniTimerCopy.Hide,
            ["switchOnByDefault"] = new AppSettings().ShowMiniTimerWhenAway,
        };
    }
}
