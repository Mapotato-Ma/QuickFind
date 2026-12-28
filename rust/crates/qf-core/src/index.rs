use crate::config;
use crate::model::{Entry, EntryKind};
use std::collections::HashSet;
use std::fs::{self, File};
use std::io::{BufRead, BufReader, BufWriter, Write};
use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicBool, AtomicU64, Ordering};
use std::sync::{mpsc::Sender, Arc, Mutex};
use std::thread;
use std::time::{Duration, Instant, SystemTime};

pub const MAX_ENTRIES: usize = 150_000;
const MAX_DEPTH: usize = 10;
const CACHE_HEADER: &str = "# QuickFind index rust-v1";

const SKIP_DIR_NAMES: &[&str] = &[
    "node_modules",
    ".git",
    ".svn",
    ".hg",
    "$RECYCLE.BIN",
    "System Volume Information",
    "AppData",
    "Windows",
    "ProgramData",
    "Program Files",
    "Program Files (x86)",
    "OneDriveTemp",
    "Config.Msi",
    "Recovery",
];

#[derive(Debug)]
pub enum IndexEvent {
    Progress { generation: u64, count: usize },
    Finished {
        generation: u64,
        files: Vec<Entry>,
        completed_at: SystemTime,
    },
    Failed { generation: u64, message: String },
}

pub struct FileIndex {
    cache_path: PathBuf,
    generation: Arc<AtomicU64>,
    cancel: Mutex<Option<Arc<AtomicBool>>>,
}

impl FileIndex {
    pub fn new(cache_path: impl Into<PathBuf>) -> Self {
        Self {
            cache_path: cache_path.into(),
            generation: Arc::new(AtomicU64::new(0)),
            cancel: Mutex::new(None),
        }
    }

    pub fn cache_path(&self) -> &Path {
        &self.cache_path
    }

    /// Load the Rust-owned cache. Returns files and the cache's build time.
    pub fn load_cache(&self) -> (Vec<Entry>, Option<SystemTime>) {
        let file = match File::open(&self.cache_path) {
            Ok(file) => file,
            Err(_) => return (Vec::new(), None),
        };
        let modified = fs::metadata(&self.cache_path).and_then(|m| m.modified()).ok();
        let reader = BufReader::new(file);
        let mut lines = reader.lines();
        let Some(Ok(first)) = lines.next() else {
            return (Vec::new(), None);
        };
        if !first.starts_with("# QuickFind index") {
            return (Vec::new(), None);
        }
        let mut files = Vec::new();
        for line in lines.flatten() {
            if files.len() >= MAX_ENTRIES {
                break;
            }
            let mut parts = line.splitn(3, '\t');
            let (Some(_stamp), Some(kind), Some(path)) = (parts.next(), parts.next(), parts.next()) else {
                continue;
            };
            if path.is_empty() {
                continue;
            }
            let name = Path::new(path.trim_end_matches(['\\', '/']))
                .file_name()
                .and_then(|n| n.to_str())
                .unwrap_or("");
            if name.is_empty() {
                continue;
            }
            let entry_kind = if kind == "1" { EntryKind::Folder } else { EntryKind::File };
            files.push(Entry::new(name, path, entry_kind).with_origin("Cache"));
        }
        if files.is_empty() {
            (files, None)
        } else {
            config::log(format_args!("已从 Rust 缓存载入文件索引: {}", files.len()));
            (files, modified)
        }
    }

