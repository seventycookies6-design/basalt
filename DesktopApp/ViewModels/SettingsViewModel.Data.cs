using System.Collections.ObjectModel;
using System.Linq;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using FlowShield.Infrastructure;
using FlowShield.Models;
using FlowShield.Services;

namespace FlowShield.ViewModels;


public partial class SettingsViewModel
{
    // ---------------------------------------------------- journal export (F17)

    private DateTime _exportFrom = DateTime.Now.Date.AddDays(-29);
    public DateTime ExportFrom
    {
        get => _exportFrom;
        set { if (Set(ref _exportFrom, value)) RaiseExportState(); }
    }

    private DateTime _exportTo = DateTime.Now.Date;
    public DateTime ExportTo
    {
        get => _exportTo;
        set { if (Set(ref _exportTo, value)) RaiseExportState(); }
    }

    private ExportFormat _exportFormat = ExportFormat.Csv;

    public bool ExportAsCsv
    {
        get => _exportFormat == ExportFormat.Csv;
        set { if (value) SetExportFormat(ExportFormat.Csv); }
    }

    public bool ExportAsMarkdown
    {
        get => _exportFormat == ExportFormat.Markdown;
        set { if (value) SetExportFormat(ExportFormat.Markdown); }
    }

    private void SetExportFormat(ExportFormat format)
    {
        if (_exportFormat == format) return;
        _exportFormat = format;
        RaiseExportState();
    }

    private string _exportStatusText = "";
    public string ExportStatusText
    {
        get => _exportStatusText;
        private set { Set(ref _exportStatusText, value); Raise(nameof(ExportStatusVisible)); }
    }

    public bool ExportStatusVisible => !string.IsNullOrEmpty(ExportStatusText);

    /// <summary>How many sessions the chosen range covers, before saving anything.</summary>
    public string ExportRangeText
    {
        get
        {
            var count = JournalExport.InRange(_main.Settings.Sessions, ExportFrom, ExportTo).Count;
            return count == 1 ? "1 sprint in this range" : $"{count} sprints in this range";
        }
    }

    public RelayCommand ExportJournalCommand { get; private set; } = null!;

