using System.Globalization;

namespace FlowShield.Models;

/// <summary>
/// Which file a log line belongs in and which old files go, kept apart from
/// the logger so tier 1 can run the rules. One file per local day, and
/// <see cref="KeepDays"/> days of them: enough to cover "it happened last
/// week" in a support email without the folder growing for ever.
/// </summary>
public static class LogFiles
{
    public const int KeepDays = 14;

    private const string Prefix = "flowshield-";
    private const string Suffix = ".log";
    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>"flowshield-2026-11-18.log" for any moment of that local day.</summary>
    public static string NameFor(DateTime local) =>
        Prefix + local.ToString(DateFormat, CultureInfo.InvariantCulture) + Suffix;

    /// <summary>The day a log file covers, or null for a file that is not one of ours.</summary>
    public static DateTime? DayOf(string fileName)
    {
        if (!fileName.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)
            || !fileName.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase))
            return null;

        var middle = fileName[Prefix.Length..^Suffix.Length];
        return DateTime.TryParseExact(middle, DateFormat, CultureInfo.InvariantCulture,
                                      DateTimeStyles.None, out var day)
            ? day
            : null;
    }

    /// <summary>
    /// True for one of our files whose day is more than <see cref="KeepDays"/>
    /// days before today. Anything else in the folder is left alone, and so is
    /// a file dated in the future (a clock that was set forward and back).
    /// </summary>
    public static bool IsExpired(string fileName, DateTime todayLocal) =>
        DayOf(fileName) is { } day && (todayLocal.Date - day).TotalDays > KeepDays;

    /// <summary>The names to delete out of a folder listing.</summary>
    public static IReadOnlyList<string> Expired(IEnumerable<string> fileNames, DateTime todayLocal) =>
        fileNames.Where(name => IsExpired(name, todayLocal)).ToList();

    /// <summary>
    /// The text logged for an exception: type, message, every inner
    /// exception and the stack, which is what <c>ToString</c> gives. The log
    /// used to hold the type and message only, so a report of "it crashed"
    /// could not be traced to a line.
    /// </summary>
    public static string Describe(Exception ex) => ex.ToString();
}
