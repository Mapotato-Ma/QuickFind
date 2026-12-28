use crate::theme::{self, SETTINGS_H, SETTINGS_W, WIN_H, WIN_W};
use eframe::egui::{self, ColorImage, Context, TextureHandle, TextureOptions, ViewportCommand};
use qf_core::config::data_directory;
use qf_core::index::{FileIndex, IndexEvent};
use qf_core::model::{Entry, EntryKind};
use qf_core::search::{looks_like_target, SearchEngine};
use qf_core::{qf_log, Config};
use qf_platform::InstanceLease;
use std::path::Path;
use std::sync::mpsc::{self, Receiver, Sender};
use std::sync::Arc;
use std::time::{Duration, Instant};
use tray_icon::menu::{Menu, MenuEvent, MenuItem, PredefinedMenuItem};
use tray_icon::{Icon, MouseButton, MouseButtonState, TrayIcon, TrayIconBuilder, TrayIconEvent};

pub const DEFAULT_HINTS: &str =
    "↑↓ 选择   Enter 打开   Ctrl+Enter 位置   Ctrl+Shift+Enter 管理员   Esc 关闭";
pub const HOTKEY_CHOICES: [(&str, &str); 3] = [
    ("Alt+Space", "Alt + Space（推荐）"),
    ("Ctrl+Alt+Space", "Ctrl + Alt + Space"),
    ("Ctrl+Shift+Space", "Ctrl + Shift + Space"),
];

