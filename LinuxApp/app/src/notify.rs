use std::collections::HashMap;

use notify_rust::{Notification, Urgency};
use zbus::{Connection, Proxy, block_on};

/// Desktop notifications. `false` means nobody saw it.
pub trait Notifier: Send {
    fn show(&mut self, about: &str, title: &str, body: &str, urgent: bool) -> bool;

    /// Whether notifications are being held back, as far as the desktop says.
    fn paused(&mut self) -> bool {
        false
    }
}

/// One notification per app, replaced as things change rather than piled up.
#[derive(Default)]
pub struct Desktop {
    ids: HashMap<String, u32>,
    bus: Option<Connection>,
}

impl Desktop {
    fn says(&self, interface: &str, property: &str) -> bool {
        let Some(bus) = &self.bus else { return false };
        block_on(async {
            let service = "org.freedesktop.Notifications";
            let path = "/org/freedesktop/Notifications";
            Proxy::new(bus, service, path, interface)
                .await?
                .get_property::<bool>(property)
                .await
        })
        .unwrap_or(false)
    }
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

    /// `Inhibited` is the shared name for do not disturb; dunst has its own.
    /// A desktop that offers neither gives no way to tell.
    fn paused(&mut self) -> bool {
        if self.bus.is_none() {
            self.bus = block_on(Connection::session()).ok();
        }
        self.says("org.freedesktop.Notifications", "Inhibited")
            || self.says("org.dunstproject.cmd0", "paused")
    }
}

/// Notification bodies are read as markup.
fn escape(text: &str) -> String {
    text.replace('&', "&amp;")
        .replace('<', "&lt;")
        .replace('>', "&gt;")
}
