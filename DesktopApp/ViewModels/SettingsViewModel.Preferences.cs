using System.Collections.ObjectModel;
using System.Linq;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using FlowShield.Infrastructure;
using FlowShield.Models;
using FlowShield.Services;

namespace FlowShield.ViewModels;


public partial class SettingsViewModel
{
    // ----------------------------------------------------------- preferences

    public bool StartWithWindows
    {
        get => _main.Settings.StartWithWindows;
        set
        {
            if (_main.Settings.StartWithWindows == value) return;
            _main.Settings.StartWithWindows = value;
            // This is an explicit user action, so it applies to whichever copy
            // is running. Only the automatic launch-time repair is install-only.
            StartupEntry.Set(value);
            _main.SaveSettings();
            Raise();
        }
    }

    public bool HardKillModeEnabled
    {
        get => _main.Settings.HardKillModeEnabled;
        set
        {
            if (value && _main.IsLocked)
            {
                _main.Toast("Your free trial has ended. Buy Basalt to use hard kill mode.");
                Raise();
                return;
            }
            if (_main.Settings.HardKillModeEnabled == value) return;
            _main.Settings.HardKillModeEnabled = value;
            _main.SaveSettings();
            Raise();
        }
    }

    /// <summary>
    /// The Soft shield's full-screen notice (F7). Soft never closes anything on
    /// its own — the notice's Close is the user's choice — so this is the only
    /// thing it does that is visible from outside Basalt, which is also
    /// why someone might want it off.
    /// </summary>
    public bool ShowSoftOverlayEnabled
    {
        get => _main.Settings.ShowSoftOverlayEnabled;
        set
        {
            if (_main.Settings.ShowSoftOverlayEnabled == value) return;
            _main.Settings.ShowSoftOverlayEnabled = value;
            _main.SaveSettings();
            Raise();
        }
    }

    /// <summary>The switch's caption, ending in the notice's own note so the two can't drift apart.</summary>
    public string SoftOverlayCaption =>
        "When a blocked app comes to the front during a Soft sprint, or a browser tab names a "
        + "blocked website during any sprint, Basalt says so over it. "
        + SoftOverlayCopy.CloseNote;

    public bool MinimizeToTrayOnClose
    {
        get => _main.Settings.MinimizeToTrayOnClose;
        set
        {
            if (_main.Settings.MinimizeToTrayOnClose == value) return;
            _main.Settings.MinimizeToTrayOnClose = value;
            _main.SaveSettings();
            Raise();
        }
    }

    /// <summary>
    /// Off by default (F4). MainWindow reacts to this changing by
    /// registering or unregistering Ctrl+Alt+F with <c>RegisterHotKey</c>,
    /// and turns it back off through this same setter if the combination
    /// turns out to be taken by another app.
    /// </summary>
    public bool GlobalHotkeyEnabled
    {
        get => _main.Settings.GlobalHotkeyEnabled;
        set
        {
            if (_main.Settings.GlobalHotkeyEnabled == value) return;
            _main.Settings.GlobalHotkeyEnabled = value;
            _main.SaveSettings();
            Raise();
        }
    }

    /// <summary>
    /// The mini timer opening by itself (overhaul item 23). MainWindow reacts
    /// to this changing, so the switch takes effect while a sprint runs.
    /// </summary>
    public bool ShowMiniTimerWhenAway
    {
        get => _main.Settings.ShowMiniTimerWhenAway;
        set
        {
            if (_main.Settings.ShowMiniTimerWhenAway == value) return;
            _main.Settings.ShowMiniTimerWhenAway = value;
            _main.SaveSettings();
            Raise();
        }
    }

    public string ShowMiniTimerWhenAwayLabel => MiniTimerCopy.SwitchLabel;
    public string ShowMiniTimerWhenAwayCaption => MiniTimerCopy.SwitchCaption;

    // ----------------------------------------------------------- appearance

