use crate::app::{Mode, QuickFindApp, SettingsDraft, DEFAULT_HINTS, HOTKEY_CHOICES};
use crate::theme::{
    self, ACCENT, DANGER, SETTINGS_H, SETTINGS_W, TEXT_MUTED, TEXT_PRIMARY, TEXT_SECONDARY, WIN_H,
    WIN_W,
};
use eframe::egui::{
    self, Align, Align2, Color32, Context, CursorIcon, Key, Layout, Margin,
    Modifiers, Pos2, Rect, Response, RichText, Rounding, ScrollArea, Sense, Stroke, Ui, UiBuilder,
    Vec2,
};
use qf_core::model::{Entry, EntryKind};

#[derive(Clone, Copy, Debug)]
enum UiAction {
    Execute(usize, bool, bool),
    Settings,
}

impl QuickFindApp {
    pub fn render(&mut self, ctx: &Context) {
        if !self.visible {
            return;
        }
        if let Some((_, at)) = &self.toast {
            if at.elapsed() > std::time::Duration::from_secs(3) {
                self.toast = None;
            }
        }
        egui::CentralPanel::default()
            .frame(egui::Frame::none())
            .show(ctx, |ui| {
                let (w, h) = if self.mode == Mode::Settings { (SETTINGS_W, SETTINGS_H) } else { (WIN_W, WIN_H) };
                let full = Rect::from_min_size(Pos2::ZERO, Vec2::new(w, h));
                let p = ui.painter().clone();
                theme::window_backdrop(&p, full);
                match self.mode {
                    Mode::Launcher => self.render_launcher(ui, ctx),
                    Mode::Settings => self.render_settings(ui, ctx),
                }
            });
    }

