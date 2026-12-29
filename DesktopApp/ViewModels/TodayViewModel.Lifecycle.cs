using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using FlowShield.Infrastructure;
using FlowShield.Models;
using FlowShield.Services;

namespace FlowShield.ViewModels;


public partial class TodayViewModel
{


    private void StartSprint()
    {
        // The terms gate covers the page, but a covered button can still be
        // invoked by automation or a stray keyboard shortcut. Nothing may start
        // before the terms are accepted (legal checklist 2.3).
        if (_main.TermsGateVisible)
        {
            Log.Info("sprint refused: the terms have not been accepted");
            return;
        }

        // Same reasoning for the first-run wizard: it also covers the page,
        // but Space (or the tray) must not be able to reach through it and
        // start a sprint the wizard hasn't gotten to yet.
        if (_main.FirstRun.IsVisible)
        {
            Log.Info("sprint refused: the first-run wizard is still showing");
            return;
        }

        if (!CanStart()) return;

        // The lock screen covers this button once the trial ends, but the tray
        // menu and keyboard can still reach it.
        if (_main.IsLocked)
        {
            _main.Toast("Your free trial has ended. Buy Basalt to start a sprint.");
            return;
        }

        // Say what is about to be closed while there is still time to save
        // (F7, roadmap 1.8). Asked once per press: answering it calls back in
        // here, and a second panel would be a loop.
        //
        // Mid-cycle the question counts as answered (overhaul item 7b): that
        // sprint was promised when the cycle began, and waiting on an answer
        // in a window nobody may be looking at left nothing enforced. An open
        // blocked app is then warned and closed as one opened mid-sprint is.
        if (!_cycle.AsksAboutOpenApps) _runningAppsAnswered = true;
        if (!_runningAppsAnswered)
        {
            var open = _main.Blocker.RunningBlockedApps(S);
            if (open.Count > 0)
            {
                RunningBlockedApps.Clear();
                foreach (var app in open) RunningBlockedApps.Add(app);
                Raise(nameof(RunningAppsTitle));
                Raise(nameof(RunningAppsSummary));
                Raise(nameof(RunningAppsExplanation));
                RunningAppsPanelVisible = true;
                Log.Info($"pre-sprint: {open.Count} blocked app(s) already open");
                return;
            }
        }
        _runningAppsAnswered = false;
        RunningAppsPanelVisible = false;

        // In a cycle the next sprint starts by itself and takes the last
        // sprint's card away. Whatever was being typed in "What moved?" is
        // kept with that sprint first, and saved with this one below.
        KeepTypedNote();

        // A break on offer is over the moment a sprint starts, and a break still
        // running is cut short rather than left counting down behind the sprint.
        EndBreak(notify: false);

        // F5: the chooser only starts a cycle; a sprint inside one keeps the
        // cycle it is already part of.
        _cycle = _cycle.OnSprintStarted(CycleSprints);
        Raise(nameof(CycleProgressText));
        Raise(nameof(CycleProgressVisible));

        // F6: a run begun from a template takes every break at the template's
        // length, including the one offered after its last sprint; a run begun
        // any other way (Start, Space, the tray) takes Settings' lengths. A
        // later sprint of the same cycle keeps what the run began with.
        if (_cycle.SprintsDone == 0) _templateBreakMinutes = _startingTemplateBreak;
        _startingTemplateBreak = null;
        var announcedName = _startingAnnouncedName;
        _startingAnnouncedName = null;

        // Read together: the clock for showing and saving, the monotonic
        // count for timing.
        var now = DateTime.UtcNow;
        var clock = SprintClock.Started(now, CycleState.SprintLength(SelectedMinutes), MonotonicMs);
        var intention = (IntentionText ?? "").Trim();
        _current = new FocusSession
        {
            StartedUtc = now,
            PlannedMinutes = SelectedMinutes,
            Shield = SelectedShield,
            MomentumAtStart = S.MomentumScore,
            Intention = intention,
        };

        // Saved before enforcement begins, so a crash one second in still
        // leaves a sprint to resume.
        S.ActiveSprint = new RunningSprint
        {
            StartedUtc = now,
            PlannedMinutes = SelectedMinutes,
            Shield = SelectedShield,
            LastSeenUtc = now,
            WatchedMinutes = 0,
            MomentumAtStart = S.MomentumScore,
            Intention = intention,

            // The blocklist this sprint enforces, written down rather than
            // inferred later (F9). F6's templates will set it before starting.
            ActiveProfileId = S.ActiveProfile.Id,

            CycleSprintsPlanned = _cycle.SprintsPlanned,
            CycleSprintsDone = _cycle.SprintsDone,
            TemplateBreakMinutes = _templateBreakMinutes,
        };
        _main.SaveSettings();

        BeginRunning(RingCaption.Engaged(SelectedShield, S.ActiveProfile.Apps.Count), clock);
        Log.Info($"sprint started: {SelectedMinutes}m at shield {SelectedShield}, "
                 + $"blocklist \"{S.ActiveProfile.Name}\"");

        // F6: a schedule that starts without asking says so by name, and that
        // notice stands in for this one, so one start sends one notification.
        // With the scheduled-sprint switch off, this one still comes.
        var announced = announcedName is not null
            && _main.Notify(NotificationKind.ScheduledSprint, $"{announcedName} started",
                            $"{SelectedMinutes} minutes at {SelectedShield}.");
        if (!announced)
            _main.Notify(NotificationKind.SprintStarted, "Sprint started",
                $"{SelectedShield} shield on for {SelectedMinutes} minutes.");
    }

