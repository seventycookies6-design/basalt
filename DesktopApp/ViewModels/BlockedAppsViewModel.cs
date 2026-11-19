using System.Collections.ObjectModel;
using System.Diagnostics;
using FlowShield.Infrastructure;
using FlowShield.Models;
using FlowShield.Services;

namespace FlowShield.ViewModels;

public class BlockedAppsViewModel : ViewModelBase
{
    private readonly MainViewModel _main;

    public BlockedAppsViewModel(MainViewModel main)
    {
        _main = main;

        // Every profile's list gets the F8 top-up, not just the active one: a
        // profile you switch to must not leak through steamwebhelper either.
        var upgraded = false;
        foreach (var profile in main.Settings.Profiles)
            if (UpgradeToFullSuggestions(profile.Apps)) upgraded = true;
        if (upgraded) main.SettingsService.Save(main.Settings);

        Apps = new ObservableCollection<BlockedApp>(EditedApps);
        Sites = new ObservableCollection<string>(EditedProfile.Sites);

        AddCommand = new RelayCommand(AddApp, CanAdd);
        RemoveCommand = new RelayCommand(p => RemoveApp(p as BlockedApp), p => p is BlockedApp && !IsSealed);
        RefreshRunningCommand = new RelayCommand(RefreshPicker);
        PickCommand = new RelayCommand(p => Pick(p as PickerEntry),
            p => p is PickerEntry { IsAdded: false } && IsEditable && !_main.IsLocked);
        ToggleAppCommand = new RelayCommand(p => ToggleApp(p as BlockedApp),
            p => p is BlockedApp && CanEditApps);
        AddSiteCommand = new RelayCommand(AddSite, () => IsEditable && !_main.IsLocked && !string.IsNullOrWhiteSpace(NewSiteText));
        RemoveSiteCommand = new RelayCommand(p => RemoveSite(p as string), p => p is string && !IsSealed);

        SelectProfileCommand = new RelayCommand(p => SelectProfile(p as BlocklistProfile),
            p => p is BlocklistProfile && CanSwitchProfile);
        NewProfileCommand = new RelayCommand(p => NewProfile(p as string), p => CanEditProfiles);
        RenameProfileCommand = new RelayCommand(RenameEditedProfile, () => CanEditProfiles && CanRename);
        DuplicateProfileCommand = new RelayCommand(DuplicateEditedProfile, () => CanEditProfiles);
        DeleteProfileCommand = new RelayCommand(AskToDeleteProfile, () => CanDeleteProfile);
        ConfirmDeleteProfileCommand = new RelayCommand(DeleteEditedProfile, () => CanDeleteProfile);
        CancelDeleteProfileCommand = new RelayCommand(() => DeleteProfileConfirmVisible = false);

        // Plans (#433): each blocklist is a row, and Edit opens it in place.
        EditProfileCommand = new RelayCommand(p => EditProfile(p as BlocklistRow, EditorFocus.None),
            p => p is BlocklistRow row && (row.IsActive || CanEditProfiles));
        AddAppToProfileCommand = new RelayCommand(p => EditProfile(p as BlocklistRow, EditorFocus.FindAnApp),
            p => p is BlocklistRow row && (row.IsActive || CanEditProfiles));
        DoneEditingCommand = new RelayCommand(DoneEditing);
        UseEditedProfileCommand = new RelayCommand(() => SelectProfile(EditedProfile),
            () => CanSwitchProfile && !EditedIsInUse);

        RefreshProfiles();

        _allEntries = new(); // filled once RefreshPicker has looked at what's installed
        ApplyFilter();
        RefreshPicker();
        RefreshStatus();
    }

    public ObservableCollection<BlockedApp> Apps { get; }

    public RelayCommand AddCommand { get; }
    public RelayCommand RemoveCommand { get; }
    public RelayCommand RefreshRunningCommand { get; }
    public RelayCommand PickCommand { get; }
    public RelayCommand ToggleAppCommand { get; }
    public RelayCommand AddSiteCommand { get; }
    public RelayCommand RemoveSiteCommand { get; }

    // ------------------------------------------------- blocklist profiles (F9)

    public RelayCommand SelectProfileCommand { get; }
    public RelayCommand NewProfileCommand { get; }
    public RelayCommand RenameProfileCommand { get; }
    public RelayCommand DuplicateProfileCommand { get; }
    public RelayCommand DeleteProfileCommand { get; }
    public RelayCommand ConfirmDeleteProfileCommand { get; }
    public RelayCommand CancelDeleteProfileCommand { get; }

    // ------------------------------------------------ Plans' Blocklists (#433)

    /// <summary>Edit on a blocklist's row: opens it in place.</summary>
    public RelayCommand EditProfileCommand { get; }

    /// <summary>Add an app on a blocklist's row: opens it with the cursor in Find an app.</summary>
    public RelayCommand AddAppToProfileCommand { get; }

    /// <summary>Done, at the foot of the open blocklist.</summary>
    public RelayCommand DoneEditingCommand { get; }

    /// <summary>
    /// Use for sprints, in the open blocklist: with the rows' radio, the only
    /// two ways the blocklist sprints use changes (overhaul item 16).
    /// </summary>
    public RelayCommand UseEditedProfileCommand { get; }

