//! Windows integration for QuickFind.
//!
//! Everything unsafe or OS-specific is kept behind this crate: global hotkey,
//! autostart registry, known folders, shell launching and app catalog scanning.

mod autostart;
mod catalog;
mod hotkey;
mod instance;
mod native;

pub use autostart::{apply_auto_start, is_auto_start_enabled};
pub use catalog::{default_search_roots, desktop_directories, scan_app_catalog};
pub use hotkey::{display_hotkey, spawn_hotkey, HotkeyEvent, HotkeyHandle};
pub use instance::{acquire_instance, InstanceLease};
pub use native::{
    alert, confirm, cursor_work_area, local_hhmm, local_time_text, open_containing, open_path,
    open_uri, pick_folder, run_as_admin,
};
