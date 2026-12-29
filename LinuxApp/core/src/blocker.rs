//! Which processes a blocklist entry means, and what to do about one.
//!
//! Deliberately timid. A process that can't be identified with confidence is
//! left alone: missing a distraction costs little, closing the wrong thing
//! costs someone their work.

use std::collections::{HashMap, HashSet};

use serde::{Deserialize, Serialize};

use crate::shield::Shield;

/// How long the warning stands before an app is asked to close.
pub const GRACE_SECONDS: i64 = 10;
/// How long an app has to go after being asked, before it counts as still open.
pub const CLOSE_SECONDS: i64 = 10;

/// An app the user chose, identified by the program files its launcher starts,
/// or by its Flatpak or Snap id.
#[derive(Clone, Debug, Default, PartialEq, Eq, Serialize, Deserialize)]
pub struct BlockedApp {
    pub name: String,
    #[serde(default)]
    pub programs: Vec<String>,
    #[serde(default)]
    pub flatpak: Option<String>,
    #[serde(default)]
    pub snap: Option<String>,
    /// Kept on the list but not blocked for now.
    #[serde(default)]
    pub off: bool,
    /// The launcher's icon name or file.
    #[serde(default)]
    pub icon: String,
}

impl BlockedApp {
    /// Names the app across blocklists, whatever else about the entry changes.
    pub fn key(&self) -> String {
        match (&self.flatpak, &self.snap) {
            (Some(id), _) => format!("flatpak:{id}"),
            (_, Some(id)) => format!("snap:{id}"),
            _ => self.programs.join("|"),
        }
    }

    pub fn same_app(&self, other: &BlockedApp) -> bool {
        self.flatpak == other.flatpak && self.snap == other.snap && self.programs == other.programs
    }

    /// Whether this app is off limits.
    pub fn protected(&self) -> bool {
        self.programs.iter().any(|p| is_protected(p))
            || self.flatpak.as_deref().is_some_and(is_protected_id)
            || self.snap.as_deref().is_some_and(is_protected)
    }
}

/// A running process, as far as it could be identified.
#[derive(Clone, Debug, Default, PartialEq, Eq)]
pub struct Process {
    pub pid: i32,
    pub parent: i32,
    /// With the pid, names one process for good: pids are reused.
    pub start_time: u64,
    /// File name of the program it runs. For a script, the script.
    pub program: String,
    pub flatpak: Option<String>,
    pub snap: Option<String>,
}