    /// <summary>One row per blocklist on Plans, in stored order, rebuilt whenever a list changes.</summary>
    public ObservableCollection<BlocklistRow> ProfileRows { get; } = new();

    /// <summary>With one blocklist there is nothing to choose, so the rows draw no radio.</summary>
    public bool HasSeveralProfiles => Profiles.Count > 1;

    private bool _isEditing;

    /// <summary>
    /// Whether a blocklist is open for editing: <see cref="EditedProfile"/>,
    /// which need not be the one sprints use. Opening a blocklist to tidy it
    /// never changes which one a sprint enforces (overhaul item 16).
    /// </summary>
    public bool IsEditing
    {
        get => _isEditing;
        private set
        {
            if (!Set(ref _isEditing, value)) return;
            RebuildRows();
        }
    }

    /// <summary>Which field the view should put the cursor in when a blocklist opens.</summary>
    public enum EditorFocus { None, Name, FindAnApp }

    /// <summary>Raised after a blocklist opens, so the view can scroll to it and place the cursor.</summary>
    public event EventHandler<EditorFocus>? EditorOpened;

    private void EditProfile(BlocklistRow? row, EditorFocus focus)
    {
        if (row is null) return;
        // Another blocklist cannot be opened while this one is sealed or the
        // trial is over: nothing on it could be changed. Refused here as well
        // as by the disabled button, which automation can still invoke (#134).
        if (!row.IsActive && !GuardProfileEdit()) return;
        OpenForEditing(row.Profile, focus);
    }

    /// <summary>
    /// Done closes the editor, and the page goes back to showing the blocklist
    /// sprints use: what the first run and Today add to.
    /// </summary>
    private void DoneEditing()
    {
        DeleteProfileConfirmVisible = false;
        _editedProfile = null;
        _isEditing = false;
        ProfileNameText = "";
        Raise(nameof(IsEditing));
        ReloadEditedProfile();
    }

    /// <summary>
    /// Closes the editor and shows the blocklist sprints use. The welcome
    /// calls this before it reads or adds anything: the apps picked there are
    /// for the sprint it starts, not for whichever blocklist was left open.
    /// </summary>
    public void ShowBlocklistInUse() => DoneEditing();

    /// <summary>
    /// Opens a blocklist in the editor. It changes what the page edits and
    /// nothing else: the blocklist sprints use stays as it was.
    /// </summary>
    private void OpenForEditing(BlocklistProfile profile, EditorFocus focus)
    {
        // One inline editor at a time on Plans (overhaul item 29): the sleep,
        // schedule and template editors close as their Cancel closes them.
        _main.Schedule?.CloseEditorsForBlocklist();
        _editedProfile = profile;
        DeleteProfileConfirmVisible = false;
        // The name field shows the open blocklist's own name (overhaul item
        // 29): it used to open empty, so nothing on the page said which
        // blocklist was being changed.
        ProfileNameText = profile.Name;
        _isEditing = true;
        Raise(nameof(IsEditing));
        ReloadEditedProfile();
        EditorOpened?.Invoke(this, focus);
    }

    private readonly Dictionary<string, System.Windows.Media.ImageSource> _iconsByProcess =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// An app's icon, taken from its exe as the picker takes it (F8): the path
    /// saved when it was picked, or else the exe the picker found for one of
    /// its processes on this PC. Null draws the app's initial instead.
    /// </summary>
    public System.Windows.Media.ImageSource? IconFor(BlockedApp app)
    {
        if (AppIcons.ForPath(app.IconPath) is { } saved) return saved;
        foreach (var process in app.AllProcessNames)
            if (_iconsByProcess.TryGetValue(process, out var found)) return found;
        return null;
    }

    private void RebuildRows()
    {
        var active = ActiveProfile;
        var edited = EditedProfile;
        var profiles = _main.Settings.Profiles;

        // The same blocklists in the same state: update each row in place.
        // Replacing them would rebuild the open editor on every keystroke in
        // Add by name (its setter refreshes the status), taking the cursor
        // out of the field, and lose the picker's scroll after each pick.
        if (ProfileRows.Count == profiles.Count
            && ProfileRows.Select((row, i) => ReferenceEquals(row.Profile, profiles[i])
                                             && row.IsActive == ReferenceEquals(profiles[i], active)
                                             && row.IsEditing == (ReferenceEquals(profiles[i], edited) && IsEditing)
                                             && row.Name == profiles[i].Name).All(same => same))
        {
            foreach (var row in ProfileRows)
                row.Update(row.Profile.Apps.Select(a => new AppChip(a.DisplayName, IconFor(a))).ToList());
            Raise(nameof(HasSeveralProfiles));
            return;
        }

        ProfileRows.Clear();
        foreach (var profile in _main.Settings.Profiles)
        {
            var isActive = ReferenceEquals(profile, active);
            ProfileRows.Add(new BlocklistRow(profile, isActive, ReferenceEquals(profile, edited) && IsEditing,
                profile.Apps.Select(a => new AppChip(a.DisplayName, IconFor(a))).ToList()));
        }
        Raise(nameof(HasSeveralProfiles));
    }

    /// <summary>The switcher's chips, in stored order.</summary>
    public ObservableCollection<BlocklistProfile> Profiles { get; } = new();

