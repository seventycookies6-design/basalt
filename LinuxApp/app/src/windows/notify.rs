//! Basalt's own small windows for warnings and notices. Windows gives no
//! dependable way to know that a toast was seen: Focus and per-app settings
//! hide them silently, and nothing may be closed after a warning nobody saw.

use std::collections::HashMap;
use std::sync::mpsc::{Receiver, RecvTimeoutError, Sender, SyncSender, channel, sync_channel};
use std::time::{Duration, Instant};

use windows::Win32::Foundation::COLORREF;
use windows::Win32::Foundation::{HWND, LPARAM, LRESULT, RECT, WPARAM};
use windows::Win32::Graphics::Dwm::{
    DWMWA_WINDOW_CORNER_PREFERENCE, DWMWCP_ROUND, DwmSetWindowAttribute,
};
use windows::Win32::Graphics::Gdi::{
    BeginPaint, CLEARTYPE_QUALITY, CreateFontW, CreateSolidBrush, DT_CALCRECT, DT_END_ELLIPSIS,
    DT_NOPREFIX, DT_SINGLELINE, DT_WORDBREAK, DeleteObject, DrawTextW, EndPaint, FillRect, GetDC,
    HDC, HFONT, InvalidateRect, PAINTSTRUCT, ReleaseDC, SelectObject, SetBkMode, SetTextColor,
    TRANSPARENT,
};
use windows::Win32::System::LibraryLoader::GetModuleHandleW;
use windows::Win32::System::Registry::{HKEY_CURRENT_USER, RRF_RT_REG_DWORD, RegGetValueW};
use windows::Win32::UI::Accessibility::NotifyWinEvent;
use windows::Win32::UI::HiDpi::GetDpiForWindow;
use windows::Win32::UI::Shell::{
    QUNS_NOT_PRESENT, QUNS_RUNNING_D3D_FULL_SCREEN, SHQueryUserNotificationState,
};
use windows::Win32::UI::WindowsAndMessaging::{
    CHILDID_SELF, CreateWindowExW, DefWindowProcW, DestroyWindow, DispatchMessageW,
    EVENT_SYSTEM_ALERT, GetWindowTextLengthW, GetWindowTextW, HWND_TOPMOST, IDC_ARROW,
    IsWindowVisible, LoadCursorW, MA_NOACTIVATE, MSG, OBJID_WINDOW, PM_REMOVE, PeekMessageW,
    RegisterClassW, SPI_GETWORKAREA, SW_HIDE, SWP_NOACTIVATE, SWP_SHOWWINDOW,
    SYSTEM_PARAMETERS_INFO_UPDATE_FLAGS, SetWindowPos, SetWindowTextW, ShowWindow,
    SystemParametersInfoW, TranslateMessage, WM_LBUTTONUP, WM_MOUSEACTIVATE, WM_PAINT, WNDCLASSW,
    WS_EX_NOACTIVATE, WS_EX_TOOLWINDOW, WS_EX_TOPMOST, WS_POPUP,
};
use windows::core::{HSTRING, w};

use crate::engine::Notifier;

const WIDTH: i32 = 372;
const GAP: i32 = 12;
const PAD: i32 = 16;

struct Message {
    about: String,
    title: String,
    body: String,
    urgent: bool,
    seen: SyncSender<bool>,
}

/// Sends each message to the thread that owns the windows.
pub struct Desktop {
    to: Sender<Message>,
}

impl Default for Desktop {
    fn default() -> Self {
        let (to, from) = channel();
        std::thread::spawn(move || run(from));
        Self { to }
    }
}

impl Notifier for Desktop {
    fn show(&mut self, about: &str, title: &str, body: &str, urgent: bool) -> bool {
        let (seen, answer) = sync_channel(1);
        let message = Message {
            about: about.to_owned(),
            title: title.to_owned(),
            body: body.to_owned(),
            urgent,
            seen,
        };
        self.to.send(message).is_ok()
            && answer.recv_timeout(Duration::from_secs(2)).unwrap_or(false)
    }