    private void BeginRunning(string stateText, SprintClock clock)
    {
        _clock = clock;
        _endsAtUtc = clock.EndsUtc;
        _lastHeartbeatUtc = SprintNow;
        _blocksThisSprint = 0;
        _closedThisSprint = 0;
        _nudgesThisSprint = 0;
        _stoppedThisSprint.Clear();
        _endingSoonNotified = false;
        IsRunning = true;
        _sprintOptionsOpen = false;
        RaiseSprintOptions();
        SessionStateText = stateText;
        SprintDetailsOpen = false;
        Raise(nameof(SprintBlocksText));
        Raise(nameof(SprintDetailsShieldText));
        Raise(nameof(SprintDetailsStartedText));
        Raise(nameof(SprintDetailsBlocklistText));
        JournalPromptVisible = false;
        // F14: the last sprint's milestone card goes with its summary card,
        // rather than staying up through the next sprint. It stays on History.
        MilestoneNoticeVisible = false;
        IntentionDisplayText = string.IsNullOrWhiteSpace(_current!.Intention) ? "" : _current.Intention;
        IntentionDisplayVisible = IntentionDisplayText.Length > 0;

        // A schedule's card is for a sprint not yet running; once one is, its
        // start would be refused anyway (F6).
        HideHeadsUp();

        _main.Blocker.BeginEnforcing(_current.Shield);
        _main.OnSprintStateChanged();

        OnTick();
        StartClock();
    }

    /// <summary>How often a running sprint re-saves that Basalt is still watching it.</summary>
    public static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The most one heartbeat may add to a sprint's watched time. A
    /// DispatcherTimer does not tick while the machine is suspended, so a gap
    /// far longer than the interval is time nothing was enforced for.
    ///
    /// The cap is also all that tells sleep apart, so it can't tell sleep from
    /// an awake Basalt whose UI thread stalled (#319), and it isn't meant
    /// to. Since the clock runs at Normal priority, input and rendering can't
    /// hold it back; a gap this long means the UI thread was hung. The
    /// blocker's events wait on a hung thread too (they reach it through
    /// Dispatcher.Invoke, and at Soft every sweep raises one), so that time is
    /// not counted as watched either.
    /// </summary>
    public static readonly TimeSpan WatchedStretchCap = HeartbeatInterval * 2;

    private DateTime _lastHeartbeatUtc;

    /// <summary>"5 minutes left" fires once per sprint, not once a second.</summary>
    private bool _endingSoonNotified;

