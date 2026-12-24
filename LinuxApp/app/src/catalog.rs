//! The apps in this person's launcher, read from their `.desktop` files.

use std::collections::{BTreeMap, HashSet};
use std::fs;
use std::path::{Path, PathBuf};

use basalt_core::blocker::{BlockedApp, is_interpreter, is_protected};

pub use crate::launcher_icons::icon;

pub struct Listed {
    pub app: BlockedApp,
    /// Its launcher is a shell script and the program it starts wasn't found,
    /// so blocking it may do nothing.
    pub unsure: bool,
    /// What kind of app it is, for the kinds people usually block.
    pub group: &'static str,
}

fn group(categories: &str) -> &'static str {
    let has = |names: &[&str]| categories.split(';').any(|c| names.contains(&c));
    if has(&["WebBrowser"]) {
        "Browsers"
    } else if has(&["Game"]) {
        "Games & launchers"
    } else if has(&[
        "InstantMessaging",
        "Chat",
        "IRCClient",
        "Telephony",
        "VideoConference",
    ]) {
        "Chat"
    } else if has(&["AudioVideo", "Audio", "Video", "Music", "Player", "TV"]) {
        "Video & music"
    } else {
        ""
    }
}

/// Launchers whose program has the launcher's own name, though the script
/// doesn't show it.
const SAME_NAME: &[&str] = &["steam"];

/// Launchers that are programs themselves, so there is no script to follow, and
/// what the app they download and start is called.
const STARTS: &[(&str, &str)] = &[
    ("discord", "Discord"),
    ("discord-canary", "DiscordCanary"),
    ("discord-ptb", "DiscordPTB"),
    ("spotify-launcher", "spotify"),
];

/// Apps that can be blocked, by name. Anything Basalt never closes is left out,
/// as is any launcher whose program can't be worked out.
pub fn installed() -> Vec<Listed> {
    let mut seen = HashSet::new();
    let mut apps = BTreeMap::new();
    for dir in application_dirs() {
        let mut files = Vec::new();
        collect(&dir, &mut files, 0);
        for file in files {
            // The first file with an id wins, even when it hides the app.
            let id = file.strip_prefix(&dir).unwrap_or(&file).to_owned();
            if !seen.insert(id) {
                continue;
            }
            let Some(listed) = fs::read_to_string(&file).ok().and_then(|t| parse(&t)) else {
                continue;
            };
            let app = &listed.app;
            if !app.protected() {
                apps.entry((
                    app.name.to_lowercase(),
                    app.programs.clone(),
                    app.flatpak.clone(),
                    app.snap.clone(),
                ))
                .or_insert(listed);
            }
        }
    }
    apps.into_values().collect()
}

pub const NO_WEBSITES: &str = "Websites can't be blocked on Linux.";

/// The program named by what someone typed, which can be a path.
pub fn program_name(typed: &str) -> String {
    typed.rsplit('/').next().unwrap_or_default().to_owned()
}

/// An app from the name of its program, if there is such a program: running
/// now, or one the system can start.
pub fn by_name(name: &str) -> Option<BlockedApp> {
    let app = |programs| BlockedApp {
        name: name.to_owned(),
        programs,
        ..Default::default()
    };
    if crate::processes::running()
        .iter()
        .any(|p| p.program == name)
    {
        return Some(app(vec![name.to_owned()]));
    }
    let (programs, _) = programs(&find(name)?);
    (!programs.is_empty())
        .then(|| app(programs))
        .filter(|a| !a.protected())
}

/// Other launchers that start the same program. Blocking one blocks them all.
pub fn shares_with<'a>(app: &BlockedApp, all: &'a [Listed]) -> Vec<&'a str> {
    all.iter()
        .map(|l| &l.app)
        .filter(|o| o.name != app.name && o.programs.iter().any(|p| app.programs.contains(p)))
        .map(|o| o.name.as_str())
        .collect()
}

fn application_dirs() -> Vec<PathBuf> {
    data_dirs()
        .into_iter()
        .map(|d| d.join("applications"))
        .collect()
}

