using FlowShield.Infrastructure;
using FlowShield.Models;
using FlowShield.Services;

namespace FlowShield.ViewModels;

public class SleepBlockingViewModel : ViewModelBase
{
    private readonly MainViewModel _main;

    public SleepBlockingViewModel(MainViewModel main)
    {
        _main = main;
        _startText = SleepWindowEdit.Shown(main.Settings.SleepBlockStartTime);
        _endText = SleepWindowEdit.Shown(main.Settings.SleepBlockEndTime);

        SaveCommand = new RelayCommand(Save);
        GetProCommand = new RelayCommand(() => _main.OpenUpgradePage());
        RefreshStatus();
    }

    public RelayCommand SaveCommand { get; }
    public RelayCommand GetProCommand { get; }

    /// <summary>Bought, or inside the free trial.</summary>
    public bool HasAccess => _main.HasAccess;

    public bool IsLocked => _main.IsLocked;

    public bool IsEnabled
    {
        get => _main.Settings.IsSleepBlockEnabled;
        set
        {
            if (value && _main.IsLocked)
            {
                _main.Toast("Your free trial has ended. Buy Basalt to use sleep blocking.");
                Raise();               // snap the toggle back
                return;
            }
            if (_main.Settings.IsSleepBlockEnabled == value) return;

            _main.Settings.IsSleepBlockEnabled = value;
            _main.SaveSettings();
            Raise();
            RefreshStatus();
            Log.Info($"sleep blocking {(value ? "enabled" : "disabled")}");
        }
    }

    private string _startText;
    public string StartText
    {
        get => _startText;
        set { if (Set(ref _startText, value)) EditProblemText = ""; }
    }

    private string _endText;
    public string EndText
    {
        get => _endText;
        set { if (Set(ref _endText, value)) EditProblemText = ""; }
    }

    private string _editProblemText = "";
    /// <summary>
    /// Why the typed times were not saved; empty when there is nothing to say.
    /// Its own line, so <see cref="StatusText"/> can keep describing the
    /// window that is actually saved.
    /// </summary>
    public string EditProblemText { get => _editProblemText; private set => Set(ref _editProblemText, value); }

    private string _statusText = "";
    public string StatusText { get => _statusText; private set => Set(ref _statusText, value); }

    private string _windowText = "";
    public string WindowText { get => _windowText; private set => Set(ref _windowText, value); }

    private string _rowDetail = "";
    /// <summary>
    /// Plans' sleep-blocking row (#433): "22:00 to 06:00, every night" (or
    /// "10:00 PM to 6:00 AM" on a 12-hour PC), from the
    /// saved window rather than what is being typed in its editor.
    /// </summary>
    public string RowDetail { get => _rowDetail; private set => Set(ref _rowDetail, value); }

    // ---- Sleep-window ring (UI-SPEC.md A3): reuses the Today timer-ring's
    // dash-array trick (Theme.xaml's ProgressDash resource) with a rotation
    // offset, so the arc starts at the window's start time instead of always
    // at 12 o'clock. Both are presentation-only doubles, recomputed whenever
    // the window changes.

    private double _windowSweepFraction;
    /// <summary>The window's length as a fraction of 24h (0..1), handling a
    /// window that crosses midnight. Feeds the ring's StrokeDashArray via
    /// the shared ProgressDash converter, exactly like the Today ring's
    /// Progress.</summary>
    public double WindowSweepFraction { get => _windowSweepFraction; private set => Set(ref _windowSweepFraction, value); }

    private double _windowStartAngle;
    /// <summary>Degrees to rotate the arc so it begins at the start time's
    /// clock position (0 = midnight/top after the ring's own -90° offset,
    /// 360 = a full day). Bound to a RenderTransform Angle alongside the
    /// ring's existing -90° so the dash pattern's "on" segment starts there
    /// instead of at 12 o'clock.</summary>
    public double WindowStartAngle { get => _windowStartAngle; private set => Set(ref _windowStartAngle, value); }

    private static double SweepFraction(TimeSpan start, TimeSpan end)
    {
        var minutes = (end - start).TotalMinutes;
        if (minutes <= 0) minutes += TimeSpan.FromDays(1).TotalMinutes;
        return Math.Clamp(minutes / TimeSpan.FromDays(1).TotalMinutes, 0, 1);
    }

