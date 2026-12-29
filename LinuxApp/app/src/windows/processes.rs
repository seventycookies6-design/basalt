//! Finds this person's own programs, asks them to close and, when they won't,
//! ends them. Anything uncertain gets an empty program name, which never
//! matches. No administrator rights: a program that has them stays open and is
//! reported.

use std::path::{Path, PathBuf};
use std::sync::LazyLock;

use basalt_core::blocker::{Process, is_protected};
use windows::Win32::Foundation::{CloseHandle, FILETIME, HANDLE, HWND, LPARAM, WPARAM};
use windows::Win32::System::Diagnostics::ToolHelp::{
    CreateToolhelp32Snapshot, PROCESSENTRY32W, Process32FirstW, Process32NextW, TH32CS_SNAPPROCESS,
};
use windows::Win32::System::RemoteDesktop::ProcessIdToSessionId;
use windows::Win32::System::SystemInformation::GetSystemWindowsDirectoryW;
use windows::Win32::System::Threading::{
    GetProcessTimes, OpenProcess, PROCESS_ACCESS_RIGHTS, PROCESS_NAME_WIN32,
    PROCESS_QUERY_LIMITED_INFORMATION, PROCESS_TERMINATE, QueryFullProcessImageNameW,
    TerminateProcess,
};
use windows::Win32::UI::WindowsAndMessaging::{
    EnumChildWindows, EnumWindows, GW_OWNER, GetClassNameW, GetWindow, GetWindowThreadProcessId,
    IsWindowVisible, PostMessageW, WM_CLOSE,
};
use windows::core::{BOOL, PWSTR};

static WINDOWS_DIR: LazyLock<String> = LazyLock::new(|| {
    let mut buffer = [0u16; 512];
    let length = unsafe { GetSystemWindowsDirectoryW(Some(&mut buffer)) } as usize;
    let dir = String::from_utf16_lossy(buffer.get(..length).unwrap_or_default());
    let dir = if dir.is_empty() { r"C:\Windows" } else { &dir };
    dir.to_lowercase() + "\\"
});

/// Part of Windows, so never closed and never offered.
pub fn under_windows(path: &Path) -> bool {
    path.to_string_lossy()
        .to_lowercase()
        .starts_with(&*WINDOWS_DIR)
}

/// Programs are known by file name, in lower case and without `.exe`.
pub fn name_of(path: &Path) -> String {
    let name = path.file_name().unwrap_or_default().to_string_lossy();
    let name = name.to_lowercase();
    name.strip_suffix(".exe").unwrap_or(&name).to_owned()
}

/// Closed when dropped. While it is open, Windows can't give the process's
/// number to another one.
struct Handle(HANDLE);

impl Handle {
    fn open(pid: u32, access: PROCESS_ACCESS_RIGHTS) -> Option<Self> {
        unsafe { OpenProcess(access, false, pid) }.ok().map(Self)
    }

    fn started(&self) -> Option<u64> {
        let mut t = [FILETIME::default(); 4];
        let [created, exited, kernel, user] = &mut t;
        unsafe { GetProcessTimes(self.0, created, exited, kernel, user) }.ok()?;
        Some(u64::from(created.dwHighDateTime) << 32 | u64::from(created.dwLowDateTime))
    }

    fn path(&self) -> Option<PathBuf> {
        let mut buffer = [0u16; 1024];
        let mut length = buffer.len() as u32;
        let out = PWSTR(buffer.as_mut_ptr());
        unsafe { QueryFullProcessImageNameW(self.0, PROCESS_NAME_WIN32, out, &mut length) }.ok()?;
        Some(String::from_utf16_lossy(&buffer[..length as usize]).into())
    }

    /// Whether this is still the process that was identified.
    fn is(&self, process: &Process) -> bool {
        !is_protected(&process.program)
            && self.started() == Some(process.start_time)
            && self
                .path()
                .is_some_and(|p| !under_windows(&p) && name_of(&p) == process.program)
    }
}