    /// Nobody would see a window while the PC is locked, or behind a game that
    /// has the screen to itself.
    fn paused(&mut self) -> bool {
        unsafe { SHQueryUserNotificationState() }
            .is_ok_and(|s| s == QUNS_NOT_PRESENT || s == QUNS_RUNNING_D3D_FULL_SCREEN)
    }
}

struct Shown {
    window: HWND,
    until: Instant,
    height: i32,
}

fn run(from: Receiver<Message>) {
    unsafe {
        let class = WNDCLASSW {
            lpfnWndProc: Some(window_proc),
            hInstance: GetModuleHandleW(None).unwrap_or_default().into(),
            hCursor: LoadCursorW(None, IDC_ARROW).unwrap_or_default(),
            lpszClassName: w!("BasaltNotice"),
            ..Default::default()
        };
        RegisterClassW(&class);
    }
    let mut shown: HashMap<String, Shown> = HashMap::new();
    loop {
        match from.recv_timeout(Duration::from_millis(50)) {
            Ok(m) => {
                let seen = show(&mut shown, &m);
                let _ = m.seen.send(seen);
            }
            Err(RecvTimeoutError::Timeout) => {}
            Err(RecvTimeoutError::Disconnected) => break,
        }
        unsafe {
            let mut message = MSG::default();
            while PeekMessageW(&mut message, None, 0, 0, PM_REMOVE).as_bool() {
                let _ = TranslateMessage(&message);
                DispatchMessageW(&message);
            }
        }
        let before = shown.len();
        shown.retain(|_, s| {
            let keep = Instant::now() < s.until && unsafe { IsWindowVisible(s.window) }.as_bool();
            if !keep {
                let _ = unsafe { DestroyWindow(s.window) };
            }
            keep
        });
        if shown.len() != before {
            place(&shown);
        }
    }
}

fn show(shown: &mut HashMap<String, Shown>, m: &Message) -> bool {
    unsafe {
        let window = match shown.get(&m.about) {
            Some(s) => s.window,
            None => {
                let made = CreateWindowExW(
                    WS_EX_TOPMOST | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW,
                    w!("BasaltNotice"),
                    None,
                    WS_POPUP,
                    0,
                    0,
                    WIDTH,
                    100,
                    None,
                    None,
                    GetModuleHandleW(None).ok().map(Into::into),
                    None,
                );
                let Ok(window) = made else { return false };
                let round = DWMWCP_ROUND;
                let _ = DwmSetWindowAttribute(
                    window,
                    DWMWA_WINDOW_CORNER_PREFERENCE,
                    (&raw const round).cast(),
                    size_of_val(&round) as u32,
                );
                window
            }
        };
        // The window's own text is what a screen reader says.
        let _ = SetWindowTextW(window, &HSTRING::from(format!("{}\n{}", m.title, m.body)));
        let dc = GetDC(Some(window));
        let height = draw(window, dc, true);
        ReleaseDC(Some(window), dc);
        // A warning stays up for as long as the app has left.
        let stay = if m.urgent { 10 } else { 6 };
        let s = Shown {
            window,
            until: Instant::now() + Duration::from_secs(stay),
            height,
        };
        shown.insert(m.about.clone(), s);
        place(shown);
        let _ = InvalidateRect(Some(window), None, true);
        NotifyWinEvent(
            EVENT_SYSTEM_ALERT,
            window,
            OBJID_WINDOW.0,
            CHILDID_SELF as i32,
        );
        IsWindowVisible(window).as_bool()
    }
}

/// Stacks them up from the bottom right corner, the next to go lowest.
fn place(shown: &HashMap<String, Shown>) {
    let mut list: Vec<_> = shown.values().collect();
    list.sort_by_key(|s| s.until);
    let mut area = RECT::default();
    unsafe {
        let none = SYSTEM_PARAMETERS_INFO_UPDATE_FLAGS(0);
        let out = Some((&raw mut area).cast());
        if SystemParametersInfoW(SPI_GETWORKAREA, 0, out, none).is_err() {
            return;
        }
        let mut bottom = area.bottom;
        for s in list {
            let scale = |v: i32| scaled(s.window, v);
            bottom -= s.height + scale(GAP);
            let left = area.right - scale(WIDTH) - scale(GAP);
            let flags = SWP_NOACTIVATE | SWP_SHOWWINDOW;
            let top = Some(HWND_TOPMOST);
            let _ = SetWindowPos(s.window, top, left, bottom, scale(WIDTH), s.height, flags);
        }
    }
}