    fn render_launcher(&mut self, ui: &mut Ui, ctx: &Context) {
        let p = ui.painter().clone();
        let card = Rect::from_min_size(Pos2::new(24.0, 24.0), Vec2::new(WIN_W - 48.0, WIN_H - 48.0));
        let search = Rect::from_min_size(Pos2::new(card.left() + 26.0, card.top() + 28.0), Vec2::new(card.width() - 52.0, 110.0));
        theme::card(&p, search, 28.0, theme::rgba(255, 255, 255, 15), Stroke::new(1.0_f32, theme::rgba(255, 255, 255, 0x22)));
        if ui.rect_contains_pointer(search) {
            let _ = ui.ctx().set_cursor_icon(CursorIcon::Text);
        }

        // Search icon, hotkey chip and gear.
        theme::icon(&p, Pos2::new(search.left() + 37.0, search.center().y + 1.0), Align2::CENTER_CENTER, "\u{E721}", 29.0, TEXT_SECONDARY);
        let chip_text = qf_platform::display_hotkey(&self.config.hotkey);
        let chip_w = (p.layout_no_wrap(chip_text.clone(), theme::font(16.0, false), TEXT_SECONDARY).size().x + 34.0).max(102.0);
        let gear_center = Pos2::new(search.right() - 42.0, search.center().y);
        let gear_rect = Rect::from_center_size(gear_center, Vec2::splat(48.0));
        let gear_resp = ui.interact(gear_rect, ui.id().with("qf_gear"), Sense::click());
        if gear_resp.hovered() {
            p.rect_filled(gear_rect, Rounding::same(12.0), theme::rgba(255, 255, 255, 0x18));
            let _ = ui.ctx().set_cursor_icon(CursorIcon::PointingHand);
        }
        theme::icon(&p, gear_center, Align2::CENTER_CENTER, "\u{E713}", 27.0, if gear_resp.hovered() { TEXT_PRIMARY } else { TEXT_SECONDARY });
        let chip_rect = Rect::from_center_size(Pos2::new(gear_rect.left() - 18.0 - chip_w / 2.0, search.center().y), Vec2::new(chip_w, 38.0));
        theme::card(&p, chip_rect, 11.0, theme::rgba(255, 255, 255, 12), Stroke::new(1.0_f32, theme::rgba(255, 255, 255, 0x22)));
        theme::text(&p, chip_rect.center(), Align2::CENTER_CENTER, chip_text, 16.5, TEXT_SECONDARY, false);

        let input_rect = Rect::from_min_max(Pos2::new(search.left() + 76.0, search.top() + 31.0), Pos2::new(chip_rect.left() - 18.0, search.bottom() - 28.0));
        let edit = egui::TextEdit::singleline(&mut self.query)
            .frame(false)
            .desired_width(input_rect.width())
            .font(theme::font(30.0, false))
            .text_color(TEXT_PRIMARY)
            .hint_text(RichText::new("搜索应用、文件或算式，输入 > 使用命令").font(theme::font(30.0, false)).color(TEXT_MUTED))
            .margin(Margin::same(0.0));
        let edit_resp = ui.put(input_rect, edit);
        if self.focus_search {
            edit_resp.request_focus();
            self.focus_search = false;
        }
        if edit_resp.changed() {
            self.refresh_results();
        }

        let mut action: Option<UiAction> = None;
        if gear_resp.clicked() {
            action = Some(UiAction::Settings);
        }

        if self.recent_mode {
            if self.results.is_empty() {
                self.render_empty(&p, card, ui);
            } else {
                theme::text(&p, Pos2::new(card.left() + 58.0, search.bottom() + 31.0), Align2::LEFT_CENTER, "最近使用", 14.5, TEXT_MUTED, true);
                let _ = self.render_rows(&p, ui, ctx, card.left() + 44.0, search.bottom() + 52.0, &mut action);
            }
        } else if self.results.is_empty() {
            let center = Pos2::new(card.center().x, search.bottom() + 204.0);
            theme::text(&p, center, Align2::CENTER_CENTER, "没有找到匹配项", 23.0, TEXT_SECONDARY, true);
            theme::text(&p, center + Vec2::new(0.0, 42.0), Align2::CENTER_CENTER, "试试更短的关键词，或检查搜索范围设置", 17.0, TEXT_MUTED, false);
        } else {
            let _ = self.render_rows(&p, ui, ctx, card.left() + 44.0, search.bottom() + 23.0, &mut action);
        }

        self.render_footer(&p, card);

        if !self.quitting {
            let mut move_selection: i32 = 0;
            let mut trigger: Option<(usize, bool, bool)> = None;
            let count = self.results.len();
            ctx.input_mut(|input| {
                if input.consume_key(Modifiers::NONE, Key::ArrowDown) {
                    move_selection = 1;
                }
                if input.consume_key(Modifiers::NONE, Key::ArrowUp) {
                    move_selection = -1;
                }
                if input.consume_key(Modifiers::CTRL | Modifiers::SHIFT, Key::Enter) {
                    if let Some(entry) = self.results.get(self.selected) {
                        if entry.can_run_as_admin() && entry.kind != EntryKind::Calculator && entry.kind != EntryKind::Command {
                            trigger = Some((self.selected, true, false));
                        } else if !entry.can_run_as_admin() {
                            self.toast = Some(("该类型项目不支持以管理员身份运行".into(), std::time::Instant::now()));
                        }
                    }
                } else if input.consume_key(Modifiers::CTRL, Key::Enter) {
                    if self.results.get(self.selected).is_some_and(|e| e.has_location()) {
                        trigger = Some((self.selected, false, true));
                    }
                } else if input.consume_key(Modifiers::NONE, Key::Enter) && count > 0 {
                    trigger = Some((self.selected, false, false));
                }
            });
            if move_selection != 0 && count > 0 {
                let next = (self.selected as i32 + move_selection).rem_euclid(count as i32);
                self.selected = next as usize;
            }
            if trigger.is_none() {
                if let Some(UiAction::Execute(index, admin, locate)) = action {
                    trigger = Some((index, admin, locate));
                }
            }
            if let Some((index, admin, locate)) = trigger {
                if locate {
                    if let Some(entry) = self.results.get(index).cloned() {
                        self.locate_entry(&entry, ctx);
                    }
                } else if admin {
                    if let Some(entry) = self.results.get(index).cloned() {
                        self.launch_entry(entry, true, ctx);
                    }
                } else {
                    self.execute_entry(index, ctx);
                }
            }
        }
        if action.is_some_and(|a| matches!(a, UiAction::Settings)) {
            self.enter_settings(ctx);
        }
        if ctx.input(|i| i.key_pressed(Key::Escape)) && self.visible {
            self.hide_to_tray(ctx);
        }
    }

