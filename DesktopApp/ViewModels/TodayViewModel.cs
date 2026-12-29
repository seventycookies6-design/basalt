using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using FlowShield.Infrastructure;
using FlowShield.Models;
using FlowShield.Services;

namespace FlowShield.ViewModels;


public partial class TodayViewModel : ViewModelBase
{
    private readonly MainViewModel _main;
    private readonly DispatcherTimer _tick;

    private FocusSession? _current;

    /// <summary>The running sprint's end on its own timeline (see <see cref="SprintNow"/>).</summary>
    private DateTime _endsAtUtc;

    /// <summary>
    /// The running sprint's time, on a count the PC's clock cannot move
    /// (overhaul item 8). Null when no sprint is running.
    /// </summary>
    private SprintClock? _clock;

    /// <summary>
    /// The monotonic count the sprint is timed on. Environment.TickCount64
    /// rather than Stopwatch: on Windows it keeps counting while the PC is
    /// asleep or hibernating, and a sprint's time has to run out with the lid
    /// shut. The reasoning is in <see cref="SprintClock"/>.
    /// </summary>
    private static long MonotonicMs => Environment.TickCount64;

    /// <summary>
    /// "Now" for every rule about the running sprint: its start plus the time
    /// that has really passed. The same as the PC's clock until someone
    /// changes that clock, and then still right.
    /// </summary>
    private DateTime SprintNow => _clock?.Now(MonotonicMs) ?? DateTime.UtcNow;

    /// <summary>
    /// Blocks enforced during the sprint currently running.
    ///
    /// Not the blocker's EnforcementCount, which counts everything since the
    /// process started — attributing that to one sprint inflated every session
    /// after the first.
    /// </summary>
    private int _blocksThisSprint;
    private int _closedThisSprint;
    private int _nudgesThisSprint;
    private readonly StoppedApps _stoppedThisSprint = new();

    public TodayViewModel(MainViewModel main)
    {
        _main = main;
        _whatsNew = new WhatsNewAnnouncement(S, main.Updates.CurrentVersion);
        DismissWhatsNewCommand = new RelayCommand(() =>
        {
            _whatsNew.Dismiss(S);
            _main.SaveSettings();
            Raise(nameof(WhatsNewVisible));
        });
        DismissRecoveryNoticeCommand = new RelayCommand(() =>
        {
            S.RecoveryNotice = null;
            _main.SaveSettings();
            Raise(nameof(RecoveryNoticeVisible));
        });
        ShowDataFolderCommand = new RelayCommand(() => _main.OpenUrl(_main.SettingsService.SettingsDirectory));

        // Normal priority (#319), as the scheduler's since #316: WPF's default,
        // Background, sits below input, rendering and the calls that serve UI
        // Automation, and a busy UI thread can hold Background ticks back for
        // a minute. The tick is light (a few properties, a save every 30 s);
        // its last one does what the End button does.
        _tick = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromSeconds(1) };
        _tick.Tick += (_, _) => OnTimerTick();

        StartCommand = new RelayCommand(StartSprint, CanStart);
        StopCommand = new RelayCommand(() => RequestEnd(), () => IsRunning);
        KeepGoingCommand = new RelayCommand(() => CloseEndPanel(keepGoing: true));
        DismissMilestoneCommand = new RelayCommand(() => MilestoneNoticeVisible = false);
        EndAnywayCommand = new RelayCommand(EndAnyway);
        SaveJournalCommand = new RelayCommand(SaveJournal, () => JournalPromptVisible);
        GetProCommand = new RelayCommand(() => _main.OpenUpgradePage());

        // F4: Space on Today starts or ends the sprint, the same as clicking
        // StartSprintButton/StopSprintButton. Guarded so a space typed into
        // the intention field (or any text box) never also toggles a sprint.
        ToggleOrEndCommand = new RelayCommand(TogglePrimary, CanUseSpaceShortcut);

        // F4: Shift+1/2/3 pick a shield, the same as clicking the segmented
        // buttons — Ctrl+1..5 is reserved for page navigation (issue #37).
        SelectShieldSoftCommand = new RelayCommand(() => SelectedShield = ShieldLevel.Soft, CanChangeShield);
        SelectShieldFirmCommand = new RelayCommand(() => SelectedShield = ShieldLevel.Firm, CanChangeShield);
        SelectShieldSealedCommand = new RelayCommand(() => SelectedShield = ShieldLevel.Sealed, CanChangeShield);

