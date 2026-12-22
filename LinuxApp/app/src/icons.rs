//! App icons from the icon folders launchers use. Without one, an app gets its
//! first letter.

use std::collections::HashMap;
use std::path::PathBuf;

use egui::{ColorImage, Context, Id, TextureHandle, TextureId, TextureOptions};

const SIZE: u32 = 64;
const THEMES: &[&str] = &["hicolor", "Cosmic", "Pop", "Adwaita", "Yaru", "breeze"];
const SIZES: &[&str] = &[
    "64x64", "128x128", "48x48", "256x256", "scalable", "512x512", "32x32", "96x96",
];

type Loaded = HashMap<String, Option<TextureHandle>>;

pub fn texture(ctx: &Context, icon: &str) -> Option<TextureId> {
    if icon.is_empty() {
        return None;
    }
    let key = Id::unique("icons");
    let known = ctx
        .data(|d| d.get_temp::<Loaded>(key))
        .and_then(|l| l.get(icon).cloned());
    let handle = known.unwrap_or_else(|| {
        let image = find(icon).and_then(|path| load(&path));
        let handle = image.map(|i| ctx.load_texture(icon, i, TextureOptions::LINEAR));
        ctx.data_mut(|d| {
            d.get_temp_mut_or_default::<Loaded>(key)
                .insert(icon.to_owned(), handle.clone());
        });
        handle
    });
    handle.map(|h| h.id())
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

fn load(path: &std::path::Path) -> Option<ColorImage> {
    if std::fs::metadata(path).ok()?.len() > 4 * 1024 * 1024 {
        return None;
    }
    let bytes = std::fs::read(path).ok()?;
    if path.extension().is_some_and(|e| e == "svg") {
        let tree = resvg::usvg::Tree::from_data(&bytes, &Default::default()).ok()?;
        let mut map = resvg::tiny_skia::Pixmap::new(SIZE, SIZE)?;
        let scale = SIZE as f32 / tree.size().width().max(tree.size().height());
        let fit = resvg::tiny_skia::Transform::from_scale(scale, scale);
        resvg::render(&tree, fit, &mut map.as_mut());
        return Some(ColorImage::from_rgba_premultiplied(
            [SIZE as usize; 2],
            map.data(),
        ));
    }
    let image = image::load_from_memory_with_format(&bytes, image::ImageFormat::Png).ok()?;
    let image = image
        .resize_exact(SIZE, SIZE, image::imageops::FilterType::Triangle)
        .to_rgba8();
    Some(ColorImage::from_rgba_unmultiplied(
        [SIZE as usize; 2],
        &image,
    ))
}
