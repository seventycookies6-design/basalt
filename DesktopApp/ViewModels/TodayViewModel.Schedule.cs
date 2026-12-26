using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using FlowShield.Infrastructure;
using FlowShield.Models;
using FlowShield.Services;

namespace FlowShield.ViewModels;


public partial class TodayViewModel
{
    // -------------------------------------------- the blocklist in use (F9)

    /// <summary>
    /// Which blocklist the next sprint will enforce, as one caption line —
    /// "Blocking: School".
    ///
    /// One line and no numbers: while a sprint runs, the only thing on this page
    /// that matters is the timer (§1), so the profile says its name and stays out
    /// of the way.
    /// </summary>
    public IEnumerable<BlockedApp> PreviewApps => S.ActiveProfile.Apps.Where(app => app.IsEnabled).Take(3);
    public string ProfileCaption => TodayCopy.BlocklistLine(S.ActiveProfile.Name, S.ActiveProfile.Apps.Count);

    /// <summary>The switcher's chips, shared with the Blocked Apps page.</summary>
    public System.Collections.ObjectModel.ObservableCollection<BlocklistProfile> Profiles =>
        _main.BlockedApps.Profiles;

    /// <summary>
    /// Changing the profile before starting. The same command the Blocked Apps
    /// switcher uses, so Sealed's lock is one rule in one place.
    /// </summary>
    public RelayCommand SelectProfileCommand => _main.BlockedApps.SelectProfileCommand;

    /// <summary>More than one profile is worth a switcher; one is just a caption.</summary>
    public bool ProfileSwitcherVisible => Profiles.Count > 1;

    /// <summary>Idle only: a running sprint keeps the blocklist it started with.</summary>
    public bool CanSwitchProfile => !IsRunning && _main.BlockedApps.CanSwitchProfile;

    /// <summary>
    /// Goes up whenever a blocklist's apps or name change. A blocklist's Apps is
    /// a plain list, so the setup panel's dropdown re-reads it on this instead
    /// (it kept saying "No apps yet" after apps were added; found on a real PC).
    /// </summary>
    public int ProfilesRevision { get; private set; }

    /// <summary>Called when the profile is renamed, switched, added or deleted, or its apps change.</summary>
    public void RefreshProfileCaption()
    {
        ProfilesRevision++;
        Raise(nameof(ProfilesRevision));
        Raise(nameof(ProfileCaption));
        Raise(nameof(PreviewApps));
        Raise(nameof(SelectedProfile));
        Raise(nameof(SprintDetailsBlocklistText));
        Raise(nameof(ProfileSwitcherVisible));
        Raise(nameof(CanSwitchProfile));
    }

    // --------------------------------------- sprint options, folded (#147)

    /// <summary>
    /// Quick lengths share their selection with the full setup panel. Shield
    /// warnings remain on Today even when both selectors are closed.
    /// </summary>
    private bool _sprintOptionsOpen;

    /// <summary>The summary line and its Change button: idle only, like the templates.</summary>
    public bool SprintOptionsRowVisible => !IsRunning && !IsOnBreak;

    /// <summary>
    /// The pickers. A custom length that Start would refuse keeps them open,
    /// so the reason Start is greyed out is never folded away with them.
    /// </summary>
    public bool SprintOptionsVisible =>
        SprintOptionsRowVisible && (_sprintOptionsOpen || CustomMinutesErrorVisible);

    public string SprintOptionsSummary => SprintOptionsCopy.Summary(
        IsCustomSelected && !IsCustomMinutesValid ? 0 : SelectedMinutes, CycleSprints);

    public string SprintOptionsToggleText => "Set up";

    /// <summary>Spoken name; the test driver reads it to open the panel without closing it.</summary>
    public string SprintOptionsToggleName =>
        SprintOptionsVisible ? "Close sprint setup" : "Set up this sprint";

