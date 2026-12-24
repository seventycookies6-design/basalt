use serde::{Deserialize, Serialize};

#[derive(Clone, Copy, Debug, Default, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "lowercase")]
pub enum Shield {
    Soft,
    #[default]
    Firm,
    Sealed,
}

impl Shield {
    pub const ALL: [Shield; 3] = [Shield::Soft, Shield::Firm, Shield::Sealed];

    pub fn name(self) -> &'static str {
        match self {
            Shield::Soft => "Soft",
            Shield::Firm => "Firm",
            Shield::Sealed => "Sealed",
        }
    }

    /// What the shield does. Keep it to what `blocker` really does.
    pub fn promise(self) -> &'static str {
        match self {
            Shield::Soft => "Notes distractions and nudges you.",
            Shield::Firm if cfg!(windows) => "Warns you, then closes blocked apps.",
            Shield::Sealed if cfg!(windows) => {
                "Closes blocked apps and locks the list until the sprint ends."
            }
            Shield::Firm => "Warns you, then asks blocked apps to close.",
            Shield::Sealed => {
                "Asks blocked apps to close, and locks the list until the sprint ends."
            }
        }
    }

    pub fn best_for(self) -> &'static str {
        match self {
            Shield::Soft => "Best for classes or light work.",
            Shield::Firm => "Best for homework.",
            Shield::Sealed => "Best for exams and deep work.",
        }
    }

    pub fn closes_apps(self) -> bool {
        self != Shield::Soft
    }
}
