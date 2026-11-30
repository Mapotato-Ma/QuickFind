using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace QuickFind
{
    internal static class Native
    {
        public const int WM_HOTKEY = 0x0312;
        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;
        public const uint MOD_WIN = 0x0008;
        public const uint MOD_NOREPEAT = 0x4000;

        public const uint MONITOR_DEFAULTTONEAREST = 2;
        public const uint SHGFI_ICON = 0x00000100;
        public const uint SHGFI_LARGEICON = 0x00000000;
        public const uint SHGFI_SMALLICON = 0x00000001;
        public const uint SHGFI_USEFILEATTRIBUTES = 0x00000010;
        public const uint SHGFI_SYSICONINDEX = 0x00004000;

        public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        public const int DWMWA_SYSTEMBACKDROP_TYPE = 38;

        public static readonly int WM_SHOW_LAUNCHER = (int)RegisterWindowMessage("QuickFind.ShowLauncher");
        public static readonly int WM_SHOW_SETTINGS = (int)RegisterWindowMessage("QuickFind.ShowSettings");

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public int dwFlags;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string szTypeName;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern uint RegisterWindowMessage(string lpString);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, IntPtr ProcessId);

        [DllImport("kernel32.dll")]
        public static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll")]
        public static extern int GetDpiForWindow(IntPtr hwnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("dwmapi.dll")]
        public static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS margins);

        [StructLayout(LayoutKind.Sequential)]
        public struct MARGINS
        {
            public int Left;
            public int Right;
            public int Top;
            public int Bottom;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("kernel32.dll")]
        public static extern bool AttachConsole(int dwProcessId);

        [DllImport("kernel32.dll")]
        public static extern bool FreeConsole();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        public static void ApplyWindowChrome(IntPtr hwnd, bool roundCorners)
        {
            try
            {
                int dark = 1;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, 4);
            }
            catch (Exception)
            {
            }

            if (roundCorners && Environment.OSVersion.Version.Build >= 22000)
            {
                try
                {
                    int corner = 2; // DWMWCP_ROUND
                    DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, 4);
                }
                catch (Exception)
                {
                }
            }
        }

        public static void ExtendDwmShadow(IntPtr hwnd)
        {
            try
            {
                MARGINS margins = new MARGINS();
                margins.Left = 0;
                margins.Right = 0;
                margins.Top = 0;
                margins.Bottom = 1;
                DwmExtendFrameIntoClientArea(hwnd, ref margins);
            }
            catch (Exception)
            {
            }
        }

        public static void ForceForeground(IntPtr hwnd)
        {
            try
            {
                IntPtr foreground = GetForegroundWindow();
                uint foregroundThread = GetWindowThreadProcessId(foreground, IntPtr.Zero);
                uint thisThread = GetCurrentThreadId();
                if (foregroundThread != 0 && foregroundThread != thisThread)
                {
                    AttachThreadInput(foregroundThread, thisThread, true);
                    SetForegroundWindow(hwnd);
                    AttachThreadInput(foregroundThread, thisThread, false);
                }
                else
                {
                    SetForegroundWindow(hwnd);
                }
            }
            catch (Exception)
            {
            }
        }

        public static bool IsAltSpaceHotkey(int wParam)
        {
            return wParam > 0;
        }

        public static bool ParseHotkey(string spec, out uint modifiers, out uint vk)
        {
            modifiers = 0;
            vk = 0;
            if (string.IsNullOrEmpty(spec))
            {
                return false;
            }

            string[] parts = spec.Split(new char[] { '+' }, StringSplitOptions.RemoveEmptyEntries);
            bool hasKey = false;
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i].Trim();
                if (p.Length == 0)
                {
                    continue;
                }
                string lower = p.ToLowerInvariant();
                if (lower == "alt")
                {
                    modifiers |= MOD_ALT;
                }
                else if (lower == "ctrl" || lower == "control")
                {
                    modifiers |= MOD_CONTROL;
                }
                else if (lower == "shift")
                {
                    modifiers |= MOD_SHIFT;
                }
                else if (lower == "win" || lower == "windows")
                {
                    modifiers |= MOD_WIN;
                }
                else if (lower == "space")
                {
                    vk = 0x20;
                    hasKey = true;
                }
                else if (lower.Length == 1)
                {
                    char c = lower[0];
                    if (c >= 'a' && c <= 'z')
                    {
                        vk = (uint)(0x41 + (c - 'a'));
                        hasKey = true;
                    }
                    else if (c >= '0' && c <= '9')
                    {
                        vk = (uint)(0x30 + (c - '0'));
                        hasKey = true;
                    }
                }
            }

            if (!hasKey || modifiers == 0)
            {
                return false;
            }
            modifiers |= MOD_NOREPEAT;
            return true;
        }

        public static string HotkeyDisplay(string spec)
        {
            if (string.IsNullOrEmpty(spec))
            {
                return "未设置";
            }
            string[] parts = spec.Split(new char[] { '+' }, StringSplitOptions.RemoveEmptyEntries);
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < parts.Length; i++)
            {
                if (i > 0)
                {
                    sb.Append(" + ");
                }
                string p = parts[i].Trim();
                string lower = p.ToLowerInvariant();
                if (lower == "alt")
                {
                    sb.Append("Alt");
                }
                else if (lower == "ctrl" || lower == "control")
                {
                    sb.Append("Ctrl");
                }
                else if (lower == "shift")
                {
                    sb.Append("Shift");
                }
                else if (lower == "space")
                {
                    sb.Append("Space");
                }
                else
                {
                    sb.Append(p);
                }
            }
            return sb.ToString();
        }

        public static void ShellOpen(string target)
        {
            if (string.IsNullOrEmpty(target))
            {
                return;
            }
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = target;
            psi.UseShellExecute = true;
            Process.Start(psi);
        }

        public static void OpenContainingFolder(string path, bool isDirectory)
        {
            if (string.IsNullOrEmpty(path))
            {
                return;
            }
            try
            {
                if (isDirectory)
                {
                    Process.Start("explorer.exe", "\"" + path + "\"");
                }
                else
                {
                    Process.Start("explorer.exe", "/select,\"" + path + "\"");
                }
            }
            catch (Exception)
            {
                Process.Start("explorer.exe", "/select,\"" + path + "\"");
            }
        }

        public static void Broadcast(int message)
        {
            PostMessage(new IntPtr(0xFFFF), (uint)message, IntPtr.Zero, IntPtr.Zero);
        }

        public static int GetDpiSafe(IntPtr hwnd)
        {
            try
            {
                int dpi = GetDpiForWindow(hwnd);
                if (dpi > 0)
                {
                    return dpi;
                }
            }
            catch (Exception)
            {
            }
            return 96;
        }
    }
}
