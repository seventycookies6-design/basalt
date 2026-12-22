//! Basalt for Linux.

mod catalog;
mod engine;
mod icons;
mod kit;
mod notify;
mod processes;
mod theme;
mod ui;

use std::fs::OpenOptions;
use std::path::PathBuf;
use std::process::ExitCode;

use basalt_core::store::{LoadError, Store};
use engine::{Engine, Shared};
use notify::Notifier;

fn main() -> ExitCode {
    match start() {
        Ok(()) => ExitCode::SUCCESS,
        Err(message) => {
            // Started from a launcher there is no terminal to read this in.
            notify::Desktop::default().show("start", "Basalt", &message, false);
            eprintln!("{message}");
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
    let options = eframe::NativeOptions {
        viewport: egui::ViewportBuilder::default()
            .with_app_id("basalt")
            .with_title("Basalt")
            .with_icon(icon)
            .with_inner_size(size)
            .with_min_inner_size([800.0, 500.0]),
        persist_window: false,
        ..Default::default()
    };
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
    let set = |name| {
        std::env::var_os(name)
            .filter(|v| !v.is_empty())
            .map(PathBuf::from)
    };
    let dir = dir
        .or_else(|| {
            set("XDG_DATA_HOME")
                .or_else(|| set("HOME").map(|h| h.join(".local/share")))
                .map(|d| d.join("basalt"))
        })
        .ok_or("Basalt couldn't find your home folder.")?;
    Ok(Args { dir, minimized })
}