    fn render_rows(&mut self, p: &egui::Painter, ui: &mut Ui, ctx: &Context, x: f32, top: f32, action: &mut Option<UiAction>) -> f32 {
        let width = WIN_W - 136.0;
        let mut last_bottom = top;
        for (i, entry) in self.results.iter().enumerate() {
            let rect = Rect::from_min_size(Pos2::new(x, top + i as f32 * 83.0), Vec2::new(width, 80.0));
            last_bottom = rect.bottom();
            let resp = ui.interact(rect, ui.id().with(("qf_row", i)), Sense::click());
            if resp.hovered() {
                self.selected = i;
            }
            let selected = self.selected == i;
            if selected {
                theme::card(p, rect, 16.0, Color32::from_rgb(0x25, 0x2D, 0x42), Stroke::new(1.0_f32, Color32::from_rgb(0x38, 0x54, 0x88)));
                p.rect_filled(Rect::from_center_size(Pos2::new(rect.left() + 16.0, rect.center().y), Vec2::new(4.0, 36.0)), Rounding::same(2.0), ACCENT);
            } else if resp.hovered() {
                p.rect_filled(rect, Rounding::same(16.0), theme::rgba(255, 255, 255, 7));
            }
            self.paint_entry_icon(p, entry, Rect::from_min_size(Pos2::new(rect.left() + 42.0, rect.center().y - 24.0), Vec2::splat(48.0)));
            theme::text(p, Pos2::new(rect.left() + 108.0, rect.top() + 29.0), Align2::LEFT_CENTER, &entry.name, 24.5, TEXT_PRIMARY, true);
            let subtitle = entry.subtitle();
            let subtitle_pos = Pos2::new(rect.left() + 108.0, rect.top() + 55.0);
            let available = (rect.right() - 118.0 - subtitle_pos.x).max(60.0);
            let galley = p.layout(subtitle, theme::font(15.5, false), TEXT_SECONDARY, available);
            p.galley(subtitle_pos - Vec2::new(0.0, galley.size().y / 2.0), galley, TEXT_SECONDARY);
            let pill = Rect::from_center_size(Pos2::new(rect.right() - 48.0, rect.center().y), Vec2::new(60.0, 34.0));
            theme::card(p, pill, 10.0, theme::rgba(255, 255, 255, 15), Stroke::new(1.0_f32, theme::rgba(255, 255, 255, 0x22)));
            theme::text(p, pill.center(), Align2::CENTER_CENTER, entry.kind.type_label(), 15.5, TEXT_SECONDARY, false);
            if resp.hovered() {
                let _ = ui.ctx().set_cursor_icon(CursorIcon::PointingHand);
            }
            if resp.clicked() {
                *action = Some(UiAction::Execute(i, false, false));
            }
            resp.context_menu(|ui| {
                ui.set_min_width(190.0);
                if ui.button("打开").clicked() {
                    *action = Some(UiAction::Execute(i, false, false));
                    ui.close_menu();
                }
                if entry.has_location() && ui.button("打开所在位置").clicked() {
                    *action = Some(UiAction::Execute(i, false, true));
                    ui.close_menu();
                }
                if entry.can_run_as_admin() && ui.button("以管理员身份运行").clicked() {
                    *action = Some(UiAction::Execute(i, true, false));
                    ui.close_menu();
                }
                if entry.kind == EntryKind::Calculator && ui.button("复制结果").clicked() {
                    let _ = ctx.copy_text(entry.result_text.clone());
                    ui.close_menu();
                }
            });
        }
        last_bottom
    }

    fn paint_entry_icon(&self, p: &egui::Painter, entry: &Entry, rect: Rect) {
        const PALETTE: [Color32; 8] = [
            Color32::from_rgb(0x59, 0x83, 0xF3),
            Color32::from_rgb(0xE8, 0x5D, 0x75),
            Color32::from_rgb(0x1F, 0xB5, 0x8A),
            Color32::from_rgb(0xF0, 0x9A, 0x34),
            Color32::from_rgb(0x8B, 0x6C, 0xF6),
            Color32::from_rgb(0x21, 0xAE, 0xD4),
            Color32::from_rgb(0xD6, 0x5F, 0xB4),
            Color32::from_rgb(0x47, 0xA7, 0xCC),
        ];
        let hash = entry.name.bytes().fold(0usize, |acc, b| acc.wrapping_mul(33).wrapping_add(b as usize));
        let bg = PALETTE[hash % PALETTE.len()];
        theme::card(p, rect, 15.0, bg, Stroke::new(1.0_f32, theme::rgba(255, 255, 255, 0x30)));
        let center = rect.center();
        match entry.kind {
            EntryKind::Calculator => { let _ = theme::text(p, center + Vec2::new(0.0, -1.0), Align2::CENTER_CENTER, "=", 26.0, Color32::WHITE, true); }
            EntryKind::Folder => { let _ = theme::icon(p, center, Align2::CENTER_CENTER, "\u{E8B7}", 22.0, Color32::WHITE); }
            EntryKind::File => { let _ = theme::icon(p, center, Align2::CENTER_CENTER, "\u{E7C3}", 22.0, Color32::WHITE); }
            EntryKind::Command => { let _ = theme::icon(p, center, Align2::CENTER_CENTER, "\u{E756}", 21.0, Color32::WHITE); }
            EntryKind::Web => { let _ = theme::icon(p, center, Align2::CENTER_CENTER, "\u{E774}", 22.0, Color32::WHITE); }
            EntryKind::Application => {
                let glyph = entry
                    .name
                    .chars()
                    .find(|c| c.is_alphanumeric())
                    .map(|c| c.to_uppercase().collect::<String>())
                    .unwrap_or_else(|| "?".into());
                let _ = theme::text(p, center + Vec2::new(0.0, -1.0), Align2::CENTER_CENTER, glyph, 21.0, Color32::WHITE, true);
            }
        }
    }

