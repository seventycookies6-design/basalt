using System.IO;
using System.Text;
using FlowShield.Models;

namespace FlowShield.Services;

/// <summary>
/// Tiny append-only file logger. The automation suite reads this to explain
/// failures that leave no trace in the UI, and support asks customers for it.
/// One file per day; files older than <see cref="LogFiles.KeepDays"/> days
/// are removed the first time a copy writes to the log, which is at startup.
/// </summary>
public static class Log
{
    private static readonly object Gate = new();
    private static string? _directory;
    private static bool _pruned;

    /// <summary>
    /// Today's file. Worked out on every call: the name used to be fixed at
    /// the first write, so a copy left running in the tray for a week wrote
    /// seven days into the file named for the first.
    /// </summary>
    public static string Path => System.IO.Path.Combine(Folder, LogFiles.NameFor(DateTime.Now));

    private static string Folder
    {
        get
        {
            if (_directory is not null) return _directory;
            // Roaming, alongside settings — %LOCALAPPDATA%\FlowShield is the
            // install directory and its contents are not ours to keep.
            var dir = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "FlowShield", "logs");
            Directory.CreateDirectory(dir);
            return _directory = dir;
        }
    }

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message) => Write("ERROR", message);

    /// <summary>With the stack trace and inner exceptions, so the line can be traced to code.</summary>
    public static void Error(string message, Exception ex) =>
        Write("ERROR", $"{message} :: {LogFiles.Describe(ex)}");

    private static void Write(string level, string message)
    {
        var now = DateTime.Now;
        var line = $"{now:yyyy-MM-dd HH:mm:ss.fff} [{level,-5}] {message}{Environment.NewLine}";
        try
        {
            lock (Gate)
            {
                var folder = Folder;
                if (!_pruned)
                {
                    _pruned = true;
                    Prune(folder, now);
                }
                File.AppendAllText(System.IO.Path.Combine(folder, LogFiles.NameFor(now)), line, Encoding.UTF8);
            }
        }
        catch
        {
            // Logging must never take the app down.
        }
        System.Diagnostics.Debug.Write(line);
    }

    /// <summary>
    /// Deletes our own dated files past the keep period. Only names
    /// <see cref="LogFiles"/> recognises; a file in use, or one that cannot be
    /// deleted, is skipped and tried again at the next start.
    /// </summary>
    private static void Prune(string folder, DateTime now)
    {
        try
        {
            var names = Directory.EnumerateFiles(folder, "flowshield-*.log")
                                 .Select(System.IO.Path.GetFileName)
                                 .OfType<string>();
            foreach (var name in LogFiles.Expired(names, now))
            {
                try { File.Delete(System.IO.Path.Combine(folder, name)); }
                catch { /* held open or read-only: leave it for next time */ }
            }
        }
        catch
        {
            // An unreadable folder must not stop the line being written.
        }
    }
}
