//! Finds icons in the folders launchers use.

use std::path::PathBuf;

use egui::ColorImage;

const THEMES: &[&str] = &["hicolor", "Cosmic", "Pop", "Adwaita", "Yaru", "breeze"];
const SIZES: &[&str] = &[
    "64x64", "128x128", "48x48", "256x256", "scalable", "512x512", "32x32", "96x96",
];

/// The app's icon at this size, square.
pub fn icon(icon: &str, size: u32) -> Option<ColorImage> {
    load(&find(icon)?, size)
}

fn find(icon: &str) -> Option<PathBuf> {
    if icon.starts_with('/') {
        return Some(icon.into());
    }
    let name = icon
        .strip_suffix(".png")
        .or_else(|| icon.strip_suffix(".svg"))
        .unwrap_or(icon);
    if name.contains('/') {
        return None;
    }
    let dirs = crate::catalog::data_dirs();
    let in_themes = dirs.iter().flat_map(|d| {
        THEMES.iter().flat_map(move |t| {
            SIZES
                .iter()
                .map(move |s| d.join("icons").join(t).join(s).join("apps"))
        })
    });
    in_themes
        .chain(dirs.iter().map(|d| d.join("pixmaps")))
        .flat_map(|d| ["png", "svg"].map(|e| d.join(format!("{name}.{e}"))))
        .find(|p| p.is_file())
}

fn load(path: &std::path::Path, size: u32) -> Option<ColorImage> {
    if std::fs::metadata(path).ok()?.len() > 4 * 1024 * 1024 {
        return None;
    }
    let bytes = std::fs::read(path).ok()?;
    if path.extension().is_some_and(|e| e == "svg") {
        let tree = resvg::usvg::Tree::from_data(&bytes, &Default::default()).ok()?;
        let mut map = resvg::tiny_skia::Pixmap::new(size, size)?;
        let scale = size as f32 / tree.size().width().max(tree.size().height());
        let fit = resvg::tiny_skia::Transform::from_scale(scale, scale);
        resvg::render(&tree, fit, &mut map.as_mut());
        return Some(ColorImage::from_rgba_premultiplied(
            [size as usize; 2],
            map.data(),
        ));
    }
    let image = image::load_from_memory_with_format(&bytes, image::ImageFormat::Png).ok()?;
    let image = image
        .resize_exact(size, size, image::imageops::FilterType::Triangle)
        .to_rgba8();
    Some(ColorImage::from_rgba_unmultiplied(
        [size as usize; 2],
        &image,
    ))
}
