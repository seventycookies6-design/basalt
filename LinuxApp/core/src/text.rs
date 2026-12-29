//! Times and dates in words, and the lines more than one screen says.

use std::sync::OnceLock;

use chrono::{Datelike, NaiveDate, NaiveDateTime, NaiveTime, Timelike, Weekday};

use crate::shield::Shield;

/// How this person's system writes times and dates.
struct Style {
    twelve_hour: bool,
    month_first: bool,
}

fn style() -> &'static Style {
    static STYLE: OnceLock<Style> = OnceLock::new();
    STYLE.get_or_init(|| {
        let set = |k: &str| std::env::var(k).ok().filter(|v| !v.is_empty());
        let locale = set("LC_ALL")
            .or_else(|| set("LC_TIME"))
            .or_else(|| set("LANG"));
        let locale = locale.unwrap_or_default();
        let region = locale
            .split(['.', '@'])
            .next()
            .and_then(|l| l.split_once('_'))
            .map(|l| l.1);
        let one_of = |list: &[&str]| region.is_none_or(|r| list.contains(&r));
        Style {
            twelve_hour: one_of(&["US", "CA", "AU", "NZ", "IN", "PH", "PK", "BD", "EG", "MY"]),
            month_first: one_of(&["US", "PH"]),
        }
    })
}

pub fn time(t: impl Timelike) -> String {
    if style().twelve_hour {
        let (pm, hour) = t.hour12();
        format!("{hour}:{:02} {}", t.minute(), if pm { "PM" } else { "AM" })
    } else {
        format!("{:02}:{:02}", t.hour(), t.minute())
    }
}

pub fn minute_of_day(minute: u32) -> String {
    let minute = minute.min(24 * 60 - 1);
    time(NaiveTime::from_hms_opt(minute / 60, minute % 60, 0).unwrap_or_default())
}

pub fn date(d: NaiveDate) -> String {
    if style().month_first {
        format!("{}/{}/{}", d.month(), d.day(), d.year())
    } else {
        d.format("%d/%m/%Y").to_string()
    }
}

/// "Dec 22", or "22 Dec" where the day is written first.
pub fn day_month(d: NaiveDate) -> String {
    d.format(if style().month_first {
        "%b %-d"
    } else {
        "%-d %b"
    })
    .to_string()
}

/// "Tuesday, December 22", beside Today's title.
pub fn long_day(d: NaiveDate) -> String {
    d.format(if style().month_first {
        "%A, %B %-d"
    } else {
        "%A, %-d %B"
    })
    .to_string()
}

pub fn day(d: NaiveDate, today: NaiveDate) -> String {
    if d.year() == today.year() {
        format!("{} {}", d.format("%a"), day_month(d))
    } else {
        format!("{} {}", d.format("%a"), date(d))
    }
}

pub fn day_time(t: NaiveDateTime, today: NaiveDate) -> String {
    format!("{}, {}", day(t.date(), today), time(t))
}

pub fn range(start: NaiveDate, end: NaiveDate, today: NaiveDate) -> String {
    if start.year() == today.year() && end.year() == today.year() {
        format!("{} – {}", day_month(start), day_month(end))
    } else {
        format!("{} – {}", date(start), date(end))
    }
}

/// Minutes into the day from what someone typed: `22:30`, `2230`, `10:30 pm`,
/// `10pm`.
pub fn parse_time(typed: &str) -> Option<u32> {
    let text = typed
        .trim()
        .to_lowercase()
        .replace(['\u{202f}', '\u{a0}', ' ', '.'], "");
    let (digits, half) = match (text.strip_suffix("am"), text.strip_suffix("pm")) {
        (Some(d), _) => (d, Some(0)),
        (_, Some(d)) => (d, Some(12)),
        _ => (text.as_str(), None),
    };
    let number = |s: &str| {
        (1..=2).contains(&s.len()).then_some(())?;
        s.bytes()
            .all(|b| b.is_ascii_digit())
            .then(|| s.parse::<u32>().ok())?
    };
    let (hour, minute) = match digits.split_once(':') {
        Some((h, m)) if m.len() == 2 => (number(h)?, number(m)?),
        Some(_) => return None,
        None if digits.len() == 4 && digits.is_ascii() => {
            (number(&digits[..2])?, number(&digits[2..])?)
        }
        // A bare number could be an hour or a length, so it needs am or pm.
        None if half.is_some() => (number(digits)?, 0),
        None => return None,
    };
    let hour = match half {
        Some(add) if (1..=12).contains(&hour) => hour % 12 + add,
        Some(_) => return None,
        None => hour,
    };
    (hour < 24 && minute < 60).then_some(hour * 60 + minute)
}

pub fn not_a_time(typed: &str, example: u32) -> String {
    format!(
        "\"{}\" isn't a valid time. Type it like {}.",
        typed.trim(),
        minute_of_day(example)
    )
}