    fn render_empty(&self, p: &egui::Painter, card: Rect, ui: &Ui) {
        let center_x = card.center().x;
        if let Some(logo) = &self.logo {
            let rect = Rect::from_center_size(Pos2::new(center_x, 422.0), Vec2::splat(106.0));
            p.image(logo.id(), rect, Rect::from_min_max(Pos2::new(0.0, 0.0), Pos2::new(1.0, 1.0)), Color32::WHITE);
        }
        theme::text(p, Pos2::new(center_x, 497.0), Align2::CENTER_CENTER, "QuickFind", 33.0, TEXT_PRIMARY, true);
        theme::text(p, Pos2::new(center_x, 540.0), Align2::CENTER_CENTER, "输入关键词搜索应用和文件，也可以直接输入算式", 18.5, TEXT_SECONDARY, false);
        let hints = ["Enter 打开", "Ctrl+Enter 位置", "> 命令", "2+2 计算"];
        let sizes = [124.0, 180.0, 92.0, 112.0];
        let gap = 10.0;
        let total: f32 = sizes.iter().sum::<f32>() + gap * (hints.len() - 1) as f32;
        let mut x = center_x - total / 2.0;
        for (text, width) in hints.iter().zip(sizes) {
            let rect = Rect::from_min_size(Pos2::new(x, 589.0), Vec2::new(width, 38.0));
            theme::card(p, rect, 11.0, theme::rgba(255, 255, 255, 14), Stroke::new(1.0_f32, theme::rgba(255, 255, 255, 0x20)));
            theme::text(p, rect.center(), Align2::CENTER_CENTER, *text, 15.5, TEXT_SECONDARY, false);
            x += width + gap;
        }
        let _ = ui;
    }

    pub(crate) fn index_status(&self) -> String {
        if !self.apps_loaded && !self.index_building && self.index_count == 0 {
            return "正在加载应用…".into();
        }
        if self.index_building {
            return if self.index_count > 0 {
                format!("正在索引 {} 项…", format_count(self.index_count))
            } else {
                "正在建立索引…".into()
            };
        }
        if self.index_count > 0 {
            return format!("{} 项 · 索引于 {}", format_count(self.index_count), self.index_finished_text);
        }
        "文件索引为空".into()
    }

    fn render_footer(&self, p: &egui::Painter, card: Rect) {
        let baseline = card.bottom() - 37.0;
        theme::text(p, Pos2::new(card.left() + 44.0, baseline), Align2::LEFT_CENTER, DEFAULT_HINTS, 15.0, TEXT_MUTED, false);
        if let Some((message, _)) = &self.toast {
            theme::text(p, Pos2::new(card.right() - 42.0, baseline), Align2::RIGHT_CENTER, message, 15.5, ACCENT, false);
        } else {
            theme::text(p, Pos2::new(card.right() - 42.0, baseline), Align2::RIGHT_CENTER, self.index_status(), 15.0, TEXT_MUTED, false);
        }
    }