    /// <summary>
    /// Pick up a sprint that was running when Basalt last closed (F3).
    ///
    /// Called once at startup. With time left, the sprint carries on with its
    /// shield, so a Sealed blocklist stays locked. If the time ran out while
    /// Basalt was closed, it is recorded as finished or interrupted
    /// according to <see cref="RunningSprint.Decide"/>.
    /// </summary>
    public void ResumeInterruptedSprint(DateTime? nowUtc = null)
    {
        var saved = S.ActiveSprint;
        if (saved is null || IsRunning)
        {
            // No sprint to pick up: a break might still be running (F5).
            if (saved is null) ResumeInterruptedBreak(nowUtc);
            return;
        }

        var now = nowUtc ?? DateTime.UtcNow;
        var decision = saved.Decide(now);
        Log.Info($"found a saved sprint from {saved.StartedUtc:u} ({saved.PlannedMinutes}m, {saved.Shield}): {decision}");

        switch (decision)
        {
            case SprintResume.Resume:
                _current = new FocusSession
                {
                    StartedUtc = saved.StartedUtc,
                    PlannedMinutes = saved.PlannedMinutes,
                    Shield = saved.Shield,
                    MomentumAtStart = saved.MomentumAtStart,
                    Intention = saved.Intention,
                };
                _selectedMinutes = saved.PlannedMinutes;
                _selectedShield = saved.Shield;
                if (!SprintLengths.Contains(saved.PlannedMinutes))
                {
                    // A custom-length sprint comes back in custom mode, so the
                    // controls match the sprint that is actually running.
                    _isCustomSelected = true;
                    _customMinutes = saved.PlannedMinutes;
                    _customMinutesText = saved.PlannedMinutes.ToString();
                    Raise(nameof(IsCustomSelected));
                    Raise(nameof(CustomInputVisible));
                    Raise(nameof(CustomMinutesText));
                }
                Raise(nameof(SelectedMinutes));
                Raise(nameof(PresetMinutes));
                Raise(nameof(CycleDescription));
                Raise(nameof(SelectedShield));
                Raise(nameof(ShieldDescription));
                Raise(nameof(ShieldBestFor));

                // A sprint resumes on the blocklist it started with (F9).
                // Otherwise a Sealed sprint could come back enforcing a profile
                // swapped in while Basalt was closed, which is the lock
                // undone by a restart.
                if (S.SetActiveProfile(saved.ActiveProfileId))
                {
                    _main.BlockedApps.ReloadActiveProfile();
                    Log.Info($"resumed sprint restored its blocklist: \"{S.ActiveProfile.Name}\"");
                }

                // The cycle comes back with the sprint, so "Sprint 2 of 3" is
                // still true and the run finishes itself (F5).
                _cycle = new CycleState(CyclePhase.Sprint, saved.CycleSprintsPlanned,
                                        saved.CycleSprintsDone);
                _cycleSprints = saved.CycleSprintsPlanned;
                Raise(nameof(CycleSprints));
                Raise(nameof(CycleProgressText));
                Raise(nameof(CycleProgressVisible));

                // And its template's break length, if it was begun from one (F6).
                _templateBreakMinutes = saved.TemplateBreakMinutes;

                // A sprint saved by a build without WatchedMinutes (1.0.8 and
                // earlier) takes its watched time from the old estimate first,
                // while LastSeenUtc still says when it was last seen. Otherwise
                // the count would restart at zero here and the half-watched
                // rule would call a sprint watched all along interrupted.
                saved.WatchedMinutes ??= saved.WatchedSoFar;

                // The count the sprint was timed on did not survive the
                // restart, so the PC's clock says how far in it is, never less
                // than the time already watched (SprintClock.Resumed).
                var resumedAt = MonotonicMs;
                var resumedClock = SprintClock.Resumed(saved.StartedUtc,
                    CycleState.SprintLength(saved.PlannedMinutes),
                    TimeSpan.FromMinutes(saved.WatchedSoFar), now, resumedAt);

                // LastSeenUtc moves up, but the gap it spans is deliberately
                // not added to WatchedMinutes: Basalt was closed for it.
                saved.LastSeenUtc = resumedClock.Now(resumedAt);
                // A sprint and a break cannot both be running; the sprint wins.
                S.ActiveBreak = null;
                _main.SaveSettings();

                var left = (int)Math.Ceiling(resumedClock.Remaining(resumedAt).TotalMinutes);
                BeginRunning(RingCaption.Resumed(saved.Shield, S.ActiveProfile.Apps.Count), resumedClock);
                _main.Toast($"Sprint resumed — {left} minute{(left == 1 ? "" : "s")} left.");
                break;

            case SprintResume.RecordCompleted:
            case SprintResume.RecordInterrupted:
                var completed = decision == SprintResume.RecordCompleted;
                var session = new FocusSession
                {
                    StartedUtc = saved.StartedUtc,
                    // An interrupted sprint ends where watching stopped, so its
                    // ActualMinutes (the minutes goal, History, the heatmap) is
                    // time actually enforced, not the whole planned length. A
                    // completed one ends at EndsUtc: its time is already up.
                    EndedUtc = RunningSprint.RecordedEnd(saved.StartedUtc, saved.EndsUtc,
                        saved.WatchedSoFar, now, completed, interrupted: !completed),
                    PlannedMinutes = saved.PlannedMinutes,
                    Shield = saved.Shield,
                    MomentumAtStart = saved.MomentumAtStart,
                    Intention = saved.Intention,
                    Completed = completed,
                    Interrupted = !completed,
                    // TurnedBack stays 0: that count lived in memory, in the
                    // Basalt that was closed.
                };
                // Added first, for the same reason as in EndSprint: the goal
                // rules count S.Sessions. And skipped under --short-sprints for
                // the same reason too, so there is no path at all by which that
                // flag can hand out credit.
                if (CycleState.SprintCountsAsProgress)
                {
                    S.Sessions.Add(session);
                    if (completed) ApplyMomentum(completed: true, session);
                }

                // The long-break run follows the same rule as a sprint ended in
                // front of you: a finish adds to it, anything else clears it.
                // No break is offered here — it ended while nobody was there.
                S.CompletedSprintsInARow = completed ? S.CompletedSprintsInARow + 1 : 0;
                _cycle = CycleState.Nothing;

                S.ActiveSprint = null;
                _main.SaveSettings();
                RefreshStats();

                ShowIdleStatus(completed ? RingCaption.FinishedWhileClosed : RingCaption.Interrupted);
                _main.Toast(completed
                    ? "Your last sprint finished while Basalt was closed."
                    : "Your last sprint was interrupted — Basalt wasn't running for most of it.");
                _main.Notify(
                    completed ? NotificationKind.SprintComplete : NotificationKind.SprintInterrupted,
                    completed ? "Sprint complete" : "Sprint interrupted",
                    completed
                        ? $"{session.PlannedMinutes} minutes finished while Basalt was closed."
                        : "Basalt wasn't running for most of it, so nothing was enforced.");
                break;

            default:
                S.ActiveSprint = null;
                _main.SaveSettings();
                break;
        }
    }

