use std::collections::HashMap;

use notify_rust::{Notification, Urgency};

/// Desktop notifications. `false` means nobody saw it.
pub trait Notifier: Send {
    fn show(&mut self, about: &str, title: &str, body: &str, urgent: bool) -> bool;
}

/// One notification per app, replaced as things change rather than piled up.
#[derive(Default)]
pub struct Desktop {
    ids: HashMap<String, u32>,
}

impl Notifier for Desktop {
    fn show(&mut self, about: &str, title: &str, body: &str, urgent: bool) -> bool {
        let mut n = Notification::new();
        n.appname("Basalt")
            .summary(title)
            .body(&escape(body))
            .icon("basalt");
        // Urgent ones carry a deadline, so they show even when others are held.
        n.urgency(if urgent {
            Urgency::Critical
        } else {
            Urgency::Normal
        });
        n.timeout(10_000);
        if let Some(id) = self.ids.get(about) {
            n.id(*id);
        }
        match n.show() {
            Ok(handle) => {
                self.ids.insert(about.to_owned(), handle.id());
                true
            }
            Err(_) => false,
        }
    }
}

/// Notification bodies are read as markup.
fn escape(text: &str) -> String {
    text.replace('&', "&amp;")
        .replace('<', "&lt;")
        .replace('>', "&gt;")
}