/// Where launchers and icons are kept, the person's own first.
pub fn data_dirs() -> Vec<PathBuf> {
    let home = PathBuf::from(std::env::var_os("HOME").unwrap_or_default());
    let data_home = std::env::var_os("XDG_DATA_HOME")
        .filter(|v| !v.is_empty())
        .map_or_else(|| home.join(".local/share"), PathBuf::from);
    let mut dirs = vec![data_home.clone()];
    let system = std::env::var("XDG_DATA_DIRS").unwrap_or_default();
    let system = if system.is_empty() {
        "/usr/local/share:/usr/share".to_owned()
    } else {
        system
    };
    dirs.extend(system.split(':').map(PathBuf::from));
    dirs.push(data_home.join("flatpak/exports/share"));
    dirs.push("/var/lib/flatpak/exports/share".into());
    dirs.push("/var/lib/snapd/desktop".into());
    dirs
}

fn collect(dir: &Path, files: &mut Vec<PathBuf>, depth: u8) {
    let Ok(entries) = fs::read_dir(dir) else {
        return;
    };
    let mut paths: Vec<_> = entries.flatten().map(|e| e.path()).collect();
    paths.sort();
    for path in paths {
        if path.is_dir() && depth < 3 {
            collect(&path, files, depth + 1);
        } else if path.extension().is_some_and(|e| e == "desktop") {
            files.push(path);
        }
    }
}

fn parse(text: &str) -> Option<Listed> {
    let mut entry = BTreeMap::new();
    for line in text
        .lines()
        .skip_while(|l| l.trim() != "[Desktop Entry]")
        .skip(1)
    {
        if line.starts_with('[') {
            break;
        }
        if let Some((key, value)) = line.split_once('=') {
            entry.entry(key.trim()).or_insert(value.trim());
        }
    }
    let is = |key: &str| entry.get(key) == Some(&"true");
    if entry.get("Type") != Some(&"Application")
        || is("NoDisplay")
        || is("Hidden")
        || is("Terminal")
    {
        return None;
    }
    if entry
        .get("Categories")
        .is_some_and(|c| c.split(';').any(|c| c == "TerminalEmulator"))
    {
        return None;
    }
    let icon = entry
        .get("Icon")
        .map(|i| (*i).to_owned())
        .unwrap_or_default();
    let group = group(entry.get("Categories").unwrap_or(&""));
    let sure = |app| {
        Some(Listed {
            app,
            unsure: false,
            group,
        })
    };
    let name = (*entry.get("Name")?).to_owned();
    let mut words = words(entry.get("Exec")?).into_iter().peekable();
    while words
        .peek()
        .is_some_and(|w| w == "env" || w.ends_with("/env") || w.contains('='))
    {
        words.next();
    }
    let command = words.next()?;
    let args: Vec<String> = words.collect();

    // A web app or a game started through another program: blocking it would
    // block the whole browser or launcher.
    if args
        .iter()
        .any(|a| a.starts_with("--app") || a.starts_with("steam:") || a.contains("://"))
    {
        return None;
    }
    if let Some(id) = entry.get("X-SnapInstanceName") {
        return sure(BlockedApp {
            name,
            snap: Some((*id).to_owned()),
            icon,
            ..Default::default()
        });
    }
    if let Some(rest) = command.strip_prefix("/snap/bin/") {
        let snap = rest.split('.').next()?.to_owned();
        return sure(BlockedApp {
            name,
            snap: Some(snap),
            icon,
            ..Default::default()
        });
    }
    if Path::new(&command)
        .file_name()
        .is_some_and(|f| f == "flatpak")
    {
        let id = args
            .iter()
            .skip_while(|a| *a != "run")
            .skip(1)
            .find(|a| !a.starts_with('-'))?;
        return sure(BlockedApp {
            name,
            flatpak: Some(id.clone()),
            icon,
            ..Default::default()
        });
    }
    let (programs, unsure) = programs(&find(&command)?);
    let app = BlockedApp {
        name,
        programs,
        icon,
        ..Default::default()
    };
    (!app.programs.is_empty()).then_some(Listed { app, unsure, group })
}

