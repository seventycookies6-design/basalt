//! The settings file. A save replaces the file in one step and keeps the one
//! before it; a damaged file is set aside, never overwritten.

use std::fs::{self, OpenOptions};
use std::io::{self, Write};
#[cfg(unix)]
use std::os::unix::fs::{DirBuilderExt, OpenOptionsExt};
use std::path::{Path, PathBuf};

use crate::settings::{SCHEMA, Settings};

#[derive(Debug, PartialEq, Eq)]
pub enum Loaded {
    Fresh,
    Ok,
    /// The main file was damaged or missing, so the previous save was used.
    FromBackup,
    /// Neither was the previous save, so the newest daily copy was used.
    FromCopy,
    /// Nothing was readable. The damaged file was kept beside the new one.
    Unreadable,
}

#[derive(Debug)]
pub enum LoadError {
    /// Written by a newer Basalt: opening it could lose what it holds.
    Newer,
    Io(io::Error),
}

pub struct Store {
    dir: PathBuf,
}

impl Store {
    pub fn open(dir: &Path) -> io::Result<Self> {
        // Windows already keeps other people out of a profile folder.
        let mut builder = fs::DirBuilder::new();
        #[cfg(unix)]
        builder.mode(0o700);
        builder.recursive(true).create(dir)?;
        Ok(Self {
            dir: dir.to_owned(),
        })
    }

    pub fn dir(&self) -> &Path {
        &self.dir
    }

    fn file(&self) -> PathBuf {
        self.dir.join("settings.json")
    }

    fn backup(&self) -> PathBuf {
        self.dir.join("settings.json.bak")
    }

    pub fn load(&self) -> Result<(Settings, Loaded), LoadError> {
        let main = read(&self.file())?;
        if let Read::Good(s) = main {
            return Ok((*s, Loaded::Ok));
        }
        let damaged = matches!(main, Read::Damaged);
        if damaged {
            let stamp = chrono::Utc::now().format("%Y%m%d-%H%M%S");
            fs::rename(
                self.file(),
                self.dir.join(format!("settings.unreadable-{stamp}.json")),
            )
            .map_err(LoadError::Io)?;
        }
        let backup = read(&self.backup())?;
        if let Read::Good(s) = backup {
            return Ok((*s, Loaded::FromBackup));
        }
        if !damaged && matches!(backup, Read::Missing) {
            return Ok((Settings::default(), Loaded::Fresh));
        }
        let copies = self.copies().map_err(LoadError::Io)?;
        Ok(match copies.iter().find_map(|c| self.open_copy(c)) {
            Some(s) => (s, Loaded::FromCopy),
            None => (Settings::default(), Loaded::Unreadable),
        })
    }

    /// Keeps a copy from each of the last seven days Basalt was used. The first
    /// save of a day keeps what the day started with.
    fn keep_a_copy(&self) -> io::Result<()> {
        let today = chrono::Local::now().format("%Y-%m-%d");
        let copy = self.dir.join(format!("settings.day-{today}.json"));
        if copy.exists() || !self.file().exists() {
            return Ok(());
        }
        fs::copy(self.file(), copy)?;
        for old in self.copies()?.into_iter().skip(7) {
            fs::remove_file(old)?;
        }
        Ok(())
    }

    /// The daily copies, newest first.
    pub fn copies(&self) -> io::Result<Vec<PathBuf>> {
        let mut list: Vec<_> = fs::read_dir(&self.dir)?
            .flatten()
            .map(|e| e.path())
            .filter(|p| {
                let name = p
                    .file_name()
                    .unwrap_or_default()
                    .to_string_lossy()
                    .into_owned();
                name.starts_with("settings.day-") && name.ends_with(".json")
            })
            .collect();
        list.sort();
        list.reverse();
        Ok(list)
    }

    /// What a copy holds, if it can be read.
    pub fn open_copy(&self, copy: &Path) -> Option<Settings> {
        match read(copy) {
            Ok(Read::Good(s)) => Some(*s),
            _ => None,
        }
    }

    pub fn save(&self, settings: &Settings) -> io::Result<()> {
        if settings.backups {
            self.keep_a_copy()?;
        }
        let new = self.dir.join("settings.json.new");
        let mut options = OpenOptions::new();
        #[cfg(unix)]
        options.mode(0o600);
        let mut file = options.write(true).create(true).truncate(true).open(&new)?;
        file.write_all(&serde_json::to_vec_pretty(settings)?)?;
        file.sync_all()?;
        if self.file().exists() {
            fs::rename(self.file(), self.backup())?;
        }
        fs::rename(&new, self.file())?;
        // Windows has no way to flush a folder.
        #[cfg(unix)]
        fs::File::open(&self.dir)?.sync_all()?;
        Ok(())
    }