#[derive(Clone, Debug)]
pub struct StartupOptions {
    pub startup: bool,
    pub settings: bool,
    pub query: Option<String>,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Mode {
    Launcher,
    Settings,
}

#[derive(Clone, Debug)]
pub struct SettingsDraft {
    pub auto_start: bool,
    pub hotkey: String,
    pub roots: Vec<String>,
    pub history_cleared: bool,
}

impl SettingsDraft {
    pub(crate) fn from_config(config: &Config) -> Self {
        Self {
            auto_start: config.auto_start,
            hotkey: config.hotkey.clone(),
            roots: config.roots.clone(),
            history_cleared: false,
        }
    }
}

pub struct QuickFindApp {
    pub(crate) _instance: Arc<InstanceLease>,
    instance_rx: Receiver<()>,
    pub(crate) config: Config,
    pub(crate) engine: SearchEngine,
    pub(crate) index: FileIndex,
    index_tx: Sender<IndexEvent>,
    index_rx: Receiver<IndexEvent>,
    index_generation: u64,
    pub(crate) index_count: usize,
    pub(crate) index_building: bool,
    pub(crate) index_finished_text: String,
    pub(crate) apps_loaded: bool,
    apps_rx: Receiver<Vec<Entry>>,
    pub(crate) hotkey: Option<qf_platform::HotkeyHandle>,
    hotkey_tx: Sender<qf_platform::HotkeyEvent>,
    hotkey_rx: Receiver<qf_platform::HotkeyEvent>,
    waker: Arc<dyn Fn() + Send + Sync>,
    menu_rx: Receiver<String>,
    tray_rx: Receiver<()>,
    pub(crate) mode: Mode,
    pub(crate) visible: bool,
    startup_hidden: bool,
    first_frame: bool,
    pub(crate) query: String,
    pub(crate) results: Vec<Entry>,
    pub(crate) recent_mode: bool,
    pub(crate) selected: usize,
    pub(crate) focus_search: bool,
    pub(crate) draft: Option<SettingsDraft>,
    pub(crate) logo: Option<TextureHandle>,
    pub(crate) toast: Option<(String, Instant)>,
    pub(crate) quitting: bool,
    #[allow(dead_code)]
    tray: Option<TrayIcon>,
    #[allow(dead_code)]
    pub(crate) tray_error: Option<String>,
    pub(crate) pending_clear_confirm: bool,
    pub(crate) pending_add_root: bool,
    pub(crate) pending_save: bool,
}

impl QuickFindApp {
    pub fn new(cc: &eframe::CreationContext<'_>, opts: StartupOptions, instance: InstanceLease) -> Self {
        theme::install(&cc.egui_ctx);
        // Background threads (hotkey, tray, second-instance watcher) push one
        // unit into this channel. A single bridge thread turns it into an egui
        // repaint request, waking winit's event loop from its wait state.
        let (wake_tx, wake_rx) = mpsc::channel::<()>();
        let waker_ctx = cc.egui_ctx.clone();
        let _ = std::thread::Builder::new()
            .name("QuickFind.UIWake".into())
            .spawn(move || {
                while wake_rx.recv().is_ok() {
                    waker_ctx.request_repaint();
                }
            });
        let waker: Arc<dyn Fn() + Send + Sync> = Arc::new(move || {
            let _ = wake_tx.send(());
        });
        let instance = Arc::new(instance);
        let (instance_tx, instance_rx) = mpsc::channel::<()>();
        {
            let instance_worker = instance.clone();
            let wake_worker = waker.clone();
            let _ = std::thread::Builder::new()
                .name("QuickFind.InstanceWatch".into())
                .spawn(move || loop {
                    if !instance_worker.wait_for_signal() {
                        break;
                    }
                    if instance_tx.send(()).is_err() {
                        break;
                    }
                    wake_worker();
                });
        }
        let logo = load_logo(&cc.egui_ctx);
        let mut config = Config::load_with_defaults(qf_platform::default_search_roots());

        if config.first_run {
            config.first_run = false;
            config.auto_start = true;
            config.show_welcome = true;
            config.save();
        }
        match qf_platform::apply_auto_start(config.auto_start) {
            Ok(()) => {}
            Err(error) => qf_log!("应用开机自启动设置失败: {error}"),
        }

        let (hotkey_tx, hotkey_rx) = mpsc::channel();
        let mut hotkey = match qf_platform::spawn_hotkey(config.hotkey.clone(), hotkey_tx.clone(), waker.clone()) {
            Ok(handle) => Some(handle),
            Err(error) => {
                qf_log!("注册快捷键失败: {error}");
                None
            }
        };
        if hotkey.is_none() {
            for (alt, _) in HOTKEY_CHOICES {
                if alt.eq_ignore_ascii_case(&config.hotkey) {
                    continue;
                }
                if let Ok(handle) = qf_platform::spawn_hotkey(alt.to_string(), hotkey_tx.clone(), waker.clone()) {
                    qf_log!("原快捷键被占用，已改用 {alt}");
                    config.hotkey = alt.to_string();
                    config.save();
                    hotkey = Some(handle);
                    break;
                }
            }
        }
        if let Some(handle) = &hotkey {
            qf_log!("已注册全局快捷键: {} (Rust native)", config.hotkey);
            let _ = handle;
        }

        let index = FileIndex::new(qf_core::config::index_cache_path());
        let (index_tx, index_rx) = mpsc::channel();
        let (cached, _) = index.load_cache();
        let cached_count = cached.len();
        let mut engine = SearchEngine::new();
        engine.set_files(cached);

        let (apps_tx, apps_rx) = mpsc::channel();
        spawn_app_scan(apps_tx);

        let (menu_tx, menu_rx) = mpsc::channel::<String>();
        let (tray_tx, tray_rx) = mpsc::channel::<()>();
        let (tray, tray_error) = match build_tray(waker.clone(), menu_tx, tray_tx) {
            Ok(icon) => (Some(icon), None),
            Err(error) => {
                qf_log!("创建托盘图标失败: {error}");
                (None, Some(error))
            }
        };

        let initial_mode = if opts.settings { Mode::Settings } else { Mode::Launcher };
        let startup_hidden = !opts.settings && opts.startup && opts.query.is_none();
        let mut app = Self {
            _instance: instance,
            instance_rx,
            config,
            engine,
            index,
            index_tx,
            index_rx,
            index_generation: 0,
            index_count: cached_count,
            index_building: false,
            index_finished_text: qf_platform::local_hhmm(),
            apps_loaded: false,
            apps_rx,
            hotkey,
            hotkey_tx,
            hotkey_rx,
            waker,
            menu_rx,
            tray_rx,
            mode: initial_mode,
            visible: false,
            startup_hidden,
            first_frame: true,
            query: opts.query.clone().unwrap_or_default(),
            results: Vec::new(),
            recent_mode: true,
            selected: 0,
            focus_search: true,
            draft: None,
            logo,
            toast: None,
            quitting: false,
            tray,
            tray_error,
            pending_clear_confirm: false,
            pending_add_root: false,
            pending_save: false,
        };
        // Fields were initialized with a placeholder because Config is moved
        // above; install real draft/config-derived state now.
        app.draft = if app.mode == Mode::Settings {
            Some(SettingsDraft::from_config(&app.config))
        } else {
            None
        };
        if !app.startup_hidden {
            app.refresh_results();
        }
        app.rebuild_index_internal();
        app
    }