    fn render_settings(&mut self, ui: &mut Ui, ctx: &Context) {
        if ctx.input(|i| i.key_pressed(Key::Escape)) {
            self.hide_to_tray(ctx);
            return;
        }
        let p = ui.painter().clone();
        let card = Rect::from_min_size(Pos2::new(24.0, 24.0), Vec2::new(SETTINGS_W - 48.0, SETTINGS_H - 48.0));
        let radius = 32.0;
        // Redraw the gradient in the smaller settings viewport, clipped to its shell.
        p.rect_filled(Rect::from_min_size(Pos2::ZERO, Vec2::new(SETTINGS_W, SETTINGS_H)), 0.0, Color32::TRANSPARENT);

        theme::text(&p, Pos2::new(card.left() + 42.0, card.top() + 44.0), Align2::LEFT_CENTER, "QuickFind 设置", 25.0, TEXT_PRIMARY, true);
        let close_rect = Rect::from_center_size(Pos2::new(card.right() - 44.0, card.top() + 44.0), Vec2::splat(42.0));
        let close_resp = ui.interact(close_rect, ui.id().with("qf_settings_close"), Sense::click());
        if close_resp.hovered() {
            p.rect_filled(close_rect, Rounding::same(11.0), theme::rgba(255, 255, 255, 0x16));
            let _ = ctx.set_cursor_icon(CursorIcon::PointingHand);
        }
        theme::icon(&p, close_rect.center(), Align2::CENTER_CENTER, "\u{E711}", 19.0, TEXT_SECONDARY);
        p.line_segment([Pos2::new(card.left() + 1.0, card.top() + 79.0), Pos2::new(card.right() - 1.0, card.top() + 79.0)], Stroke::new(1.0_f32, theme::rgba(255, 255, 255, 0x20)));

        let footer_top = card.bottom() - 95.0;
        p.rect_filled(Rect::from_min_max(Pos2::new(card.left() + 1.0, footer_top), Pos2::new(card.right() - 1.0, card.bottom() - radius)), Rounding::same(0.0), theme::rgba(255, 255, 255, 7));
        p.line_segment([Pos2::new(card.left() + 1.0, footer_top), Pos2::new(card.right() - 1.0, footer_top)], Stroke::new(1.0_f32, theme::rgba(255, 255, 255, 0x20)));

        let mut draft = self.draft.clone().unwrap_or_else(|| SettingsDraft::from_config(&self.config));
        let content_rect = Rect::from_min_max(Pos2::new(card.left() + 42.0, card.top() + 96.0), Pos2::new(card.right() - 24.0, footer_top - 8.0));
        let mut remove_root: Option<usize> = None;
        let mut rebuildclicked = false;

        ui.scope_builder(UiBuilder::new().max_rect(content_rect).layout(Layout::top_down(Align::Min)), |ui| {
            ui.set_clip_rect(content_rect);
            ScrollArea::vertical()
                .id_salt("quickfind_settings_scroll")
                .auto_shrink([false, false])
                .max_height(content_rect.height())
                .show(ui, |ui| {
                    ui.set_width(content_rect.width() - 18.0);
                    // 启动
                    settings_card(ui, |ui| {
                        section_title(ui, "启动");
                        ui.add_space(13.0);
                        checkbox_row(ui, &mut draft.auto_start, "开机自动启动 QuickFind");
                        ui.add_space(9.0);
                        hint(ui, "登录 Windows 后自动在后台运行，按快捷键随时呼出。");
                    });
                    // 呼出快捷键
                    settings_card(ui, |ui| {
                        section_title(ui, "呼出快捷键");
                        ui.add_space(11.0);
                        for (spec, label) in HOTKEY_CHOICES {
                            if radio_row(ui, draft.hotkey.eq_ignore_ascii_case(spec), label) {
                                draft.hotkey = spec.to_string();
                            }
                            ui.add_space(4.0);
                        }
                        ui.add_space(7.0);
                        hint(ui, "快捷键全局生效。若被其他程序占用，QuickFind 会提示并保留原快捷键。");
                    });
                    // 搜索历史
                    settings_card(ui, |ui| {
                        section_title(ui, "搜索历史");
                        ui.add_space(11.0);
                        let count = self.config.recent.len();
                        let (status, color) = if count > 0 {
                            (format!("最近使用记录：{count} 条"), TEXT_SECONDARY)
                        } else if draft.history_cleared {
                            ("搜索历史已清除".to_string(), ACCENT)
                        } else {
                            ("暂无搜索历史".to_string(), TEXT_SECONDARY)
                        };
                        ui.label(RichText::new(status).font(theme::font(18.0, false)).color(color));
                        ui.add_space(13.0);
                        let clear_resp = button_widget(ui, "清除搜索历史", 143.0, 45.0, ButtonStyle::Danger, count > 0);
                        if clear_resp.clicked() && self.clear_history() {
                            draft.history_cleared = true;
                        }
                        ui.add_space(12.0);
                        hint(ui, "点击后立即清空“最近使用”，不会删除应用、文件或搜索范围。");
                    });
                    // 文件搜索范围
                    settings_card(ui, |ui| {
                        section_title(ui, "文件搜索范围");
                        ui.add_space(11.0);
                        if draft.roots.is_empty() {
                            ui.label(RichText::new("尚未添加搜索目录").font(theme::font(17.0, false)).color(TEXT_MUTED));
                            ui.add_space(8.0);
                        }
                        for (i, root) in draft.roots.iter().enumerate() {
                            let (row_rect, _) = ui.allocate_exact_size(Vec2::new(ui.available_width(), 46.0), Sense::hover());
                            let row = row_rect.shrink2(Vec2::new(0.0, 3.0));
                            theme::card(ui.painter(), row, 10.0, Color32::from_rgb(0x1A, 0x1A, 0x21), Stroke::new(1.0_f32, theme::rgba(255, 255, 255, 0x1C)));
                            theme::icon(ui.painter(), Pos2::new(row.left() + 24.0, row.center().y), Align2::CENTER_CENTER, "\u{E8B7}", 17.0, TEXT_MUTED);
                            let galley = ui.painter().layout(root.clone(), theme::font(17.0, false), TEXT_SECONDARY, (row.width() - 135.0).max(80.0));
                            ui.painter().galley(Pos2::new(row.left() + 45.0, row.center().y - galley.size().y / 2.0), galley, TEXT_SECONDARY);
                            let remove_rect = Rect::from_center_size(Pos2::new(row.right() - 40.0, row.center().y), Vec2::new(56.0, 32.0));
                            let rr = ui.interact(remove_rect, ui.id().with(("qf_remove_root", i)), Sense::click());
                            if rr.hovered() {
                                ui.painter().rect_filled(remove_rect, Rounding::same(8.0), theme::rgba(255, 255, 255, 0x1C));
                                let _ = ui.ctx().set_cursor_icon(CursorIcon::PointingHand);
                            }
                            theme::text(ui.painter(), remove_rect.center(), Align2::CENTER_CENTER, "移除", 16.0, if rr.hovered() { TEXT_PRIMARY } else { TEXT_MUTED }, false);
                            if rr.clicked() {
                                remove_root = Some(i);
                            }
                            ui.add_space(6.0);
                        }
                        ui.add_space(4.0);
                        ui.horizontal(|ui| {
                            if button_widget(ui, "添加文件夹", 135.0, 45.0, ButtonStyle::Secondary, true).clicked() {
                                self.pending_add_root = true;
                                ui.ctx().request_repaint();
                            }
                            ui.add_space(12.0);
                            if button_widget(ui, "恢复默认", 121.0, 45.0, ButtonStyle::Secondary, true).clicked() {
                                draft.roots = qf_platform::default_search_roots();
                            }
                        });
                        ui.add_space(12.0);
                        hint(ui, "只索引文件名和路径，不读取文件内容。默认包含桌面、下载、文档、图片、音乐和视频。");
                    });
                    // 索引
                    settings_card(ui, |ui| {
                        section_title(ui, "索引");
                        ui.add_space(11.0);
                        let status = if self.index_building {
                            format!("正在建立索引… 已扫描 {} 项", format_count(self.index_count))
                        } else if self.index_count > 0 {
                            format!("已索引 {} 项，最近完成于 {}", format_count(self.index_count), qf_platform::local_time_text())
                        } else {
                            "索引为空，请添加搜索目录或点击重建。".into()
                        };
                        ui.label(RichText::new(status).font(theme::font(18.0, false)).color(TEXT_SECONDARY));
                        ui.add_space(13.0);
                        if button_widget(ui, "立即重建索引", 162.0, 45.0, ButtonStyle::Secondary, true).clicked() {
                            rebuildclicked = true;
                        }
                        ui.add_space(12.0);
                        hint(ui, "重建在后台进行，不会阻塞搜索。");
                    });
                    ui.add_space(4.0);
                });
        });
        if let Some(index) = remove_root {
            if index < draft.roots.len() {
                draft.roots.remove(index);
            }
        }
        if rebuildclicked {
            let old_roots = self.config.roots.clone();
            self.config.roots = normalize_roots(&draft.roots);
            self.config.save();
            self.rebuild_index();
            draft.roots = self.config.roots.clone();
            let _ = old_roots;
        }

        // Footer: inline status/error (never a native popup) + action buttons.
        let footer_text = match &self.settings_error {
            Some(error) => {
                let short: String = error.chars().take(38).collect();
                if error.chars().count() > 38 {
                    format!("{short}…")
                } else {
                    short
                }
            }
            None => "QuickFind Rust 0.1  ·  设置保存在本机".to_string(),
        };
        let footer_color = if self.settings_error.is_some() { DANGER } else { TEXT_MUTED };
        theme::text(&p, Pos2::new(card.left() + 42.0, card.bottom() - 47.0), Align2::LEFT_CENTER, footer_text, 15.0, footer_color, false);
        let save_rect = Rect::from_min_size(Pos2::new(card.right() - 40.0 - 124.0, card.bottom() - 74.0), Vec2::new(124.0, 54.0));
        let cancel_rect = Rect::from_min_size(Pos2::new(save_rect.left() - 12.0 - 124.0, save_rect.top()), Vec2::new(124.0, 54.0));
        let save_resp = ui.interact(save_rect, ui.id().with("qf_save_settings"), Sense::click());
        paint_button(&p, save_rect, "保存", ButtonStyle::Primary, true, save_resp.hovered());
        let cancel_resp = ui.interact(cancel_rect, ui.id().with("qf_cancel_settings"), Sense::click());
        paint_button(&p, cancel_rect, "取消", ButtonStyle::Secondary, true, cancel_resp.hovered());
        if save_rect.contains(ctx.pointer_hover_pos().unwrap_or(Pos2::new(-1.0, -1.0))) || cancel_rect.contains(ctx.pointer_hover_pos().unwrap_or(Pos2::new(-1.0, -1.0))) {
            let _ = ctx.set_cursor_icon(CursorIcon::PointingHand);
        }

        self.draft = Some(draft);
        if close_resp.clicked() || cancel_resp.clicked() {
            if self.mode == Mode::Settings {
                self.hide_to_tray(ctx);
            }
        } else if save_resp.clicked() {
            self.pending_save = true;
            ctx.request_repaint();
        }
    }
}