    private void ExportJournal()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = JournalExport.SuggestedFileName(ExportFrom, ExportTo, _exportFormat),
            Filter = _exportFormat == ExportFormat.Csv
                ? "CSV (spreadsheet)|*.csv"
                : "Markdown|*.md",
            AddExtension = true,
            OverwritePrompt = true,
        };

        // No default directory is set: the file goes where the customer says,
        // and nowhere else.
        if (dialog.ShowDialog() != true)
        {
            ExportStatusText = "";
            return;
        }

        try
        {
            var written = JournalExportService.Write(
                dialog.FileName, _main.Settings.Sessions, ExportFrom, ExportTo, _exportFormat);

            // An empty range still writes the file, with its header and nothing
            // under it — saying "nothing to export" after a save dialog would
            // leave someone wondering whether it failed.
            ExportStatusText = written == 0
                ? "Saved. No sprints in that range, so the file has headings only."
                : $"Saved {written} sprint{(written == 1 ? "" : "s")}.";
            _main.Toast("Journal exported.");
        }
        catch (Exception ex)
        {
            Log.Info($"journal export failed: {ex.Message}");
            ExportStatusText = "Could not save that file. Try another folder.";
        }
    }

    private void RaiseExportState()
    {
        Raise(nameof(ExportAsCsv));
        Raise(nameof(ExportAsMarkdown));
        Raise(nameof(ExportRangeText));
        ExportStatusText = "";
    }

    /// <summary>
    /// Re-counts the sprints in the chosen range. Called when the Settings page
    /// is opened, because sprints are finished on another page entirely.
    /// </summary>
    public void RefreshExportState() => Raise(nameof(ExportRangeText));


    // --------------------------------------------------------- your data (F23)

    /// <summary>Where settings.json lives, shown so "Your data" says exactly
    /// where the DPAPI-encrypted file is, not just that one exists.</summary>
    public string DataFilePath => _main.SettingsService.SettingsPath;

    public RelayCommand ExportDataCommand { get; private set; } = null!;
    public AsyncRelayCommand DeleteEverythingCommand { get; private set; } = null!;

    private string _dataStatusText = "";
    public string DataStatusText
    {
        get => _dataStatusText;
        private set { Set(ref _dataStatusText, value); Raise(nameof(DataStatusVisible)); }
    }

    public bool DataStatusVisible => !string.IsNullOrEmpty(DataStatusText);

    private void ExportData()
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = $"basalt-data-{DateTime.Now:yyyy-MM-dd}.json",
            Filter = "JSON|*.json",
            AddExtension = true,
            OverwritePrompt = true,
        };

        // No default directory: the file goes where the customer says, same
        // rule as the journal export.
        if (dialog.ShowDialog() != true)
        {
            DataStatusText = "";
            return;
        }

        try
        {
            DataPrivacyService.Export(dialog.FileName, _main.Settings);
            DataStatusText = "Saved. Your license key was left out.";
            _main.Toast("Data exported.");
        }
        catch (Exception ex)
        {
            Log.Info($"data export failed: {ex.Message}");
            DataStatusText = "Could not save that file. Try another folder.";
        }
    }

    // ---- backups (overhaul item 4) ----

    /// <summary>One restorable copy, as a row under Settings → Your data.</summary>
    public sealed record BackupRow(string Label, SettingsBackup Backup)
    {
        public string AutomationId => "RestoreBackup_" + System.IO.Path.GetFileNameWithoutExtension(Backup.Path);
    }

    private IReadOnlyList<BackupRow> _backups = Array.Empty<BackupRow>();
    public IReadOnlyList<BackupRow> Backups
    {
        get => _backups;
        private set
        {
            _backups = value;
            Raise();
            Raise(nameof(HasBackups));
            Raise(nameof(NoBackups));
        }
    }

    public bool HasBackups => _backups.Count > 0;
    public bool NoBackups => _backups.Count == 0;

    private bool _backupsOpen;
    /// <summary>Open state of the "Restore a backup" disclosure; the list is read from disk when it opens.</summary>
    public bool BackupsOpen
    {
        get => _backupsOpen;
        set
        {
            if (!Set(ref _backupsOpen, value)) return;
            if (value) RefreshBackups();
        }
    }

    public RelayCommand RestoreBackupCommand { get; private set; } = null!;

    private void RefreshBackups()
    {
        var now = DateTime.Now;
        Backups = _main.SettingsService.ListBackups()
            .Select(b => new BackupRow(SettingsRecoveryCopy.BackupLabel(b, now), b))
            .ToList();
    }

    private void RestoreBackup(object? parameter)
    {
        if (parameter is not BackupRow row) return;

        // Same rule as Delete everything and RestartForUpdate: a restart would
        // drop a shield the customer raised, a Sealed one included.
        if (_main.IsSprintRunning)
        {
            DataStatusText = "Finish your sprint first. Restoring a backup restarts Basalt, which would end it.";
            return;
        }

        var question = SettingsRecoveryCopy.RestoreQuestion(row.Backup, DateTime.Now);
        if (!Views.ConfirmDeleteDialog.Ask(question, "Restore this copy")) return;

        // What is in memory goes to disk first, so the file the restore
        // replaces (kept as the save before the latest) is truly current and
        // the restore can be undone.
        _main.SaveSettings();

        if (!_main.SettingsService.TryRestore(row.Backup.Path, out var error))
        {
            Log.Warn($"restore refused: {error}");
            DataStatusText = "That copy could not be read, so nothing was changed.";
            RefreshBackups();
            return;
        }

        JumpListService.Clear();
        _main.RestartAfterRestore();
    }

    private async Task DeleteEverythingAsync()
    {
        // The command's CanExecute already covers this; refused again here so
        // a covered or otherwise-invoked control can't relaunch the app out
        // from under a running (possibly Sealed) sprint. Same rule as
        // RestartForUpdate above.
        if (_main.IsSprintRunning)
        {
            DataStatusText = "Finish your sprint first — deleting everything restarts the app, which would end it.";
            _main.Toast("Delete everything once your sprint has ended.");
            return;
        }

        var licensed = _main.Settings.IsPro || !string.IsNullOrWhiteSpace(_main.Settings.LicenseKey);
        if (!Views.ConfirmDeleteDialog.AskDeleteEverything(licensed)) return;

        IsBusy = true;
        DataStatusText = "Deleting…";
        DeactivateResult? seat = null;
        try
        {
            await DataPrivacyService.DeleteEverythingAsync(_license, _main.SettingsService, _main.Settings,
                result => seat = result);
        }
        catch (Exception ex)
        {
            Log.Error("delete everything failed", ex);
            DataStatusText = "Some of your data could not be deleted. Another program may be using the files. Try again in a minute.";
            IsBusy = false;
            return;
        }

        // #311: the taskbar Jump List names the templates in a file Windows
        // keeps outside settings.json, so it is emptied here, in the process
        // that deleted them: after the file is gone, before the relaunch, on
        // the UI thread WPF's JumpList needs. Here rather than in
        // DataPrivacyService, which stays free of WPF. A relaunch that fails
        // leaves it empty; one that works builds it from a fresh install.
        JumpListService.Clear();

        // The seat is freed only when the server answered. Say which happened
        // before the restart takes this page away (item 21).
        if (seat is not null) Views.ConfirmDeleteDialog.Tell(ShellCopy.SeatAfterDelete(seat.SeatReleased));

        // No IsBusy = false here: the app is restarting, so there is no more
        // UI left to unblock.
        _main.RestartToFirstRun();
    }
}
