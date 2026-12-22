using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using FlowShield.Infrastructure;
using FlowShield.Models;
using FlowShield.Services;
using Forms = System.Windows.Forms;

namespace FlowShield.Views;

/// <summary>
/// The small on-screen band (overhaul item 24): the warning before Firm or
/// Sealed closes an app, with a live countdown, and the end of a sprint or a
/// break. A Windows notification can be hidden by Do Not Disturb; this is a
/// window of Basalt's own, so it cannot.
///
/// One instance, made by MainWindow the first time it is needed and then
/// shown and hidden, never rebuilt: a newer message replaces the one on
/// screen (<see cref="NoticeBandPolicy.Replaces"/>).
///
/// It never takes focus or the keyboard, and it never closes anything: the
/// blocker does that, and this only says so. What it says and for how long is
/// <see cref="NoticeBandPolicy"/>; the words are <see cref="NoticeBandCopy"/>.
///
/// <para><b>What it cannot do.</b> A game in exclusive full screen draws over
/// every window, this one included. The Settings switch says so.</para>
/// </summary>
public partial class NoticeBandWindow : Window
{
    /// <summary>A click on the band. MainWindow brings Basalt forward.</summary>
    public event EventHandler? Clicked;

    /// <summary>What is on screen, or null while the band is down.</summary>
    private NoticeBandRequest? _shown;

    /// <summary>The shield is still up, asked on every tick of a countdown.</summary>
    private Func<bool>? _enforcing;

    /// <summary>
    /// When the countdown ends, and when a plain message goes away, as tick
    /// counts: the monotonic clock, so a wall-clock change cannot stretch either.
    /// </summary>
    private long _deadlineTick;
    private long _hideAtTick;

    /// <summary>The work area the band sits on, in the pixels Windows places windows in. Null is the primary screen.</summary>
    private System.Drawing.Rectangle? _area;

    /// <summary>Whether the counted-down app is still being closed, asked with its name.</summary>
    private Func<string, bool>? _stillClosing;

    private bool _placing;
    private readonly DispatcherTimer _timer;

    /// <summary>The countdown is redrawn four times a second.</summary>
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(250);

    public NoticeBandWindow()
    {
        InitializeComponent();
        // Nothing on the band takes the keyboard: it has no control to act
        // on, and a line of text must never hold the focus someone is typing
        // with. Set here, where the reason is, rather than in the XAML.
        Focusable = false;
        _timer = new DispatcherTimer { Interval = Tick };
        _timer.Tick += (_, _) => OnTick();
        SizeChanged += (_, _) => Place();
    }

    /// <summary>
    /// Shows <paramref name="request"/>, in place of whatever was there.
    /// <paramref name="enforcing"/> says whether the shield is still up, so a
    /// countdown stops the moment the sprint does, and
    /// <paramref name="stillClosing"/> whether the named app has yet to go.
    /// </summary>
    public void Present(NoticeBandRequest request, Func<bool> enforcing, Func<string, bool> stillClosing)
    {
        if (!NoticeBandPolicy.Replaces(_shown, request)) return;

        if (NoticeBandPolicy.UsesPrimaryScreen(request.Kind)) _area = null;
        else if (!NoticeBandPolicy.KeepsScreen(_shown, request)) _area = NoticeBandTarget.WorkAreaOf(request.ProcessName);

        var now = Environment.TickCount64;
        _shown = request;
        _enforcing = enforcing;
        _stillClosing = stillClosing;
        _deadlineTick = now + (long)request.Grace.TotalMilliseconds;
        _hideAtTick = now + (long)NoticeBandPolicy.Stay(request.Kind).TotalMilliseconds;
        Say(request.Text);

        var wasDown = !IsVisible;
        if (wasDown) Show();
        Place();
        FadeIn(fromNothing: wasDown);
        _timer.Start();
    }

    /// <summary>Takes the band down now: the full-screen Soft notice is going up, or Basalt is closing.</summary>
    public void Dismiss()
    {
        _timer.Stop();
        _shown = null;
        Band.BeginAnimation(OpacityProperty, null);
        if (IsVisible) Hide();
    }

    private void OnTick()
    {
        if (_shown is not { } shown)
        {
            _timer.Stop();
            return;
        }

        var now = Environment.TickCount64;
        if (shown.Kind != NoticeBandKind.AppClosing)
        {
            if (now >= _hideAtTick) GoAway();
            return;
        }

        var left = TimeSpan.FromMilliseconds(_deadlineTick - now);
        switch (NoticeBandPolicy.Countdown(left, _stillClosing?.Invoke(shown.AppName) != false, _enforcing?.Invoke() != false))
        {
            case NoticeBandCountdown.Counting:
                Say(NoticeBandCopy.Closing(shown.AppName, NoticeBandPolicy.SecondsLeft(left)));
                break;
            case NoticeBandCountdown.Finishing:
                Say(NoticeBandCopy.ClosingNow(shown.AppName));
                break;
            case NoticeBandCountdown.Gone when NoticeBandTarget.IsRunning(shown.ProcessName):
                // Taken off the blocklist during the countdown: it stays open,
                // so there is no close to announce.
                GoAway();
                break;
            case NoticeBandCountdown.Gone:
                // It went before the shield said so (most apps close when
                // asked): the countdown never outlives the close. The same
                // app's news, so it stays on the screen the warning was on.
                Present(NoticeBandPolicy.Closed(shown.AppName, shown.ProcessName), _enforcing ?? (() => true),
                    _stillClosing ?? (_ => false));
                break;
            default:
                GoAway();
                break;
        }
    }

