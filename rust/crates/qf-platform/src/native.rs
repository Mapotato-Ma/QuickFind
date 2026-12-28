use std::ptr;

#[cfg(windows)]
fn wide(value: &str) -> Vec<u16> {
    use std::os::windows::ffi::OsStrExt;
    std::ffi::OsStr::new(value)
        .encode_wide()
        .chain(std::iter::once(0))
        .collect()
}

#[cfg(windows)]
fn shell_execute(verb: &str, file: &str, args: Option<&str>) -> Result<(), String> {
    use windows_sys::Win32::UI::Shell::ShellExecuteW;
    use windows_sys::Win32::UI::WindowsAndMessaging::SW_SHOWNORMAL;
    let verb_w = wide(verb);
    let file_w = wide(file);
    let args_w = args.map(wide);
    let result = unsafe {
        ShellExecuteW(
            ptr::null_mut(),
            verb_w.as_ptr(),
            file_w.as_ptr(),
            args_w.as_ref().map(|x| x.as_ptr()).unwrap_or(ptr::null()),
            ptr::null(),
            SW_SHOWNORMAL,
        )
    };
    let code = result as isize;
    if code > 32 {
        Ok(())
    } else {
        let last = std::io::Error::last_os_error();
        Err(format!("ShellExecute 失败（代码 {code}）：{last}"))
    }
}

#[cfg(windows)]
pub fn open_path(path: &str) -> Result<(), String> {
    shell_execute("open", path, None)
}

#[cfg(windows)]
pub fn open_uri(uri: &str) -> Result<(), String> {
    shell_execute("open", uri, None)
}

#[cfg(windows)]
pub fn run_as_admin(path: &str) -> Result<(), String> {
    shell_execute("runas", path, None)
}

#[cfg(windows)]
pub fn open_containing(path: &str, is_dir: bool) -> Result<(), String> {
    if is_dir {
        return shell_execute("open", "explorer.exe", Some(&format!("\"{path}\"")));
    }
    shell_execute("open", "explorer.exe", Some(&format!("/select,\"{path}\"")))
}

#[cfg(not(windows))]
pub fn open_path(_: &str) -> Result<(), String> {
    Err("Windows only".into())
}
#[cfg(not(windows))]
pub fn open_uri(_: &str) -> Result<(), String> {
    Err("Windows only".into())
}
#[cfg(not(windows))]
pub fn run_as_admin(_: &str) -> Result<(), String> {
    Err("Windows only".into())
}
#[cfg(not(windows))]
pub fn open_containing(_: &str, _: bool) -> Result<(), String> {
    Err("Windows only".into())
}

/// Returns the top-left position (physical pixels) that centers a window on the
/// monitor containing the mouse cursor, matching QuickFind's original behavior.
#[cfg(windows)]
pub fn cursor_work_area(window_width: i32, window_height: i32) -> (i32, i32) {
    use windows_sys::Win32::Foundation::POINT;
    use windows_sys::Win32::Graphics::Gdi::{
        GetMonitorInfoW, MonitorFromPoint, MONITORINFO, MONITOR_DEFAULTTONEAREST,
    };
    use windows_sys::Win32::UI::WindowsAndMessaging::GetCursorPos;
    unsafe {
        let mut point = POINT { x: 0, y: 0 };
        if GetCursorPos(&mut point) == 0 {
            return (100, 100);
        }
        let monitor = MonitorFromPoint(point, MONITOR_DEFAULTTONEAREST);
        let mut info: MONITORINFO = std::mem::zeroed();
        info.cbSize = std::mem::size_of::<MONITORINFO>() as u32;
        if monitor.is_null() || GetMonitorInfoW(monitor, &mut info) == 0 {
            return (100, 100);
        }
        let work = info.rcWork;
        let width = work.right - work.left;
        let height = work.bottom - work.top;
        (
            work.left + (width - window_width) / 2,
            work.top + (height - window_height) / 2,
        )
    }
}

#[cfg(windows)]
pub fn local_time_text() -> String {
    use windows_sys::Win32::Foundation::SYSTEMTIME;
    use windows_sys::Win32::System::SystemInformation::GetLocalTime;
    let mut st: SYSTEMTIME = unsafe { std::mem::zeroed() };
    unsafe { GetLocalTime(&mut st) };
    format!(
        "{:04}-{:02}-{:02} {:02}:{:02}",
        st.wYear, st.wMonth, st.wDay, st.wHour, st.wMinute
    )
}

