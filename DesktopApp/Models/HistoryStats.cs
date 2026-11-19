using System.Globalization;

namespace FlowShield.Models;

/// <summary>
/// Everything the History page counts (launch checklist F16, roadmap 3.1 and
/// 3.6): the current week's figures and the focus-minutes heatmap.
///
/// Nothing new is recorded to draw any of it. Sprints have been written to
/// <see cref="AppSettings.Sessions"/> since F3, so the whole page is a
/// projection of what is already on disk — the same choice
/// <see cref="MomentumTrend"/> made, and for the same reason: a stored weekly
/// roll-up would start the day this shipped and could disagree with the
/// sessions it claims to summarise. The turned-back count added in 1.0.10
/// follows the same rule: it is saved on each sprint and summed here.
///
/// Deliberately free of any UI, clock or file system. The rules below are the
/// ones tier 1 pins by reading this file, so they live here rather than in the
/// view model.
/// </summary>
public static class HistoryStats
{
    // ------------------------------------------------------- week boundaries

    /// <summary>
    /// The Monday that starts the week <paramref name="localDay"/> falls in, at
    /// midnight local time.
    ///
    /// Monday-first is fixed rather than taken from the current culture: the
    /// week label, the figures and the heatmap's rows must agree with each
    /// other, and a customer who changes their regional format should not see
    /// last week's hours move. Sunday is the awkward case — .NET's
    /// <see cref="DayOfWeek"/> numbers it 0, so it needs the full six days back.
    /// </summary>
    public static DateTime WeekStart(DateTime localDay)
    {
        var day = localDay.Date;
        var back = day.DayOfWeek == DayOfWeek.Sunday ? 6 : (int)day.DayOfWeek - 1;
        return day.AddDays(-back);
    }

    /// <summary>The Sunday that ends that week, as a date (inclusive).</summary>
    public static DateTime WeekEnd(DateTime localDay) => WeekStart(localDay).AddDays(6);

    /// <summary>The local calendar day a sprint belongs to: the day it started.</summary>
    /// <remarks>
    /// Local, not UTC, and the start rather than the end: a sprint begun at
    /// 11:30pm belongs to the evening the customer remembers, not to tomorrow.
    /// <see cref="JournalExport.InRange"/> already groups exports this way.
    /// </remarks>
    public static DateTime DayOf(FocusSession session) => session.StartedUtc.ToLocalTime().Date;

    // ------------------------------------------------------------- this week

    /// <summary>One week's figures, as the cards at the top of History show them.</summary>
    /// <param name="TurnedBack">
    /// Times the Soft notice was answered with Close or Back to work (1.0.10).
    /// A sprint saved before then has no count and adds nothing.
    /// </param>
    public readonly record struct Week(
        DateTime Start,
        DateTime End,
        double FocusMinutes,
        int SprintsCompleted,
        int Distractions,
        int TurnedBack);

    /// <summary>
    /// The week containing <paramref name="nowLocal"/>.
    ///
    /// Focus minutes are the minutes sprints actually ran, whatever their
    /// outcome, which is the same sum the Today card shows for one day — a
    /// sprint ended after 20 of its 25 minutes really was 20 minutes of focus,
    /// and counting only finished ones would make the week's hours disagree
    /// with today's. "Sprints completed" counts only the finished ones, because
    /// that is what it says.
    /// </summary>
    public static Week ForWeek(IEnumerable<FocusSession> sessions, DateTime nowLocal)
    {
        var start = WeekStart(nowLocal);
        var end = WeekEnd(nowLocal);

        var inWeek = sessions
            .Where(s => DayOf(s) >= start && DayOf(s) <= end)
            .ToList();

        return new Week(
            start,
            end,
            Math.Round(inWeek.Sum(s => s.ActualMinutes), 1),
            inWeek.Count(s => s.Completed),
            inWeek.Sum(s => s.BlocksEnforced),
            inWeek.Sum(s => s.TurnedBack));
    }

    // ------------------------------------------------------- any other week

    /// <summary>
    /// The week <paramref name="weeksBack"/> weeks before the one containing
    /// <paramref name="nowLocal"/> (item 26): 0 is this week, 1 is last week.
    /// The same figures by the same rules as <see cref="ForWeek"/>, so a week
    /// reads the same whether it is looked at while it runs or a year later.
    /// A negative number is this week: History never shows a week that has
    /// not started.
    /// </summary>
    public static Week ForWeekBack(IEnumerable<FocusSession> sessions, DateTime nowLocal, int weeksBack) =>
        ForWeek(sessions, WeekStart(nowLocal).AddDays(-7 * Math.Max(0, weeksBack)));

