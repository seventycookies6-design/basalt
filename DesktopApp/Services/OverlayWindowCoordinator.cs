using System.Windows;
using FlowShield.Models;
using FlowShield.ViewModels;
using FlowShield.Views;

namespace FlowShield.Services;

/// <summary>
/// Owns the three auxiliary windows around <see cref="MainWindow"/>: the Soft
/// notice overlay (F7), the on-screen warning band (item 24), and the mini
/// timer (item 23).
/// </summary>
public sealed class OverlayWindowCoordinator
{
    private readonly Window _owner;
    private readonly Func<MainViewModel?> _getVm;
    private readonly Action _bringToFront;

    private SoftOverlayWindow? _softOverlay;
    private NoticeBandWindow? _noticeBand;
    private MiniTimerWindow? _miniTimer;
    private MiniTimerState _miniTimerState;
    private bool _miniTimerRetired;

    public OverlayWindowCoordinator(Window owner, Func<MainViewModel?> getVm, Action bringToFront)
    {
        _owner = owner;
        _getVm = getVm;
        _bringToFront = bringToFront;
    }

    public void ShowSoftOverlay(MainViewModel.SoftOverlayRequest request)
    {
        try
        {
            CloseSoftOverlay();

            var overlay = new SoftOverlayWindow();
            overlay.Configure(request.DisplayName, request.Sentence, request.Remaining, request.RingRemaining,
                              request.Window, request.Plan, request.TryNumber, request.AllowWait, request.IsWebsite);
            overlay.CloseIt += (_, _) =>
            {
                CloseSoftOverlay();
                _getVm()?.SoftOverlayCloseIt(request.DisplayName);
            };
            overlay.BackToWork += (_, _) =>
            {
                CloseSoftOverlay();
                _getVm()?.SoftOverlayBackToWork(request.DisplayName);
                _bringToFront();
            };
            overlay.AllowFiveMinutes += (_, _) =>
            {
                CloseSoftOverlay();
                _getVm()?.SoftOverlayAllowFiveMinutes(request.DisplayName);
            };
            overlay.Closed += (_, _) =>
            {
                if (ReferenceEquals(_softOverlay, overlay)) _softOverlay = null;
            };

            _softOverlay = overlay;
            // The full-screen notice has the screen: the small band never sits over it.
            _noticeBand?.Dismiss();
            overlay.Show();
        }
        catch (Exception ex)
        {
            Log.Error("could not show the soft notice", ex);
        }
    }

    public void CloseSoftOverlay()
    {
        var overlay = _softOverlay;
        _softOverlay = null;
        if (overlay is null) return;
        try
        {
            overlay.Close();
        }
        catch (Exception ex)
        {
            Log.Warn($"could not close the soft notice: {ex.Message}");
        }
    }

    public void ShowNoticeBand(NoticeBandRequest request)
    {
        try
        {
            var vm = _getVm();
            if (!NoticeBandPolicy.ShouldShow(vm?.Settings.ShowNoticesOnScreen == true, _softOverlay is not null))
                return;
            if (_noticeBand is null)
            {
                _noticeBand = new NoticeBandWindow();
                _noticeBand.Clicked += (_, _) => _bringToFront();
            }
            _noticeBand.Present(request, () => _getVm()?.Blocker.StillEnforcing() == true,
                app => _getVm()?.Blocker.IsClosing(app) == true);
        }
        catch (Exception ex)
        {
            Log.Error("could not show the on-screen notice", ex);
        }
    }

    public void CloseNoticeBand()
    {
        var band = _noticeBand;
        _noticeBand = null;
        if (band is null) return;
        try
        {
            band.Close();
        }
        catch (Exception ex)
        {
            Log.Warn($"could not close the on-screen notice: {ex.Message}");
        }
    }

    public void RefreshMiniTimer()
    {
        if (_getVm() is not { } vm) return;
        ApplyMiniTimer(_miniTimerState.Refresh(vm.Today.IsRunning, vm.Today.IsOnBreak,
            mainWindowAway: !_owner.IsVisible || _owner.WindowState == WindowState.Minimized,
            switchOn: vm.Settings.ShowMiniTimerWhenAway));
    }

    public void OpenMiniTimer()
    {
        if (_getVm() is not { } vm) return;
        ApplyMiniTimer(_miniTimerState.Ask(vm.Today.IsRunning, vm.Today.IsOnBreak));
    }

    private void ApplyMiniTimer(MiniTimerState state)
    {
        if (_miniTimerRetired) return;
        _miniTimerState = state;
        try
        {
            if (!state.Open)
            {
                if (_miniTimer?.IsVisible == true) _miniTimer.Hide();
                return;
            }
            if (_getVm() is not { } vm) return;
            if (_miniTimer is null)
            {
                _miniTimer = new MiniTimerWindow { DataContext = vm.Today };
                _miniTimer.OpenRequested += (_, _) => _bringToFront();
                _miniTimer.CloseRequested += (_, _) => ApplyMiniTimer(_miniTimerState.Dismiss());
                _miniTimer.Moved += (_, corner) =>
                {
                    if (_getVm() is not { } current) return;
                    current.Settings.MiniTimerLeft = corner.X;
                    current.Settings.MiniTimerTop = corner.Y;
                    current.SaveSettings();
                };
            }
            if (!_miniTimer.IsVisible) _miniTimer.ShowAt(vm.Settings.MiniTimerLeft, vm.Settings.MiniTimerTop);
        }
        catch (Exception ex)
        {
            Log.Error("could not show the mini timer", ex);
        }
    }

    public void CloseAllForShutdown()
    {
        CloseSoftOverlay();
        CloseNoticeBand();
        CloseMiniTimer(forGood: true);
    }

    public void CloseMiniTimer(bool forGood = false)
    {
        if (forGood) _miniTimerRetired = true;
        var timer = _miniTimer;
        _miniTimer = null;
        _miniTimerState = MiniTimerState.Closed;
        if (timer is null) return;
        try
        {
            timer.Close();
        }
        catch (Exception ex)
        {
            Log.Warn($"could not close the mini timer: {ex.Message}");
        }
    }
}