    /// <summary>The blocklist sprints use, and the only one enforced.</summary>
    public BlocklistProfile ActiveProfile => _main.Settings.ActiveProfile;

    private BlocklistProfile? _editedProfile;

    /// <summary>
    /// The blocklist this page's editor shows and changes. Kept apart from
    /// <see cref="ActiveProfile"/> (overhaul item 16): pressing Edit on
    /// "Weekend" used to make it the list sprints use, without a word. Until
    /// one is opened, or once the opened one is deleted, it is the one in use.
    /// </summary>
    public BlocklistProfile EditedProfile =>
        BlocklistProfile.EditedOf(_main.Settings.Profiles, _editedProfile, ActiveProfile);

    /// <summary>The edited blocklist's list: where an add or a remove lands.</summary>
    private List<BlockedApp> EditedApps => EditedProfile.Apps;

    /// <summary>Whether the open blocklist is the one sprints use.</summary>
    public bool EditedIsInUse => ReferenceEquals(EditedProfile, ActiveProfile);

    /// <summary>Use for sprints is offered only on a blocklist that is not in use.</summary>
    public bool CanUseEditedProfile => !EditedIsInUse;

    /// <summary>
    /// Said in the open blocklist, so it is never a guess whether the list
    /// being changed is the one the next sprint enforces.
    /// </summary>
    public string EditedUseText => BlocklistProfile.EditedUseText(EditedIsInUse, ActiveProfile.Name);

    public string ActiveProfileName => ActiveProfile.Name;

    /// <summary>Today's one-line caption, kept here so both pages say the same thing.</summary>
    public string ProfileCaption => $"Blocking: {ActiveProfile.Name}";

    /// <summary>
    /// Whether the switcher works. Sealed locks the active profile as well as
    /// the list: swapping the list a Sealed sprint enforces would be the same
    /// escape hatch as editing it, by another route.
    /// </summary>
    public bool CanSwitchProfile => !IsSealed && !_main.IsLocked;

    /// <summary>Rename, duplicate and new: the same lock, plus the trial gate.</summary>
    public bool CanEditProfiles => !IsSealed && !_main.IsLocked;

    /// <summary>There is always at least one profile, so the last one has no Delete.</summary>
    public bool CanDeleteProfile => CanEditProfiles && Profiles.Count > 1;

    /// <summary>What New blocklist calls the empty blocklist it adds.</summary>
    public const string NewBlocklistName = "New blocklist";

    /// <summary>Names offered, never created (see <see cref="AppSettings.SuggestedProfileNames"/>).</summary>
    public IReadOnlyList<string> SuggestedProfileNames => AppSettings.SuggestedProfileNames;

    private string _profileNameText = "";

