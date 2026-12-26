using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using FlowShield.Infrastructure;
using FlowShield.Models;
using FlowShield.Services;

namespace FlowShield.ViewModels;


public partial class TodayViewModel
{
    // ------------------------------------------ breaks and cycles (F5)

    /// <summary>
    /// Where the cycle is. Every rule about it — which break comes next,
    /// whether one is offered, whether another sprint follows — is decided by
    /// <see cref="CycleState"/>; this class only starts and stops the clock.
    /// </summary>
    private CycleState _cycle = CycleState.Nothing;
    public bool IsInStudyCycle => _cycle.InCycle;

    private DateTime _breakEndsUtc;

    /// <summary>The running break was picked up after a restart; its caption says so.</summary>
    private bool _breakResumed;

    public RelayCommand StartBreakCommand { get; }
    public RelayCommand SkipBreakCommand { get; }
    public RelayCommand StartNextSprintCommand { get; }

    private bool _isOnBreak;
    /// <summary>
    /// A break is counting down and the shield is down with it.
    ///
    /// Deliberately not <see cref="IsRunning"/>: no sprint is running, so
    /// nothing that keys off a running sprint (enforcement, the F2 end flow,
    /// momentum) applies. What does follow a break is spelled out where it is
    /// read — the blocker stays stood down, and the trial lock waits.
    /// </summary>
    public bool IsOnBreak
    {
        get => _isOnBreak;
        private set
        {
            if (!Set(ref _isOnBreak, value)) return;
            Raise(nameof(BreakPanelVisible));
            Raise(nameof(BreakPanelTitle));
            Raise(nameof(BreakPanelText));
            Raise(nameof(StartBreakVisible));
            Raise(nameof(SprintRingVisible));
            Raise(nameof(BreakRingVisible));
            Raise(nameof(TemplatesVisible));
            Raise(nameof(GlowVisible));
            Raise(nameof(ResultVisible));
            Raise(nameof(RingVisible));
            Raise(nameof(EndBreakVisible));
            RaiseSprintOptions();
            RefreshClockLines();
        }
    }

    private bool _breakOfferVisible;
    /// <summary>A completed sprint's break is on offer and has not started yet.</summary>
    public bool BreakOfferVisible
    {
        get => _breakOfferVisible;
        private set
        {
            if (!Set(ref _breakOfferVisible, value)) return;
            // A paused cycle is an offer on the break card; when the card
            // goes (a sprint starts, the cycle is ended), so does the pause.
            if (!value) CyclePaused = false;
            Raise(nameof(BreakPanelVisible));
            Raise(nameof(BreakPanelTitle));
            Raise(nameof(BreakPanelText));
            Raise(nameof(StartBreakVisible));
        }
    }

    public bool BreakPanelVisible => BreakOfferVisible || IsOnBreak;

    private bool _cyclePaused;
    /// <summary>
    /// A cycle's break ended while nobody was watching (the PC slept through
    /// it), so the next sprint was not started (overhaul item 7b). The break
    /// card stays up as an offer: "Start next sprint" carries the cycle on,
    /// "End cycle" drops it. Only ever true together with
    /// <see cref="BreakOfferVisible"/>.
    /// </summary>
    public bool CyclePaused
    {
        get => _cyclePaused;
        private set
        {
            if (!Set(ref _cyclePaused, value)) return;
            Raise(nameof(BreakPanelTitle));
            Raise(nameof(BreakPanelText));
            Raise(nameof(StartBreakVisible));
        }
    }

    /// <summary>No break is offered while a cycle is paused: its break is the one that just ended.</summary>
    public bool StartBreakVisible => BreakOfferVisible && !IsOnBreak && !CyclePaused;

    /// <summary>"End break", while one runs: the old Skip break's mid-break use (#431).</summary>
    public bool EndBreakVisible => IsOnBreak;

    public string StartBreakLabel
    {
        get
        {
            var minutes = OfferedBreakMinutes;
            var article = minutes is 8 or 11 or 18 ? "an" : "a";
            return $"Take {article} {minutes} min break";
        }
    }

    public void RefreshBreakOffer()
    {
        Raise(nameof(StartBreakLabel));
        Raise(nameof(BreakPanelText));
    }

