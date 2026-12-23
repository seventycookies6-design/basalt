using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using FlowShield.Models;
using FlowShield.Services;
using FlowShield.Infrastructure;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Controls.Primitives;
using System.Threading;

namespace FlowShield.ModelProbe;

/// <remarks>
/// Partial on purpose: a new area adds a file <c>Commands.&lt;Area&gt;.cs</c> with a
/// method <c>private static JsonNode? &lt;Area&gt;AreaCommands(string cmd, JsonObject request)</c>
/// that returns null for commands it does not know. <see cref="Run"/> finds
/// those by name, so two changes made at once never edit this file's switch.
/// </remarks>
internal static partial class Commands
{
    /// <summary>Probe times are seconds after this instant, so tests stay readable.</summary>
    private static readonly DateTime Epoch = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public static JsonNode Run(JsonObject request)
    {
        var cmd = (string?)request["cmd"] ?? "";
        return cmd switch
        {
            "ping" => new JsonObject { ["ok"] = true },
            "settings-store" => SettingsStore(request),
            "settings-recovery-copy" => SettingsRecoveryText(request),
            "adaptive-columns" => AdaptiveColumnsLayout(request),
            "ring-size" => RingSize(request),
            "update-policy" => UpdateRules(request),
            "update-card" => UpdateCard(request),
            "update-settings" => JsonSerializer.SerializeToNode(request["settings"].Deserialize<AppSettings>()!.Clone())!,
            "update-coordinator" => UpdateCoordination(request).GetAwaiter().GetResult(),
            "soft-sequence" => SoftSequence(request),
            "soft-wait" => SoftWait(request),
            "soft-copy" => SoftCopy(request),
            "template-builtins" => new JsonObject
            {
                ["templates"] = JsonSerializer.SerializeToNode(StudyTemplate.BuiltIns()),
            },
            "template-normalize" => TemplateNormalize(request),
            "schedule-start-on" => ScheduleStartOn(request),
            "schedule-next" => ScheduleNext(request),
            "schedule-between" => ScheduleBetween(request),
            "schedule-skip" => ScheduleSkip(request),
            "schedule-normalize" => ScheduleNormalize(request),
            "schedule-decide" => ScheduleDecide(request),
            "schedule-windows" => ScheduleWindows(request),
            "schedule-seed" => new JsonObject
            {
                ["seed"] = Iso(SchedulePlanner.SeedLastTick(
                    request["last"] is { } last ? Utc((string)last!) : null, Utc((string)request["now"]!))),
            },
            "schedule-card-expired" => ScheduleCardExpired(request),
            "text-days" => new JsonObject
            {
                ["text"] = ScheduleText.Days(request["days"]!.AsArray().Select(d => (DayOfWeek)(int)d!)),
            },
            "text-next-up" => new JsonObject
            {
                ["text"] = ScheduleText.NextUp((string)request["name"]!,
                    DateTime.Parse((string)request["start"]!, CultureInfo.InvariantCulture),
                    DateTime.Parse((string)request["now"]!, CultureInfo.InvariantCulture)),
            },
            "settings-ensure-templates" => SettingsEnsureTemplates(request),
            "settings-delete-template" => SettingsDeleteTemplate(request),
            "settings-restore-builtins" => SettingsRestore(request),
            "settings-profile-for" => SettingsProfileFor(request),
            "settings-unique-template-name" => SettingsUniqueTemplateName(request),
            "history-week" => HistoryWeek(request),
            "milestones" => MilestonesStep(request),
            "streak-steps" => RecordCommands.StreakSteps(request),
            "apps-on-shield" => new JsonObject
            {
                ["label"] = BlocklistCopy.AppsOnShield((int)request["n"]!),
            },
            "app-count" => new JsonObject
            {
                ["label"] = BlocklistCopy.AppCount((int)request["n"]!),
            },
            "turned-back-text" => new JsonObject
            {
                ["text"] = HistoryStats.TurnedBackText((int)request["n"]!),
            },
            // #434: History's weekday labels and momentum this week, and the
            // welcome's source caption.
            "heatmap-weekdays" => new JsonObject
            {
                ["labels"] = new JsonArray(HistoryStats.WeekdayLabels(HistoryStats.Heatmap(
                        new List<FocusSession>(),
                        DateTime.Parse((string)request["today"]!, CultureInfo.InvariantCulture)))
                    .Select(l => (JsonNode?)JsonValue.Create(l)).ToArray()),
            },
            "momentum-week" => new JsonObject
            {
                ["change"] = HistoryStats.MomentumChangeThisWeek(
                    new AppSettings { Sessions = request["sessions"].Deserialize<List<FocusSession>>()! },
                    DateTime.Parse((string)request["now"]!, CultureInfo.InvariantCulture)),
            },
            "momentum-week-text" => new JsonObject
            {
                ["text"] = HistoryStats.MomentumWeekText((int)request["change"]!),
            },
            "first-run-caption" => new JsonObject
            {
                ["text"] = FirstRunPolicy.SourceCaption((string)request["source"]!, (bool)request["on_this_pc"]!),
            },
            "stopped-apps" => StoppedAppsList(request),
            "sprint-options-summary" => new JsonObject
            {
                ["text"] = SprintOptionsCopy.Summary((int)request["minutes"]!, (int)request["cycle"]!),
            },
            "ring-status" => new JsonObject
            {
                ["text"] = RingCaption.Status((string)request["lead"]!, (bool)request["in_sleep_window"]!),
            },
            "ring-engaged" => new JsonObject
            {
                ["engaged"] = RingCaption.Engaged(Enum.Parse<ShieldLevel>((string)request["shield"]!), (int)request["apps"]!),
                ["resumed"] = RingCaption.Resumed(Enum.Parse<ShieldLevel>((string)request["shield"]!), (int)request["apps"]!),
            },
            "today-copy" => TodayCopyProbe(request),
            "today-up-next" => TodayUpNext(request),
            "start-arg" => StartArg(request),
            "start-arg-for" => new JsonObject { ["arg"] = StartSprintArg.For((string?)request["id"]) },
            "jump-title" => new JsonObject { ["title"] = JumpListText.Title((string)request["name"]!) },
            "ending-soon-copy" => new JsonObject
            {
                ["text"] = BreakCopy.EndingSoon((bool)request["in_sleep_window"]!, (string)request["ends"]!),
            },
            "ring-captions" => new JsonObject
            {
                ["captions"] = new JsonArray(RingCaption.Every()
                    .Select(c => (JsonNode)new JsonObject { ["text"] = c.Text, ["running"] = c.Running })
                    .ToArray()),
            },
            "site-normalize" => SiteNormalize(request),
            "site-match" => new JsonObject
            {
                ["site"] = WebsiteTitleMatch.Match((string?)request["process"], (string?)request["title"],
                    request["sites"]!.AsArray().Select(x => (string)x!).ToList()),
            },
            "site-profile" => SiteProfile(request),
            "trial-ensure" => TrialEnsure(request),
            "trial-record-round-trip" => new JsonObject
            {
                ["text"] = TrialStart.Format(Utc((string)request["start"]!)),
                ["back"] = Iso(TrialStart.Parse(TrialStart.Format(Utc((string)request["start"]!)))),
            },
            "packaged-apps" => PackagedApps(request),
            "diagnostics" => Diagnostics(request),
            "feedback" => Feedback(request),
            "feedback-outcomes" => new JsonObject
            {
                ["outcomes"] = new JsonArray(request["answers"]!.AsArray()
                    .Select(a => (JsonNode)FeedbackCopy.OutcomeFor((int)a![0]!, (bool)a[1]!).ToString()!)
                    .ToArray()),
            },
            "diagnostics-seeded" => DiagnosticsSeeded(request),
            "redact-log" => new JsonObject
            {
                ["lines"] = new JsonArray(LogRedaction.Redact(request["lines"]!.AsArray().Select(x => (string)x!))
                    .Select(l => (JsonNode)l).ToArray()),
            },
            "help-links" => new JsonObject
            {
                ["support_url"] = AppAddresses.SupportPage(null),
                ["support_email"] = HelpLinks.SupportEmail,
                ["has_support_email"] = HelpLinks.HasSupportEmail,
            },
            "packaged-process" => new JsonObject
            {
                ["process"] = PackagedApp.ProcessName((string?)request["exe"]),
            },
            "backdrop-decide" => BackdropDecide(request),
            "backdrop-api" => new JsonObject
            {
                ["api"] = BackdropPolicy.ApiFor((int)request["build"]!).ToString(),
                ["requests"] = BackdropPolicy.RequestsMica((int)request["build"]!, (bool?)request["highContrast"] ?? false),
            },
            _ => RunAreaCommand(cmd, request)
                 ?? throw new ArgumentException($"unknown command '{cmd}'"),
        };
    }