fn normalize_roots(roots: &[String]) -> Vec<String> {
    let mut out = Vec::new();
    for root in roots {
        let trimmed = root.trim().trim_end_matches(['\\', '/']).to_string();
        if !trimmed.is_empty() && !out.iter().any(|r: &String| r.eq_ignore_ascii_case(&trimmed)) {
            out.push(trimmed);
        }
    }
    out
}

pub fn format_count(value: usize) -> String {
    let raw = value.to_string();
    let mut out = String::new();
    for (i, c) in raw.chars().enumerate() {
        if i > 0 && (raw.len() - i) % 3 == 0 {
            out.push(',');
        }
        out.push(c);
    }
    out
}

fn settings_card(ui: &mut Ui, add: impl FnOnce(&mut Ui)) {
    egui::Frame::none()
        .fill(Color32::from_rgb(0x23, 0x23, 0x2C))
        .stroke(Stroke::new(1.0_f32, theme::rgba(255, 255, 255, 0x20)))
        .rounding(Rounding::same(18.0))
        .inner_margin(Margin::symmetric(27.0, 23.0))
        .outer_margin(Margin::symmetric(0.0, 16.0))
        .show(ui, |ui| {
            ui.set_width(ui.available_width());
            add(ui);
        });
}

fn section_title(ui: &mut Ui, text: &str) {
    ui.label(RichText::new(text).font(theme::font(17.0, true)).color(ACCENT));
}