    public string BreakPanelTitle => IsOnBreak ? "On a break"
        : CyclePaused ? BreakCopy.PausedTitle
        : "Take a break";

    /// <summary>
    /// The offer, or the break running. Both name the nightly sleep shield when
    /// its window is open (#272, #301); the words live in <see cref="BreakCopy"/>.
    /// </summary>
    public string BreakPanelText => CyclePaused && !IsOnBreak
        ? BreakCopy.PausedText(_cycle.CycleLabel, closesOpenApps: SelectedShield != ShieldLevel.Soft)
        : BreakCopy.PanelText(AppBlockerService.IsWithinSleepWindow(S),
            IsOnBreak, OfferedBreakIsLong, OfferedBreakMinutes, TimeText.Time(S.SleepBlockEndTime));

    /// <summary>
    /// The break the last completed sprint earned: the template's own length
    /// in a run begun from one (F6), otherwise short or long from Settings.
    /// </summary>
    private int OfferedBreakMinutes =>
        _templateBreakMinutes
        ?? CycleState.BreakMinutes(S.CompletedSprintsInARow, S.ShortBreakMinutes, S.LongBreakMinutes);

    /// <summary>A template's break is its own length, never Settings' fourth-in-a-row long one.</summary>
    private bool OfferedBreakIsLong => _templateBreakMinutes is null &&
        S.CompletedSprintsInARow > 0 && S.CompletedSprintsInARow % CycleState.LongBreakEvery == 0;

    /// <summary>
    /// Which arc the ring draws: primary for a sprint, text-muted for a break
    /// (DESIGN_SYSTEM §7, and §2's "teal means state or progress" — a break is
    /// neither a sprint nor progress through one).
    /// </summary>
    // The rings drain (TodayView.RingRemaining), so they show for as long as the
    // clock runs; the view hides the arc itself once nothing is left, so an
    // empty ring never paints a round-cap dot.
    public bool SprintRingVisible => !IsOnBreak && IsRunning;
    public bool BreakRingVisible => IsOnBreak;

    /// <summary>"Sprint 2 of 3" under the timer, or empty for a single sprint.</summary>
    public string CycleProgressText => _cycle.CycleLabel;

    public bool CycleProgressVisible => CycleProgressText.Length > 0;

    /// <summary>The cycle chooser's options: no cycle, or 2, 3 or 4 sprints.</summary>
    public int[] CycleChoices { get; } = CycleState.CycleChoices;

    private int _cycleSprints;
    /// <summary>How many sprints the next Start runs with breaks between them. 0 means one sprint.</summary>
    public int CycleSprints
    {
        get => _cycleSprints;
        set
        {
            if (!Set(ref _cycleSprints, value)) return;
            S.CycleSprints = value;
            _main.SaveSettings();
            Raise(nameof(CycleDescription));
            Raise(nameof(SprintOptionsSummary));
        }
    }

    public string CycleDescription => CycleSprints > 1
        ? $"{CycleSprints} sprints of {SelectedMinutes} minutes, with a break between them, run one after another."
        : "One sprint. A break is offered when it finishes.";

    /// <summary>
    /// Start the break the last completed sprint earned.
    ///
    /// The blocker is already stood down — <see cref="EndSprint"/> stops it when
    /// the sprint ends — and nothing here starts it again. That is the whole of
    /// "during a break the shield is down": no new blocker mode, no exception
    /// list, simply no enforcement.
    /// </summary>
    private void StartBreak()
    {
        if (IsRunning || IsOnBreak || !StartBreakVisible) return;

        var minutes = OfferedBreakMinutes;
        var now = DateTime.UtcNow;
        _breakEndsUtc = now + CycleState.BreakLength(minutes);
        _cycle = _cycle.OnBreakStarted();

        S.ActiveBreak = new RunningBreak
        {
            StartedUtc = now,
            EndsUtc = _breakEndsUtc,
            Minutes = minutes,
            SprintsPlanned = _cycle.SprintsPlanned,
            SprintsDone = _cycle.SprintsDone,
            TemplateBreakMinutes = _templateBreakMinutes,
        };
        _main.SaveSettings();

        BeginBreakClock(resumed: false);
        Log.Info($"break started: {minutes} minute(s)");
    }