    /// <summary>
    /// How many weeks back the week of the first stored sprint is: the furthest
    /// Previous week goes, because every week before it is empty. 0 with no
    /// sprints, or when the first one is this week (or, on a PC whose clock
    /// was put back, after it).
    /// </summary>
    public static int WeeksBackToFirst(IEnumerable<FocusSession> sessions, DateTime nowLocal)
    {
        DateTime? first = null;
        foreach (var s in sessions)
        {
            var day = DayOf(s);
            if (first is null || day < first) first = day;
        }
        if (first is null) return 0;
        var weeks = (WeekStart(nowLocal) - WeekStart(first.Value)).Days / 7;
        return Math.Max(0, weeks);
    }

    /// <summary>What the week being shown is called: "This week", "Last week", "3 weeks ago".</summary>
    public static string WeekTitle(int weeksBack) => weeksBack switch
    {
        <= 0 => "This week",
        1 => "Last week",
        _ => $"{weeksBack} weeks ago",
    };

    // -------------------------------------------------------------- all time

    /// <summary>The whole record in four figures (item 26).</summary>
    /// <param name="FocusMinutes">Minutes every sprint actually ran, whatever its outcome.</param>
    /// <param name="SprintsCompleted">Finished sprints only.</param>
    /// <param name="FirstDay">The local day of the first sprint, or null with none.</param>
    /// <param name="BestWeekStart">The Monday of the week with the most focus minutes, or null with none.</param>
    /// <param name="BestWeekMinutes">That week's focus minutes.</param>
    public readonly record struct AllTime(
        double FocusMinutes,
        int SprintsCompleted,
        DateTime? FirstDay,
        DateTime? BestWeekStart,
        double BestWeekMinutes);

    /// <summary>
    /// Every stored sprint, added up by the rules <see cref="ForWeek"/> uses:
    /// minutes count whatever the outcome, "completed" counts finished sprints,
    /// and a sprint belongs to the Monday-to-Sunday week of the local day it
    /// started. So the best week here is always a week Previous week can show
    /// with the same hours.
    ///
    /// Two weeks with the same minutes: the earlier one stays the best, because
    /// a record is beaten, not matched. A history whose sprints all ran for no
    /// time at all has no best week.
    /// </summary>
    public static AllTime Overall(IEnumerable<FocusSession> sessions)
    {
        var all = sessions.ToList();
        if (all.Count == 0) return new AllTime(0, 0, null, null, 0);

        var best = all
            .GroupBy(s => WeekStart(DayOf(s)))
            .Select(g => (Start: g.Key, Minutes: Math.Round(g.Sum(s => s.ActualMinutes), 1)))
            .Where(w => w.Minutes > 0)
            .OrderByDescending(w => w.Minutes)
            .ThenBy(w => w.Start)
            .Select(w => ((DateTime Start, double Minutes)?)w)
            .FirstOrDefault();

        return new AllTime(
            Math.Round(all.Sum(s => s.ActualMinutes), 1),
            all.Count(s => s.Completed),
            all.Min(DayOf),
            best?.Start,
            best?.Minutes ?? 0);
    }

    /// <summary>Minutes as the page writes hours: one decimal, in the PC's number format.</summary>
    public static string Hours(double minutes, CultureInfo? culture = null) =>
        (minutes / 60).ToString("0.0", culture ?? CultureInfo.CurrentCulture);

    /// <summary>
    /// "All time: 42.5 hours focused and 96 sprints completed since 14/03/2026."
    /// Empty with no sprints, which hides the line.
    /// </summary>
    public static string AllTimeText(AllTime all, CultureInfo? culture = null)
    {
        if (all.FirstDay is not { } first) return "";
        var c = culture ?? CultureInfo.CurrentCulture;
        var sprints = all.SprintsCompleted == 1
            ? "1 sprint completed"
            : $"{all.SprintsCompleted.ToString("N0", c)} sprints completed";
        return $"All time: {Hours(all.FocusMinutes, c)} hours focused and {sprints} "
            + $"since {HistoryDates.Date(first, c)}.";
    }

