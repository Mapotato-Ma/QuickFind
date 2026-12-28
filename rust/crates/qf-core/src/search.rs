use crate::calculator;
use crate::model::{Entry, EntryKind};
use std::cmp::Ordering;
use std::path::Path;

/// One scored result returned by an extensible query provider.
#[derive(Clone, Debug)]
pub struct ScoredEntry {
    pub entry: Entry,
    pub score: i32,
}

impl ScoredEntry {
    pub fn new(entry: Entry, score: i32) -> Self {
        Self { entry, score }
    }
}

/// Read-only data available to providers during a query. Keeping this as a
/// struct (rather than a growing argument list) leaves room for future
/// services such as translation caches or user preferences.
pub struct ProviderContext<'a> {
    pub apps: &'a [Entry],
    pub max_results: usize,
}

/// Extension point for searchable features. A future `qf-translate` crate can
/// implement this trait, return normal `Entry` values and register itself with
/// `SearchEngine::register_provider`; ranking, rendering, clipboard, recent
/// items and config stay in the shared pipeline.
pub trait QueryProvider: Send + Sync {
    fn id(&self) -> &'static str;

    /// Commands exposed in `>` command mode. A provider may contribute its own.
    fn commands(&self) -> Vec<Entry> {
        Vec::new()
    }

    /// Return zero or more scored hits. Providers that call remote services can
    /// keep their own async runtime/cache behind `&self`; the UI thread only
    /// calls this non-blocking method.
    fn query(
        &self,
        _query: &str,
        _command_mode: bool,
        _ctx: &ProviderContext<'_>,
    ) -> Vec<ScoredEntry> {
        Vec::new()
    }
}

pub struct CommandProvider {
    commands: Vec<Entry>,
}

impl Default for CommandProvider {
    fn default() -> Self {
        let specs = [
            ("设置", "settings", "settings 设置 preferences options"),
            ("重建索引", "rebuild", "rebuild reindex refresh 刷新"),
            ("打开数据目录", "data", "data directory config folder 配置"),
            ("隐藏窗口", "hide", "hide close 关闭"),
            ("退出", "quit", "quit exit 退出程序"),
        ];
        Self {
            commands: specs
                .iter()
                .map(|(name, id, keywords)| {
                    let mut entry = Entry::new(*name, "", EntryKind::Command)
                        .with_keywords(*keywords)
                        .with_origin("Builtin");
                    entry.command_id = (*id).to_string();
                    entry
                })
                .collect(),
        }
    }
}

impl QueryProvider for CommandProvider {
    fn id(&self) -> &'static str {
        "builtin.commands"
    }

    fn commands(&self) -> Vec<Entry> {
        self.commands.clone()
    }

    fn query(&self, query: &str, command_mode: bool, _ctx: &ProviderContext<'_>) -> Vec<ScoredEntry> {
        if !command_mode {
            return Vec::new();
        }
        let tokens: Vec<&str> = query.split_whitespace().collect();
        self.commands
            .iter()
            .filter_map(|entry| {
                let score = score_entry(entry, query, &tokens, true);
                (score > 0).then(|| ScoredEntry::new(entry.clone(), score))
            })
            .collect()
    }
}

pub struct CalculatorProvider;

impl QueryProvider for CalculatorProvider {
    fn id(&self) -> &'static str {
        "builtin.calculator"
    }

    fn query(&self, query: &str, command_mode: bool, _ctx: &ProviderContext<'_>) -> Vec<ScoredEntry> {
        if command_mode {
            return Vec::new();
        }
        let Some(value) = calculator::try_evaluate(query) else {
            return Vec::new();
        };
        let formatted = calculator::format(value);
        let mut entry = Entry::new(formatted.clone(), "", EntryKind::Calculator)
            .with_keywords("计算 calculator calc")
            .with_origin("Builtin")
            .with_provider("builtin.calculator");
        entry.expression = query.to_string();
        entry.result_text = formatted;
        vec![ScoredEntry::new(entry, 2_000_000)]
    }
}

pub struct SearchEngine {
    files: Vec<Entry>,
    apps: Vec<Entry>,
    providers: Vec<Box<dyn QueryProvider>>,
}

impl Default for SearchEngine {
    fn default() -> Self {
        Self::new()
    }
}

impl SearchEngine {
    pub fn new() -> Self {
        let mut engine = Self {
            files: Vec::new(),
            apps: Vec::new(),
            providers: Vec::new(),
        };
        engine.register_provider(Box::new(CommandProvider::default()));
        engine.register_provider(Box::new(CalculatorProvider));
        engine
    }

    pub fn register_provider(&mut self, provider: Box<dyn QueryProvider>) {
        self.providers.push(provider);
    }