    private void BeginBreakClock(bool resumed)
    {
        _breakResumed = resumed;
        BreakOfferVisible = false;
        IsOnBreak = true;
        _main.OnSprintStateChanged();
        OnBreakTick();   // sets the caption under the ring
        StartClock();
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>
    /// Ending a running break early ("End break"). Free: no momentum, no
    /// streak, no goal, nothing recorded. Since #431 there is no Skip break on
    /// the offer itself: starting the next sprint is the skip, and an offer
    /// left alone simply goes when the next sprint starts.
    /// </summary>
    private void SkipBreak()
    {
        if (!IsOnBreak) return;
        Log.Info(IsOnBreak ? "break cut short" : "break skipped");
        EndBreak(notify: false);
        ContinueCycleOrIdle();
    }

    /// <summary>
    /// Straight into the next sprint, whether or not a break is running.
    ///
    /// The break is not ended here. StartSprint ends it at the moment the
    /// sprint really starts, which is after the open-apps question when that
    /// is asked. Ending it first meant "Not now" on the question gave back a
    /// Today with the break, or the offer of one, already gone.
    /// </summary>
    private void StartNextSprint()
    {
        if (!BreakOfferVisible && !IsOnBreak) return;
        StartSprint();
    }

    /// <summary>
    /// Stops the break clock and clears the saved record.
    /// <paramref name="notify"/> is true only when the break ran its full length.
    /// </summary>
    private void EndBreak(bool notify)
    {
        BreakOfferVisible = false;
        if (!IsOnBreak)
        {
            if (S.ActiveBreak is not null)
            {
                S.ActiveBreak = null;
                _main.SaveSettings();
            }
            CommandManager.InvalidateRequerySuggested();
            return;
        }

        _tick.Stop();
        IsOnBreak = false;
        _cycle = _cycle.OnBreakEnded();
        S.ActiveBreak = null;
        _main.SaveSettings();

        ShowIdleStatus(RingCaption.BreakOver);
        UpdateIdleDisplay();
        _main.OnSprintStateChanged();
        CommandManager.InvalidateRequerySuggested();

        if (notify)
            _main.Notify(NotificationKind.BreakOver, "Break over",
                _cycle.StartsNextSprint
                    ? $"Back to it — {_cycle.CycleLabel.ToLowerInvariant()}."
                    : "Back to it when you're ready.");
    }

    /// <summary>
    /// The cycle waits: the break card offers its next sprint, and nothing
    /// starts until someone presses it (or Start, which carries the cycle on
    /// the same way). Nothing is saved, so closing Basalt drops the cycle, as
    /// a break that ran out while Basalt was closed always has.
    /// </summary>
    private void PauseCycle()
    {
        if (!_cycle.StartsNextSprint) return;

        CyclePaused = true;
        BreakOfferVisible = true;
        ShowIdleStatus(RingCaption.CyclePaused);
        UpdateIdleDisplay();
        CommandManager.InvalidateRequerySuggested();
        _main.Notify(NotificationKind.BreakOver, BreakCopy.PausedTitle,
            BreakCopy.PausedNotice(_cycle.CycleLabel));
    }

    private RelayCommand? _endCycleCommand;
    /// <summary>"End cycle" on a paused cycle's card: free, like skipping a break. Nothing is recorded.</summary>
    public RelayCommand EndCycleCommand => _endCycleCommand ??= new RelayCommand(() =>
    {
        if (!CyclePaused) return;
        Log.Info("paused cycle ended by hand");
        BreakOfferVisible = false;
        _cycle = CycleState.Nothing;
        Raise(nameof(CycleProgressText));
        Raise(nameof(CycleProgressVisible));
        ShowIdleStatus(RingCaption.Ready);
        UpdateIdleDisplay();
        CommandManager.InvalidateRequerySuggested();
    }, () => CyclePaused);

    /// <summary>In a cycle, the next sprint starts by itself; otherwise Today goes quiet.</summary>
    private void ContinueCycleOrIdle()
    {
        if (_cycle.StartsNextSprint) StartSprint();
        else UpdateIdleDisplay();
    }

    private void OnBreakTick()
    {
        var remaining = _breakEndsUtc - DateTime.UtcNow;
        if (remaining <= TimeSpan.Zero)
        {
            // Seen late, the next sprint is never started for anyone: the PC
            // slept through the break's end and nobody may be at the desk
            // (overhaul item 7b). CycleState decides what "late" is.
            if (_cycle.WhenBreakRunsOut(-remaining) == BreakRunOut.PauseCycle)
            {
                Log.Info($"break ended {(-remaining).TotalMinutes:0} minute(s) ago, unseen; cycle paused");
                EndBreak(notify: false);
                PauseCycle();
                return;
            }

            EndBreak(notify: true);
            ContinueCycleOrIdle();
            return;
        }

        Remaining = remaining;
        RemainingText = $"{(int)remaining.TotalMinutes:00}:{remaining.Seconds:00}";

        // #272, #301: the nightly sleep window can open or close during this
        // break, and both the caption and the panel say which shield is up.
        SessionStateText = BreakCopy.Caption(AppBlockerService.IsWithinSleepWindow(S), _breakResumed);
        Raise(nameof(BreakPanelText));

        var total = (_breakEndsUtc - (S.ActiveBreak?.StartedUtc ?? _breakEndsUtc)).TotalSeconds;
        Progress = total <= 0 ? 0 : Math.Clamp(1 - remaining.TotalSeconds / total, 0, 1);
    }

    /// <summary>
    /// Pick up a break that was running when Basalt last closed (F5).
    ///
    /// A break whose time ran out while Basalt was closed simply goes away:
    /// there is nothing to enforce, nothing to record and nobody to tell — a
    /// "break over" notice hours later would be noise. A cycle waiting behind it
    /// does not start a sprint by itself either; that needs someone at the desk.
    /// </summary>
    public void ResumeInterruptedBreak(DateTime? nowUtc = null)
    {
        var saved = S.ActiveBreak;
        if (saved is null || IsRunning || IsOnBreak) return;

        var now = nowUtc ?? DateTime.UtcNow;
        if (saved.Decide(now) == BreakResume.EndQuietly)
        {
            Log.Info("a saved break had already run out; ended quietly");
            S.ActiveBreak = null;
            _cycle = CycleState.Nothing;
            _main.SaveSettings();
            return;
        }

        _cycle = saved.ToCycle();
        _breakEndsUtc = saved.EndsUtc;
        // And its template's break length, if the run was begun from one
        // (F6), so the cycle's later breaks stay the template's.
        _templateBreakMinutes = saved.TemplateBreakMinutes;
        Raise(nameof(CycleProgressText));
        Raise(nameof(CycleProgressVisible));
        BeginBreakClock(resumed: true);
        Log.Info($"break resumed, {(saved.EndsUtc - now).TotalSeconds:0} s left");
    }


    private void OfferBreakIfEarned(bool completed)
    {
        Raise(nameof(CycleProgressText));
        Raise(nameof(CycleProgressVisible));
        RefreshBreakOffer();

        if (CycleState.OffersBreak(completed))
        {
            BreakOfferVisible = true;
            if (_cycle.StartsNextSprint) StartBreak();
            // The offer can wait on screen for hours, and the sleep window can
            // open meanwhile: keep ticking so its text follows (#301).
            else StartClock();
        }
        else
        {
            BreakOfferVisible = false;
        }

        // BreakOfferVisible/IsOnBreak flip from a timer tick, not a user input
        // event, so CommandManager's automatic requery (mouse/keyboard/focus)
        // never runs and Start/Skip break stay reported disabled until some
        // unrelated input happens to trigger one (see BlockedAppsViewModel's
        // own note on this). Ask for the requery explicitly.
        CommandManager.InvalidateRequerySuggested();

        if (_cycle.CycleFinished)
        {
            var ran = _cycle.SprintsPlanned;
            _cycle = _cycle.OnCycleFinished();
            Raise(nameof(CycleProgressText));
            Raise(nameof(CycleProgressVisible));
            _main.Toast($"Cycle done — {ran} sprints.");
        }
    }

    /// <summary>
    /// Puts the milestones a sprint just earned on the card, and marks them
    /// shown so they are never put on it again. Nothing happens for a sprint
    /// that earned none.
    /// </summary>
}