    /// <summary>
    /// System, Dark or Light (F21, DESIGN_SYSTEM.md §12). System is the
    /// default and follows Windows' own app theme, changing with it while the
    /// app runs. Applied straight away, then saved — the tokens dictionary is
    /// swapped by <see cref="ThemeService"/>, nothing restarts.
    /// </summary>
    public AppTheme Theme
    {
        get => _main.Settings.Theme;
        set
        {
            if (_main.Settings.Theme == value) return;
            _main.Settings.Theme = value;
            ThemeService.Apply(value);
            _main.SaveSettings();
            Raise();
            Raise(nameof(ThemeIsSystem));
            Raise(nameof(ThemeIsDark));
            Raise(nameof(ThemeIsLight));
        }
    }

    /// <summary>
    /// One property per option, because a RadioButton binds a bool. Setting one
    /// to false is the other option's setter arriving a moment later, so only a
    /// true is acted on.
    /// </summary>
    public bool ThemeIsSystem
    {
        get => Theme == AppTheme.System;
        set { if (value) Theme = AppTheme.System; }
    }

    public bool ThemeIsDark
    {
        get => Theme == AppTheme.Dark;
        set { if (value) Theme = AppTheme.Dark; }
    }

    public bool ThemeIsLight
    {
        get => Theme == AppTheme.Light;
        set { if (value) Theme = AppTheme.Light; }
    }

    public string LicenseServerUrl
    {
        get => _main.Settings.LicenseServerUrl;
        set
        {
            var v = (value ?? "").Trim();
            if (_main.Settings.LicenseServerUrl == v) return;
            _main.Settings.LicenseServerUrl = v;
            _main.SaveSettings();
            Raise();
        }
    }

    public string SettingsFilePath => _main.SettingsService.SettingsPath;

    // -------------------------------------------------------- daily goal (F15)

    public bool GoalOff
    {
        get => _main.Settings.DailyGoalKind == DailyGoalKind.None;
        set { if (value) SetGoalKind(DailyGoalKind.None); }
    }

    public bool GoalInMinutes
    {
        get => _main.Settings.DailyGoalKind == DailyGoalKind.Minutes;
        set { if (value) SetGoalKind(DailyGoalKind.Minutes); }
    }

    public bool GoalInSprints
    {
        get => _main.Settings.DailyGoalKind == DailyGoalKind.Sprints;
        set { if (value) SetGoalKind(DailyGoalKind.Sprints); }
    }

    /// <summary>
    /// Switching kind re-reads the target rather than carrying it across:
    /// "90" as minutes is a normal day, "90" as sprints is nobody's day.
    /// </summary>
    private void SetGoalKind(DailyGoalKind kind)
    {
        if (_main.Settings.DailyGoalKind == kind) return;
        _main.Settings.DailyGoalKind = kind;

        _main.Settings.DailyGoalTarget = kind switch
        {
            DailyGoalKind.Minutes => 90,
            DailyGoalKind.Sprints => 3,
            _ => 0,
        };
        _goalTargetText = _main.Settings.DailyGoalTarget.ToString();

        _main.SaveSettings();
        RaiseGoalState();
    }

    private string _goalTargetText = "";

    /// <summary>
    /// Free text so a half-typed number doesn't fight the user. Anything that
    /// isn't a number in range is rejected and reported, not silently coerced.
    /// </summary>
    public string GoalTargetText
    {
        get => string.IsNullOrEmpty(_goalTargetText)
            ? _main.Settings.DailyGoalTarget.ToString()
            : _goalTargetText;
        set
        {
            _goalTargetText = value ?? "";
            Raise();

            var kind = _main.Settings.DailyGoalKind;
            if (kind == DailyGoalKind.None) return;

            if (!int.TryParse(_goalTargetText.Trim(), out var parsed))
            {
                GoalTargetError = "Enter a number.";
                return;
            }

            var clamped = DailyGoal.ClampTarget(kind, parsed);
            if (clamped != parsed)
            {
                GoalTargetError = kind == DailyGoalKind.Minutes
                    ? $"Between {DailyGoal.MinMinutes} and {DailyGoal.MaxMinutes} minutes."
                    : $"Between {DailyGoal.MinSprints} and {DailyGoal.MaxSprints} sprints.";
                return;
            }

            GoalTargetError = "";
            if (_main.Settings.DailyGoalTarget == clamped) return;
            _main.Settings.DailyGoalTarget = clamped;
            _main.SaveSettings();
            RaiseGoalState();
        }
    }