    pub fn provider_ids(&self) -> Vec<&'static str> {
        self.providers.iter().map(|p| p.id()).collect()
    }

    pub fn set_files(&mut self, files: Vec<Entry>) {
        self.files = files;
    }

    pub fn set_apps(&mut self, apps: Vec<Entry>) {
        self.apps = apps;
    }

    pub fn apps(&self) -> &[Entry] {
        &self.apps
    }

    pub fn file_count(&self) -> usize {
        self.files.len()
    }

    pub fn app_count(&self) -> usize {
        self.apps.len()
    }

    pub fn query(&self, raw: &str, max_results: usize) -> Vec<Entry> {
        let trimmed = raw.trim();
        if trimmed.is_empty() || max_results == 0 {
            return Vec::new();
        }
        let command_mode = trimmed.starts_with('>');
        let query = if command_mode {
            trimmed[1..].trim()
        } else {
            trimmed
        };
        if command_mode && query.is_empty() {
            let mut results = Vec::new();
            for provider in &self.providers {
                for command in provider.commands() {
                    if results.len() >= max_results {
                        return results;
                    }
                    results.push(command);
                }
            }
            return results;
        }
        let tokens: Vec<&str> = query.split_whitespace().collect();
        if tokens.is_empty() {
            return Vec::new();
        }

        let mut matches: Vec<ScoredEntry> = Vec::with_capacity(256);
        for app in &self.apps {
            let score = score_entry(app, query, &tokens, false);
            if score > 0 {
                matches.push(ScoredEntry::new(app.clone(), score));
            }
        }
        for file in &self.files {
            let score = score_entry(file, query, &tokens, false);
            if score > 0 {
                matches.push(ScoredEntry::new(file.clone(), score));
            }
        }
        let ctx = ProviderContext {
            apps: &self.apps,
            max_results,
        };
        for provider in &self.providers {
            matches.extend(provider.query(query, command_mode, &ctx));
        }
        matches.sort_by(compare_scored);
        matches.truncate(max_results);
        matches.into_iter().map(|hit| hit.entry).collect()
    }
}

fn compare_scored(a: &ScoredEntry, b: &ScoredEntry) -> Ordering {
    b.score
        .cmp(&a.score)
        .then_with(|| kind_rank(a.entry.kind).cmp(&kind_rank(b.entry.kind)))
        .then_with(|| a.entry.name.chars().count().cmp(&b.entry.name.chars().count()))
        .then_with(|| {
            a.entry
                .name
                .to_lowercase()
                .cmp(&b.entry.name.to_lowercase())
        })
}

fn kind_rank(kind: EntryKind) -> u8 {
    match kind {
        EntryKind::Application => 0,
        EntryKind::Command => 1,
        EntryKind::Folder => 2,
        EntryKind::Web => 3,
        _ => 4,
    }
}

fn score_entry(entry: &Entry, query: &str, tokens: &[&str], command_mode: bool) -> i32 {
    if entry.kind == EntryKind::Command && !command_mode {
        return -1;
    }
    let name_lower = entry.name.to_lowercase();
    let path_lower = entry.path.to_lowercase();
    let keywords_lower = entry.keywords.to_lowercase();
    let query_lower = query.to_lowercase();
    let mut token_score = 0i32;
    for token in tokens {
        let token_lower = token.to_lowercase();
        let in_name = name_lower.contains(&token_lower);
        let in_path = path_lower.contains(&token_lower);
        let in_keywords = !keywords_lower.is_empty() && keywords_lower.contains(&token_lower);
        if !in_name && !in_path && !in_keywords {
            return -1;
        }
        token_score += if in_name {
            30
        } else if in_keywords {
            24
        } else {
            8
        };
    }

    let mut score;
    if tokens.len() > 1 {
        score = 130 + token_score;
    } else if entry.kind == EntryKind::Command {
        score = score_name_loose(&entry.name, &query_lower);
        if score < 0 {
            return -1;
        }
    } else if matches!(entry.kind, EntryKind::File | EntryKind::Folder) {
        score = score_name_strict(&name_lower, &query_lower);
        let path_index = path_lower.find(&query_lower).map(|i| i as i32);
        if score < 0 {
            let Some(index) = path_index else { return -1 };
            score = 240 - index.min(120);
        } else if path_index.is_some() {
            score += 25;
        }
    } else {
        score = score_name_loose(&entry.name, &query_lower);
        if score < 0 {
            if let Some(index) = path_lower.find(&query_lower) {
                let _ = index;
                score = 170;
            } else if let Some(index) = keywords_lower.find(&query_lower) {
                score = 560 - (index as i32).min(120);
            } else {
                return -1;
            }
        } else if let Some(index) = keywords_lower.find(&query_lower) {
            let keyword_score = 560 - (index as i32).min(120);
            score = score.max(keyword_score);
        }
    }
    if entry.kind == EntryKind::Application {
        if let Some(index) = keywords_lower.find(&query_lower) {
            let keyword_score = 560 - (index as i32).min(120);
            score = score.max(keyword_score);
        }
    }
    match entry.kind {
        EntryKind::Application => {
            score += 400;
            if matches!(entry.origin.as_str(), "StartMenu" | "Desktop" | "Builtin") {
                score += 5;
            }
        }
        EntryKind::Command => score += 450,
        EntryKind::Folder => score += 12,
        EntryKind::Web => score += 200,
        _ => {}
    }
    score += token_score;
    score -= (entry.name.chars().count() as i32).min(60);
    score
}

