using System.Globalization;

namespace FlowShield.Models;

/// <summary>What reading the settings file came to.</summary>
public enum SettingsLoadOutcome
{
    /// <summary>No settings file yet: a first launch, or after Delete everything.</summary>
    NoFile,

    /// <summary>The settings file was read.</summary>
    Loaded,

    /// <summary>The settings file could not be read; an earlier copy was used.</summary>
    RestoredFromBackup,

    /// <summary>The settings file could not be read and no earlier copy could be either.</summary>
    StartedFresh,
}

/// <summary>
/// What <c>SettingsService.Load</c> found, kept so the app can say so.
///
/// Before the overhaul a failed read moved the file aside and carried on with
/// defaults, in silence: the license key, every sprint and every blocklist
/// gone, and the terms gate and the welcome shown again as if nothing had
/// happened. Now an earlier copy is restored when one can be read, and either
/// way the customer is told what happened and where the unreadable file is.
/// </summary>
public sealed record SettingsLoadReport(
    SettingsLoadOutcome Outcome,
    DateTime? RestoredCopyWrittenUtc = null,
    string? KeptUnreadableFile = null,
    string? Reason = null)
{
    /// <summary>True when the customer should be told something.</summary>
    public bool NeedsNotice =>
        Outcome is SettingsLoadOutcome.RestoredFromBackup or SettingsLoadOutcome.StartedFresh;
}

/// <summary>One copy of the settings file that can be restored.</summary>
public sealed record SettingsBackup(string Path, DateTime WrittenUtc, bool IsLastSave);

/// <summary>The words for a settings recovery. Pure, so tier 1 can read them.</summary>
public static class SettingsRecoveryCopy
{
    public static string Title(SettingsLoadReport report) => report.Outcome switch
    {
        SettingsLoadOutcome.RestoredFromBackup => "Basalt restored a backup",
        SettingsLoadOutcome.StartedFresh => "Basalt could not read its settings",
        _ => "",
    };

    /// <summary>
    /// States what happened, what is missing and what to do, in that order.
    /// Never blames, never alarms (DESIGN_SYSTEM.md, "Kind, never guilty").
    /// </summary>
    public static string Body(SettingsLoadReport report, DateTime nowLocal, CultureInfo? culture = null)
    {
        switch (report.Outcome)
        {
            case SettingsLoadOutcome.RestoredFromBackup:
            {
                var when = report.RestoredCopyWrittenUtc is { } utc
                    ? $"the copy saved {When(utc.ToLocalTime(), nowLocal, culture)}"
                    : "its most recent backup";
                return $"The settings file could not be read, so Basalt went back to {when}. "
                     + "Sprints and changes made after that are missing. "
                     + KeptLine(report);
            }
            case SettingsLoadOutcome.StartedFresh:
                return "The settings file could not be read and there was no backup Basalt could read either, "
                     + "so it started fresh. If you bought Basalt, your license is still valid: "
                     + "enter the key again in Settings. "
                     + KeptLine(report);
            default:
                return "";
        }
    }

    private static string KeptLine(SettingsLoadReport report) =>
        report.KeptUnreadableFile is null
            ? ""
            : "The unreadable file was kept in Basalt's data folder.";

    /// <summary>"today at 14:02", "yesterday at 09:30", "on 17 November at 14:02" (or "on November 17 at 2:02 PM"), as the PC writes them.</summary>
    public static string When(DateTime local, DateTime nowLocal, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        var time = TimeText.Time(local, culture);
        var days = (nowLocal.Date - local.Date).Days;
        return days switch
        {
            0 => $"today at {time}",
            1 => $"yesterday at {time}",
            _ => $"on {TimeText.DayAndMonth(local, culture)} at {time}",
        };
    }

    /// <summary>The row label for a backup in Settings: "Yesterday at 09:30" or "17 November at 14:02".</summary>
    public static string BackupLabel(SettingsBackup backup, DateTime nowLocal, CultureInfo? culture = null)
    {
        var text = When(backup.WrittenUtc.ToLocalTime(), nowLocal, culture);
        if (text.StartsWith("on ", StringComparison.Ordinal)) text = text[3..];
        text = char.ToUpper(text[0], culture ?? CultureInfo.CurrentCulture) + text[1..];
        return backup.IsLastSave ? $"{text} (the save before the latest)" : text;
    }

    /// <summary>The question asked before a restore replaces what is there now.</summary>
    public static string RestoreQuestion(SettingsBackup backup, DateTime nowLocal, CultureInfo? culture = null) =>
        $"Go back to the copy saved {When(backup.WrittenUtc.ToLocalTime(), nowLocal, culture)}? "
        + "Sprints and changes made after that will be replaced, and Basalt will restart.";
}