fn hint(ui: &mut Ui, text: &str) {
    ui.add(
        egui::Label::new(
            RichText::new(text)
                .font(theme::font(16.0, false))
                .color(TEXT_MUTED),
        )
        .wrap(),
    );
}

fn checkbox_row(ui: &mut Ui, checked: &mut bool, label: &str) -> Response {
    let (rect, resp) = ui.allocate_exact_size(Vec2::new(ui.available_width(), 40.0), Sense::click());
    let box_rect = Rect::from_min_size(Pos2::new(rect.left() + 1.0, rect.center().y - 13.0), Vec2::splat(26.0));
    let p = ui.painter();
    if *checked {
        p.rect_filled(box_rect, Rounding::same(7.0), ACCENT);
        p.line_segment([Pos2::new(box_rect.left() + 6.0, box_rect.center().y), Pos2::new(box_rect.left() + 11.0, box_rect.bottom() - 7.0)], Stroke::new(2.6_f32, Color32::WHITE));
        p.line_segment([Pos2::new(box_rect.left() + 11.0, box_rect.bottom() - 7.0), Pos2::new(box_rect.right() - 6.0, box_rect.top() + 7.0)], Stroke::new(2.6_f32, Color32::WHITE));
    } else {
        p.rect_filled(box_rect, Rounding::same(7.0), Color32::from_rgb(0x1A, 0x1A, 0x21));
        p.rect_stroke(box_rect, Rounding::same(7.0), Stroke::new(1.2_f32, theme::rgba(255, 255, 255, 0x45)));
    }
    theme::text(p, Pos2::new(box_rect.right() + 17.0, rect.center().y), Align2::LEFT_CENTER, label, 21.0, TEXT_PRIMARY, false);
    if resp.hovered() {
        let _ = ui.ctx().set_cursor_icon(CursorIcon::PointingHand);
    }
    if resp.clicked() {
        *checked = !*checked;
    }
    resp
}

