//! Basalt's rules, with no window, process or network code, so they can be
//! tested alone. They follow the Windows app (`DesktopApp/Models`).

pub mod blocker;
pub mod clock;
pub mod end;
pub mod export;
pub mod plans;
pub mod progress;
pub mod settings;
pub mod shield;
pub mod sprint;
pub mod store;
pub mod text;

/// Round half to even at one decimal, as the Windows app does.
pub(crate) fn round1(value: f64) -> f64 {
    (value * 10.0).round_ties_even() / 10.0
}
