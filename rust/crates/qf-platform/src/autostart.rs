use std::env;
use winreg::enums::{HKEY_CURRENT_USER, KEY_READ, KEY_WRITE};
use winreg::RegKey;

const RUN_KEY: &str = r"Software\Microsoft\Windows\CurrentVersion\Run";
const VALUE_NAME: &str = "QuickFind";

fn is_isolated() -> bool {
    env::var("QUICKFIND_DATA_DIR")
        .map(|v| !v.is_empty())
        .unwrap_or(false)
}

/// A development/preview binary in `target\` or `dist\` must not silently take
/// over the installed app's Run entry just because the shared config has
/// AutoStart=true. Only an installed copy manages the user's autostart, unless
/// the user explicitly opts in.
fn should_leave_registry_alone() -> bool {
    if is_isolated() {
        return true;
    }
    if env::var("QUICKFIND_MANAGE_AUTOSTART").map(|v| v == "1").unwrap_or(false) {
        return false;
    }
    let Ok(exe) = env::current_exe() else { return true };
    let exe = exe.canonicalize().unwrap_or(exe);
    let Some(local) = env::var_os("LOCALAPPDATA") else { return true };
    let programs = std::path::PathBuf::from(local).join("Programs");
    let installed_rust = programs.join("QuickFind-Rust");
    let installed_main = programs.join("QuickFind");
    !(exe.starts_with(&installed_rust) || exe.starts_with(&installed_main))
}

pub fn is_auto_start_enabled() -> bool {
    let Ok(key) = RegKey::predef(HKEY_CURRENT_USER).open_subkey_with_flags(RUN_KEY, KEY_READ) else {
        return false;
    };
    key.get_value::<String, _>(VALUE_NAME).is_ok()
}

pub fn apply_auto_start(enabled: bool) -> Result<(), String> {
    if should_leave_registry_alone() {
        return Ok(());
    }
    let hkcu = RegKey::predef(HKEY_CURRENT_USER);
    if enabled {
        let exe = env::current_exe().map_err(|e| format!("无法取得程序路径: {e}"))?;
        let (key, _) = hkcu
            .create_subkey(RUN_KEY)
            .map_err(|e| format!("无法打开开机启动项: {e}"))?;
        let _ = key.delete_value(VALUE_NAME);
        let (key, _) = hkcu
            .create_subkey(RUN_KEY)
            .map_err(|e| format!("无法写入开机启动项: {e}"))?;
        key.set_value(VALUE_NAME, &format!("\"{}\" --startup", exe.display()))
            .map_err(|e| format!("无法写入开机启动项: {e}"))?;
    } else {
        let Ok(key) = hkcu.open_subkey_with_flags(RUN_KEY, KEY_READ | KEY_WRITE) else {
            return Ok(());
        };
        match key.delete_value(VALUE_NAME) {
            Ok(()) => {}
            Err(error) if error.kind() == std::io::ErrorKind::NotFound => {}
            Err(error) => return Err(format!("无法移除开机启动项: {error}")),
        }
    }
    Ok(())
}