    /// <summary>
    /// The open blocklist's name, as typed. It starts as the name the
    /// blocklist has, and Rename (or Enter) applies an edit to it.
    /// </summary>
    public string ProfileNameText
    {
        get => _profileNameText;
        set
        {
            if (!Set(ref _profileNameText, value)) return;
            System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>Rename waits for a name that is not the one the blocklist already has.</summary>
    public bool CanRename => PlanEditors.CanRename(ProfileNameText, EditedProfile.Name);

    private bool _deleteProfileConfirmVisible;

    /// <summary>Deleting a profile takes its list with it, so it asks first.</summary>
    public bool DeleteProfileConfirmVisible
    {
        get => _deleteProfileConfirmVisible;
        private set
        {
            if (!Set(ref _deleteProfileConfirmVisible, value)) return;
            Raise(nameof(DeleteProfileConfirmText));
        }
    }

    public string DeleteProfileConfirmText =>
        $"Delete \"{EditedProfile.Name}\" and the {EditedProfile.Apps.Count} app"
        + $"{(EditedProfile.Apps.Count == 1 ? "" : "s")} on it?";

    private void SelectProfile(BlocklistProfile? profile)
    {
        if (profile is null) return;

        // Refused here, not only by a disabled chip: a covered or disabled
        // control can still be invoked by automation (#134), and the Sealed
        // promise has to hold in the view model.
        if (IsSealed)
        {
            _main.Toast(SealedToast());
            RefreshProfiles();
            return;
        }
        // Same for the ended trial (#290): the lock screen covers the chip,
        // but automation can still reach it.
        if (_main.IsLocked)
        {
            _main.Toast("Your free trial has ended. Buy Basalt to switch blocklists.");
            RefreshProfiles();
            return;
        }

        var shown = EditedProfile;
        if (!_main.Settings.SetActiveProfile(profile.Id)) { RefreshProfiles(); return; }

        _main.SaveSettings();            // also republishes the new list to the blocker
        if (ReferenceEquals(shown, EditedProfile))
        {
            RefreshProfiles();           // the open blocklist stays the open one
            RefreshStatus();
        }
        else
        {
            // No blocklist is open, so the page follows the one in use, and
            // that has just changed: its apps replace the old list's. Left
            // as they were, the welcome read "already blocked" off the list
            // that had been in use, and added to the new one beside it.
            ReloadEditedProfile();
        }
        Log.Info($"blocklist profile switched to \"{profile.Name}\" ({profile.Apps.Count} apps)");
    }

    private void NewProfile(string? name)
    {
        if (!GuardProfileEdit()) return;

        // New blocklist starts an empty one (overhaul item 29). It used to
        // copy the list on screen, which is what Duplicate does, so two
        // buttons did one thing and "New" was not new. It opens for editing
        // and is not put in use: that is the row's radio or Use for sprints
        // (overhaul item 16).
        var profile = _main.Settings.AddProfile(string.IsNullOrWhiteSpace(name) ? NewBlocklistName : name);
        _main.SaveSettings();
        _main.Toast($"\"{profile.Name}\" added, with nothing on it yet. Sprints still use \"{ActiveProfile.Name}\".");
        Log.Info($"blocklist profile added: \"{profile.Name}\"");
        // It opens name first, so it can be named and filled.
        OpenForEditing(profile, EditorFocus.Name);
    }

    private void RenameEditedProfile()
    {
        if (!GuardProfileEdit()) return;
        if (string.IsNullOrWhiteSpace(ProfileNameText))
        {
            _main.Toast("Type a name for this blocklist first.");
            return;
        }

        var before = EditedProfile.Name;
        if (!_main.Settings.RenameProfile(EditedProfile.Id, ProfileNameText)) return;

        // The name it ended up with: trimmed, and numbered if another blocklist had it.
        ProfileNameText = EditedProfile.Name;
        _main.SaveSettings();
        RefreshProfiles();
        RefreshStatus();
        _main.Toast($"Renamed to \"{EditedProfile.Name}\".");
        Log.Info($"blocklist profile renamed: \"{before}\" to \"{EditedProfile.Name}\"");
    }

    private void DuplicateEditedProfile()
    {
        if (!GuardProfileEdit()) return;

        var source = EditedProfile;
        var copy = _main.Settings.DuplicateProfile(source.Id);
        if (copy is null) return;

        // The copy opens for editing; the blocklist sprints use stays put.
        _main.SaveSettings();
        _main.Toast($"\"{copy.Name}\" added, as a copy of \"{source.Name}\". Sprints still use \"{ActiveProfile.Name}\".");
        Log.Info($"blocklist profile duplicated: \"{copy.Name}\"");
        OpenForEditing(copy, EditorFocus.None);
    }

    private void AskToDeleteProfile()
    {
        if (!GuardProfileEdit()) return;
        if (Profiles.Count <= 1)
        {
            _main.Toast("This is your only blocklist, so it stays.");
            return;
        }
        Raise(nameof(DeleteProfileConfirmText));
        DeleteProfileConfirmVisible = true;
    }

    private void DeleteEditedProfile()
    {
        if (!GuardProfileEdit()) return;

        var name = EditedProfile.Name;
        var wasInUse = EditedIsInUse;
        if (!_main.Settings.RemoveProfile(EditedProfile.Id))
        {
            _main.Toast("This is your only blocklist, so it stays.");
            DeleteProfileConfirmVisible = false;
            return;
        }

        DeleteProfileConfirmVisible = false;
        _editedProfile = null;
        ProfileNameText = "";
        IsEditing = false;               // what was open is gone (#433)
        _main.SaveSettings();
        ReloadEditedProfile();
        // Deleting the list in use has to put another in use; say which.
        _main.Toast(wasInUse
            ? $"\"{name}\" deleted. Sprints now use \"{ActiveProfile.Name}\"."
            : $"\"{name}\" deleted.");
        Log.Info($"blocklist profile deleted: \"{name}\"");
    }

    private bool GuardProfileEdit()
    {
        if (IsSealed)
        {
            _main.Toast(SealedToast());
            return false;
        }
        if (_main.IsLocked)
        {
            _main.Toast("Your free trial has ended. Buy Basalt to edit the blocklist.");
            return false;
        }
        return true;
    }

    /// <summary>
    /// Refreshes the page after the blocklist in use changed from outside it:
    /// a resumed sprint restores its own profile (F3 + F9). The open blocklist
    /// stays the open one.
    /// </summary>
    public void ReloadActiveProfile() => ReloadEditedProfile();

    /// <summary>Rebuilds the visible list from the edited blocklist and refreshes the page.</summary>
    private void ReloadEditedProfile()
    {
        Apps.Clear();
        foreach (var app in EditedApps) Apps.Add(app);
        Sites.Clear();
        foreach (var site in EditedProfile.Sites) Sites.Add(site);
        RefreshProfiles();
        RefreshStatus();
        ApplyFilter();
    }

    /// <summary>Re-syncs the switcher chips, their checked state and the captions.</summary>
    public void RefreshProfiles()
    {
        var active = ActiveProfile;

        Profiles.Clear();
        foreach (var profile in _main.Settings.Profiles)
        {
            profile.IsActive = ReferenceEquals(profile, active);
            Profiles.Add(profile);
        }

        Raise(nameof(ActiveProfile));
        Raise(nameof(ActiveProfileName));
        Raise(nameof(EditedProfile));
        Raise(nameof(EditedIsInUse));
        Raise(nameof(CanUseEditedProfile));
        Raise(nameof(EditedUseText));
        Raise(nameof(ProfileCaption));
        Raise(nameof(CanSwitchProfile));
        Raise(nameof(CanEditProfiles));
        Raise(nameof(CanDeleteProfile));
        Raise(nameof(DeleteProfileConfirmText));
        RebuildRows();
        _main.Today.RefreshProfileCaption();
    }

    // ----------------------------------------------------------- picker (F8)

    private List<PickerEntry> _allEntries;

    /// <summary>What the picker shows for the current search.</summary>
    public ObservableCollection<PickerEntry> PickerResults { get; } = new();

    private string _pickerQuery = "";
    public string PickerQuery
    {
        get => _pickerQuery;
        set { if (Set(ref _pickerQuery, value)) ApplyFilter(); }
    }

    private string _pickerNotice = "";
    /// <summary>Explains an empty or protected search.</summary>
    public string PickerNotice
    {
        get => _pickerNotice;
        private set { if (Set(ref _pickerNotice, value)) Raise(nameof(HasPickerNotice)); }
    }

    public bool HasPickerNotice => PickerNotice.Length > 0;

    private static bool IsProtected(string processName) =>
        AppBlockerService.CriticalProcesses.Contains(NormalizeProcessName(processName));

    /// <summary>False until the first look at this PC's apps has come back; the picker is empty until then.</summary>
    private bool _firstScanFinished;

    private void RefreshPicker()
    {
        var suggestions = AppPicker.Suggestions(IsProtected);
        Task.Run(() =>
        {
            var discovered = AppCatalog.Discover();
            var merged = AppPicker.Merge(suggestions, discovered, IsProtected);

            // Games the launchers have installed, blocked by folder so the exe
            // a launcher starts them under does not matter (overhaul item 25).
            var games = GameLibraryService.Discover();
            merged.AddRange(GameLibraries.PickerEntries(games));
            var icons = merged.Select(e => (Entry: e, Icon: AppCatalog.IconFor(e.ExePath))).ToList();
            Log.Info($"app picker: {discovered.Count} found on this PC, {merged.Count} listed, "
                     + $"{icons.Count(i => i.Icon is not null)} with icons");
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                foreach (var (entry, icon) in icons)
                {
                    entry.Icon = icon;
                    if (icon is null) continue;
                    foreach (var process in entry.Processes) _iconsByProcess.TryAdd(process, icon);
                }
                _allEntries = merged;
                _firstScanFinished = true;
                FollowGameLibraries(games);
                ApplyFilter();
                RebuildRows();
            });
        });
    }

