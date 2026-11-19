using System.Globalization;
using System.Text.Json.Nodes;
using FlowShield.Models;

namespace FlowShield.ModelProbe;

/// <summary>The copy pass (overhaul item 21): sentences that were untrue as written.</summary>
internal static partial class Commands
{
    private static JsonNode? CopyAreaCommands(string cmd, JsonObject request) => cmd switch
    {
        "shell-copy" => ShellCopyRules(request),
        _ => null,
    };

    private static JsonNode ShellCopyRules(JsonObject request)
    {
        var culture = CultureInfo.GetCultureInfo((string?)request["culture"] ?? "en-US");
        var now = DateTime.Parse((string?)request["now"] ?? "2026-11-19T09:00:00", CultureInfo.InvariantCulture);
        var ends = DateTime.Parse((string?)request["trialEnds"] ?? "2026-11-19T18:05:00", CultureInfo.InvariantCulture);
        return new JsonObject
        {
            ["closed_to_tray"] = ShellCopy.ClosedToTray((bool?)request["sprintRunning"] ?? false,
                                                        (bool?)request["sleepWindowOpen"] ?? false),
            ["trial_ending"] = ShellCopy.TrialEndingTitle(ends, now, culture),
            ["sprint_complete"] = ShellCopy.SprintComplete((int?)request["minutes"] ?? 45,
                                                           (double?)request["momentum"] ?? 196.0),
            ["delete_seat_line"] = ShellCopy.DeleteWillTryToFreeSeat,
            ["seat_released"] = ShellCopy.SeatAfterDelete(true),
            ["seat_not_released"] = ShellCopy.SeatAfterDelete(false),
            ["keep_sleep_window"] = Pricing.KeepSleepShield,
            ["data_loss_warning"] = LegalTerms.DataLossWarning,
            ["apps_on_blocklist"] = BlocklistCopy.AppsOnShield(3),
            ["cancelled_caption"] = RingCaption.Cancelled,
        };
    }
}