    /// <summary>The panel's Close and Done, and Esc and a click outside it (#431).</summary>
    private RelayCommand? _closeSprintOptionsCommand;
    public RelayCommand CloseSprintOptionsCommand => _closeSprintOptionsCommand ??= new RelayCommand(CloseSprintOptions);

    /// <summary>
    /// Closes the setup panel. An invalid custom length keeps it open, so the
    /// reason Start is greyed out is never folded away (#147's rule).
    /// </summary>
    public void CloseSprintOptions()
    {
        if (!_sprintOptionsOpen) return;
        _sprintOptionsOpen = false;
        RaiseSprintOptions();
    }

    private RelayCommand? _toggleSprintOptionsCommand;
    public RelayCommand ToggleSprintOptionsCommand => _toggleSprintOptionsCommand ??= new RelayCommand(() =>
    {
        // Done while a custom length is invalid would do nothing visible, so
        // it closes only what the user opened and the error keeps it open.
        _sprintOptionsOpen = !SprintOptionsVisible;
        RaiseSprintOptions();
    });

    private void RaiseSprintOptions()
    {
        Raise(nameof(ReadyVisible));
        Raise(nameof(SprintOptionsRowVisible));
        Raise(nameof(SprintOptionsVisible));
        Raise(nameof(SprintOptionsSummary));
        Raise(nameof(SprintOptionsToggleText));
        Raise(nameof(SprintOptionsToggleName));
    }

    // ------------------------------------------- the Now card's states (#431)

    /// <summary>
    /// The Now card's right-hand side before a sprint: the summary with Set
    /// up, the shield selector, the plan and Start. Gone while a sprint or
    /// break runs, while F7's open-apps question is up, and while the end of
    /// the last sprint is shown in its place.
    /// </summary>
    public bool ReadyVisible => !IsRunning && !IsOnBreak && !JournalPromptVisible && !RunningAppsPanelVisible;

    /// <summary>The plan, Details and End sprint early.</summary>
    public bool RunningVisible => IsRunning;

    /// <summary>
    /// The end of a sprint in the countdown's place: the result, "What
    /// moved?" and the lit mark. A break started from it brings the ring
    /// back for the break's countdown; the note stays until it is saved.
    /// </summary>
    public bool ResultVisible => JournalPromptVisible && !IsRunning && !IsOnBreak;

    /// <summary>The ring, whenever the lit mark isn't in its place.</summary>
    public bool RingVisible => !ResultVisible;

    /// <summary>
    /// The soft teal glow behind the ring: only while a sprint runs ("Basalt
    /// is holding"), never during a break or at rest, and it never pulses
    /// (DESIGN_SYSTEM.md Part A, Depth).
    /// </summary>
    public bool GlowVisible => IsRunning && !IsOnBreak;

    private string _ringEndsText = "";
    /// <summary>Under the countdown: "ends 10:49 PM" before a sprint, "until 10:19 PM" during one.</summary>
    public string RingEndsText { get => _ringEndsText; private set => Set(ref _ringEndsText, value); }

    /// <summary>"if you start now", under "ends …" before a sprint only.</summary>
    public bool RingEndsHintVisible => !IsRunning && !IsOnBreak;
    public string RingEndsHint => TodayCopy.IfYouStartNow;

    private string _setupPanelEndsText = "";
    /// <summary>The setup panel's line under its title: "Ends 10:49 PM if you start now."</summary>
    public string SetupPanelEndsText { get => _setupPanelEndsText; private set => Set(ref _setupPanelEndsText, value); }

