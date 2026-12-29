using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using FlowShield.Infrastructure;
using FlowShield.Models;
using FlowShield.Services;

namespace FlowShield.ViewModels;


public partial class TodayViewModel
{
    // --------------------------------------------------------------- stats

    private int _sessionsToday;
    public int SessionsToday { get => _sessionsToday; private set => Set(ref _sessionsToday, value); }

    private int _focusMinutesToday;
    public int FocusMinutesToday { get => _focusMinutesToday; private set => Set(ref _focusMinutesToday, value); }

    private int _blocksToday;
    public int BlocksToday { get => _blocksToday; private set => Set(ref _blocksToday, value); }

    private string _momentumText = "0";
    public string MomentumText { get => _momentumText; private set => Set(ref _momentumText, value); }

    private string _streakText = "0 days";
    public string StreakText { get => _streakText; private set => Set(ref _streakText, value); }

    // ------------------------------------------------- momentum trend (F14)

    /// <summary>The chart's drawing area, in device-independent pixels.</summary>
    private const double TrendWidth = 250;
    private const double TrendHeight = 64;

    private System.Windows.Media.PointCollection _trendPoints = new();
    public System.Windows.Media.PointCollection TrendPoints
    {
        get => _trendPoints;
        private set => Set(ref _trendPoints, value);
    }

    private bool _trendVisible;
    /// <summary>
    /// Hidden until there is something to draw.
    ///
    /// Not "once a sprint exists": momentum only moves when a sprint is
    /// finished, so someone who has started a few and ended them all early has
    /// sessions but a score of zero. The line then sits exactly on the bottom
    /// gridline and the chart reads as broken rather than as "nothing yet".
    /// </summary>
    public bool TrendVisible { get => _trendVisible; private set => Set(ref _trendVisible, value); }

    private string _trendCeilingText = "";
    public string TrendCeilingText { get => _trendCeilingText; private set => Set(ref _trendCeilingText, value); }

    public string TrendRangeText => $"Last {MomentumTrend.Days} days";

    /// <summary>
    /// What the chart says, for anyone who cannot see it. A drawn line has no
    /// text, and naming the Polyline would not help — a shape is not surfaced
    /// to UI Automation either. This rides on a caption that is.
    /// </summary>
    public string TrendDescription =>
        $"Momentum over the last {MomentumTrend.Days} days, now {MomentumText}, {TrendCeilingText}";

    /// <summary>
    /// "How momentum works" opens History with the rule unfolded. The rule
    /// itself moved there in the Today declutter (#147): Today keeps the
    /// number, the streak and the line, and History is where you read back.
    /// </summary>
    private RelayCommand? _showMomentumRulesCommand;
    public RelayCommand ShowMomentumRulesCommand => _showMomentumRulesCommand ??= new RelayCommand(() =>
    {
        _main.History.ShowExplainer();
        _main.CurrentPage = AppPage.History;
    });

    /// <summary>
    /// Redraws the 30-day line.
    ///
    /// The y axis starts at zero and tops out at the highest point in the
    /// window, so the line always fills the box. Scaling to the visible peak
    /// rather than to a fixed ceiling is the honest choice for a score with no
    /// maximum — but it does mean the same shape can represent very different
    /// numbers, which is why the peak is printed beside it.
    /// </summary>
    private void RefreshTrend(DateTime today)
    {
        var points = MomentumTrend.Points(S, today);
        TrendVisible = points.Any(p => p.Score > 0);
        if (!TrendVisible) return;

        var ceiling = MomentumTrend.Ceiling(points);
        var step = points.Count > 1 ? TrendWidth / (points.Count - 1) : 0;

        var drawn = new System.Windows.Media.PointCollection(points.Count);
        for (var i = 0; i < points.Count; i++)
        {
            var y = TrendHeight - (points[i].Score / ceiling * TrendHeight);
            drawn.Add(new System.Windows.Point(i * step, y));
        }
        drawn.Freeze();

        TrendPoints = drawn;
        TrendCeilingText = $"peak {ceiling:0}";
        Raise(nameof(TrendDescription));
    }

