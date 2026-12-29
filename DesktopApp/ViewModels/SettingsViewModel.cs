using System.Collections.ObjectModel;
using System.Linq;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using FlowShield.Infrastructure;
using FlowShield.Models;
using FlowShield.Services;

namespace FlowShield.ViewModels;


public partial class SettingsViewModel : ViewModelBase
{
    private readonly MainViewModel _main;
    private readonly LicenseService _license;

    private UpdateService Updates => _main.Updates;

    public SettingsViewModel(MainViewModel main, LicenseService license)
    {
        _main = main;
        _license = license;

        CheckForUpdatesCommand = new AsyncRelayCommand(CheckForUpdatesAsync, () => !IsCheckingUpdates);
        RestartForUpdateCommand = new RelayCommand(RestartForUpdate, () => UpdateReady && _main.CanApplyUpdate);
        _versionText = $"Version {Updates.CurrentVersion}";
        _main.UpdateCoordinator.Changed += RefreshUpdateState;

        _licenseKeyInput = main.Settings.LicenseKey;
        _licenseEmailInput = main.Settings.LicenseEmail;

        ActivateCommand = new AsyncRelayCommand(ActivateAsync);
        GetProCommand = new RelayCommand(() => _main.OpenUpgradePage());
        DeactivateCommand = new AsyncRelayCommand(DeactivateAsync, () => IsPro);
        OpenLogCommand = new RelayCommand(OpenLog);
        OpenHelpFaqCommand = new RelayCommand(() => _main.OpenUrl(AppAddresses.SupportPage(_main.Settings.WebsiteUrl)));
        CopySupportEmailCommand = new RelayCommand(CopySupportEmail, () => HasSupportEmail);
        CreateDiagnosticsCommand = new RelayCommand(CreateDiagnostics);
        SkipTodayCommand = new RelayCommand(ToggleSkipToday, () => CanSkipToday || SkippedToday);
        ExportJournalCommand = new RelayCommand(ExportJournal);
        ExportDataCommand = new RelayCommand(ExportData);
        RestoreBackupCommand = new RelayCommand(RestoreBackup, _ => !IsBusy && !_main.IsSprintRunning);
        // A sealed sprint locks the blocklist precisely so it can't be escaped;
        // relaunching the app would drop the shield entirely, same guard as
        // RestartForUpdate above.
        DeleteEverythingCommand = new AsyncRelayCommand(DeleteEverythingAsync, () => !IsBusy && !_main.IsSprintRunning);

        ToggleDevicesCommand = new AsyncRelayCommand(ToggleDevicesAsync);
        RefreshDevicesCommand = new AsyncRelayCommand(() => LoadDevicesAsync(force: true));
        RequestReleaseCommand = new RelayCommand(p => { if (p is DeviceRowViewModel d) d.IsConfirmingRelease = true; });
        CancelReleaseCommand = new RelayCommand(p => { if (p is DeviceRowViewModel d) d.IsConfirmingRelease = false; });
        ConfirmReleaseCommand = new AsyncRelayCommand(p => ReleaseDeviceAsync(p as DeviceRowViewModel));

        RefreshLicenseStatus();
    }

    public AsyncRelayCommand ActivateCommand { get; }
    public RelayCommand GetProCommand { get; }
    public AsyncRelayCommand DeactivateCommand { get; }
    public RelayCommand OpenLogCommand { get; }
    public RelayCommand OpenHelpFaqCommand { get; }
    public RelayCommand CopySupportEmailCommand { get; }
    public RelayCommand CreateDiagnosticsCommand { get; }
    public AsyncRelayCommand CheckForUpdatesCommand { get; }
    public RelayCommand RestartForUpdateCommand { get; }
    public AsyncRelayCommand ToggleDevicesCommand { get; }
    public AsyncRelayCommand RefreshDevicesCommand { get; }
    public RelayCommand RequestReleaseCommand { get; }
    public RelayCommand CancelReleaseCommand { get; }
    public AsyncRelayCommand ConfirmReleaseCommand { get; }

    // ---------------------------------------------------------------- updates

    private string _versionText;
    public string VersionText { get => _versionText; private set => Set(ref _versionText, value); }

    private string _updateStatusText = "";
    public string UpdateStatusText { get => _updateStatusText; private set => Set(ref _updateStatusText, value); }