    /// <summary>
    /// The times beside the countdown. Before a sprint they move with the
    /// clock, so the scheduler's tick refreshes them (<see cref="RefreshNow"/>).
    /// </summary>
    private void RefreshClockLines()
    {
        var nowLocal = DateTime.Now;
        if (IsOnBreak)
            RingEndsText = TodayCopy.Until(_breakEndsUtc.ToLocalTime());
        else if (IsRunning)
            RingEndsText = TodayCopy.Until(EndsAtUtc.ToLocalTime());
        else
            RingEndsText = TodayCopy.EndsAt(nowLocal + CycleState.SprintLength(SelectedMinutes));
        SetupPanelEndsText = TodayCopy.PanelEndsAt(nowLocal + CycleState.SprintLength(SelectedMinutes));
        Raise(nameof(RingEndsHintVisible));
    }

    /// <summary>
    /// Run on every scheduler tick: the "ends at" times, the idle status (the
    /// sleep window can open or close while Today sits idle) and Up next.
    /// </summary>
    public void RefreshNow(DateTime nowUtc)
    {
        RefreshClockLines();
        if (!IsRunning && !IsOnBreak)
            SessionStateText = RingCaption.Status(_statusLead, AppBlockerService.IsWithinSleepWindow(S));
        RefreshUpNext(nowUtc);
    }

    // ---- the end of a sprint (#431)

    private bool _summaryTitleVisible;
    /// <summary>
    /// The kind line under the headline after ending early ("Ended early. It'll
    /// recover."). A finished sprint needs none: the status line already says
    /// "Sprint complete".
    /// </summary>
    public bool SummaryTitleVisible { get => _summaryTitleVisible; private set => Set(ref _summaryTitleVisible, value); }

    private string _summaryFactsText = "";
    /// <summary>"Firm, 10:04 to 10:19 PM.", beside what the shield did.</summary>
    public string SummaryFactsText { get => _summaryFactsText; private set => Set(ref _summaryFactsText, value); }

    private bool _summaryMomentumUp;
    /// <summary>The up arrow beside "Up 6 today": shown only for a gain.</summary>
    public bool SummaryMomentumUp { get => _summaryMomentumUp; private set => Set(ref _summaryMomentumUp, value); }

    /// <summary>
    /// "Not now" beside Save note: closes the end of the sprint without a
    /// note, so the next sprint can be set up. The sprint is already recorded.
    /// </summary>
    private RelayCommand? _dismissJournalCommand;
    public RelayCommand DismissJournalCommand => _dismissJournalCommand ??= new RelayCommand(() =>
    {
        if (!JournalPromptVisible) return;
        JournalPromptVisible = false;
        JournalText = "";
        _main.RefreshAccess();
    });

    // ---- the Momentum card (#431)

    private string _todayFactsText = "No sprint yet today";
    /// <summary>"No sprint yet today" or "2 sprints today, 50 minutes focused": no zero counters.</summary>
    public string TodayFactsText { get => _todayFactsText; private set => Set(ref _todayFactsText, value); }

    public string MomentumWhileRunning => TodayCopy.MomentumWhileRunning;

    /// <summary>Today's facts and the streak: idle, with no sprint's end on screen.</summary>
    public bool MomentumTodayVisible => !IsRunning && !JournalPromptVisible;

    // ---- a running sprint's Details (#431)

    private bool _sprintDetailsOpen;
    /// <summary>The Details disclosure. Closed each time a sprint starts.</summary>
    public bool SprintDetailsOpen { get => _sprintDetailsOpen; set => Set(ref _sprintDetailsOpen, value); }

    /// <summary>"Firm: Closes blocked apps."</summary>
    public string SprintDetailsShieldText => _current is null ? "" : $"{_current.Shield}: {ShieldCopy.Promise(_current.Shield)}";

    public string SprintDetailsStartedText => _current is null ? "" : TodayCopy.Started(_current.StartedUtc.ToLocalTime());

    public string SprintDetailsBlocklistText => ProfileCaption;

    /// <summary>What the shield has stopped so far this sprint, deduplicated as the summary is.</summary>
    public string SprintBlocksText => TodayCopy.BlockedSoFar(_blocksThisSprint);

    // ---- the setup panel's blocklist dropdown (#431)

