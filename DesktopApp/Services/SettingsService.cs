using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FlowShield.Models;

namespace FlowShield.Services;

/// <summary>
/// Persists <see cref="AppSettings"/> to
/// <c>%APPDATA%\FlowShield\settings.json</c>, encrypted with Windows DPAPI
/// under the current user account.
///
/// Roaming AppData, deliberately, not Local. The installer puts the
/// application itself in <c>%LOCALAPPDATA%\FlowShield</c>, so settings kept
/// there would sit inside the install directory and could be wiped by an
/// update or uninstall — taking the customer's licence key with them.
///
/// The file is a small JSON envelope rather than a raw blob so it stays
/// inspectable (version, timestamp) without being readable:
/// <code>{ "version": 1, "protected": true, "entropy": "FlowShield.v1", "data": "&lt;base64&gt;" }</code>
/// </summary>
public class SettingsService
{
    /// <summary>Extra entropy mixed into the DPAPI blob. Not a secret — it scopes the blob to this app.</summary>
    public const string EntropyLabel = "FlowShield.v1";

    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes(EntropyLabel);

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = null,
    };

    private readonly object _gate = new();

    /// <summary>
    /// The plain-text bytes of the last thing actually written to disk, so a
    /// Save() that changed nothing can be coalesced away under <see cref="_gate"/>
    /// instead of re-encrypting and rewriting an identical file.
    /// </summary>
    private byte[]? _lastWrittenPlain;

    public string SettingsDirectory { get; }
    public string SettingsPath { get; }

    /// <summary>
    /// The file the latest save replaced, kept beside the settings file. It
    /// only ever holds a file this process read or wrote successfully, so an
    /// unreadable settings file can never displace a good copy.
    /// </summary>
    public string LastSavePath => SettingsPath + ".bak";

    /// <summary>One verified copy per day Basalt ran, newest <see cref="DailyBackupsKept"/> kept.</summary>
    public string BackupDirectory => Path.Combine(SettingsDirectory, "backups");

    public const int DailyBackupsKept = 7;

    /// <summary>Unreadable files moved aside by a failed load. They hold personal data, so only a few are kept.</summary>
    public const int UnreadableFilesKept = 3;

    /// <summary>What the last <see cref="Load"/> found; the app shows a notice when it restored or started fresh.</summary>
    public SettingsLoadReport LastLoad { get; private set; } = new(SettingsLoadOutcome.NoFile);

    /// <summary>True once this process has read or written the file now on disk.</summary>
    private bool _diskFileKnownGood;

    /// <summary>The local date a daily backup was last checked for, so a save doesn't stat the folder every time.</summary>
    private DateTime _backupCheckedFor;

    /// <summary>
    /// Set by <see cref="TryRestore"/>: the file on disk is now the restored
    /// copy and the settings in memory are stale, so nothing may be saved
    /// over it before the restart.
    /// </summary>
    private bool _frozenUntilRestart;

    /// <summary>Where settings used to live, before the installer claimed that path.</summary>
    private static string LegacyDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlowShield");

    public SettingsService(string? overrideDirectory = null)
    {
        SettingsDirectory = overrideDirectory
            ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "FlowShield");

        SettingsPath = Path.Combine(SettingsDirectory, "settings.json");
        Directory.CreateDirectory(SettingsDirectory);

        if (overrideDirectory is null) MigrateFromLegacyLocation();
    }

    /// <summary>
    /// Move settings written by a pre-installer build into the new location.
    ///
    /// Without this, anyone who used an earlier copy would silently appear to
    /// be on the Free tier after updating — their licence would look lost.
    /// Copy rather than move, so a failure leaves the original intact.
    /// </summary>
    private void MigrateFromLegacyLocation()
    {
        try
        {
            if (File.Exists(SettingsPath)) return;

            var legacy = Path.Combine(LegacyDirectory, "settings.json");
            if (!File.Exists(legacy)) return;

            // DPAPI is scoped to the user, not the path, so the blob still
            // decrypts after the move.
            File.Copy(legacy, SettingsPath, overwrite: false);
            Log.Info($"migrated settings from {legacy} to {SettingsPath}");
        }
        catch (Exception ex)
        {
            Log.Warn($"settings migration skipped: {ex.Message}");
        }
    }

    private sealed class Envelope
    {
        public int Version { get; set; } = 1;
        public bool Protected { get; set; } = true;
        public string Entropy { get; set; } = EntropyLabel;
        public string WrittenUtc { get; set; } = "";
        public string Data { get; set; } = "";
    }

    /// <summary>
    /// Reads the settings file. If it cannot be read, the save before the
    /// latest is tried, then each daily backup, newest first; the unreadable
    /// file is kept beside them. <see cref="LastLoad"/> says which happened.
    /// </summary>
    public AppSettings Load()
    {
        lock (_gate)
        {
            _diskFileKnownGood = false;
            _lastWrittenPlain = null;

            if (!File.Exists(SettingsPath))
            {
                // A first launch, a --reset, or Delete everything. Backups are
                // deliberately not restored here: a missing file is a choice,
                // an unreadable one is an accident.
                LastLoad = new SettingsLoadReport(SettingsLoadOutcome.NoFile);
                return new AppSettings();
            }

            if (TryRead(SettingsPath, out var loaded, out var plain, out _, out var reason))
            {
                // Remember what disk already holds, so a Save() that changes
                // nothing after a fresh Load() is recognised as a no-op too.
                _lastWrittenPlain = plain;
                _diskFileKnownGood = true;
                LastLoad = new SettingsLoadReport(SettingsLoadOutcome.Loaded);
                EnsureDailyBackup();
                return loaded!;
            }

            // A corrupt or foreign-user blob must not brick the app, and must
            // not cost the customer everything either.
            Log.Warn($"settings load failed ({reason}); looking for an earlier copy");
            var kept = Quarantine();

            foreach (var candidate in RecoveryCandidates())
            {
                if (!TryRead(candidate, out loaded, out _, out var writtenUtc, out var why))
                {
                    Log.Warn($"backup {Path.GetFileName(candidate)} could not be read ({why})");
                    continue;
                }

                Log.Warn($"settings restored from {Path.GetFileName(candidate)}");
                LastLoad = new SettingsLoadReport(
                    SettingsLoadOutcome.RestoredFromBackup,
                    writtenUtc ?? File.GetLastWriteTimeUtc(candidate), kept, reason);
                // Back in place now, not at the next save: a crash before then
                // would leave no settings file, which reads as a first launch.
                try
                {
                    File.Copy(candidate, SettingsPath, overwrite: false);
                }
                catch (Exception ex)
                {
                    Log.Warn($"could not put the recovered settings back yet: {ex.Message}");
                }
                return loaded!;
            }

            Log.Warn("no readable backup; starting fresh");
            LastLoad = new SettingsLoadReport(SettingsLoadOutcome.StartedFresh, null, kept, reason);
            return new AppSettings();
        }
    }

    /// <summary>Decodes one settings envelope. Never throws; <paramref name="reason"/> says why it failed.</summary>
    private static bool TryRead(string path, out AppSettings? settings, out byte[]? plain,
                                out DateTime? writtenUtc, out string? reason)
    {
        settings = null;
        plain = null;
        writtenUtc = null;
        reason = null;
        try
        {
            var envelope = JsonSerializer.Deserialize<Envelope>(File.ReadAllText(path));
            if (envelope is null || string.IsNullOrEmpty(envelope.Data))
                throw new InvalidDataException("the file holds no settings");

            var cipher = Convert.FromBase64String(envelope.Data);
            plain = envelope.Protected
                ? ProtectedData.Unprotect(cipher, Entropy, DataProtectionScope.CurrentUser)
                : cipher;

            settings = JsonSerializer.Deserialize<AppSettings>(Encoding.UTF8.GetString(plain))
                       ?? throw new InvalidDataException("the settings decode to nothing");

            if (DateTime.TryParse(envelope.WrittenUtc, System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.RoundtripKind, out var written))
                writtenUtc = written.ToUniversalTime();
            return true;
        }
        catch (Exception ex)
        {
            settings = null;
            plain = null;
            reason = $"{ex.GetType().Name}: {ex.Message}";
            return false;
        }
    }

    /// <summary>The copies a failed load may fall back to: the save before the latest, then daily backups, newest first.</summary>
    private IEnumerable<string> RecoveryCandidates()
    {
        if (File.Exists(LastSavePath)) yield return LastSavePath;
        foreach (var path in DailyBackupFiles()) yield return path;
    }

    private List<string> DailyBackupFiles()
    {
        try
        {
            if (!Directory.Exists(BackupDirectory)) return new List<string>();
            // settings-yyyy-MM-dd.json sorts by date as text.
            return Directory.GetFiles(BackupDirectory, "settings-????-??-??.json")
                .OrderByDescending(Path.GetFileName, StringComparer.Ordinal)
                .ToList();
        }
        catch (Exception ex)
        {
            Log.Warn($"could not list backups: {ex.Message}");
            return new List<string>();
        }
    }

    /// <summary>
    /// Copies today's settings file into the backup folder if today has none,
    /// and drops the oldest beyond <see cref="DailyBackupsKept"/>. Called only
    /// when the file on disk has just been read or written, so a backup is
    /// always a file known to decode. Best effort: a backup that can't be made
    /// must never stop a save.
    /// </summary>
    private void EnsureDailyBackup()
    {
        var today = DateTime.Now.Date;
        if (_backupCheckedFor == today) return;
        try
        {
            Directory.CreateDirectory(BackupDirectory);
            var path = Path.Combine(BackupDirectory, $"settings-{today:yyyy-MM-dd}.json");
            if (!File.Exists(path)) File.Copy(SettingsPath, path);

            foreach (var old in DailyBackupFiles().Skip(DailyBackupsKept))
                File.Delete(old);

            _backupCheckedFor = today;
        }
        catch (Exception ex)
        {
            Log.Warn($"daily backup skipped: {ex.Message}");
        }
    }

    /// <summary>Every copy that can be restored from Settings, newest first.</summary>
    public IReadOnlyList<SettingsBackup> ListBackups()
    {
        lock (_gate)
        {
            var found = new List<SettingsBackup>();
            foreach (var path in RecoveryCandidates())
            {
                // Listed only if it decodes: offering a copy that then fails
                // to restore would be a second disappointment.
                if (TryRead(path, out _, out _, out var writtenUtc, out _))
                    found.Add(new SettingsBackup(path, writtenUtc ?? File.GetLastWriteTimeUtc(path),
                        IsLastSave: string.Equals(path, LastSavePath, StringComparison.OrdinalIgnoreCase)));
            }
            return found.OrderByDescending(b => b.WrittenUtc).ToList();
        }
    }

    /// <summary>
    /// Makes <paramref name="backupPath"/> the settings file. The file it
    /// replaces is kept as the save before the latest, so a restore can itself
    /// be undone. The license stays the one held now, whatever the copy says
    /// (<see cref="AppSettings.CarryLicenseFrom"/>). After this the settings in
    /// memory are stale: saving is switched off and the caller restarts the app.
    /// </summary>
    public bool TryRestore(string backupPath, out string? error)
    {
        lock (_gate)
        {
            error = null;
            if (!TryRead(backupPath, out var restored, out _, out _, out var reason))
            {
                error = reason;
                return false;
            }

            try
            {
                var temp = SettingsPath + ".tmp";
                if (File.Exists(SettingsPath) && TryRead(SettingsPath, out var current, out _, out _, out _))
                    restored!.CarryLicenseFrom(current!);
                WriteEnvelope(temp, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(restored, JsonOpts)));
                var restoringLastSave = string.Equals(
                    Path.GetFullPath(backupPath), Path.GetFullPath(LastSavePath), StringComparison.OrdinalIgnoreCase);

                if (!File.Exists(SettingsPath)) File.Move(temp, SettingsPath);
                // Restoring the .bak itself: swap, so the file being replaced
                // takes its place rather than overwriting the copy mid-read.
                else File.Replace(temp, SettingsPath, _diskFileKnownGood && !restoringLastSave ? LastSavePath : null);

                _frozenUntilRestart = true;
                _lastWrittenPlain = null;
                Log.Info($"settings restored from {Path.GetFileName(backupPath)} at the customer's request");
                return true;
            }
            catch (Exception ex)
            {
                error = $"{ex.GetType().Name}: {ex.Message}";
                Log.Warn($"restore failed: {error}");
                return false;
            }
        }
    }

    /// <summary>
    /// Serializes and writes <paramref name="settings"/>.
    ///
    /// Callers own the threading contract, not this method: <c>settings</c> is
    /// the live, mutable object the rest of the app reads and writes, so it
    /// must already belong exclusively to whichever thread calls Save — the UI
    /// thread for every in-app change, and (via <see cref="LicenseService"/>'s
    /// dispatcher marshalling) for background licence verdicts too. Given
    /// that, Save still takes its own copy with <see cref="AppSettings.Clone"/>
    /// before doing anything slow, so the DPAPI encrypt and the file write —
    /// the part of this call that can't finish in a microsecond — never hold a
    /// reference to the object anything else might still be mutating (#202).
    /// </summary>
    public void Save(AppSettings settings)
    {
        var snapshot = settings.Clone();
        var plain = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(snapshot, JsonOpts));

        lock (_gate)
        {
            // A restore has put an earlier copy on disk; what is in memory is
            // the state it replaced.
            if (_frozenUntilRestart) return;

            // Coalesce: a save that would write exactly what's already on
            // disk (a background refresh confirming the same status, a tick
            // that touched nothing) is skipped. There's nothing to lose on a
            // crash when nothing changed, and it saves an encrypt + a write.
            if (_lastWrittenPlain is not null && plain.AsSpan().SequenceEqual(_lastWrittenPlain))
                return;

            // Write-then-replace so a crash mid-write cannot truncate the file.
            var temp = SettingsPath + ".tmp";
            WriteEnvelope(temp, plain);

            if (File.Exists(SettingsPath))
            {
                // The file being replaced becomes the save before the latest,
                // but only if this process read or wrote it. An unreadable
                // file must never overwrite a good copy.
                File.Replace(temp, SettingsPath, _diskFileKnownGood ? LastSavePath : null);
            }
            else
            {
                File.Move(temp, SettingsPath);
            }

            _lastWrittenPlain = plain;
            _diskFileKnownGood = true;
            EnsureDailyBackup();
        }
    }

    /// <summary>
    /// Encrypts <paramref name="plain"/> into <paramref name="path"/>, flushed
    /// to the disk itself: a rename can otherwise outlive the data it points at
    /// across a power cut, leaving a file of zeros.
    /// </summary>
    private static void WriteEnvelope(string path, byte[] plain)
    {
        var envelope = new Envelope
        {
            WrittenUtc = DateTime.UtcNow.ToString("o"),
            Data = Convert.ToBase64String(ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser)),
        };
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(envelope, JsonOpts));
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        stream.Write(bytes, 0, bytes.Length);
        stream.Flush(flushToDisk: true);
    }

    /// <summary>
    /// Wipes stored settings and every copy that could bring them back. Used
    /// by the automation suite's clean-state launch and by Delete everything.
    /// </summary>
    public void Reset()
    {
        lock (_gate)
        {
            DeleteQuietly(SettingsPath);
            DeleteQuietly(SettingsPath + ".tmp");
            DeleteQuietly(LastSavePath);
            try
            {
                if (Directory.Exists(BackupDirectory)) Directory.Delete(BackupDirectory, recursive: true);
            }
            catch (Exception ex)
            {
                Log.Warn($"could not remove the backup folder: {ex.Message}");
            }

            // Otherwise the next Save() could see a match against the file
            // that was just deleted and wrongly coalesce itself away.
            _lastWrittenPlain = null;
            _diskFileKnownGood = false;
            _backupCheckedFor = default;
        }
    }

    /// <summary>
    /// <see cref="Reset"/>, plus the unreadable files earlier loads moved
    /// aside. Those hold sprints, journal lines and the license key, so
    /// "Delete everything" has to take them too. False when anything is still
    /// there (another program holds it open), so nobody is told it is gone.
    /// Once it is gone, saving is off until the restart: a timer's save would
    /// write it all back.
    /// </summary>
    public bool PurgeEverything()
    {
        lock (_gate)
        {
            Reset();
            foreach (var path in UnreadableFiles()) DeleteQuietly(path);

            var gone = !File.Exists(SettingsPath) && !File.Exists(SettingsPath + ".tmp")
                && !File.Exists(LastSavePath) && !Directory.Exists(BackupDirectory)
                && UnreadableFiles().Count == 0;
            if (gone) _frozenUntilRestart = true;
            return gone;
        }
    }

    private List<string> UnreadableFiles()
    {
        try
        {
            return Directory.GetFiles(SettingsDirectory, Path.GetFileName(SettingsPath) + ".corrupt-*")
                .OrderByDescending(Path.GetFileName, StringComparer.Ordinal)
                .ToList();
        }
        catch
        {
            return new List<string>();
        }
    }

    private static void DeleteQuietly(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex)
        {
            Log.Warn($"could not delete {Path.GetFileName(path)}: {ex.Message}");
        }
    }

    /// <summary>
    /// Moves the unreadable settings file aside and returns where it went, or
    /// null if it could be neither moved nor copied. Only the newest
    /// <see cref="UnreadableFilesKept"/> are kept.
    /// </summary>
    private string? Quarantine()
    {
        string? kept = null;
        try
        {
            if (!File.Exists(SettingsPath)) return null;
            var dest = SettingsPath + $".corrupt-{DateTime.UtcNow:yyyyMMddHHmmss}";
            try
            {
                File.Move(SettingsPath, dest, overwrite: true);
            }
            catch
            {
                // Something holds the file open. A copy still keeps the
                // evidence; the next save then replaces the original without
                // touching the save before the latest.
                File.Copy(SettingsPath, dest, overwrite: true);
            }
            kept = dest;

            foreach (var old in UnreadableFiles().Skip(UnreadableFilesKept)) DeleteQuietly(old);
        }
        catch (Exception ex)
        {
            Log.Warn($"could not keep the unreadable settings file: {ex.Message}");
        }
        return kept;
    }
}