    pub fn poll_events(&mut self, ctx: &Context) {
        ctx.request_repaint_after(Duration::from_millis(if self.visible { 33 } else { 100 }));
        if self.first_frame {
            self.first_frame = false;
            if self.mode == Mode::Settings {
                self.enter_settings(ctx);
            } else if !self.startup_hidden {
                self.enter_launcher(ctx);
                let query = self.query.clone();
                if !query.is_empty() {
                    self.query = query;
                    self.refresh_results();
                    self.focus_search = true;
                }
            }
        }

        if self.instance_rx.try_recv().is_ok() {
            if !self.visible || self.mode != Mode::Launcher {
                self.enter_launcher(ctx);
            } else {
                self.bring_launcher_front(ctx);
            }
        }

        // Native modal dialogs are opened from the *next* frame, after egui has
        // observed the pointer release. Opening them inside a click handler
        // would swallow mouse-up and leave the egui pointer stuck down.
        if self.pending_clear_confirm {
            self.pending_clear_confirm = false;
            let message = "确定要清除全部搜索历史吗？\n\n只会清空“最近使用”记录，不会删除应用、文件或搜索范围。";
            if qf_platform::confirm("清除搜索历史", message) && self.clear_history() {
                if let Some(draft) = self.draft.as_mut() {
                    draft.history_cleared = true;
                }
            }
        }
        if self.pending_add_root {
            self.pending_add_root = false;
            if let Some(path) = qf_platform::pick_folder("选择要加入 QuickFind 文件搜索的文件夹") {
                let normalized = path.trim_end_matches(['\\', '/']).to_string();
                if let Some(draft) = self.draft.as_mut() {
                    if !normalized.is_empty()
                        && !draft.roots.iter().any(|r| r.eq_ignore_ascii_case(&normalized))
                    {
                        draft.roots.push(normalized);
                    }
                }
            }
        }
        if self.pending_save {
            self.pending_save = false;
            self.save_settings(ctx);
        }

        while let Ok(_) = self.hotkey_rx.try_recv() {
            if self.visible && self.mode == Mode::Launcher {
                self.hide_to_tray(ctx);
            } else if !self.visible {
                self.enter_launcher(ctx);
            } else {
                self.bring_launcher_front(ctx);
            }
        }
        while let Ok(event) = self.index_rx.try_recv() {
            match event {
                IndexEvent::Progress { generation, count } if generation == self.index_generation => {
                    self.index_count = count;
                }
                IndexEvent::Finished { generation, files, .. } if generation == self.index_generation => {
                    self.index_count = files.len();
                    self.index_building = false;
                    self.index_finished_text = qf_platform::local_hhmm();
                    self.engine.set_files(files);
                    if self.mode == Mode::Launcher && self.query.trim().is_empty() {
                        self.refresh_results();
                    }
                }
                IndexEvent::Failed { generation, message } if generation == self.index_generation => {
                    self.index_building = false;
                    qf_log!("索引失败: {message}");
                }
                _ => {}
            }
        }
        if let Ok(apps) = self.apps_rx.try_recv() {
            self.apps_loaded = true;
            self.engine.set_apps(apps);
            qf_log!("已加载应用: {}", self.engine.app_count());
            if self.mode == Mode::Launcher {
                self.refresh_results();
            }
        }
        while let Ok(id) = self.menu_rx.try_recv() {
            match id.as_str() {
                "show" => self.enter_launcher(ctx),
                "settings" => self.enter_settings(ctx),
                "rebuild" => {
                    self.rebuild_index_internal();
                    self.refresh_apps();
                }
                "quit" => {
                    self.quitting = true;
                    ctx.send_viewport_cmd(ViewportCommand::Close);
                }
                _ => {}
            }
        }
        while self.tray_rx.try_recv().is_ok() {
            if self.visible && self.mode == Mode::Launcher {
                self.hide_to_tray(ctx);
            } else if !self.visible {
                self.enter_launcher(ctx);
            } else {
                self.enter_launcher(ctx);
            }
        }
        if self.config.show_welcome {
            self.config.show_welcome = false;
            self.config.save();
            qf_log!(
                "QuickFind Rust 已启动，按 {} 呼出。",
                qf_platform::display_hotkey(&self.config.hotkey)
            );
        }
    }

