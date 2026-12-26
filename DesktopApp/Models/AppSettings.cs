using System.Text.Json.Serialization;

namespace FlowShield.Models;

public class AppSettings
{
    // ---- blocking -------------------------------------------------------

    private List<BlockedApp>? _legacyBlockedApps;

    /// <summary>
    /// The active profile's blocklist (F9).
    ///
    /// Kept under its old name, and still written to the settings file, for two
    /// reasons: a file this build writes still loads in an older one, and a file
    /// written before profiles existed has somewhere to land — the setter keeps
    /// that list aside and <see cref="EnsureProfiles"/> makes it the Default
    /// profile.
    /// </summary>
    public List<BlockedApp> BlockedApps
    {
        get => ActiveProfile.Apps;
        set => _legacyBlockedApps = value;
    }

    /// <summary>Every blocklist profile (F9). There is always at least one.</summary>
    public List<BlocklistProfile> Profiles { get; set; } = new();

    /// <summary>
    /// The profile enforcement and the Blocked Apps page use. Resolved through
    /// <see cref="ActiveProfile"/>, which tolerates an id that no longer exists.
    /// </summary>
    public string ActiveProfileId { get; set; } = "";

    /// <summary>The name the first profile is given when one is migrated or seeded.</summary>
    public const string DefaultProfileName = "Default";

    /// <summary>
    /// Profiles worth having, offered on the Blocked Apps page. Offered only:
    /// nothing creates them, so a customer who wants one list keeps one list.
    /// </summary>
    public static readonly string[] SuggestedProfileNames = { "School", "Gaming break", "Everything" };

    /// <summary>The longest a profile name may be, so a switcher chip stays a chip.</summary>
    public const int MaxProfileNameLength = 40;

    /// <summary>
    /// The profile a sprint would enforce right now.
    ///
    /// Forgiving on purpose. <see cref="ActiveProfileId"/> can name a profile
    /// that has since been deleted (by this build, or by another one sharing the
    /// settings file), and the blocker's timer thread reads this — so it falls
    /// back to the first profile, and seeds one if there are somehow none, rather
    /// than throwing where nothing can catch it.
    /// </summary>
    [JsonIgnore]
    public BlocklistProfile ActiveProfile
    {
        get
        {
            var named = FindProfile(ActiveProfileId);
            if (named is not null) return named;
            if (Profiles.Count > 0) return Profiles[0];

            var seeded = new BlocklistProfile
            {
                Name = DefaultProfileName,
                Apps = _legacyBlockedApps ?? new List<BlockedApp>(),
            };
            Profiles.Add(seeded);
            ActiveProfileId = seeded.Id;
            return seeded;
        }
    }