impl Drop for Handle {
    fn drop(&mut self) {
        let _ = unsafe { CloseHandle(self.0) };
    }
}

pub fn running() -> Vec<Process> {
    listed().into_iter().map(|(p, _)| p).collect()
}

/// This person's processes, and the program file of each.
pub fn listed() -> Vec<(Process, PathBuf)> {
    let me = std::process::id();
    let session = session_of(me);
    let mut found = Vec::new();
    for (pid, parent) in snapshot() {
        if pid <= 4 || pid == me || session.is_none() || session_of(pid) != session {
            continue;
        }
        let Some(handle) = Handle::open(pid, PROCESS_QUERY_LIMITED_INFORMATION) else {
            continue;
        };
        let (Some(start_time), Some(path)) = (handle.started(), handle.path()) else {
            continue;
        };
        let program = if under_windows(&path) {
            String::new()
        } else {
            name_of(&path)
        };
        let process = Process {
            pid: pid as i32,
            parent: parent as i32,
            start_time,
            program,
            ..Default::default()
        };
        found.push((process, path));
    }
    // Windows remembers a parent's number after the parent has gone, and gives
    // the number out again. A parent younger than its child isn't its parent.
    let started: std::collections::HashMap<i32, u64> =
        found.iter().map(|(p, _)| (p.pid, p.start_time)).collect();
    for (p, _) in &mut found {
        if started.get(&p.parent).is_none_or(|t| *t > p.start_time) {
            p.parent = 0;
        }
    }
    found
}

fn session_of(pid: u32) -> Option<u32> {
    let mut session = 0;
    unsafe { ProcessIdToSessionId(pid, &mut session) }.ok()?;
    Some(session)
}

fn snapshot() -> Vec<(u32, u32)> {
    let mut list = Vec::new();
    unsafe {
        let Ok(all) = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0) else {
            return list;
        };
        let all = Handle(all);
        let mut entry = PROCESSENTRY32W {
            dwSize: size_of::<PROCESSENTRY32W>() as u32,
            ..Default::default()
        };
        let mut more = Process32FirstW(all.0, &mut entry).is_ok();
        while more {
            list.push((entry.th32ProcessID, entry.th32ParentProcessID));
            more = Process32NextW(all.0, &mut entry).is_ok();
        }
    }
    list
}

/// Asks as the close button does, so an app can offer to save first.
pub fn ask_to_close(processes: &[Process]) {
    let windows = app_windows();
    for p in processes {
        let handle = Handle::open(p.pid as u32, PROCESS_QUERY_LIMITED_INFORMATION);
        if !handle.is_some_and(|h| h.is(p)) {
            continue;
        }
        for (window, _) in windows.iter().filter(|(_, pid)| *pid == p.pid as u32) {
            let _ = unsafe { PostMessageW(Some(*window), WM_CLOSE, WPARAM(0), LPARAM(0)) };
        }
    }
}

/// Ends programs that were warned about, asked, and are still open.
pub fn end(processes: &[Process]) {
    for p in processes {
        let access = PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_TERMINATE;
        if let Some(handle) = Handle::open(p.pid as u32, access)
            && handle.is(p)
        {
            let _ = unsafe { TerminateProcess(handle.0, 1) };
        }
    }
}

/// The windows a person sees as an app's own, with the process behind each.
pub fn app_windows() -> Vec<(HWND, u32)> {
    unsafe extern "system" fn each(window: HWND, list: LPARAM) -> BOOL {
        let list = unsafe { &mut *(list.0 as *mut Vec<(HWND, u32)>) };
        let owned = unsafe { GetWindow(window, GW_OWNER) }.is_ok_and(|w| !w.is_invalid());
        if unsafe { IsWindowVisible(window) }.as_bool()
            && !owned
            && let Some(pid) = owner(window)
        {
            list.push((window, pid));
        }
        true.into()
    }
    let mut list: Vec<(HWND, u32)> = Vec::new();
    let _ = unsafe { EnumWindows(Some(each), LPARAM(&raw mut list as isize)) };
    list
}