    /// <summary>
    /// The dropdown's choice. Setting it goes through the same command the
    /// Blocked Apps switcher uses, so Sealed's lock is one rule in one place.
    /// </summary>
    public BlocklistProfile? SelectedProfile
    {
        get => S.ActiveProfile;
        set
        {
            if (value is not null && !ReferenceEquals(value, S.ActiveProfile) && SelectProfileCommand.CanExecute(value))
                SelectProfileCommand.Execute(value);
            Raise(nameof(SelectedProfile));
        }
    }

    // ---- Up next (#431)

    private string _upNextWhen = "";
    public string UpNextWhen { get => _upNextWhen; private set => Set(ref _upNextWhen, value); }

    private string _upNextWhat = TodayCopy.NothingScheduledHint;
    public string UpNextWhat { get => _upNextWhat; private set => Set(ref _upNextWhat, value); }

    private bool _upNextScheduled;
    /// <summary>Whether a time is shown; without one the card says nothing is scheduled.</summary>
    public bool UpNextScheduled { get => _upNextScheduled; private set => Set(ref _upNextScheduled, value); }

    public string NothingScheduled => TodayCopy.NothingScheduled;

    /// <summary>The next schedule start or the sleep window, whichever comes first.</summary>
    public void RefreshUpNext(DateTime nowUtc)
    {
        var zone = TimeZoneInfo.Local;
        TodayCopy.ScheduledStart? next = null;
        var soonest = S.Schedules
            .Where(s => s.Enabled)
            .Select(s => (Schedule: s, At: ScheduleMatcher.NextStartUtc(s, nowUtc, zone)))
            .Where(x => x.At is not null)
            .OrderBy(x => x.At)
            .FirstOrDefault();
        if (soonest.Schedule is not null && S.FindTemplate(soonest.Schedule.TemplateId) is { } template)
            next = new TodayCopy.ScheduledStart(TimeZoneInfo.ConvertTimeFromUtc(soonest.At!.Value, zone),
                template.Name, template.SprintMinutes, template.Shield);

        var line = TodayCopy.UpNext(TimeZoneInfo.ConvertTimeFromUtc(nowUtc, zone), next,
            S.IsSleepBlockEnabled, S.SleepBlockStartTime, S.SleepBlockEndTime);
        UpNextScheduled = line is not null;
        UpNextWhen = line?.When ?? "";
        UpNextWhat = line?.What ?? TodayCopy.NothingScheduledHint;
    }

    /// <summary>Shift+1/2/3 only change the shield where the segmented buttons do: idle, on Today.</summary>
    private bool CanChangeShield() =>
        _main.CurrentPage == AppPage.Today && !_main.FirstRun.IsVisible && !IsRunning;

    // ------------------------------------------------ templates and schedules (F6)

    /// <summary>
    /// Today's chips, one per template in list order. Fresh rows on every
    /// refresh: refilled with the same objects, UI Automation loses the chips
    /// (see <see cref="TemplateRow"/>).
    /// </summary>
    public System.Collections.ObjectModel.ObservableCollection<TemplateRow> Templates { get; } = new();

    public RelayCommand ApplyTemplateCommand { get; }

    /// <summary>A template card's Start (#431): fills it in and starts, through every gate Start has.</summary>
    public RelayCommand StartTemplateCommand { get; }

    /// <summary>Up next's "Edit schedules": Plans, at its Schedules section (#433).</summary>
    public RelayCommand OpenPlansCommand { get; }

    /// <summary>The Templates card's "Edit templates": Plans, at its Templates section.</summary>
    public RelayCommand OpenTemplatesCommand { get; }

    /// <summary>The setup panel's "Edit blocklists": Plans, at its Blocklists section.</summary>
    public RelayCommand OpenBlocklistsCommand { get; }

    /// <summary>Hidden while a sprint or break runs (spec 3.5): a preset is for the next start.</summary>
    public bool TemplatesVisible => !IsRunning && !IsOnBreak && Templates.Count > 0;

