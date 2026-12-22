using System.Diagnostics;
using System.Runtime.InteropServices;
using FlowShield.Models;

namespace FlowShield.Services;

/// <summary>What the shield did about a blocked app this time (F7).</summary>
public enum BlockOutcome
{
    /// <summary>Soft: noted, nothing closed.</summary>
    Noted,

    /// <summary>Firm and above: asked to close, with a grace period before the kill.</summary>
    Closing,

    /// <summary>Gone: its processes were closed and are no longer running.</summary>
    Closed,

    /// <summary>
    /// Still running after Basalt tried to close it (overhaul item 5), which
    /// is what happens to an app running as administrator: Basalt never asks
    /// for the rights that closing it would take. Reported once per app per
    /// sprint; the shield keeps trying without saying so again.
    /// </summary>
    CouldNotClose,
}

/// <param name="Terminated">
/// The shield moved to close the app rather than only noting it. Whether it
/// went is <paramref name="Outcome"/>: <see cref="BlockOutcome.CouldNotClose"/>
/// follows a close that did not work.
/// </param>
public record BlockEvent(
    BlockedApp App,
    string ProcessName,
    string DisplayName,
    ShieldLevel Shield,
    bool Terminated,
    DateTime AtUtc,
    BlockOutcome Outcome = BlockOutcome.Noted,

    /// <summary>
    /// False for the follow-up kill after a grace period: the sighting was
    /// already counted when the warning went out, and counting it twice would
    /// undo #138.
    /// </summary>
    bool CountsAsDistraction = true);

/// <summary>
/// What is in front right now, while the Soft shield is up (F7, roadmap 1.7).
///
/// <see cref="DisplayName"/> is the blocked app's name when the foreground
/// window belongs to one, and null when it belongs to anything else — which is
/// how the Soft notice knows to come down again. Basalt's own windows are
/// never reported at all, so the notice never reacts to itself.
///
/// <c>IsWebsite</c> is true when the name is a blocked website seen in
/// a browser's title (F10 interim) rather than a blocked app. A website is only
/// ever a notice: closing the browser would close every tab.
/// </summary>
public record ForegroundSighting(string? DisplayName, IntPtr Window, DateTime AtUtc, bool IsWebsite = false);

