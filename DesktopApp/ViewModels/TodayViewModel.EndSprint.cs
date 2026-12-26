using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using FlowShield.Infrastructure;
using FlowShield.Models;
using FlowShield.Services;

namespace FlowShield.ViewModels;


public partial class TodayViewModel
{
    // ------------------------------------------------------ ending a sprint (F2)

    /// <summary>Raised when an end panel opened by <see cref="RequestEnd"/> closes without ending.</summary>
    public event EventHandler? EndAbandoned;

    private DateTime _endUnlocksUtc;
    private EndFlow _endFlow;

    private bool _endPanelVisible;
    public bool EndPanelVisible
    {
        get => _endPanelVisible;
        private set
        {
            if (!Set(ref _endPanelVisible, value)) return;
            Raise(nameof(EndButtonVisible));
        }
    }

    public bool EndButtonVisible => IsRunning && !EndPanelVisible;

    private string _endPanelTitle = "";
    public string EndPanelTitle { get => _endPanelTitle; private set => Set(ref _endPanelTitle, value); }

    private string _endPanelText = "";
    public string EndPanelText { get => _endPanelText; private set => Set(ref _endPanelText, value); }

    private string _endCountdownText = "";
    public string EndCountdownText { get => _endCountdownText; private set => Set(ref _endCountdownText, value); }

    private bool _endAnywayEnabled;
    public bool EndAnywayEnabled { get => _endAnywayEnabled; private set => Set(ref _endAnywayEnabled, value); }

    public bool PhraseRequired => _endFlow == EndFlow.Sealed;

    private string _endPhrase = "";
    /// <summary>
    /// The sentence a Sealed sprint asks for, new each time the end panel
    /// opens (overhaul item 22). Shown as text; the box under it refuses
    /// paste, so it has to be read and typed.
    /// </summary>
    public string EndPhrase { get => _endPhrase; private set => Set(ref _endPhrase, value); }

    private string _phraseText = "";
    public string PhraseText
    {
        get => _phraseText;
        set { if (Set(ref _phraseText, value)) UpdateEndPanel(); }
    }

    /// <summary>
    /// Time into the running sprint, from <see cref="SprintClock"/>. It was
    /// the PC's clock minus the start time, so setting the clock back made it
    /// negative and re-opened the free Cancel at every shield.
    /// </summary>
    private TimeSpan Elapsed => _current is null || _clock is null ? TimeSpan.Zero : _clock.Elapsed(MonotonicMs);

    /// <summary>Sprints ended early in the last seven days: what Sealed's wait grows with.</summary>
    private int EndedEarlyRecently => EndSprintPolicy.EndedEarlyRecently(S.Sessions, DateTime.UtcNow);

    /// <summary>
    /// Sealed's cost, said under the shield selector before Start (overhaul
    /// item 22): the wait as it stands today, and the typed sentence.
    /// </summary>
    public string SealedCostText => ShieldCopy.SealedCost(
        EndSprintPolicy.SealedWait(EndedEarlyRecently),
        grown: EndSprintPolicy.SealedWait(EndedEarlyRecently) > EndSprintPolicy.SealedWait(0));

    public bool SealedCostVisible => !IsRunning && SelectedShield == ShieldLevel.Sealed;

    /// <summary>The end button's label, which changes as the grace period runs out.</summary>
    public string EndButtonLabel => !IsRunning || _current is null
        ? "End sprint"
        : EndSprintPolicy.FlowFor(_current.Shield, Elapsed) switch
        {
            EndFlow.Cancel => "Cancel sprint",
            EndFlow.Immediate => "End sprint",
            EndFlow.Confirm => "End sprint…",
            _ => "I need to stop",
        };

