use qf_core::model::{Entry, EntryKind};
use std::collections::HashSet;
use std::env;
use std::fs;
use std::path::{Path, PathBuf};
use winreg::enums::{HKEY_CURRENT_USER, HKEY_LOCAL_MACHINE};
use winreg::RegKey;

const USER_SHELL_FOLDERS: &str = r"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders";
const DOWNLOAD_GUID: &str = "{374DE290-123F-4565-9164-39C4925E467B}";

fn expand_env(input: &str) -> String {
    let mut out = String::new();
    let mut rest = input;
    while let Some(start) = rest.find('%') {
        out.push_str(&rest[..start]);
        let after = &rest[start + 1..];
        if let Some(end) = after.find('%') {
            let name = &after[..end];
            if let Ok(value) = env::var(name) {
                out.push_str(&value);
            } else {
                out.push('%');
                out.push_str(name);
                out.push('%');
            }
            rest = &after[end + 1..];
        } else {
            out.push('%');
            rest = after;
            break;
        }
    }
    out.push_str(rest);
    out.trim_matches('"').to_string()
}

fn shell_folder(value_name: &str) -> Option<PathBuf> {
    let key = RegKey::predef(HKEY_CURRENT_USER)
        .open_subkey(USER_SHELL_FOLDERS)
        .ok()?;
    let raw: String = key.get_value(value_name).ok()?;
    let expanded = expand_env(&raw);
    (!expanded.is_empty()).then(|| PathBuf::from(expanded))
}

fn clean(path: &Path) -> Option<String> {
    if !path.is_dir() {
        return None;
    }
    let text = path.to_string_lossy().trim_end_matches(['\\', '/']).to_string();
    (!text.is_empty()).then_some(text)
}

/// Default search scope, honoring redirected known folders (this user's Desktop
/// is `F:\桌面`, not `%USERPROFILE%\Desktop`).
pub fn default_search_roots() -> Vec<String> {
    let mut out: Vec<String> = Vec::new();
    let mut push = |path: PathBuf| {
        if let Some(text) = clean(&path) {
            if !out.iter().any(|x| x.eq_ignore_ascii_case(&text)) {
                out.push(text);
            }
        }
    };
    for value_name in ["Desktop", "Personal", "My Pictures", "My Music", "My Video", DOWNLOAD_GUID] {
        if let Some(path) = shell_folder(value_name) {
            push(path);
        }
    }
    if let Some(home) = env::var_os("USERPROFILE") {
        let home = PathBuf::from(home);
        push(home.join("Downloads"));
        push(home.join("Documents"));
        push(home.join("Pictures"));
        push(home.join("Music"));
        push(home.join("Videos"));
    }
    out
}

/// The real current-user Desktop plus Public Desktop, both honoring redirection.
pub fn desktop_directories() -> Vec<(PathBuf, &'static str)> {
    let mut out = Vec::new();
    if let Some(directory) = shell_folder("Desktop").or_else(|| env::var_os("USERPROFILE").map(|home| PathBuf::from(home).join("Desktop"))) {
        out.push((directory, "Desktop"));
    }
    let public = env::var_os("PUBLIC")
        .map(PathBuf::from)
        .unwrap_or_else(|| PathBuf::from(r"C:\Users\Public"));
    out.push((public.join("Desktop"), "Desktop"));
    out
}

fn skip_shortcut(name: &str) -> bool {
    let lower = name.to_lowercase();
    [
        "uninstall",
        "卸载",
        "readme",
        "documentation",
        "release notes",
        "website",
        "manual",
        "手册",
        "license",
        "许可",
        "帮助",
        "faq",
        "example",
        "示例",
        "changelog",
        "revision history",
    ]
    .iter()
    .any(|word| lower.contains(word))
}

fn walk_shortcuts(dir: &Path, origin: &'static str, depth: u8, out: &mut Vec<Entry>) {
    if depth > 8 {
        return;
    }
    let Ok(children) = fs::read_dir(dir) else { return };
    for child in children.flatten() {
        let path = child.path();
        let Ok(meta) = fs::symlink_metadata(&path) else { continue };
        if meta.file_type().is_symlink() {
            continue;
        }
        let Some(name) = path.file_name().and_then(|x| x.to_str()) else { continue };
        if meta.is_dir() {
            if name.starts_with('.') {
                continue;
            }
            walk_shortcuts(&path, origin, depth + 1, out);
            continue;
        }
        let ext = path.extension().and_then(|x| x.to_str()).unwrap_or("").to_ascii_lowercase();
        if ext != "lnk" && ext != "url" {
            continue;
        }
        if skip_shortcut(name) {
            continue;
        }
        let stem = path.file_stem().and_then(|x| x.to_str()).unwrap_or(name);
        if stem.is_empty() {
            continue;
        }
        let path_text = path.to_string_lossy().to_string();
        let mut entry = Entry::new(stem, &path_text, EntryKind::Application)
            .with_keywords(format!("{stem} 应用 application"))
            .with_origin(origin);
        entry.target = path_text;
        entry.launch_path = path.to_string_lossy().to_string();
        out.push(entry);
    }
}