#[cfg(windows)]
pub fn local_hhmm() -> String {
    use windows_sys::Win32::Foundation::SYSTEMTIME;
    use windows_sys::Win32::System::SystemInformation::GetLocalTime;
    let mut st: SYSTEMTIME = unsafe { std::mem::zeroed() };
    unsafe { GetLocalTime(&mut st) };
    format!("{:02}:{:02}", st.wHour, st.wMinute)
}

#[cfg(not(windows))]
pub fn local_time_text() -> String {
    "1970-01-01 00:00".into()
}
#[cfg(not(windows))]
pub fn local_hhmm() -> String {
    "00:00".into()
}

#[cfg(windows)]
fn message_box(text: &str, caption: &str, flags: u32) -> i32 {
    use windows_sys::Win32::UI::WindowsAndMessaging::MessageBoxW;
    let text_w = wide(text);
    let caption_w = wide(caption);
    unsafe {
        MessageBoxW(
            ptr::null_mut(),
            text_w.as_ptr(),
            caption_w.as_ptr(),
            flags,
        )
    }
}

#[cfg(windows)]
pub fn confirm(title: &str, text: &str) -> bool {
    const MB_YESNO: u32 = 0x4;
    const MB_ICONQUESTION: u32 = 0x20;
    const MB_DEFBUTTON2: u32 = 0x100;
    const MB_SETFOREGROUND: u32 = 0x10000;
    const IDYES: i32 = 6;
    message_box(
        text,
        title,
        MB_YESNO | MB_ICONQUESTION | MB_DEFBUTTON2 | MB_SETFOREGROUND,
    ) == IDYES
}

#[cfg(windows)]
pub fn alert(title: &str, text: &str) {
    const MB_OK: u32 = 0;
    const MB_ICONWARNING: u32 = 0x30;
    const MB_SETFOREGROUND: u32 = 0x10000;
    message_box(text, title, MB_OK | MB_ICONWARNING | MB_SETFOREGROUND);
}

#[cfg(not(windows))]
pub fn confirm(_: &str, _: &str) -> bool {
    false
}
#[cfg(not(windows))]
pub fn alert(_: &str, _: &str) {}

#[cfg(windows)]
pub fn pick_folder(title: &str) -> Option<String> {
    use std::mem::zeroed;
    use windows_sys::Win32::System::Com::CoTaskMemFree;
    use windows_sys::Win32::UI::Shell::{
        SHBrowseForFolderW, SHGetPathFromIDListW, BROWSEINFOW,
    };
    let title_w = wide(title);
    unsafe {
        let mut display = [0u16; 260];
        let mut info: BROWSEINFOW = zeroed();
        info.hwndOwner = ptr::null_mut();
        info.pidlRoot = ptr::null_mut();
        info.pszDisplayName = display.as_mut_ptr();
        info.lpszTitle = title_w.as_ptr();
        // Only file-system folders, editable path, new-style dialog.
        info.ulFlags = 0x0001 | 0x0010 | 0x0040;
        info.lpfn = None;
        info.lParam = 0;
        info.iImage = 0;
        let pidl = SHBrowseForFolderW(&info);
        if pidl.is_null() {
            return None;
        }
        let mut path = [0u16; 32768];
        let ok = SHGetPathFromIDListW(pidl, path.as_mut_ptr());
        CoTaskMemFree(pidl as *const std::ffi::c_void);
        if ok == 0 {
            return None;
        }
        let len = path.iter().position(|&c| c == 0).unwrap_or(path.len());
        Some(String::from_utf16_lossy(&path[..len]))
    }
}

#[cfg(not(windows))]
pub fn pick_folder(_: &str) -> Option<String> {
    None
}

#[cfg(not(windows))]
pub fn cursor_work_area(_: i32, _: i32) -> (i32, i32) {
    (100, 100)
}

#[allow(dead_code)]
fn _uses_c_void() {
    let _ = std::mem::size_of::<std::ffi::c_void>();
}
