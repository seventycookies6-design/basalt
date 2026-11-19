using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using FlowShield.ViewModels;

namespace FlowShield.Views;

/// <summary>
/// History (F16). Almost no code behind the view: the page is read-only, its
/// layout adapts through <see cref="Infrastructure.AdaptiveColumns"/> rather
/// than a size handler, and everything it shows comes from
/// <see cref="HistoryViewModel"/>. The exceptions: scrolling the
/// momentum card into view when Today's "How momentum works" opens it (#147),
/// and passing the mouse wheel from the sprint list on to the page (item 26).
/// </summary>
public partial class HistoryView : UserControl
{
    private HistoryViewModel? _vm;

    public HistoryView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        // The request arrives while History is still collapsed (the link asks
        // first, then switches page), so it is acted on once the page shows.
        IsVisibleChanged += (_, _) => ScrollToExplainerIfAsked();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_vm is not null) _vm.PropertyChanged -= OnViewModelChanged;
        _vm = e.NewValue as HistoryViewModel;
        if (_vm is not null) _vm.PropertyChanged += OnViewModelChanged;
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HistoryViewModel.ExplainerScrollPending)) ScrollToExplainerIfAsked();
    }

    /// <summary>
    /// The sprint list scrolls on its own so it can be virtualised, and a
    /// ScrollViewer keeps every wheel turn it is given, even with nowhere left
    /// to go. So at the top or bottom of the list (or when it is too short to
    /// scroll at all) the turn is handed to the page, and the wheel never
    /// seems stuck with the pointer over the sprints.
    /// </summary>
    private void OnSprintListWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled) return;
        if (SprintList.Template?.FindName("SprintScroll", SprintList) is not ScrollViewer list) return;

        var up = e.Delta > 0;
        var canMove = up ? list.VerticalOffset > 0 : list.VerticalOffset < list.ScrollableHeight;
        if (canMove) return;

        e.Handled = true;
        PageScroll.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = MouseWheelEvent,
            Source = SprintList,
        });
    }

    private void ScrollToExplainerIfAsked()
    {
        if (_vm is not { ExplainerScrollPending: true } || !IsVisible) return;
        _vm.ExplainerScrollPending = false;
        // After layout, so the card has its place and the opened rule its height.
        Dispatcher.BeginInvoke(() => MomentumCard.BringIntoView(), DispatcherPriority.Loaded);
    }
}
