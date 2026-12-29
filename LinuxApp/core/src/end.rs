//! Getting out of a sprint. The way out gets harder as the shield gets
//! stronger, and there is always one.

use chrono::{DateTime, Duration, Utc};

use crate::round1;
use crate::settings::Session;
use crate::shield::Shield;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum EndFlow {
    /// Inside the first two minutes: nothing is recorded.
    Cancel,
    Immediate,
    Confirm,
    Sealed,
}

pub fn grace_period() -> Duration {
    Duration::minutes(2)
}

pub fn flow(shield: Shield, elapsed: Duration) -> EndFlow {
    if elapsed < grace_period() {
        return EndFlow::Cancel;
    }
    match shield {
        Shield::Soft => EndFlow::Immediate,
        Shield::Firm => EndFlow::Confirm,
        Shield::Sealed => EndFlow::Sealed,
    }
}

pub fn button_label(flow: EndFlow) -> &'static str {
    match flow {
        EndFlow::Cancel => "Cancel sprint",
        EndFlow::Immediate => "End sprint",
        EndFlow::Confirm => "End sprint…",
        EndFlow::Sealed => "I need to stop",
    }
}

/// Sprints ended early in the last seven days, at any shield.
pub fn ended_early_recently(sessions: &[Session], now: DateTime<Utc>) -> u32 {
    sessions
        .iter()
        .filter(|s| s.ended_early() && s.ended > now - Duration::days(7))
        .count() as u32
}

/// The wait before "End anyway" works. Sealed's doubles with each recent early
/// end, up to five minutes.
pub fn wait(flow: EndFlow, ended_early_recently: u32) -> Duration {
    match flow {
        EndFlow::Cancel | EndFlow::Immediate => Duration::zero(),
        EndFlow::Confirm => Duration::seconds(5),
        EndFlow::Sealed => Duration::seconds((30_i64 << ended_early_recently.min(8)).min(300)),
    }
}

pub fn wait_text(left: Duration) -> String {
    let seconds = (left.num_milliseconds().max(0) + 999) / 1000;
    if seconds >= 60 {
        format!("You can end it in {}:{:02}.", seconds / 60, seconds % 60)
    } else {
        format!("You can end it in {seconds} s.")
    }
}

/// Said before Start, so the cost is known before the sprint is chosen.
pub fn sealed_cost(ended_early_recently: u32) -> String {
    let seconds = wait(EndFlow::Sealed, ended_early_recently).num_seconds();
    let wait = if seconds >= 120 {
        format!("{}-minute", seconds / 60)
    } else {
        format!("{seconds}-second")
    };
    let line = format!("Ending a Sealed sprint early takes a {wait} wait and a typed sentence.");
    if ended_early_recently > 0 {
        line + " The wait grows with each sprint ended early in the last 7 days."
    } else {
        line
    }
}

pub fn momentum_after_ending_early(score: f64, shield: Shield) -> f64 {
    let left = match shield {
        Shield::Sealed => score * 0.7 - 5.0,
        _ => score * 0.85 - 2.0,
    };
    round1(left.max(0.0))
}

/// Forgiving about case and spacing, strict about the words. An empty phrase
/// never matches.
pub fn phrase_matches(typed: &str, phrase: &str) -> bool {
    let spaced = |s: &str| {
        s.split_whitespace()
            .collect::<Vec<_>>()
            .join(" ")
            .to_lowercase()
    };
    let wanted = spaced(phrase);
    !wanted.is_empty() && spaced(typed) == wanted
}

const ADJECTIVES: [&str; 16] = [
    "quiet", "pale", "small", "green", "warm", "round", "clear", "soft", "wide", "cool", "tall",
    "light", "open", "bright", "gentle", "calm",
];
const NOUNS: [&str; 32] = [
    "river", "garden", "window", "stone", "cloud", "meadow", "lantern", "bridge", "forest",
    "candle", "pebble", "orchard", "valley", "feather", "kettle", "island", "blanket", "basket",
    "ladder", "sparrow", "willow", "pond", "hill", "path", "lamp", "field", "maple", "cedar",
    "fern", "brook", "shore", "moss",
];
const VERBS: [&str; 12] = [
    "rests", "settles", "glows", "floats", "leans", "stands", "turns", "hums", "sways", "shines",
    "rises", "grows",
];
const ADVERBS: [&str; 7] = [
    "gently", "softly", "quietly", "calmly", "evenly", "steadily", "lightly",
];
const PLACES: [&str; 8] = [
    "beside", "near", "under", "behind", "beyond", "above", "below", "past",
];

/// The sentence a Sealed sprint asks for: eight plain words, new each time.
pub fn sealed_sentence(seed: u64) -> String {
    let mut state = seed;
    let mut pick = |len: usize| {
        // SplitMix64: this only needs variety, not secrecy.
        state = state.wrapping_add(0x9E37_79B9_7F4A_7C15);
        let mut z = state;
        z = (z ^ (z >> 30)).wrapping_mul(0xBF58_476D_1CE4_E5B9);
        z = (z ^ (z >> 27)).wrapping_mul(0x94D0_49BB_1331_11EB);
        ((z ^ (z >> 31)) % len as u64) as usize
    };
    let first = pick(NOUNS.len());
    let second = (first + 1 + pick(NOUNS.len() - 1)) % NOUNS.len();
    format!(
        "the {} {} {} {} {} the {}",
        ADJECTIVES[pick(ADJECTIVES.len())],
        NOUNS[first],
        VERBS[pick(VERBS.len())],
        ADVERBS[pick(ADVERBS.len())],
        PLACES[pick(PLACES.len())],
        NOUNS[second],
    )
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn the_way_out_gets_harder_with_the_shield() {
        let later = Duration::minutes(2);
        assert_eq!(
            flow(Shield::Sealed, Duration::seconds(119)),
            EndFlow::Cancel
        );
        assert_eq!(flow(Shield::Soft, later), EndFlow::Immediate);
        assert_eq!(flow(Shield::Firm, later), EndFlow::Confirm);
        assert_eq!(flow(Shield::Sealed, later), EndFlow::Sealed);
    }

    #[test]
    fn the_sealed_wait_doubles_and_stops_at_five_minutes() {
        let waits: Vec<_> = [0, 1, 2, 3, 4, 99]
            .map(|n| wait(EndFlow::Sealed, n).num_seconds())
            .into();
        assert_eq!(waits, [30, 60, 120, 240, 300, 300]);
        assert_eq!(wait(EndFlow::Confirm, 9).num_seconds(), 5);
    }

    #[test]
    fn momentum_matches_windows() {
        assert_eq!(momentum_after_ending_early(100.0, Shield::Firm), 83.0);
        assert_eq!(momentum_after_ending_early(100.0, Shield::Sealed), 65.0);
        assert_eq!(momentum_after_ending_early(1.0, Shield::Soft), 0.0);
    }

    #[test]
    fn only_the_shown_sentence_ends_a_sealed_sprint() {
        for seed in 0..500 {
            let words = sealed_sentence(seed);
            let words: Vec<_> = words.split(' ').collect();
            assert_eq!(words.len(), 8);
            assert_ne!(words[2], words[7]);
        }
        let sentence = sealed_sentence(7);
        assert!(phrase_matches(
            &format!("  {}  ", sentence.to_uppercase()),
            &sentence
        ));
        assert!(!phrase_matches("end my sprint", &sentence));
        assert!(!phrase_matches("", ""));
    }
}