    /// Removes every file Basalt keeps here, and nothing else.
    pub fn delete_everything(&self) -> io::Result<()> {
        for entry in fs::read_dir(&self.dir)? {
            let path = entry?.path();
            let name = path
                .file_name()
                .unwrap_or_default()
                .to_string_lossy()
                .into_owned();
            if name.starts_with("settings.") {
                fs::remove_file(path)?;
            }
        }
        Ok(())
    }
}

enum Read {
    Good(Box<Settings>),
    Damaged,
    Missing,
}

fn read(path: &Path) -> Result<Read, LoadError> {
    let bytes = match fs::read(path) {
        Ok(bytes) => bytes,
        Err(e) if e.kind() == io::ErrorKind::NotFound => return Ok(Read::Missing),
        Err(e) => return Err(LoadError::Io(e)),
    };
    let Ok(value) = serde_json::from_slice::<serde_json::Value>(&bytes) else {
        return Ok(Read::Damaged);
    };
    if value
        .get("schema")
        .and_then(|v| v.as_u64())
        .is_some_and(|v| v > SCHEMA as u64)
    {
        return Err(LoadError::Newer);
    }
    Ok(serde_json::from_value(value).map_or(Read::Damaged, |s| Read::Good(Box::new(s))))
}

#[cfg(test)]
mod tests {
    use super::*;

    fn store(name: &str) -> Store {
        let dir = std::env::temp_dir().join(format!("basalt-test-{}-{name}", std::process::id()));
        let _ = fs::remove_dir_all(&dir);
        Store::open(&dir).unwrap()
    }

    fn with_momentum(momentum: f64) -> Settings {
        Settings {
            momentum,
            ..Default::default()
        }
    }

    #[test]
    fn settings_round_trip_and_only_the_owner_can_read_them() {
        let s = store("round-trip");
        assert_eq!(s.load().unwrap().1, Loaded::Fresh);
        s.save(&with_momentum(12.5)).unwrap();
        assert_eq!(s.load().unwrap(), (with_momentum(12.5), Loaded::Ok));
        #[cfg(unix)]
        {
            use std::os::unix::fs::PermissionsExt;
            let mode = fs::metadata(s.file()).unwrap().permissions().mode();
            assert_eq!(mode & 0o777, 0o600);
        }
        fs::remove_dir_all(s.dir()).unwrap();
    }

    #[test]
    fn a_damaged_file_falls_back_to_the_last_save_and_is_kept() {
        let s = store("damaged");
        s.save(&with_momentum(1.0)).unwrap();
        s.save(&with_momentum(2.0)).unwrap();
        fs::write(s.file(), b"{ half a fi").unwrap();
        assert_eq!(s.load().unwrap(), (with_momentum(1.0), Loaded::FromBackup));
        // The next save must not push the damaged file over the good backup.
        s.save(&with_momentum(3.0)).unwrap();
        assert_eq!(s.load().unwrap().0.momentum, 3.0);
        let kept = fs::read_dir(s.dir())
            .unwrap()
            .flatten()
            .any(|e| e.file_name().to_string_lossy().contains("unreadable"));
        assert!(kept);
        s.delete_everything().unwrap();
        assert_eq!(fs::read_dir(s.dir()).unwrap().count(), 0);
        fs::remove_dir_all(s.dir()).unwrap();
    }

    #[test]
    fn a_week_of_daily_copies_is_kept_and_today_is_not_overwritten() {
        let s = store("copies");
        for day in 1..=8 {
            fs::write(
                s.dir().join(format!("settings.day-2026-01-0{day}.json")),
                "{}",
            )
            .unwrap();
        }
        s.save(&with_momentum(1.0)).unwrap();
        s.save(&with_momentum(2.0)).unwrap();
        s.save(&with_momentum(3.0)).unwrap();
        let copies = s.copies().unwrap();
        assert_eq!(copies.len(), 7);
        assert_eq!(s.open_copy(&copies[0]).unwrap().momentum, 1.0);
        // With the save and the one before it both damaged, the copy is used.
        fs::write(s.file(), "{").unwrap();
        fs::write(s.backup(), "{").unwrap();
        let (found, how) = s.load().unwrap();
        assert_eq!((found.momentum, how), (1.0, Loaded::FromCopy));
        fs::remove_dir_all(s.dir()).unwrap();
    }

    #[test]
    fn a_file_from_a_newer_version_is_left_alone() {
        let s = store("newer");
        fs::write(s.file(), br#"{"schema": 99}"#).unwrap();
        assert!(matches!(s.load(), Err(LoadError::Newer)));
        assert_eq!(fs::read(s.file()).unwrap(), br#"{"schema": 99}"#);
        fs::remove_dir_all(s.dir()).unwrap();
    }
}