    private void Say(string text)
    {
        if (MessageText.Text == text) return;
        MessageText.Text = text;
        // A screen reader hears it without the band taking focus.
        UIElementAutomationPeer.FromElement(MessageText)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    /// <summary>Fades in, when Windows' animation effects are on; otherwise it is simply there.</summary>
    private void FadeIn(bool fromNothing)
    {
        if (!fromNothing || !Motion.AnimationsEnabled)
        {
            Band.BeginAnimation(OpacityProperty, null);
            Band.Opacity = 1;
            return;
        }
        Band.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Motion.Selection)
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
    }

    /// <summary>Goes away by itself: a fade when animations are on, then hidden. Never closed, so it can be shown again.</summary>
    private void GoAway()
    {
        _timer.Stop();
        _shown = null;
        if (!IsVisible) return;
        if (!Motion.AnimationsEnabled)
        {
            Hide();
            return;
        }

        var fade = new DoubleAnimation(Band.Opacity, 0, Motion.Selection);
        fade.Completed += (_, _) =>
        {
            // A message that arrived during the fade keeps the band up.
            if (_shown is null && IsVisible) Hide();
        };
        Band.BeginAnimation(OpacityProperty, fade);
    }

    private void OnBandClicked(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        Clicked?.Invoke(this, EventArgs.Empty);
    }

    // ------------------------------------------------------------ the window

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter,
                                            int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr window, int index, int value);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    /// <summary>
    /// A click must not take focus from the game or the document underneath
    /// (WS_EX_NOACTIVATE), and the band is not a window to switch to
    /// (WS_EX_TOOLWINDOW keeps it out of Alt+Tab).
    /// </summary>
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
            Log.Warn($"could not make the on-screen notice a no-focus window: {ex.Message}");
        }
    }

    /// <summary>
    /// Top centre of its screen's work area.
    ///
    /// Placed with <c>SetWindowPos</c> in the monitor's own pixels, as the
    /// Soft notice is: WPF's Left and Top are scaled by the monitor the
    /// window is on at the time, which before the move may be another one.
    /// It is moved onto the right monitor first, so its size settles at that
    /// monitor's scaling, and centred from the size Windows then reports.
    /// </summary>
    private void Place()
    {
        if (_placing) return;
        _placing = true;
        try
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero) return;
            var area = _area ?? Forms.Screen.PrimaryScreen?.WorkingArea;
            if (area is not { } work || work.Width <= 0) return;

            if (!Forms.Screen.FromHandle(handle).WorkingArea.Equals(work))
                SetWindowPos(handle, HWND_TOPMOST, work.Left, work.Top, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
            if (!GetWindowRect(handle, out var rect)) return;

            var width = rect.Right - rect.Left;
            var left = work.Left + Math.Max(0, (work.Width - width) / 2);
            if (!SetWindowPos(handle, HWND_TOPMOST, left, work.Top, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE))
                Log.Warn("could not place the on-screen notice");
        }
        catch (Exception ex)
        {
            // A notice in the wrong place is still a notice; a crash is not.
            Log.Warn($"could not place the on-screen notice: {ex.Message}");
        }
        finally
        {
            _placing = false;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        base.OnClosed(e);
    }
}

/// <summary>
/// How the band finds the app it is talking about: which screen its window
/// is on, and whether it is still running. Read-only: it never touches the
/// process.
/// </summary>
internal static class NoticeBandTarget
{
    /// <summary>The work area of the screen the app's window is on, or null (the primary screen) when it has none.</summary>
    public static System.Drawing.Rectangle? WorkAreaOf(string processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return null;
        try
        {
            System.Drawing.Rectangle? area = null;
            foreach (var process in Process.GetProcessesByName(processName))
            {
                using (process)
                {
                    if (area is not null) continue;
                    IntPtr window;
                    try { window = process.MainWindowHandle; }
                    catch { continue; }
                    if (window != IntPtr.Zero) area = Forms.Screen.FromHandle(window).WorkingArea;
                }
            }
            return area;
        }
        catch (Exception ex)
        {
            Log.Warn($"could not find {processName}'s screen: {ex.Message}");
        }
        return null;
    }

    /// <summary>Whether any process of that name is left. Unknown counts as running, so no close is announced.</summary>
    public static bool IsRunning(string processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return true;
        try
        {
            var processes = Process.GetProcessesByName(processName);
            foreach (var process in processes) process.Dispose();
            return processes.Length > 0;
        }
        catch
        {
            return true;
        }
    }
}
