//! The journal as a file a person can keep.

use std::fmt::Write;

use chrono::{Local, NaiveDate};

use crate::settings::Session;

pub fn in_range(sessions: &[Session], from: NaiveDate, to: NaiveDate) -> Vec<&Session> {
    let (from, to) = (from.min(to), from.max(to));
    let mut list: Vec<_> = sessions
        .iter()
        .filter(|s| s.day() >= from && s.day() <= to)
        .collect();
    list.sort_by_key(|s| s.started);
    list
}

pub fn csv(sessions: &[&Session]) -> String {
    // The mark at the start tells spreadsheets the text is UTF-8.
    let mut out =
        "\u{feff}date (local),start (local),planned minutes,actual minutes,shield,completed,\
                   ended early,interrupted,distractions blocked,intention,journal\r\n"
            .to_owned();
    let yes = |b| if b { "yes" } else { "no" };
    for s in sessions {
        let started = s.started.with_timezone(&Local);
        let _ = write!(
            out,
            "{},{},{},{},{},{},{},{},{},{},{}\r\n",
            started.format("%Y-%m-%d"),
            started.format("%H:%M"),
            s.planned_minutes,
            minutes(s),
            s.shield.name(),
            yes(s.completed),
            yes(s.ended_early()),
            yes(s.interrupted),
            s.apps_closed + s.notices,
            cell(&s.intention),
            cell(&s.journal),
        );
    }
    out
}

fn minutes(s: &Session) -> f64 {
    (s.minutes() * 10.0).round() / 10.0
}

/// A cell that starts like a formula would run in a spreadsheet, so it is
/// marked as text.
fn cell(text: &str) -> String {
    let text = match text.chars().next() {
        Some('=' | '+' | '-' | '@' | '\t' | '\r') => format!("'{text}"),
        _ => text.to_owned(),
    };
    if text.contains([',', '"', '\r', '\n']) {
        format!("\"{}\"", text.replace('"', "\"\""))
    } else {
        text
    }
}

pub fn markdown(sessions: &[&Session], from: NaiveDate, to: NaiveDate) -> String {
    let mut out = format!(
        "# Basalt journal\n\n{} to {}. Times are local.\n\n",
        from.min(to),
        from.max(to)
    );
    let mut days: Vec<_> = sessions.iter().map(|s| s.day()).collect();
    days.dedup();
    for day in days.iter().rev() {
        let _ = write!(out, "## {day}\n\n");
        for s in sessions.iter().filter(|s| s.day() == *day) {
            let _ = writeln!(
                out,
                "- {} · {} min · {} · {}",
                s.started.with_timezone(&Local).format("%H:%M"),
                minutes(s),
                s.shield.name(),
                s.outcome().to_lowercase()
            );
            if !s.intention.trim().is_empty() {
                let _ = writeln!(out, "  - Intention: {}", line(&s.intention));
            }
            if !s.journal.trim().is_empty() {
                let _ = writeln!(out, "  - {}", line(&s.journal));
            }
            out.push('\n');
        }
    }
    if days.is_empty() {
        out.push_str("No sprints in this range.\n");
    }
    out
}

fn line(text: &str) -> String {
    let text = text.split_whitespace().collect::<Vec<_>>().join(" ");
    if text.starts_with(['#', '-', '*', '>', '+', '|', '`']) {
        format!("\\{text}")
    } else {
        text
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_note_cannot_break_the_file_or_run_as_a_formula() {
        assert_eq!(cell("=HYPERLINK(1)"), "'=HYPERLINK(1)");
        assert_eq!(cell("a \"b\", c\nd"), "\"a \"\"b\"\", c\nd\"");
        let s = Session {
            journal: "# not\na heading".into(),
            ..Default::default()
        };
        assert!(markdown(&[&s], s.day(), s.day()).contains("  - \\# not a heading\n"));
        assert_eq!(csv(&[&s]).lines().count(), 3);
    }
}
