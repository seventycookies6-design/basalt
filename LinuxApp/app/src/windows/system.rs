//! The parts of Windows that aren't about apps: folders, the clock, sign-in.

use std::path::PathBuf;

use windows::Win32::System::Registry::{
    HKEY, HKEY_CURRENT_USER, REG_SZ, RRF_RT_REG_SZ, RegDeleteKeyValueW, RegGetValueW,
    RegSetKeyValueW,
};
use windows::Win32::System::SystemInformation::GetTickCount64;
use windows::Win32::UI::Shell::{
    FOLDERID_Documents, FOLDERID_RoamingAppData, KF_FLAG_DEFAULT, SHGetKnownFolderPath,
    ShellExecuteW,
};
use windows::Win32::UI::WindowsAndMessaging::{MB_ICONWARNING, MB_OK, MessageBoxW, SW_SHOWNORMAL};
use windows::core::{GUID, HSTRING, PCWSTR, w};

pub const PREVIEW: &str = "Windows preview in Rust";
/// What Basalt never closes, for a sentence.
pub const PROTECTED: &str = "Windows itself, terminals or common developer tools";

/// Milliseconds since the computer started, time asleep included.
pub fn mono_ms() -> i64 {
    unsafe { GetTickCount64() as i64 }
}

fn folder(id: &GUID) -> Option<PathBuf> {
    unsafe {
        let text = SHGetKnownFolderPath(id, KF_FLAG_DEFAULT, None).ok()?;
        let path = text.to_string().ok().map(PathBuf::from);
        windows::Win32::System::Com::CoTaskMemFree(Some(text.0.cast()));
        path
    }
}

/// Never `FlowShield`: that folder belongs to the app people have bought, with
/// their license, history and journal in a format this one doesn't write.
pub fn data_dir() -> Option<PathBuf> {
    folder(&FOLDERID_RoamingAppData).map(|d| d.join("Basalt Preview"))
}

pub fn documents() -> Option<PathBuf> {
    folder(&FOLDERID_Documents)
}

/// Opens a folder or a web page with whatever the person uses for it.
pub fn open_outside(what: &str) {
    let what = HSTRING::from(what);
    unsafe {
        ShellExecuteW(None, w!("open"), &what, None, None, SW_SHOWNORMAL);
    }
}

pub fn could_not_start(message: &str) {
    let message = HSTRING::from(message);
    unsafe {
        MessageBoxW(None, &message, w!("Basalt"), MB_OK | MB_ICONWARNING);
    }
}

const RUN: PCWSTR = w!(r"Software\Microsoft\Windows\CurrentVersion\Run");
/// Not `FlowShield`, which is the installed app's own entry.
const ENTRY: PCWSTR = w!("Basalt Preview");

pub fn autostart_on() -> bool {
    text(HKEY_CURRENT_USER, RUN, ENTRY).is_some_and(|t| !t.is_empty())
}

pub fn set_autostart(on: bool) -> std::io::Result<()> {
    let result = if on {
        let line = format!("\"{}\" --minimized\0", std::env::current_exe()?.display());
        let wide: Vec<u16> = line.encode_utf16().collect();
        let bytes = Some(wide.as_ptr().cast());
        let size = size_of_val(wide.as_slice()) as u32;
        unsafe { RegSetKeyValueW(HKEY_CURRENT_USER, RUN, ENTRY, REG_SZ.0, bytes, size) }
    } else {
        unsafe { RegDeleteKeyValueW(HKEY_CURRENT_USER, RUN, ENTRY) }
    };
    result.ok().map_err(std::io::Error::other)
}

/// A text value from the registry.
pub fn text(root: HKEY, key: PCWSTR, name: PCWSTR) -> Option<String> {
    let mut buffer = [0u16; 2048];
    let mut size = size_of_val(&buffer) as u32;
    let out = Some(buffer.as_mut_ptr().cast());
    unsafe { RegGetValueW(root, key, name, RRF_RT_REG_SZ, None, out, Some(&mut size)) }
        .ok()
        .ok()?;
    let length = (size as usize / 2).saturating_sub(1);
    Some(String::from_utf16_lossy(&buffer[..length]))
}
