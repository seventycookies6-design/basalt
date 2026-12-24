//! The apps on this PC: from the Start menu, the list of installed programs,
//! and whatever has a window open now.

use std::collections::{BTreeMap, HashMap, HashSet};
use std::fs;
use std::path::{Path, PathBuf};
use std::sync::LazyLock;

use basalt_core::blocker::{BlockedApp, is_protected};
use egui::ColorImage;
use serde_json::Value;
use windows::Win32::Graphics::Gdi::{
    BI_RGB, BITMAPINFO, BITMAPINFOHEADER, CreateCompatibleDC, CreateDIBSection, DIB_RGB_COLORS,
    DeleteDC, DeleteObject, GdiFlush, SelectObject,
};
use windows::Win32::Storage::FileSystem::{
    GetFileVersionInfoSizeW, GetFileVersionInfoW, VerQueryValueW,
};
use windows::Win32::System::Com::{
    CLSCTX_INPROC_SERVER, COINIT_APARTMENTTHREADED, CoCreateInstance, CoInitializeEx, IPersistFile,
    STGM_READ,
};
use windows::Win32::System::Registry::{
    HKEY, HKEY_CURRENT_USER, HKEY_LOCAL_MACHINE, KEY_READ, RegCloseKey, RegEnumKeyExW,
    RegOpenKeyExW,
};
use windows::Win32::UI::Shell::{IShellLinkW, SHDefExtractIconW, ShellLink};
use windows::Win32::UI::WindowsAndMessaging::{DI_NORMAL, DestroyIcon, DrawIconEx, HICON};
use windows::core::{HSTRING, Interface, PCWSTR, PWSTR, w};

use crate::processes::{self, name_of, under_windows};
use crate::system::text;

pub struct Listed {
    pub app: BlockedApp,
    /// Always false here: a shortcut names the program it starts.
    pub unsure: bool,
    /// What kind of app it is, for the kinds people usually block.
    pub group: &'static str,
}

struct Known {
    name: String,
    group: &'static str,
    programs: Vec<String>,
}

/// The apps people often block, with every program each one runs. Shared with
/// the app in `DesktopApp`.
static KNOWN: LazyLock<Vec<Known>> = LazyLock::new(|| {
    let file: Value = serde_json::from_str(include_str!(
        "../../../../DesktopApp/Data/app_suggestions.json"
    ))
    .unwrap_or_default();
    let list = |v: &Value| v.as_array().cloned().unwrap_or_default();
    let string = |v: &Value| v.as_str().unwrap_or_default().to_owned();
    let mut known = Vec::new();
    for group in list(&file["groups"]) {
        let name: &'static str = string(&group["name"]).leak();
        for app in list(&group["apps"]) {
            known.push(Known {
                name: string(&app["name"]),
                group: name,
                programs: list(&app["processes"])
                    .iter()
                    .map(|p| string(p).to_lowercase())
                    .filter(|p| !is_protected(p))
                    .collect(),
            });
        }
    }
    known
});

/// Apps that can be blocked, by name. Anything Basalt never closes is left out.
pub fn installed() -> Vec<Listed> {
    let _ = unsafe { CoInitializeEx(None, COINIT_APARTMENTTHREADED) };
    let mut found = from_start_menu();
    found.extend(from_registry());
    found.extend(with_windows_open());
    listed(found)
}

/// One entry for each program. The first name found for it stays.
fn listed(found: Vec<(String, PathBuf)>) -> Vec<Listed> {
    let mut seen = HashSet::new();
    let mut apps = BTreeMap::new();
    for (name, path) in found {
        let program = name_of(&path);
        if is_protected(&program)
            || under_windows(&path)
            || not_an_app(&name, &program)
            || seen.contains(&program)
        {
            continue;
        }
        let known = KNOWN.iter().find(|k| k.programs.contains(&program));
        let programs = known.map_or_else(|| vec![program], |k| k.programs.clone());
        seen.extend(programs.iter().cloned());
        let name = known.map_or(name, |k| k.name.clone());
        let listed = Listed {
            app: BlockedApp {
                name: name.clone(),
                programs: programs.clone(),
                icon: path.to_string_lossy().into_owned(),
                ..Default::default()
            },
            unsure: false,
            group: known.map_or("", |k| k.group),
        };
        apps.insert((name.to_lowercase(), programs), listed);
    }
    apps.into_values().collect()
}