    private void ApplyFilter()
    {
        var results = AppPicker.Filter(_allEntries, PickerQuery);
        PickerResults.Clear();
        foreach (var entry in results)
        {
            entry.IsAdded = IsOnList(entry);
            PickerResults.Add(entry);
        }

        // The true reason for a name Basalt never closes, and "still looking"
        // rather than "not found" while the first scan runs (overhaul item 19).
        var query = NormalizeProcessName(PickerQuery ?? "");
        PickerNotice = AppPicker.SearchNotice(query.Length == 0 ? "" : PickerQuery, results.Count,
            _firstScanFinished, AppPicker.KindOfProtected(query, IsProtected));
    }

    private bool IsOnList(PickerEntry entry) =>
        entry.IsFolderEntry
            ? Apps.Any(a => IsFolderEntryFor(a, entry.Key))
            : entry.Processes.All(p => Apps.Any(a => a.AllProcessNames.Contains(p, StringComparer.OrdinalIgnoreCase)));

    /// <summary>A folder entry is known on a blocklist by its key ("steam:730"), kept as its process name.</summary>
    private static bool IsFolderEntryFor(BlockedApp app, string key) =>
        app.IsFolderEntry && string.Equals(app.ProcessName, key, StringComparison.OrdinalIgnoreCase);

    /// <summary>Adds a picker entry the way it blocks: by folder for a game, by process name otherwise.</summary>
    private bool AddPicked(PickerEntry entry) =>
        entry.IsFolderEntry ? AddFolderEntry(entry) : AddProcesses(entry.Name, entry.Processes, entry.ExePath);

    /// <summary>
    /// Adds a game or a whole game library, blocked by install folder
    /// (overhaul item 25). Returns false if nothing changed.
    /// </summary>
    private bool AddFolderEntry(PickerEntry entry)
    {
        if (entry.Key.Length == 0) return false;

        var folders = UsableFolders(entry.Folders);
        if (folders.Count == 0)
        {
            _main.Toast($"Basalt cannot block {entry.Name} by its folder, because that folder holds more than games.");
            return false;
        }

        if (Apps.Any(a => IsFolderEntryFor(a, entry.Key)))
        {
            _main.Toast($"{entry.Name} is already on the list.");
            return false;
        }

        var app = new BlockedApp
        {
            Name = entry.Name,
            ProcessName = entry.Key,
            Folders = folders,
            Library = entry.Library.Length > 0 ? entry.Library : null,
            IconPath = entry.ExePath,
            IsEnabled = true,
        };
        Apps.Add(app);
        EditedApps.Add(app);          // the open blocklist only (F9)

        _main.SaveSettings();
        RefreshStatus();
        Log.Info($"blocked by folder: {entry.Key}, {folders.Count} folder(s)");
        return true;
    }

    /// <summary>Folders that may be blocked by, as they are stored and shown: without the separator on the end.</summary>
    private static List<string> UsableFolders(IEnumerable<string> folders) =>
        FolderBlock.Usable(folders, GameLibraryService.KeepWhole, GameLibraryService.NeverInside)
            .Select(f => f.TrimEnd('\\')).ToList();

