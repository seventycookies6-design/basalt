using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace FlowShield.Models;

/// <summary>
/// One entry on the blocklist.
///
/// Implements INotifyPropertyChanged because the counts change while the list
/// is on screen — without it the "blocked N ×" label renders once and then lies
/// for the rest of the session.
/// </summary>
public class BlockedApp : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    private void Raise([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public string Name { get; set; } = "";

    /// <summary>Process name without extension, e.g. "slack". Matched case-insensitively.</summary>
    public string ProcessName { get; set; } = "";

    /// <summary>
    /// The app's other processes, e.g. steamwebhelper for Steam (F8). Without
    /// them, blocking Steam left its helper running. Empty in older settings files.
    /// </summary>
    public List<string> ExtraProcessNames { get; set; } = new();

    /// <summary>Where the icon came from, if known. Display only.</summary>
    public string? IconPath { get; set; }

    private List<string> _folders = new();

    /// <summary>
    /// Folders this entry blocks by (overhaul item 25): any program whose
    /// executable is inside one is this entry's, whatever its exe is called.
    /// A game's install folder, or a launcher's games folders. Empty for an
    /// ordinary app and absent from older settings files; never null.
    /// On such an entry <see cref="ProcessName"/> is its key ("steam:730"),
    /// which no process can be called, and it blocks no process by name.
    /// </summary>
    public List<string> Folders
    {
        get => _folders;
        set => _folders = value ?? new List<string>();
    }

    /// <summary>
    /// "steam" or "epic" when this entry is a launcher's whole library, so
    /// its folders can follow the library as games and drives are added.
    /// </summary>
    public string? Library { get; set; }

    [JsonIgnore]
    public bool IsFolderEntry => Folders.Any(f => !string.IsNullOrWhiteSpace(f));

    /// <summary>Every process name this entry blocks. None for an entry that blocks by folder.</summary>
    [JsonIgnore]
    public IEnumerable<string> AllProcessNames =>
        IsFolderEntry
            ? Enumerable.Empty<string>()
            : new[] { ProcessName }.Concat(ExtraProcessNames)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Select(n => n.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase);

    [JsonIgnore]
    public string ProcessSummary => IsFolderEntry
        ? "any program in " + Folders.First(f => !string.IsNullOrWhiteSpace(f))
          + (Folders.Count > 1 ? $" and {Folders.Count - 1} more folder{(Folders.Count == 2 ? "" : "s")}" : "")
        : string.Join(", ", AllProcessNames.Select(n => n + ".exe"));

    /// <summary>The suggestion catalog's category ("Chat", "Music" …) for
    /// this row's process, if it's a known app; null for a custom entry
    /// (UI-SPEC.md A3 category tag chip, graft from the raycast sketch).</summary>
    [JsonIgnore]
    public string? Category => IsFolderEntry ? GameLibraries.PickerGroup : AppPicker.CategoryFor(ProcessName);

    [JsonIgnore]
    public bool HasCategory => !string.IsNullOrEmpty(Category);

    private bool _isEnabled = true;
    public bool IsEnabled
    {
        get => _isEnabled;
        set { if (_isEnabled != value) { _isEnabled = value; Raise(); } }
    }

    private int _blockCount;
    /// <summary>Times this app was closed by the shield. Feeds the Today view.</summary>
    public int BlockCount
    {
        get => _blockCount;
        set { if (_blockCount != value) { _blockCount = value; Raise(); } }
    }

    public DateTime AddedUtc { get; set; } = DateTime.UtcNow;

    [JsonIgnore]
    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? ProcessName : Name;

    /// <summary>
    /// A separate entry with the same target, used when a blocklist profile is
    /// duplicated (F9). The counts start again: they describe what happened on
    /// the profile they were counted on.
    /// </summary>
    public BlockedApp Copy() => new()
    {
        Name = Name,
        ProcessName = ProcessName,
        ExtraProcessNames = new List<string>(ExtraProcessNames),
        Folders = new List<string>(Folders),
        Library = Library,
        IconPath = IconPath,
        IsEnabled = IsEnabled,
        AddedUtc = AddedUtc,
    };
}