    /// <summary>Called when a template is added, changed or removed on the Schedule page.</summary>
    public void RefreshTemplates()
    {
        Templates.Clear();
        foreach (var template in S.Templates) Templates.Add(new TemplateRow(template));
        Raise(nameof(TemplatesVisible));
        RefreshUpNext(DateTime.UtcNow);
    }

    /// <summary>
    /// The break length of the run under way, when it was begun from a
    /// template; null means Settings' break lengths. Saved with the sprint
    /// (<see cref="RunningSprint.TemplateBreakMinutes"/>).
    /// </summary>
    private int? _templateBreakMinutes;

    /// <summary>
    /// The break length of the template last applied to Today (a chip, or a
    /// schedule's start), taken up by <see cref="StartSprint"/> when the
    /// start happens: at once, or after F7's question is answered. A hand
    /// change of length, shield or cycle in between keeps it, as it keeps
    /// the rest of the preset; another chip replaces it.
    /// </summary>
    private int? _startingTemplateBreak;

    /// <summary>
    /// The template's name when a schedule starts it without asking (Ask
    /// first off). Taken up by <see cref="StartSprint"/> with the break, so
    /// that start's one notification names it (spec 3.3); null otherwise.
    /// </summary>
    private string? _startingAnnouncedName;

    /// <summary>
    /// A chip on Today: fills in length, shield, cycle and profile, and the
    /// template's break length for the next start. Each can still be changed
    /// (a preset, not a lock); the break stays with the preset until another
    /// chip or the start takes it.
    /// </summary>
    public void ApplyTemplate(StudyTemplate template)
    {
        if (IsRunning || IsOnBreak || _main.IsLocked) return;

        _startingTemplateBreak = template.BreakMinutes;
        if (SprintLengths.Contains(template.SprintMinutes))
        {
            PresetMinutes = template.SprintMinutes;
        }
        else
        {
            // Between the presets: the custom length, the same path as typing it.
            CustomMinutesText = template.SprintMinutes.ToString();
            IsCustomSelected = true;
        }
        SelectedShield = template.Shield;
        CycleSprints = template.CycleSprints;

        var profile = S.ProfileFor(template);
        if (!ReferenceEquals(profile, S.ActiveProfile)) SelectProfileCommand.Execute(profile);
        Log.Info($"template applied: {template.Name}");
    }

    /// <summary>
    /// Starts a template, from a schedule or the heads-up card. The same gates
    /// as Start (terms, first run, trial, can-start) apply, because it goes
    /// through <see cref="StartSprint"/>. <paramref name="skipOpenAppsPanel"/>
    /// is true only when the heads-up already named every open app this
    /// template will close (<see cref="HeadsUpNamedWhatWillClose"/>).
    /// <paramref name="announceByName"/> is true for a schedule that starts
    /// without asking: its "Light study started" stands in for "Sprint
    /// started", so one start sends one notification.
    /// </summary>
    public bool StartTemplate(StudyTemplate template, bool skipOpenAppsPanel, bool announceByName = false)
    {
        if (IsRunning || IsOnBreak) return false;
        ApplyTemplate(template);   // length, shield, cycle, profile and the break for this start
        _startingAnnouncedName = announceByName ? template.Name : null;
        if (skipOpenAppsPanel) _runningAppsAnswered = true;
        StartSprint();

        // Refused at a gate: nothing of this start may carry over to the next
        // one begun by hand. Waiting on F7's question is not a refusal, since
        // answering it starts this template.
        if (!IsRunning && !RunningAppsPanelVisible)
        {
            _runningAppsAnswered = false;
            _startingTemplateBreak = null;
            _startingAnnouncedName = null;
        }
        return IsRunning;
    }

    // ---- the heads-up card

    private ScheduleAction? _headsUp;

