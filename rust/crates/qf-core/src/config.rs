use crate::model::EntryKind;
use std::fs;
use std::io::Write;
use std::path::{Path, PathBuf};
use std::sync::{Mutex, OnceLock};

#[derive(Clone, Debug, PartialEq, Eq)]
pub struct RecentItem {
    pub path: String,
    pub name: String,
    pub kind: String,
}

#[derive(Clone, Debug)]
pub struct Config {
    pub auto_start: bool,
    pub first_run: bool,
    pub show_welcome: bool,
    pub hotkey: String,
    pub max_results: usize,
    pub roots: Vec<String>,
    pub recent: Vec<RecentItem>,
}

impl Default for Config {
    fn default() -> Self {
        Self {
            auto_start: true,
            first_run: true,
            show_welcome: true,
            hotkey: "Alt+Space".into(),
            max_results: 8,
            roots: Vec::new(),
            recent: Vec::new(),
        }
    }
}

pub fn data_directory() -> PathBuf {
    if let Ok(dir) = std::env::var("QUICKFIND_DATA_DIR") {
        if !dir.is_empty() {
            if let Ok(path) = fs::canonicalize(&dir).or_else(|_| Ok::<_, std::io::Error>(PathBuf::from(&dir))) {
                return path;
            }
        }
    }
    let base = std::env::var_os("LOCALAPPDATA")
        .map(PathBuf::from)
        .unwrap_or_else(std::env::temp_dir);
    base.join("QuickFind")
}

pub fn config_path() -> PathBuf {
    data_directory().join("config.xml")
}

/// Deliberately distinct from the .NET build's `index.tsv`: both versions read
/// the same `config.xml`, but keep their caches separate so they can coexist.
pub fn index_cache_path() -> PathBuf {
    data_directory().join("index-rust.tsv")
}

pub fn log_path() -> PathBuf {
    data_directory().join("quickfind.log")
}

/// Conservative fallback defaults for pure-core callers/tests. The Windows
/// application passes known-folder (redirected Desktop etc.) defaults instead.
pub fn fallback_default_roots() -> Vec<String> {
    let mut roots = Vec::new();
    if let Some(home) = std::env::var_os("USERPROFILE") {
        let home = PathBuf::from(home);
        for name in ["Desktop", "Downloads", "Documents", "Pictures", "Music", "Videos"] {
            let path = home.join(name);
            if path.is_dir() {
                roots.push(clean_path(&path.to_string_lossy()));
            }
        }
    }
    roots
}

fn clean_path(value: &str) -> String {
    let path = Path::new(value);
    let s = path.to_string_lossy().trim_end_matches(['\\', '/']).to_string();
    if s.is_empty() { "\\".into() } else { s }
}

impl Config {
    pub fn load() -> Self {
        Self::load_with_defaults(fallback_default_roots())
    }

    pub fn load_with_defaults(defaults: Vec<String>) -> Self {
        let path = config_path();
        let mut config = match fs::read_to_string(&path) {
            Ok(xml) => parse_xml(&xml).unwrap_or_else(|error| {
                log(format_args!("读取配置失败: {error}"));
                Config::default()
            }),
            Err(_) => Config::default(),
        };
        // Normalize just like the C# loader.
        let mut deduped = Vec::new();
        for mut root in config.roots.drain(..) {
            if root.trim().is_empty() {
                continue;
            }
            let normalized = clean_path(&root);
            let normalized = if Path::new(&normalized).is_absolute() {
                normalized
            } else {
                std::env::current_dir()
                    .map(|cwd| cwd.join(&normalized))
                    .unwrap_or_else(|_| PathBuf::from(&normalized))
                    .to_string_lossy()
                    .trim_end_matches(['\\', '/'])
                    .to_string()
            };
            root = normalized;
            if !deduped.iter().any(|x: &String| x.eq_ignore_ascii_case(&root)) {
                deduped.push(root);
            }
        }
        if deduped.is_empty() {
            deduped = defaults;
        }
        config.roots = deduped;
        if config.hotkey.trim().is_empty() {
            config.hotkey = "Alt+Space".into();
        }
        if !(4..=10).contains(&config.max_results) {
            config.max_results = 8;
        }
        config
    }

    pub fn try_save(&self) -> Result<(), String> {
        let dir = data_directory();
        fs::create_dir_all(&dir).map_err(|e| format!("无法创建数据目录: {e}"))?;
        let path = config_path();
        let temp = path.with_extension("xml.tmp");
        fs::write(&temp, serialize_xml(self)).map_err(|e| format!("无法写入配置: {e}"))?;
        if fs::rename(&temp, &path).is_err() {
            fs::copy(&temp, &path).map_err(|e| format!("无法保存配置: {e}"))?;
            let _ = fs::remove_file(&temp);
        }
        Ok(())
    }

    /// Existing call sites ignore persistence failures; interactive actions use
    /// `try_save` so they can report an error and roll back.
    pub fn save(&self) {
        if let Err(error) = self.try_save() {
            log(format_args!("{error}"));
        }
    }