    /// <summary>
    /// "Best week so far: 9.5 hours, 12 Oct – 18 Oct." Empty until a week has
    /// any focus time in it.
    /// </summary>
    public static string BestWeekText(AllTime all, DateTime nowLocal, CultureInfo? culture = null)
    {
        if (all.BestWeekStart is not { } start) return "";
        return $"Best week so far: {Hours(all.BestWeekMinutes, culture)} hours, "
            + $"{HistoryDates.Range(start, start.AddDays(6), nowLocal, culture)}.";
    }

    /// <summary>
    /// "Turned back 4 times", for the summary card and History alike, or an
    /// empty string at zero so both hide the line rather than print a zero.
    /// </summary>
    public static string TurnedBackText(int n) =>
        n <= 0 ? "" : n == 1 ? "Turned back 1 time" : $"Turned back {n} times";

    // --------------------------------------------------------------- heatmap

    /// <summary>Days the heatmap covers.</summary>
    public const int HeatmapDays = 30;

    /// <summary>Colour steps, `surface-2` through `primary` (DESIGN_SYSTEM.md §7).</summary>
    public const int Steps = 5;

    /// <summary>One day of the heatmap.</summary>
    /// <param name="Day">The local date.</param>
    /// <param name="Minutes">Focus minutes on it, rounded.</param>
    /// <param name="Step">0 for nothing at all, then 1–4 by share of the busiest day.</param>
    public readonly record struct Cell(DateTime Day, int Minutes, int Step);

    /// <summary>
    /// The last <paramref name="days"/> days, oldest first, always exactly that
    /// many cells so the grid never changes shape.
    /// </summary>
    public static IReadOnlyList<Cell> Heatmap(
        IEnumerable<FocusSession> sessions, DateTime todayLocal, int days = HeatmapDays)
    {
        var start = todayLocal.Date.AddDays(-(days - 1));

        var byDay = sessions
            .Where(s => DayOf(s) >= start && DayOf(s) <= todayLocal.Date)
            .GroupBy(DayOf)
            .ToDictionary(g => g.Key, g => (int)Math.Round(g.Sum(s => s.ActualMinutes)));

        var peak = byDay.Count == 0 ? 0 : byDay.Values.Max();

        var cells = new List<Cell>(days);
        for (var i = 0; i < days; i++)
        {
            var day = start.AddDays(i);
            var minutes = byDay.TryGetValue(day, out var m) ? m : 0;
            cells.Add(new Cell(day, minutes, Step(minutes, peak)));
        }
        return cells;
    }

    /// <summary>
    /// Which of the five steps a day's minutes fall in.
    ///
    /// Scaled against the window's own busiest day rather than a fixed minute
    /// count: a customer doing 25-minute sprints and one doing three hours a day
    /// should both see a readable range instead of one flat block. Step 0 means
    /// *no* focus at all, so one minute is always visibly different from none,
    /// and the remaining four steps split the rest evenly.
    /// </summary>
    public static int Step(int minutes, int peak)
    {
        if (minutes <= 0) return 0;
        if (peak <= 0) return 1;
        var share = Math.Ceiling(minutes / (double)peak * (Steps - 1));
        return Math.Clamp((int)share, 1, Steps - 1);
    }

    /// <summary>
    /// The heatmap's column headings (#434): the weekday of each of its first
    /// seven cells. Seven cells to a row, so every column is one weekday, but
    /// which one depends on the day the window starts; the headings follow it
    /// rather than assuming Monday. Part A: calendars have weekday labels.
    /// </summary>
    public static IReadOnlyList<string> WeekdayLabels(IReadOnlyList<Cell> cells) =>
        cells.Take(7).Select(c => c.Day.ToString("ddd")).ToList();

    // ---------------------------------------------------- momentum this week

    /// <summary>
    /// How far momentum moved this week (#434): the replayed score now, less
    /// the score at the end of the Sunday before the week began. Both ends
    /// come from <see cref="MomentumTrend.Points"/>, the replay Today's line
    /// is drawn from, so the change and the line can never disagree.
    /// </summary>
    public static int MomentumChangeThisWeek(AppSettings settings, DateTime nowLocal)
    {
        // One point for the day before the week, then one per day so far.
        var days = (nowLocal.Date - WeekStart(nowLocal)).Days + 2;
        var points = MomentumTrend.Points(settings, nowLocal, days);
        return (int)Math.Round(points[^1].Score) - (int)Math.Round(points[0].Score);
    }

    /// <summary>
    /// The change in words, kind about a drop (Part A, principle 5): "Up 12
    /// this week", "Down 6 this week. It recovers with your next sprint.",
    /// "No change this week".
    /// </summary>
    public static string MomentumWeekText(int change) => change switch
    {
        > 0 => $"Up {change} this week",
        < 0 => $"Down {-change} this week. It recovers with your next sprint.",
        _ => "No change this week",
    };