    private void Save()
    {
        if (_main.IsLocked)
        {
            _main.Toast("Your free trial has ended. Buy Basalt to use sleep blocking.");
            return;
        }

        if (SleepWindowEdit.Problem(StartText, EndText, out var start, out var end) is { } problem)
        {
            // The saved window's own line stays below; this is about the boxes.
            EditProblemText = problem;
            return;
        }

        Apply(start, end);
        _main.Toast("Sleep window saved.");
    }

    private void Apply(TimeSpan start, TimeSpan end)
    {
        _main.Settings.SleepBlockStartTime = start;
        _main.Settings.SleepBlockEndTime = end;
        _main.SaveSettings();
        ShowSaved();
        Log.Info($"sleep window saved: {Format(start)} to {Format(end)}");
    }

    /// <summary>Puts the saved window back in the boxes and clears any complaint about them.</summary>
    private void ShowSaved()
    {
        StartText = SleepWindowEdit.Shown(_main.Settings.SleepBlockStartTime);
        EndText = SleepWindowEdit.Shown(_main.Settings.SleepBlockEndTime);
        EditProblemText = "";
        RefreshStatus();
    }

    /// <summary>
    /// Done on the editor (overhaul item 18). It used to only hide the editor,
    /// leaving typed times in the boxes as though they were in force. Valid
    /// edits are saved, ones that cannot be saved are dropped, and a toast
    /// says which. Nothing is said when nothing was changed.
    /// </summary>
    public void FinishEditing()
    {
        // The boxes are disabled once the trial has ended; nothing typed there is kept.
        if (_main.IsLocked) { ShowSaved(); return; }

        var result = SleepWindowEdit.OnDone(StartText, EndText,
            _main.Settings.SleepBlockStartTime, _main.Settings.SleepBlockEndTime);
        if (result.Outcome == SleepWindowEditOutcome.Save) Apply(result.Start, result.End);
        else ShowSaved();
        if (result.Message.Length > 0) _main.Toast(result.Message);
    }

    public void RefreshStatus()
    {
        // Today's Up next and status line name the sleep window (#431). Null
        // while MainViewModel is still building its pages.
        _main.Today?.RefreshNow(DateTime.UtcNow);
        var enabled = _main.Settings.IsSleepBlockEnabled;
        var inWindow = AppBlockerService.IsWithinSleepWindow(_main.Settings);

        // Everything here is the saved window, never the boxes: a time being
        // typed is not in force until Save window or Done stores it (item 18).
        // Written as the PC writes a time (item 20), like every other time shown.
        var savedStart = TimeText.Time(_main.Settings.SleepBlockStartTime);
        var savedEnd = TimeText.Time(_main.Settings.SleepBlockEndTime);
        WindowText = $"{savedStart} → {savedEnd}";
        RowDetail = $"{savedStart} to {savedEnd}, every night";

        WindowSweepFraction = SweepFraction(_main.Settings.SleepBlockStartTime, _main.Settings.SleepBlockEndTime);
        WindowStartAngle = -90 + _main.Settings.SleepBlockStartTime.TotalMinutes / TimeSpan.FromDays(1).TotalMinutes * 360.0;

        StatusText = _main.IsLocked
            ? "Your free trial has ended. Buy Basalt to schedule a nightly shield."
            : !enabled
                ? "Scheduled blocking is off."
                : inWindow
                    ? $"Active now. The shield is up until {savedEnd}."
                    : $"Armed. The shield raises itself at {savedStart}.";

        Raise(nameof(HasAccess));
        Raise(nameof(IsLocked));
        Raise(nameof(IsEnabled));
    }

    public void OnTierChanged()
    {
        // A locked app must not keep closing programs every night.
        if (_main.IsLocked && _main.Settings.IsSleepBlockEnabled)
        {
            _main.Settings.IsSleepBlockEnabled = false;
            _main.SaveSettings();
        }
        RefreshStatus();
    }

    /// <summary>Accepts the PC's format and 24-hour: 22:00, 2200, 10pm, 10:30 PM. The rule lives in <see cref="SleepWindowEdit"/>.</summary>
    public static bool TryParse(string? input, out TimeSpan value) => SleepWindowEdit.TryParse(input, out value);

    /// <summary>"22:00", always 24-hour: for the log. The screen uses <see cref="TimeText"/>.</summary>
    public static string Format(TimeSpan t) => SleepWindowEdit.Format(t);

    /// <summary>The caption under the boxes, with an example in the PC's own format.</summary>
    public string TimeHintText => SleepWindowEdit.Hint();
}
