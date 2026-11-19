using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using FlowShield.Models;
using FlowShield.Services;
using FlowShield.ViewModels;
using Forms = System.Windows.Forms;
using Image = System.Windows.Controls.Image;
using Point = System.Windows.Point;

namespace FlowShield.Views;

/// <summary>
/// The mini timer (overhaul item 23): a small always-on-top countdown for
/// when the main window is minimised or in the tray.
///
/// One instance, made by MainWindow the first time it is needed, then shown
/// and hidden, never rebuilt. Whether it is on screen is
/// <see cref="MiniTimerState"/>'s decision; where it opens is
/// <see cref="MiniTimerPlacement"/>'s. This window only draws, moves and
/// reports: <see cref="OpenRequested"/> (double-click or the mark's button),
/// <see cref="CloseRequested"/> (its close button) and <see cref="Moved"/>
/// (after a drag). It has no way to end a sprint.
///
/// It never takes focus: a click on it, or a drag, leaves the keyboard with
/// the game or document underneath (WS_EX_NOACTIVATE). Because such a window
/// is not moved by Windows' own drag loop until the button is released, the
/// drag is done here by hand.
/// </summary>
public partial class MiniTimerWindow : Window
{
    /// <summary>Bring the main window back.</summary>
    public event EventHandler? OpenRequested;

    /// <summary>The close button: hide it for the rest of this sprint.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>Dragged to a new place: the card's top-left corner, in screen pixels, to be remembered.</summary>
    public event EventHandler<Point>? Moved;

    private TodayViewModel? _today;

    private bool _dragging;
    private NativePoint _dragFrom;
    private NativeRect _dragWindow;

    public MiniTimerWindow()
    {
        InitializeComponent();
        // The window never has the keyboard (WS_EX_NOACTIVATE), so nothing in
        // it can be tabbed to, and a click on a button must not pull the
        // focus off the game or document underneath. Both actions are also in
        // the main window and the tray. Set here, where the reason is.
        Focusable = false;
        CloseButton.Focusable = false;
        OpenButton.Focusable = false;
        DataContextChanged += OnDataContextChanged;
    }