    /// <summary>BackdropPolicy over a list of condition sets (#430).</summary>
    private static JsonNode BackdropDecide(JsonObject request)
    {
        var answers = request["cases"]!.AsArray().Select(node =>
        {
            var c = node!.AsObject();
            var conditions = new BackdropConditions(
                OsBuild: (int?)c["build"] ?? 26100,
                TransparencyEnabled: (bool?)c["transparency"] ?? true,
                BatterySaver: (bool?)c["batterySaver"] ?? false,
                WindowActive: (bool?)c["active"] ?? true,
                HighContrast: (bool?)c["highContrast"] ?? false,
                HardwareRendering: (bool?)c["hardware"] ?? true,
                BackdropApplied: (bool?)c["applied"] ?? true);
            var (backdrop, reason) = BackdropPolicy.Explain(conditions);
            return (JsonNode)new JsonObject { ["backdrop"] = backdrop.ToString(), ["reason"] = reason };
        }).ToArray();
        return new JsonObject { ["answers"] = new JsonArray(answers) };
    }


    private static JsonNode RingSize(JsonObject request)
    {
        var values = request["heights"]!.AsArray().Select(h =>
        {
            var height = h!.GetValueKind() == System.Text.Json.JsonValueKind.String
                ? double.Parse((string)h!, CultureInfo.InvariantCulture)
                : (double)h;
            return (JsonNode)JsonValue.Create(TimerRingSize.For(height))!;
        }).ToArray();
        return new JsonObject { ["sizes"] = new JsonArray(values) };
    }

