#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]

mod app;
mod theme;
mod ui;

use app::{QuickFindApp, StartupOptions};
use eframe::egui;
use std::sync::Arc;

fn main() -> eframe::Result<()> {
    let args: Vec<String> = std::env::args().collect();
    let opts = StartupOptions {
        startup: has_arg(&args, "--startup"),
        settings: has_arg(&args, "--settings"),
        query: arg_value(&args, "--query"),
    };

    if has_arg(&args, "--selftest") {
        let output = arg_value(&args, "--selftest")
            .or_else(|| args.get(2).cloned())
            .unwrap_or_else(|| "selftest-rust.log".into());
        std::process::exit(run_selftest(&output));
    }

    let instance = match qf_platform::acquire_instance() {
        Ok(lease) => lease,
        Err(()) => return Ok(()),
    };

    let icon = load_icon();
    let viewport = egui::ViewportBuilder::default()
        .with_title("QuickFind")
        .with_inner_size([theme::WIN_W, theme::WIN_H])
        .with_min_inner_size([theme::WIN_W, theme::WIN_H])
        .with_decorations(false)
        .with_transparent(false)
        .with_resizable(false)
        .with_taskbar(false)
        .with_always_on_top()
        .with_active(true)
        // Keep the native viewport "visible" so winit keeps pumping update().
        // It starts off-screen; QuickFindApp moves it to the cursor monitor when shown,
        // and back off-screen when hidden to the tray.
        .with_position([-32000.0, -32000.0])
        .with_icon(icon);
    let native_options = eframe::NativeOptions {
        viewport,
        centered: false,
        ..Default::default()
    };
    eframe::run_native(
        "QuickFind",
        native_options,
        Box::new(move |cc| Ok(Box::new(QuickFindApp::new(cc, opts, instance)))),
    )
}

fn load_icon() -> Arc<egui::IconData> {
    let image = image::load_from_memory(include_bytes!("../../../assets/logo.png"))
        .expect("embedded QuickFind logo")
        .to_rgba8();
    let (width, height) = image.dimensions();
    Arc::new(egui::IconData {
        rgba: image.into_raw(),
        width,
        height,
    })
}

fn has_arg(args: &[String], name: &str) -> bool {
    args.iter().any(|arg| arg.eq_ignore_ascii_case(name))
}

fn arg_value(args: &[String], name: &str) -> Option<String> {
    let prefix = format!("{name}=");
    for (i, arg) in args.iter().enumerate() {
        if arg.to_ascii_lowercase().starts_with(&prefix.to_ascii_lowercase()) {
            return Some(arg[prefix.len()..].to_string());
        }
        if arg.eq_ignore_ascii_case(name) {
            return args.get(i + 1).cloned();
        }
    }
    None
}

/// Headless smoke tests for packaged builds. Detailed unit tests live in qf-core.
fn run_selftest(output: &str) -> i32 {
    let mut lines = vec!["QuickFind Rust self test".to_string(), "=======================".to_string()];
    let mut failed = 0;
    let mut check = |name: &str, ok: bool| {
        lines.push(format!("  {}  {}", if ok { "PASS" } else { "FAIL" }, name));
        if !ok {
            failed += 1;
        }
    };
    check("calculator arithmetic", qf_core::calculator::try_evaluate("2 + 3 * 4") == Some(14.0));
    check("calculator percentage", qf_core::calculator::try_evaluate("200*10%") == Some(20.0));
    check("bare number is not a calculation", qf_core::calculator::try_evaluate("2026").is_none());
    let mut config = qf_core::Config::default();
    config.add_recent(r"C:\demo\report.pdf", "report.pdf", qf_core::EntryKind::File, 8);
    check("recent history recorded", config.recent.len() == 1);
    check("clear history empties list", config.clear_recent() == 1 && config.recent.is_empty());
    let engine = qf_core::SearchEngine::new();
    check("built-in providers registered", engine.provider_ids() == vec!["builtin.commands", "builtin.calculator"]);
    check("calculation result provider", engine.query("2+2", 8).first().map(|e| e.result_text.as_str()) == Some("4"));
    lines.push(String::new());
    lines.push(if failed == 0 { "RESULT: PASS".into() } else { format!("RESULT: FAIL ({failed})") });
    let report = lines.join("\r\n");
    let _ = std::fs::write(output, &report);
    println!("{report}");
    if failed == 0 { 0 } else { 1 }
}