/// Never closed, whatever is on the blocklist: the desktop, sound, sign-in,
/// shells, terminals, and tools needed to recover or to work.
const PROTECTED: &[&str] = &[
    // Basalt
    "basalt",
    // system and session
    "systemd",
    "init",
    "login",
    "dbus-daemon",
    "dbus-broker",
    "dbus-broker-launch",
    "sudo",
    "su",
    "polkitd",
    "pkexec",
    "ssh",
    "sshd",
    "ssh-agent",
    "gpg-agent",
    "gnome-keyring-daemon",
    "gnome-keyring-d",
    "kwalletd5",
    "kwalletd6",
    "networkmanager",
    "nm-applet",
    "at-spi-bus-launcher",
    "at-spi2-registryd",
    "orca",
    "ibus-daemon",
    "fcitx5",
    "gvfsd",
    "xdg-desktop-portal",
    // sound and display
    "pipewire",
    "pipewire-pulse",
    "wireplumber",
    "pulseaudio",
    "xorg",
    "x",
    "xwayland",
    "xwayland-satellite",
    // desktops
    "gnome-shell",
    "gnome-session-binary",
    "gnome-session",
    "gdm",
    "gdm3",
    "mutter",
    "gjs",
    "kwin",
    "kwin_x11",
    "kwin_wayland",
    "plasmashell",
    "ksmserver",
    "startplasma-wayland",
    "sddm",
    "cinnamon",
    "cinnamon-session",
    "muffin",
    "nemo-desktop",
    "xfce4-session",
    "xfwm4",
    "xfce4-panel",
    "xfdesktop",
    "mate-session",
    "mate-panel",
    "marco",
    "lxqt-session",
    "lxqt-panel",
    "budgie-panel",
    "sway",
    "hyprland",
    "i3",
    "openbox",
    "lightdm",
    "greetd",
    // files, settings, system monitors, software
    "nautilus",
    "org.gnome.nautilus",
    "nemo",
    "dolphin",
    "thunar",
    "pcmanfm",
    "gnome-control-center",
    "systemsettings",
    "gnome-system-monitor",
    "plasma-systemmonitor",
    "htop",
    "top",
    "btop",
    "flatpak",
    "snap",
    "snapd",
    "apt",
    "dpkg",
    "pacman",
    "dnf",
    "packagekitd",
    "pop-shop",
    // terminals and shells
    "gnome-terminal",
    "gnome-terminal-server",
    "kgx",
    "gnome-console",
    "ptyxis",
    "ptyxis-agent",
    "konsole",
    "xterm",
    "alacritty",
    "kitty",
    "wezterm",
    "wezterm-gui",
    "foot",
    "ghostty",
    "tilix",
    "terminator",
    "xfce4-terminal",
    "tmux",
    "tmux: server",
    "screen",
    "zellij",
    "bash",
    "sh",
    "dash",
    "zsh",
    "fish",
    "nu",
    // developer tools and runtimes
    "code",
    "code-insiders",
    "codium",
    "vscodium",
    "cursor",
    "zed",
    "zed-editor",
    "vim",
    "nvim",
    "emacs",
    "nano",
    "git",
    "make",
    "cargo",
    "rustc",
    "rust-analyzer",
    "gcc",
    "clang",
    "gdb",
    "node",
    "deno",
    "bun",
    "npm",
    "java",
    "dotnet",
    "go",
    "ruby",
    "perl",
    "php",
    "docker",
    "dockerd",
    "containerd",
    "podman",
    "claude",
    "codex",
    "electron",
    "env",
    "wine",
    "wine64",
    "wineserver",
    "wine-preloader",
    "wine64-preloader",
    // Windows. Everything on `AppBlockerService.CriticalProcesses` is here or
    // above; a test holds the two together.
    "flowshield",
    "system",
    "registry",
    "idle",
    "smss",
    "csrss",
    "wininit",
    "winlogon",
    "logonui",
    "lockapp",
    "services",
    "lsass",
    "svchost",
    "dwm",
    "explorer",
    "fontdrvhost",
    "sihost",
    "taskhostw",
    "dllhost",
    "ctfmon",
    "textinputhost",
    "runtimebroker",
    "shellexperiencehost",
    "startmenuexperiencehost",
    "searchhost",
    "audiodg",
    "applicationframehost",
    "taskmgr",
    "mmc",
    "regedit",
    "msiexec",
    "msmpeng",
    "securityhealthsystray",
    "narrator",
    "nvda",
    "magnify",
    "osk",
    "conhost",
    "openconsole",
    "windowsterminal",
    "cmd",
    "powershell",
    "pwsh",
    "wsl",
    "wslhost",
    "msbuild",
    "devenv",
];

const PROTECTED_IDS: &[&str] = &[
    "com.visualstudio.code",
    "com.vscodium.codium",
    "dev.zed.zed",
    "org.gnome.nautilus",
    "org.gnome.console",
    "org.gnome.ptyxis",
    "app.devsuite.ptyxis",
    "org.gnome.settings",
    "org.gnome.systemmonitor",
    "org.kde.konsole",
    "org.kde.dolphin",
    "org.wezfurlong.wezterm",
    "com.github.tchx84.flatseal",
];

/// Programs that run other programs. Seen as themselves they say nothing about
/// which app is running, so they are never matched.
const INTERPRETERS: &[&str] = &[
    "python", "pythonw", "pypy", "perl", "ruby", "gjs", "node", "bash", "sh", "dash",
];

pub fn is_interpreter(program: &str) -> bool {
    let name = program.to_lowercase();
    let stem = name.trim_end_matches(|c: char| c.is_ascii_digit() || c == '.');
    INTERPRETERS.contains(&stem)
}

pub fn is_protected(program: &str) -> bool {
    let name = program.to_lowercase();
    name.is_empty()
        || PROTECTED.contains(&name.as_str())
        || is_interpreter(&name)
        || [
            "cosmic-",
            "systemd-",
            "gsd-",
            "gvfs",
            "xdg-",
            "kded",
            "evolution-",
            "ibus-",
        ]
        .iter()
        .any(|p| name.starts_with(p))
}