    private void OnTick()
    {
        // The one timer runs both clocks; a break has no shield, no heartbeat
        // and no end flow, so it takes the short path (F5).
        if (IsOnBreak)
        {
            OnBreakTick();
            return;
        }

        // #301: with neither clock running, the timer only keeps a waiting
        // break offer current — the sleep window can open or close under it —
        // and stops itself once nothing is on offer.
        if (!IsRunning)
        {
            if (BreakOfferVisible) Raise(nameof(BreakPanelText));
            else _tick.Stop();
            return;
        }

        // The sprint's own now, not the PC's clock (overhaul item 8): time
        // asleep still counts, a changed clock does not.
        var now = SprintNow;
        var remaining = _endsAtUtc - now;
        if (remaining <= TimeSpan.Zero)
        {
            // Time being up is not the same as the sprint having happened
            // (#203). A DispatcherTimer doesn't tick while the PC sleeps, so the
            // first tick after waking lands here with the whole nap behind it.
            // (Winding the clock forward used to land here too; the sprint's
            // clock no longer follows it.) Judge it the way F3 judges
            // a sprint that ran out while Basalt was closed: finished only
            // if Basalt was watching for at least half of it. The final
            // stretch goes through the same cap as every heartbeat, which is
            // what stops the gap itself from counting as watched.
            if (S.ActiveSprint is { } saved && CycleState.SprintCountsAsProgress)
            {
                saved.NoteStillWatching(now < saved.EndsUtc ? now : saved.EndsUtc, WatchedStretchCap);
                if (saved.Decide(now) == SprintResume.RecordInterrupted)
                {
                    EndSprint(completed: false, interrupted: true);
                    return;
                }
            }

            EndSprint(completed: true);
            return;
        }

        Raise(nameof(EndButtonLabel));
        UpdateEndPanel();

        if (S.ActiveSprint is not null && now - _lastHeartbeatUtc >= HeartbeatInterval)
        {
            _lastHeartbeatUtc = now;
            // Adds the stretch just watched as well as moving LastSeenUtc, so
            // F3's "running for at least half of it" measures time Basalt
            // was actually up rather than the span between two timestamps.
            S.ActiveSprint.NoteStillWatching(now, WatchedStretchCap);
            _main.SaveSettings();
        }

        // "5 minutes left", once, and never on a sprint barely longer than that.
        if (!_endingSoonNotified
            && remaining <= NotificationPolicy.EndingSoon
            && !NotificationPolicy.TooShortForEndingSoon(_current?.PlannedMinutes ?? SelectedMinutes))
        {
            _endingSoonNotified = true;
            // Asked about the moment the time is up, which is what the line
            // promises: inside the sleep window only the sprint's shield comes
            // down (#304).
            _main.Notify(NotificationKind.FiveMinutesLeft, "5 minutes left",
                BreakCopy.EndingSoon(AppBlockerService.IsWithinSleepWindow(S, EndsAtUtc.ToLocalTime()),
                    TimeText.Time(S.SleepBlockEndTime)));
        }

        // "until 10:19 PM" follows the PC's clock if it is changed mid-sprint.
        RingEndsText = TodayCopy.Until(EndsAtUtc.ToLocalTime());

        Remaining = remaining;
        RemainingText = remaining.TotalHours >= 1
            ? $"{(int)remaining.TotalHours}:{remaining.Minutes:00}:{remaining.Seconds:00}"
            : $"{(int)remaining.TotalMinutes:00}:{remaining.Seconds:00}";

        var total = CycleState.SprintLength(_current?.PlannedMinutes ?? SelectedMinutes).TotalSeconds;
        Progress = total <= 0 ? 0 : Math.Clamp(1 - remaining.TotalSeconds / total, 0, 1);
    }