fn scaled(window: HWND, v: i32) -> i32 {
    v * unsafe { GetDpiForWindow(window) }.max(96) as i32 / 96
}

fn light() -> bool {
    let mut on = 1u32;
    let mut size = 4;
    let key = w!(r"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
    let name = w!("AppsUseLightTheme");
    let out = Some((&raw mut on).cast());
    unsafe {
        let _ = RegGetValueW(
            HKEY_CURRENT_USER,
            key,
            name,
            RRF_RT_REG_DWORD,
            None,
            out,
            Some(&mut size),
        );
    }
    on != 0
}

fn color(c: egui::Color32) -> COLORREF {
    COLORREF(u32::from(c.r()) | u32::from(c.g()) << 8 | u32::from(c.b()) << 16)
}

/// Draws the title and the text, or only measures them. Returns the height.
unsafe fn draw(window: HWND, dc: HDC, measure: bool) -> i32 {
    unsafe {
        let p = crate::theme::Palette::get(!light());
        let s = |v| scaled(window, v);
        let mut buffer = vec![0u16; GetWindowTextLengthW(window) as usize + 1];
        let length = GetWindowTextW(window, &mut buffer) as usize;
        let split = buffer.iter().position(|c| *c == 10).unwrap_or(length);
        let (title, body) = buffer[..length].split_at_mut(split);
        let width = s(WIDTH);
        if !measure {
            let whole = RECT {
                right: width,
                bottom: i32::MAX,
                ..Default::default()
            };
            let edge = RECT {
                right: s(4),
                ..whole
            };
            for (rect, c) in [(whole, p.elev3), (edge, p.primary)] {
                let brush = CreateSolidBrush(color(c));
                FillRect(dc, &rect, brush);
                let _ = DeleteObject(brush.into());
            }
        }
        SetBkMode(dc, TRANSPARENT);
        let mut top = s(PAD);
        let lines = [
            (title, 15, 600, p.text, DT_SINGLELINE | DT_END_ELLIPSIS),
            (
                body.get_mut(1..).unwrap_or_default(),
                13,
                400,
                p.muted,
                DT_WORDBREAK,
            ),
        ];
        for (text, size, weight, c, format) in lines {
            let font = font(s(size), weight);
            let before = SelectObject(dc, font.into());
            SetTextColor(dc, color(c));
            let mut rect = RECT {
                left: s(PAD) + s(4),
                top,
                right: width - s(PAD),
                bottom: top,
            };
            DrawTextW(dc, text, &mut rect, format | DT_NOPREFIX | DT_CALCRECT);
            rect.right = width - s(PAD);
            if !measure {
                DrawTextW(dc, text, &mut rect, format | DT_NOPREFIX);
            }
            top = rect.bottom + s(4);
            SelectObject(dc, before);
            let _ = DeleteObject(font.into());
        }
        top - s(4) + s(PAD)
    }
}

fn font(size: i32, weight: i32) -> HFONT {
    let face = w!("Segoe UI");
    unsafe {
        CreateFontW(
            -size,
            0,
            0,
            0,
            weight,
            0,
            0,
            0,
            Default::default(),
            Default::default(),
            Default::default(),
            CLEARTYPE_QUALITY,
            0,
            face,
        )
    }
}

unsafe extern "system" fn window_proc(
    window: HWND,
    message: u32,
    wide: WPARAM,
    long: LPARAM,
) -> LRESULT {
    unsafe {
        match message {
            WM_PAINT => {
                let mut paint = PAINTSTRUCT::default();
                let dc = BeginPaint(window, &mut paint);
                draw(window, dc, false);
                let _ = EndPaint(window, &paint);
                LRESULT(0)
            }
            // Never takes the keyboard from what someone is typing in.
            WM_MOUSEACTIVATE => LRESULT(MA_NOACTIVATE as isize),
            WM_LBUTTONUP => {
                let _ = ShowWindow(window, SW_HIDE);
                LRESULT(0)
            }
            _ => DefWindowProcW(window, message, wide, long),
        }
    }
}
