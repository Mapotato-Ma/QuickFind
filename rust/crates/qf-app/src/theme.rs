use eframe::egui::{
    self, Align2, Color32, Context, FontData, FontDefinitions, FontFamily, FontId, Painter, Pos2,
    Rect, Rounding, Stroke, Vec2,
};
use std::fs;
use std::path::PathBuf;
use std::sync::Arc;

pub const WIN_W: f32 = 1254.0;
pub const WIN_H: f32 = 942.0;
pub const SETTINGS_W: f32 = 1032.0;
pub const SETTINGS_H: f32 = 990.0;

pub const TEXT_PRIMARY: Color32 = Color32::from_rgb(0xF4, 0xF4, 0xF8);
pub const TEXT_SECONDARY: Color32 = Color32::from_rgb(0xA6, 0xA6, 0xB6);
pub const TEXT_MUTED: Color32 = Color32::from_rgb(0x7D, 0x7D, 0x8D);
pub const ACCENT: Color32 = Color32::from_rgb(0x6C, 0x9C, 0xFF);
pub const DANGER: Color32 = Color32::from_rgb(0xE0, 0x6C, 0x6C);

pub fn bold_family() -> FontFamily {
    FontFamily::Name(Arc::from("qf_bold"))
}

pub fn icon_family() -> FontFamily {
    FontFamily::Name(Arc::from("qf_icons"))
}

pub fn font(size: f32, bold: bool) -> FontId {
    FontId::new(size, if bold { bold_family() } else { FontFamily::Proportional })
}

pub fn icon_font(size: f32) -> FontId {
    FontId::new(size, icon_family())
}

fn read_font(name: &str) -> Option<Vec<u8>> {
    let root = std::env::var_os("WINDIR").map(PathBuf::from).unwrap_or_else(|| PathBuf::from(r"C:\Windows"));
    fs::read(root.join("Fonts").join(name)).ok()
}

pub fn install(ctx: &Context) {
    let mut fonts = FontDefinitions::default();
    if let Some(regular) = read_font("msyh.ttc") {
        fonts.font_data.insert("qf_regular".into(), FontData::from_owned(regular));
        fonts
            .families
            .entry(FontFamily::Proportional)
            .or_default()
            .insert(0, "qf_regular".into());
        fonts
            .families
            .entry(FontFamily::Monospace)
            .or_default()
            .push("qf_regular".into());
    }
    if let Some(bold) = read_font("msyhbd.ttc") {
        fonts.font_data.insert("qf_bold_face".into(), FontData::from_owned(bold));
        fonts.families.insert(bold_family(), vec!["qf_bold_face".into()]);
    }
    if let Some(icons) = read_font("segmdl2.ttf") {
        fonts.font_data.insert("qf_icon_face".into(), FontData::from_owned(icons));
        fonts.families.insert(icon_family(), vec!["qf_icon_face".into()]);
    }
    ctx.set_fonts(fonts);

    let mut style = (*ctx.style()).clone();
    style.visuals = egui::Visuals::dark();
    style.visuals.override_text_color = Some(TEXT_PRIMARY);
    style.visuals.panel_fill = Color32::TRANSPARENT;
    style.visuals.window_fill = Color32::TRANSPARENT;
    style.visuals.window_stroke = Stroke::NONE;
    style.visuals.extreme_bg_color = Color32::from_rgb(0x1A, 0x1A, 0x21);
    style.visuals.faint_bg_color = Color32::from_rgba_unmultiplied(0x22, 0x22, 0x2A, 0x80);
    style.visuals.selection.bg_fill = Color32::from_rgb(0x2B, 0x3B, 0x5E);
    style.visuals.selection.stroke = Stroke::new(1.0_f32, ACCENT);
    style.visuals.widgets.noninteractive.bg_fill = Color32::TRANSPARENT;
    style.visuals.widgets.noninteractive.bg_stroke = Stroke::new(1.0_f32, crate::theme::rgba(255, 255, 255, 0x16));
    style.visuals.widgets.inactive.bg_fill = Color32::from_rgb(0x1A, 0x1A, 0x21);
    style.visuals.widgets.inactive.weak_bg_fill = Color32::from_rgb(0x1A, 0x1A, 0x21);
    style.visuals.widgets.inactive.bg_stroke = Stroke::new(1.0_f32, rgba(255, 255, 255, 0x38));
    style.visuals.widgets.inactive.fg_stroke = Stroke::new(1.0_f32, TEXT_PRIMARY);
    style.visuals.widgets.hovered.bg_fill = Color32::from_rgb(0x2A, 0x2A, 0x34);
    style.visuals.widgets.hovered.weak_bg_fill = Color32::from_rgb(0x2A, 0x2A, 0x34);
    style.visuals.widgets.hovered.bg_stroke = Stroke::new(1.0_f32, rgba(255, 255, 255, 0x55));
    style.visuals.widgets.active.bg_fill = Color32::from_rgb(0x20, 0x20, 0x28);
    style.visuals.widgets.active.weak_bg_fill = Color32::from_rgb(0x20, 0x20, 0x28);
    style.visuals.widgets.open.bg_fill = Color32::from_rgb(0x2A, 0x2A, 0x34);
    style.visuals.selection.bg_fill = Color32::from_rgb(0x2B, 0x3B, 0x5E);
    style.visuals.selection.stroke = Stroke::new(1.0_f32, ACCENT);
    style.spacing.item_spacing = Vec2::new(0.0, 0.0);
    style.spacing.button_padding = Vec2::new(14.0, 6.0);
    style.spacing.scroll.bar_width = 8.0;
    style.spacing.scroll.floating = false;
    ctx.set_style(style);
}