    private string _goalTargetError = "";
    public string GoalTargetError
    {
        get => _goalTargetError;
        private set { Set(ref _goalTargetError, value); Raise(nameof(GoalTargetErrorVisible)); }
    }

    public bool GoalTargetErrorVisible => !string.IsNullOrEmpty(GoalTargetError);

    public string GoalUnitLabel =>
        _main.Settings.DailyGoalKind == DailyGoalKind.Sprints ? "sprints per day" : "minutes per day";

    public bool GoalTargetVisible => _main.Settings.DailyGoalKind != DailyGoalKind.None;

    /// <summary>Days off left in the rolling week, for the button's caption.</summary>
    public string SkipRemainingText
    {
        get
        {
            var used = DailyGoal.SkipsUsedInWindow(_main.Settings, DateTime.Now);
            var left = Math.Max(0, DailyGoal.SkipsPerWeek - used);
            return left == 1 ? "1 day off left this week" : $"{left} days off left this week";
        }
    }

    public bool SkippedToday => DailyGoal.IsSkipped(_main.Settings, DateTime.Now);

    public bool CanSkipToday => DailyGoal.CanSkip(_main.Settings, DateTime.Now);

    public string SkipButtonText => SkippedToday ? "Undo day off" : "Take today off";

    public RelayCommand SkipTodayCommand { get; private set; } = null!;

    private void ToggleSkipToday()
    {
        var today = DateTime.Now;

        if (DailyGoal.IsSkipped(_main.Settings, today)) DailyGoal.Unskip(_main.Settings, today);
        else if (!DailyGoal.Skip(_main.Settings, today)) return;

        _main.SaveSettings();
        RaiseGoalState();
        _main.Today.RefreshStats();
    }

    private void RaiseGoalState()
    {
        Raise(nameof(GoalOff));
        Raise(nameof(GoalInMinutes));
        Raise(nameof(GoalInSprints));
        Raise(nameof(GoalTargetText));
        Raise(nameof(GoalTargetVisible));
        Raise(nameof(GoalUnitLabel));
        Raise(nameof(SkipRemainingText));
        Raise(nameof(SkippedToday));
        Raise(nameof(CanSkipToday));
        Raise(nameof(SkipButtonText));
        // RelayCommand rides CommandManager.RequerySuggested, so the button's
        // enabled state follows without being told.
        _main.Today.RefreshStats();
    }


    // ------------------------------------------------------ notifications (F19)

    /// <summary>The master switch; turning it off silences every notification.</summary>
    public bool NotificationsEnabled
    {
        get => _main.Settings.NotificationsEnabled;
        set
        {
            if (_main.Settings.NotificationsEnabled == value) return;
            _main.Settings.NotificationsEnabled = value;
            _main.SaveSettings();
            Raise();
            Raise(nameof(NotifySprintStarted));
            Raise(nameof(NotifyFiveMinutesLeft));
            Raise(nameof(NotifySprintComplete));
            Raise(nameof(NotifySprintInterrupted));
            Raise(nameof(NotifyTrialEnding));
            Raise(nameof(NotifyAppClosing));
            Raise(nameof(NotifyBreakOver));
            Raise(nameof(NotifyScheduledSprint));
            Raise(nameof(NotifyUpdateReady));
        }
    }

    public bool NotifySprintStarted
    {
        get => IsOn(NotificationKind.SprintStarted);
        set => SetNotification(NotificationKind.SprintStarted, value);
    }

    public bool NotifyFiveMinutesLeft
    {
        get => IsOn(NotificationKind.FiveMinutesLeft);
        set => SetNotification(NotificationKind.FiveMinutesLeft, value);
    }

    public bool NotifySprintComplete
    {
        get => IsOn(NotificationKind.SprintComplete);
        set => SetNotification(NotificationKind.SprintComplete, value);
    }

    public bool NotifySprintInterrupted
    {
        get => IsOn(NotificationKind.SprintInterrupted);
        set => SetNotification(NotificationKind.SprintInterrupted, value);
    }