    /// <summary>
    /// Keeps "All Steam games" and "All Epic games" pointing at the library
    /// as it is now, on every blocklist: a game installed since, or a second
    /// drive added, is covered without adding the entry again. Not while a
    /// sprint runs (a running sprint's list is not changed under it), and a
    /// launcher that was not found this time leaves the entry as it was.
    /// </summary>
    private void FollowGameLibraries(GameLibraryScan scan)
    {
        if (_main.IsSprintRunning) return;

        var changed = false;
        foreach (var profile in _main.Settings.Profiles)
        {
            foreach (var app in profile.Apps)
            {
                if (string.IsNullOrEmpty(app.Library)) continue;
                var now = UsableFolders(scan.FoldersOf(app.Library));
                if (now.Count == 0 || now.SequenceEqual(app.Folders, StringComparer.OrdinalIgnoreCase)) continue;
                app.Folders = now;
                changed = true;
            }
        }
        if (!changed) return;

        _main.SaveSettings();
        Log.Info("game library entries now follow the libraries found on this PC");
    }

    /// <summary>Adds a picker entry without a toast; used by the first run.</summary>
    public bool AddEntry(PickerEntry entry)
    {
        var added = AddPicked(entry);
        ApplyFilter();
        return added;
    }

    /// <summary>Whether every process of the entry is already blocked.</summary>
    public bool IsBlocked(PickerEntry entry) => IsOnList(entry);

    private void Pick(PickerEntry? entry)
    {
        if (entry is null || !CanEdit()) return;
        var added = AddPicked(entry);
        if (added) _main.Toast($"{entry.Name} is on the blocklist.");
        ApplyFilter();
    }

