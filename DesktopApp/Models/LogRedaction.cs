using System.Text.RegularExpressions;

namespace FlowShield.Models;

/// <summary>
/// What of the diagnostic log may go into a diagnostics bundle (#400).
///
/// The log is written for this PC: it names blocked apps and websites,
/// blocklists and study templates, repeats toasts, and carries exception
/// messages with whatever path or text caused them. Scrubbing that for known
/// values can't work (an app removed yesterday is in no setting today), so the
/// bundle keeps only what is listed here:
///  - a message matching one of <see cref="Messages"/>, with every part that
///    could be the customer's replaced by [redacted];
///  - an exception's type, never its message;
///  - stack frames, with the file's name but not its folder.
/// Anything else is [message not included], so a log call added later is
/// private until someone lists it. List one only when support would need it.
/// </summary>
public static class LogRedaction
{
    public const string Redacted = "[redacted]";
    public const string Omitted = "[message not included]";

    /// <summary>
    /// The messages the app writes. {} is private and always replaced; {n} is a
    /// number or time, {w} a single word from the code (a shield level, yes or
    /// no), {d} a UTC date and time. A slot that could hold a name the customer
    /// chose must be {}.
    /// </summary>
    private static readonly string[] Messages =
    {
        // startup, shutdown, window
        "fatal", "fatal: unknown", "unhandled UI exception", "async command failed",
        "shutdown cleanup failed", "close cleanup failed", "Basalt starting (args: {})", "Basalt exited",
        "Basalt is already running; brought it forward and exiting",
        "Basalt is already running but didn't answer; exiting",
        "second launch handed over", "single instance: couldn't reach the running copy ({})",
        "single instance listener", "Velopack bootstrap skipped: {}",
        "short end-sprint timers enabled by --short-timers flag",
        "five-second sprints enabled by --short-sprints flag",
        "short schedule windows enabled by --short-schedules flag",
        "six-second notice lock enabled by --long-notice-lock flag",
        "dev mode enabled by --dev flag", "settings reset by --reset flag",
        "license server overridden: {}", "free trial expired by --expire-trial flag",
        "free trial set to expire in {n}s by --expire-trial-in flag",
        "--expire-trial-in={n} ignored: it would move the trial start later, not earlier",
        "terms accepted by the --accept-terms flag",
        "window placed where it was: {n},{n} {n}x{n}", "window placed where it was: {n},{n} {n}x{n}, maximised",
        "window fitted to work area {n}: {n} -> {n}",
        "could not restore the window's placement", "could not note the window's placement",
        "global hotkey registered: Ctrl+Alt+F starts the last sprint",
        "global hotkey Ctrl+Alt+F is already in use; leaving it off",
        "tray icon setup failed", "countdown tray icon unavailable: {}", "title bar theme unavailable: {}",
        "started in tray", "could not start in tray", "minimised to tray on close",
        "could not create the window handle while hidden; the global hotkey waits for the window",
        "quit deferred until the running sprint ends", "the error dialog could not be shown",
        "theme applied: {w} (preference {w})", "theme switch failed",
        "cannot follow the Windows theme: {}", "cannot read the Windows app theme: {}",
        "theme not switched: no Tokens dictionary is merged in App.Resources",
        "shield glyphs not reloaded: ShieldGlyphs.xaml is not merged in App.Resources",
        "backdrop: Windows build {n} has no Mica; solid colours",
        "backdrop: DWM {} request returned {}", "backdrop: Mica unavailable: {}",
        "backdrop: cannot read the transparency setting: {}", "backdrop: {w} ({}; after {})",

        // notices and notifications
        "toast: {}", "notification: {w}", "could not show a notification: {}",
        "could not show the soft notice", "could not close the soft notice: {}",
        "could not show the on-screen notice", "could not close the on-screen notice: {}",
        "could not make the on-screen notice a no-focus window: {}",
        "could not place the on-screen notice", "could not place the on-screen notice: {}",
        "could not find {}'s screen: {}",
        "could not show the mini timer", "could not close the mini timer: {}",
        "could not make the mini timer a no-focus window: {}",
        "could not place the mini timer", "could not place the mini timer: {}",
        "could not place the soft notice over the blocked app's monitor",
        "could not place the soft notice on the right monitor: {}",
        "setup panel: acrylic snapshot took {n} ms", "setup panel: acrylic snapshot failed, solid E3 instead: {}",
        "website notice shown for {}", "soft notice shown for {}", "soft notice dismissed: back to work from {}",
        "soft notice: close {} chosen; nothing to ask (not running, or no main window to close)",
        "soft notice: close {} chosen; asked {n} process(es)", "soft notice: {} allowed for {n} minutes",

        // blocker
        "blocker enforcing at shield {w}", "blocker stood down", "process enumeration failed",
        "soft: asked {} (pid {n}) to close, as the user chose", "soft: could not ask pid {n} to close: {}",
        "could not inspect pid {n}: {}", "nudged blocked app {} at shield {w}", "asked {} (pid {n}) to close",
        "could not ask pid {n} to close: {}", "{} blocked at shield {w}; closing in {n} s",
        "could not close {} at shield {w}; it may be running as administrator. Said once; retrying quietly.",
        "terminated blocked process {} (pid {n}) at shield {w}", "could not close pid {n}: {}",

        // blocklists, apps and websites
        "blocklist profiles ready: {n}, active {}", "blocklist profile switched to {} ({n} apps)",
        "blocklist profile added: {}", "blocklist profile renamed: {}", "blocklist profile duplicated: {}",
        "blocklist profile deleted: {}", "blocked by folder: {}, {n} folder(s)",
        "game library entries now follow the libraries found on this PC",
        "blocked app added: {}", "blocked app removed: {}", "blocked website added: {}",
        "blocked website removed: {}",
        "app picker: {n} found on this PC, {n} listed, {n} with icons", "app picker: couldn't read {}: {}",
        "could not load app suggestions",
        "game libraries: could not be read again: {}", "game libraries: Steam could not be read: {}",
        "game libraries: Epic could not be read: {}", "game libraries: {n} Steam folder(s), {n} game(s)",

        // sprints, breaks, first run, terms
        "sprint started: {n}m at shield {w}, blocklist {}",
        "sprint ended: completed={w} interrupted={w} momentum={n}",
        "sprint cancelled within the grace period", "end requested: {w} flow at shield {w}",
        "end cancelled: kept going", "sprint tick {n} s late",
        "sprint refused: the terms have not been accepted", "sprint refused: the first-run wizard is still showing",
        "found a saved sprint from {d} ({n}m, {w}): {w}", "resumed sprint restored its blocklist: {}",
        "a note being typed was kept as the next sprint started",
        "pre-sprint: not now, with {n} blocked app(s) open", "pre-sprint: closing {n} blocked app(s) first",
        "pre-sprint: starting with {n} blocked app(s) open", "pre-sprint: {n} blocked app(s) already open",
        "break started: {n} minute(s)", "break cut short", "break skipped", "paused cycle ended by hand",
        "break ended {n} minute(s) ago, unseen; cycle paused", "a saved break had already run out; ended quietly",
        "break resumed, {n} s left",
        "first run shown", "first run skipped at step {n}",
        "first run finished: {n} apps, shield {w}, {n} min, start with Windows {w}, sprint {}",
        "terms gate shown for version {n}", "terms {n} accepted",
        "access granted", "free trial ended; app locked", "free trial started; ends {d}",
        "trial record unreadable: {}", "could not write the trial record: {}",

        // templates and schedules
        "study templates ready: {n}, schedules {n}", "template applied: {}", "template saved: {}",
        "template deleted: {}", "built-in templates restored: {n}",
        "schedule saved: {}", "schedule deleted: {}", "schedule {w}: {}", "schedule tick {n} s late",
        "schedules cannot follow clock changes: {}",
        "schedules: the clock or time zone changed; reading the zone again",
        "schedule {} not offered: its start at {}", "schedule {w} for {} failed: {}",
        "schedule {w} for {} skipped: busy or gated", "schedule start for {} offered, not started: nothing asked first",
        "schedule start for {} waits on the open-apps question",
        "schedule start for {} refused ({}); kept to offer when free",
        "refused schedule start {} dropped: no longer wanted, or past the late window",
        "schedule card shown: {w} for {}, naming {n} open app(s), window {w}", "schedule card dropped: {}",
        "schedule skipped for today: {}",
        "jump list start of {} skipped: the open-apps question is up",
        "jump list template start refused: the terms or the welcome are showing",
        "jump list: no entry for template {}; its id can't go on a command line",
        "jump list: the shell rejected {n} of {n} entries: {}", "jump list: {n} entries",
        "could not build the jump list: {}", "jump list: cleared", "could not clear the jump list: {}",
        "sleep blocking {w}", "sleep window saved: {n} to {n}",

        // license and links
        "validating license against {}",
        "license request got a server error (attempt {n}): HTTP {n}; the server may be waking up",
        "license request failed (attempt {n}): {}; the server may be waking up",
        "license server unreachable after retries", "license server unreachable", "license validation failed",
        "license check got HTTP {n}, which is not a verdict",
        "license activated: status={w} devices={n}/{n}", "license rejected: {}",
        "background refresh downgraded license: {w}", "background license refresh skipped: {}",
        "deactivation stopped: the seat was not released, so the license stays on this PC",
        "license deactivated locally", "device seat release: HTTP {n}", "device seat release by seat token: HTTP {n}",
        "{} got a server error (attempt {n}): HTTP {n}; the server may be waking up",
        "{} failed (attempt {n}): {}; the server may be waking up", "{} failed",
        "could not list devices: {}", "device release by token: HTTP {n}", "could not release device: {}",
        "MachineGuid unavailable: {}", "account SID unavailable: {}",
        "activation link received; waiting for confirmation", "activation link dismissed",
        "ignored a flowshield:// link that isn't a valid activation link",
        "flowshield:// registered", "flowshield:// removed", "could not register flowshield://",
        "could not remove flowshield://", "could not read the flowshield:// registration: {}",
        "opening upgrade page {}", "could not open {}",
        "start-with-Windows {w}", "could not register start-with-Windows: executable path unavailable",
        "could not update the Run key",

        // settings, data and updates
        "saving settings failed", "migrated settings from {}", "settings migration skipped: {}",
        "settings load failed ({}); looking for an earlier copy", "backup {} could not be read ({})",
        "settings restored from {}", "could not put the recovered settings back yet: {}",
        "no readable backup; starting fresh", "could not list backups: {}",
        "daily backup skipped: {}", "restore failed: {}", "restore refused: {}",
        "could not remove the backup folder: {}", "could not delete {}: {}",
        "could not keep the unreadable settings file: {}",
        "could not relaunch after restoring a backup", "could not relaunch after deleting local data",
        "privacy export written (licence key excluded)", "delete everything: starting", "delete everything failed",
        "could not remove the Start with Windows entry: {}", "data export failed: {}",
        "journal exported: {n} session(s), {w}", "journal export failed: {}",
        "diagnostics could not be built", "diagnostics save failed: {}",
        "feedback sent", "feedback not sent: {w}", "feedback could not be sent",
        "using local update feed: {}", "ignoring FLOWSHIELD_UPDATE_FEED: expected an existing absolute local directory",
        "updates unavailable in this context: {}", "update check: already on the latest version",
        "update available: {}; downloading", "update {} staged for next restart", "update check failed: {}",
        "update deferred: a routine or shield is active", "applying update {} and restarting",
        "applying the update failed", "applying the update on exit failed",
        "background update check failed: {}", "background updates failed: {}",
    };

