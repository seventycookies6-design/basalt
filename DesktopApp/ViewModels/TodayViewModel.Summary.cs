using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using FlowShield.Infrastructure;
using FlowShield.Models;
using FlowShield.Services;

namespace FlowShield.ViewModels;


public partial class TodayViewModel
{
    // ------------------------------------------------------------- journal

    private bool _journalPromptVisible;
    public bool JournalPromptVisible
    {
        get => _journalPromptVisible;
        private set
        {
            if (!Set(ref _journalPromptVisible, value)) return;
            Raise(nameof(ResultVisible));
            Raise(nameof(RingVisible));
            Raise(nameof(ReadyVisible));
            Raise(nameof(MomentumTodayVisible));
            _main.RefreshLockScreen();
        }
    }

    private string _journalText = "";
    public string JournalText { get => _journalText; set => Set(ref _journalText, value); }

    /// <summary>
    /// Longest intention kept. A longer line wrapped inside the timer ring and
    /// pushed the buttons off the card, so it is capped here rather than only
    /// in the text box, which nothing enforces when the value is set or pasted
    /// programmatically.
    /// </summary>
    public const int MaxIntentionLength = 80;

    /// <summary>The optional "what are you working on?" line, captured when a sprint starts (F13).</summary>
    private string _intentionText = "";
    public string IntentionText
    {
        get => _intentionText;
        set
        {
            var capped = value ?? "";
            if (capped.Length > MaxIntentionLength) capped = capped[..MaxIntentionLength];
            Set(ref _intentionText, capped);
        }
    }

    /// <summary>The journal prompt repeats the intention when one was set (F13).</summary>
    public string JournalPromptTitle =>
        LastSessionIntention is null
            ? "What moved?"
            : $"You planned: {LastSessionIntention}. What moved?";

    private string? LastSessionIntention
    {
        get
        {
            var last = S.Sessions.LastOrDefault();
            return last is null || string.IsNullOrWhiteSpace(last.Intention) ? null : last.Intention.Trim();
        }
    }

    // --------------------------------------------------- sprint summary (F12)

    private string _summaryTitle = "";
    public string SummaryTitle { get => _summaryTitle; private set => Set(ref _summaryTitle, value); }

    private string _summaryMinutesText = "";
    public string SummaryMinutesText { get => _summaryMinutesText; private set => Set(ref _summaryMinutesText, value); }

    private int _summaryBlocks;
    public int SummaryBlocks { get => _summaryBlocks; private set => Set(ref _summaryBlocks, value); }
    private string _summaryChange = "";
    public string SummaryChange { get => _summaryChange; private set => Set(ref _summaryChange, value); }

    private string _summaryDistractionsText = "";
    public string SummaryDistractionsText { get => _summaryDistractionsText; private set => Set(ref _summaryDistractionsText, value); }

    // ---- quiet milestone card (F14) ---------------------------------------

    private string _milestoneNoticeText = "";
    /// <summary>The milestones this sprint earned, one sentence each. Shown once.</summary>
    public string MilestoneNoticeText { get => _milestoneNoticeText; private set => Set(ref _milestoneNoticeText, value); }

    private bool _milestoneNoticeVisible;
    public bool MilestoneNoticeVisible { get => _milestoneNoticeVisible; private set => Set(ref _milestoneNoticeVisible, value); }

    private string _summaryMomentumText = "";
    public string SummaryMomentumText { get => _summaryMomentumText; private set => Set(ref _summaryMomentumText, value); }

    private string _summaryStreakText = "";
    public string SummaryStreakText { get => _summaryStreakText; private set => Set(ref _summaryStreakText, value); }

    private bool _summaryStreakVisible;
    public bool SummaryStreakVisible { get => _summaryStreakVisible; private set => Set(ref _summaryStreakVisible, value); }

    private string _summaryIntentionText = "";
    public string SummaryIntentionText { get => _summaryIntentionText; private set => Set(ref _summaryIntentionText, value); }

    private bool _summaryIntentionVisible;
    public bool SummaryIntentionVisible { get => _summaryIntentionVisible; private set => Set(ref _summaryIntentionVisible, value); }

    private string _summaryTurnedBackText = "";
    /// <summary>"Turned back 4 times": Close or Back to work on the Soft notice (1.0.10).</summary>
    public string SummaryTurnedBackText { get => _summaryTurnedBackText; private set => Set(ref _summaryTurnedBackText, value); }

    private bool _summaryTurnedBackVisible;
    public bool SummaryTurnedBackVisible { get => _summaryTurnedBackVisible; private set => Set(ref _summaryTurnedBackVisible, value); }

    private string _summaryStoppedTitle = "";
    /// <summary>"What Basalt stopped this sprint", or "caught" for a sprint that only nudged (#349).</summary>
    public string SummaryStoppedTitle { get => _summaryStoppedTitle; private set => Set(ref _summaryStoppedTitle, value); }

    private string _summaryStoppedText = "";
    /// <summary>"Discord · closed 3 times", one app per line (#349).</summary>
    public string SummaryStoppedText { get => _summaryStoppedText; private set => Set(ref _summaryStoppedText, value); }

    private bool _summaryStoppedVisible;
    public bool SummaryStoppedVisible { get => _summaryStoppedVisible; private set => Set(ref _summaryStoppedVisible, value); }