    /// <summary>How far past its due time a tick may fire before it is logged (#319).</summary>
    public static readonly TimeSpan LateTickThreshold = TimeSpan.FromSeconds(5);

    /// <summary>
    /// When the clock's next tick is due, on <see cref="Environment.TickCount64"/>:
    /// the monotonic count the timer itself runs on, which a clock step doesn't
    /// move. Sleep does, so the first tick after waking is logged late.
    /// </summary>
    private long _tickDueMs;

    /// <summary>Starts the clock, noting when its first tick is due.</summary>
    private void StartClock()
    {
        _tickDueMs = Environment.TickCount64 + (long)_tick.Interval.TotalMilliseconds;
        _tick.Start();
    }

    /// <summary>
    /// The clock's tick. One log line when it fires more than
    /// <see cref="LateTickThreshold"/> after it was due, so a starved or hung
    /// UI thread shows in the log (#319, as #316 did for the scheduler);
    /// nothing otherwise.
    /// </summary>
    private void OnTimerTick()
    {
        var late = TimeSpan.FromMilliseconds(Environment.TickCount64 - _tickDueMs);
        if (late > LateTickThreshold) Log.Info($"sprint tick {(long)late.TotalSeconds} s late");

        OnTick();

        // The timer counts its next interval from the end of this handler.
        _tickDueMs = Environment.TickCount64 + (long)_tick.Interval.TotalMilliseconds;
    }

