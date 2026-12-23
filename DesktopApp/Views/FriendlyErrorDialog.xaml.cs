using System.Diagnostics;
using System.Windows;
using FlowShield.Models;
using FlowShield.Services;

namespace FlowShield.Views;

/// <summary>
/// Shown on an unhandled UI exception. The raw exception stays in the log;
/// the user gets a calm message, a way to copy the details, and a help link.
/// </summary>
public partial class FriendlyErrorDialog : Window
{
    /// <summary>
    /// The help page under the same website address as Buy and Terms (an
    /// override included), or this build's website when the error came before
    /// there were settings to ask. It used to be its own constant, which a
    /// host move would have left pointing at the old site.
    /// </summary>
    private static string SupportUrl
    {
        get
        {
            string? website = null;
            try { website = (Application.Current as App)?.ViewModel?.Settings.WebsiteUrl; }
            catch { /* settings unavailable mid-failure: this build's address will do */ }
            return AppAddresses.SupportPage(website);
        }
    }

    private readonly string _diagnostic;

    public FriendlyErrorDialog(Exception exception)
    {
        InitializeComponent();
        Infrastructure.TitleBar.FollowTheme(this);
        _diagnostic = Diagnostic(exception);
        if (BetaBuild.IsOn && App?.ViewModel is { TermsGateVisible: false })
            FeedbackButton.Visibility = Visibility.Visible;

        // WPF refuses an Owner that was never shown, and that refusal used to
        // be thrown from inside the handler for the first error: a copy
        // started straight to the tray (Start with Windows) crashed instead
        // of showing this. With no window on screen to sit over, the dialog
        // centres on the screen and takes a taskbar button so it can be found.
        if (ShownOwner(Application.Current?.MainWindow) is { } owner)
        {
            Owner = owner;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = true;
        }
    }

    /// <summary>
    /// The window a dialog may be owned by and centred on: one that is on
    /// screen now. Hidden in the tray, minimised or never shown gives null.
    /// </summary>
    private static Window? ShownOwner(Window? candidate) =>
        candidate is { IsLoaded: true, IsVisible: true } && candidate.WindowState != WindowState.Minimized
            ? candidate
            : null;

    private static bool _open;

    /// <summary>
    /// Shows the dialog for an unhandled error and waits for it to close.
    /// Never throws: this runs inside the unhandled-exception handler, where
    /// a second exception ends the process. One at a time, so an error that
    /// repeats on a timer cannot stack dialogs; the repeats are in the log.
    /// </summary>
    public static void ShowFor(Exception exception)
    {
        if (_open) return;
        _open = true;
        try
        {
            new FriendlyErrorDialog(exception).ShowDialog();
        }
        catch (Exception ex)
        {
            Log.Error("the error dialog could not be shown", ex);
        }
        finally
        {
            _open = false;
        }
    }

    /// <summary>
    /// What Copy details puts on the clipboard: the version, the exception
    /// with its stack trace (the same text the log holds), and where the log
    /// is. Without the trace, a pasted report named an error but not its line.
    /// </summary>
    private static string Diagnostic(Exception exception)
    {
        var version = typeof(FriendlyErrorDialog).Assembly.GetName().Version?.ToString(3) ?? "unknown";
        return $"Basalt {version} on {Environment.OSVersion.VersionString}\n"
               + $"{LogFiles.Describe(exception)}\n"
               + $"Log: {Log.Path}";
    }

    private void OnCopyDetails(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_diagnostic);
        }
        catch
        {
            // The clipboard can be held by another process; the dialog must still close.
        }
    }

    private static App? App => Application.Current as App;

    /// <summary>Closes this dialog, then opens feedback. Nothing about the error goes with it by itself.</summary>
    private void OnSendFeedback(object sender, RoutedEventArgs e)
    {
        var vm = App?.ViewModel;
        Close();
        if (vm is null) return;
        Dispatcher.BeginInvoke(() => vm.ShowFeedbackCommand.Execute(null));
    }

    private void OnGetHelp(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(SupportUrl) { UseShellExecute = true });
        }
        catch
        {
            // Opening a browser can fail on locked-down machines; OK still closes.
        }
    }

    // OK is IsDefault/IsCancel in the XAML, so WPF closes the dialog itself —
    // by click, by Enter, or by Escape (F21, DESIGN_SYSTEM.md §13).
}