fn add_builtin(out: &mut Vec<Entry>) {
    let system_root = env::var("SystemRoot").unwrap_or_else(|_| r"C:\Windows".into());
    let sys32 = PathBuf::from(&system_root).join("System32");
    let specs: &[(&str, PathBuf, &str)] = &[
        ("记事本", sys32.join("notepad.exe"), "notepad 记事本 文本"),
        ("计算器", sys32.join("calc.exe"), "calc calculator 计算器"),
        ("画图", sys32.join("mspaint.exe"), "paint mspaint 画图"),
        ("任务管理器", sys32.join("taskmgr.exe"), "taskmgr task manager 任务管理器"),
        ("命令提示符", sys32.join("cmd.exe"), "cmd command prompt 命令提示符 终端"),
        ("Windows PowerShell", sys32.join(r"WindowsPowerShell\v1.0\powershell.exe"), "powershell pwsh 终端"),
        ("文件资源管理器", PathBuf::from(&system_root).join("explorer.exe"), "explorer 文件资源管理器"),
    ];
    for (name, path, keywords) in specs {
        let text = path.to_string_lossy().to_string();
        let mut entry = Entry::new(*name, &text, EntryKind::Application)
            .with_keywords(*keywords)
            .with_origin("Builtin");
        entry.target = text;
        out.push(entry);
    }
}

fn add_app_paths(out: &mut Vec<Entry>) {
    for root in [HKEY_CURRENT_USER, HKEY_LOCAL_MACHINE] {
        let Ok(key) = RegKey::predef(root).open_subkey(r"Software\Microsoft\Windows\CurrentVersion\App Paths") else {
            continue;
        };
        for name in key.enum_keys().flatten() {
            let Ok(subkey) = key.open_subkey(&name) else { continue };
            let Ok(target) = subkey.get_value::<String, _>("") else { continue };
            let target = expand_env(target.trim());
            if target.is_empty() || !Path::new(&target).is_file() {
                continue;
            }
            let stem = Path::new(&name).file_stem().and_then(|x| x.to_str()).unwrap_or(&name);
            let mut entry = Entry::new(stem, &target, EntryKind::Application)
                .with_keywords(stem)
                .with_origin("Registry");
            entry.target = target;
            out.push(entry);
        }
    }
}

/// Enumerates Start Menu, real Desktop shortcuts, App Paths and built-in tools.
pub fn scan_app_catalog() -> Vec<Entry> {
    let mut apps = Vec::new();
    if let Some(appdata) = env::var_os("APPDATA") {
        walk_shortcuts(&PathBuf::from(appdata).join(r"Microsoft\Windows\Start Menu\Programs"), "StartMenu", 0, &mut apps);
    }
    if let Some(program_data) = env::var_os("ProgramData") {
        walk_shortcuts(&PathBuf::from(program_data).join(r"Microsoft\Windows\Start Menu\Programs"), "StartMenu", 0, &mut apps);
    }
    for (desktop, origin) in desktop_directories() {
        walk_shortcuts(&desktop, origin, 0, &mut apps);
    }
    add_builtin(&mut apps);
    add_app_paths(&mut apps);

    let mut seen_names: HashSet<String> = HashSet::new();
    let mut seen_paths: HashSet<String> = HashSet::new();
    apps.retain(|entry| {
        let name_key = entry.name.to_lowercase();
        let path_key = entry.path.to_lowercase();
        if seen_names.contains(&name_key) {
            return false;
        }
        if !path_key.is_empty() && seen_paths.contains(&path_key) {
            return false;
        }
        seen_names.insert(name_key);
        if !path_key.is_empty() {
            seen_paths.insert(path_key);
        }
        true
    });
    apps.sort_by(|a, b| a.name.to_lowercase().cmp(&b.name.to_lowercase()));
    apps
}
