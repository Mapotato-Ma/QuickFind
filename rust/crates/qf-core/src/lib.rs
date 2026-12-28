//! QuickFind's platform-independent core.
//!
//! The crate intentionally knows nothing about Win32 or egui. That keeps search,
//! ranking, configuration, file indexing and future feature providers easy to
//! test and reuse.

pub mod calculator;
pub mod config;
pub mod index;
pub mod model;
pub mod search;

pub use config::{Config, RecentItem};
pub use model::{Entry, EntryKind};
pub use search::{QueryProvider, SearchEngine};