    public bool NotifyTrialEnding
    {
        get => IsOn(NotificationKind.TrialEnding);
        set => SetNotification(NotificationKind.TrialEnding, value);
    }

    public bool NotifyAppClosing
    {
        get => IsOn(NotificationKind.AppClosing);
        set => SetNotification(NotificationKind.AppClosing, value);
    }

    public bool NotifyBreakOver
    {
        get => IsOn(NotificationKind.BreakOver);
        set => SetNotification(NotificationKind.BreakOver, value);
    }

    /// <summary>
    /// The small on-screen band (overhaul item 24). Its own switch, not one of
    /// the notification kinds: it is there for when a notification is not seen.
    /// </summary>
    public bool ShowNoticesOnScreen
    {
        get => _main.Settings.ShowNoticesOnScreen;
        set
        {
            if (_main.Settings.ShowNoticesOnScreen == value) return;
            _main.Settings.ShowNoticesOnScreen = value;
            _main.SaveSettings();
            Raise();
        }
    }

    /// <summary>The switch's explanation, limit included: it says what the band cannot do rather than promise it.</summary>
    public string ShowNoticesOnScreenCaption => NoticeBandCopy.SwitchCaption;

    /// <summary>A schedule's heads-up, a start without asking, and a missed start (F6).</summary>
    public bool NotifyScheduledSprint
    {
        get => IsOn(NotificationKind.ScheduledSprint);
        set => SetNotification(NotificationKind.ScheduledSprint, value);
    }

    public bool NotifyUpdateReady
    {
        get => IsOn(NotificationKind.UpdateReady);
        set => SetNotification(NotificationKind.UpdateReady, value);
    }

    // ------------------------------------------------------------ breaks (F5)

    /// <summary>
    /// The two break lengths, as text for the same reason the custom sprint
    /// length is: "abc" has to be refused with a message rather than silently
    /// leaving the old number in place.
    /// </summary>
    private string? _shortBreakText;
    public string ShortBreakMinutesText
    {
        get => _shortBreakText ??= _main.Settings.ShortBreakMinutes.ToString();
        set => SetBreakMinutes(ref _shortBreakText, value, isLong: false);
    }

    private string? _longBreakText;
    public string LongBreakMinutesText
    {
        get => _longBreakText ??= _main.Settings.LongBreakMinutes.ToString();
        set => SetBreakMinutes(ref _longBreakText, value, isLong: true);
    }

    public string BreakMinutesError =>
        $"Choose between {CycleState.MinBreakMinutes} and {CycleState.MaxBreakMinutes} minutes.";

    private bool _shortBreakInvalid;
    public bool ShortBreakErrorVisible { get => _shortBreakInvalid; private set => Set(ref _shortBreakInvalid, value); }

    private bool _longBreakInvalid;
    public bool LongBreakErrorVisible { get => _longBreakInvalid; private set => Set(ref _longBreakInvalid, value); }

    public string LongBreakExplanation =>
        $"The longer break comes after every {CycleState.LongBreakEvery} completed sprints in a row.";

    private void SetBreakMinutes(ref string? field, string? value, bool isLong,
                                 [CallerMemberName] string? name = null)
    {
        var text = value ?? "";
        if (field == text) return;
        field = text;
        Raise(name);

        var valid = int.TryParse(text.Trim(), out var minutes) && CycleState.IsValidBreakMinutes(minutes);
        if (isLong) LongBreakErrorVisible = !valid;
        else ShortBreakErrorVisible = !valid;
        if (!valid) return;

        if (isLong) _main.Settings.LongBreakMinutes = minutes;
        else _main.Settings.ShortBreakMinutes = minutes;
        _main.Today.RefreshBreakOffer();
        _main.SaveSettings();
    }

    private bool IsOn(NotificationKind kind) => _main.Settings.IsNotificationOn(kind);

    private void SetNotification(NotificationKind kind, bool on, [CallerMemberName] string? name = null)
    {
        if (IsOn(kind) == on) return;
        _main.Settings.SetNotification(kind, on);
        _main.SaveSettings();
        Raise(name);
    }

    private void OpenLog() => _main.OpenUrl(Log.Path);
}