fn radio_row(ui: &mut Ui, selected: bool, label: &str) -> bool {
    let (rect, resp) = ui.allocate_exact_size(Vec2::new(ui.available_width(), 39.0), Sense::click());
    let center = Pos2::new(rect.left() + 14.0, rect.center().y);
    let p = ui.painter();
    p.circle_stroke(center, 12.0, Stroke::new(if selected { 2.2_f32 } else { 1.3_f32 }, if selected { ACCENT } else { Color32::from_rgb(0x5C, 0x5C, 0x6C) }));
    if selected {
        p.circle_filled(center, 6.0, ACCENT);
    }
    theme::text(p, Pos2::new(rect.left() + 44.0, rect.center().y), Align2::LEFT_CENTER, label, 21.0, TEXT_PRIMARY, false);
    if resp.hovered() {
        let _ = ui.ctx().set_cursor_icon(CursorIcon::PointingHand);
    }
    resp.clicked()
}

#[derive(Clone, Copy)]
enum ButtonStyle {
    Primary,
    Secondary,
    Danger,
}

fn button_widget(ui: &mut Ui, label: &str, width: f32, height: f32, style: ButtonStyle, enabled: bool) -> Response {
    let (rect, resp) = ui.allocate_exact_size(Vec2::new(width, height), if enabled { Sense::click() } else { Sense::hover() });
    let hovered = enabled && resp.hovered();
    paint_button(ui.painter(), rect, label, style, enabled, hovered);
    if hovered {
        let _ = ui.ctx().set_cursor_icon(CursorIcon::PointingHand);
    }
    resp
}

fn paint_button(p: &egui::Painter, rect: Rect, label: &str, style: ButtonStyle, enabled: bool, hovered: bool) {
    let (fill, stroke, fg) = match style {
        ButtonStyle::Primary => (
            if hovered { Color32::from_rgb(0x7D, 0xAB, 0xFF) } else { ACCENT },
            Stroke::new(1.0_f32, Color32::TRANSPARENT),
            Color32::WHITE,
        ),
        ButtonStyle::Secondary => (
            if hovered { Color32::from_rgb(0x2A, 0x2A, 0x34) } else { Color32::from_rgb(0x1A, 0x1A, 0x21) },
            Stroke::new(1.0_f32, theme::rgba(255, 255, 255, 0x45)),
            if enabled { TEXT_PRIMARY } else { TEXT_MUTED },
        ),
        ButtonStyle::Danger => (
            if hovered { Color32::from_rgb(0x45, 0x2B, 0x32) } else { Color32::from_rgb(0x31, 0x21, 0x26) },
            Stroke::new(1.0_f32, if enabled { theme::rgba(0xE0, 0x6C, 0x6C, 0x9E) } else { theme::rgba(0xE0, 0x6C, 0x6C, 0x45) }),
            if enabled { DANGER } else { theme::rgba(0xE0, 0x6C, 0x6C, 0x75) },
        ),
    };
    p.rect_filled(rect, Rounding::same(11.0), fill);
    if stroke.color != Color32::TRANSPARENT {
        p.rect_stroke(rect, Rounding::same(11.0), stroke);
    }
    theme::text(p, rect.center(), Align2::CENTER_CENTER, label, 18.0, fg, style_primary(style));
}

fn style_primary(style: ButtonStyle) -> bool {
    matches!(style, ButtonStyle::Primary | ButtonStyle::Danger)
}