pub fn rgba(r: u8, g: u8, b: u8, a: u8) -> Color32 {
    // egui's Color32 is premultiplied. Keep the blend in gamma space so a low
    // alpha white overlay is a subtle tint on the dark Mica-like shell.
    let m = |v: u8| -> u8 { ((v as u16 * a as u16 + 127) / 255) as u8 };
    Color32::from_rgba_premultiplied(m(r), m(g), m(b), a)
}

pub fn text(
    painter: &Painter,
    pos: Pos2,
    anchor: Align2,
    value: impl ToString,
    size: f32,
    color: Color32,
    bold: bool,
) -> Rect {
    painter.text(pos, anchor, value.to_string(), font(size, bold), color)
}

pub fn icon(painter: &Painter, pos: Pos2, anchor: Align2, glyph: &str, size: f32, color: Color32) -> Rect {
    painter.text(pos, anchor, glyph, icon_font(size), color)
}

pub fn card(painter: &Painter, rect: Rect, radius: f32, fill: Color32, stroke: Stroke) {
    painter.rect_filled(rect, Rounding::same(radius), fill);
    if stroke.color != Color32::TRANSPARENT {
        painter.rect_stroke(rect, Rounding::same(radius), stroke);
    }
}

pub fn window_backdrop(painter: &Painter, rect: Rect) {
    // Layered rounded rects emulate the soft shadow of the original WPF shell.
    for i in 0..14 {
        let grow = (14 - i) as f32 * 0.9;
        let alpha = (3 + i * 2).min(36) as u8;
        painter.rect_filled(
            rect.expand(grow),
            Rounding::same(38.0 + grow),
            Color32::from_rgba_unmultiplied(0, 0, 0, alpha),
        );
    }
    let card = rect.shrink(24.0);
    let radius = 34.0;
    painter.rect_filled(card, Rounding::same(radius), Color32::from_rgb(0x1E, 0x1E, 0x28));
    // Subtle upper sheen; rounded corners remain clean on the opaque window.
    let sheen = Rect::from_min_max(card.min, Pos2::new(card.right(), card.top() + 150.0));
    painter.rect_filled(sheen.shrink2(Vec2::new(1.0, 1.0)), Rounding::same(radius - 1.0), rgba(255, 255, 255, 5));
    painter.rect_stroke(card, Rounding::same(radius), Stroke::new(1.0_f32, rgba(255, 255, 255, 0x22)));
}