    // ------------------------------------------------------------- what it says

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_today is not null) _today.PropertyChanged -= OnTodayChanged;
        _today = e.NewValue as TodayViewModel;
        if (_today is not null) _today.PropertyChanged += OnTodayChanged;
        ShowSprintOrBreak();
    }

    private void OnTodayChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(TodayViewModel.IsOnBreak):
            case nameof(TodayViewModel.IsRunning):
            case nameof(TodayViewModel.SelectedShield):
            case nameof(TodayViewModel.IntentionDisplayText):
                ShowSprintOrBreak();
                break;
            case nameof(TodayViewModel.Remaining):
                NameTheCountdown();
                break;
        }
    }

    /// <summary>
    /// The shield with its glyph and the plan during a sprint; "Break" and
    /// the muted colour the main ring uses during a break. Colours and the
    /// glyph are resource references, so a theme change reaches them.
    /// </summary>
    private void ShowSprintOrBreak()
    {
        if (_today is not { } today) return;
        var onBreak = today.IsOnBreak;

        ShieldText.Text = MiniTimerCopy.Title(onBreak, today.SelectedShield);
        if (onBreak) ShieldImage.ClearValue(Image.SourceProperty);
        else ShieldImage.SetResourceReference(Image.SourceProperty, $"ShieldGlyph{today.SelectedShield}");
        ShieldImage.Visibility = onBreak ? Visibility.Collapsed : Visibility.Visible;

        var plan = MiniTimerCopy.PlanLine(onBreak, today.IntentionDisplayText);
        PlanText.Text = plan;
        PlanText.ToolTip = plan.Length > 0 ? plan : null;
        PlanText.Visibility = plan.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        CountdownText.SetResourceReference(TextBlock.ForegroundProperty, onBreak ? "InkDim" : "Ink");
        ShieldText.SetResourceReference(TextBlock.ForegroundProperty, onBreak ? "InkDim" : "Ink");
        ProgressLine.SetResourceReference(Control.ForegroundProperty, onBreak ? "InkDim" : "Primary");
        NameTheCountdown();
    }

    /// <summary>"14 minutes left in this sprint": the figures alone do not say of what.</summary>
    private void NameTheCountdown()
    {
        if (_today is not { } today) return;
        var name = MiniTimerCopy.CountdownName(today.IsOnBreak, today.Remaining);
        if ((string)CountdownText.GetValue(AutomationProperties.NameProperty) != name)
            AutomationProperties.SetName(CountdownText, name);
    }

    // ------------------------------------------------------------- its buttons

    private void OnOpenClicked(object sender, RoutedEventArgs e) => OpenRequested?.Invoke(this, EventArgs.Empty);

    private void OnCloseClicked(object sender, RoutedEventArgs e) => CloseRequested?.Invoke(this, EventArgs.Empty);

    // ---------------------------------------------------------------- dragging

    /// <summary>A double-click opens Basalt; a single press starts a drag from anywhere on the card.</summary>
    private void OnCardMouseDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (e.ClickCount >= 2)
        {
            StopDragging();
            OpenRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero || !GetCursorPos(out _dragFrom) || !GetWindowRect(handle, out _dragWindow)) return;
        _dragging = Card.CaptureMouse();
    }

    private void OnCardMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging || !GetCursorPos(out var now)) return;
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero) return;
        SetWindowPos(handle, HWND_TOPMOST,
                     _dragWindow.Left + now.X - _dragFrom.X, _dragWindow.Top + now.Y - _dragFrom.Y,
                     0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
    }

    private void OnCardMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        var moved = GetCursorPos(out var now) && (now.X != _dragFrom.X || now.Y != _dragFrom.Y);
        StopDragging();
        if (!moved) return;

        // Dropped partly off a screen, it is pulled back inside, and that is the place remembered.
        if (CardCorner() is { } dropped) Place(dropped.X, dropped.Y);
        if (CardCorner() is { } settled) Moved?.Invoke(this, settled);
    }

    private void OnCardLostCapture(object sender, MouseEventArgs e) => _dragging = false;

    private void StopDragging()
    {
        _dragging = false;
        if (Card.IsMouseCaptured) Card.ReleaseMouseCapture();
    }

    // ------------------------------------------------------------ the window

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter,
                                            int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr window, int index, int value);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X, Y;
    }

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    /// <summary>Never the active window (WS_EX_NOACTIVATE), and not one to switch to (WS_EX_TOOLWINDOW: no Alt+Tab).</summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        try
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero) return;
            SetWindowLong(handle, GWL_EXSTYLE,
                GetWindowLong(handle, GWL_EXSTYLE) | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
        }
        catch (Exception ex)
        {
            Log.Warn($"could not make the mini timer a no-focus window: {ex.Message}");
        }
    }

    /// <summary>
    /// Shows it where it was left, checked against the screens of the day.
    /// <paramref name="savedLeft"/> and <paramref name="savedTop"/> are the
    /// card's corner in screen pixels, or null if it was never moved.
    /// </summary>
    public void ShowAt(double? savedLeft, double? savedTop)
    {
        if (!IsVisible) Show();
        UpdateLayout();
        Place(savedLeft, savedTop);
    }

    /// <summary>The card's top-left corner in screen pixels, or null before the window exists.</summary>
    private Point? CardCorner()
    {
        try
        {
            return PresentationSource.FromVisual(Card) is null ? null : Card.PointToScreen(new Point(0, 0));
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static ScreenRect Area(System.Drawing.Rectangle area) =>
        new(area.Left, area.Top, area.Width, area.Height);

    /// <summary>
    /// Puts the card at the saved corner, or at its first-run corner, always
    /// inside a screen (<see cref="MiniTimerPlacement"/>).
    ///
    /// Everything is in the pixels Windows places windows in, as the Soft
    /// notice and the band are: no conversion, so a screen at another scale
    /// cannot put it in the wrong place. It is moved onto the target screen
    /// first, so its size settles at that screen's scaling, then placed
    /// exactly from the size and the card's inset that Windows then reports.
    /// </summary>
    private void Place(double? savedLeft, double? savedTop)
    {
        try
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero) return;
            var primaryScreen = Forms.Screen.PrimaryScreen;
            var primary = primaryScreen is null ? default : Area(primaryScreen.WorkingArea);
            var areas = Forms.Screen.AllScreens.Select(screen => Area(screen.WorkingArea)).ToList();

            // Twice: the first move may cross onto a screen at another scale,
            // which changes the window's size and the card's inset.
            for (var pass = 0; pass < 2; pass++)
            {
                if (CardCorner() is not { } corner || !GetWindowRect(handle, out var window)) return;
                var end = Card.PointToScreen(new Point(Card.ActualWidth, Card.ActualHeight));
                var size = new ScreenRect(0, 0, end.X - corner.X, end.Y - corner.Y);
                var scale = Card.ActualWidth > 0 ? size.Width / Card.ActualWidth : 1;

                var place = MiniTimerPlacement.Place(savedLeft, savedTop, size, primary, areas,
                                                     MiniTimerPlacement.CornerGap * scale);
                if (place is not { } card) return;

                var x = (int)Math.Round(card.Left - (corner.X - window.Left));
                var y = (int)Math.Round(card.Top - (corner.Y - window.Top));
                if (!SetWindowPos(handle, HWND_TOPMOST, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE))
                {
                    Log.Warn("could not place the mini timer");
                    return;
                }
                if (x == window.Left && y == window.Top) return;
            }
        }
        catch (Exception ex)
        {
            // A timer in the wrong place is still a timer; a crash is not.
            Log.Warn($"could not place the mini timer: {ex.Message}");
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        if (_today is not null) _today.PropertyChanged -= OnTodayChanged;
        _today = null;
        base.OnClosed(e);
    }
}
