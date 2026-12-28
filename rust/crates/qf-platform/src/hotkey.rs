use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::mpsc::{self, Sender};
use std::sync::Arc;
use std::thread::{self, JoinHandle};
use std::time::Duration;

#[derive(Clone, Copy, Debug)]
pub enum HotkeyEvent {
    Pressed,
}

pub struct HotkeyHandle {
    stop: Arc<AtomicBool>,
    join: Option<JoinHandle<()>>,
}

impl Drop for HotkeyHandle {
    fn drop(&mut self) {
        self.stop.store(true, Ordering::SeqCst);
        if let Some(join) = self.join.take() {
            let _ = join.join();
        }
    }
}

pub fn display_hotkey(spec: &str) -> String {
    spec.replace('+', " + ")
}

#[cfg(windows)]
mod imp {
    use super::*;
    use windows_sys::Win32::UI::Input::KeyboardAndMouse::{
        RegisterHotKey, UnregisterHotKey, MOD_ALT, MOD_CONTROL, MOD_NOREPEAT, MOD_SHIFT, VK_SPACE,
    };
    use windows_sys::Win32::UI::WindowsAndMessaging::{PeekMessageW, PM_REMOVE, WM_HOTKEY};

    const HOTKEY_ID: i32 = 0x5146;

    pub fn spawn_hotkey(
        spec: String,
        events: Sender<HotkeyEvent>,
        wake_ui: Arc<dyn Fn() + Send + Sync>,
    ) -> Result<HotkeyHandle, String> {
        let (modifiers, vk) = parse_hotkey(&spec).ok_or_else(|| format!("无效的快捷键：{spec}"))?;
        let stop = Arc::new(AtomicBool::new(false));
        let stop_worker = stop.clone();
        let (ready_tx, ready_rx) = mpsc::channel::<Result<(), String>>();
        let join = thread::Builder::new()
            .name("QuickFind.Hotkey".into())
            .spawn(move || {
                let registered = unsafe {
                    RegisterHotKey(std::ptr::null_mut(), HOTKEY_ID, modifiers | MOD_NOREPEAT, vk)
                };
                if registered == 0 {
                    let _ = ready_tx.send(Err(format!(
                        "快捷键 {} 已被其他程序占用。",
                        display_hotkey(&spec)
                    )));
                    return;
                }
                let _ = ready_tx.send(Ok(()));
                let mut msg: windows_sys::Win32::UI::WindowsAndMessaging::MSG =
                    unsafe { std::mem::zeroed() };
                while !stop_worker.load(Ordering::SeqCst) {
                    let found = unsafe {
                        PeekMessageW(&mut msg, std::ptr::null_mut(), 0, 0, PM_REMOVE)
                    };
                    if found != 0 {
                        if msg.message == WM_HOTKEY && msg.wParam as i32 == HOTKEY_ID {
                            let _ = events.send(HotkeyEvent::Pressed);
                            wake_ui();
                        }
                    } else {
                        thread::sleep(Duration::from_millis(18));
                    }
                }
                unsafe {
                    UnregisterHotKey(std::ptr::null_mut(), HOTKEY_ID);
                }
            })
            .map_err(|e| format!("无法启动快捷键线程: {e}"))?;

        match ready_rx.recv_timeout(Duration::from_secs(2)) {
            Ok(Ok(())) => Ok(HotkeyHandle {
                stop,
                join: Some(join),
            }),
            Ok(Err(error)) => {
                let _ = join.join();
                Err(error)
            }
            Err(_) => Err("注册快捷键超时。".into()),
        }
    }

    fn parse_hotkey(spec: &str) -> Option<(u32, u32)> {
        let parts: Vec<String> = spec
            .split('+')
            .map(|x| x.trim().to_ascii_lowercase())
            .collect();
        if parts.last().map(String::as_str) != Some("space") {
            return None;
        }
        let mut modifiers = 0u32;
        for part in &parts[..parts.len().saturating_sub(1)] {
            match part.as_str() {
                "alt" => modifiers |= MOD_ALT,
                "ctrl" | "control" => modifiers |= MOD_CONTROL,
                "shift" => modifiers |= MOD_SHIFT,
                _ => return None,
            }
        }
        if modifiers == 0 {
            return None;
        }
        Some((modifiers, VK_SPACE as u32))
    }
}

#[cfg(windows)]
pub use imp::spawn_hotkey;

#[cfg(not(windows))]
pub fn spawn_hotkey(
    _: String,
    _: Sender<HotkeyEvent>,
    _: Arc<dyn Fn() + Send + Sync>,
) -> Result<HotkeyHandle, String> {
    Err("QuickFind Rust currently supports Windows only.".into())
}
