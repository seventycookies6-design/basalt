using System.Globalization;

namespace FlowShield.Models;

/// <summary>
/// How Basalt writes and reads a time and a date: the PC's own way (overhaul
/// item 20). Today wrote "ends 10:10 AM" while Plans, the sleep window and
/// Settings wrote "18:00" and "d MMM, HH:mm" whatever the PC was set to. Every
/// time or date shown to a person goes through here; log lines, file names and
/// exported data keep their fixed formats and do not.
///
/// The culture is a parameter only so tier 1 can ask for one by name; the app
/// passes none and gets <see cref="CultureInfo.CurrentCulture"/>, which
/// carries the formats the customer chose in Windows' regional settings.
/// </summary>
public static class TimeText
{
    private static CultureInfo Of(CultureInfo? culture) => culture ?? CultureInfo.CurrentCulture;

    /// <summary>"14:05" or "2:05 PM": the PC's short time.</summary>
    public static string Time(DateTime local, CultureInfo? culture = null) =>
        local.ToString("t", Of(culture));

    /// <summary>A time of day with no date, such as the sleep window's start: "22:00" or "10:00 PM".</summary>
    public static string Time(TimeSpan timeOfDay, CultureInfo? culture = null)
    {
        var minutes = Math.Clamp((int)timeOfDay.TotalMinutes, 0, 24 * 60 - 1);
        return Time(new DateTime(2000, 1, 1).AddMinutes(minutes), culture);
    }

    /// <summary>A minute of the day, as a schedule stores its start: 1020 is "17:00" or "5:00 PM".</summary>
    public static string Time(int minuteOfDay, CultureInfo? culture = null) =>
        Time(TimeSpan.FromMinutes(Math.Clamp(minuteOfDay, 0, 24 * 60 - 1)), culture);

    /// <summary>The PC's short date, year included: "14/11/2026" or "11/14/2026".</summary>
    public static string Date(DateTime local, CultureInfo? culture = null) =>
        local.ToString("d", Of(culture));

    /// <summary>"11/14/2026, 2:05 PM": the short date, then the short time.</summary>
    public static string DateAndTime(DateTime local, CultureInfo? culture = null) =>
        $"{Date(local, culture)}, {Time(local, culture)}";

    /// <summary>"17 November" or "November 17": the day and month in the PC's own order.</summary>
    public static string DayAndMonth(DateTime local, CultureInfo? culture = null) =>
        local.ToString("M", Of(culture));

    /// <summary>
    /// A time as a text box holds it: <see cref="Time(TimeSpan, CultureInfo?)"/>
    /// with any no-break space (Windows puts a narrow one before AM and PM)
    /// made an ordinary space, so what is shown is what a keyboard types.
    /// </summary>
    public static string Typed(TimeSpan timeOfDay, CultureInfo? culture = null) =>
        Plain(Time(timeOfDay, culture));

    private static string Plain(string text) => text.Replace(' ', ' ').Replace(' ', ' ');

    /// <summary>
    /// Reads a typed time of day. Accepts the PC's own format ("10:30 PM" on a
    /// 12-hour PC, "22.30" where the PC writes it so) and always 24-hour
    /// "22:30", plus the short forms people type: "2230", "10pm". Something
    /// that reads as a date ("14/11/2026") is not a time.
    /// </summary>
    public static bool TryParseTime(string? input, out TimeSpan value, CultureInfo? culture = null)
    {
        value = default;
        var s = Plain(input ?? "").Trim();
        if (s.Length == 0) return false;

        string[] formats = { @"h\:mm", @"hh\:mm", "hhmm" };
        if (TimeSpan.TryParseExact(s, formats, CultureInfo.InvariantCulture, out value))
        {
            if (value >= TimeSpan.Zero && value < TimeSpan.FromDays(1)) return true;
            value = default;
            return false;
        }

        // The PC's own pattern first: a general parse reads fr-CA's "22 h 30"
        // as 22:00.
        var own = Of(culture);
        if (DateTime.TryParseExact(s, Plain(own.DateTimeFormat.ShortTimePattern), own,
                DateTimeStyles.NoCurrentDateDefault | DateTimeStyles.AllowWhiteSpaces, out var exact))
        {
            value = new TimeSpan(exact.Hour, exact.Minute, 0);
            return true;
        }

        foreach (var c in new[] { own, CultureInfo.InvariantCulture })
        {
            // NoCurrentDateDefault leaves the date at year 1 when only a time
            // was typed, which is how a date is told from a time.
            if (DateTime.TryParse(s, c, DateTimeStyles.NoCurrentDateDefault, out var dt)
                && dt.Date == DateTime.MinValue.Date)
            {
                value = new TimeSpan(dt.Hour, dt.Minute, 0);
                return true;
            }
        }
        value = default;
        return false;
    }

    /// <summary>The caption under a typed time: "Type a time such as 10:00 PM."</summary>
    public static string Hint(TimeSpan example, CultureInfo? culture = null) =>
        $"Type a time such as {Typed(example, culture)}.";

    /// <summary>Why a typed time was refused, with an example in the PC's format.</summary>
    public static string NotATime(string? typed, TimeSpan example, CultureInfo? culture = null) =>
        $"\"{(typed ?? "").Trim()}\" isn't a valid time. Type it like {Typed(example, culture)}.";
}