    public bool IsCheckingUpdates => _main.UpdateCoordinator.IsChecking;
    public bool UpdateReady => Updates.UpdateReady;
    public string UpdateReadyText => UpdateReady ? $"Version {Updates.PendingVersion} is ready" : "";
    public bool UpdateDeferred => UpdateReady && !_main.CanApplyUpdate;
    public string UpdateDeferredText => "Finish your sprint, break or study cycle and wait for active shields to end before restarting.";

    public bool AutoCheckUpdates
    {
        get => _main.Settings.AutoCheckUpdates;
        set
        {
            if (_main.Settings.AutoCheckUpdates == value) return;
            _main.Settings.AutoCheckUpdates = value;
            _main.SaveSettings();
            Raise();
        }
    }

    public void RefreshUpdateState()
    {
        Raise(nameof(IsCheckingUpdates));
        Raise(nameof(UpdateReady));
        Raise(nameof(UpdateReadyText));
        Raise(nameof(UpdateDeferred));
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Updates only apply to an installed copy, not a dev build.</summary>
    public bool UpdatesSupported => Updates.IsSupported;

    private async Task CheckForUpdatesAsync()
    {
        if (!Updates.IsSupported)
        {
            UpdateStatusText = "Updates apply to installed copies only.";
            return;
        }

        if (IsCheckingUpdates) return;
        UpdateStatusText = "Checking for updates…";
        try
        {
            var version = await _main.UpdateCoordinator.CheckAndDownloadAsync(DateTime.UtcNow);
            if (version is null)
            {
                UpdateStatusText = UpdateReady ? ""
                    : Updates.LastCheckFailed ? "Couldn't reach the update server. Try again later."
                    : "You're on the latest version.";
            }
            else
            {
                UpdateStatusText = "";
            }
        }
        finally
        {
            RefreshUpdateState();
        }
    }

    private void RestartForUpdate()
    {
        // A sealed sprint locks the blocklist precisely so it can't be escaped;
        // restarting would drop the shield entirely, so the update waits.
        if (!_main.CanApplyUpdate)
        {
            UpdateStatusText = UpdateDeferredText;
            return;
        }

        _main.SaveSettings();
        if (!Updates.ApplyAndRestart(_main.UpdateActivity))
        {
            UpdateStatusText = "Could not apply the update. See the diagnostic log.";
        }
    }


    // ------------------------------------------------------- get help (#400)

    /// <summary>The support address, set in <see cref="HelpLinks"/>.</summary>
    public string? SupportEmail => HelpLinks.SupportEmail;

    /// <summary>The email row is shown only when there is a real address; never a placeholder.</summary>
    public bool HasSupportEmail => HelpLinks.HasSupportEmail;

    private string _helpStatusText = "";
    public string HelpStatusText
    {
        get => _helpStatusText;
        private set { Set(ref _helpStatusText, value); Raise(nameof(HelpStatusVisible)); }
    }

    public bool HelpStatusVisible => !string.IsNullOrEmpty(HelpStatusText);

    private void CopySupportEmail()
    {
        if (!HasSupportEmail) return;
        try
        {
            System.Windows.Clipboard.SetText(HelpLinks.SupportEmail!);
            HelpStatusText = "Copied the support email.";
        }
        catch
        {
            // The clipboard can be held by another process; the address is on screen to select.
            HelpStatusText = "Couldn't copy. Select the address and press Ctrl+C.";
        }
    }

    /// <summary>The redacted bundle; Send feedback attaches this same text.</summary>
    public string BuildDiagnostics() => DiagnosticsService.Build(
        _main.Settings,
        DiagnosticsEnvironment.Current(Updates.CurrentVersion),
        DiagnosticsService.ReadRecentLog(System.IO.Path.GetDirectoryName(Log.Path)),
        DeviceIdentity.LegacyId, DeviceIdentity.StableId,
        Environment.UserName, Environment.MachineName);

    /// <summary>
    /// Builds the bundle and shows it. Nothing is sent: the dialog only lets the
    /// customer copy it or save it, and what they do with it is theirs to decide.
    /// </summary>
    private void CreateDiagnostics()
    {
        HelpStatusText = "";
        string text;
        try
        {
            text = BuildDiagnostics();
        }
        catch (Exception ex)
        {
            Log.Error("diagnostics could not be built", ex);
            HelpStatusText = "Couldn't create diagnostics. Open the diagnostic log instead.";
            return;
        }

        new Views.DiagnosticsPreviewDialog(text).ShowDialog();
    }

}