    /// <summary>The profile with this id, or null. An empty id never matches.</summary>
    public BlocklistProfile? FindProfile(string? id) =>
        string.IsNullOrEmpty(id)
            ? null
            : Profiles.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.Ordinal));

    /// <summary>
    /// Brings a settings file up to date with profiles, and repairs a broken
    /// one. Returns true if anything changed, so the caller knows to save.
    ///
    /// Run once at startup: the blocklist that used to be the only one becomes
    /// the Default profile, keeping its apps, their counts and their switches.
    /// </summary>
    public bool EnsureProfiles()
    {
        var changed = false;

        if (Profiles.Count == 0)
        {
            Profiles.Add(new BlocklistProfile
            {
                Name = DefaultProfileName,
                Apps = _legacyBlockedApps ?? new List<BlockedApp>(),
            });
            changed = true;
        }

        foreach (var profile in Profiles)
        {
            if (!string.IsNullOrEmpty(profile.Id)) continue;
            profile.Id = BlocklistProfile.NewId();
            changed = true;
        }

        // An active id pointing at nothing would otherwise be resolved on every
        // read; settle it once instead, so what is stored says what is used.
        if (FindProfile(ActiveProfileId) is null)
        {
            ActiveProfileId = Profiles[0].Id;
            changed = true;
        }

        return changed;
    }

    /// <summary>Adds a profile, optionally starting from a copy of another list (apps and websites).</summary>
    public BlocklistProfile AddProfile(string? name, IEnumerable<BlockedApp>? startFrom = null,
                                       IEnumerable<string>? startFromSites = null)
    {
        var profile = new BlocklistProfile
        {
            Name = UniqueProfileName(CleanProfileName(name)),
            Apps = startFrom?.Select(a => a.Copy()).ToList() ?? new List<BlockedApp>(),
            Sites = startFromSites?.ToList() ?? new List<string>(),
        };
        Profiles.Add(profile);
        return profile;
    }

    /// <summary>Copies a profile, apps and all. Null if the id is unknown.</summary>
    public BlocklistProfile? DuplicateProfile(string? id)
    {
        var source = FindProfile(id);
        if (source is null) return null;

        var copy = source.Copy(UniqueProfileName($"{source.Name} copy"));
        Profiles.Add(copy);
        return copy;
    }

    /// <summary>Renames a profile. False if the id is unknown.</summary>
    public bool RenameProfile(string? id, string? name)
    {
        var profile = FindProfile(id);
        if (profile is null) return false;

        var wanted = CleanProfileName(name);
        if (wanted == profile.Name) return false;

        profile.Name = UniqueProfileName(wanted, except: profile);
        return true;
    }

    /// <summary>
    /// Deletes a profile.
    ///
    /// Never the last one: there is always at least one blocklist, because the
    /// app with none has nowhere to put what it blocks and nothing to show on
    /// Today. Deleting the active profile moves the active id to what is left.
    /// </summary>
    public bool RemoveProfile(string? id)
    {
        if (Profiles.Count <= 1) return false;

        var profile = FindProfile(id);
        if (profile is null) return false;

        var wasActive = string.Equals(profile.Id, ActiveProfileId, StringComparison.Ordinal);
        Profiles.Remove(profile);
        if (wasActive) ActiveProfileId = Profiles[0].Id;
        return true;
    }

    /// <summary>Switches the active profile. False if the id is unknown or already active.</summary>
    public bool SetActiveProfile(string? id)
    {
        var profile = FindProfile(id);
        if (profile is null) return false;
        if (string.Equals(ActiveProfileId, profile.Id, StringComparison.Ordinal)) return false;

        ActiveProfileId = profile.Id;
        return true;
    }

    /// <summary>Trimmed, length-capped, never empty.</summary>
    public static string CleanProfileName(string? name)
    {
        var trimmed = (name ?? "").Trim();
        if (trimmed.Length == 0) return DefaultProfileName;
        return trimmed.Length <= MaxProfileNameLength
            ? trimmed
            : trimmed[..MaxProfileNameLength].TrimEnd();
    }

    /// <summary>
    /// The wanted name, or that name with a number after it. Two profiles called
    /// "School" would be indistinguishable on the switcher.
    /// </summary>
    public string UniqueProfileName(string wanted, BlocklistProfile? except = null)
    {
        bool Taken(string name) => Profiles.Any(p =>
            !ReferenceEquals(p, except) && string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase));

        if (!Taken(wanted)) return wanted;
        for (var n = 2; n < 100; n++)
        {
            var candidate = $"{wanted} {n}";
            if (!Taken(candidate)) return candidate;
        }
        return wanted;
    }

    // ---- study templates and schedules (F6) -----------------------------

    /// <summary>Named ways to run a sprint. Seeded with the three built-ins once.</summary>
    public List<StudyTemplate> Templates { get; set; } = new();

    /// <summary>When templates start by themselves.</summary>
    public List<SprintSchedule> Schedules { get; set; } = new();

    /// <summary>
    /// Set once the built-ins have been added, so someone who deletes every
    /// template doesn't find them back on the next launch.
    /// </summary>
    public bool TemplatesSeeded { get; set; }

    /// <summary>The template with this id, or null. An empty id never matches.</summary>
    public StudyTemplate? FindTemplate(string? id) =>
        string.IsNullOrEmpty(id)
            ? null
            : Templates.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.Ordinal));

    /// <summary>
    /// Seeds the built-ins on first run, repairs anything out of range, and
    /// drops schedules whose template no longer exists. Run once at startup,
    /// after <see cref="EnsureProfiles"/>. True if anything changed.
    /// </summary>
    public bool EnsureTemplates()
    {
        var changed = false;

        // A hand-edited file can hold null for either list, or a null entry
        // in one; like Normalize, repairing that counts as a change.
        if (Templates is null) { Templates = new List<StudyTemplate>(); changed = true; }
        if (Schedules is null) { Schedules = new List<SprintSchedule>(); changed = true; }
        changed |= Templates.RemoveAll(t => t is null) > 0;
        changed |= Schedules.RemoveAll(s => s is null) > 0;

        foreach (var template in Templates) changed |= template.Normalize();
        foreach (var schedule in Schedules) changed |= schedule.Normalize();

        if (!TemplatesSeeded)
        {
            // Through Restore, which adds only what is missing, so a file that
            // already holds a built-in without the mark doesn't get a second copy.
            RestoreBuiltInTemplates();
            TemplatesSeeded = true;
            changed = true;
        }

        // The page and its AutomationIds go by name, so no two may share one.
        // The earlier template keeps its name, as the earlier profile would.
        var seen = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var template in Templates)
        {
            if (seen.Add(template.Name)) continue;
            template.Name = UniqueTemplateName(template.Name, except: template);
            seen.Add(template.Name);
            changed = true;
        }

        changed |= Schedules.RemoveAll(s => FindTemplate(s.TemplateId) is null) > 0;
        return changed;
    }

    /// <summary>
    /// The wanted name, or that name with a number after it, kept inside
    /// <see cref="StudyTemplate.MaxNameLength"/> so a later Normalize can't cut
    /// the number off again. The template counterpart of <see cref="UniqueProfileName"/>.
    /// </summary>
    public string UniqueTemplateName(string wanted, StudyTemplate? except = null)
    {
        bool Taken(string name) => Templates.Any(t =>
            !ReferenceEquals(t, except) && string.Equals(t.Name, name, StringComparison.CurrentCultureIgnoreCase));

        if (!Taken(wanted)) return wanted;
        for (var n = 2; n < 100; n++)
        {
            var suffix = $" {n}";
            var candidate = StudyTemplate.Cut(wanted, StudyTemplate.MaxNameLength - suffix.Length) + suffix;
            if (!Taken(candidate)) return candidate;
        }
        return wanted;
    }

    /// <summary>
    /// Re-adds any built-in that is missing; never touches the user's own. A
    /// built-in whose name the user has since taken comes back with a number,
    /// as in <see cref="EnsureTemplates"/>. Returns how many came back.
    /// </summary>
    public int RestoreBuiltInTemplates()
    {
        var have = Templates.Select(t => t.BuiltInKey).ToHashSet(StringComparer.Ordinal);
        var missing = StudyTemplate.BuiltIns().Where(b => !have.Contains(b.BuiltInKey)).ToList();
        foreach (var template in missing)
        {
            template.Name = UniqueTemplateName(template.Name);
            Templates.Add(template);
        }
        return missing.Count;
    }

    /// <summary>The schedules that start this template, so deleting it can name them first.</summary>
    public IReadOnlyList<SprintSchedule> SchedulesUsing(string templateId) =>
        Schedules.Where(s => string.Equals(s.TemplateId, templateId, StringComparison.Ordinal)).ToList();

    /// <summary>Deletes a template and every schedule that starts it. Returns how many schedules went with it.</summary>
    public int DeleteTemplate(string id)
    {
        var template = FindTemplate(id);
        if (template is null) return 0;
        Templates.Remove(template);
        return Schedules.RemoveAll(s => string.Equals(s.TemplateId, id, StringComparison.Ordinal));
    }

    /// <summary>The blocklist a template runs with: its own profile, or the active one if it has none or it was deleted.</summary>
    public BlocklistProfile ProfileFor(StudyTemplate template) =>
        FindProfile(template.ProfileId) ?? ActiveProfile;

    // ---- sleep blocking -------------------------------------------------

    public bool IsSleepBlockEnabled { get; set; }
    public TimeSpan SleepBlockStartTime { get; set; } = new(22, 0, 0);
    public TimeSpan SleepBlockEndTime { get; set; } = new(6, 0, 0);

    // ---- preferences ----------------------------------------------------
    public bool StartWithWindows { get; set; }
    public bool HardKillModeEnabled { get; set; }
    public bool MinimizeToTrayOnClose { get; set; } = true;

    // ---- updates (roadmap 4.1) ------------------------------------------
    public bool AutoCheckUpdates { get; set; } = true;
    public string? LastRunVersion { get; set; }
    public string? PendingReleaseNotes { get; set; }
    public string? PendingReleaseVersion { get; set; }
    public string? LastNotifiedUpdateVersion { get; set; }

    /// <summary>
    /// Where the main window was when it was last closed or sent to the tray,
    /// in device-independent pixels: its size and position when not
    /// maximised. Null until it has been shown once. Checked against the
    /// monitors of the day by <see cref="WindowPlacement"/> before it is used.
    /// </summary>
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }

    /// <summary>Whether the window was maximised then; it reopens maximised on the same monitor.</summary>
    public bool WindowMaximized { get; set; }

    /// <summary>
    /// Off by default (F4, roadmap 3.9). When on, Ctrl+Alt+F starts the last
    /// sprint from anywhere, registered with <c>RegisterHotKey</c> — no admin
    /// rights, no global keyboard hook. Turned back off automatically if the
    /// combination is already taken by another app.
    /// </summary>
    public bool GlobalHotkeyEnabled { get; set; }

    /// <summary>
    /// The Soft shield's full-screen notice (F7, roadmap 1.7). On by default:
    /// without it Soft's only sign of life is a toast inside a window that is
    /// usually behind the distraction. Stored locally like everything else here.
    /// </summary>
    public bool ShowSoftOverlayEnabled { get; set; } = true;

    /// <summary>
    /// The small on-screen band (overhaul item 24): the warning before a
    /// blocked app is closed, and the end of a sprint or a break, said in a
    /// window of Basalt's own as well as in a Windows notification, which Do
    /// Not Disturb can hide. On by default.
    /// </summary>
    public bool ShowNoticesOnScreen { get; set; } = true;

    /// <summary>
    /// The mini timer (overhaul item 23) opens by itself when the main window
    /// is minimised or hidden to the tray while a sprint or a break runs. On
    /// by default; off, it still opens from Today's button and the tray.
    /// </summary>
    public bool ShowMiniTimerWhenAway { get; set; } = true;

    /// <summary>
    /// Where the mini timer was dragged to: its top-left corner in screen
    /// pixels. Null until it has been moved. Checked against the screens of
    /// the day by <see cref="MiniTimerPlacement"/> every time it opens.
    /// </summary>
    public double? MiniTimerLeft { get; set; }
    public double? MiniTimerTop { get; set; }

    /// <summary>
    /// Which colour theme the app draws in (F21, DESIGN_SYSTEM.md §12).
    /// <see cref="AppTheme.System"/> by default: Basalt then follows
    /// Windows' own app theme and changes with it, without a restart. Stored
    /// here like every other preference — it never leaves the PC.
    /// </summary>
    public AppTheme Theme { get; set; } = AppTheme.System;

    /// <summary>The first-run welcome (F18) has been shown, finished or skipped.</summary>
    public bool FirstRunCompleted { get; set; }

    // ---- terms ----------------------------------------------------------

    /// <summary>
    /// The version of the terms this user accepted, or empty. See
    /// <see cref="LegalTerms"/>: the record is what makes the agreement mean
    /// something later.
    /// </summary>
    public string TermsAcceptedVersion { get; set; } = "";

    /// <summary>When they accepted, in UTC.</summary>
    public DateTime? TermsAcceptedUtc { get; set; }

    // ---- notifications (F19) --------------------------------------------

    /// <summary>The master switch. Off means Basalt never notifies.</summary>
    public bool NotificationsEnabled { get; set; } = true;

    /// <summary>Which notifications are on. Anything missing counts as on.</summary>
    public Dictionary<string, bool> NotificationKinds { get; set; } = new();

    /// <summary>The day the "trial ends tomorrow" notice was shown, so it only happens once.</summary>
    public DateTime? TrialEndingNotifiedLocal { get; set; }

    /// <summary>
    /// When the scheduler last looked (F6), stamped on every tick and kept by
    /// whatever save follows. The next launch counts from it, so a start
    /// missed while Basalt was closed is offered, never started. Not user
    /// data: it is not part of the Your data export. Null before the first
    /// run of a build that has it.
    /// </summary>
    public DateTime? ScheduleLastCheckUtc { get; set; }

    public bool IsNotificationOn(NotificationKind kind) =>
        NotificationsEnabled && (!NotificationKinds.TryGetValue(kind.ToString(), out var on) || on);

    public void SetNotification(NotificationKind kind, bool on) =>
        NotificationKinds[kind.ToString()] = on;

    // ---- licensing ------------------------------------------------------
    public string LicenseKey { get; set; } = "";
    public string LicenseEmail { get; set; } = "";

    /// <summary>
    /// Issued by the license server when this PC is activated: it releases
    /// exactly this PC's seat and nothing else. Activation by email is never
    /// told the license key, so this is what Deactivate uses then. It is not
    /// the key and cannot be turned into one (LicenseService.ReleaseOwnSeatAsync).
    /// </summary>
    public string LicenseSeatToken { get; set; } = "";

    /// <summary>
    /// The stable device id the license server has confirmed it knows this PC
    /// by (DeviceIdRules). Empty until then: the PC keeps presenting its
    /// original id, with the stable one alongside, so its seat moves over.
    /// </summary>
    public string LicenseDeviceId { get; set; } = "";

    /// <summary>
    /// True once a licence has been activated: Basalt was bought. The name
    /// predates the one-time purchase (it meant "Pro subscriber") and is kept so
    /// existing settings files still load.
    /// </summary>
    public bool IsPro { get; set; }

    /// <summary>When the free trial began: the first launch of a build that has one.</summary>
    public DateTime? TrialStartedUtc { get; set; }
    private string? _licenseServerOverride;
    private string? _websiteOverride;

    /// <summary>
    /// Where license validation goes: this build's server
    /// (<see cref="AppAddresses.LicenseServer"/>) unless an override is stored.
    /// Setting it to nothing, to this build's address or to an earlier
    /// build's default clears the override. Not saved itself; see
    /// <see cref="LicenseServerOverride"/>.
    /// </summary>
    [JsonIgnore]
    public string LicenseServerUrl
    {
        get => AppAddresses.Effective(_licenseServerOverride, AppAddresses.LicenseServer);
        set => LicenseServerOverride = value;
    }

    /// <summary>
    /// What settings.json holds under "LicenseServerUrl": only an address
    /// someone chose (the --dev field in Settings, or --server=), and nothing
    /// at all otherwise. The address used to be saved with its default, which
    /// froze that default into every copy that had run; a file from such a
    /// copy reads here as no override.
    /// </summary>
    [JsonPropertyName("LicenseServerUrl")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LicenseServerOverride
    {
        get => _licenseServerOverride;
        set => _licenseServerOverride = AppAddresses.AsOverride(
            value, AppAddresses.LicenseServer, AppAddresses.EarlierLicenseServers);
    }

    /// <summary>The website in force: Buy, Terms, privacy and help open under it. As <see cref="LicenseServerUrl"/>.</summary>
    [JsonIgnore]
    public string WebsiteUrl
    {
        get => AppAddresses.Effective(_websiteOverride, AppAddresses.Website);
        set => WebsiteOverride = value;
    }

    /// <summary>What settings.json holds under "WebsiteUrl": an override (--website=) or nothing.</summary>
    [JsonPropertyName("WebsiteUrl")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? WebsiteOverride
    {
        get => _websiteOverride;
        set => _websiteOverride = AppAddresses.AsOverride(
            value, AppAddresses.Website, AppAddresses.EarlierWebsites);
    }

    public DateTime? LicenseCheckedUtc { get; set; }
    public string LicenseStatus { get; set; } = "";

    /// <summary>Seats in use and allowed, as last reported by the server.</summary>
    public int DeviceCount { get; set; }

    public int DeviceLimit { get; set; }

    /// <summary>
    /// Takes over the license <paramref name="current"/> holds, for a backup
    /// about to replace it: a copy from before the purchase must not undo it,
    /// nor one from before a refund bring it back. With no license to carry,
    /// the backup keeps its own, which may be the only copy left.
    /// </summary>
    public void CarryLicenseFrom(AppSettings current)
    {
        if (!current.IsPro && string.IsNullOrWhiteSpace(current.LicenseKey)) return;

        LicenseKey = current.LicenseKey;
        LicenseEmail = current.LicenseEmail;
        LicenseSeatToken = current.LicenseSeatToken;
        LicenseDeviceId = current.LicenseDeviceId;
        IsPro = current.IsPro;
        LicenseCheckedUtc = current.LicenseCheckedUtc;
        LicenseStatus = current.LicenseStatus;
        DeviceCount = current.DeviceCount;
        DeviceLimit = current.DeviceLimit;
    }

    // ---- sessions & momentum -------------------------------------------
    public int DefaultSprintMinutes { get; set; } = 25;
    public int LastCustomSprintMinutes { get; set; } = 30;
    public ShieldLevel DefaultShield { get; set; } = ShieldLevel.Firm;
    public List<FocusSession> Sessions { get; set; } = new();

    /// <summary>The sprint in progress, or null. See <see cref="RunningSprint"/>.</summary>
    public RunningSprint? ActiveSprint { get; set; }

    // ---- breaks and cycles (F5) -----------------------------------------

    /// <summary>The break in progress, or null. See <see cref="RunningBreak"/>.</summary>
    public RunningBreak? ActiveBreak { get; set; }

    /// <summary>The usual break after a completed sprint.</summary>
    public int ShortBreakMinutes { get; set; } = CycleState.DefaultShortBreakMinutes;

    /// <summary>The longer break after every fourth completed sprint in a row.</summary>
    public int LongBreakMinutes { get; set; } = CycleState.DefaultLongBreakMinutes;

    /// <summary>
    /// Completed sprints in a row, which is what earns the long break. Reset by
    /// a sprint ended early or interrupted. Nothing else reads it — it is not
    /// the streak, and it never touches momentum or the daily goal.
    /// </summary>
    public int CompletedSprintsInARow { get; set; }

    /// <summary>The cycle chooser's last value on Today: 0 for no cycle.</summary>
    public int CycleSprints { get; set; }

    /// <summary>
    /// Compounding score: completed sprints add, abandoned ones decay it.
    /// Persisted rather than recomputed so decay is monotonic over time.
    /// </summary>
    public double MomentumScore { get; set; }

    public int CurrentStreak { get; set; }
    public DateTime? LastSessionDayLocal { get; set; }

    // ---- daily goal (F15) -----------------------------------------------

    /// <summary>What the daily goal is measured in, or None for no goal.</summary>
    public DailyGoalKind DailyGoalKind { get; set; } = DailyGoalKind.None;

    /// <summary>Minutes or sprints wanted per day. Meaningless when the kind is None.</summary>
    public int DailyGoalTarget { get; set; }

    /// <summary>
    /// The last day the streak was brought up to date. Without it a missed day
    /// is never noticed, because nothing runs on a day you don't focus.
    /// </summary>
    public DateTime? StreakSettledDayLocal { get; set; }

    /// <summary>The last day the goal was met, so the streak ticks once, not per sprint.</summary>
    public DateTime? GoalMetDayLocal { get; set; }

    /// <summary>Planned days off. See <see cref="DailyGoal.SkipsPerWeek"/>.</summary>
    public List<DateTime> SkipDatesLocal { get; set; } = new();

    // ---- quiet milestones (F14) -----------------------------------------

    /// <summary>The milestones earned so far, listed on History. See <see cref="Milestones"/>.</summary>
    public List<MilestoneRecord> EarnedMilestones { get; set; } = new();

    /// <summary>Set at the first launch that checks for milestones, so ones reached before F14 are listed without cards.</summary>
    public bool MilestonesSeeded { get; set; }

    /// <summary>
    /// Enforcement actions taken today, with the day they belong to.
    ///
    /// Stored rather than derived: the Today view previously summed every
    /// app's lifetime BlockCount and displayed it under a "TODAY" heading,
    /// which was simply the wrong number.
    /// </summary>
    public int BlocksToday { get; set; }

    public DateTime? BlocksTodayDateLocal { get; set; }

    /// <summary>Adds one of today's blocks, rolling the counter over at midnight.</summary>
    public void RecordBlock(DateTime? nowLocal = null)
    {
        var today = (nowLocal ?? DateTime.Now).Date;
        if (BlocksTodayDateLocal?.Date != today)
        {
            BlocksTodayDateLocal = today;
            BlocksToday = 0;
        }
        BlocksToday++;
    }

    /// <summary>Today's block count, or zero if the stored tally is stale.</summary>
    [JsonIgnore]
    public int BlocksTodayCurrent =>
        BlocksTodayDateLocal?.Date == DateTime.Now.Date ? BlocksToday : 0;

    // ---- trial & access -------------------------------------------------

    /// <summary>
    /// Length of the free trial. Everything is unlocked during it; afterwards the
    /// app is locked until Basalt is bought. There is no free tier.
    /// </summary>
    public const int TrialDays = 7;

    /// <summary>
    /// Settles when the trial began: the earlier of the date in settings and
    /// <paramref name="recordedStartUtc"/>, the copy kept outside them, or now
    /// on a true first launch. Returns true if the trial was just started.
    /// The earlier date wins so that removing either copy never restarts the
    /// trial (<see cref="TrialStart"/>).
    /// </summary>
    public bool EnsureTrialStarted(DateTime? recordedStartUtc = null, DateTime? nowUtc = null)
    {
        if (TrialStart.Earliest(TrialStartedUtc, recordedStartUtc) is { } known)
        {
            TrialStartedUtc = known;
            return false;
        }
        TrialStartedUtc = nowUtc ?? DateTime.UtcNow;
        return true;
    }

    [JsonIgnore]
    public DateTime? TrialEndsUtc => TrialStartedUtc?.AddDays(TrialDays);

    /// <summary>
    /// Whether the trial is running at <paramref name="nowUtc"/>.
    ///
    /// A clock more than a day behind the recorded start counts as ended:
    /// winding the clock back is the obvious way to stretch a trial, and a
    /// genuinely wrong clock is fixed by correcting it.
    /// </summary>
    public bool IsTrialActiveAt(DateTime nowUtc) =>
        TrialStartedUtc is { } start
        && nowUtc >= start.AddDays(-1)
        && nowUtc < start.AddDays(TrialDays);

    /// <summary>Whole days of trial left, rounded up, so the last day reads "1 day left".</summary>
    public int TrialDaysLeftAt(DateTime nowUtc) =>
        !IsTrialActiveAt(nowUtc) || TrialEndsUtc is not { } end
            ? 0
            : Math.Clamp((int)Math.Ceiling((end - nowUtc).TotalDays), 1, TrialDays);

    /// <summary>Every feature is available: bought, or inside the free trial.</summary>
    public bool HasAccessAt(DateTime nowUtc) => IsPro || IsTrialActiveAt(nowUtc);

    /// <summary>Deep-copy used by the settings service to snapshot before writes.</summary>
    /// <summary>
    /// A settings recovery the customer has not acknowledged yet: set at
    /// startup when the settings file could not be read, cleared by OK on
    /// Today's notice. Kept in the file so a launch straight to the tray
    /// cannot swallow it.
    /// </summary>
    public SettingsLoadReport? RecoveryNotice { get; set; }

    public AppSettings Clone()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(this);
        return System.Text.Json.JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
    }
}