/// <summary>
/// Background watcher that enforces the blocklist while a sprint is running or
/// the sleep window is open.
///
/// Enforcement is deliberately conservative:
///   * it only acts while <see cref="IsEnforcing"/> is true;
///   * it never touches a process on <see cref="CriticalProcesses"/>;
///   * Soft shield raises a nudge instead of terminating anything.
/// Killing the wrong process on someone's machine is a far worse failure than
/// letting one distraction through, so the guard list is checked first and is
/// not user-editable.
/// </summary>
public class AppBlockerService : IDisposable
{
    /// <summary>
    /// Processes that are never terminated regardless of the blocklist —
    /// OS-critical, shells, and the tooling a developer needs to recover.
    /// </summary>
    public static readonly HashSet<string> CriticalProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "system", "registry", "idle", "smss", "csrss", "wininit", "winlogon", "services",
        "lsass", "svchost", "dwm", "explorer", "fontdrvhost", "sihost", "ctfmon",
        "runtimebroker", "shellexperiencehost", "startmenuexperiencehost", "searchhost",
        "audiodg", "conhost", "openconsole", "windowsterminal",
        "applicationframehost",                        // frames every Store app window at once (#348)
        "cmd", "powershell", "pwsh", "wsl", "wslhost",
        "flowshield",                                  // never shoot ourselves
        "python", "pythonw", "node", "dotnet", "msbuild", "devenv", "code", "claude",
    };

    private readonly SettingsService _settingsService;
    private readonly System.Timers.Timer _timer;
    private readonly object _gate = new();

    private AppSettings _settings;

    /// <summary>
    /// Private snapshot of the active profile's blocklist, rebuilt whenever
    /// settings change (F9: only the active profile is ever enforced — the other
    /// profiles are lists the customer keeps, not lists the shield acts on).
    ///
    /// The timer thread must never enumerate <c>AppSettings.BlockedApps</c>
    /// directly: the UI thread adds to and removes from that same List, and an
    /// enumeration racing a mutation throws "Collection was modified" from
    /// inside a timer callback — where there is no good place to catch it.
    /// The copy is shallow on purpose, so the BlockedApp instances are still
    /// the ones the UI is bound to.
    /// </summary>
    private List<BlockedApp> _targets = new();

    /// <summary>
    /// The active profile's websites (F10 interim), copied for the same reason
    /// as <see cref="_targets"/>: the UI thread edits the list itself.
    /// </summary>
    private List<string> _sites = new();

    /// <summary>
    /// Blocklist entries that had at least one process running last sweep.
    ///
    /// "Distractions blocked" is a count the customer reads as "times something
    /// tried to pull me away", so it counts *apps*, not processes. Steam runs
    /// seven of them; closing it once was reporting seven distractions, and the
    /// number grew with however many processes an app happened to spawn rather
    /// than with anything the customer did. An entry counts when it appears,
    /// and cannot count again until it has gone away.
    /// </summary>
    private readonly HashSet<string> _present = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Blocklist entries that have been asked to close, and when their grace
    /// period runs out (F7, roadmap 1.8).
    ///
    /// The sweep already runs every two seconds, so the deadline is checked
    /// there rather than on a timer per app: fewer moving parts, and an app
    /// that closes itself in the meantime simply never comes back round.
    /// </summary>
    private readonly Dictionary<string, DateTime> _closingAt =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Apps already reported as "could not be closed" since enforcement
    /// began (overhaul item 5). An app running as administrator survives
    /// every close, and Basalt used to announce "closed by the shield" about
    /// it every twelve seconds; now it is said once, and the retries are
    /// silent. Not forgotten when the app goes away: once per sprint.
    /// </summary>
    private readonly HashSet<string> _couldNotClose = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Apps whose close went through without an error but which were still
    /// running a moment later. They are looked at again next sweep, and only
    /// reported as closed once they are gone.
    /// </summary>
    private readonly Dictionary<string, PendingExit> _awaitingExit = new(StringComparer.OrdinalIgnoreCase);

    private sealed record PendingExit(BlockedApp App, string Display, ShieldLevel Shield, bool Counts, int Attempts);

    /// <summary>Where running processes' executables are, for entries that block by folder (overhaul item 25).</summary>
    private readonly ProcessPaths _paths = new();

    /// <summary>One folder a blocklist entry blocks by, normalised, and the entry.</summary>
    private sealed record FolderEntry(string Folder, BlockedApp App);

    /// <summary>
    /// What the launchers have installed, as last read while enforcing. An
    /// "All Epic games" entry is saved with each game's folder as it was when
    /// Basalt started, and Basalt runs for days: a game installed since was
    /// in no saved folder, so it was not blocked until the next restart.
    /// Read again when enforcement begins and every few minutes while it
    /// lasts, off the sweep's thread, and only added to what the entry saved.
    /// The settings are not touched: a running sprint's list stays as it is.
    /// </summary>
    private volatile GameLibraryScan _libraries = GameLibraryScan.Empty;

    /// <summary>How often the libraries are read again while something is enforced.</summary>
    private static readonly TimeSpan LibraryRescan = TimeSpan.FromMinutes(5);

    private DateTime _libraryScanAfterUtc = DateTime.MinValue;
    private bool _libraryScanRunning;

    /// <summary>Reads the libraries again when that is due and an enabled entry is a whole library.</summary>
    private void FollowLibraries(List<BlockedApp> candidates)
    {
        if (!candidates.Any(app => app.IsEnabled && app.IsFolderEntry && !string.IsNullOrEmpty(app.Library))) return;

        lock (_gate)
        {
            if (_libraryScanRunning || DateTime.UtcNow < _libraryScanAfterUtc) return;
            _libraryScanRunning = true;
            _libraryScanAfterUtc = DateTime.UtcNow + LibraryRescan;
        }

        Task.Run(() =>
        {
            try { _libraries = GameLibraryService.Discover(); }
            catch (Exception ex) { Log.Warn($"game libraries: could not be read again: {ex.Message}"); }
            finally { lock (_gate) _libraryScanRunning = false; }
        });
    }

    /// <summary>
    /// The folders the enabled entries block by. A folder too broad to be
    /// meant (a drive, Windows, Program Files, Basalt's own) is dropped here,
    /// so nothing a settings file or a launcher's file says can turn the
    /// shield on the whole PC.
    /// </summary>
    private List<(string Folder, FolderEntry Target)> FolderTargets(IEnumerable<BlockedApp> apps)
    {
        var libraries = _libraries;
        var folders = new List<(string Folder, FolderEntry Target)>();
        foreach (var app in apps)
        {
            if (!app.IsEnabled || !app.IsFolderEntry) continue;
            var blockedBy = string.IsNullOrEmpty(app.Library)
                ? app.Folders
                : FolderBlock.WithLibrary(app.Folders, libraries.FoldersOf(app.Library));
            foreach (var folder in FolderBlock.Usable(blockedBy, GameLibraryService.KeepWhole,
                         GameLibraryService.NeverInside))
                folders.Add((folder, new FolderEntry(folder, app)));
        }
        return folders;
    }

    /// <summary>
    /// The entry that blocks a process by where its executable is, and the
    /// name to report it under: the entry's own, or for a whole library
    /// ("All Steam games") the game's folder name, so the summary says which
    /// game was stopped. Null for a critical process and for Basalt itself,
    /// whatever folder they run from.
    /// </summary>
    private (BlockedApp App, string Display)? FolderTarget(
        List<(string Folder, FolderEntry Target)> folders, string processName, int processId)
    {
        if (folders.Count == 0) return null;
        if (processId == Environment.ProcessId || CriticalProcesses.Contains(processName)) return null;

        var path = _paths.PathOf(processId);
        var entry = FolderBlock.TargetFor(processName, path, folders, CriticalProcesses.Contains);
        if (entry is null) return null;

        var display = string.IsNullOrEmpty(entry.App.Library)
            ? entry.App.DisplayName
            : FolderBlock.ChildFolderName(path, entry.Folder) ?? entry.App.DisplayName;
        return (entry.App, display);
    }

    public event EventHandler<BlockEvent>? Blocked;

    /// <summary>
    /// Raised each sweep while the Soft shield is up, saying whether a blocked
    /// app is the foreground window (F7, roadmap 1.7). At Firm, Sealed or with
    /// hard kill on, blocked apps are closed instead, so it is raised there only
    /// when the profile has websites, and only ever names a website (F10
    /// interim): a browser tab cannot be closed, so every shield gets the notice.
    /// </summary>
    public event EventHandler<ForegroundSighting>? SoftForeground;

    /// <summary>True while a sprint is running or the sleep window is open.</summary>
    public bool IsEnforcing { get; private set; }

    public ShieldLevel ActiveShield { get; private set; } = ShieldLevel.Firm;

    /// <summary>Total enforcement actions since the service started.</summary>
    public int EnforcementCount { get; private set; }

    public double PollSeconds
    {
        get => _timer.Interval / 1000.0;
        set => _timer.Interval = Math.Max(250, value * 1000);
    }

    public AppBlockerService(SettingsService settingsService, AppSettings settings)
    {
        _settingsService = settingsService;
        _settings = settings;
        _targets = settings.ActiveProfile.Apps.ToList();
        _sites = settings.ActiveProfile.Sites.ToList();

        _timer = new System.Timers.Timer(2000) { AutoReset = true };
        _timer.Elapsed += (_, _) => Tick();
        _timer.Start();
    }

    /// <summary>
    /// Republish settings to the watcher. Must be called on the UI thread after
    /// any change to the blocklist, or after the active profile changes — it is
    /// what refreshes the private snapshot.
    /// </summary>
    public void UpdateSettings(AppSettings settings)
    {
        lock (_gate)
        {
            _settings = settings;
            _targets = settings.ActiveProfile.Apps.ToList();
            _sites = settings.ActiveProfile.Sites.ToList();
        }
    }

    /// <summary>
    /// Blocked apps that are running right now, by display name (F7,
    /// roadmap 1.8).
    ///
    /// Used before a sprint starts, to tell the customer what is about to be
    /// closed while they can still do something about it. Read-only: it
    /// enforces nothing and changes nothing. Takes the profile, because a
    /// scheduled template's heads-up (F6) names what its own list will close.
    /// </summary>
    public IReadOnlyList<string> RunningBlockedApps(BlocklistProfile profile)
    {
        var targets = new Dictionary<string, BlockedApp>(StringComparer.OrdinalIgnoreCase);
        foreach (var app in profile.Apps)
        {
            if (!app.IsEnabled) continue;
            foreach (var processName in app.AllProcessNames) targets[processName] = app;
        }
        var folderTargets = FolderTargets(profile.Apps);
        if (targets.Count == 0 && folderTargets.Count == 0) return Array.Empty<string>();

        var found = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var process in SafeGetProcesses())
        {
            try
            {
                var name = process.ProcessName;
                if (CriticalProcesses.Contains(name)) continue;
                string display;
                if (targets.TryGetValue(name, out var app)) display = app.DisplayName;
                else if (FolderTarget(folderTargets, name, process.Id) is { } byFolder) display = byFolder.Display;
                else continue;
                // One line per app, not per process — the same reason #138
                // counts apps: "Steam, Steam, Steam, Steam" is not a list.
                if (seen.Add(display)) found.Add(display);
            }
            catch
            {
                // A process that vanished mid-enumeration is not worth a log line.
            }
            finally
            {
                process.Dispose();
            }
        }

        found.Sort(StringComparer.CurrentCultureIgnoreCase);
        return found;
    }

    /// <summary>The same, on the list the next sprint would enforce: the active profile's.</summary>
    public IReadOnlyList<string> RunningBlockedApps(AppSettings settings) =>
        RunningBlockedApps(settings.ActiveProfile);

    /// <summary>
    /// The Soft notice's "Close Discord" button (1.0.10). The user chose it;
    /// Soft never closes anything on its own. Asks every running process of
    /// that app to close, the way its own close button would, so unsaved work
    /// gets its "save changes?" prompt. Never kills, and never touches a
    /// critical process. Returns how many processes accepted the close
    /// request: 0 when none has a main window to close (an app hidden in the
    /// tray, or one whose main window is disabled behind its own prompt), when
    /// the app is not running, or when it is no longer on the active
    /// blocklist. 0 is not a failure; the caller says so in the log.
    /// </summary>
    public int AskToClose(string displayName, AppSettings settings)
    {
        var app = settings.ActiveProfile.Apps.FirstOrDefault(a =>
            a.IsEnabled && string.Equals(a.DisplayName, displayName, StringComparison.OrdinalIgnoreCase));

        // A game blocked by folder is named by the notice as the sweep named
        // it, which for a whole library is the game's folder, not an entry.
        var folderTargets = FolderTargets(settings.ActiveProfile.Apps);
        if (app is null && folderTargets.Count == 0) return 0;

        var names = new HashSet<string>(app?.AllProcessNames ?? Enumerable.Empty<string>(),
            StringComparer.OrdinalIgnoreCase);
        var asked = 0;
        foreach (var process in SafeGetProcesses())
        {
            try
            {
                var name = process.ProcessName;
                if (CriticalProcesses.Contains(name)) continue;
                if (!names.Contains(name)
                    && !(FolderTarget(folderTargets, name, process.Id) is { } byFolder
                         && string.Equals(byFolder.Display, displayName, StringComparison.OrdinalIgnoreCase)))
                    continue;
                if (process.CloseMainWindow() || PackagedWindows.CloseFramesOf(process.Id))
                {
                    asked++;
                    Log.Info($"soft: asked {name} (pid {process.Id}) to close, as the user chose");
                }
            }
            catch (Exception ex)
            {
                Log.Warn($"soft: could not ask pid {Safe(() => process.Id)} to close: {ex.Message}");
            }
            finally
            {
                process.Dispose();
            }
        }
        return asked;
    }

    public void BeginEnforcing(ShieldLevel shield)
    {
        lock (_gate)
        {
            IsEnforcing = true;
            ActiveShield = shield;
            _present.Clear();
            _closingAt.Clear();
            _couldNotClose.Clear();
            _awaitingExit.Clear();
            _libraryScanAfterUtc = DateTime.MinValue;   // each sprint starts from the libraries as they are now
        }
        Log.Info($"blocker enforcing at shield {shield}");
    }

    public void StopEnforcing()
    {
        lock (_gate)
        {
            IsEnforcing = false;
            _present.Clear();
            _closingAt.Clear();
            _couldNotClose.Clear();
            _awaitingExit.Clear();
        }
        Log.Info("blocker stood down");
    }

    /// <summary>True when local time falls inside the configured sleep window.</summary>
    public static bool IsWithinSleepWindow(AppSettings settings, DateTime? nowLocal = null)
    {
        if (!settings.IsSleepBlockEnabled) return false;

        var now = (nowLocal ?? DateTime.Now).TimeOfDay;
        var start = settings.SleepBlockStartTime;
        var end = settings.SleepBlockEndTime;

        // A window like 22:00 → 06:00 wraps past midnight.
        return start <= end
            ? now >= start && now < end
            : now >= start || now < end;
    }

    /// <summary>
    /// Whether anything is still being enforced right now. <see cref="Tick"/>
    /// copies <see cref="IsEnforcing"/> before it lists processes, so a sweep
    /// that began just before <see cref="StopEnforcing"/> (a sprint ending, a
    /// break starting) carries a stale answer. Asked again under the gate
    /// before every close or kill, so a break never closes an app (#289). The
    /// notice band asks too: the sleep window closes apps with no sprint running.
    /// </summary>
    public bool StillEnforcing()
    {
        lock (_gate)
        {
            return IsEnforcing || IsWithinSleepWindow(_settings);
        }
    }

    /// <summary>
    /// Whether an app that was warned is still on its way out. The notice band
    /// asks, because only the blocker knows every process that makes up an
    /// app: a helper that exits first does not mean the app has gone.
    /// </summary>
    /// <param name="displayName">The name the warning used.</param>
    public bool IsClosing(string displayName)
    {
        lock (_gate) return _closingAt.ContainsKey(displayName);
    }

    private void Tick()
    {
        AppSettings settings;
        bool enforcing;
        ShieldLevel shield;
        List<BlockedApp> candidates;
        List<string> sites;

        lock (_gate)
        {
            settings = _settings;
            enforcing = IsEnforcing;
            shield = ActiveShield;
            candidates = _targets;          // snapshot reference; never mutated in place
            sites = _sites;
        }

        // The sleep window enforces on its own, without a running sprint.
        var sleepActive = IsWithinSleepWindow(settings);
        if (!enforcing && !sleepActive)
        {
            // Nothing is being enforced, so forget what was seen. A sprint
            // clears this through StopEnforcing; the sleep window has no such
            // moment, and the per-tick cleanup below never runs on the tick
            // that closes it. A deadline left over from 06:00 made the first
            // sweep of the next night kill the app on sight — no warning, no
            // seconds to save — and _present kept the sighting from counting.
            lock (_gate)
            {
                _present.Clear();
                _closingAt.Clear();
                _couldNotClose.Clear();
                _awaitingExit.Clear();
                _libraryScanAfterUtc = DateTime.MinValue;   // so the sleep window opens on today's libraries too
            }
            _paths.Clear();
            return;
        }

        // A scheduled sleep block closes apps. Nudging at 2am helps nobody —
        // there is no one watching the screen to be nudged. That is the
        // window's floor, not the sprint's: a Soft sprint running through the
        // night used to switch the nightly shield off entirely, which is less
        // enforcement than no sprint at all.
        if (sleepActive && shield < ShieldLevel.Firm) shield = ShieldLevel.Firm;

        var targets = new Dictionary<string, BlockedApp>(StringComparer.OrdinalIgnoreCase);
        foreach (var app in candidates)
        {
            if (!app.IsEnabled) continue;
            foreach (var processName in app.AllProcessNames) targets[processName] = app;
        }

        // Entries that block by folder: a game's install folder, or a
        // launcher's games folders (overhaul item 25).
        FollowLibraries(candidates);
        var folderTargets = FolderTargets(candidates);

        if (targets.Count == 0 && folderTargets.Count == 0)
        {
            // #269: an empty profile has no pending enforcement state.
            lock (_gate)
            {
                _present.Clear();
                _closingAt.Clear();
                _awaitingExit.Clear();
            }
            // A profile of websites only still gets its notice during a sprint.
            if (enforcing && sites.Count > 0) ReportForeground(targets, folderTargets, sites, reportApps: false);
            return;
        }

        // Grouped by blocklist entry rather than walked process by process.
        // Closing gracefully is a decision about an *app* — warn once, ask all
        // of its windows to close, kill whatever is left when the grace period
        // runs out — and the old per-process loop could not express that: its
        // pid bookkeeping skipped a process it had already seen, which is
        // exactly the process the deadline needs to come back and kill.
        var running = new Dictionary<string, (BlockedApp App, List<Process> Processes)>(
            StringComparer.OrdinalIgnoreCase);

        foreach (var process in SafeGetProcesses())
        {
            var keep = false;
            try
            {
                var name = process.ProcessName;
                if (CriticalProcesses.Contains(name)) continue;

                // By name first; else by the folder its executable is in.
                // A whole library is grouped game by game, under each game's name.
                string display;
                if (targets.TryGetValue(name, out var app)) display = app.DisplayName;
                else if (FolderTarget(folderTargets, name, process.Id) is { } byFolder) (app, display) = byFolder;
                else continue;

                if (!running.TryGetValue(display, out var entry))
                {
                    entry = (app, new List<Process>());
                    running[display] = entry;
                }
                entry.Processes.Add(process);
                keep = true;
            }
            catch (Exception ex)
            {
                Log.Warn($"could not inspect pid {Safe(() => process.Id)}: {ex.Message}");
            }
            finally
            {
                if (!keep) process.Dispose();
            }
        }

        try
        {
            var hardKill = settings.HardKillModeEnabled;
            var terminate = shield >= ShieldLevel.Firm || hardKill;
            var graceful = GracefulClose.IsGraceful(shield, hardKill);
            var now = DateTime.UtcNow;

            // Soft's only intervention is the notice, so it is the only shield
            // that looks for blocked apps in front. Firm and Sealed close the
            // app; asking them to also put a full-screen panel over it would be
            // covering a window that is about to disappear. Websites are the
            // exception at every shield (F10 interim): the notice is all there
            // is for a tab, because closing the browser would close every tab.
            // Only during a sprint: the sleep window has nobody to tell.
            if (!terminate || (enforcing && sites.Count > 0))
                ReportForeground(targets, folderTargets, sites, reportApps: !terminate);

            foreach (var (key, entry) in running)
            {
                var app = entry.App;
                var processes = entry.Processes;

                // The sprint may have ended since this sweep began (#289).
                if (!StillEnforcing()) break;

                bool firstSighting;
                lock (_gate) firstSighting = _present.Add(key);

                if (!terminate)
                {
                    // Soft notes it and leaves it alone. Logged when it appears,
                    // not on every sweep it is still there: that was a line
                    // every two seconds per open app (overhaul item 5).
                    if (firstSighting)
                    {
                        Log.Info($"nudged blocked app {key} at shield {shield}");
                        Report(app, key, processes, shield, BlockOutcome.Noted, counts: true);
                    }
                    continue;
                }

                if (!graceful)
                {
                    // Hard kill is instant by design: someone who turned it on
                    // asked for no way round it, and ten seconds is a way round it.
                    if (!StillEnforcing()) break;
                    CloseNow(key, app, processes, shield, counts: firstSighting, alwaysReportClosed: false);
                    continue;
                }

                DateTime deadline;
                bool alreadyClosing;
                bool quiet;     // already said it cannot be closed; retry without repeating it
                lock (_gate)
                {
                    alreadyClosing = _closingAt.TryGetValue(key, out deadline);
                    quiet = _couldNotClose.Contains(key);
                }

                // It could not be closed before and it can be now: reopened
                // without administrator rights. It is about to be closed, so it
                // gets the warning again; staying quiet closed it unannounced.
                if (quiet && !alreadyClosing && processes.All(CanBeClosed))
                {
                    lock (_gate) _couldNotClose.Remove(key);
                    quiet = false;
                    firstSighting = true;
                }

                if (!alreadyClosing)
                {
                    // Ask first. CloseMainWindow sends the same request the
                    // window's own close button does, so an app with unsaved
                    // work gets to put its "save before closing?" prompt up.
                    // A classic Store app's window belongs to
                    // ApplicationFrameHost, so its own process has no main
                    // window; its frame is asked instead (#348).
                    if (!StillEnforcing()) break;
                    foreach (var process in processes)
                    {
                        try
                        {
                            if ((process.CloseMainWindow() || PackagedWindows.CloseFramesOf(process.Id)) && !quiet)
                                Log.Info($"asked {process.ProcessName} (pid {process.Id}) to close");
                        }
                        catch (Exception ex)
                        {
                            if (!quiet) Log.Warn($"could not ask pid {Safe(() => process.Id)} to close: {ex.Message}");
                        }
                    }

                    lock (_gate) _closingAt[key] = now + GracefulClose.Grace;
                    if (!quiet)
                        Log.Info($"{key} blocked at shield {shield}; closing in {GracefulClose.Grace.TotalSeconds:0} s");

                    // Counted here rather than at the kill: the distraction
                    // happened when the app appeared, and an app that takes the
                    // hint and closes itself must still count.
                    //
                    // An app that already refused its close this sprint (it
                    // runs as administrator) and has been opened again is
                    // counted as noticed. "Closing in 10 seconds" about it a
                    // second time is a warning the shield knows it may not
                    // keep, and nothing later took back the "closed" it was
                    // counted as, so the summary said "closed once".
                    var sighting = quiet ? BlockOutcome.Noted : BlockOutcome.Closing;
                    if (firstSighting) Report(app, key, processes, shield, sighting, counts: true);
                    continue;
                }

                if (now < deadline) continue;   // still saving; leave it alone

                if (!StillEnforcing()) break;
                // Not counted again: the sighting was counted when it was warned.
                // The deadline is dropped only once the close is settled; an
                // app that is slow to go is looked at again next sweep.
                if (CloseNow(key, app, processes, shield, counts: false, alwaysReportClosed: true))
                    lock (_gate) _closingAt.Remove(key);
            }

            // Entries with nothing running any more are forgotten, so reopening
            // one counts as a fresh distraction — which is what the label
            // promises — and a half-finished close never outlives the app.
            lock (_gate)
            {
                _present.IntersectWith(running.Keys);
                foreach (var gone in _closingAt.Keys.Where(k => !running.ContainsKey(k)).ToList())
                    _closingAt.Remove(gone);
            }

            // An app that was slow to go after its close and has gone now.
            List<PendingExit> gonePending;
            lock (_gate)
            {
                gonePending = _awaitingExit.Where(p => !running.ContainsKey(p.Key)).Select(p => p.Value).ToList();
                foreach (var gone in _awaitingExit.Keys.Where(k => !running.ContainsKey(k)).ToList())
                    _awaitingExit.Remove(gone);
            }
            foreach (var pending in gonePending)
                if (StillEnforcing())
                    Report(pending.App, pending.Display, new List<Process>(), pending.Shield, BlockOutcome.Closed,
                        pending.Counts);
        }
        finally
        {
            foreach (var entry in running.Values)
                foreach (var process in entry.Processes)
                    process.Dispose();
            _paths.EndSweep();
        }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr window);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr window, System.Text.StringBuilder text, int maxCount);

    /// <summary>
    /// Says whether the foreground window belongs to a blocked app (F7,
    /// roadmap 1.7).
    ///
    /// Deliberately the timid version of this: two user-level calls that read
    /// which window has focus and which process owns it. No hooks, no injection
    /// into another process, nothing that needs a driver or admin rights — the
    /// same restraint as the rest of the blocker. It reads; it never acts.
    ///
    /// When the profile has websites and the window is a browser, it also reads
    /// that window's title with <c>GetWindowText</c> (F10 interim), which for
    /// another process's window returns the caption Windows already holds
    /// without asking the browser anything. The title is matched and dropped:
    /// never stored, never logged, never sent.
    /// <paramref name="reportApps"/> is false above Soft, where blocked apps
    /// are closed rather than noticed.
    /// </summary>
    private void ReportForeground(Dictionary<string, BlockedApp> targets,
                                  List<(string Folder, FolderEntry Target)> folderTargets,
                                  List<string> sites, bool reportApps)
    {
        if (SoftForeground is null) return;

        var window = GetForegroundWindow();
        if (window == IntPtr.Zero) return;

        if (GetWindowThreadProcessId(window, out var pid) == 0 || pid == 0) return;

        // A Store app's window in front belongs to ApplicationFrameHost; the
        // app it frames is the one to name (#348).
        if (PackagedWindows.AppProcessBehind(window) is { } framed) pid = framed;

        // Basalt's own windows — including the notice itself — are not a
        // sighting and not an absence of one. Reporting them would make the
        // notice close itself the moment it took focus.
        if (pid == (uint)Environment.ProcessId) return;

        string name;
        try
        {
            using var process = Process.GetProcessById((int)pid);
            name = process.ProcessName;
        }
        catch
        {
            // The window's process went away between the two calls.
            return;
        }

        string? blocked = null;
        var isWebsite = false;
        if (reportApps && !CriticalProcesses.Contains(name) && targets.TryGetValue(name, out var app))
        {
            blocked = app.DisplayName;
        }
        else if (reportApps && FolderTarget(folderTargets, name, (int)pid) is { } byFolder)
        {
            blocked = byFolder.Display;     // a game, by the folder it runs from
        }
        else if (sites.Count > 0 && WebsiteTitleMatch.Browsers.Contains(name))
        {
            blocked = WebsiteTitleMatch.Match(name, WindowTitle(window), sites);
            isWebsite = blocked is not null;
        }

        SoftForeground.Invoke(this, new ForegroundSighting(blocked, window, DateTime.UtcNow, isWebsite));
    }

    /// <summary>A window's title, or "" when it has none or has gone.</summary>
    private static string WindowTitle(IntPtr window)
    {
        try
        {
            var length = GetWindowTextLength(window);
            if (length <= 0) return "";
            var text = new System.Text.StringBuilder(Math.Min(length, 1024) + 1);
            GetWindowText(window, text, text.Capacity);
            return text.ToString();
        }
        catch
        {
            return "";
        }
    }

    /// <summary>
    /// Closes an app's processes and reports what happened, truthfully
    /// (overhaul item 5): "closed" only once they are gone, "could not be
    /// closed" once per sprint when they are not, and nothing at all on the
    /// quiet retries after that. Returns false while the answer is still open,
    /// which is an app whose close went through but which has not gone yet.
    /// <paramref name="alwaysReportClosed"/> is the follow-up to a warning,
    /// which says "closed" even though the sighting is not counted again.
    /// </summary>
    private bool CloseNow(string key, BlockedApp app, List<Process> processes, ShieldLevel shield,
                          bool counts, bool alwaysReportClosed)
    {
        bool alreadyReported;
        PendingExit? pending;
        lock (_gate)
        {
            alreadyReported = _couldNotClose.Contains(key);
            _awaitingExit.TryGetValue(key, out pending);
        }
        counts |= pending?.Counts ?? false;
        var attempts = (pending?.Attempts ?? 0) + 1;

        var (denied, stillRunning) = KillAll(processes, shield, quiet: alreadyReported);

        switch (CloseAttempt.Decide(denied, stillRunning, attempts, alreadyReported))
        {
            case CloseVerdict.Closed:
                lock (_gate) _awaitingExit.Remove(key);
                if (counts || alwaysReportClosed || pending is not null)
                    Report(app, key, processes, shield, BlockOutcome.Closed, counts);
                return true;

            case CloseVerdict.Wait:
                lock (_gate) _awaitingExit[key] = new PendingExit(app, key, shield, counts, attempts);
                return false;

            case CloseVerdict.CouldNotClose:
                lock (_gate)
                {
                    _awaitingExit.Remove(key);
                    _couldNotClose.Add(key);
                }
                Log.Warn($"could not close {key} at shield {shield}; it may be running as administrator. "
                         + "Said once; retrying quietly.");
                Report(app, key, processes, shield, BlockOutcome.CouldNotClose, counts);
                return true;

            default:    // KeepTrying: already said, so say nothing
                lock (_gate) _awaitingExit.Remove(key);
                return true;
        }
    }

    /// <summary>How long a sweep waits for processes it has just closed to be gone.</summary>
    private static readonly TimeSpan ExitWait = TimeSpan.FromMilliseconds(400);

    /// <summary>
    /// Ends each process. Denied is true when Windows refused one that is
    /// still running (access denied on an elevated process is the routine
    /// case); StillRunning when any is left after a short wait.
    /// </summary>
    private static (bool Denied, bool StillRunning) KillAll(List<Process> processes, ShieldLevel shield, bool quiet)
    {
        var denied = false;
        var refused = new HashSet<Process>();
        foreach (var process in processes)
        {
            try
            {
                if (process.HasExited) continue;
                process.Kill(entireProcessTree: false);
                if (!quiet)
                    Log.Info($"terminated blocked process {process.ProcessName} (pid {process.Id}) at shield {shield}");
            }
            catch (Exception ex)
            {
                refused.Add(process);
                if (!quiet) Log.Warn($"could not close pid {Safe(() => process.Id)}: {ex.Message}");
            }
        }

        var stillRunning = false;
        var until = DateTime.UtcNow + ExitWait;
        foreach (var process in processes)
        {
            var gone = false;
            try
            {
                if (!refused.Contains(process))
                {
                    var left = until - DateTime.UtcNow;
                    if (left > TimeSpan.Zero) process.WaitForExit((int)left.TotalMilliseconds);
                }
                gone = process.HasExited;
            }
            catch
            {
                // Not allowed to ask whether it has gone: then it has not been closed by us.
            }
            if (gone) continue;
            stillRunning = true;
            if (refused.Contains(process)) denied = true;
        }
        return (denied, stillRunning);
    }

    /// <param name="display">
    /// The name the customer sees: the entry's own, or for a whole game
    /// library the game that was running (overhaul item 25).
    /// </param>
    private void Report(BlockedApp app, string display, List<Process> processes, ShieldLevel shield,
                        BlockOutcome outcome, bool counts)
    {
        var name = processes.Count > 0 ? SafeName(processes[0]) : app.ProcessName;
        if (counts) EnforcementCount++;

        // BlockCount is bound to the UI, so it is incremented by the subscriber
        // on the dispatcher rather than from this thread.
        Blocked?.Invoke(this, new BlockEvent(
            app, name, display, shield,
            Terminated: outcome != BlockOutcome.Noted,   // moved to close it; Outcome says whether it went
            AtUtc: DateTime.UtcNow,
            Outcome: outcome,
            CountsAsDistraction: counts));
    }

    /// <summary>
    /// Whether Windows lets Basalt end this process. It refuses the handle for
    /// one running as administrator, which is the usual reason a close fails.
    /// </summary>
    private static bool CanBeClosed(Process process)
    {
        try
        {
            return !process.SafeHandle.IsInvalid;
        }
        catch
        {
            return false;
        }
    }

    private static string SafeName(Process process)
    {
        try { return process.ProcessName; }
        catch { return ""; }
    }

    private static IEnumerable<Process> SafeGetProcesses()
    {
        try { return Process.GetProcesses(); }
        catch (Exception ex)
        {
            Log.Error("process enumeration failed", ex);
            return Array.Empty<Process>();
        }
    }

    private static string Safe(Func<int> f)
    {
        try { return f().ToString(); } catch { return "?"; }
    }

    public void Dispose()
    {
        _timer.Stop();
        _timer.Dispose();
        GC.SuppressFinalize(this);
    }
}
