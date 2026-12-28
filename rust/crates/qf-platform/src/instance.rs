/// Single-instance lease + wake-up event. The OS releases both handles on exit.
pub struct InstanceLease {
    #[cfg(windows)]
    mutex: windows_sys::Win32::Foundation::HANDLE,
    #[cfg(windows)]
    event: windows_sys::Win32::Foundation::HANDLE,
}

#[cfg(windows)]
impl Drop for InstanceLease {
    fn drop(&mut self) {
        use windows_sys::Win32::Foundation::CloseHandle;
        unsafe {
            if !self.event.is_null() {
                CloseHandle(self.event);
            }
            if !self.mutex.is_null() {
                CloseHandle(self.mutex);
            }
        }
    }
}

impl InstanceLease {
    /// Blocks until another process signals this instance to show its launcher.
    pub fn wait_for_signal(&self) -> bool {
        #[cfg(windows)]
        unsafe {
            use windows_sys::Win32::Foundation::WAIT_OBJECT_0;
            use windows_sys::Win32::System::Threading::{ResetEvent, WaitForSingleObject};
            let hit = WaitForSingleObject(self.event, 0xFFFF_FFFF) == WAIT_OBJECT_0;
            if hit {
                ResetEvent(self.event);
            }
            hit
        }
        #[cfg(not(windows))]
        false
    }
}

// Win32 HANDLEs are kernel objects and safe to use from any thread; access to
// the mutex/event pair is limited to acquiring once, waiting and CloseHandle.
unsafe impl Send for InstanceLease {}
unsafe impl Sync for InstanceLease {}

#[cfg(windows)]
pub fn acquire_instance() -> Result<InstanceLease, ()> {
    use std::ptr;
    use windows_sys::Win32::Foundation::{GetLastError, ERROR_ALREADY_EXISTS};
    use windows_sys::Win32::System::Threading::{CreateEventW, CreateMutexW, SetEvent};
    let mutex_name: Vec<u16> = "Local\\QuickFind.Rust.SingleInstance.v1\0".encode_utf16().collect();
    let event_name: Vec<u16> = "Local\\QuickFind.Rust.Show.v1\0".encode_utf16().collect();
    unsafe {
        let event = CreateEventW(ptr::null_mut(), 0, 0, event_name.as_ptr());
        if event.is_null() {
            return Err(());
        }
        let mutex = CreateMutexW(ptr::null_mut(), 0, mutex_name.as_ptr());
        if mutex.is_null() {
            return Err(());
        }
        if GetLastError() == ERROR_ALREADY_EXISTS {
            SetEvent(event);
            return Err(());
        }
        Ok(InstanceLease { mutex, event })
    }
}

#[cfg(not(windows))]
pub fn acquire_instance() -> Result<InstanceLease, ()> {
    Ok(InstanceLease {})
}