    /// <summary>
    /// Start ending the running sprint the way its shield allows. Also used by
    /// the tray's Quit and by closing the window, so neither bypasses the flow.
    /// Returns true if the sprint ended straight away.
    /// </summary>
    public bool RequestEnd()
    {
        if (!IsRunning || _current is null) return true;
        if (EndPanelVisible) return false;

        _endFlow = EndSprintPolicy.FlowFor(_current.Shield, Elapsed);
        switch (_endFlow)
        {
            case EndFlow.Cancel:
                CancelSprint();
                return true;

            case EndFlow.Immediate:
                EndSprint(completed: false);
                return true;

            default:
                // Sealed's wait grows with each sprint ended early this week;
                // the one being ended is not in the list yet.
                _endUnlocksUtc = SprintNow + EndSprintPolicy.DelayFor(_endFlow, EndedEarlyRecently);
                _phraseText = "";
                Raise(nameof(PhraseText));
                Raise(nameof(PhraseRequired));
                // A fresh sentence each time, never the one shown last time.
                EndPhrase = _endFlow == EndFlow.Sealed
                    ? SealedSentence.Generate(Random.Shared, EndPhrase)
                    : "";

                var left = (int)Math.Ceiling((_endsAtUtc - SprintNow).TotalMinutes);
                var after = EndSprintPolicy.MomentumAfterEndingEarly(S.MomentumScore, _current.Shield);
                EndPanelTitle = _endFlow == EndFlow.Sealed ? "This sprint is sealed" : "End this sprint early?";
                EndPanelText =
                    $"{left} minute{(left == 1 ? "" : "s")} left. Ending now counts as ended early: " +
                    $"momentum {S.MomentumScore:0} → {after:0}." +
                    (_endFlow == EndFlow.Sealed
                        ? " If you really need to stop, wait for the countdown, then type the sentence below."
                        : "");
                EndPanelVisible = true;
                UpdateEndPanel();
                Log.Info($"end requested: {_endFlow} flow at shield {_current.Shield}");
                return false;
        }
    }

    private void UpdateEndPanel()
    {
        if (!EndPanelVisible) return;

        // On the sprint's own clock, so the wait cannot be skipped by
        // setting the PC's clock forward.
        var wait = _endUnlocksUtc - SprintNow;
        var waited = wait <= TimeSpan.Zero;
        EndCountdownText = waited
            ? (PhraseRequired && !EndSprintPolicy.PhraseMatches(PhraseText, EndPhrase) ? "Type the sentence to confirm." : "")
            : EndSprintPolicy.WaitText(wait);
        EndAnywayEnabled = waited && (!PhraseRequired || EndSprintPolicy.PhraseMatches(PhraseText, EndPhrase));
    }

    private void EndAnyway()
    {
        // Re-checked here, not only through the button's enabled state, so no
        // route (keyboard, automation) can end a sprint before the wait is over.
        UpdateEndPanel();
        if (!EndPanelVisible || !EndAnywayEnabled) return;
        CloseEndPanel(keepGoing: false);
        EndSprint(completed: false);
    }

    private void CloseEndPanel(bool keepGoing)
    {
        if (!EndPanelVisible) return;
        EndPanelVisible = false;
        EndAnywayEnabled = false;
        _phraseText = "";
        Raise(nameof(PhraseText));
        if (keepGoing)
        {
            Log.Info("end cancelled: kept going");
            EndAbandoned?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Inside the grace period: stop with no penalty and leave no record.</summary>
    private void CancelSprint()
    {
        if (!IsRunning) return;

        _tick.Stop();
        IsRunning = false;
        _current = null;
        _clock = null;
        _main.Blocker.StopEnforcing();

        // Cancelling inside the grace period leaves no record, but it does stop
        // a cycle: the sprint it was part of never happened (F5).
        _cycle = _cycle.OnSprintAbandoned();
        BreakOfferVisible = false;

        S.ActiveSprint = null;
        _main.SaveSettings();

        ShowIdleStatus(RingCaption.Cancelled);
        Raise(nameof(CycleProgressText));
        Raise(nameof(CycleProgressVisible));
        JournalPromptVisible = false;
        IntentionDisplayText = "";
        IntentionDisplayVisible = false;
        IntentionText = "";
        Progress = 0;
        UpdateIdleDisplay();
        RefreshStats();
        _main.OnSprintStateChanged();
        Raise(nameof(EndButtonVisible));
        Log.Info("sprint cancelled within the grace period");
    }
}