    pub fn show_window(&mut self, ctx: &Context, width: f32, height: f32, title: &str) {
        let (x, y) = qf_platform::cursor_work_area(width as i32, height as i32);
        ctx.send_viewport_cmd(ViewportCommand::OuterPosition(egui::pos2(x as f32, y as f32)));
        ctx.send_viewport_cmd(ViewportCommand::InnerSize(egui::vec2(width, height)));
        ctx.send_viewport_cmd(ViewportCommand::Title(title.to_string()));
        ctx.send_viewport_cmd(ViewportCommand::Visible(true));
        ctx.send_viewport_cmd(ViewportCommand::Focus);
        self.visible = true;
    }

    pub fn enter_launcher(&mut self, ctx: &Context) {
        self.mode = Mode::Launcher;
        self.draft = None;
        self.query.clear();
        self.refresh_results();
        self.show_window(ctx, WIN_W, WIN_H, "QuickFind");
        self.focus_search = true;
        self.startup_hidden = false;
    }

    pub fn bring_launcher_front(&mut self, ctx: &Context) {
        self.show_window(ctx, WIN_W, WIN_H, "QuickFind");
        self.focus_search = true;
    }

    pub fn enter_settings(&mut self, ctx: &Context) {
        self.mode = Mode::Settings;
        self.draft = Some(SettingsDraft::from_config(&self.config));
        self.show_window(ctx, SETTINGS_W, SETTINGS_H, "QuickFind 设置");
    }

    pub fn hide_to_tray(&mut self, ctx: &Context) {
        // Do NOT use ViewportCommand::Visible(false): eframe/winit stops calling
        // update() for a hidden viewport, which also stops hotkey, tray and
        // second-instance events from being handled. Park the still-live window
        // far outside the desktop instead.
        ctx.send_viewport_cmd(ViewportCommand::OuterPosition(egui::pos2(-32000.0, -32000.0)));
        self.visible = false;
        self.draft = None;
        self.query.clear();
    }

