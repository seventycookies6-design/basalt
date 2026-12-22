using System.Windows;
using System.Windows.Automation;

namespace FlowShield.Views;

/// <summary>
/// Settings → Your data → Delete everything (F23). One extra, explicit click
/// before an irreversible local wipe. The Schedule page reuses it, with its
/// own question, before deleting a template (F6).
/// </summary>
public partial class ConfirmDeleteDialog : Window
{
    public ConfirmDeleteDialog()
    {
        InitializeComponent();
        Infrastructure.TitleBar.FollowTheme(this);
        Owner = Application.Current?.MainWindow;
    }

    /// <summary>The same dialog asking <paramref name="question"/>, with <paramref name="confirmLabel"/> on the destructive button.</summary>
    public ConfirmDeleteDialog(string question, string confirmLabel) : this()
    {
        QuestionText.Text = question;
        DetailText.Visibility = Visibility.Collapsed;
        ConfirmButton.Content = confirmLabel;
        AutomationProperties.SetName(ConfirmButton, confirmLabel);
    }

    /// <summary>Delete everything's own dialog; on a licensed PC it adds what happens to the seat.</summary>
    public static bool AskDeleteEverything(bool licensed)
    {
        var dialog = new ConfirmDeleteDialog();
        if (licensed)
        {
            dialog.SeatText.Text = Models.ShellCopy.DeleteWillTryToFreeSeat;
            dialog.SeatText.Visibility = Visibility.Visible;
        }
        return dialog.ShowDialog() == true;
    }

    /// <summary>
    /// The same card with one sentence and OK: nothing to confirm, nothing
    /// destructive. Used to say what happened to the seat after a delete.
    /// </summary>
    public static void Tell(string message)
    {
        var dialog = new ConfirmDeleteDialog(message, "OK");
        dialog.CancelButton.Visibility = Visibility.Collapsed;
        dialog.ConfirmButton.Style = (Style)dialog.FindResource("BtnPrimary");
        dialog.ConfirmButton.IsDefault = true;
        // Not IsCancel as well: with a Click handler that would set DialogResult twice.
        dialog.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.Escape) { e.Handled = true; dialog.Close(); }
        };
        dialog.ShowDialog();
    }

    /// <summary>Shows the question and returns true only when the destructive button was pressed.</summary>
    public static bool Ask(string question, string confirmLabel) =>
        new ConfirmDeleteDialog(question, confirmLabel).ShowDialog() == true;

    // Cancel is IsCancel="True" in the XAML: it sets DialogResult false itself,
    // and Escape does the same (F21, DESIGN_SYSTEM.md §13).
    private void OnConfirm(object sender, RoutedEventArgs e) => DialogResult = true;
}