    /// <summary>The open apps the card said would be closed; empty when it named none.</summary>
    private IReadOnlyList<string> _headsUpNamed = Array.Empty<string>();

    /// <summary>
    /// Whether the apps the card named were named where the person could see
    /// them: the window was up (not minimised, not in the tray) when the card
    /// was shown, or the notification carrying the names was sent, or Start
    /// now was pressed on the card itself.
    /// </summary>
    private bool _headsUpNamesSeen;

    private bool _headsUpVisible;
    public bool HeadsUpVisible { get => _headsUpVisible; private set => Set(ref _headsUpVisible, value); }

    private string _headsUpTitle = "";
    public string HeadsUpTitle { get => _headsUpTitle; private set => Set(ref _headsUpTitle, value); }

    private string _headsUpText = "";
    public string HeadsUpText { get => _headsUpText; private set => Set(ref _headsUpText, value); }

    /// <summary>"17:00" or "5:00 PM": the card's start, for the notification's title.</summary>
    public string HeadsUpTimeText { get; private set; } = "";

    /// <summary>"Discord, Steam will be closed." as the card says it, or empty; for the notification's body.</summary>
    public string HeadsUpClosingText { get; private set; } = "";

    public RelayCommand StartNowCommand { get; }
    public RelayCommand SkipTodayCommand { get; }

    /// <summary>
    /// "Homework evening starts at 17:00", naming the open apps it will close
    /// so it doubles as the pre-sprint warning; "Homework evening is due
    /// now" when the start arrived and nobody had been asked, the same card
    /// naming the same apps; or "You missed Homework evening", which is only
    /// ever an offer.
    /// </summary>
    public void ShowHeadsUp(ScheduleAction action, StudyTemplate template)
    {
        _headsUp = action;
        var at = ScheduleText.Time((int)TimeZoneInfo.ConvertTimeFromUtc(action.StartUtc, TimeZoneInfo.Local).TimeOfDay.TotalMinutes);
        HeadsUpTimeText = at;
        var missed = action.Kind == ScheduleActionKind.OfferMissed;
        _headsUpNamed = missed ? Array.Empty<string>() : AppsItWouldClose(template);
        HeadsUpClosingText = _headsUpNamed.Count > 0 ? $"{string.Join(", ", _headsUpNamed)} will be closed." : "";
        var closing = HeadsUpClosingText.Length > 0 ? $" {HeadsUpClosingText}" : "";
        var locks = template.Shield == ShieldLevel.Sealed ? " The list locks until it ends." : "";

        HeadsUpTitle = action.Kind switch
        {
            ScheduleActionKind.OfferMissed => $"You missed {template.Name}",
            ScheduleActionKind.Start => $"{template.Name} is due now",
            _ => $"{template.Name} starts at {at}",
        };
        HeadsUpText = missed
            ? $"It was due at {at}. Start it now, or skip it for today."
            : $"{template.SprintMinutes} minutes at {template.Shield}.{closing}{locks}";
        // Named where someone could see it only if the window is up now; the
        // notification with the names, if it goes out, counts too.
        _headsUpNamesSeen = _main.IsWindowVisible;
        HeadsUpVisible = true;
        Log.Info($"schedule card shown: {action.Kind} for {template.Name}, naming {_headsUpNamed.Count} open app(s), "
                 + $"window {(_headsUpNamesSeen ? "up" : "hidden")}");
    }

    public void HideHeadsUp()
    {
        _headsUp = null;
        _headsUpNamed = Array.Empty<string>();
        _headsUpNamesSeen = false;
        HeadsUpClosingText = "";
        HeadsUpVisible = false;
    }

    /// <summary>The notification carrying the card's names went out, so they were named where the person could see them.</summary>
    public void HeadsUpNamesWereNotified() => _headsUpNamesSeen = true;