    pub fn refresh_results(&mut self) {
        let max = self.config.max_results.clamp(4, 10);
        let trimmed = self.query.trim();
        if trimmed.is_empty() {
            self.recent_mode = true;
            self.results = self.recent_entries(max.saturating_sub(1).min(7));
            self.selected = 0;
            return;
        }
        self.recent_mode = false;
        let mut results = self.engine.query(trimmed, max);
        if looks_like_target(trimmed) {
            let path = Path::new(trimmed);
            if path.exists() {
                let kind = if path.is_dir() { EntryKind::Folder } else { EntryKind::File };
                let name = path
                    .file_name()
                    .and_then(|x| x.to_str())
                    .unwrap_or(trimmed)
                    .to_string();
                let path_text = std::fs::canonicalize(path)
                    .map(|p| p.to_string_lossy().trim_start_matches(r"\\?\").to_string())
                    .unwrap_or_else(|_| trimmed.to_string());
                results.insert(0, Entry::new(name, path_text, kind).with_origin("Typed"));
                results.truncate(max);
            }
        }
        self.results = results;
        self.selected = 0;
    }

    pub fn recent_entries(&self, max: usize) -> Vec<Entry> {
        let mut result = Vec::new();
        for item in &self.config.recent {
            if result.len() >= max {
                break;
            }
            let Some(entry) = self.resolve_recent(item) else { continue };
            if !result.iter().any(|e: &Entry| e.path.eq_ignore_ascii_case(&entry.path)) {
                result.push(entry);
            }
        }
        result
    }

    fn resolve_recent(&self, item: &qf_core::RecentItem) -> Option<Entry> {
        let kind = EntryKind::parse(&item.kind);
        if item.path.is_empty() {
            return None;
        }
        if kind == EntryKind::Application {
            if let Some(app) = self
                .engine
                .apps()
                .iter()
                .find(|a| a.path.eq_ignore_ascii_case(&item.path))
            {
                return Some(app.clone());
            }
            if item.path.to_ascii_lowercase().starts_with("shell:appsfolder\\")
                || Path::new(&item.path).exists()
            {
                let mut entry = Entry::new(item.name.clone(), item.path.clone(), EntryKind::Application);
                entry.target = item.path.clone();
                entry.is_uwp = item.path.to_ascii_lowercase().starts_with("shell:appsfolder\\");
                return Some(entry);
            }
            return None;
        }
        if kind == EntryKind::Command {
            let id = item.path.strip_prefix("cmd:").unwrap_or(&item.path);
            let mut entry = Entry::new(item.name.clone(), item.path.clone(), EntryKind::Command);
            entry.command_id = id.to_string();
            return Some(entry);
        }
        if kind == EntryKind::Web {
            return Some(Entry::new(item.name.clone(), item.path.clone(), EntryKind::Web));
        }
        if Path::new(&item.path).exists() {
            let actual = if Path::new(&item.path).is_dir() { EntryKind::Folder } else { EntryKind::File };
            return Some(Entry::new(item.name.clone(), item.path.clone(), actual));
        }
        None
    }

    fn rebuild_index_internal(&mut self) {
        self.index_building = true;
        self.index_generation = self
            .index
            .start_rebuild(self.config.roots.clone(), self.index_tx.clone());
    }

    pub fn rebuild_index(&mut self) {
        self.rebuild_index_internal();
        self.refresh_apps();
    }

    fn refresh_apps(&mut self) {
        let (tx, rx) = mpsc::channel();
        self.apps_rx = rx;
        self.apps_loaded = false;
        spawn_app_scan(tx);
    }

    pub fn clear_history(&mut self) -> bool {
        if self.config.recent.is_empty() {
            return false;
        }
        let previous = self.config.recent.clone();
        self.config.clear_recent();
        if let Err(error) = self.config.try_save() {
            self.config.recent = previous;
            qf_platform::alert("QuickFind", &format!("清除搜索历史失败：{error}"));
            return false;
        }
        qf_log!("已清除搜索历史");
        true
    }

    pub fn save_settings(&mut self, ctx: &Context) {
        let Some(draft) = self.draft.clone() else { return };
        let old_hotkey = self.config.hotkey.clone();
        let hotkey_changed = !draft.hotkey.eq_ignore_ascii_case(&old_hotkey);
        if hotkey_changed {
            self.hotkey = None;
            match qf_platform::spawn_hotkey(draft.hotkey.clone(), self.hotkey_tx.clone(), self.waker.clone()) {
                Ok(handle) => self.hotkey = Some(handle),
                Err(error) => {
                    if let Ok(restored) = qf_platform::spawn_hotkey(old_hotkey.clone(), self.hotkey_tx.clone(), self.waker.clone()) {
                        self.hotkey = Some(restored);
                    }
                    qf_platform::alert("无法保存设置", &error);
                    return;
                }
            }
        }
        let backup = self.config.clone();
        let mut roots = Vec::new();
        for root in &draft.roots {
            let trimmed = root.trim().trim_end_matches(['\\', '/']).to_string();
            if !trimmed.is_empty() && !roots.iter().any(|r: &String| r.eq_ignore_ascii_case(&trimmed)) {
                roots.push(trimmed);
            }
        }
        let roots_changed = roots.len() != self.config.roots.len()
            || roots.iter().zip(self.config.roots.iter()).any(|(a, b)| !a.eq_ignore_ascii_case(b));
        self.config.hotkey = draft.hotkey.clone();
        self.config.auto_start = draft.auto_start;
        self.config.roots = roots;
        if let Err(error) = qf_platform::apply_auto_start(draft.auto_start) {
            qf_log!("应用开机自启动设置失败: {error}");
        }
        if let Err(error) = self.config.try_save() {
            self.config = backup;
            if hotkey_changed {
                self.hotkey = None;
                if let Ok(restored) = qf_platform::spawn_hotkey(old_hotkey, self.hotkey_tx.clone(), self.waker.clone()) {
                    self.hotkey = Some(restored);
                }
            }
            qf_platform::alert("无法保存设置", &error);
            return;
        }
        if roots_changed {
            self.rebuild_index();
        }
        self.hide_to_tray(ctx);
    }

    pub fn copy_text(&self, text: &str) -> Result<(), String> {
        arboard::Clipboard::new()
            .and_then(|mut clipboard| clipboard.set_text(text.to_string()))
            .map_err(|e| e.to_string())
    }

    pub fn execute_entry(&mut self, index: usize, ctx: &Context) {
        let Some(entry) = self.results.get(index).cloned() else { return };
        match entry.kind {
            EntryKind::Calculator => {
                self.hide_to_tray(ctx);
                match self.copy_text(&entry.result_text) {
                    Ok(()) => self.set_toast(&format!("已复制计算结果：{}", entry.result_text)),
                    Err(error) => qf_platform::alert("复制失败", &format!("剪贴板操作失败：{error}")),
                }
            }
            EntryKind::Command => self.execute_command(entry.command_id.as_str(), ctx),
            _ => self.launch_entry(entry, false, ctx),
        }
    }

    pub fn launch_entry(&mut self, entry: Entry, admin: bool, ctx: &Context) {
        if admin {
            if !entry.can_run_as_admin() {
                self.set_toast("Windows 应用或该类型项目不支持以管理员身份运行");
                return;
            }
            let target = if !entry.launch_path.is_empty() { entry.launch_path.clone() } else { entry.path.clone() };
            self.add_recent(&entry);
            self.hide_to_tray(ctx);
            if let Err(error) = qf_platform::run_as_admin(&target) {
                qf_log!("以管理员身份运行失败: {error}");
            }
            return;
        }
        self.add_recent(&entry);
        self.hide_to_tray(ctx);
        let result = if entry.kind == EntryKind::Application {
            let target = if entry.is_uwp {
                entry.path.clone()
            } else if !entry.launch_path.is_empty() {
                entry.launch_path.clone()
            } else {
                entry.path.clone()
            };
            if target.to_ascii_lowercase().starts_with("shell:appsfolder\\") {
                qf_platform::open_uri(&target)
            } else {
                qf_platform::open_path(&target)
            }
        } else {
            qf_platform::open_path(&entry.path)
        };
        if let Err(error) = result {
            qf_log!("打开条目失败: {error}");
            qf_platform::alert("无法打开", &format!("{}\n{error}", entry.name));
        }
    }

    pub fn locate_entry(&mut self, entry: &Entry, ctx: &Context) {
        if !entry.has_location() {
            return;
        }
        self.hide_to_tray(ctx);
        let is_dir = entry.kind == EntryKind::Folder;
        if let Err(error) = qf_platform::open_containing(&entry.path, is_dir) {
            qf_log!("定位失败: {error}");
        }
    }

    fn add_recent(&mut self, entry: &Entry) {
        if entry.path.is_empty() {
            return;
        }
        self.config.add_recent(&entry.path, &entry.name, entry.kind, 8);
        self.config.save();
    }

    fn execute_command(&mut self, id: &str, ctx: &Context) {
        match id {
            "settings" => self.enter_settings(ctx),
            "rebuild" => self.rebuild_index(),
            "data" => {
                self.hide_to_tray(ctx);
                let dir = data_directory();
                let _ = std::fs::create_dir_all(&dir);
                let _ = qf_platform::open_path(&dir.to_string_lossy());
            }
            "hide" => self.hide_to_tray(ctx),
            "quit" => {
                self.quitting = true;
                ctx.send_viewport_cmd(ViewportCommand::Close);
            }
            _ => {}
        }
    }

    pub fn set_toast(&mut self, message: &str) {
        self.toast = Some((message.to_string(), Instant::now()));
    }
}

fn spawn_app_scan(tx: Sender<Vec<Entry>>) {
    let _ = std::thread::Builder::new()
        .name("QuickFind.AppCatalog".into())
        .spawn(move || {
            let apps = qf_platform::scan_app_catalog();
            let _ = tx.send(apps);
        });
}

fn load_logo(ctx: &Context) -> Option<TextureHandle> {
    let bytes = include_bytes!("../../../assets/logo.png");
    let image = image::load_from_memory(bytes).ok()?.to_rgba8();
    let (w, h) = image.dimensions();
    let color = ColorImage::from_rgba_unmultiplied([w as usize, h as usize], &image);
    Some(ctx.load_texture("quickfind-logo", color, TextureOptions::LINEAR))
}

fn build_tray(
    waker: Arc<dyn Fn() + Send + Sync>,
    menu_tx: Sender<String>,
    tray_tx: Sender<()>,
) -> Result<TrayIcon, String> {
    // When a custom handler is installed, tray-icon/muda deliver events only
    // to it (not to their polling receivers). Forward each event into our own
    // channel and explicitly wake the UI, even while parked off-screen.
    let wake_menu = waker.clone();
    MenuEvent::set_event_handler(Some(move |event: MenuEvent| {
        let _ = menu_tx.send(event.id.0.clone());
        wake_menu();
    }));
    let wake_tray = waker;
    TrayIconEvent::set_event_handler(Some(move |event: TrayIconEvent| {
        if let TrayIconEvent::Click {
            button: MouseButton::Left,
            button_state: MouseButtonState::Up,
            ..
        } = event
        {
            let _ = tray_tx.send(());
            wake_tray();
        }
    }));
    let menu = Menu::new();
    let show = MenuItem::with_id("show", "显示 QuickFind", true, None);
    let settings = MenuItem::with_id("settings", "设置…", true, None);
    let rebuild = MenuItem::with_id("rebuild", "重建索引", true, None);
    let hide = MenuItem::with_id("hide", "隐藏窗口", true, None);
    let quit = MenuItem::with_id("quit", "退出 QuickFind", true, None);
    let sep = PredefinedMenuItem::separator();
    menu.append_items(&[&show, &settings, &rebuild, &hide, &sep, &quit])
        .map_err(|e| e.to_string())?;
    let image = image::load_from_memory(include_bytes!("../../../assets/logo.png"))
        .map_err(|e| e.to_string())?
        .to_rgba8();
    let (w, h) = image.dimensions();
    let raw = image.into_raw();
    let icon = Icon::from_rgba(raw, w, h).map_err(|e| e.to_string())?;
    TrayIconBuilder::new()
        .with_menu(Box::new(menu))
        .with_tooltip("QuickFind - 快速搜索应用和文件")
        .with_icon(icon)
        .build()
        .map_err(|e| e.to_string())
}

impl eframe::App for QuickFindApp {
    fn update(&mut self, ctx: &Context, _frame: &mut eframe::Frame) {
        self.poll_events(ctx);
        self.render(ctx);
    }

    fn clear_color(&self, _visuals: &egui::Visuals) -> [f32; 4] {
        [0x15 as f32 / 255.0, 0x15 as f32 / 255.0, 0x1a as f32 / 255.0, 1.0]
    }

    fn on_exit(&mut self, _gl: Option<&eframe::glow::Context>) {
        self.config.save();
    }
}