    // -------------------------------------------------- the most-blocked app

    /// <summary>
    /// The blocklist entry the shield has stepped in over most often, or an
    /// empty string when nothing has been blocked yet.
    ///
    /// This one figure cannot come from the sessions: a sprint records *how
    /// many* distractions it caught, never which app they were, and adding a
    /// per-app-per-sprint tally would be new stored data for one line of text.
    /// So it is the running count Basalt already keeps per blocklist entry,
    /// and History labels it as the whole time you have been blocking, not as
    /// this week.
    ///
    /// Ties break on the display name, case-insensitively, so the card shows
    /// the same app every time it is drawn instead of whichever happened to be
    /// first in the list.
    /// </summary>
    public static string MostBlocked(IEnumerable<BlockedApp> apps) =>
        apps
            .Where(a => a.BlockCount > 0)
            .OrderByDescending(a => a.BlockCount)
            .ThenBy(a => a.DisplayName, StringComparer.OrdinalIgnoreCase)
            .Select(a => a.DisplayName)
            .FirstOrDefault() ?? "";
}

/// <summary>
/// How History writes a day, a time and a range of days: in the PC's own
/// format (overhaul item 26). Every date and time on the page goes through
/// here, so none of it is a hard-coded "d MMM" or a 24-hour "HH:mm" that reads
/// as foreign on a PC set to 2:05 PM and Nov 14.
///
/// The culture is a parameter only so tier 1 can ask for one by name; the app
/// always passes none and gets <see cref="CultureInfo.CurrentCulture"/>, which
/// carries the formats the customer chose in Windows' regional settings.
/// </summary>
public static class HistoryDates
{
    private static CultureInfo Of(CultureInfo? culture) => culture ?? CultureInfo.CurrentCulture;

    /// <summary>"14:05" or "2:05 PM": the PC's short time.</summary>
    public static string Time(DateTime local, CultureInfo? culture = null) =>
        local.ToString("t", Of(culture));

    /// <summary>The PC's short date, year included: "14/11/2026" or "11/14/2026".</summary>
    public static string Date(DateTime local, CultureInfo? culture = null) =>
        local.ToString("d", Of(culture));

    /// <summary>"Sat": the weekday, abbreviated in the PC's language.</summary>
    public static string Weekday(DateTime local, CultureInfo? culture = null) =>
        local.ToString("ddd", Of(culture));

    /// <summary>
    /// "14 Nov" or "Nov 14": the day and month in the PC's own order, with the
    /// month abbreviated. There is no standard pattern for that, so it is the
    /// culture's month-and-day pattern with the long month name shortened.
    /// </summary>
    public static string DayMonth(DateTime local, CultureInfo? culture = null)
    {
        var c = Of(culture);
        return local.ToString(c.DateTimeFormat.MonthDayPattern.Replace("MMMM", "MMM"), c);
    }

    /// <summary>
    /// "Sat 14 Nov" for a day in the year <paramref name="nowLocal"/> is in;
    /// a day in any other year is the short date with its year, since "Sat 14
    /// Nov" in a list that reaches back past January would not say which.
    /// </summary>
    public static string Day(DateTime local, DateTime nowLocal, CultureInfo? culture = null) =>
        local.Year == nowLocal.Year
            ? $"{Weekday(local, culture)} {DayMonth(local, culture)}"
            : $"{Weekday(local, culture)} {Date(local, culture)}";

    /// <summary>"Sat 14 Nov, 2:05 PM": a sprint's heading. A comma, not a middle dot (#434).</summary>
    public static string DayTime(DateTime local, DateTime nowLocal, CultureInfo? culture = null) =>
        $"{Day(local, nowLocal, culture)}, {Time(local, culture)}";

    /// <summary>
    /// "9 Nov – 15 Nov", or both short dates when either end is outside this
    /// year, so a week reached with Previous week says which year it was.
    /// </summary>
    public static string Range(DateTime startLocal, DateTime endLocal, DateTime nowLocal, CultureInfo? culture = null) =>
        startLocal.Year == nowLocal.Year && endLocal.Year == nowLocal.Year
            ? $"{DayMonth(startLocal, culture)} – {DayMonth(endLocal, culture)}"
            : $"{Date(startLocal, culture)} – {Date(endLocal, culture)}";
}