/// The same words `AppPicker.IsNotAnApp` goes by.
fn not_an_app(name: &str, program: &str) -> bool {
    let name = name.to_lowercase();
    [
        "uninstall",
        "update",
        "installer",
        "installation",
        "setup",
        "redistributable",
        "runtime",
        "sdk",
        "shared framework",
        "driver",
        "plugin",
        "documentation",
        "readme",
        "release notes",
    ]
    .iter()
    .any(|w| name.contains(w))
        || [
            "unins", "setup", "install", "update", "redist", "runtime", "sdk-", "bundle",
            "download", "-amd64",
        ]
        .iter()
        .any(|w| program.contains(w))
}

pub const NO_WEBSITES: &str = "This preview can't block websites.";

/// The program named by what someone typed, which can be a path.
pub fn program_name(typed: &str) -> String {
    let typed = typed.trim().trim_matches('"').trim();
    let name = typed.rsplit(['/', '\\']).next().unwrap_or_default();
    let name = name.to_lowercase();
    name.strip_suffix(".exe").unwrap_or(&name).to_owned()
}

/// An app from the name of its program, if this PC has it.
pub fn by_name(name: &str) -> Option<BlockedApp> {
    let has = |l: &Listed| l.app.programs.iter().any(|p| p == name);
    if let Some(l) = installed().into_iter().find(has) {
        return Some(l.app);
    }
    let (process, path) = processes::listed()
        .into_iter()
        .find(|(p, _)| p.program == name)?;
    let app = BlockedApp {
        name: name.to_owned(),
        programs: vec![process.program],
        icon: path.to_string_lossy().into_owned(),
        ..Default::default()
    };
    (!app.protected()).then_some(app)
}

/// Other apps that run the same program. Blocking one blocks them all.
pub fn shares_with<'a>(app: &BlockedApp, all: &'a [Listed]) -> Vec<&'a str> {
    all.iter()
        .map(|l| &l.app)
        .filter(|o| o.name != app.name && o.programs.iter().any(|p| app.programs.contains(p)))
        .map(|o| o.name.as_str())
        .collect()
}

// ---- where apps are found ----

fn from_start_menu() -> Vec<(String, PathBuf)> {
    let mut links = Vec::new();
    for root in ["APPDATA", "ProgramData"] {
        if let Some(dir) = std::env::var_os(root) {
            collect(
                &PathBuf::from(dir).join(r"Microsoft\Windows\Start Menu"),
                &mut links,
                0,
            );
        }
    }
    links
        .iter()
        .filter_map(|link| {
            let (target, arguments) = read_link(link)?;
            let name = link.file_stem()?.to_string_lossy().into_owned();
            Some((name, started_by(&target, &arguments)?))
        })
        .collect()
}

fn collect(dir: &Path, links: &mut Vec<PathBuf>, depth: u8) {
    for path in fs::read_dir(dir).into_iter().flatten().flatten() {
        let path = path.path();
        if path.is_dir() && depth < 5 {
            collect(&path, links, depth + 1);
        } else if path
            .extension()
            .is_some_and(|e| e.eq_ignore_ascii_case("lnk"))
        {
            links.push(path);
        }
    }
}

fn read_link(link: &Path) -> Option<(PathBuf, String)> {
    let mut target = [0u16; 1024];
    let mut arguments = [0u16; 1024];
    unsafe {
        let shell: IShellLinkW = CoCreateInstance(&ShellLink, None, CLSCTX_INPROC_SERVER).ok()?;
        let file: IPersistFile = shell.cast().ok()?;
        file.Load(&HSTRING::from(link), STGM_READ).ok()?;
        shell.GetPath(&mut target, std::ptr::null_mut(), 0).ok()?;
        shell.GetArguments(&mut arguments).ok()?;
    }
    Some((until_nul(&target).into(), until_nul(&arguments)))
}

fn until_nul(text: &[u16]) -> String {
    let end = text.iter().position(|c| *c == 0).unwrap_or(text.len());
    String::from_utf16_lossy(&text[..end])
}

