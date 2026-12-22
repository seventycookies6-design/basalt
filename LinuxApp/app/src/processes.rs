//! Reads `/proc`. Only this person's own processes, and only what's needed to
//! tell which app a process belongs to. Anything uncertain gets an empty
//! program name, which never matches.

use std::fs;
use std::os::unix::fs::MetadataExt;
use std::path::{Path, PathBuf};

use basalt_core::blocker::{Process, is_interpreter};
use rustix::process::{Pid, PidfdFlags, Signal, getuid, pidfd_open, pidfd_send_signal};

pub fn running() -> Vec<Process> {
    let me = std::process::id() as i32;
    let Ok(entries) = fs::read_dir("/proc") else {
        return Vec::new();
    };
    entries
        .flatten()
        .filter_map(|e| e.file_name().to_str()?.parse::<i32>().ok())
        .filter(|pid| *pid != me)
        .filter_map(identify)
        .collect()
}

fn identify(pid: i32) -> Option<Process> {
    let dir = PathBuf::from(format!("/proc/{pid}"));
    if fs::metadata(&dir).ok()?.uid() != getuid().as_raw() {
        return None;
    }
    let (parent, start_time) = stat(&dir)?;
    // Kernel threads and processes this person may not inspect have no exe.
    let exe = fs::read_link(dir.join("exe")).ok()?;
    let flatpak = fs::read_to_string(dir.join("root/.flatpak-info"))
        .ok()
        .and_then(flatpak_name);
    let snap = snap_name(&exe);
    let program = if flatpak.is_none() && exe.starts_with("/app") {
        String::new() // inside a sandbox that could not be named
    } else {
        program(&dir, &exe)
    };
    Some(Process {
        pid,
        parent,
        start_time,
        program,
        flatpak,
        snap,
    })
}

/// Parent pid and start time. The name field can hold spaces and brackets, so
/// the fields are counted from the last bracket.
fn stat(dir: &Path) -> Option<(i32, u64)> {
    let text = fs::read(dir.join("stat")).ok()?;
    let text = String::from_utf8_lossy(&text);
    let fields: Vec<_> = text.get(text.rfind(')')? + 2..)?.split(' ').collect();
    if fields.first() == Some(&"Z") {
        return None; // already ended
    }
    Some((fields.get(1)?.parse().ok()?, fields.get(19)?.parse().ok()?))
}

fn program(dir: &Path, exe: &Path) -> String {
    let name = file_name(exe);
    let name = name.strip_suffix(" (deleted)").unwrap_or(&name).to_owned();
    if exe.starts_with("/tmp/.mount_") || is_appimage_mount(exe) {
        return variable(dir, "APPIMAGE")
            .map(|p| file_name(Path::new(&p)))
            .unwrap_or_default();
    }
    if !is_interpreter(&name) {
        return name;
    }
    // `python3 /usr/bin/lutris` is lutris. With any option before the script
    // it is not clear what runs, so it stays the interpreter, which is protected.
    let line = fs::read(dir.join("cmdline")).unwrap_or_default();
    match line.split(|b| *b == 0).nth(1) {
        Some(arg) if arg.contains(&b'/') => file_name(Path::new(&*String::from_utf8_lossy(arg))),
        _ => name,
    }
}

fn is_appimage_mount(exe: &Path) -> bool {
    exe.components()
        .any(|c| c.as_os_str().to_string_lossy().starts_with(".mount_"))
}

fn variable(dir: &Path, name: &str) -> Option<String> {
    let all = fs::read(dir.join("environ")).ok()?;
    let prefix = format!("{name}=");
    all.split(|b| *b == 0)
        .map(String::from_utf8_lossy)
        .find_map(|v| v.strip_prefix(&prefix).map(str::to_owned))
}

fn file_name(path: &Path) -> String {
    path.file_name()
        .unwrap_or_default()
        .to_string_lossy()
        .into_owned()
}

fn flatpak_name(info: String) -> Option<String> {
    info.lines()
        .skip_while(|l| l.trim() != "[Application]")
        .find_map(|l| l.strip_prefix("name="))
        .map(|n| n.trim().to_owned())
}

/// `/snap/spotify/80/usr/share/spotify/spotify` is the snap `spotify`.
fn snap_name(exe: &Path) -> Option<String> {
    let rest = exe
        .strip_prefix("/snap")
        .or_else(|_| exe.strip_prefix("/var/lib/snapd/snap"))
        .ok()?;
    Some(
        rest.components()
            .next()?
            .as_os_str()
            .to_string_lossy()
            .into_owned(),
    )
}

/// Asks processes to close (SIGTERM).
pub fn ask_to_close(processes: &[Process]) {
    for p in processes {
        ask(p);
    }
}

/// Nothing is ever forced here: see CLAUDE.md. The rules never ask for it.
pub fn end(_: &[Process]) {}

/// Never SIGKILL. The pidfd and the start
/// time make sure it is the process that was identified, not a later one that
/// was given the same number.
fn ask(process: &Process) -> bool {
    if process.pid <= 1 {
        return false;
    }
    let Some(pid) = Pid::from_raw(process.pid) else {
        return false;
    };
    let Ok(fd) = pidfd_open(pid, PidfdFlags::empty()) else {
        return false;
    };
    if identify(process.pid).as_ref() != Some(process) {
        return false;
    }
    pidfd_send_signal(&fd, Signal::TERM).is_ok()
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::process::Command;

    #[test]
    fn a_process_is_closed_only_if_it_is_still_the_one_identified() {
        let mut child = Command::new("sleep").arg("30").spawn().unwrap();
        std::thread::sleep(std::time::Duration::from_millis(100));
        let found = running()
            .into_iter()
            .find(|p| p.pid == child.id() as i32)
            .unwrap();
        assert_eq!(found.parent, std::process::id() as i32);

        let reused = Process {
            start_time: found.start_time + 1,
            ..found.clone()
        };
        assert!(!ask(&reused));
        assert!(child.try_wait().unwrap().is_none());

        assert!(ask(&found));
        assert!(!child.wait().unwrap().success());
    }

    #[test]
    fn sandboxes_are_named_from_what_the_system_says() {
        let info = "[Application]\nname=com.valvesoftware.Steam\nruntime=x\n[Instance]\nname=no\n";
        assert_eq!(
            flatpak_name(info.into()).unwrap(),
            "com.valvesoftware.Steam"
        );
        assert_eq!(flatpak_name("[Instance]\nname=no\n".into()), None);
        assert_eq!(
            snap_name(Path::new("/snap/spotify/80/bin/x")).unwrap(),
            "spotify"
        );
        assert_eq!(snap_name(Path::new("/home/a/snap/x")), None);
    }
}
