//! QuickFind GNU build patch.
//!
//! egui-winit depends on `webbrowser`, whose Windows backend links `shlwapi`
//! through `AssocQueryStringW`. QuickFind never calls `webbrowser::open`
//! (it launches URLs through `ShellExecuteW` in `qf-platform`), and the GNU
//! toolchain used for this build does not ship `libshlwapi.a`. Keeping the
//! same public entry point without that unused import lets the GUI link.

use crate::{Browser, BrowserOptions, Error, Result, TargetType};

pub(super) fn open_browser_internal(
    _browser: Browser,
    _target: &TargetType,
    _options: &BrowserOptions,
) -> Result<()> {
    Err(Error::other(
        "webbrowser backend is not enabled in this GNU build; QuickFind uses qf-platform",
    ))
}