/// The program a shortcut leads to. Discord and others start through an
/// updater that names the real one. A web app or a game opened by another
/// program is left out: blocking it would block the whole browser or launcher.
fn started_by(target: &Path, arguments: &str) -> Option<PathBuf> {
    let is_program = |p: &Path| p.extension().is_some_and(|e| e.eq_ignore_ascii_case("exe"));
    if !is_program(target) {
        return None;
    }
    let mut words = arguments.split_whitespace().map(|w| w.trim_matches('"'));
    while let Some(word) = words.next() {
        if word.starts_with("--app") || word.contains("://") {
            return None;
        }
        if word.eq_ignore_ascii_case("--processStart") {
            let started = target.parent()?.join(words.next()?);
            return is_program(&started).then_some(started);
        }
    }
    Some(target.to_owned())
}

fn from_registry() -> Vec<(String, PathBuf)> {
    let uninstall = r"Software\Microsoft\Windows\CurrentVersion\Uninstall";
    let wow = r"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall";
    let mut found = Vec::new();
    for (root, path) in [
        (HKEY_CURRENT_USER, uninstall),
        (HKEY_LOCAL_MACHINE, uninstall),
        (HKEY_LOCAL_MACHINE, wow),
    ] {
        for key in keys_under(root, path) {
            let key = HSTRING::from(format!(r"{path}\{key}"));
            let value = |name| text(root, PCWSTR(key.as_ptr()), name);
            let (Some(name), Some(icon)) = (value(w!("DisplayName")), value(w!("DisplayIcon")))
            else {
                continue;
            };
            let icon = icon.split(',').next().unwrap_or_default();
            let icon = PathBuf::from(icon.trim().trim_matches('"'));
            if icon
                .extension()
                .is_some_and(|e| e.eq_ignore_ascii_case("exe"))
            {
                found.push((name.trim().to_owned(), icon));
            }
        }
    }
    found
}

fn keys_under(root: HKEY, path: &str) -> Vec<String> {
    let mut names = Vec::new();
    unsafe {
        let mut key = HKEY::default();
        if RegOpenKeyExW(root, &HSTRING::from(path), None, KEY_READ, &mut key).is_err() {
            return names;
        }
        loop {
            let mut buffer = [0u16; 256];
            let mut length = buffer.len() as u32;
            let out = Some(PWSTR(buffer.as_mut_ptr()));
            let at = names.len() as u32;
            if RegEnumKeyExW(key, at, out, &mut length, None, None, None, None).is_err() {
                break;
            }
            names.push(String::from_utf16_lossy(&buffer[..length as usize]));
        }
        let _ = RegCloseKey(key);
    }
    names
}

/// Finds what has no shortcut, Store apps among them.
fn with_windows_open() -> Vec<(String, PathBuf)> {
    let paths: HashMap<u32, PathBuf> = processes::listed()
        .into_iter()
        .map(|(p, path)| (p.pid as u32, path))
        .collect();
    processes::app_windows()
        .into_iter()
        .filter_map(|(_, pid)| {
            let path = paths.get(&pid)?.clone();
            let name = description(&path)
                .or_else(|| Some(path.file_stem()?.to_string_lossy().into_owned()))?;
            Some((name, path))
        })
        .collect()
}

/// What a program file calls itself.
fn description(path: &Path) -> Option<String> {
    let path = HSTRING::from(path);
    unsafe {
        let size = GetFileVersionInfoSizeW(&path, None);
        if size == 0 {
            return None;
        }
        let mut info = vec![0u8; size as usize];
        GetFileVersionInfoW(&path, None, size, info.as_mut_ptr().cast()).ok()?;
        let mut at = std::ptr::null_mut();
        let mut length = 0;
        let info = info.as_ptr().cast();
        let languages = w!(r"\VarFileInfo\Translation");
        if !VerQueryValueW(info, languages, &mut at, &mut length).as_bool() || length < 4 {
            return None;
        }
        let [language, page] = at.cast::<[u16; 2]>().read_unaligned();
        let which = format!(r"\StringFileInfo\{language:04x}{page:04x}\FileDescription");
        let which = HSTRING::from(which);
        if !VerQueryValueW(info, &which, &mut at, &mut length).as_bool() || length == 0 {
            return None;
        }
        let text = std::slice::from_raw_parts(at.cast::<u16>(), length as usize);
        let text = until_nul(text).trim().to_owned();
        (!text.is_empty()).then_some(text)
    }
}