/// Splits an `Exec` line, dropping its `%u`-style placeholders.
fn words(exec: &str) -> Vec<String> {
    let (mut words, mut word, mut quoted, mut any) = (Vec::new(), String::new(), false, false);
    let mut chars = exec.chars();
    while let Some(c) = chars.next() {
        match c {
            '"' => (quoted, any) = (!quoted, true),
            '\\' if quoted => word.extend(chars.next()),
            c if c.is_whitespace() && !quoted => {
                if any || !word.is_empty() {
                    words.push(std::mem::take(&mut word));
                }
                any = false;
            }
            c => word.push(c),
        }
    }
    if any || !word.is_empty() {
        words.push(word);
    }
    words.retain(|w| !(w.starts_with('%') && w.len() == 2));
    words
}

fn find(command: &str) -> Option<PathBuf> {
    if command.starts_with('/') {
        return Path::new(command).is_file().then(|| command.into());
    }
    std::env::split_paths(&std::env::var_os("PATH")?)
        .map(|d| d.join(command))
        .find(|p| p.is_file())
}

/// The file names the app's processes can have: the command, what it links to,
/// and for a launcher script, the program files it leads to. The second value
/// says that a shell script led nowhere.
fn programs(command: &Path) -> (Vec<String>, bool) {
    let real = fs::canonicalize(command).unwrap_or_else(|_| command.to_owned());
    let mut names = vec![name_of(command), name_of(&real)];
    // `foo -> /usr/bin/python3` says nothing about foo.
    if names[0] != names[1] && (is_interpreter(&names[1]) || names[1] == "env") {
        return (Vec::new(), false);
    }
    let mut started = Vec::new();
    follow(&real, 3, &mut started);
    // A Python program's process is known by its script. A shell script's
    // usually isn't there any more once the program has started.
    let shell = script(&real).is_some_and(|s| {
        let first = s.lines().next().unwrap_or_default();
        first.ends_with("sh") || first.contains("sh ")
    });
    let unsure = shell && started.is_empty() && !SAME_NAME.contains(&names[0].as_str());
    names.extend(started);
    let real_app = STARTS.iter().find(|(l, _)| names.iter().any(|n| n == l));
    names.extend(real_app.map(|(_, app)| (*app).to_owned()));
    let mut unique = HashSet::new();
    names.retain(|n| !n.is_empty() && unique.insert(n.clone()));
    (names, unsure)
}

/// Follows launcher scripts, which can start one another, to program files.
fn follow(path: &Path, depth: u8, found: &mut Vec<String>) {
    let Some(text) = script(path) else { return };
    for file in named_files(&text, path) {
        if is_program(&file) {
            let name = name_of(&file);
            if !is_protected(&name) {
                found.push(name);
            }
        } else if depth > 1 && file != path {
            follow(&file, depth - 1, found);
        }
    }
}

fn script(path: &Path) -> Option<String> {
    let size = fs::metadata(path).ok()?.len();
    if size > 256 * 1024 {
        return None;
    }
    let bytes = fs::read(path).ok()?;
    bytes
        .starts_with(b"#!")
        .then(|| String::from_utf8_lossy(&bytes).into_owned())
}

/// Files a launcher script hands over to with `exec`, by full path or beside
/// itself. Other files it mentions may belong to another app. Shared folders such as /usr/bin are left out: a script names tools there.
fn named_files(script: &str, path: &Path) -> Vec<PathBuf> {
    let shared = |dir: &Path| {
        [
            "/bin",
            "/sbin",
            "/usr/bin",
            "/usr/sbin",
            "/usr/local/bin",
            "/usr/games",
            "/usr/local/games",
        ]
        .iter()
        .any(|d| dir == Path::new(d))
            || dir.ends_with(".local/bin")
    };
    let beside = path.parent().filter(|d| !shared(d));
    script
        .lines()
        .filter(|l| !l.trim_start().starts_with('#'))
        .filter(|l| l.split_whitespace().any(|w| w == "exec"))
        .flat_map(|l| l.split(|c: char| c.is_whitespace() || "\"'();=`".contains(c)))
        .filter(|t| t.contains('/'))
        .filter_map(|token| {
            let token = Path::new(token);
            if token.is_absolute() {
                return token
                    .parent()
                    .is_some_and(|d| !shared(d))
                    .then(|| token.to_owned());
            }
            Some(beside?.join(token.file_name()?))
        })
        .filter_map(|p| fs::canonicalize(p).ok())
        .filter(|p| p.is_file())
        .collect()
}