    pub fn start_rebuild(
        &self,
        roots: Vec<String>,
        tx: Sender<IndexEvent>,
    ) -> u64 {
        let generation = self.generation.fetch_add(1, Ordering::SeqCst) + 1;
        let cancel = Arc::new(AtomicBool::new(false));
        if let Ok(mut guard) = self.cancel.lock() {
            if let Some(previous) = guard.take() {
                previous.store(true, Ordering::SeqCst);
            }
            *guard = Some(cancel.clone());
        }
        let cache_path = self.cache_path.clone();
        let gen = generation;
        let worker = thread::Builder::new()
            .name("QuickFind.FileIndex".into())
            .spawn(move || {
                let started = Instant::now();
                let mut files = Vec::with_capacity(60_000);
                'roots: for raw in roots {
                    if cancel.load(Ordering::Relaxed) || files.len() >= MAX_ENTRIES {
                        break;
                    }
                    if raw.trim().is_empty() {
                        continue;
                    }
                    let root = PathBuf::from(&raw);
                    if !root.is_dir() {
                        continue;
                    }
                    let root = fs::canonicalize(&root).unwrap_or(root);
                    let root_text = strip_verbatim(&root);
                    let root_name = root
                        .file_name()
                        .and_then(|x| x.to_str())
                        .filter(|x| !x.is_empty())
                        .unwrap_or(&raw)
                        .to_string();
                    if files.len() < MAX_ENTRIES {
                        files.push(
                            Entry::new(root_name, root_text, EntryKind::Folder).with_origin("Root"),
                        );
                    }
                    let mut stack: Vec<(PathBuf, usize)> = vec![(root, 0)];
                    let mut last_progress = Instant::now();
                    while let Some((dir, depth)) = stack.pop() {
                        if cancel.load(Ordering::Relaxed) || files.len() >= MAX_ENTRIES {
                            break 'roots;
                        }
                        let Ok(children) = fs::read_dir(&dir) else {
                            continue;
                        };
                        for child in children.flatten() {
                            if files.len() >= MAX_ENTRIES {
                                break 'roots;
                            }
                            let path = child.path();
                            let Ok(file_type) = child.file_type() else { continue };
                            if file_type.is_symlink() {
                                continue;
                            }
                            let Some(name) = path.file_name().and_then(|x| x.to_str()) else {
                                continue;
                            };
                            if name.is_empty() {
                                continue;
                            }
                            let text = strip_verbatim(&path);
                            if file_type.is_dir() {
                                let hidden = is_hidden(&child);
                                files.push(
                                    Entry::new(name, text, EntryKind::Folder).with_origin("Scan"),
                                );
                                if depth < MAX_DEPTH && !hidden && !skip_dir(name) {
                                    stack.push((path, depth + 1));
                                }
                            } else {
                                files.push(
                                    Entry::new(name, text, EntryKind::File).with_origin("Scan"),
                                );
                            }
                            if last_progress.elapsed() >= Duration::from_millis(80) {
                                last_progress = Instant::now();
                                let _ = tx.send(IndexEvent::Progress {
                                    generation: gen,
                                    count: files.len(),
                                });
                            }
                        }
                    }
                }
                if cancel.load(Ordering::Relaxed) {
                    return;
                }
                if let Err(error) = write_cache(&cache_path, &files) {
                    config::log(format_args!("保存 Rust 索引缓存失败: {error}"));
                }
                let elapsed = started.elapsed().as_millis();
                config::log(format_args!(
                    "索引完成: {} 项，用时 {} ms",
                    files.len(),
                    elapsed
                ));
                let _ = tx.send(IndexEvent::Finished {
                    generation: gen,
                    files,
                    completed_at: SystemTime::now(),
                });
            });
        if let Err(error) = worker {
            config::log(format_args!("无法启动索引线程: {error}"));
        }
        generation
    }
}

fn skip_dir(name: &str) -> bool {
    SKIP_DIR_NAMES
        .iter()
        .any(|skip| name.eq_ignore_ascii_case(skip))
}

fn strip_verbatim(path: &Path) -> String {
    let raw = path.to_string_lossy();
    raw.strip_prefix(r"\\?\").unwrap_or(&raw).to_string()
}

#[cfg(windows)]
fn is_hidden(entry: &fs::DirEntry) -> bool {
    use std::os::windows::fs::MetadataExt;
    const FILE_ATTRIBUTE_HIDDEN: u32 = 0x2;
    entry
        .metadata()
        .map(|m| m.file_attributes() & FILE_ATTRIBUTE_HIDDEN != 0)
        .unwrap_or(false)
}

#[cfg(not(windows))]
fn is_hidden(entry: &fs::DirEntry) -> bool {
    entry.file_name().to_string_lossy().starts_with('.')
}

fn write_cache(path: &Path, files: &[Entry]) -> std::io::Result<()> {
    if let Some(parent) = path.parent() {
        fs::create_dir_all(parent)?;
    }
    let temp = path.with_extension("tsv.tmp");
    {
        let mut writer = BufWriter::new(File::create(&temp)?);
        writeln!(writer, "{CACHE_HEADER}")?;
        for entry in files {
            let stamp = if entry.origin == "Root" { "root" } else { "item" };
            let kind = if entry.kind == EntryKind::Folder { "1" } else { "0" };
            let safe_path = entry.path.replace(['\t', '\r', '\n'], " ");
            writeln!(writer, "{stamp}\t{kind}\t{safe_path}")?;
        }
        writer.flush()?;
    }
    if fs::rename(&temp, path).is_err() {
        fs::copy(&temp, path)?;
        let _ = fs::remove_file(&temp);
    }
    Ok(())
}

#[allow(dead_code)]
fn _dedupe(roots: &[String]) -> usize {
    let mut seen: HashSet<String> = HashSet::new();
    for root in roots {
        seen.insert(root.to_lowercase());
    }
    seen.len()
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn scan_and_cache_round_trip() {
        let root = std::env::temp_dir().join(format!("qf-rust-index-test-{}", std::process::id()));
        let _ = fs::remove_dir_all(&root);
        fs::create_dir_all(root.join("photos")).unwrap();
        fs::write(root.join("Alpha Report.docx"), "x").unwrap();
        fs::write(root.join("photos").join("Summer.jpg"), "x").unwrap();
        let cache = root.join("cache.tsv");
        let index = FileIndex::new(&cache);
        let (tx, rx) = std::sync::mpsc::channel();
        index.start_rebuild(vec![root.to_string_lossy().to_string()], tx);
        let event = rx.recv_timeout(Duration::from_secs(10)).unwrap();
        let files = match event {
            IndexEvent::Finished { files, .. } => files,
            other => panic!("unexpected event: {other:?}"),
        };
        assert!(files.len() >= 4);
        assert!(cache.exists());
        let (loaded, _) = index.load_cache();
        assert_eq!(loaded.len(), files.len());
        let _ = fs::remove_dir_all(&root);
    }
}
