using System.Windows;
using System.Windows.Input;
using FlowShield.ViewModels;

namespace FlowShield.Views;

/// <summary>Send feedback (#480). See <see cref="FeedbackViewModel"/>.</summary>
public partial class FeedbackWindow : Window
{
    private static FeedbackWindow? _open;

    private FeedbackWindow(FeedbackViewModel vm)
    {
        InitializeComponent();
        Infrastructure.TitleBar.FollowTheme(this);
        DataContext = vm;
        MaxHeight = SystemParameters.WorkArea.Height;
        Height = Math.Min(Height, MaxHeight);

        // WPF refuses an owner that was never shown (started to the tray).
        if (Application.Current?.MainWindow is { IsLoaded: true, IsVisible: true } main)
        {
            Owner = main;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = true;
        }

        FallbackPanel.Visibility = vm.HasFailed ? Visibility.Visible : Visibility.Collapsed;
        vm.PropertyChanged += OnChanged;
        vm.Window = this;
        Loaded += (_, _) => DescriptionBox.Focus();
        Closed += (_, _) =>
        {
            vm.PropertyChanged -= OnChanged;
            vm.Window = null;
            _open = null;
        };
    }

    /// <summary>Opens the dialog, or brings the open one forward.</summary>
    public static void ShowFor(FeedbackViewModel vm)
    {
        if (_open is { } open)
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            return;
        }
        vm.Opened();
        _open = new FeedbackWindow(vm);
        _open.Show();
    }

    private void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (sender is not FeedbackViewModel vm || e.PropertyName != nameof(FeedbackViewModel.HasFailed)) return;
        FallbackPanel.Visibility = vm.HasFailed ? Visibility.Visible : Visibility.Collapsed;
        // The buttons sit below the fold on a short window: bring them into view.
        if (vm.HasFailed) Dispatcher.BeginInvoke(() => FallbackPanel.BringIntoView());
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled || e.Key != Key.Escape) return;
        e.Handled = true;
        Close();
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