    // Most literal text first, so "saving settings failed" is itself and not "{} failed".
    private static readonly Regex[] Shapes = Messages
        .OrderByDescending(m => Regex.Replace(m, @"\{\w?}", "").Length)
        .Select(Shape).ToArray();

    private static readonly Regex Entry = new(
        @"^(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d\.\d{3} \[(?:INFO |WARN |ERROR)\] )(.*)$", RegexOptions.Compiled);

    private static readonly Regex ExceptionType = new(
        @"^((?:[A-Za-z_]\w*\.)*[A-Za-z_]\w*(?:`\d+)?(?:Exception|Error))(?![\w.])", RegexOptions.Compiled);

    private static readonly Regex Frame = new(
        @"^\s+(at [A-Za-z0-9_<>`\[\],|$+]*\.[A-Za-z0-9_.<>`\[\],|$+]+\([A-Za-z0-9_.<>`\[\],&*+ ]*\))( in .*)?$",
        RegexOptions.Compiled);

    private static readonly Regex SourceFile = new(@"[\\/]([A-Za-z0-9_.]+\.cs):line (\d+)\s*$", RegexOptions.Compiled);

    private static readonly Regex TraceMarker = new(
        @"^\s*--- End of (inner exception )?stack trace( from previous location)? ---\s*$", RegexOptions.Compiled);