    /// <summary>
    /// Adds an app with all its processes, or tops up the entry that already
    /// has one of them. Returns false if nothing changed.
    /// </summary>
    private bool AddProcesses(string name, IEnumerable<string> processes, string? iconPath)
    {
        var names = processes.Select(NormalizeProcessName)
            .Where(p => p.Length > 0 && !IsProtected(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (names.Count == 0) return false;

        var existing = Apps.FirstOrDefault(a =>
            a.AllProcessNames.Any(p => names.Contains(p, StringComparer.OrdinalIgnoreCase)));
        if (existing is not null)
        {
            var missing = names.Where(n => !existing.AllProcessNames.Contains(n, StringComparer.OrdinalIgnoreCase)).ToList();
            if (missing.Count == 0)
            {
                _main.Toast($"{existing.DisplayName} is already on the list.");
                return false;
            }
            existing.ExtraProcessNames.AddRange(missing);
            existing.IconPath ??= iconPath;
        }
        else
        {
            var app = new BlockedApp
            {
                Name = name,
                ProcessName = names[0],
                ExtraProcessNames = names.Skip(1).ToList(),
                IconPath = iconPath,
                IsEnabled = true,
            };
            Apps.Add(app);
            EditedApps.Add(app);      // the open blocklist only (F9)
        }

        _main.SaveSettings();
        RefreshStatus();
        Log.Info($"blocked app added: {string.Join(", ", names)}");
        return true;
    }

    /// <summary>
    /// Gives existing single-process entries the rest of their app's processes,
    /// so a Steam block saved before F8 stops leaking through steamwebhelper.
    /// </summary>
    public static bool UpgradeToFullSuggestions(List<BlockedApp> apps)
    {
        var changed = false;
        foreach (var app in apps)
        {
            var suggestion = AppPicker.SuggestionFor(app.ProcessName, IsProtected);
            if (suggestion is null) continue;
            foreach (var process in suggestion.Processes)
            {
                if (app.AllProcessNames.Contains(process, StringComparer.OrdinalIgnoreCase)) continue;
                app.ExtraProcessNames.Add(process);
                changed = true;
            }
        }
        return changed;
    }

    /// <summary>
    /// The refusal while a Sealed sprint runs. Names the app when the user
    /// touched one already on the list (#324); adding an app, a website or a
    /// profile switch keeps the general sentence, since there's no listed app
    /// to name.
    /// </summary>
    public static string SealedToast(string? appName = null) =>
        string.IsNullOrWhiteSpace(appName)
            ? "The blocklist is sealed until this sprint ends."
            : $"{appName} and other blocklisted apps are sealed until this sprint ends.";

    private bool CanEdit()
    {
        if (IsSealed)
        {
            _main.Toast(SealedToast());
            return false;
        }
        if (_main.IsLocked)
        {
            _main.Toast("Your free trial has ended. Buy Basalt to edit the blocklist.");
            return false;
        }
        return true;
    }

    private string _newAppName = "";
    public string NewAppName
    {
        get => _newAppName;
        set
        {
            if (!Set(ref _newAppName, value)) return;
            RefreshStatus();

            // Add's CanExecute depends on this text. CommandManager only
            // requeries off user input, so a programmatic change (the running-
            // process picker, or a UI-Automation SetValue) would otherwise
            // leave the button stuck disabled.
            System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        }
    }

    private BlockedApp? _selectedApp;
    public BlockedApp? SelectedApp { get => _selectedApp; set => Set(ref _selectedApp, value); }

    private string _statusText = "";
    public string StatusText { get => _statusText; private set => Set(ref _statusText, value); }

    private string _limitText = "";
    public string LimitText { get => _limitText; private set => Set(ref _limitText, value); }

    /// <summary>True while a Sealed sprint holds the blocklist shut.</summary>
    public bool IsSealed => _main.IsSprintRunning && _main.Blocker.ActiveShield == ShieldLevel.Sealed;

    public bool IsEditable => !IsSealed;

    /// <summary>False while a Sealed sprint holds the blocklist shut.</summary>
    public bool CanEditApps => !IsSealed;

    private bool CanAdd() => IsEditable && !_main.IsLocked && !string.IsNullOrWhiteSpace(NewAppName);

    private void AddApp()
    {
        var raw = (NewAppName ?? "").Trim();
        if (raw.Length == 0) return;

        if (!CanEdit()) return;

        // Text that cannot be a program is refused with what to do instead,
        // not stored as an entry that could never match (overhaul item 19).
        var (problem, problemMessage) = AppPicker.CheckTypedName(raw, IsKnownProgram);
        if (problem != AppPicker.TypedNameProblem.None)
        {
            _main.Toast(problemMessage);
            return;
        }

        var processName = NormalizeProcessName(raw);

        // The real reason: "code" is not a system process, it is a developer tool.
        var kind = AppPicker.KindOfProtected(processName, IsProtected);
        if (kind != AppPicker.ProtectedKind.None)
        {
            _main.Toast(AppPicker.ProtectedReason(processName, kind));
            return;
        }

        // Typing "steam" gets the whole of Steam, with the typed name kept first.
        var suggestion = AppPicker.SuggestionFor(processName, IsProtected);
        var processes = suggestion is null
            ? new List<string> { processName }
            : suggestion.Processes.Where(p => !p.Equals(processName, StringComparison.OrdinalIgnoreCase))
                .Prepend(processName).ToList();

        // A full path typed or pasted in is also where the chip's icon comes
        // from; without it an app outside the picker's list, such as one under
        // C:\Windows, showed only its initial (found on a real PC).
        var typedPath = raw.Trim('"');
        var iconPath = System.IO.Path.IsPathRooted(typedPath)
                       && typedPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                       && System.IO.File.Exists(typedPath)
            ? typedPath
            : null;

        if (AddProcesses(suggestion?.Name ?? Prettify(processName), processes, iconPath))
            NewAppName = "";
        ApplyFilter();
    }

    /// <summary>
    /// A name that ends like a web address and is a program all the same:
    /// one the suggestions list (Battle.net) or one running right now
    /// (draw.io). Add by name must not call these websites.
    /// </summary>
    private static bool IsKnownProgram(string name)
    {
        if (AppPicker.SuggestionFor(name, IsProtected) is not null) return true;
        try
        {
            var running = System.Diagnostics.Process.GetProcessesByName(name);
            foreach (var process in running) process.Dispose();
            return running.Length > 0;
        }
        catch
        {
            return false;       // Windows would not say: then it is not known to be one
        }
    }

    private void RemoveApp(BlockedApp? app)
    {
        if (app is null) return;
        if (IsSealed)
        {
            _main.Toast(SealedToast(app.DisplayName));
            return;
        }

        Apps.Remove(app);
        EditedApps.RemoveAll(a =>
            string.Equals(a.ProcessName, app.ProcessName, StringComparison.OrdinalIgnoreCase));
        _main.SaveSettings();
        RefreshStatus();
        ApplyFilter();
        Log.Info($"blocked app removed: {app.ProcessName}");
    }

    public void ToggleApp(BlockedApp? app)
    {
        if (app is null) return;
        if (IsSealed)
        {
            _main.Toast(SealedToast(app.DisplayName));
            return;
        }
        // The switch's two-way IsChecked binding has already written the new
        // value into app.IsEnabled; this command persists it and refreshes.
        _main.SaveSettings();
        RefreshStatus();
    }

    public void RefreshStatus()
    {
        LimitText = $"{Apps.Count} blocked · no limit";

        // Sealed holds every blocklist shut, so it names the one in use
        // only when that is the one open.
        StatusText = IsSealed
            ? EditedIsInUse
                ? $"Sealed — \"{ActiveProfile.Name}\" is locked until this sprint ends."
                : "Sealed — blocklists are locked until this sprint ends."
            : $"{Apps.Count} app{(Apps.Count == 1 ? "" : "s")} on \"{EditedProfile.Name}\".";

        Raise(nameof(IsSealed));
        Raise(nameof(IsEditable));
        Raise(nameof(CanEditApps));
        Raise(nameof(CanSwitchProfile));
        Raise(nameof(CanEditProfiles));
        // Today's summary counts the blocklist's apps (#431).
        _main.Today.RefreshProfileCaption();
        Raise(nameof(CanDeleteProfile));
        // Plans' rows show each list's apps and count (#433).
        RebuildRows();
    }

    // ------------------------------------------- websites (F10 interim)

    /// <summary>
    /// The open blocklist's websites. Basalt can't block a site without a
    /// browser extension, so these get the notice when a browser tab's title
    /// names them, at every shield, and the browser is never closed.
    /// </summary>
    public ObservableCollection<string> Sites { get; }

    private string _newSiteText = "";
    public string NewSiteText
    {
        get => _newSiteText;
        set
        {
            if (!Set(ref _newSiteText, value)) return;
            // Same reason as NewAppName: a programmatic change must re-enable Add.
            System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        }
    }

    private void AddSite()
    {
        if (!CanEdit()) return;

        var host = WebsiteTitleMatch.Normalize(NewSiteText);
        if (host is null)
        {
            _main.Toast("That doesn't look like a website. Try something like youtube.com.");
            return;
        }
        if (EditedProfile.Sites.Contains(host, StringComparer.OrdinalIgnoreCase))
        {
            _main.Toast($"{host} is already on this list.");
            NewSiteText = "";
            return;
        }
        if (EditedProfile.Sites.Count >= WebsiteTitleMatch.MaxSites)
        {
            _main.Toast($"A blocklist holds up to {WebsiteTitleMatch.MaxSites} websites.");
            return;
        }

        EditedProfile.Sites.Add(host);   // the open blocklist only (F9)
        Sites.Add(host);
        NewSiteText = "";
        _main.SaveSettings();
        Log.Info($"blocked website added: {host}");
    }

    private void RemoveSite(string? host)
    {
        if (host is null) return;
        if (IsSealed)
        {
            _main.Toast(SealedToast());
            return;
        }

        EditedProfile.Sites.RemoveAll(s => string.Equals(s, host, StringComparison.OrdinalIgnoreCase));
        Sites.Remove(host);
        _main.SaveSettings();
        Log.Info($"blocked website removed: {host}");
    }

    /// <summary>"C:\path\Slack.exe", "Slack.exe" and "slack" all normalise the same way.</summary>
    public static string NormalizeProcessName(string input)
    {
        var s = input.Trim().Trim('"');
        try { if (s.Contains('\\') || s.Contains('/')) s = System.IO.Path.GetFileName(s); } catch { /* keep raw */ }
        if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s[..^4];
        return s.Trim();
    }

    private static string Prettify(string processName) =>
        processName.Length == 0
            ? processName
            : char.ToUpperInvariant(processName[0]) + processName[1..];
}

/// <summary>One blocklist on Plans (#433): its name, its count and its apps as chips.</summary>
public class BlocklistRow : ViewModelBase
{
    public BlocklistRow(BlocklistProfile profile, bool isActive, bool isEditing, IReadOnlyList<AppChip> chips)
    {
        Profile = profile;
        IsActive = isActive;
        IsEditing = isEditing;
        Name = profile.Name;
        _chips = chips;
        _items = BuildItems(chips);
    }

    /// <summary>New chips for the same blocklist, after an app was added, removed or found its icon.</summary>
    public void Update(IReadOnlyList<AppChip> chips)
    {
        _chips = chips;
        _items = BuildItems(chips);
        Raise(nameof(Chips));
        Raise(nameof(Items));
        Raise(nameof(CountText));
    }

    private List<object> BuildItems(IReadOnlyList<AppChip> chips) =>
        chips.Cast<object>().Append(new AddAppSlot(this)).ToList();

    public BlocklistProfile Profile { get; }

    /// <summary>The name when the row was built; a rename builds new rows.</summary>
    public string Name { get; }
    public bool IsActive { get; }

    /// <summary>The open one shows the editor in its place.</summary>
    public bool IsEditing { get; }
    public bool IsShown => !IsEditing;

    private IReadOnlyList<AppChip> _chips;
    public IReadOnlyList<AppChip> Chips => _chips;

    private IReadOnlyList<object> _items;
    /// <summary>The chips, then Add an app, so the button flows on after the last app.</summary>
    public IReadOnlyList<object> Items => _items;

    /// <summary>"3 apps", "1 app", "No apps yet".</summary>
    public string CountText => BlocklistCopy.AppCount(Profile.Apps.Count);

    /// <summary>Said on the row sprints use, so the choice never rests on the radio alone.</summary>
    public string UseText => IsActive ? "Used for sprints" : "";
}

/// <summary>Add an app, at the end of a blocklist's chips.</summary>
public class AddAppSlot
{
    public AddAppSlot(BlocklistRow row) => Row = row;
    public BlocklistRow Row { get; }
}

/// <summary>An app on a blocklist's row: its icon from the exe, or its initial.</summary>
public class AppChip
{
    public AppChip(string name, System.Windows.Media.ImageSource? icon)
    {
        Name = name;
        Icon = icon;
    }

    public string Name { get; }
    public System.Windows.Media.ImageSource? Icon { get; }
    public bool HasIcon => Icon is not null;
    public string Initial => Name.Length > 0 ? char.ToUpperInvariant(Name[0]).ToString() : "?";
}

/// <summary>Icons read from an exe once and kept, since a row is rebuilt on every change.</summary>
public static class AppIcons
{
    private static readonly Dictionary<string, System.Windows.Media.ImageSource?> Cache =
        new(StringComparer.OrdinalIgnoreCase);

    public static System.Windows.Media.ImageSource? ForPath(string? exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath)) return null;
        if (Cache.TryGetValue(exePath, out var cached)) return cached;
        var icon = AppCatalog.IconFor(exePath);
        Cache[exePath] = icon;
        return icon;
    }
}