    /// <param name="interrupted">
    /// The time ran out but Basalt wasn't watching for most of it (#203):
    /// the PC slept, the clock jumped, or Basalt was closed for most of a
    /// sprint it later resumed. Recorded exactly as F3 records the same thing on
    /// startup — neither finished nor given up, so no momentum either way, no
    /// break and no summary card — and only the minutes actually watched count
    /// towards the day.
    /// </param>
    private void EndSprint(bool completed, bool interrupted = false)
    {
        if (!IsRunning || _current is null) return;

        _tick.Stop();
        CloseEndPanel(keepGoing: false);
        IsRunning = false;

        // An interrupted sprint "ends" where Basalt stopped watching it, and
        // any other end no later than planned, so ActualMinutes — what the
        // minutes goal and the focus tiles add up — is the time the shield was
        // actually up, not the hours asleep (#203, #300). An End click handled
        // after waking, before the first tick, is capped the same way but is
        // still recorded as ended early below, momentum and all.
        _current.EndedUtc = RunningSprint.RecordedEnd(
            _current.StartedUtc, _endsAtUtc, S.ActiveSprint?.WatchedSoFar ?? 0,
            SprintNow, completed, interrupted);
        _clock = null;
        _current.Completed = completed;
        _current.Interrupted = interrupted;
        _current.BlocksEnforced = _blocksThisSprint;
        _current.AppsClosed = _closedThisSprint;
        _current.NudgesSent = _nudgesThisSprint;
        // 1.0.10. Read here, before any branch, so a finished, ended-early and
        // interrupted sprint all keep it; and before StopEnforcing and
        // OnSprintStateChanged below, because the latter resets the Soft
        // policy that holds the count. The count lives in memory only, so a
        // sprint resumed after a restart starts again from 0 (BeginRunning
        // resets it too); that is accepted, and it can only under-count.
        _current.TurnedBack = _main.SoftTurnedBackThisSprint;

        _main.Blocker.StopEnforcing();

        // Recorded before the momentum and goal rules are asked about it. They
        // read S.Sessions, so a sprint added afterwards was invisible to them:
        // "Daily goal met" fired on the next sprint instead of this one, and on
        // the day's last sprint never fired at all.
        //
        // Both are skipped under --short-sprints, which is what keeps that
        // test-only flag from being a cheat code: a five-second sprint claiming
        // to be ninety minutes would otherwise take ninety minutes' momentum, a
        // streak day and a goal's worth of progress. Under the flag it records
        // nothing and moves nothing, exactly as a sprint cancelled inside the
        // grace period does — see CycleState.SprintCountsAsProgress.
        if (CycleState.SprintCountsAsProgress)
        {
            S.Sessions.Add(_current);
            // Interrupted moves momentum neither way, as on F3's startup path.
            if (!interrupted) ApplyMomentum(completed, _current);
        }

        // F5: the cycle moves on, and the run of completed sprints that earns a
        // long break grows or resets. Neither is momentum, a streak or a goal —
        // those are ApplyMomentum's business and a break never reaches them.
        // An interrupted sprint clears the cycle, as F3's startup path does:
        // nobody was there to carry it on.
        if (completed)
        {
            S.CompletedSprintsInARow++;
            _cycle = _cycle.OnSprintCompleted();
        }
        else
        {
            S.CompletedSprintsInARow = 0;
            _cycle = interrupted ? CycleState.Nothing : _cycle.OnSprintAbandoned();
            // OfferBreakIfEarned normally announces the cycle's new state, and
            // an interrupted sprint skips it, so say here that "Sprint 2 of 3"
            // is gone.
            Raise(nameof(CycleProgressText));
            Raise(nameof(CycleProgressVisible));
        }

        S.ActiveSprint = null;

        // F14: after the sprint is counted, so a milestone this sprint reached
        // (its streak day, its tenth hour) is recorded in the same save.
        ShowNewMilestones(Milestones.Record(S, DateTime.UtcNow));
        _main.SaveSettings();

        // Before the card, not after it. The card shows the streak, and since
        // F15 the only thing that advances CurrentStreak is DailyGoal.Settle,
        // which runs in here. Built the other way round, the first sprint of a
        // streak was filled in while the streak was still zero, so the line was
        // collapsed and "Day 1" never appeared to the person who had just
        // earned it.
        RefreshStats();

        ShowIdleStatus(completed ? RingCaption.Complete
            : interrupted ? RingCaption.Interrupted
            : RingCaption.EndedEarly);
        // No card or "what moved?" for an interrupted sprint: there is nothing
        // to sum up, and F3's startup path doesn't show one either.
        if (!interrupted)
        {
            UpdateSummaryCard(completed, _current);
            JournalPromptVisible = true;
        }
        JournalText = "";
        IntentionDisplayText = "";
        IntentionDisplayVisible = false;
        IntentionText = "";
        Raise(nameof(JournalPromptTitle));
        Progress = completed ? 1 : Progress;
        UpdateIdleDisplay();
        _main.OnSprintStateChanged();

        Log.Info($"sprint ended: completed={completed} interrupted={interrupted} momentum={S.MomentumScore:0.0}");

        if (completed)
        {
            _main.Notify(NotificationKind.SprintComplete, "Sprint complete",
                ShellCopy.SprintComplete(_current.PlannedMinutes, S.MomentumScore),
                NotificationAction.OpenJournal);
        }
        else if (interrupted)
        {
            _main.Toast("Sprint interrupted — Basalt wasn't watching for most of it.");
            _main.Notify(NotificationKind.SprintInterrupted, "Sprint interrupted",
                "The PC was asleep or Basalt was closed for most of it, so it doesn't count as finished.");
        }

        if (!interrupted) OfferBreakIfEarned(completed);
    }
}