        // F5: breaks and cycles. Three buttons on the summary card and the
        // cycle chooser above it; every rule they follow lives in CycleState.
        StartBreakCommand = new RelayCommand(StartBreak, () => StartBreakVisible);
        SkipBreakCommand = new RelayCommand(SkipBreak, () => IsOnBreak);
        StartNextSprintCommand = new RelayCommand(StartNextSprint, () => BreakOfferVisible || IsOnBreak);

        // F6: the template chips, and the heads-up card a schedule puts up.
        ApplyTemplateCommand = new RelayCommand(p =>
        {
            if (p is not TemplateRow row) return;
            _main.CurrentPage = AppPage.Today;
            ApplyTemplate(row.Template);
        }, _ => ReadyVisible && !_main.IsLocked);
        StartTemplateCommand = new RelayCommand(p =>
        {
            if (p is not TemplateRow row) return;
            _main.CurrentPage = AppPage.Today;
            StartTemplate(row.Template, skipOpenAppsPanel: false);
        }, _ => ReadyVisible && !_main.IsLocked);
        OpenPlansCommand = new RelayCommand(() => _main.OpenPlans(PlansSection.Schedules));
        OpenTemplatesCommand = new RelayCommand(() => _main.OpenPlans(PlansSection.Templates));
        OpenBlocklistsCommand = new RelayCommand(() => _main.OpenPlans(PlansSection.Blocklists));
        StartNowCommand = new RelayCommand(StartNow);
        SkipTodayCommand = new RelayCommand(SkipToday);

        _customMinutesText = S.LastCustomSprintMinutes.ToString();
        _customMinutes = S.LastCustomSprintMinutes;
        _cycleSprints = S.CycleSprints;

