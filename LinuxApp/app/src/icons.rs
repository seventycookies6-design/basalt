//! App icons, kept once loaded. Without one, an app gets its first letter.

use std::collections::HashMap;

use egui::{Context, Id, TextureHandle, TextureId, TextureOptions};

const SIZE: u32 = 64;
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
        let image = crate::catalog::icon(icon, SIZE);
        let handle = image.map(|i| ctx.load_texture(icon, i, TextureOptions::LINEAR));
        ctx.data_mut(|d| {
            d.get_temp_mut_or_default::<Loaded>(key)
                .insert(icon.to_owned(), handle.clone());
        });
        handle
    });
    handle.map(|h| h.id())
}
