//! The parts of Linux that aren't about apps: folders, the clock, sign-in.

use std::path::PathBuf;

use rustix::time::{ClockId, clock_gettime};

pub const PREVIEW: &str = "Linux preview";
/// What Basalt never closes, for a sentence.
pub const PROTECTED: &str = "your desktop, system processes, terminals or common developer tools";

/// Milliseconds since the computer started, time asleep included.
pub fn mono_ms() -> i64 {
    let t = clock_gettime(ClockId::Boottime);
    t.tv_sec * 1000 + t.tv_nsec / 1_000_000
}

pub fn data_dir() -> Option<PathBuf> {
    let set = |name| {
        std::env::var_os(name)
            .filter(|v| !v.is_empty())
            .map(PathBuf::from)
    };
    set("XDG_DATA_HOME")
        .or_else(|| set("HOME").map(|h| h.join(".local/share")))
        .map(|d| d.join("basalt"))
}

/// Opens a folder or a web page with whatever the person uses for it.
pub fn open_outside(what: &str) {
    let _ = std::process::Command::new("xdg-open").arg(what).spawn();
}

/// Says why Basalt couldn't start. From a launcher there is no terminal to
/// read this in.
pub fn could_not_start(message: &str) {
    use crate::engine::Notifier;
    crate::notify::Desktop::default().show("start", "Basalt", message, false);
    eprintln!("{message}");
}

fn autostart_file() -> Option<PathBuf> {
    let set = |n| {
        std::env::var_os(n)
            .filter(|v| !v.is_empty())
            .map(PathBuf::from)
    };
    let config = set("XDG_CONFIG_HOME").or_else(|| set("HOME").map(|h| h.join(".config")))?;
    Some(config.join("autostart/basalt.desktop"))
}

pub fn autostart_on() -> bool {
    autostart_file().is_some_and(|f| f.is_file())
}

pub fn set_autostart(on: bool) -> std::io::Result<()> {
    let Some(file) = autostart_file() else {
        return Ok(());
    };
    if !on {
        return std::fs::remove_file(file);
    }
    let exe = std::env::current_exe()?;
    if let Some(dir) = file.parent() {
        std::fs::create_dir_all(dir)?;
    }
    let exe = exe
        .display()
        .to_string()
        .replace('\\', "\\\\")
        .replace('"', "\\\"");
    std::fs::write(
        file,
        format!(
            "[Desktop Entry]\nType=Application\nName=Basalt\nExec=\"{exe}\" --minimized\n\
             Icon=basalt\n"
        ),
    )
}

/// The person's Documents folder, or their home.
pub fn documents() -> Option<PathBuf> {
    let home = std::env::var_os("HOME").map(PathBuf::from)?;
    let config = std::env::var_os("XDG_CONFIG_HOME").map_or(home.join(".config"), PathBuf::from);
    let named = std::fs::read_to_string(config.join("user-dirs.dirs"))
        .ok()
        .and_then(|t| {
            let line = t
                .lines()
                .find_map(|l| l.strip_prefix("XDG_DOCUMENTS_DIR="))?;
            Some(PathBuf::from(
                line.trim_matches('"').replace("$HOME", home.to_str()?),
            ))
        });
    let named = named.unwrap_or_else(|| home.join("Documents"));
    Some(if named.is_dir() { named } else { home })
}