        RefreshStats();
        RefreshTemplates();
        RefreshClockLines();
        RefreshUpNext(DateTime.UtcNow);
        ShowIdleStatus(RingCaption.Ready);
    }

    private AppSettings S => _main.Settings;

    private readonly WhatsNewAnnouncement _whatsNew;
    public bool WhatsNewVisible => _whatsNew.Visible;
    public string WhatsNewTitle => _whatsNew.Title;
    public IReadOnlyList<ReleaseNoteLine> WhatsNewLines => _whatsNew.Lines;
    public RelayCommand DismissWhatsNewCommand { get; }

    // ---- "Basalt restored a backup" / "could not read its settings" ----
    // Shown until OK is pressed, on every launch, because the alternative is a
    // customer who finds a week of sprints gone and never learns why.
    public bool RecoveryNoticeVisible => S.RecoveryNotice?.NeedsNotice == true;
    public string RecoveryNoticeTitle => S.RecoveryNotice is { } report ? SettingsRecoveryCopy.Title(report) : "";
    public string RecoveryNoticeText => S.RecoveryNotice is { } report ? SettingsRecoveryCopy.Body(report, DateTime.Now) : "";
    public RelayCommand DismissRecoveryNoticeCommand { get; }
    public RelayCommand ShowDataFolderCommand { get; }

    public RelayCommand StartCommand { get; }

    /// <summary>The end button: cancels, ends, or opens the end panel, depending on the shield (F2).</summary>
    public RelayCommand StopCommand { get; }

    public RelayCommand KeepGoingCommand { get; }

    /// <summary>Closes the milestone card. The milestone stays listed on History.</summary>
    public RelayCommand DismissMilestoneCommand { get; }
    public RelayCommand EndAnywayCommand { get; }
    public RelayCommand SaveJournalCommand { get; }

    /// <summary>Space on Today (F4): the same TogglePrimary the tray's Start/End reuses.</summary>
    public RelayCommand ToggleOrEndCommand { get; }

    /// <summary>Shift+1/2/3 on Today (F4).</summary>
    public RelayCommand SelectShieldSoftCommand { get; }
    public RelayCommand SelectShieldFirmCommand { get; }
    public RelayCommand SelectShieldSealedCommand { get; }

    // ------------------------------------------------ the mini timer (item 23)

    /// <summary>Raised by "Mini timer" in the running state. MainWindow opens the small always-on-top countdown.</summary>
    public event EventHandler? MiniTimerRequested;

    private RelayCommand? _showMiniTimerCommand;
    /// <summary>Only asks for the mini timer to be shown: it cannot start, change or end anything.</summary>
    public RelayCommand ShowMiniTimerCommand => _showMiniTimerCommand ??= new RelayCommand(
        () => MiniTimerRequested?.Invoke(this, EventArgs.Empty), () => IsRunning || IsOnBreak);


    // ---------------------------------------------------------------- timer

    private bool _isRunning;
    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (!Set(ref _isRunning, value)) return;
            Raise(nameof(NotRunning));
            Raise(nameof(SprintRingVisible));
            Raise(nameof(PrimaryActionLabel));
            Raise(nameof(SessionStateText));
            Raise(nameof(SealedRestartHintVisible));
            Raise(nameof(SealedCostVisible));
            Raise(nameof(SoftHardKillHintVisible));
            Raise(nameof(EndButtonVisible));
            Raise(nameof(EndButtonLabel));
            Raise(nameof(CanSwitchProfile));
            Raise(nameof(TemplatesVisible));
            Raise(nameof(GlowVisible));
            Raise(nameof(MomentumTodayVisible));
            Raise(nameof(RunningVisible));
            Raise(nameof(ResultVisible));
            Raise(nameof(RingVisible));
            RaiseSprintOptions();
            RefreshClockLines();
        }
    }

    public bool NotRunning => !IsRunning;

    /// <summary>
    /// When the running sprint is due to finish, in UTC. Default when nothing is
    /// running. Read by the Soft notice (F7), which names the time the blocklist
    /// holds until.
    /// </summary>
    /// <summary>
    /// When the running sprint ends, by the PC's clock as it reads now. For
    /// showing only ("until 10:19 PM"); if the clock has been changed
    /// mid-sprint the time shown moves with it, and the sprint's length does not.
    /// </summary>
    public DateTime EndsAtUtc => _clock?.DisplayEndUtc(MonotonicMs, DateTime.UtcNow) ?? _endsAtUtc;

    private TimeSpan _remaining;
    /// <summary>Time left in the running sprint; drives the tray countdown (F19).</summary>
    public TimeSpan Remaining { get => _remaining; private set => Set(ref _remaining, value); }

    private string _remainingText = "25:00";
    public string RemainingText { get => _remainingText; private set => Set(ref _remainingText, value); }

    private double _progress;
    /// <summary>0→1 completion of the current sprint — or break (F5); drives the ring.</summary>
    public double Progress
    {
        get => _progress;
        private set
        {
            if (!Set(ref _progress, value)) return;
            Raise(nameof(SprintRingVisible));
            Raise(nameof(BreakRingVisible));
        }
    }

    public string PrimaryActionLabel => IsRunning ? "End sprint" : "Start sprint";

    // Every line comes from RingCaption (the break's from BreakCopy.Caption), whose
    // list tier 5 lays out inside the ring (#304).
    private string _sessionStateText = RingCaption.NothingBlocked;
    /// <summary>The Now card's status line, beside "Now" (#431).</summary>
    public string SessionStateText { get => _sessionStateText; private set => Set(ref _sessionStateText, value); }

    /// <summary>What the idle status line leads with (RingCaption's constants).</summary>
    private string _statusLead = RingCaption.Ready;

    /// <summary>
    /// An idle status line: what just happened, then what is blocked now,
    /// which depends on the nightly sleep window (RingCaption.Status).
    /// </summary>
    private void ShowIdleStatus(string lead)
    {
        _statusLead = lead;
        SessionStateText = RingCaption.Status(lead, AppBlockerService.IsWithinSleepWindow(S));
    }

    private string _intentionDisplayText = "";
    /// <summary>The running sprint's intention, shown under the timer (F13).</summary>
    public string IntentionDisplayText { get => _intentionDisplayText; private set => Set(ref _intentionDisplayText, value); }

    private bool _intentionDisplayVisible;
    public bool IntentionDisplayVisible { get => _intentionDisplayVisible; private set => Set(ref _intentionDisplayVisible, value); }

    // ------------------------------------------------------------- controls

    public int[] SprintLengths { get; } = { 15, 25, 45, 60, 90 };

    /// <summary>The length the next sprint will run, preset or custom.</summary>
    private int _selectedMinutes = 25;
    public int SelectedMinutes
    {
        get => _selectedMinutes;
        set
        {
            if (!Set(ref _selectedMinutes, value)) return;
            Raise(nameof(PresetMinutes));
            Raise(nameof(CycleDescription));
            Raise(nameof(SprintOptionsSummary));
            UpdateIdleDisplay();
        }
    }

    /// <summary>
    /// What the preset radio buttons bind to. While Custom is selected this is
    /// 0, so no preset lights up even when the typed value happens to equal
    /// one — otherwise WPF's radio group would uncheck Custom under the user
    /// as they typed "15" on the way to "150". Choosing a preset writes here
    /// and leaves custom mode.
    /// </summary>
    public int PresetMinutes
    {
        get => _isCustomSelected ? 0 : _selectedMinutes;
        set
        {
            if (!SprintLengths.Contains(value)) return;
            if (_isCustomSelected)
            {
                _isCustomSelected = false;
                Raise(nameof(IsCustomSelected));
                Raise(nameof(CustomInputVisible));
            }
            SelectedMinutes = value;
            Raise(nameof(PresetMinutes));
        }
    }

    // ------------------------------------------- custom sprint length (roadmap 2.3)

    public const int CustomMinMinutes = 5;
    public const int CustomMaxMinutes = 240;

    /// <summary>Parsed from <see cref="CustomMinutesText"/>; null when the text isn't a whole number.</summary>
    private int? _customMinutes;
    private string _customMinutesText = "";

    /// <summary>
    /// Bound to the text box as a string, so "abc" or "" is rejected with a
    /// message rather than silently leaving the previous length in place.
    /// </summary>
    public string CustomMinutesText
    {
        get => _customMinutesText;
        set
        {
            if (!Set(ref _customMinutesText, value ?? "")) return;
            _customMinutes = int.TryParse(_customMinutesText.Trim(), out var parsed) ? parsed : null;
            Raise(nameof(CustomMinutes));
            Raise(nameof(IsCustomMinutesValid));
            Raise(nameof(CustomMinutesError));
            Raise(nameof(CustomMinutesErrorVisible));
            RaiseSprintOptions();
            ApplyCustomMinutes();
        }
    }

    /// <summary>The custom length in minutes, or 0 if the text isn't a valid one.</summary>
    public int CustomMinutes => IsCustomMinutesValid ? _customMinutes!.Value : 0;

    public bool IsCustomMinutesValid =>
        _customMinutes is >= CustomMinMinutes and <= CustomMaxMinutes;

    public string CustomMinutesError => IsCustomMinutesValid
        ? ""
        : $"Choose between {CustomMinMinutes} and {CustomMaxMinutes} minutes.";

    public bool CustomMinutesErrorVisible => _isCustomSelected && !IsCustomMinutesValid;

    private bool _isCustomSelected;
    public bool IsCustomSelected
    {
        get => _isCustomSelected;
        set
        {
            if (value == _isCustomSelected) return;

            // The radio's two-way binding writes true before any command runs,
            // so the lock check has to live here or the trial-expired user gets
            // the feature anyway.
            if (value && _main.IsLocked)
            {
                Raise(nameof(IsCustomSelected));
                _main.OpenUpgradePage();
                return;
            }

            _isCustomSelected = value;
            Raise(nameof(IsCustomSelected));
            Raise(nameof(CustomInputVisible));
            Raise(nameof(CustomMinutesErrorVisible));
            Raise(nameof(PresetMinutes));
            RaiseSprintOptions();
            if (value) ApplyCustomMinutes();
        }
    }

    public bool CustomInputVisible => _isCustomSelected;

    public RelayCommand GetProCommand { get; }

    /// <summary>
    /// In custom mode with a valid number: make it the sprint length and
    /// remember it, so it survives a restart and is the default next time.
    /// Invalid input changes nothing and Start stays disabled.
    /// </summary>
    private void ApplyCustomMinutes()
    {
        if (!_isCustomSelected || !IsCustomMinutesValid) return;

        SelectedMinutes = _customMinutes!.Value;
        if (S.LastCustomSprintMinutes != _customMinutes.Value)
        {
            S.LastCustomSprintMinutes = _customMinutes.Value;
            _main.SaveSettings();
        }
    }

    /// <summary>Start is allowed unless custom mode is on with nothing valid typed.</summary>
    private bool CanStart() => !IsRunning && (!_isCustomSelected || IsCustomMinutesValid);

    public ShieldLevel[] ShieldLevels { get; } = { ShieldLevel.Soft, ShieldLevel.Firm, ShieldLevel.Sealed };

    private ShieldLevel _selectedShield = ShieldLevel.Firm;
    public ShieldLevel SelectedShield
    {
        get => _selectedShield;
        set
        {
            if (!Set(ref _selectedShield, value)) return;
            Raise(nameof(ShieldDescription));
            Raise(nameof(ShieldBestFor));
            Raise(nameof(SealedRestartHintVisible));
            Raise(nameof(SealedCostVisible));
            Raise(nameof(SealedCostText));
            Raise(nameof(SoftHardKillHintVisible));
            Raise(nameof(SprintOptionsSummary));
            // A paused cycle's card says what its next sprint does to open apps.
            if (CyclePaused) Raise(nameof(BreakPanelText));
        }
    }

    /// <summary>
    /// A Sealed sprint survives a reboot only if Basalt starts again at
    /// sign-in, so say so before someone relies on it.
    /// </summary>
    public bool SealedRestartHintVisible =>
        !IsRunning && SelectedShield == ShieldLevel.Sealed && !S.StartWithWindows;

    public string ShieldDescription => ShieldCopy.Promise(SelectedShield);

    public string ShieldBestFor => ShieldCopy.BestFor(SelectedShield);

    /// <summary>
    /// Soft only records and nudges while hard kill mode is off, so when it is
    /// on the promise must not lie.
    /// </summary>
    public bool SoftHardKillHintVisible =>
        !IsRunning && SelectedShield == ShieldLevel.Soft && S.HardKillModeEnabled;


    // -------------------------------------------------------------- actions

    public void TogglePrimary()
    {
        if (IsRunning) RequestEnd();
        else StartSprint();
    }

    /// <summary>
    /// The Space shortcut only fires on Today, and never while a text box has
    /// focus — typing a space into the intention field (or anywhere else)
    /// must stay a space, not also start or end a sprint (F4). Also refused
    /// while the first-run wizard covers the page: its own Start/Next/Back
    /// buttons are what should respond to a key press there, not Today's.
    /// </summary>
    private bool CanUseSpaceShortcut() =>
        _main.CurrentPage == AppPage.Today && !_main.FirstRun.IsVisible
        && Keyboard.FocusedElement is not TextBox
        // Space in the open setup panel picks the focused option (#431).
        && !SprintOptionsVisible;


    /// <summary>
    /// The break offer that follows a sprint (F5).
    ///
    /// Only a completed sprint earns one: ending early is F2's territory, and a
    /// break for stopping would pay for the thing the shields exist to make
    /// harder. In a cycle with a sprint still to come the break starts by
    /// itself, which is what "sprint → break → sprint, automatically" means.
    /// </summary>

    public void UpdateIdleDisplay()
    {
        if (IsRunning || IsOnBreak) return;
        RemainingText = $"{SelectedMinutes:00}:00";
        Progress = 0;
        RefreshClockLines();
    }

    /// <summary>
    /// Counts one enforcement against the running sprint, and against
    /// <paramref name="name"/> on the summary card's list (#349).
    /// </summary>
    public void RecordBlock(bool terminated, string name)
    {
        if (!IsRunning) return;
        _blocksThisSprint++;
        if (terminated) _closedThisSprint++;
        else _nudgesThisSprint++;
        _stoppedThisSprint.Record(name, terminated);
        Raise(nameof(SprintBlocksText));
    }

    /// <summary>
    /// A blocked app that is still running after the shield tried to close it
    /// (overhaul item 5): takes back the "closed" it was counted as.
    /// </summary>
    public void RecordCouldNotClose(string name)
    {
        if (!IsRunning) return;
        if (_stoppedThisSprint.RecordCouldNotClose(name) && _closedThisSprint > 0) _closedThisSprint--;
    }

    private bool _progressExpanded;
    public bool ProgressExpanded
    {
        get => _progressExpanded;
        set => Set(ref _progressExpanded, value);
    }


    public void OnTierChanged()
    {
        Raise(nameof(SelectedShield));
        Raise(nameof(ShieldDescription));
        Raise(nameof(ShieldBestFor));
    }
}
