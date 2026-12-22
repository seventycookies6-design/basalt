//! The apps in this person's launcher, read from their `.desktop` files.

use std::collections::{BTreeMap, HashSet};
use std::fs;
use std::path::{Path, PathBuf};

use basalt_core::blocker::{BlockedApp, is_interpreter, is_protected};

/// Apps that can be blocked, by name. Anything Basalt never closes is left out,
/// as is any launcher whose program can't be worked out.
pub fn installed() -> Vec<BlockedApp> {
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
            let Some(app) = fs::read_to_string(&file).ok().and_then(|t| parse(&t)) else {
                continue;
            };
            if !app.protected() {
                apps.entry((
                    app.name.to_lowercase(),
                    app.programs.clone(),
                    app.flatpak.clone(),
                    app.snap.clone(),
                ))
                .or_insert(app);
            }
        }
    }
    apps.into_values().collect()
}

/// Other launchers that start the same program. Blocking one blocks them all.
pub fn shares_with<'a>(app: &BlockedApp, all: &'a [BlockedApp]) -> Vec<&'a str> {
    all.iter()
        .filter(|o| o.name != app.name && o.programs.iter().any(|p| app.programs.contains(p)))
        .map(|o| o.name.as_str())
        .collect()
}

fn application_dirs() -> Vec<PathBuf> {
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
    dirs.into_iter().map(|d| d.join("applications")).collect()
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

fn parse(text: &str) -> Option<BlockedApp> {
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
        return Some(BlockedApp {
            name,
            snap: Some((*id).to_owned()),
            ..Default::default()
        });
    }
    if let Some(rest) = command.strip_prefix("/snap/bin/") {
        let snap = rest.split('.').next()?.to_owned();
        return Some(BlockedApp {
            name,
            snap: Some(snap),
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
        return Some(BlockedApp {
            name,
            flatpak: Some(id.clone()),
            ..Default::default()
        });
    }
    let programs = programs(&find(&command)?);
    (!programs.is_empty()).then_some(BlockedApp {
        name,
        programs,
        ..Default::default()
    })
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
/// and for a launcher script, the program files it names.
fn programs(command: &Path) -> Vec<String> {
    let real = fs::canonicalize(command).unwrap_or_else(|_| command.to_owned());
    let mut names = vec![name_of(command), name_of(&real)];
    // `foo -> /usr/bin/python3` says nothing about foo.
    if names[0] != names[1] && (is_interpreter(&names[1]) || names[1] == "env") {
        return Vec::new();
    }
    if let Some(script) = script(&real) {
        names.extend(started_by(&script, &real));
    }
    let mut unique = HashSet::new();
    names.retain(|n| !n.is_empty() && unique.insert(n.clone()));
    names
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

/// Program files a launcher script names, by full path or beside itself.
/// Shared folders such as /usr/bin are left out: a script names tools there.
fn started_by(script: &str, path: &Path) -> Vec<String> {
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
        .filter(|p| is_program(p))
        .map(|p| name_of(&fs::canonicalize(&p).unwrap_or(p)))
        .filter(|n| !is_protected(n))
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
        assert_eq!(
            parse("[Desktop Entry]\nType=Application\nName=A\nExec=/bin/ls\nNoDisplay=true"),
            None
        );
        assert_eq!(entry("env A=1 \"/bin/ls\" %f").unwrap().programs, ["ls"]);
    }

    #[test]
    fn a_launcher_script_gives_the_program_it_starts() {
        let dir = std::env::temp_dir().join(format!("basalt-catalog-{}", std::process::id()));
        fs::create_dir_all(&dir).unwrap();
        fs::copy("/bin/ls", dir.join("chrome")).unwrap();
        fs::write(
            dir.join("google-chrome"),
            "#!/bin/bash\n# \"$HERE/helper\"\nHERE=x\n/usr/bin/readlink y\nexec -a \"$0\" \"$HERE/chrome\" \"$@\"\n",
        )
        .unwrap();
        assert_eq!(
            programs(&dir.join("google-chrome")),
            ["google-chrome", "chrome"]
        );
        fs::remove_dir_all(&dir).unwrap();
    }
}