// ---- icons ----

/// The program file's own icon at this size, square.
pub fn icon(path: &str, size: u32) -> Option<ColorImage> {
    if !Path::new(path).is_file() {
        return None;
    }
    unsafe {
        let mut icon = HICON::default();
        SHDefExtractIconW(&HSTRING::from(path), 0, 0, Some(&mut icon), None, size)
            .ok()
            .ok()?;
        if icon.is_invalid() {
            return None;
        }
        let image = draw(icon, size);
        let _ = DestroyIcon(icon);
        image
    }
}

unsafe fn draw(icon: HICON, size: u32) -> Option<ColorImage> {
    unsafe {
        let info = BITMAPINFO {
            bmiHeader: BITMAPINFOHEADER {
                biSize: size_of::<BITMAPINFOHEADER>() as u32,
                biWidth: size as i32,
                biHeight: -(size as i32),
                biPlanes: 1,
                biBitCount: 32,
                biCompression: BI_RGB.0,
                ..Default::default()
            },
            ..Default::default()
        };
        let dc = CreateCompatibleDC(None);
        let mut bits = std::ptr::null_mut();
        let bitmap = CreateDIBSection(Some(dc), &info, DIB_RGB_COLORS, &mut bits, None, 0);
        let mut image = None;
        if let Ok(bitmap) = bitmap {
            let before = SelectObject(dc, bitmap.into());
            let side = size as i32;
            let drawn = DrawIconEx(dc, 0, 0, icon, side, side, 0, None, DI_NORMAL).is_ok();
            let _ = GdiFlush();
            let length = (size * size * 4) as usize;
            let mut pixels = std::slice::from_raw_parts(bits.cast::<u8>(), length).to_vec();
            // Windows keeps blue first.
            for p in pixels.as_chunks_mut::<4>().0 {
                p.swap(0, 2);
            }
            // An old icon without transparency comes out fully clear.
            if drawn && pixels.as_chunks::<4>().0.iter().any(|p| p[3] != 0) {
                let side = size as usize;
                image = Some(ColorImage::from_rgba_premultiplied([side, side], &pixels));
            }
            SelectObject(dc, before);
            let _ = DeleteObject(bitmap.into());
        }
        let _ = DeleteDC(dc);
        image
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_shortcut_leads_to_the_program_it_really_starts() {
        let to = |target: &str, arguments: &str| {
            started_by(Path::new(target), arguments).map(|p| name_of(&p))
        };
        let updater = r"C:\Users\a\AppData\Local\Discord\Update.exe";
        assert_eq!(
            to(updater, "--processStart Discord.exe").as_deref(),
            Some("discord")
        );
        assert_eq!(
            to(r"C:\Steam\Steam.exe", "-silent").as_deref(),
            Some("steam")
        );
        // Blocking these would take the whole browser or launcher.
        assert_eq!(to(r"C:\C\chrome.exe", "--app-id=abc"), None);
        assert_eq!(to(r"C:\S\Steam.exe", "steam://rungameid/440"), None);
        assert_eq!(to(r"C:\a\notes.txt", ""), None);
    }

    #[test]
    fn known_apps_bring_all_their_programs_and_protected_ones_are_left_out() {
        let at = |n: &str| PathBuf::from(format!(r"C:\Apps\{n}.exe"));
        let list = listed(vec![
            ("Steam client".into(), at("Steam")),
            ("Web helper".into(), at("steamwebhelper")),
            ("Visual Studio Code".into(), at("Code")),
            ("Some app".into(), at("SomeApp")),
            ("Uninstall Some app".into(), at("remove")),
        ]);
        let names: Vec<_> = list.iter().map(|l| l.app.name.as_str()).collect();
        assert_eq!(names, ["Some app", "Steam"]);
        assert_eq!(list[1].app.programs, ["steam", "steamwebhelper"]);
        assert_eq!(list[1].group, "Games & launchers");
    }

    #[test]
    fn a_typed_name_can_be_a_path_or_have_its_ending() {
        for typed in [
            "Steam",
            " steam.exe",
            "\"C:\\Games\\Steam.exe\"",
            "C:/Games/STEAM.EXE",
        ] {
            assert_eq!(program_name(typed), "steam");
        }
    }
}