fn score_name_loose(name: &str, query_lower: &str) -> i32 {
    let strict = score_name_strict(&name.to_lowercase(), query_lower);
    if strict >= 0 {
        return strict;
    }
    let fuzzy = fuzzy_score(name, query_lower);
    if fuzzy > 0 {
        300 + fuzzy
    } else {
        -1
    }
}

fn score_name_strict(name_lower: &str, query_lower: &str) -> i32 {
    if name_lower == query_lower {
        return 1000;
    }
    if name_lower.starts_with(query_lower) {
        return 760;
    }
    match name_lower.find(query_lower) {
        Some(index) => 560 - (index as i32).min(150),
        None => -1,
    }
}

fn fuzzy_score(text: &str, query_lower: &str) -> i32 {
    let text_chars: Vec<char> = text.chars().collect();
    let query_chars: Vec<char> = query_lower.chars().collect();
    if text_chars.is_empty() || query_chars.is_empty() || query_chars.len() > text_chars.len() {
        return -1;
    }
    let mut query_index = 0usize;
    let mut score = 0i32;
    let mut last_index: i32 = -2;
    let mut streak = 0i32;
    for (i, ch) in text_chars.iter().enumerate() {
        if query_index >= query_chars.len() {
            break;
        }
        let left = ch.to_lowercase().next().unwrap_or(*ch);
        if left != query_chars[query_index] {
            continue;
        }
        let i = i as i32;
        score += 12;
        if i == last_index + 1 {
            streak += 1;
            score += 6 * streak;
        } else {
            streak = 0;
            if last_index >= 0 {
                score -= (i - last_index - 1).min(6);
            }
        }
        last_index = i;
        query_index += 1;
        if query_index == query_chars.len() {
            score += (50 - (text_chars.len() as i32 - query_chars.len() as i32)).max(0);
            return score.max(1);
        }
    }
    -1
}

pub fn looks_like_target(text: &str) -> bool {
    let value = text.trim();
    if value.is_empty() {
        return false;
    }
    let lower = value.to_ascii_lowercase();
    if lower.starts_with("http://")
        || lower.starts_with("https://")
        || lower.starts_with("www.")
        || value.starts_with("\\\\")
        || lower.starts_with("shell:")
        || lower.starts_with("ms-")
    {
        return true;
    }
    if Path::new(value).exists() {
        return true;
    }
    let bytes = value.as_bytes();
    bytes.len() >= 3 && bytes[1] == b':' && (bytes[2] == b'\\' || bytes[2] == b'/')
}

#[cfg(test)]
mod tests {
    use super::*;

    fn app(name: &str, path: &str) -> Entry {
        Entry::new(name, path, EntryKind::Application).with_origin("StartMenu")
    }

    #[test]
    fn apps_rank_before_files_and_fuzzy_matching_works() {
        let mut engine = SearchEngine::new();
        engine.set_apps(vec![
            app("Visual Studio Code", r"C:\Program Files\VSCode\Code.exe"),
            app("Calculator", r"C:\Windows\System32\calc.exe"),
        ]);
        engine.set_files(vec![
            Entry::new("code-notes.txt", r"C:\Users\demo\Documents\code-notes.txt", EntryKind::File),
            Entry::new("Invoice 2026.pdf", r"C:\Users\demo\Downloads\Invoice 2026.pdf", EntryKind::File),
            Entry::new("Project Alpha.docx", r"C:\Users\demo\Documents\Project Alpha.docx", EntryKind::File),
        ]);
        assert_eq!(engine.query("code", 8)[0].name, "Visual Studio Code");
        assert_eq!(engine.query("calc", 8)[0].name, "Calculator");
        assert_eq!(engine.query("invoice", 8)[0].name, "Invoice 2026.pdf");
        assert!(engine.query("zzzzzz", 8).is_empty());
        assert!(!engine.query(">", 8).is_empty());
        assert_eq!(engine.query(">设置", 8)[0].command_id, "settings");
        assert_eq!(engine.query("2+2", 8)[0].result_text, "4");
    }

    #[test]
    fn custom_provider_can_plug_into_the_same_pipeline() {
        struct DemoTranslate;
        impl QueryProvider for DemoTranslate {
            fn id(&self) -> &'static str { "demo.translate" }
            fn query(&self, query: &str, _: bool, _: &ProviderContext<'_>) -> Vec<ScoredEntry> {
                if query == "tr hello" {
                    vec![ScoredEntry::new(
                        Entry::new("你好", "translate://hello", EntryKind::Web).with_provider(self.id()),
                        900_000,
                    )]
                } else { Vec::new() }
            }
        }
        let mut engine = SearchEngine::new();
        engine.register_provider(Box::new(DemoTranslate));
        let results = engine.query("tr hello", 8);
        assert_eq!(results[0].name, "你好");
        assert_eq!(results[0].provider, "demo.translate");
    }

    #[test]
    fn bare_numbers_are_not_calculations() {
        let engine = SearchEngine::new();
        assert!(engine.query("2026", 8).is_empty());
    }
}