    /// <summary>
    /// Drops a card that has nothing left to offer: its schedule was switched
    /// off or deleted, or the late window has passed since its start (a
    /// missed start is offered for 30 minutes, no longer, and a card whose
    /// start never came is stale by the same clock). Run on every scheduler
    /// tick and whenever the Schedule page changes a schedule.
    /// </summary>
    public void DropStaleHeadsUp(DateTime nowUtc)
    {
        if (_headsUp is not { } headsUp) return;
        var reason = !headsUp.Schedule.Enabled || !S.Schedules.Contains(headsUp.Schedule)
            ? "its schedule is off or gone"
            : SchedulePlanner.CardHasExpired(headsUp.StartUtc, nowUtc) ? "its start is past the late window" : null;
        if (reason is null) return;
        HideHeadsUp();
        Log.Info($"schedule card dropped: {reason}");
    }

    /// <summary>
    /// Whether the card up is for this start (the schedule and the instant),
    /// so it has been asked about. False when nothing asked: the heads-up
    /// tick landed while a sprint or break was running, a hand sprint since
    /// hid the card, or the clock was moved past the heads-up.
    /// </summary>
    public bool HeadsUpIsFor(ScheduleAction action)
    {
        return _headsUp is { } card && card.Schedule.Id == action.Schedule.Id && card.StartUtc == action.StartUtc;
    }