pub fn days(chosen: &[Weekday]) -> String {
    const WEEK: [Weekday; 7] = [
        Weekday::Mon,
        Weekday::Tue,
        Weekday::Wed,
        Weekday::Thu,
        Weekday::Fri,
        Weekday::Sat,
        Weekday::Sun,
    ];
    let at: Vec<usize> = (0..7).filter(|i| chosen.contains(&WEEK[*i])).collect();
    match at.as_slice() {
        [] => "No days".into(),
        [0, 1, 2, 3, 4, 5, 6] => "Every day".into(),
        [0, 1, 2, 3, 4] => "Weekdays".into(),
        [5, 6] => "Weekends".into(),
        [first, .., last] if at.len() >= 3 && last - first == at.len() - 1 => {
            format!("{}–{}", WEEK[*first], WEEK[*last])
        }
        _ => at
            .iter()
            .map(|i| WEEK[*i].to_string())
            .collect::<Vec<_>>()
            .join(", "),
    }
}

/// "1 app", "3 apps".
pub fn count(n: usize, one: &str, many: &str) -> String {
    format!("{n} {}", if n == 1 { one } else { many })
}

pub fn app_count(n: usize) -> String {
    if n == 0 {
        "No apps yet".into()
    } else {
        count(n, "app", "apps")
    }
}

pub fn sprint_plan(minutes: u32, cycle: u32) -> String {
    match cycle {
        2 => format!("Two {minutes}-minute sprints with breaks"),
        3 => format!("Three {minutes}-minute sprints with breaks"),
        4 => format!("Four {minutes}-minute sprints with breaks"),
        _ => format!("One {minutes}-minute sprint"),
    }
}

pub fn today_facts(sprints: usize, minutes: u32) -> String {
    let minutes_text = count(minutes as usize, "minute focused", "minutes focused");
    match (sprints, minutes) {
        (0, 0) => "No sprint yet today".into(),
        (0, _) => format!("{minutes_text} today"),
        (n, 0) => count(n, "sprint today", "sprints today"),
        (n, _) => format!(
            "{}, {minutes_text}",
            count(n, "sprint today", "sprints today")
        ),
    }
}

pub fn streak(days: u32) -> String {
    if days == 0 {
        "No streak yet".into()
    } else {
        format!("{days}-day streak")
    }
}

pub fn momentum_change(delta: i64, from: i64) -> String {
    match delta {
        0 => format!("Unchanged today, at {from}"),
        d if d > 0 => format!("Up {d} today, from {from}"),
        d => format!(
            "Down {} today, from {from}. It recovers with your next sprint.",
            -d
        ),
    }
}

pub fn distractions(closed: u32, nudges: u32) -> String {
    let mut parts = Vec::new();
    if closed > 0 {
        parts.push(format!("closed {}", count(closed as usize, "app", "apps")));
    }
    if nudges > 0 {
        parts.push(format!(
            "sent {}",
            count(nudges as usize, "nudge", "nudges")
        ));
    }
    if parts.is_empty() {
        "No blocked app was opened.".into()
    } else {
        format!("Basalt {}.", parts.join(" and "))
    }
}

pub fn blocked_so_far(blocks: u32) -> String {
    match blocks {
        0 => "Nothing blocked so far".into(),
        n => format!(
            "{} blocked so far",
            count(n as usize, "distraction", "distractions")
        ),
    }
}

pub fn holding(shield: Shield, apps: usize, resumed: bool) -> String {
    let lead = if resumed {
        "Sprint resumed"
    } else {
        "Basalt is holding"
    };
    if apps == 0 {
        format!("{lead} at {}.", shield.name())
    } else {
        format!(
            "{lead}. {} blocked at {}.",
            count(apps, "app", "apps"),
            shield.name()
        )
    }
}

/// The start of a coming event: a time today, "Tomorrow, 5:00 PM", "Fri, 5:00 PM".
pub fn when(start: NaiveDateTime, now: NaiveDateTime) -> String {
    match (start.date() - now.date()).num_days() {
        d if d <= 0 => time(start),
        1 => format!("Tomorrow, {}", time(start)),
        _ => format!("{}, {}", start.format("%a"), time(start)),
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use Weekday::*;

    #[test]
    fn times_are_read_the_way_people_type_them() {
        for (typed, minute) in [
            ("22:30", Some(1350)),
            ("2230", Some(1350)),
            ("7:05", Some(425)),
            ("10:30 PM", Some(1350)),
            ("10 pm", Some(1320)),
            ("12:00 am", Some(0)),
            ("12pm", Some(720)),
            ("24:00", None),
            ("13:00 pm", None),
            ("7:5", None),
            ("8", None),
            ("soon", None),
            ("", None),
        ] {
            assert_eq!(parse_time(typed), minute, "{typed}");
        }
    }

    #[test]
    fn days_read_as_words() {
        assert_eq!(days(&[Fri, Mon, Tue, Wed, Thu]), "Weekdays");
        assert_eq!(days(&[Sun, Sat]), "Weekends");
        assert_eq!(days(&[Tue, Wed, Thu]), "Tue–Thu");
        assert_eq!(days(&[Mon, Fri]), "Mon, Fri");
        assert_eq!(days(&[]), "No days");
    }
}
