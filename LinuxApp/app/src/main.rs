//! Basalt for Linux and Windows. The files under `windows/` stand in for the
//! ones of the same name here.
#![cfg_attr(windows, windows_subsystem = "windows")]

#[cfg_attr(windows, path = "windows/catalog.rs")]
mod catalog;
mod engine;
mod icons;
mod kit;
#[cfg(not(windows))]
mod launcher_icons;
#[cfg_attr(windows, path = "windows/notify.rs")]
mod notify;
#[cfg_attr(windows, path = "windows/processes.rs")]
mod processes;
#[cfg_attr(windows, path = "windows/system.rs")]
mod system;
mod theme;
mod ui;

use std::fs::OpenOptions;
use std::path::PathBuf;
use std::process::ExitCode;

use basalt_core::store::{LoadError, Store};
use engine::{Engine, Shared};

fn main() -> ExitCode {
    match start() {
        Ok(()) => ExitCode::SUCCESS,
        Err(message) => {
            system::could_not_start(&message);
            ExitCode::FAILURE
        }
    }
}

fn start() -> Result<(), String> {
    let Args { dir, minimized } = args()?;
    let failed = |e| format!("Basalt couldn't use {}: {e}", dir.display());
    let store = Store::open(&dir).map_err(failed)?;

    // Two copies would overwrite each other's history. Held until exit.
    let lock = OpenOptions::new()
        .write(true)
        .create(true)
        .truncate(false)
        .open(dir.join("lock"))
        .map_err(failed)?;
    if !fs4::fs_std::FileExt::try_lock_exclusive(&lock).map_err(failed)? {
        return Err("Basalt is already open.".to_owned());
    }

    let (settings, loaded) = store.load().map_err(|e| match e {
        LoadError::Newer => "Your Basalt data was saved by a newer version. Update Basalt to \
                             open it. Nothing was changed."
            .to_owned(),
        LoadError::Io(e) => failed(e),
    })?;
    let (width, height) = settings.window.unwrap_or((1164.0, 729.0));
    let size = [width.clamp(800.0, 4000.0), height.clamp(500.0, 3000.0)];
    let engine = Shared::new(Engine::new(store, settings, loaded));

    let icon = eframe::icon_data::from_png_bytes(include_bytes!("../../packaging/basalt.png"))
        .map_err(|e| e.to_string())?;
    #[cfg_attr(not(windows), allow(unused_mut))]
    let mut options = eframe::NativeOptions {
        viewport: egui::ViewportBuilder::default()
            .with_app_id("basalt")
            .with_title("Basalt")
            .with_icon(icon)
            .with_inner_size(size)
            .with_min_inner_size([800.0, 500.0]),
        persist_window: false,
        ..Default::default()
    };
    #[cfg(windows)]
    {
        use eframe::wgpu::PresentMode;
        let surface = &mut options.wgpu_options.surface;
        match std::env::var("BASALT_PRESENT").as_deref() {
            Ok("now") => surface.present_mode = PresentMode::AutoNoVsync,
            Ok("one") => surface.desired_maximum_frame_latency = Some(1),
            _ => {}
        }
    }
    eframe::run_native(
        "Basalt",
        options,
        Box::new(|cc| {
            let ctx = cc.egui_ctx.clone();
            engine
                .clone()
                .run(notify::Desktop::default(), move || ctx.request_repaint());
            Ok(Box::new(ui::App::new(&cc.egui_ctx, engine, minimized)))
        }),
    )
    .map_err(|e| format!("Basalt couldn't open its window: {e}"))
}

struct Args {
    dir: PathBuf,
    minimized: bool,
}

/// `--data-dir <path>` keeps a test run away from a person's real data.
/// `--minimized` is how the sign-in entry starts Basalt.
fn args() -> Result<Args, String> {
    let (mut dir, mut minimized) = (None, false);
    let mut args = std::env::args_os().skip(1);
    while let Some(a) = args.next() {
        match a.to_str() {
            Some("--data-dir") => {
                dir = Some(
                    args.next()
                        .map(PathBuf::from)
                        .ok_or("--data-dir needs a folder.")?,
                );
            }
            Some("--minimized") => minimized = true,
            _ => return Err(format!("Basalt doesn't know {}.", a.to_string_lossy())),
        }
    }
    let dir = dir
        .or_else(system::data_dir)
        .ok_or("Basalt couldn't find your home folder.")?;
    Ok(Args { dir, minimized })
}
