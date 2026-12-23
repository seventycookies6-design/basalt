using System.Windows;
using FlowShield.Infrastructure;
using FlowShield.Models;
using FlowShield.Services;

namespace FlowShield.ViewModels;

/// <summary>
/// The Send feedback dialog (#480). One for the app's life, so the draft, and a
/// send still waiting, survive closing the dialog. Nothing here looks at the
/// license or the trial: a locked app can still report.
/// </summary>
public class FeedbackViewModel : ViewModelBase
{
    private readonly MainViewModel _main;
    private readonly FeedbackService _service = new();
    private readonly FeedbackDraft _draft = new();

    public FeedbackViewModel(MainViewModel main)
    {
        _main = main;
        SendCommand = new AsyncRelayCommand(SendAsync, () => !IsSending);
        PreviewCommand = new RelayCommand(Preview);
        CopyReportCommand = new RelayCommand(() => Copy(
            _draft.CopyText(AppVersion, WindowsVersion),
            "Copied. Paste it into an email to us.",
            "Couldn't copy. Select your text and press Ctrl+C."));
        CopyEmailCommand = new RelayCommand(() => Copy(
            HelpLinks.SupportEmail ?? "",
            "Copied the support email.",
            "Couldn't copy. Select the address and press Ctrl+C."));
    }

    public AsyncRelayCommand SendCommand { get; }
    public RelayCommand PreviewCommand { get; }
    public RelayCommand CopyReportCommand { get; }
    public RelayCommand CopyEmailCommand { get; }
    public RelayCommand PrivacyCommand => _main.OpenPrivacyCommand;

    /// <summary>The dialog, so the diagnostics preview opens over it.</summary>
    public Window? Window { get; set; }

    private string AppVersion => _main.Updates.CurrentVersion;
    private string WindowsVersion => DiagnosticsEnvironment.Current(AppVersion).WindowsVersion;

    public string VersionLine => $"Every report includes Basalt {AppVersion} and {WindowsVersion}.";
    public string SupportEmail => HelpLinks.SupportEmail ?? "";
    public bool HasSupportEmail => HelpLinks.HasSupportEmail;
    public int MaxDescription => FeedbackDraft.MaxDescription;
    public int MaxEmail => FeedbackDraft.MaxEmail;

    public bool IsBug
    {
        get => _draft.Kind == FeedbackKind.Bug;
        set { if (value) SetKind(FeedbackKind.Bug); }
    }

    public bool IsFeature
    {
        get => _draft.Kind == FeedbackKind.Feature;
        set { if (value) SetKind(FeedbackKind.Feature); }
    }

    public string DescriptionLabel => IsBug ? "What happened?" : "What would you like Basalt to do?";

    private void SetKind(FeedbackKind kind)
    {
        _draft.Kind = kind;
        ClearAnswer();
        Raise(nameof(IsBug));
        Raise(nameof(IsFeature));
        Raise(nameof(DescriptionLabel));
    }

    public string Description
    {
        get => _draft.Description;
        set { _draft.Description = value; ClearAnswer(); Raise(); }
    }

    public string Email
    {
        get => _draft.Email;
        set { _draft.Email = value; ClearAnswer(); Raise(); }
    }

    public bool IncludeDiagnostics
    {
        get => _draft.IncludeDiagnostics;
        set
        {
            // The bundle is made now, so what can be read is what Send takes.
            _draft.IncludeDiagnostics = value && EnsureDiagnostics();
            Raise();
        }
    }

    private bool _isSending;
    public bool IsSending
    {
        get => _isSending;
        private set { Set(ref _isSending, value); Raise(nameof(CanEdit)); }
    }

    public bool CanEdit => !IsSending;

    private string _status = "";
    public string StatusText { get => _status; private set => Set(ref _status, value); }

    private bool _failed;
    /// <summary>Sending didn't work: Copy report and the support email are offered.</summary>
    public bool HasFailed { get => _failed; private set => Set(ref _failed, value); }

    /// <summary>Typing answers "write what happened" and starts the next report. A failed send stays explained.</summary>
    private void ClearAnswer()
    {
        if (!IsSending && !HasFailed) StatusText = "";
    }

    /// <summary>Each time the dialog opens: an old answer is cleared, and an unticked bundle is remade when next asked for.</summary>
    public void Opened()
    {
        if (IsSending) return;
        StatusText = "";
        HasFailed = false;
        if (!_draft.IncludeDiagnostics) _draft.Diagnostics = "";
    }

    private bool EnsureDiagnostics()
    {
        if (_draft.Diagnostics.Length > 0) return true;
        try
        {
            _draft.Diagnostics = FeedbackDraft.Fit(_main.SettingsPage.BuildDiagnostics());
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("diagnostics could not be built", ex);
            StatusText = "Couldn't create diagnostics. You can still send without them.";
            return false;
        }
    }

    private void Preview()
    {
        if (!EnsureDiagnostics()) return;
        new Views.DiagnosticsPreviewDialog(
            _draft.Diagnostics,
            "Sent with your report only if Include diagnostics is on.",
            Window).ShowDialog();
    }

    private async Task SendAsync()
    {
        if (_main.TermsGateVisible) return;
        HasFailed = false;
        if (_draft.Problem() is { } problem)
        {
            StatusText = problem;
            return;
        }

        IsSending = true;
        StatusText = "Sending…";
        try
        {
            var send = _service.SendAsync(_main.Settings.LicenseServerUrl, _draft.Payload(AppVersion, WindowsVersion));
            var slow = Task.Delay(TimeSpan.FromSeconds(LicenseWaitCopy.WakingUpAfterSeconds));
            if (await Task.WhenAny(send, slow) != send) StatusText = LicenseWaitCopy.WakingUpMessage;

            var outcome = await send;
            StatusText = FeedbackCopy.MessageFor(outcome);
            HasFailed = outcome != FeedbackOutcome.Sent;
            if (outcome != FeedbackOutcome.Sent) return;

            _draft.Clear();
            Raise(nameof(Description));
            Raise(nameof(Email));
            Raise(nameof(IncludeDiagnostics));
        }
        finally
        {
            IsSending = false;
        }
    }

    private void Copy(string text, string done, string failed)
    {
        try
        {
            Clipboard.SetText(text);
            StatusText = done;
        }
        catch
        {
            // The clipboard can be held by another process.
            StatusText = failed;
        }
    }
}