    pub fn add_recent(&mut self, path: &str, name: &str, kind: EntryKind, max: usize) {
        if path.is_empty() {
            return;
        }
        self.recent.retain(|item| !item.path.eq_ignore_ascii_case(path));
        self.recent.insert(
            0,
            RecentItem {
                path: path.to_string(),
                name: name.to_string(),
                kind: kind.as_str().to_string(),
            },
        );
        self.recent.truncate(max);
    }

    pub fn clear_recent(&mut self) -> usize {
        let removed = self.recent.len();
        self.recent.clear();
        removed
    }
}

fn serialize_xml(config: &Config) -> String {
    let mut out = String::new();
    out.push_str("<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n");
    out.push_str("<QuickFindConfig xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">\r\n");
    out.push_str(&format!("  <AutoStart>{}</AutoStart>\r\n", config.auto_start));
    out.push_str(&format!("  <FirstRun>{}</FirstRun>\r\n", config.first_run));
    out.push_str(&format!("  <ShowWelcome>{}</ShowWelcome>\r\n", config.show_welcome));
    out.push_str(&format!("  <Hotkey>{}</Hotkey>\r\n", escape_text(&config.hotkey)));
    out.push_str(&format!("  <MaxResults>{}</MaxResults>\r\n", config.max_results));
    if config.roots.is_empty() {
        out.push_str("  <Roots />\r\n");
    } else {
        out.push_str("  <Roots>\r\n");
        for root in &config.roots {
            out.push_str(&format!("    <string>{}</string>\r\n", escape_text(root)));
        }
        out.push_str("  </Roots>\r\n");
    }
    if config.recent.is_empty() {
        out.push_str("  <Recent />\r\n");
    } else {
        out.push_str("  <Recent>\r\n");
        for item in &config.recent {
            out.push_str(&format!(
                "    <RecentItem path=\"{}\" name=\"{}\" kind=\"{}\" />\r\n",
                escape_attr(&item.path),
                escape_attr(&item.name),
                escape_attr(&item.kind)
            ));
        }
        out.push_str("  </Recent>\r\n");
    }
    out.push_str("</QuickFindConfig>");
    out
}

fn parse_xml(xml: &str) -> Result<Config, String> {
    if !xml.contains("<QuickFindConfig") {
        return Err("root element missing".into());
    }
    let mut config = Config::default();
    config.auto_start = bool_tag(xml, "AutoStart").unwrap_or(true);
    config.first_run = bool_tag(xml, "FirstRun").unwrap_or(true);
    config.show_welcome = bool_tag(xml, "ShowWelcome").unwrap_or(true);
    config.hotkey = text_tag(xml, "Hotkey").unwrap_or_else(|| "Alt+Space".into());
    config.max_results = text_tag(xml, "MaxResults")
        .and_then(|x| x.parse::<usize>().ok())
        .unwrap_or(8);

    if let Some(block) = block(xml, "Roots") {
        config.roots = elements(&block, "string")
            .into_iter()
            .map(|x| unescape(x.trim()))
            .filter(|x| !x.is_empty())
            .collect();
    }
    if let Some(block) = block(xml, "Recent") {
        let bytes = block.as_bytes();
        let mut offset = 0;
        while let Some(start_rel) = block[offset..].find("<RecentItem") {
            let start = offset + start_rel;
            let Some(end_rel) = block[start..].find('>') else { break };
            let end = start + end_rel;
            let tag = &block[start..=end];
            let path = attribute(tag, "path");
            let name = attribute(tag, "name");
            let kind = attribute(tag, "kind");
            if let Some(path) = path.filter(|p| !p.is_empty()) {
                config.recent.push(RecentItem {
                    path,
                    name: name.unwrap_or_default(),
                    kind: kind.unwrap_or_else(|| "File".into()),
                });
            }
            offset = end + 1;
            if offset >= bytes.len() {
                break;
            }
        }
    }
    Ok(config)
}

fn text_tag(xml: &str, tag: &str) -> Option<String> {
    let open = format!("<{tag}>");
    let close = format!("</{tag}>");
    let start = xml.find(&open)? + open.len();
    let len = xml[start..].find(&close)?;
    Some(unescape(&xml[start..start + len]))
}

fn bool_tag(xml: &str, tag: &str) -> Option<bool> {
    text_tag(xml, tag).map(|x| x.trim().eq_ignore_ascii_case("true"))
}

fn block(xml: &str, tag: &str) -> Option<String> {
    let open = format!("<{tag}>");
    let close = format!("</{tag}>");
    if let Some(start) = xml.find(&format!("<{tag} />")).or_else(|| xml.find(&format!("<{tag}/>"))) {
        let _ = start;
        return Some(String::new());
    }
    let start = xml.find(&open)? + open.len();
    let len = xml[start..].find(&close)?;
    Some(xml[start..start + len].to_string())
}

fn elements(block: &str, tag: &str) -> Vec<String> {
    let open = format!("<{tag}>");
    let close = format!("</{tag}>");
    let mut out = Vec::new();
    let mut rest = block;
    while let Some(start) = rest.find(&open) {
        rest = &rest[start + open.len()..];
        let Some(len) = rest.find(&close) else { break };
        out.push(rest[..len].to_string());
        rest = &rest[len + close.len()..];
    }
    out
}

fn attribute(tag: &str, name: &str) -> Option<String> {
    let needle = format!("{name}=\"");
    let mut rest = tag;
    let start = rest.find(&needle)? + needle.len();
    rest = &rest[start..];
    let end = rest.find('"')?;
    Some(unescape(&rest[..end]))
}

fn escape_text(value: &str) -> String {
    value
        .replace('&', "&amp;")
        .replace('<', "&lt;")
        .replace('>', "&gt;")
}

fn escape_attr(value: &str) -> String {
    escape_text(value)
        .replace('"', "&quot;")
        .replace('\'', "&apos;")
}

fn unescape(value: &str) -> String {
    let mut out = String::with_capacity(value.len());
    let mut rest = value;
    while let Some(pos) = rest.find('&') {
        out.push_str(&rest[..pos]);
        rest = &rest[pos..];
        let Some(end) = rest.find(';') else {
            out.push_str(rest);
            return out;
        };
        let entity = &rest[1..end];
        let decoded = match entity {
            "amp" => Some('&'),
            "lt" => Some('<'),
            "gt" => Some('>'),
            "quot" => Some('"'),
            "apos" => Some('\''),
            e if e.starts_with("#x") || e.starts_with("#X") => {
                u32::from_str_radix(&e[2..], 16).ok().and_then(char::from_u32)
            }
            e if e.starts_with('#') => e[1..].parse::<u32>().ok().and_then(char::from_u32),
            _ => None,
        };
        if let Some(ch) = decoded {
            out.push(ch);
        } else {
            out.push_str(&rest[..=end]);
        }
        rest = &rest[end + 1..];
    }
    out.push_str(rest);
    out
}

static LOG_LOCK: OnceLock<Mutex<()>> = OnceLock::new();

pub fn log(args: std::fmt::Arguments<'_>) {
    let _guard = LOG_LOCK.get_or_init(|| Mutex::new(())).lock();
    let path = log_path();
    if let Some(parent) = path.parent() {
        let _ = fs::create_dir_all(parent);
    }
    if let Ok(mut file) = fs::OpenOptions::new().create(true).append(true).open(path) {
        let _ = writeln!(file, "{}  {}", utc_timestamp(), args);
    }
}

fn utc_timestamp() -> String {
    let seconds = std::time::SystemTime::now()
        .duration_since(std::time::UNIX_EPOCH)
        .map(|d| d.as_secs() as i64)
        .unwrap_or(0);
    let days = seconds.div_euclid(86_400);
    let day = seconds.rem_euclid(86_400);
    // Civil date from Unix day number (Howard Hinnant's algorithm).
    let z = days + 719_468;
    let era = z.div_euclid(146_097);
    let doe = z - era * 146_097;
    let yoe = (doe - doe / 1_460 + doe / 36_524 - doe / 146_096) / 365;
    let y = yoe + era * 400;
    let doy = doe - (365 * yoe + yoe / 4 - yoe / 100);
    let mp = (5 * doy + 2) / 153;
    let d = doy - (153 * mp + 2) / 5 + 1;
    let m = if mp < 10 { mp + 3 } else { mp - 9 };
    let y = if m <= 2 { y + 1 } else { y };
    format!(
        "{y:04}-{m:02}-{d:02} {:02}:{:02}:{:02} UTC",
        day / 3600,
        (day % 3600) / 60,
        day % 60
    )
}

#[macro_export]
macro_rules! qf_log {
    ($($arg:tt)*) => { $crate::config::log(format_args!($($arg)*)) };
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn xml_round_trip_preserves_unicode_paths_and_history() {
        let mut config = Config::default();
        config.first_run = false;
        config.show_welcome = false;
        config.roots = vec![r"F:\桌面".into(), r"C:\A & B\<docs>".into()];
        config.add_recent(r"C:\A & B\报告.txt", r#"报告 "一""#, EntryKind::File, 8);
        config.add_recent("shell:AppsFolder\\demo", "示例 & 应用", EntryKind::Application, 8);
        let xml = serialize_xml(&config);
        let parsed = parse_xml(&xml).expect("parse own XML");
        assert_eq!(parsed.roots, config.roots);
        assert_eq!(parsed.recent, config.recent);
        assert!(!parsed.first_run);
        assert!(!parsed.show_welcome);
    }

    #[test]
    fn recent_entries_dedupe_and_clear() {
        let mut config = Config::default();
        config.add_recent(r"C:\one.txt", "one.txt", EntryKind::File, 8);
        config.add_recent(r"C:\two", "two", EntryKind::Folder, 8);
        config.add_recent(r"c:\ONE.txt", "one.txt", EntryKind::File, 8);
        assert_eq!(config.recent.len(), 2);
        assert_eq!(config.recent[0].name, "one.txt");
        assert_eq!(config.clear_recent(), 2);
        assert!(config.recent.is_empty());
    }
}