fn is_program(path: &Path) -> bool {
    use std::io::Read;
    use std::os::unix::fs::PermissionsExt;
    let mut magic = [0; 4];
    fs::metadata(path).is_ok_and(|m| m.is_file() && m.permissions().mode() & 0o111 != 0)
        && fs::File::open(path)
            .and_then(|mut f| f.read_exact(&mut magic))
            .is_ok()
        && magic == *b"\x7fELF"
}

fn name_of(path: &Path) -> String {
    path.file_name()
        .unwrap_or_default()
        .to_string_lossy()
        .into_owned()
}

#[cfg(test)]
mod tests {
    use super::*;

    fn entry(exec: &str) -> Option<BlockedApp> {
        parse(&format!(
            "# c\n[Desktop Entry]\nType=Application\nName=App\nExec={exec}\n[Desktop Action x]\nExec=no\n"
        ))
        .map(|l| l.app)
    }

    #[test]
    fn sandboxed_apps_are_known_by_their_id() {
        let app = entry(
            "/usr/bin/flatpak run --branch=stable --command=d com.discordapp.Discord @@u %U @@",
        );
        assert_eq!(app.unwrap().flatpak.unwrap(), "com.discordapp.Discord");
        assert_eq!(
            entry("/snap/bin/spotify %U").unwrap().snap.unwrap(),
            "spotify"
        );
    }

    #[test]
    fn a_web_app_or_a_steam_game_never_stands_for_the_browser_or_steam() {
        assert_eq!(entry("/bin/ls --app-id=abc"), None);
        assert_eq!(entry("/bin/ls steam://rungameid/440"), None);
    }

    #[test]
    fn hidden_and_missing_programs_are_left_out() {
        assert_eq!(entry("/no/such/program"), None);
        assert!(
            parse("[Desktop Entry]\nType=Application\nName=A\nExec=/bin/ls\nNoDisplay=true")
                .is_none()
        );
        assert!(parse("[Desktop Entry]\nType=Application\nName=A\nExec=/bin/ls\nCategories=System;TerminalEmulator;").is_none());
        assert_eq!(entry("env A=1 \"/bin/ls\" %f").unwrap().programs, ["ls"]);
    }

    #[test]
    fn a_launcher_that_downloads_its_app_stands_for_the_app() {
        let dir = std::env::temp_dir().join(format!("basalt-starts-{}", std::process::id()));
        fs::create_dir_all(&dir).unwrap();
        for (launcher, app) in [("discord", "Discord"), ("spotify-launcher", "spotify")] {
            fs::copy("/bin/ls", dir.join(launcher)).unwrap();
            let known = vec![launcher.to_owned(), app.to_owned()];
            assert_eq!(programs(&dir.join(launcher)), (known, false));
        }
        fs::remove_dir_all(&dir).unwrap();
    }

    #[test]
    fn launcher_scripts_are_followed_to_the_program() {
        let dir = std::env::temp_dir().join(format!("basalt-catalog-{}", std::process::id()));
        fs::create_dir_all(&dir).unwrap();
        fs::copy("/bin/ls", dir.join("chrome")).unwrap();
        fs::copy("/bin/ls", dir.join("other")).unwrap();
        fs::write(
            dir.join("google-chrome"),
            "#!/bin/bash\n# \"$HERE/helper\"\nHERE=x\n[ -x \"$HERE/other\" ] && echo\nexec -a \"$0\" \"$HERE/chrome\" \"$@\"\n",
        )
        .unwrap();
        let known = ["google-chrome".to_owned(), "chrome".to_owned()];
        assert_eq!(
            programs(&dir.join("google-chrome")),
            (known.to_vec(), false)
        );

        let outer = format!("#!/bin/sh\nexec {}/google-chrome \"$@\"\n", dir.display());
        fs::write(dir.join("browser"), outer).unwrap();
        assert_eq!(programs(&dir.join("browser")).0, ["browser", "chrome"]);

        // Nothing found: said, not hidden.
        fs::write(
            dir.join("game"),
            "#!/usr/bin/env bash\nexec \"$SOMEWHERE\"\n",
        )
        .unwrap();
        assert_eq!(programs(&dir.join("game")), (vec!["game".to_owned()], true));
        fs::remove_dir_all(&dir).unwrap();
    }
}