    // ----------------------------------------------------------- daily goal

    /// <summary>
    /// Guards the settle-on-refresh save. The first call comes from the
    /// constructor, before the window exists; the result is recomputed
    /// identically on the next launch, so skipping that one write is safe.
    /// </summary>
    private bool _settledOnce;

    private bool _goalVisible;
    /// <summary>False when no goal is set, which hides the bar entirely (F15).</summary>
    public bool GoalVisible { get => _goalVisible; private set => Set(ref _goalVisible, value); }

    private string _goalProgressText = "";
    public string GoalProgressText { get => _goalProgressText; private set => Set(ref _goalProgressText, value); }

    private double _goalFraction;
    public double GoalFraction { get => _goalFraction; private set => Set(ref _goalFraction, value); }

    private bool _goalMetToday;
    public bool GoalMetToday { get => _goalMetToday; private set => Set(ref _goalMetToday, value); }

    private string _goalNoteText = "";
    /// <summary>"Goal met" or "Day off" beside the bar; empty while it's in progress.</summary>
    public string GoalNoteText { get => _goalNoteText; private set => Set(ref _goalNoteText, value); }


    public string TodayDate => _statsDay.ToString("dddd, MMMM d");

    /// <summary>The local day the stats on Today were last worked out for.</summary>
    private DateTime _statsDay;

    /// <summary>
    /// Works the stats out again once the local day has turned over (#290).
    /// Run on every scheduler tick: left open on Today across midnight,
    /// nothing else refreshes them, because re-selecting Today is no change
    /// of page, so yesterday's totals, goal and streak stayed up.
    /// </summary>
    public void RefreshStatsOnNewDay(DateTime nowUtc)
    {
        if (nowUtc.ToLocalTime().Date == _statsDay) return;
        _main.Schedule.RefreshWeek();
        RefreshStats();
    }

    public void RefreshStats()
    {
        var today = DateTime.Now.Date;
        _statsDay = today;
        Raise(nameof(TodayDate));
        var todays = S.Sessions.Where(s => s.StartedUtc.ToLocalTime().Date == today).ToList();

        SessionsToday = todays.Count(s => s.Completed);
        FocusMinutesToday = (int)Math.Round(todays.Sum(s => s.ActualMinutes));

        // Today's blocks, not every block this install has ever made — that
        // lifetime total was being shown under a "TODAY" heading.
        BlocksToday = S.BlocksTodayCurrent;

        // Catches the day rolling over while the app is open, and the first
        // refresh after launch — the two moments a missed day becomes visible
        // without a sprint to trigger it (F15). Only writes on the rare pass
        // that actually moves the streak.
        if (DailyGoal.Settle(S, today) && _settledOnce) _main.SaveSettings();
        _settledOnce = true;

        MomentumText = S.MomentumScore.ToString("0");
        StreakText = TodayCopy.Streak(S.CurrentStreak);
        TodayFactsText = TodayCopy.TodayFacts(SessionsToday, FocusMinutesToday);
        RefreshTrend(today);
        RefreshGoal(today);
        Raise(nameof(SealedRestartHintVisible));
        // A sprint just ended early lengthens the wait this line states.
        Raise(nameof(SealedCostVisible));
        Raise(nameof(SealedCostText));
        Raise(nameof(SoftHardKillHintVisible));
    }

    /// <summary>Updates the daily goal bar, or hides it when no goal is set.</summary>
    private void RefreshGoal(DateTime today)
    {
        GoalVisible = DailyGoal.IsSet(S);
        if (!GoalVisible)
        {
            GoalProgressText = "";
            GoalNoteText = "";
            GoalFraction = 0;
            GoalMetToday = false;
            return;
        }

        GoalProgressText = DailyGoal.ProgressText(S, today);
        GoalFraction = DailyGoal.Fraction(S, today);
        GoalMetToday = DailyGoal.MetOn(S, today);
        GoalNoteText = DailyGoal.IsSkipped(S, today) ? "Day off"
            : GoalMetToday ? "Goal met"
            : "";
    }

    /// <summary>Called when access changes (purchase, deactivation, trial ending).</summary>
}