    private static JsonNode AdaptiveColumnsLayout(JsonObject request)
    {
        JsonObject? result = null;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { result = AdaptiveColumnsOnSta(request); }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) throw failure;
        return result!;
    }

    private static JsonObject AdaptiveColumnsOnSta(JsonObject request)
    {
        var panel = new AdaptiveColumns
        {
            MinColumnWidth = (double?)request["min"] ?? 200,
            MaxColumns = (int?)request["max"] ?? 4,
            Spacing = (double?)request["spacing"] ?? 16,
            FillLastRow = (bool?)request["fill"] ?? false,
        };
        foreach (var item in request["children"]!.AsArray())
        {
            // A child is a fixed-height box, or wrapping text whose height
            // depends on the width it is measured at.
            FrameworkElement child = item!["text"] is { } text
                ? new TextBlock { Text = (string)text!, TextWrapping = TextWrapping.Wrap, FontSize = 14 }
                : new Border { Height = (double)item["height"]!, Width = 20 };
            if ((bool?)item["collapsed"] == true) child.Visibility = Visibility.Collapsed;
            panel.Children.Add(child);
        }
        var width = (double)request["width"]!;
        panel.Measure(new Size(width, double.PositiveInfinity));
        panel.Arrange(new Rect(0, 0, width, panel.DesiredSize.Height));
        var rects = new JsonArray();
        foreach (FrameworkElement child in panel.Children)
        {
            var rect = LayoutInformation.GetLayoutSlot(child);
            rects.Add(new JsonObject { ["x"] = rect.X, ["y"] = rect.Y, ["width"] = rect.Width, ["height"] = rect.Height,
                ["visible"] = child.Visibility == Visibility.Visible });
        }
        return new JsonObject { ["desiredWidth"] = panel.DesiredSize.Width, ["desiredHeight"] = panel.DesiredSize.Height, ["children"] = rects };
    }

    /// <summary>
    /// PackagedApp.FromManifest (#348) on {"manifest", "game"?, "root",
    /// "fullName", "names": {indirect string: text}}. An indirect string
    /// missing from "names" resolves to null, as when Windows can't load it.
    /// "asked" lists every indirect string the parser asked for.
    /// </summary>
    private static JsonObject PackagedApps(JsonObject request)
    {
        var names = request["names"]?.AsObject();
        var asked = new JsonArray();
        var apps = PackagedApp.FromManifest(
            (string)request["manifest"]!, (string?)request["game"], (string)request["root"]!,
            (string)request["fullName"]!,
            source =>
            {
                asked.Add(source);
                return names is not null && names.TryGetPropertyValue(source, out var text) ? (string?)text : null;
            });
        return new JsonObject
        {
            ["apps"] = new JsonArray(apps.Select(a => (JsonNode)new JsonObject
            {
                ["name"] = a.Name,
                ["processes"] = new JsonArray(a.Processes.Select(p => (JsonNode)p!).ToArray()),
                ["exe"] = a.ExePath,
            }).ToArray()),
            ["asked"] = asked,
        };
    }

    /// <summary>
    /// Runs SoftOverlayPolicy through a list of steps:
    /// {"op": "show"|"left"|"allow"|"back"|"close"|"reset"|"tries"|"turned",
    ///  "app": "Discord", "at": seconds}.
    /// Each step's result is the method's return value, or null for void methods;
    /// "tries" and "turned" read the two counters.
    /// </summary>
    private static JsonNode SoftSequence(JsonObject request)
    {
        var policy = new SoftOverlayPolicy();
        var results = new JsonArray();
        foreach (var step in request["steps"]!.AsArray())
        {
            var op = (string)step!["op"]!;
            var app = (string?)step["app"] ?? "";
            var at = Epoch.AddSeconds((double?)step["at"] ?? 0);
            JsonNode? result = op switch
            {
                "show" => (JsonNode)policy.ShouldShow(app, at),
                "left" => (JsonNode)policy.LeftTheForeground(),
                "allow" => Do(() => policy.AllowFiveMinutes(app, at)),
                "back" => Do(() => policy.BackToWork(app, at)),
                "close" => Do(() => policy.CloseIt(app, at)),
                "reset" => Do(policy.Reset),
                "tries" => (JsonNode)policy.Tries,
                "turned" => (JsonNode)policy.TurnedBack,
                _ => throw new ArgumentException($"unknown soft op '{op}'"),
            };
            results.Add(result);
        }
        return new JsonObject { ["results"] = results };
    }

    /// <summary>{"try": n, "short": bool}: the wait before Allow on try n, in seconds.</summary>
    private static JsonNode SoftWait(JsonObject request)
    {
        // The flag is static: reset it even when the request is malformed, so
        // it cannot leak into a later command in the same process.
        SoftOverlayPolicy.UseShortTimers = (bool?)request["short"] ?? false;
        try
        {
            var seconds = SoftOverlayPolicy.AllowWait((int)request["try"]!).TotalSeconds;
            return new JsonObject { ["seconds"] = seconds };
        }
        finally
        {
            SoftOverlayPolicy.UseShortTimers = false;
        }
    }

    /// <summary>
    /// {"try": n, "app", "ends": local ISO time, "intention", "allow_left": seconds}:
    /// every piece of the notice's wording for that try.
    /// </summary>
    private static JsonNode SoftCopy(JsonObject request)
    {
        var n = (int)request["try"]!;
        var app = (string?)request["app"] ?? "Discord";
        var ends = DateTime.Parse((string?)request["ends"] ?? "2026-09-28T17:45:00", CultureInfo.InvariantCulture);
        var plan = SoftOverlayCopy.Plan((string?)request["intention"]);
        var sentence = SoftOverlayCopy.Sentence(app, ends);
        return new JsonObject
        {
            ["sentence"] = sentence,
            ["try_line"] = SoftOverlayCopy.TryLine(n),
            ["shows_try_line"] = SoftOverlayCopy.ShowsTryLine(n),
            ["plan"] = plan,
            ["headline"] = SoftOverlayCopy.Headline(plan, sentence),
            ["eyebrow"] = SoftOverlayCopy.Eyebrow(plan.Length > 0, isWebsite: false),
            ["eyebrow_no_plan"] = SoftOverlayCopy.Eyebrow(false, isWebsite: false),
            ["website_eyebrow"] = SoftOverlayCopy.Eyebrow(plan.Length > 0, isWebsite: true),
            ["allow_label"] = SoftOverlayCopy.AllowLabel(TimeSpan.FromSeconds((double?)request["allow_left"] ?? 0)),
            ["lock_wait"] = SoftOverlayCopy.LockWait(TimeSpan.FromSeconds((double?)request["lock_left"] ?? 0.9), reducedMotion: false),
            ["lock_wait_reduced"] = SoftOverlayCopy.LockWait(TimeSpan.FromSeconds((double?)request["lock_left"] ?? 0.9), reducedMotion: true),
            ["unlocked"] = SoftOverlayCopy.Unlocked,
            ["input_lock_ms"] = SoftOverlayPolicy.InputLock.TotalMilliseconds,
            ["clock"] = SoftOverlayCopy.Clock(TimeSpan.FromSeconds((double?)request["remaining"] ?? 890)),
            ["close_note"] = SoftOverlayCopy.CloseNote,
            ["website_note"] = SoftOverlayCopy.WebsiteNote,
        };
    }

    /// <summary>{"inputs": [...]} -> {"hosts": [...], "keywords": [...]}, null where the input is not a site.</summary>
    private static JsonNode SiteNormalize(JsonObject request)
    {
        var hosts = request["inputs"]!.AsArray().Select(x => WebsiteTitleMatch.Normalize((string?)x)).ToList();
        return new JsonObject
        {
            ["hosts"] = new JsonArray(hosts.Select(h => (JsonNode?)h).ToArray()),
            ["keywords"] = new JsonArray(hosts.Select(h => (JsonNode?)(h is null ? null : WebsiteTitleMatch.Keyword(h))).ToArray()),
        };
    }

    /// <summary>
    /// {"settings"} -> the active profile's websites as loaded, a duplicate's,
    /// a new profile's started from them, and whether editing the duplicate
    /// left the original alone (F10 interim, profiles F9).
    /// </summary>
    private static JsonNode SiteProfile(JsonObject request)
    {
        var settings = SettingsOf(request);
        var active = settings.ActiveProfile;
        var duplicate = settings.DuplicateProfile(active.Id)!;
        var added = settings.AddProfile("Probe", active.Apps, active.Sites);
        duplicate.Sites.Add("probe.example");
        static JsonArray Of(List<string> sites) => new(sites.Select(x => (JsonNode)x).ToArray());
        return new JsonObject
        {
            ["sites"] = Of(active.Sites),
            ["duplicate"] = Of(duplicate.Sites.Where(x => x != "probe.example").ToList()),
            ["added"] = Of(added.Sites),
            ["independent"] = !active.Sites.Contains("probe.example") && !added.Sites.Contains("probe.example"),
            ["saved"] = JsonSerializer.SerializeToNode(active)!["Sites"]?.DeepClone(),
        };
    }

    /// <summary>
    /// Runs StudyTemplate.Normalize on {"template": {...}} and returns the
    /// template as it came out, with whether anything changed. IsBuiltIn is
    /// read first, as a caller that runs before Normalize would.
    /// </summary>
    private static JsonNode TemplateNormalize(JsonObject request)
    {
        var template = request["template"].Deserialize<StudyTemplate>()!;
        var isBuiltInBefore = template.IsBuiltIn;
        var changed = template.Normalize();
        return new JsonObject
        {
            ["is_built_in_before"] = isBuiltInBefore,
            ["template"] = JsonSerializer.SerializeToNode(template),
            ["changed"] = changed,
        };
    }

    private static SprintSchedule ScheduleOf(JsonObject request) =>
        request["schedule"].Deserialize<SprintSchedule>()!;

    /// <summary>A Windows time-zone id, e.g. "Eastern Standard Time", so the test doesn't depend on this PC's zone.</summary>
    private static TimeZoneInfo ZoneOf(JsonObject request) =>
        TimeZoneInfo.FindSystemTimeZoneById((string)request["zone"]!);

    /// <summary>"2026-09-28T21:00:00Z" as a DateTime with Kind = Utc.</summary>
    private static DateTime Utc(string text) =>
        DateTime.Parse(text, CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);

    /// <summary>
    /// {"settings": iso|null, "record": raw registry text|null, "now": iso} ->
    /// {"started": bool, "start": iso, "access": bool}: AppSettings.EnsureTrialStarted
    /// with the record read the way TrialRecord reads it, then HasAccessAt(now).
    /// </summary>
    private static JsonNode TrialEnsure(JsonObject request)
    {
        var now = Utc((string)request["now"]!);
        var settings = new AppSettings
        {
            TrialStartedUtc = request["settings"] is { } s ? Utc((string)s!) : null,
        };
        var started = settings.EnsureTrialStarted(TrialStart.Parse((string?)request["record"]), now);
        return new JsonObject
        {
            ["started"] = started,
            ["start"] = Iso(settings.TrialStartedUtc),
            ["access"] = settings.HasAccessAt(now),
        };
    }

    private static JsonNode? Iso(DateTime? utc) =>
        utc is { } t ? JsonValue.Create(t.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)) : null;

    /// <summary>{"schedule", "date": "yyyy-MM-dd" (local), "zone"} -> {"utc": the start that day, or null}.</summary>
    private static JsonNode ScheduleStartOn(JsonObject request) => new JsonObject
    {
        ["utc"] = Iso(ScheduleMatcher.StartOnDateUtc(ScheduleOf(request),
            DateTime.Parse((string)request["date"]!, CultureInfo.InvariantCulture), ZoneOf(request))),
    };

    /// <summary>{"schedule", "after": UTC, "zone"} -> {"utc": the first start strictly after, or null}.</summary>
    private static JsonNode ScheduleNext(JsonObject request) => new JsonObject
    {
        ["utc"] = Iso(ScheduleMatcher.NextStartUtc(ScheduleOf(request),
            Utc((string)request["after"]!), ZoneOf(request))),
    };

    /// <summary>{"schedule", "from": UTC, "to": UTC, "zone"} -> {"utc": [every start in (from, to]]}.</summary>
    private static JsonNode ScheduleBetween(JsonObject request)
    {
        var starts = ScheduleMatcher.StartsBetweenUtc(ScheduleOf(request),
            Utc((string)request["from"]!), Utc((string)request["to"]!), ZoneOf(request));
        return new JsonObject { ["utc"] = new JsonArray(starts.Select(s => Iso(s)).ToArray()) };
    }

    /// <summary>
    /// Skips each local date in "skip" in turn, then answers IsSkipped for each
    /// date in "query", with the remembered dates as they came out. With
    /// "roundtrip": true the schedule goes through JSON between the two, as it
    /// would through the settings file; "stored" is what the file would hold.
    /// With "kind": "local" each date is handed over as Kind=Local, the way
    /// Today's Skip today (and DateTime.Today) hands it over.
    /// </summary>
    private static JsonNode ScheduleSkip(JsonObject request)
    {
        var schedule = ScheduleOf(request);
        var kind = (string?)request["kind"] == "local" ? DateTimeKind.Local : DateTimeKind.Unspecified;
        foreach (var d in request["skip"]!.AsArray())
            schedule.Skip(DateTime.SpecifyKind(DateTime.Parse((string)d!, CultureInfo.InvariantCulture), kind));

        var stored = JsonSerializer.SerializeToNode(schedule)!["SkippedDatesLocal"]!.AsArray()
            .Select(d => (JsonNode)(string)d!).ToArray();
        if ((bool?)request["roundtrip"] == true)
            schedule = JsonSerializer.Deserialize<SprintSchedule>(JsonSerializer.Serialize(schedule))!;

        var queries = request["query"]!.AsArray()
            .Select(d => (JsonNode)schedule.IsSkipped(DateTime.Parse((string)d!, CultureInfo.InvariantCulture)))
            .ToArray();
        return new JsonObject
        {
            ["skipped"] = new JsonArray(schedule.SkippedDatesLocal
                .Select(d => (JsonNode)d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToArray()),
            ["stored"] = new JsonArray(stored),
            ["is_skipped"] = new JsonArray(queries),
        };
    }

    /// <summary>Runs SprintSchedule.Normalize, like TemplateNormalize.</summary>
    private static JsonNode ScheduleNormalize(JsonObject request)
    {
        var schedule = ScheduleOf(request);
        var changed = schedule.Normalize();
        return new JsonObject
        {
            ["schedule"] = JsonSerializer.SerializeToNode(schedule),
            ["changed"] = changed,
        };
    }

    /// <summary>
    /// {"schedules": [...], "zone", "last": UTC, "now": UTC, "shown": ["id@start", ...], "short": bool}
    /// -> {"actions": [{"kind", "id", "start"}]}: one scheduler tick, oldest first.
    /// </summary>
    private static JsonNode ScheduleDecide(JsonObject request)
    {
        // Static, like SoftWait's flag: reset even when the request is malformed.
        SchedulePlanner.UseShortSchedules = (bool?)request["short"] ?? false;
        try
        {
            var schedules = request["schedules"].Deserialize<List<SprintSchedule>>()!;
            var shown = request["shown"]!.AsArray().Select(x => (string)x!).ToHashSet(StringComparer.Ordinal);
            var actions = SchedulePlanner.Decide(schedules, Utc((string)request["last"]!),
                Utc((string)request["now"]!), ZoneOf(request), shown);
            return new JsonObject
            {
                ["actions"] = new JsonArray(actions.Select(a => (JsonNode)new JsonObject
                {
                    ["kind"] = a.Kind.ToString(), ["id"] = a.Schedule.Id, ["start"] = Iso(a.StartUtc),
                }).ToArray()),
            };
        }
        finally
        {
            SchedulePlanner.UseShortSchedules = false;
        }
    }

    /// <summary>
    /// {"short": bool} -> {"lead", "late", "on_time", "tick"}: the heads-up lead,
    /// the late window, how late still counts as on time, and the tick, in seconds.
    /// </summary>
    private static JsonNode ScheduleWindows(JsonObject request)
    {
        // Static, like SoftWait's flag: reset even when the request is malformed.
        SchedulePlanner.UseShortSchedules = (bool?)request["short"] ?? false;
        try
        {
            return new JsonObject
            {
                ["lead"] = (int)SchedulePlanner.HeadsUpLead.TotalSeconds,
                ["late"] = (int)SchedulePlanner.LateWindow.TotalSeconds,
                ["on_time"] = (int)SchedulePlanner.OnTime.TotalSeconds,
                ["tick"] = (int)SchedulePlanner.TickInterval.TotalSeconds,
            };
        }
        finally
        {
            SchedulePlanner.UseShortSchedules = false;
        }
    }

    /// <summary>{"start": UTC, "now": UTC, "short": bool} -> {"expired"}: whether a card for that start has gone stale.</summary>
    private static JsonNode ScheduleCardExpired(JsonObject request)
    {
        // Static, like SoftWait's flag: reset even when the request is malformed.
        SchedulePlanner.UseShortSchedules = (bool?)request["short"] ?? false;
        try
        {
            return new JsonObject
            {
                ["expired"] = SchedulePlanner.CardHasExpired(Utc((string)request["start"]!), Utc((string)request["now"]!)),
            };
        }
        finally
        {
            SchedulePlanner.UseShortSchedules = false;
        }
    }

    /// <summary>{"settings": {...}} as the settings file holds it, with profiles settled as startup does first.</summary>
    private static AppSettings SettingsOf(JsonObject request)
    {
        var settings = request["settings"].Deserialize<AppSettings>() ?? new AppSettings();
        settings.EnsureProfiles();
        return settings;
    }

    private static JsonArray Names(AppSettings s) =>
        new(s.Templates.Select(t => (JsonNode)t.Name).ToArray());

    private static JsonArray ScheduleIds(AppSettings s) =>
        new(s.Schedules.Select(x => (JsonNode)x.Id).ToArray());

    /// <summary>
    /// Runs EnsureTemplates twice, as two launches would, and returns what
    /// each reported, the lists as they came out, and the settings as a save
    /// would write them.
    /// </summary>
    private static JsonNode SettingsEnsureTemplates(JsonObject request)
    {
        var settings = SettingsOf(request);
        var first = settings.EnsureTemplates();
        var second = settings.EnsureTemplates();
        return new JsonObject
        {
            ["changed_first"] = first,
            ["changed_second"] = second,
            ["seeded"] = settings.TemplatesSeeded,
            ["templates"] = Names(settings),
            ["raw_templates"] = JsonSerializer.SerializeToNode(settings.Templates),
            ["schedules"] = ScheduleIds(settings),
            ["raw_schedules"] = JsonSerializer.SerializeToNode(settings.Schedules),
            ["saved"] = JsonSerializer.SerializeToNode(settings),
        };
    }

    /// <summary>{"settings", "id"} -> the schedules that start it, then what DeleteTemplate left.</summary>
    private static JsonNode SettingsDeleteTemplate(JsonObject request)
    {
        var settings = SettingsOf(request);
        var id = (string)request["id"]!;
        var usedBy = new JsonArray(settings.SchedulesUsing(id).Select(x => (JsonNode)x.Id).ToArray());
        var removed = settings.DeleteTemplate(id);
        return new JsonObject
        {
            ["used_by"] = usedBy,
            ["removed"] = removed,
            ["templates"] = Names(settings),
            ["schedules"] = ScheduleIds(settings),
        };
    }

    /// <summary>{"settings"} -> how many built-ins RestoreBuiltInTemplates added, and the names after.</summary>
    private static JsonNode SettingsRestore(JsonObject request)
    {
        var settings = SettingsOf(request);
        var added = settings.RestoreBuiltInTemplates();
        return new JsonObject { ["added"] = added, ["templates"] = Names(settings) };
    }

    /// <summary>{"settings", "template_id"} -> the name of the profile that template runs with.</summary>
    private static JsonNode SettingsProfileFor(JsonObject request)
    {
        var settings = SettingsOf(request);
        var template = settings.FindTemplate((string)request["template_id"]!)!;
        return new JsonObject { ["profile"] = settings.ProfileFor(template).Name };
    }

    /// <summary>
    /// DiagnosticsService.Build on {"settings", "log_dir"?, "log_lines"?, "secrets"?, "environment"?:
    /// {"version", "windows", "runtime"}}. Without "environment" the real one for this PC is used.
    /// </summary>
    /// <summary>One FeedbackDraft edited step by step; answers what Send would post after each.</summary>
    private static JsonNode Feedback(JsonObject request)
    {
        var draft = new FeedbackDraft();
        var payloads = new JsonArray();
        foreach (var step in request["steps"]!.AsArray().Select(s => s!.AsObject()))
        {
            if ((string?)step["description"] is { } description) draft.Description = description;
            if ((string?)step["diagnostics"] is { } diagnostics) draft.Diagnostics = diagnostics;
            if ((bool?)step["include"] is { } include) draft.IncludeDiagnostics = include;
            payloads.Add(JsonSerializer.SerializeToNode(draft.Payload("1.2.3", "Windows 10.0")));
        }
        return new JsonObject { ["payloads"] = payloads };
    }

    private static JsonNode Diagnostics(JsonObject request)
    {
        var settings = SettingsOf(request);
        var env = request["environment"] is JsonObject e
            ? new DiagnosticsEnvironment((string)e["version"]!, (string)e["windows"]!, (string)e["runtime"]!)
            : DiagnosticsEnvironment.Current((string?)request["version"] ?? "9.9.9");
        var lines = request["log_dir"] is { } dir
            ? DiagnosticsService.ReadRecentLog((string)dir!)
            : (request["log_lines"]?.AsArray().Select(x => (string)x!).ToList() ?? new List<string>());
        var secrets = request["secrets"]?.AsArray().Select(x => (string?)x).ToArray() ?? Array.Empty<string?>();
        return new JsonObject
        {
            ["text"] = DiagnosticsService.Build(settings, env, lines, secrets),
            ["os_build"] = Environment.OSVersion.Version.Build,
            ["runtime"] = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
        };
    }

    /// <summary>
    /// Every text setting filled with a marker, then built: proves which ones the
    /// bundle shows. Answers {"text", "markers": {name: marker}, "allowed": [name]}.
    /// </summary>
    private static JsonNode DiagnosticsSeeded(JsonObject request)
    {
        var settings = new AppSettings();
        var markers = new JsonObject();
        foreach (var p in typeof(AppSettings).GetProperties()
                     .Where(p => p.PropertyType == typeof(string) && p.CanWrite && p.CanRead
                                 && p.GetCustomAttributes(typeof(System.Text.Json.Serialization.JsonIgnoreAttribute), true).Length == 0))
        {
            var marker = "MARKER" + p.Name.ToUpperInvariant() + "ZZ";
            p.SetValue(settings, marker);
            markers[p.Name] = marker;
        }
        var env = new DiagnosticsEnvironment("1.2.3", "Windows 10.0, build 1", ".NET 8");
        return new JsonObject
        {
            ["text"] = DiagnosticsService.Build(settings, env, Array.Empty<string>()),
            ["markers"] = markers,
            ["allowed"] = new JsonArray(DiagnosticsService.AllowedTextSettings.Select(a => (JsonNode)a).ToArray()),
        };
    }

    /// <summary>{"settings", "wanted", "except_id"?} -> the name UniqueTemplateName hands back.</summary>
    private static JsonNode SettingsUniqueTemplateName(JsonObject request)
    {
        var settings = SettingsOf(request);
        var except = settings.FindTemplate((string?)request["except_id"]);
        return new JsonObject { ["name"] = settings.UniqueTemplateName((string)request["wanted"]!, except) };
    }

    /// <summary>
    /// {"sessions": [...] as the settings file holds them, "now": local ISO time}
    /// -> HistoryStats.ForWeek's Week, field by field.
    /// </summary>
    private static JsonNode HistoryWeek(JsonObject request) =>
        JsonSerializer.SerializeToNode(HistoryStats.ForWeek(
            request["sessions"].Deserialize<List<FocusSession>>()!,
            DateTime.Parse((string)request["now"]!, CultureInfo.InvariantCulture)))!;

    /// <summary>
    /// {"step": "launch" | "sprint-end", "now", "settings"} -> {"Newly", "Records"}:
    /// what Milestones.Seed and Milestones.Record leave behind for the card and History.
    /// </summary>
    private static JsonNode MilestonesStep(JsonObject request)
    {
        var settings = request["settings"].Deserialize<AppSettings>()!;
        var now = DateTime.Parse((string)request["now"]!, CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);

        var newly = new List<string>();
        if ((string)request["step"]! == "launch")
            Milestones.Seed(settings, now);
        else
            newly = Milestones.Record(settings, now).Select(r => r.Id).ToList();

        return JsonSerializer.SerializeToNode(new { Newly = newly, Records = settings.EarnedMilestones })!;
    }

    /// <summary>{"args": [...]} -> {"found", "id"}: what StartSprintArg.TryFind reads from a command line.</summary>
    private static JsonNode StartArg(JsonObject request)
    {
        var args = request["args"]!.AsArray().Select(a => (string)a!).ToArray();
        var found = StartSprintArg.TryFind(args, out var id);
        return new JsonObject { ["found"] = found, ["id"] = id };
    }

    private static JsonNode UpdateRules(JsonObject r) => new JsonObject
    {
        ["due"] = UpdatePolicy.IsCheckDue((bool?)r["enabled"] ?? true, (bool?)r["installed"] ?? true,
            Epoch, r["last"] is { } last ? Epoch.AddSeconds((double)last) : null,
            Epoch.AddSeconds((double?)r["now"] ?? 0)),
        ["apply"] = UpdatePolicy.CanApply(r["activity"]?.Deserialize<UpdateActivity>() ?? new()),
    };

    private static JsonNode UpdateCard(JsonObject r)
    {
        var settings = r["settings"].Deserialize<AppSettings>()!;
        var card = new WhatsNewAnnouncement(settings, (string)r["current"]!);
        if ((bool?)r["dismiss"] == true) card.Dismiss(settings);
        return JsonSerializer.SerializeToNode(new
        {
            visible = card.Visible, title = card.Title, lines = card.Lines, settings = settings.Clone(),
        })!;
    }

    private static async Task<JsonNode> UpdateCoordination(JsonObject r)
    {
        var settings = r["settings"]?.Deserialize<AppSettings>() ?? new();
        var service = new ProbeUpdates
        {
            IsSupported = (bool?)r["installed"] ?? true,
            Fail = (bool?)r["fail"] ?? false,
            EmptySecond = (bool?)r["emptySecond"] ?? false,
        };
        var focus = (bool?)r["focus"] ?? false;
        var notices = new List<string>();
        var duringFocus = 0;
        var coordinator = new UpdateCoordinator(settings, service, () => { },
            () => new UpdateActivity(SprintRunning: focus), message =>
            {
                if (focus) duringFocus++;
                if (!NotificationPolicy.ShouldShow(NotificationKind.UpdateReady, settings, focus)) return false;
                notices.Add(message);
                return true;
            }, Epoch);
        foreach (var tick in r["ticks"]!.AsArray())
        {
            await coordinator.TickAsync(Epoch.AddSeconds((double)tick!));
            if ((double)tick! >= 60) focus = false;
        }
        return JsonSerializer.SerializeToNode(new
        {
            checks = service.Checks, notices, noticesDuringFocus = duringFocus,
            settings = settings.Clone(), ready = service.UpdateReady,
        })!;
    }

    private sealed class ProbeUpdates : IUpdateService
    {
        public bool IsSupported { get; init; } = true;
        public bool Fail { get; init; }
        public bool EmptySecond { get; init; }
        public int Checks { get; private set; }
        public string CurrentVersion => "1.0.10";
        public bool UpdateReady { get; private set; }
        public string? PendingVersion => UpdateReady ? "1.0.11" : null;
        public string? PendingReleaseNotes => UpdateReady ? "- Quiet updates" : null;
        public Task<string?> CheckAndDownloadAsync()
        {
            Checks++;
            if (Fail) throw new IOException("offline");
            if (EmptySecond && Checks > 1) return Task.FromResult<string?>(null);
            UpdateReady = true;
            return Task.FromResult(PendingVersion);
        }
    }

    private static JsonNode? Do(Action action)
    {
        action();
        return null;
    }

    /// <summary>Feeds a sprint's distractions to StoppedApps and returns the card's list (#349).</summary>
    private static JsonNode StoppedAppsList(JsonObject request)
    {
        var stopped = new StoppedApps();
        foreach (var step in request["steps"]!.AsArray())
            stopped.Record((string?)step!["app"], (bool)step["closed"]!);
        if (request["clear"] is { } clear && (bool)clear) stopped.Clear();
        return new JsonObject { ["any"] = stopped.Any, ["title"] = stopped.Title, ["text"] = stopped.Text };
    }

    private static JsonNode TodayCopyProbe(JsonObject request)
    {
        // Times follow the customer's culture; the probe pins one so the wording is checkable.
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        var at = DateTime.Parse((string?)request["at"] ?? "2026-11-12T22:49:00", CultureInfo.InvariantCulture);
        var start = DateTime.Parse((string?)request["start"] ?? "2026-11-12T22:04:00", CultureInfo.InvariantCulture);
        return new JsonObject
        {
            ["time"] = TodayCopy.Time(at),
            ["ends_at"] = TodayCopy.EndsAt(at),
            ["panel_ends_at"] = TodayCopy.PanelEndsAt(at),
            ["until"] = TodayCopy.Until(at),
            ["blocklist"] = TodayCopy.BlocklistLine((string?)request["name"] ?? "Default", (int?)request["apps"] ?? 3),
            ["today_facts"] = TodayCopy.TodayFacts((int?)request["sprints"] ?? 0, (int?)request["minutes"] ?? 0),
            ["streak"] = TodayCopy.Streak((int?)request["streak"] ?? 0),
            ["streak_day"] = TodayCopy.StreakDay((int?)request["streak"] ?? 0),
            ["momentum_change"] = TodayCopy.MomentumChange((int?)request["delta"] ?? 0, (int?)request["from"] ?? 0),
            ["minutes_focused"] = TodayCopy.MinutesFocused((int?)request["minutes"] ?? 0),
            ["result_facts"] = TodayCopy.ResultFacts(Enum.Parse<ShieldLevel>((string?)request["shield"] ?? "Firm"), start, at),
            ["distractions"] = TodayCopy.Distractions((int?)request["closed"] ?? 0, (int?)request["nudges"] ?? 0,
                (int?)request["blocks"] ?? 0),
            ["blocked_so_far"] = TodayCopy.BlockedSoFar((int?)request["blocks"] ?? 0),
            ["app_names"] = TodayCopy.AppNames((request["names"]?.AsArray() ?? new JsonArray()).Select(n => (string)n!)),
        };
    }

    private static JsonNode TodayUpNext(JsonObject request)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        var now = DateTime.Parse((string)request["now"]!, CultureInfo.InvariantCulture);
        TodayCopy.ScheduledStart? schedule = request["schedule"] is JsonObject s
            ? new TodayCopy.ScheduledStart(DateTime.Parse((string)s["start"]!, CultureInfo.InvariantCulture),
                (string)s["name"]!, (int)s["minutes"]!, Enum.Parse<ShieldLevel>((string)s["shield"]!))
            : null;
        var line = TodayCopy.UpNext(now, schedule, (bool?)request["sleep"] ?? false,
            TimeSpan.Parse((string?)request["sleep_start"] ?? "22:30", CultureInfo.InvariantCulture),
            TimeSpan.Parse((string?)request["sleep_end"] ?? "06:30", CultureInfo.InvariantCulture));
        return line is { } l ? new JsonObject { ["when"] = l.When, ["what"] = l.What } : new JsonObject { ["none"] = true };
    }

    // ---- the settings store (overhaul item 4) ----

    /// <summary>
    /// Runs a list of steps against a real SettingsService in a temp folder
    /// and reports what each one saw. MomentumScore is the marker: a test
    /// saves 1, 2, 3 and asks which one came back.
    /// </summary>
    private static JsonNode SettingsStore(JsonObject request)
    {
        var dir = Path.Combine(Path.GetTempPath(), "basalt-probe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var seen = new JsonArray();
        try
        {
            var service = new SettingsService(dir);
            var settings = new AppSettings();
            foreach (var node in request["steps"]!.AsArray())
            {
                var step = node!.AsObject();
                var what = (string)step["do"]!;
                var result = new JsonObject { ["do"] = what };
                switch (what)
                {
                    case "save":
                        settings.MomentumScore = (double)step["momentum"]!;
                        if (step.ContainsKey("key"))
                        {
                            settings.LicenseKey = (string)step["key"]!;
                            settings.IsPro = (string?)step["status"] == "active";
                            settings.LicenseStatus = (string?)step["status"] ?? "";
                        }
                        service.Save(settings);
                        break;
                    case "reopen":
                        // A new process: a new service over the same folder.
                        service = new SettingsService(dir);
                        settings = service.Load();
                        result["outcome"] = service.LastLoad.Outcome.ToString();
                        result["momentum"] = settings.MomentumScore;
                        result["key"] = settings.LicenseKey;
                        result["isPro"] = settings.IsPro;
                        result["kept"] = service.LastLoad.KeptUnreadableFile is { } kept && File.Exists(kept);
                        result["restoredWritten"] = service.LastLoad.RestoredCopyWrittenUtc is not null;
                        result["needsNotice"] = service.LastLoad.NeedsNotice;
                        break;
                    case "damage":
                    {
                        var target = (string?)step["file"] switch
                        {
                            "bak" => service.LastSavePath,
                            _ => service.SettingsPath,
                        };
                        Damage(target, (string)step["how"]!);
                        break;
                    }
                    case "damage-backups":
                        foreach (var file in Directory.GetFiles(service.BackupDirectory))
                            Damage(file, (string)step["how"]!);
                        break;
                    case "delete":
                        File.Delete(service.SettingsPath);
                        break;
                    case "age-backups":
                    {
                        // Pretend every daily backup was made `days` earlier, so
                        // the next save makes a new one for "today".
                        var days = (int)step["days"]!;
                        foreach (var file in Directory.GetFiles(service.BackupDirectory, "settings-*.json")
                                     .OrderBy(f => f, StringComparer.Ordinal).ToList())
                        {
                            var stamp = Path.GetFileNameWithoutExtension(file)["settings-".Length..];
                            var date = DateTime.ParseExact(stamp, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddDays(-days);
                            File.Move(file, Path.Combine(service.BackupDirectory, $"settings-{date:yyyy-MM-dd}.json"), overwrite: true);
                        }
                        // The service only looks once per day; a new one looks again.
                        service = new SettingsService(dir);
                        settings = service.Load();
                        break;
                    }
                    case "reset":
                        service.Reset();
                        break;
                    case "purge":
                        result["gone"] = service.PurgeEverything();
                        break;
                    case "purge-while-open":
                    {
                        // Another program (antivirus, sync) has the file open.
                        using var held = new FileStream(service.SettingsPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                        result["gone"] = service.PurgeEverything();
                        break;
                    }
                    case "restore":
                    {
                        var backups = service.ListBackups();
                        var pick = (string)step["which"]! == "last-save"
                            ? backups.FirstOrDefault(b => b.IsLastSave)
                            : backups.Where(b => !b.IsLastSave).OrderBy(b => b.WrittenUtc).FirstOrDefault();
                        result["found"] = pick is not null;
                        if (pick is not null)
                        {
                            result["ok"] = service.TryRestore(pick.Path, out var error);
                            result["error"] = error;
                        }
                        break;
                    }
                    case "restore-path":
                        result["ok"] = service.TryRestore(Path.Combine(dir, (string)step["name"]!), out var why);
                        result["error"] = why;
                        break;
                    default:
                        throw new ArgumentException($"unknown settings-store step '{what}'");
                }

                result["files"] = new JsonArray(Directory.GetFiles(dir).Select(Path.GetFileName)
                    .OrderBy(n => n, StringComparer.Ordinal).Select(n => (JsonNode?)JsonValue.Create(n)).ToArray());
                result["dailyBackups"] = Directory.Exists(service.BackupDirectory)
                    ? Directory.GetFiles(service.BackupDirectory).Length
                    : 0;
                result["listed"] = service.ListBackups().Count;
                seen.Add(result);
            }
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* a temp folder; best effort */ }
        }
        return new JsonObject { ["steps"] = seen };
    }

    private static void Damage(string path, string how)
    {
        switch (how)
        {
            case "garbage": File.WriteAllText(path, "this is not a settings file"); break;
            case "empty": File.WriteAllBytes(path, Array.Empty<byte>()); break;
            case "truncate":
            {
                var bytes = File.ReadAllBytes(path);
                File.WriteAllBytes(path, bytes[..(bytes.Length / 2)]);
                break;
            }
            case "no-data":
                File.WriteAllText(path, "{\"Version\":1,\"Protected\":true,\"Entropy\":\"FlowShield.v1\",\"WrittenUtc\":\"\",\"Data\":\"\"}");
                break;
            case "foreign":
                // Valid envelope, bytes DPAPI cannot decrypt: another user's file.
                File.WriteAllText(path, "{\"Version\":1,\"Protected\":true,\"Entropy\":\"FlowShield.v1\",\"WrittenUtc\":\"\",\"Data\":\""
                    + Convert.ToBase64String(new byte[64]) + "\"}");
                break;
            default: throw new ArgumentException($"unknown damage '{how}'");
        }
    }

    private static JsonNode SettingsRecoveryText(JsonObject request)
    {
        var now = DateTime.Parse((string)request["now"]!, CultureInfo.InvariantCulture);
        var written = request["writtenLocal"] is { } w
            ? DateTime.SpecifyKind(DateTime.Parse((string)w!, CultureInfo.InvariantCulture), DateTimeKind.Local).ToUniversalTime()
            : (DateTime?)null;
        var report = new SettingsLoadReport(
            Enum.Parse<SettingsLoadOutcome>((string)request["outcome"]!),
            written,
            (bool?)request["kept"] == true ? "settings.json.corrupt-1" : null);
        var culture = CultureInfo.GetCultureInfo((string?)request["culture"] ?? "en-US");
        var backup = new SettingsBackup("x", written ?? now.ToUniversalTime(), (bool?)request["lastSave"] == true);
        return new JsonObject
        {
            ["needsNotice"] = report.NeedsNotice,
            ["title"] = SettingsRecoveryCopy.Title(report),
            ["body"] = SettingsRecoveryCopy.Body(report, now, culture),
            ["label"] = SettingsRecoveryCopy.BackupLabel(backup, now, culture),
            ["question"] = SettingsRecoveryCopy.RestoreQuestion(backup, now, culture),
        };
    }

    /// <summary>Asks each <c>*AreaCommands</c> method in the partial class, in name order, until one answers.</summary>
    private static JsonNode? RunAreaCommand(string cmd, JsonObject request)
    {
        var handlers = typeof(Commands)
            .GetMethods(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            .Where(m => m.Name.EndsWith("AreaCommands", StringComparison.Ordinal))
            .OrderBy(m => m.Name, StringComparer.Ordinal);
        foreach (var handler in handlers)
        {
            try
            {
                if (handler.Invoke(null, new object[] { cmd, request }) is JsonNode answer) return answer;
            }
            catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is not null)
            {
                // Surface the command's own failure, not reflection's wrapper.
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            }
        }
        return null;
    }
}