/// A Store app's window belongs to ApplicationFrameHost, which frames them all.
/// The app is the other process with a window inside the frame.
fn owner(window: HWND) -> Option<u32> {
    struct Inside {
        frame: u32,
        app: Option<u32>,
    }
    unsafe extern "system" fn each(child: HWND, found: LPARAM) -> BOOL {
        let found = unsafe { &mut *(found.0 as *mut Inside) };
        let pid = pid_of(child);
        if class_of(child) == "Windows.UI.Core.CoreWindow" && pid != 0 && pid != found.frame {
            found.app = Some(pid);
        }
        found.app.is_none().into()
    }
    let frame = pid_of(window);
    if class_of(window) != "ApplicationFrameWindow" {
        return (frame != 0).then_some(frame);
    }
    let mut found = Inside { frame, app: None };
    let _ = unsafe { EnumChildWindows(Some(window), Some(each), LPARAM(&raw mut found as isize)) };
    found.app
}

fn pid_of(window: HWND) -> u32 {
    let mut pid = 0;
    unsafe { GetWindowThreadProcessId(window, Some(&mut pid)) };
    pid
}

fn class_of(window: HWND) -> String {
    let mut buffer = [0u16; 64];
    let length = unsafe { GetClassNameW(window, &mut buffer) }.max(0) as usize;
    String::from_utf16_lossy(&buffer[..length])
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::process::{Child, Command};
    use std::time::Duration;

    /// A copy of a harmless Windows program, outside the Windows folder.
    fn start(name: &str) -> (Child, Process, PathBuf) {
        let dir = std::env::temp_dir().join(format!("basalt-{name}-{}", std::process::id()));
        std::fs::create_dir_all(&dir).unwrap();
        let file = dir.join(format!("{name}.exe"));
        std::fs::copy(Path::new(&*WINDOWS_DIR).join("system32/ping.exe"), &file).unwrap();
        let mut command = Command::new(&file);
        command.args(["-n", "60", "127.0.0.1"]);
        let child = command.stdout(std::process::Stdio::null()).spawn().unwrap();
        std::thread::sleep(Duration::from_millis(500));
        let all = running();
        let found = all.into_iter().find(|p| p.pid == child.id() as i32);
        (child, found.unwrap(), dir)
    }

    #[test]
    fn a_process_is_ended_only_if_it_is_still_the_one_identified() {
        let (mut child, found, dir) = start("BasaltTest");
        assert_eq!(found.program, "basalttest");
        let me = std::process::id() as i32;
        assert_eq!(found.parent, 0, "Basalt itself is never on the list: {me}");

        let reused = Process {
            start_time: found.start_time + 1,
            ..found.clone()
        };
        let renamed = Process {
            program: "steam".into(),
            ..found.clone()
        };
        end(&[reused, renamed]);
        std::thread::sleep(Duration::from_millis(300));
        assert!(child.try_wait().unwrap().is_none());

        end(&[found]);
        assert!(!child.wait().unwrap().success());
        let _ = std::fs::remove_dir_all(dir);
    }

    #[test]
    fn a_protected_name_is_refused_even_when_asked_for_directly() {
        let (mut child, found, dir) = start("node");
        end(std::slice::from_ref(&found));
        std::thread::sleep(Duration::from_millis(300));
        assert!(child.try_wait().unwrap().is_none());
        child.kill().unwrap();
        child.wait().unwrap();
        let _ = std::fs::remove_dir_all(dir);
    }

    #[test]
    fn programs_that_belong_to_windows_have_no_name_to_match() {
        for (p, path) in listed() {
            assert_eq!(p.program.is_empty(), under_windows(&path), "{path:?}");
        }
        assert!(under_windows(
            Path::new(&WINDOWS_DIR.to_uppercase())
                .join("x.exe")
                .as_path()
        ));
        assert_eq!(name_of(Path::new(r"C:\Games\Steam.EXE")), "steam");
    }
}