    private void ShowNewMilestones(IReadOnlyList<MilestoneRecord> fresh)
    {
        if (fresh.Count == 0) return;

        MilestoneNoticeText = string.Join("\n", fresh.Select(r =>
        {
            var kind = Enum.Parse<MilestoneKind>(r.Id);
            return $"{Milestones.Title(kind)}. {Milestones.Sentence(kind)}";
        }));
        MilestoneNoticeVisible = true;

        foreach (var record in fresh) record.Shown = true;
    }

    /// <summary>Fills the post-sprint card (F12) with what just happened.</summary>
    private void UpdateSummaryCard(bool completed, FocusSession session)
    {
        // Rounded once, so the title and the line can't disagree, and a small
        // loss never prints as "momentum −0".
        var delta = (int)Math.Round(S.MomentumScore - session.MomentumAtStart);

        SummaryTitle = completed
            ? "Sprint complete"
            : delta < 0
                ? $"Ended early, momentum −{Math.Abs(delta)}. It'll recover."
                : "Ended early. It'll recover.";
        SummaryTitleVisible = !completed;
        SummaryMinutesText = TodayCopy.MinutesFocused((int)Math.Round(session.ActualMinutes));
        SummaryFactsText = TodayCopy.ResultFacts(session.Shield, session.StartedUtc.ToLocalTime(),
            (session.EndedUtc ?? DateTime.UtcNow).ToLocalTime());
        SummaryBlocks = session.BlocksEnforced;
        SummaryChange = delta.ToString("+0;-0;0");
        SummaryDistractionsText = TodayCopy.Distractions(session.AppsClosed, session.NudgesSent, session.BlocksEnforced);
        // #431: the Momentum card shows today's change, not this one sprint's:
        // "Up 6 today, from 186", from where today's first sprint began.
        var firstToday = S.Sessions.FirstOrDefault(s => s.StartedUtc.ToLocalTime().Date == DateTime.Now.Date) ?? session;
        var todayFrom = (int)Math.Round(firstToday.MomentumAtStart);
        var todayDelta = (int)Math.Round(S.MomentumScore) - todayFrom;
        SummaryMomentumText = TodayCopy.MomentumChange(todayDelta, todayFrom);
        SummaryMomentumUp = todayDelta > 0;
        SummaryStreakVisible = S.CurrentStreak > 0;
        SummaryStreakText = TodayCopy.StreakDay(S.CurrentStreak);

        var intention = session.Intention?.Trim() ?? "";
        SummaryIntentionText = intention.Length == 0 ? "" : $"You planned: {intention}";
        SummaryIntentionVisible = intention.Length > 0;

        // Above zero only at Soft, the one shield with the notice that counts it.
        SummaryTurnedBackText = HistoryStats.TurnedBackText(session.TurnedBack);
        SummaryTurnedBackVisible = session.TurnedBack > 0;

        // #349: which apps, not just how many, so "it silently stopped
        // blocking" can't happen without the card showing it. In memory only.
        SummaryStoppedTitle = _stoppedThisSprint.Title;
        SummaryStoppedText = _stoppedThisSprint.Text;
        SummaryStoppedVisible = _stoppedThisSprint.Any;
    }

    /// <summary>
    /// Momentum compounds on completion and decays — not resets — on an
    /// abandoned sprint. A single bad afternoon shouldn't erase a month.
    /// </summary>
    private void ApplyMomentum(bool completed, FocusSession session)
    {
        var today = DateTime.Now.Date;

        if (completed)
        {
            var weight = Math.Clamp(session.PlannedMinutes / 25.0, 0.5, 3.0);
            S.MomentumScore = Math.Round(S.MomentumScore + 10 * weight, 1);

            // The streak is settled rather than nudged: with a daily goal, the
            // day counts when the goal is met, not on its first sprint, and a
            // missed day has to break the streak even though no sprint ran to
            // notice (F15). With no goal set this lands on the old behaviour.
            if (DailyGoal.NoteProgress(S, today) && DailyGoal.IsSet(S))
                _main.Toast("Daily goal met.");

            S.LastSessionDayLocal = today;
        }
        else
        {
            S.MomentumScore = EndSprintPolicy.MomentumAfterEndingEarly(S.MomentumScore, session.Shield);
        }
    }

    /// <summary>
    /// The summary card is about to close by itself (overhaul item 7b). A
    /// note that was being typed goes to the sprint the card is about, the
    /// same one Save note writes to; the caller saves settings.
    /// </summary>
    private void KeepTypedNote()
    {
        if (JournalNote.KeptWhenTheCardCloses(JournalPromptVisible, JournalText) is not { } note) return;
        if (S.Sessions.LastOrDefault() is not { } last) return;

        last.Journal = note;
        JournalText = "";
        Log.Info("a note being typed was kept as the next sprint started");
        _main.Toast(JournalNote.KeptToast);
    }

    private void SaveJournal()
    {
        var last = S.Sessions.LastOrDefault();
        if (last is not null) last.Journal = (JournalText ?? "").Trim();
        _main.SaveSettings();
        JournalPromptVisible = false;
        _main.Toast("Logged.");

        // The summary card just closed. If the trial ran out while it was on
        // screen, this is the first moment the lock is allowed to appear (F20)
        // — check now rather than waiting up to a minute for the access timer.
        _main.RefreshAccess();
    }
}