    /// <summary>
    /// The lines of a log that may be shared, in order. A line that continues an
    /// entry (a stack trace, the rest of a long message) is kept only when it is
    /// a stack frame or an inner exception's type.
    /// </summary>
    public static IEnumerable<string> Redact(IEnumerable<string> lines)
    {
        foreach (var line in lines)
        {
            var entry = Entry.Match(line);
            if (entry.Success)
            {
                yield return entry.Groups[1].Value + Message(entry.Groups[2].Value);
                continue;
            }

            if (Frame.Match(line) is { Success: true } frame)
            {
                var file = SourceFile.Match(frame.Groups[2].Value);
                yield return "   " + frame.Groups[1].Value
                    + (file.Success ? $" in {file.Groups[1].Value}:line {file.Groups[2].Value}" : "");
            }
            else if (line.StartsWith(" ---> ", StringComparison.Ordinal)
                     && ExceptionType.Match(line[6..]) is { Success: true } inner)
            {
                yield return " ---> " + inner.Groups[1].Value;
            }
            else if (TraceMarker.IsMatch(line))
            {
                yield return line;
            }
        }
    }

    /// <summary>One entry's message, after "date [LEVEL] ".</summary>
    private static string Message(string message)
    {
        // Log.Error(message, ex) writes "message :: ex.ToString()".
        var split = message.IndexOf(" :: ", StringComparison.Ordinal);
        if (split >= 0 && ExceptionType.Match(message[(split + 4)..]) is { Success: true } type)
            return $"{Listed(message[..split])} :: {type.Groups[1].Value}";

        return Listed(message);
    }

    private static string Listed(string message)
    {
        foreach (var shape in Shapes)
        {
            var match = shape.Match(message);
            if (!match.Success) continue;

            // Right to left, so the earlier slots' positions stay true.
            var hidden = match.Groups.Cast<Group>().Skip(1).Where(g => g.Success).OrderByDescending(g => g.Index);
            foreach (var g in hidden)
                message = message[..g.Index] + Redacted + message[(g.Index + g.Length)..];
            return message;
        }
        return Omitted;
    }

    /// <summary>A listed message as a pattern. Only the {} slots are captured.</summary>
    private static Regex Shape(string listed)
    {
        var pattern = Regex.Escape(listed)
            .Replace(@"\{}", "(.*?)")
            .Replace(@"\{n}", @"-?\d[\d.,;:x-]*")
            .Replace(@"\{w}", "[A-Za-z_-]+")
            .Replace(@"\{d}", @"\d{4}-\d\d-\d\d \d\d:\d\d:\d\dZ");
        return new Regex($"^{pattern}$", RegexOptions.Compiled);
    }
}