    /// <summary>
    /// Whether F7's pre-sprint question has nothing left to say for this
    /// start: the template closes none of the apps that are open, or the card
    /// up for this start already named every one it will close, where the
    /// person could see it. The question exists so nobody loses work to a
    /// close nobody mentioned.
    /// </summary>
    public bool HeadsUpNamedWhatWillClose(ScheduleAction action, StudyTemplate template)
    {
        var closing = AppsItWouldClose(template);
        if (closing.Count == 0) return true;
        return HeadsUpIsFor(action) && _headsUpNamesSeen
            && closing.All(app => _headsUpNamed.Contains(app, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Blocked apps open now that this template's sprint would close: on its
    /// own blocklist, at Firm or Sealed, or at Soft with hard kill mode on (the
    /// blocker's own rule). Soft by itself closes nothing.
    /// </summary>
    private IReadOnlyList<string> AppsItWouldClose(StudyTemplate template) =>
        template.Shield >= ShieldLevel.Firm || S.HardKillModeEnabled
            ? _main.Blocker.RunningBlockedApps(S.ProfileFor(template))
            : Array.Empty<string>();

    private void StartNow()
    {
        if (_headsUp is not { } headsUp) return;
        var template = S.FindTemplate(headsUp.Schedule.TemplateId);
        // Pressed on the card itself, so whatever it names has been seen.
        _headsUpNamesSeen = true;
        var named = template is not null && HeadsUpNamedWhatWillClose(headsUp, template);
        HideHeadsUp();
        if (template is not null) StartTemplate(template, skipOpenAppsPanel: named);
    }

    /// <summary>Free, like skipping a break: no momentum, streak or goal is touched.</summary>
    private void SkipToday()
    {
        if (_headsUp is not { } headsUp) return;
        var schedule = headsUp.Schedule;
        schedule.Skip(TimeZoneInfo.ConvertTimeFromUtc(headsUp.StartUtc, TimeZoneInfo.Local).Date);
        _main.Schedule.RefreshWeek();
        _main.SaveSettings();
        HideHeadsUp();
        _main.Toast("Skipped for today. Your momentum is unchanged.");
        Log.Info($"schedule skipped for today: {schedule.Id}");
    }

    // ------------------------------------------- what is already running (F7)

    /// <summary>
    /// Blocked apps that were already open when Start was pressed.
    ///
    /// Empty whenever the panel is not showing.
    /// </summary>
    public System.Collections.ObjectModel.ObservableCollection<string> RunningBlockedApps { get; } = new();

    private bool _runningAppsPanelVisible;
    public bool RunningAppsPanelVisible
    {
        get => _runningAppsPanelVisible;
        private set
        {
            if (!Set(ref _runningAppsPanelVisible, value)) return;
            Raise(nameof(ReadyVisible));
        }
    }

    /// <summary>
    /// The apps themselves, on one line.
    ///
    /// A TextBlock rather than a list of them: a Border, a StackPanel and an
    /// ItemsControl's generated rows are not surfaced to UI Automation, so a
    /// list nobody can read back is a list no test can check and no screen
    /// reader can announce.
    /// </summary>
    public string RunningAppsSummary => string.Join(", ", RunningBlockedApps);

    public string RunningAppsTitle => RunningBlockedApps.Count == 1
        ? "One blocked app is open"
        : $"{RunningBlockedApps.Count} blocked apps are open";

    /// <summary>
    /// What happens to them, in the words of the shield actually selected.
    ///
    /// Soft does not close anything, so promising a close there would be a
    /// lie; at Firm and above the warning is worth being specific about,
    /// because the point of this panel is the chance to save first.
    /// </summary>
    public string RunningAppsExplanation => SelectedShield == ShieldLevel.Soft
        ? "At Soft they stay open — Basalt will just note them."
        : $"They will be asked to close when the sprint starts, with " +
          $"{GracefulClose.Grace.TotalSeconds:0} seconds to save.";

    private RelayCommand? _closeThemNowCommand;
    public RelayCommand CloseThemNowCommand =>
        _closeThemNowCommand ??= new RelayCommand(() => DismissRunningApps(closeThem: true));

    private RelayCommand? _startAnywayCommand;
    public RelayCommand StartAnywayCommand =>
        _startAnywayCommand ??= new RelayCommand(() => DismissRunningApps(closeThem: false));

    private RelayCommand? _notNowCommand;
    /// <summary>
    /// The way back (overhaul item 7a): the question used to offer only two
    /// ways to start, with Start, Set up and the plan field hidden behind it.
    /// "Not now" starts nothing and closes nothing; Today is ready again, as it
    /// was before Start was pressed. Escape presses it (IsCancel in the view).
    /// </summary>
    public RelayCommand NotNowCommand =>
        _notNowCommand ??= new RelayCommand(LeaveRunningAppsQuestion);

    private void LeaveRunningAppsQuestion()
    {
        if (!RunningAppsPanelVisible) return;

        Log.Info($"pre-sprint: not now, with {RunningBlockedApps.Count} blocked app(s) open");
        RunningAppsPanelVisible = false;
        RunningBlockedApps.Clear();
        Raise(nameof(RunningAppsTitle));
        Raise(nameof(RunningAppsSummary));

        // Nothing of the start that was asked about carries over: the next
        // press of Start asks again, and announces itself as a sprint begun by
        // hand. What a template filled in (length, shield, its break) stays,
        // because Today still shows it.
        _runningAppsAnswered = false;
        _startingAnnouncedName = null;
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>
    /// Set while the panel's answer is being acted on, so StartSprint knows not
    /// to put the panel straight back up.
    /// </summary>
    private bool _runningAppsAnswered;

    private void DismissRunningApps(bool closeThem)
    {
        if (!RunningAppsPanelVisible) return;

        RunningAppsPanelVisible = false;
        _runningAppsAnswered = true;
        Log.Info(closeThem
            ? $"pre-sprint: closing {RunningBlockedApps.Count} blocked app(s) first"
            : $"pre-sprint: starting with {RunningBlockedApps.Count} blocked app(s) open");

        // "Close them now" is not a separate closing path: starting the sprint
        // is what closes them, and it does it the same way as always — warning
        // first, grace period, then force. The difference the customer asked
        // for is that they said yes to it.
        //
        // "Start anyway" at Soft genuinely leaves them alone; at Firm the
        // shield still closes them, which is what the shield is for, and the
        // panel has just told them so.
        StartSprint();
    }
}