fn is_protected_id(id: &str) -> bool {
    let id = id.to_lowercase();
    PROTECTED_IDS.contains(&id.as_str())
        || id.starts_with("com.system76.cosmic")
        || id.starts_with("com.jetbrains.")
}

/// The blocklist entry this process belongs to.
pub fn target<'a>(process: &Process, apps: &'a [BlockedApp]) -> Option<&'a BlockedApp> {
    if process.pid <= 1 {
        return None;
    }
    // A sandboxed process is known by its sandbox id and nothing else: the
    // file names inside belong to the sandbox.
    if let Some(id) = &process.flatpak {
        return (!is_protected_id(id))
            .then(|| {
                apps.iter()
                    .find(|a| !a.off && a.flatpak.as_ref() == Some(id))
            })
            .flatten();
    }
    if let Some(id) = &process.snap {
        return (!is_protected(id))
            .then(|| apps.iter().find(|a| !a.off && a.snap.as_ref() == Some(id)))
            .flatten();
    }
    if is_protected(&process.program) {
        return None;
    }
    apps.iter()
        .filter(|a| a.flatpak.is_none() && a.snap.is_none() && !a.off && !a.protected())
        .find(|a| a.programs.contains(&process.program))
}

/// The processes to signal to close an app: those not started by another process
/// of the same app. The app then takes its own helpers down in order.
pub fn roots(open: &[Process]) -> Vec<Process> {
    open.iter()
        .filter(|p| !open.iter().any(|o| o.pid == p.parent))
        .cloned()
        .collect()
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
enum Step {
    Noticed,
    Warned {
        at: i64,
    },
    Asked {
        at: i64,
    },
    /// Windows only: it ignored the request, so it was ended.
    Ended {
        at: i64,
    },
    LeftOpen,
}

/// How far one running copy of an app has got.
#[derive(Clone, Debug)]
struct Stage {
    step: Step,
    /// The copy's processes, by pid and start time. A copy opened later is not
    /// among them, so it gets a warning and ten seconds of its own.
    known: HashSet<(i32, u64)>,
}

impl Stage {
    fn new(step: Step, open: &[Process]) -> Self {
        Self {
            step,
            known: open.iter().map(|p| (p.pid, p.start_time)).collect(),
        }
    }

    /// The processes of this copy still open, with any it has started since.
    fn still_open(&mut self, open: &[Process]) -> Vec<Process> {
        loop {
            let ours: Vec<_> = open
                .iter()
                .filter(|p| self.known.contains(&(p.pid, p.start_time)))
                .collect();
            let started: Vec<_> = open
                .iter()
                .filter(|p| !self.known.contains(&(p.pid, p.start_time)))
                .filter(|p| ours.iter().any(|o| o.pid == p.parent))
                .map(|p| (p.pid, p.start_time))
                .collect();
            if started.is_empty() {
                return ours.into_iter().cloned().collect();
            }
            self.known.extend(started);
        }
    }
}

/// What a sweep decided. Each names an app by its place in the blocklist.
#[derive(Clone, Debug, PartialEq, Eq)]
pub enum Event {
    /// Soft: say it is open.
    Notice(usize),
    /// Firm and Sealed: say it will be asked to close, and when.
    Warning(usize),
    /// Ask these processes to close.
    Close(usize, Vec<Process>),
    /// End these processes. Only from a `Watch` that ends apps.
    End(usize, Vec<Process>),
    Closed(usize),
    /// It is still open after everything Basalt does about it.
    StillOpen(usize),
}

/// Follows each blocked app through notice, warning and close. One per sprint.
#[derive(Debug, Default)]
pub struct Watch {
    stages: HashMap<String, (String, Stage)>,
    ends_apps: bool,
}

impl Watch {
    /// For Windows, where the close request goes to an app's windows. Any of
    /// its processes may own them, so all are asked. An app that ignores the
    /// request or hides in the tray, as many do, is then ended.
    pub fn that_ends_apps() -> Self {
        Self {
            ends_apps: true,
            ..Self::default()
        }
    }

    /// Seconds left on the warnings that are up, by app name.
    pub fn warnings(&self, now: i64) -> Vec<(String, i64)> {
        let mut list: Vec<_> = self
            .stages
            .values()
            .filter_map(|(name, stage)| match stage.step {
                Step::Warned { at } => Some((name.clone(), (at + GRACE_SECONDS - now).max(0))),
                _ => None,
            })
            .collect();
        list.sort();
        list
    }

    /// The warning for this app is up now. A desktop can take a while to show
    /// one, and the grace period belongs to the person reading it.
    pub fn shown(&mut self, app: &BlockedApp, now: i64) {
        if let Some((_, stage)) = self.stages.get_mut(&app.key())
            && let Step::Warned { at } = &mut stage.step
        {
            *at = now;
        }
    }

    /// The warning for this app could not be shown, so it must not be closed.
    pub fn leave_open(&mut self, app: &BlockedApp) {
        if let Some((_, stage)) = self.stages.get_mut(&app.key()) {
            stage.step = Step::LeftOpen;
        }
    }

    pub fn sweep(
        &mut self,
        now: i64,
        shield: Shield,
        apps: &[BlockedApp],
        running: &[Process],
    ) -> Vec<Event> {
        let mut events = Vec::new();
        for (i, app) in apps.iter().enumerate() {
            let open: Vec<Process> = running
                .iter()
                .filter(|p| target(p, apps).is_some_and(|t| t.same_app(app)))
                .cloned()
                .collect();
            let mut stage = self.stages.remove(&app.key()).map(|s| s.1);
            let ours = stage
                .as_mut()
                .map(|s| s.still_open(&open))
                .unwrap_or_default();
            if ours.is_empty() {
                // Only an app Basalt asked to close was closed by Basalt.
                if stage.is_some_and(|s| matches!(s.step, Step::Asked { .. } | Step::Ended { .. }))
                {
                    events.push(Event::Closed(i));
                }
                stage = None;
            }
            if open.is_empty() {
                continue;
            }
            let mut stage = stage.unwrap_or_else(|| {
                let (event, step) = if shield.closes_apps() {
                    (Event::Warning(i), Step::Warned { at: now })
                } else {
                    (Event::Notice(i), Step::Noticed)
                };
                events.push(event);
                Stage::new(step, &open)
            });
            match stage.step {
                Step::Warned { at } if now - at >= GRACE_SECONDS => {
                    let asked = if self.ends_apps { ours } else { roots(&ours) };
                    events.push(Event::Close(i, asked));
                    stage.step = Step::Asked { at: now };
                }
                Step::Asked { at } if self.ends_apps && now - at >= CLOSE_SECONDS => {
                    events.push(Event::End(i, ours));
                    stage.step = Step::Ended { at: now };
                }
                Step::Asked { at } | Step::Ended { at } if now - at >= CLOSE_SECONDS => {
                    events.push(Event::StillOpen(i));
                    stage.step = Step::LeftOpen;
                }
                _ => {}
            }
            self.stages.insert(app.key(), (app.name.clone(), stage));
        }
        // An app taken off the list mid-warning is not closed.
        self.stages
            .retain(|key, _| apps.iter().any(|a| !a.off && a.key() == *key));
        events
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn app(name: &str, program: &str) -> BlockedApp {
        BlockedApp {
            name: name.into(),
            programs: vec![program.into()],
            ..Default::default()
        }
    }

    fn process(pid: i32, program: &str) -> Process {
        Process {
            pid,
            start_time: 1,
            program: program.into(),
            ..Default::default()
        }
    }

    #[test]
    fn protected_programs_are_never_a_target_even_when_listed() {
        for name in [
            "gnome-shell",
            "cosmic-comp",
            "cosmic-term",
            "systemd",
            "Xwayland",
            "pipewire",
            "bash",
            "python3.12",
            "node",
            "code",
            "basalt",
            "sshd",
            "systemd-logind",
            "gsd-power",
        ] {
            assert_eq!(
                target(&process(50, name), &[app("x", name)]),
                None,
                "{name}"
            );
        }
        assert_eq!(target(&process(1, "steam"), &[app("Steam", "steam")]), None);
    }

    #[test]
    fn a_name_must_match_exactly() {
        let apps = [app("Steam", "steam")];
        assert!(target(&process(9, "steam"), &apps).is_some());
        assert!(target(&process(9, "steam-devices"), &apps).is_none());
        assert!(target(&process(9, "Steam"), &apps).is_none());
        assert!(target(&process(9, ""), &apps).is_none());
    }

    #[test]
    fn a_sandboxed_app_is_known_only_by_its_id() {
        let flatpak = BlockedApp {
            name: "Discord".into(),
            flatpak: Some("com.discordapp.Discord".into()),
            ..Default::default()
        };
        let mut p = process(9, "Discord");
        let apps = [app("Other", "Discord"), flatpak];
        p.flatpak = Some("com.discordapp.Discord".into());
        assert_eq!(target(&p, &apps).unwrap().name, "Discord");
        p.flatpak = Some("org.example.Unrelated".into());
        assert_eq!(target(&p, &apps), None);
    }

    #[test]
    fn soft_says_so_once_and_closes_nothing() {
        let (mut w, apps, open) = (
            Watch::default(),
            [app("Steam", "steam")],
            [process(9, "steam")],
        );
        assert_eq!(w.sweep(0, Shield::Soft, &apps, &open), [Event::Notice(0)]);
        for t in 1..200 {
            assert!(w.sweep(t, Shield::Soft, &apps, &open).is_empty());
        }
    }

    #[test]
    fn firm_warns_for_the_whole_grace_period_before_asking() {
        let (mut w, apps, open) = (
            Watch::default(),
            [app("Steam", "steam")],
            [process(9, "steam")],
        );
        assert_eq!(w.sweep(0, Shield::Firm, &apps, &open), [Event::Warning(0)]);
        assert_eq!(w.warnings(4), [("Steam".to_owned(), 6)]);
        assert!(w.sweep(9, Shield::Firm, &apps, &open).is_empty());
        assert_eq!(
            w.sweep(10, Shield::Firm, &apps, &open),
            [Event::Close(0, open.to_vec())]
        );
        assert_eq!(w.sweep(12, Shield::Firm, &apps, &[]), [Event::Closed(0)]);
        // Opened again: a fresh warning, never an instant close.
        assert_eq!(w.sweep(14, Shield::Firm, &apps, &open), [Event::Warning(0)]);
    }

    #[test]
    fn an_app_that_stays_open_is_reported_once_and_not_forced() {
        let (mut w, apps, open) = (
            Watch::default(),
            [app("Steam", "steam")],
            [process(9, "steam")],
        );
        for t in [0, 10] {
            w.sweep(t, Shield::Sealed, &apps, &open);
        }
        assert_eq!(
            w.sweep(20, Shield::Sealed, &apps, &open),
            [Event::StillOpen(0)]
        );
        for t in 21..200 {
            assert!(w.sweep(t, Shield::Sealed, &apps, &open).is_empty());
        }
    }

    #[test]
    fn on_windows_an_app_that_ignores_the_request_is_ended_then_reported() {
        let helper = Process {
            parent: 9,
            ..process(10, "steam")
        };
        let (mut w, apps) = (Watch::that_ends_apps(), [app("Steam", "steam")]);
        let open = [process(9, "steam"), helper];
        assert_eq!(w.sweep(0, Shield::Firm, &apps, &open), [Event::Warning(0)]);
        assert!(w.sweep(9, Shield::Firm, &apps, &open).is_empty());
        let (close, end) = (Event::Close(0, open.to_vec()), Event::End(0, open.to_vec()));
        assert_eq!(w.sweep(10, Shield::Firm, &apps, &open), [close]);
        assert!(w.sweep(19, Shield::Firm, &apps, &open).is_empty());
        assert_eq!(w.sweep(20, Shield::Firm, &apps, &open), [end]);
        assert_eq!(
            w.sweep(30, Shield::Firm, &apps, &open),
            [Event::StillOpen(0)]
        );
        for t in 31..200 {
            assert!(w.sweep(t, Shield::Firm, &apps, &open).is_empty());
        }
    }

    #[test]
    fn everything_the_windows_app_never_closes_is_protected() {
        let source = include_str!("../../../DesktopApp/Services/AppBlockerService.cs");
        let list = source.split_once("CriticalProcesses = new").unwrap().1;
        let list = list.split_once("};").unwrap().0;
        let names: Vec<_> = list
            .lines()
            .filter_map(|l| l.split("//").next())
            .flat_map(|l| l.split('"').skip(1).step_by(2))
            .collect();
        assert!(names.len() > 30);
        for name in names {
            assert!(is_protected(name), "{name}");
        }
    }

    #[test]
    fn an_app_the_user_closed_during_the_warning_is_not_claimed() {
        let (mut w, apps) = (Watch::default(), [app("Steam", "steam")]);
        w.sweep(0, Shield::Firm, &apps, &[process(9, "steam")]);
        assert!(w.sweep(2, Shield::Firm, &apps, &[]).is_empty());
    }

    #[test]
    fn an_app_whose_warning_could_not_be_shown_is_never_closed() {
        let (mut w, apps, open) = (
            Watch::default(),
            [app("Steam", "steam")],
            [process(9, "steam")],
        );
        w.sweep(0, Shield::Firm, &apps, &open);
        w.leave_open(&apps[0]);
        for t in 1..200 {
            assert!(w.sweep(t, Shield::Firm, &apps, &open).is_empty());
        }
    }

    #[test]
    fn an_app_taken_off_the_list_during_the_warning_is_not_closed() {
        let (mut w, apps, open) = (
            Watch::default(),
            [app("Steam", "steam")],
            [process(9, "steam")],
        );
        w.sweep(0, Shield::Firm, &apps, &open);
        assert!(w.sweep(12, Shield::Firm, &[], &open).is_empty());
        assert_eq!(w.sweep(14, Shield::Firm, &apps, &open), [Event::Warning(0)]);
    }

    #[test]
    fn only_the_top_process_of_an_app_is_signalled() {
        let child = Process {
            parent: 9,
            ..process(10, "steam")
        };
        assert_eq!(roots(&[process(9, "steam"), child]), [process(9, "steam")]);
    }

    #[test]
    fn a_copy_opened_as_the_first_one_closes_gets_its_own_warning() {
        let (mut w, apps) = (Watch::default(), [app("Steam", "steam")]);
        let (first, second) = ([process(9, "steam")], [process(20, "steam")]);
        w.sweep(0, Shield::Firm, &apps, &first);
        w.sweep(10, Shield::Firm, &apps, &first);
        assert_eq!(
            w.sweep(12, Shield::Firm, &apps, &second),
            [Event::Closed(0), Event::Warning(0)]
        );
        assert!(w.sweep(21, Shield::Firm, &apps, &second).is_empty());
        assert_eq!(
            w.sweep(22, Shield::Firm, &apps, &second),
            [Event::Close(0, second.to_vec())]
        );
    }

    #[test]
    fn a_copy_opened_during_a_warning_is_not_closed_on_its_countdown() {
        let (mut w, apps) = (Watch::default(), [app("Steam", "steam")]);
        let (first, second) = (process(9, "steam"), process(20, "steam"));
        // A helper the first copy starts belongs to it.
        let helper = Process {
            parent: 9,
            ..process(10, "steam")
        };
        w.sweep(0, Shield::Firm, &apps, std::slice::from_ref(&first));
        let all = [first.clone(), helper.clone(), second.clone()];
        assert_eq!(
            w.sweep(10, Shield::Firm, &apps, &all),
            [Event::Close(0, vec![first])]
        );
        assert!(
            w.sweep(11, Shield::Firm, &apps, &[helper, second.clone()])
                .is_empty()
        );
        assert_eq!(
            w.sweep(12, Shield::Firm, &apps, &[second]),
            [Event::Closed(0), Event::Warning(0)]
        );
    }

    #[test]
    fn an_app_switched_off_is_left_alone_even_mid_warning() {
        let (mut w, mut apps, open) = (
            Watch::default(),
            [app("Steam", "steam")],
            [process(9, "steam")],
        );
        w.sweep(0, Shield::Firm, &apps, &open);
        apps[0].off = true;
        assert!(w.sweep(12, Shield::Firm, &apps, &open).is_empty());
        assert!(w.warnings(12).is_empty());
    }
}
