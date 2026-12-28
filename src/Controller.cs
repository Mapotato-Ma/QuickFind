using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace QuickFind
{
    public sealed class Controller : IDisposable
    {
        private readonly Dispatcher _dispatcher;
        private readonly bool _startup;
        private readonly string _startupQuery;
        private readonly bool _startupSettings;
        private bool _registeredHotkey;
        private bool _disposed;
        private bool _appsRefreshing;

        public Config Config;
        public FileIndex Index;
        public SearchEngine Engine;
        public MainWindow Launcher;
        public SettingsWindow Settings;
        public TrayController Tray;
        public bool IsExiting;

        public Controller(Config config, bool startup, string query, bool settings)
        {
            Config = config;
            _startup = startup;
            _startupQuery = query;
            _startupSettings = settings;
            _dispatcher = Dispatcher.CurrentDispatcher;
        }

        public bool IsSettingsOpen
        {
            get { return Settings != null && Settings.IsVisible; }
        }

        public void Start()
        {
            Engine = new SearchEngine();
            Index = new FileIndex(_dispatcher);
            Index.LoadCache();
            Engine.SetFiles(Index.Files);

            Launcher = new MainWindow(this);
            Launcher.AutoHideEnabled = string.IsNullOrEmpty(_startupQuery);
            Launcher.Initialize();

            Index.Changed += delegate
            {
                Engine.SetFiles(Index.Files);
                Launcher.RefreshAfterIndexChange();
            };
            Index.Progress += delegate(int count)
            {
                Launcher.UpdateIndexStatus();
            };

            Tray = new TrayController(this);
            EnsureAutoStart();
            RegisterInitialHotkey();

            Index.StartRebuild(Config.Roots);
            Launcher.UpdateIndexStatus();

            RefreshApps();

            if (!string.IsNullOrEmpty(_startupQuery))
            {
                Launcher.ShowLauncher();
                Launcher.SetQuery(_startupQuery);
            }
            else if (_startupSettings)
            {
                ShowSettings();
            }
            else if (!_startup)
            {
                Launcher.ShowLauncher();
            }

            if (Config.ShowWelcome)
            {
                Config.ShowWelcome = false;
                Config.Save();
                if (Tray != null)
                {
                    Tray.ShowWelcome(Native.HotkeyDisplay(Config.Hotkey));
                }
            }
        }

        private void RefreshApps()
        {
            if (_appsRefreshing)
            {
                return;
            }
            _appsRefreshing = true;
            Thread appThread = new Thread(BuildAppsThread);
            appThread.IsBackground = true;
            appThread.SetApartmentState(ApartmentState.STA);
            appThread.Name = "QuickFind.AppCatalog";
            appThread.Start();
        }

        private void BuildAppsThread()
        {
            List<Entry> apps;
            try
            {
                apps = AppCatalog.Build();
            }
            catch (Exception ex)
            {
                Log.Write("构建应用目录异常: " + ex.Message);
                apps = new List<Entry>();
            }

            try
            {
                _dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate()
                {
                    _appsRefreshing = false;
                    Engine.SetApps(apps);
                    ForEachLauncherLoading();
                }));
            }
            catch (Exception)
            {
                _appsRefreshing = false;
            }
        }

        private void ForEachLauncherLoading()
        {
            if (Launcher != null)
            {
                Launcher.SetAppsLoaded(true);
                Launcher.RefreshAfterIndexChange();
            }
        }

        private void EnsureAutoStart()
        {
            if (Config.FirstRun)
            {
                Config.FirstRun = false;
                Config.AutoStart = true;
                Config.ShowWelcome = true;
                Config.Save();
            }

            string error;
            if (Config.AutoStart)
            {
                if (!AutoStart.Apply(true, out error))
                {
                    Log.Write("写入开机自启动失败: " + error);
                }
            }
            else if (AutoStart.IsEnabled())
            {
                AutoStart.Apply(false, out error);
            }
        }

        private void RegisterInitialHotkey()
        {
            string error;
            if (TryRegisterHotkey(Config.Hotkey, out error))
            {
                Config.Save();
                return;
            }

            Log.Write("注册快捷键失败: " + error);
            string[] alternatives = new string[] { "Ctrl+Alt+Space", "Ctrl+Shift+Space" };
            for (int i = 0; i < alternatives.Length; i++)
            {
                if (string.Equals(alternatives[i], Config.Hotkey, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (TryRegisterHotkey(alternatives[i], out error))
                {
                    Config.Hotkey = alternatives[i];
                    Config.Save();
                    Launcher.UpdateHotkeyLabel(Config.Hotkey);
                    if (Tray != null)
                    {
                        Tray.UpdateHotkey(Config.Hotkey);
                        Tray.ShowMessage("快捷键已调整", "原快捷键被占用，已改用 " + Native.HotkeyDisplay(Config.Hotkey) + "。");
                    }
                    return;
                }
            }

            if (Tray != null)
            {
                Tray.ShowMessage("快捷键注册失败", "快捷键可能被其他程序占用，请从托盘菜单打开 QuickFind。");
            }
        }

        private bool TryRegisterHotkey(string spec, out string error)
        {
            error = null;
            uint modifiers;
            uint vk;
            if (!Native.ParseHotkey(spec, out modifiers, out vk))
            {
                error = "无效的快捷键：" + spec;
                return false;
            }

            if (_registeredHotkey)
            {
                Native.UnregisterHotKey(Launcher.Handle, MainWindow.HotkeyId);
                _registeredHotkey = false;
            }

            if (!Native.RegisterHotKey(Launcher.Handle, MainWindow.HotkeyId, modifiers, vk))
            {
                error = "快捷键 " + Native.HotkeyDisplay(spec) + " 已被其他程序占用。";
                return false;
            }

            _registeredHotkey = true;
            Config.Hotkey = spec;
            Log.Write("已注册全局快捷键: " + spec + " (hwnd=" + Launcher.Handle + ")");
            if (Launcher != null)
            {
                Launcher.UpdateHotkeyLabel(spec);
            }
            return true;
        }

        public void ToggleLauncher()
        {
            if (Launcher == null)
            {
                return;
            }
            if (Launcher.IsVisible)
            {
                Launcher.HideLauncher(true);
            }
            else
            {
                Launcher.ShowLauncher();
            }
        }

        public void ShowLauncher()
        {
            if (Launcher != null)
            {
                Launcher.ShowLauncher();
            }
        }

        public void HideLauncher()
        {
            if (Launcher != null)
            {
                Launcher.HideLauncher(true);
            }
        }

        public void ShowSettings()
        {
            if (Launcher != null)
            {
                Launcher.HideLauncher(true);
            }
            if (Settings != null)
            {
                Settings.Show();
                Settings.Activate();
                Settings.BringToFront();
                return;
            }
            Settings = new SettingsWindow(this);
            Settings.Show();
            Settings.Activate();
            Settings.BringToFront();
        }

        public void SettingsClosed(SettingsWindow window)
        {
            if (ReferenceEquals(Settings, window))
            {
                Settings = null;
            }
        }

        public bool ApplySettings(string hotkey, List<string> roots, bool autoStart, out string error)
        {
            error = null;
            List<string> oldRoots = new List<string>(Config.Roots);
            string oldHotkey = Config.Hotkey;

            if (!TryRegisterHotkey(hotkey, out error))
            {
                string ignored;
                TryRegisterHotkey(oldHotkey, out ignored);
                return false;
            }

            Config.Hotkey = hotkey;
            Config.Roots = new List<string>();
            if (roots != null)
            {
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < roots.Count; i++)
                {
                    string root = roots[i];
                    if (string.IsNullOrEmpty(root))
                    {
                        continue;
                    }
                    root = root.TrimEnd('\\');
                    if (seen.Contains(root))
                    {
                        continue;
                    }
                    seen.Add(root);
                    Config.Roots.Add(root);
                }
            }
            Config.AutoStart = autoStart;

            string autoError;
            if (!AutoStart.Apply(autoStart, out autoError))
            {
                Log.Write("应用开机自启动设置失败: " + autoError);
            }

            Config.Save();
            if (Tray != null)
            {
                Tray.UpdateHotkey(Config.Hotkey);
                Tray.UpdateAutoStart();
            }

            if (RootsChanged(oldRoots, Config.Roots))
            {
                RebuildIndex();
            }
            return true;
        }

        private static bool RootsChanged(List<string> a, List<string> b)
        {
            if (a == null || b == null)
            {
                return true;
            }
            if (a.Count != b.Count)
            {
                return true;
            }
            for (int i = 0; i < a.Count; i++)
            {
                if (!string.Equals(a[i], b[i], StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        public void RebuildIndex()
        {
            if (Index == null)
            {
                return;
            }
            Index.StartRebuild(Config.Roots);
            RefreshApps();
            if (Launcher != null)
            {
                Launcher.UpdateIndexStatus();
            }
        }

        public List<Entry> GetRecentEntries(int max)
        {
            List<Entry> result = new List<Entry>();
            if (Config.Recent == null)
            {
                return result;
            }
            for (int i = 0; i < Config.Recent.Count && result.Count < max; i++)
            {
                RecentItem item = Config.Recent[i];
                if (item == null || string.IsNullOrEmpty(item.Path))
                {
                    continue;
                }
                Entry entry = ResolveRecent(item);
                if (entry == null)
                {
                    continue;
                }
                bool duplicate = false;
                for (int j = 0; j < result.Count; j++)
                {
                    if (string.Equals(result[j].Path, entry.Path, StringComparison.OrdinalIgnoreCase))
                    {
                        duplicate = true;
                        break;
                    }
                }
                if (!duplicate)
                {
                    result.Add(entry);
                }
            }
            return result;
        }

        public int RecentCount
        {
            get { return Config.Recent == null ? 0 : Config.Recent.Count; }
        }

        public bool ClearSearchHistory(out string error)
        {
            error = null;
            List<RecentItem> previous = Config.Recent;
            Config.Recent = new List<RecentItem>();
            if (!Config.TrySave(out error))
            {
                Config.Recent = previous;
                return false;
            }
            Log.Write("已清除搜索历史");
            if (Launcher != null)
            {
                Launcher.RefreshAfterIndexChange();
            }
            return true;
        }

        private Entry ResolveRecent(RecentItem item)
        {
            EntryKind kind = EntryKind.File;
            try
            {
                if (!Enum.TryParse<EntryKind>(item.Kind, true, out kind))
                {
                    kind = EntryKind.File;
                }
            }
            catch (Exception)
            {
                kind = EntryKind.File;
            }

            if (kind == EntryKind.Application)
            {
                Entry[] apps = Engine.Apps;
                for (int i = 0; i < apps.Length; i++)
                {
                    if (string.Equals(apps[i].Path, item.Path, StringComparison.OrdinalIgnoreCase))
                    {
                        return apps[i];
                    }
                }
                if (item.Path.StartsWith("shell:AppsFolder\\", StringComparison.OrdinalIgnoreCase) || File.Exists(item.Path))
                {
                    Entry entry = new Entry(item.Name, item.Path, EntryKind.Application);
                    entry.LaunchPath = item.Path;
                    entry.IsUwp = item.Path.StartsWith("shell:AppsFolder\\", StringComparison.OrdinalIgnoreCase);
                    return entry;
                }
                return null;
            }

            if (kind == EntryKind.Command)
            {
                string id = item.Path;
                if (id.StartsWith("cmd:", StringComparison.OrdinalIgnoreCase))
                {
                    id = id.Substring(4);
                }
                Entry entry = new Entry(item.Name, item.Path, EntryKind.Command);
                entry.CommandId = id;
                return entry;
            }

            if (kind == EntryKind.Web)
            {
                return new Entry(item.Name, item.Path, EntryKind.Web);
            }

            try
            {
                if (File.Exists(item.Path))
                {
                    return new Entry(item.Name, item.Path, EntryKind.File);
                }
                if (Directory.Exists(item.Path))
                {
                    return new Entry(item.Name, item.Path, EntryKind.Folder);
                }
            }
            catch (Exception)
            {
            }
            return null;
        }

        public void LaunchEntry(Entry entry)
        {
            if (entry == null)
            {
                return;
            }
            if (Launcher != null)
            {
                Launcher.HideLauncher(true);
            }

            if (entry.Kind == EntryKind.Command)
            {
                ExecuteCommand(entry.CommandId);
                return;
            }

            if (entry.Kind == EntryKind.Calculator)
            {
                CopyCalculator(entry, false);
                return;
            }

            AddRecent(entry);

            try
            {
                if (entry.Kind == EntryKind.Application)
                {
                    if (entry.IsUwp)
                    {
                        string aumid = entry.Path;
                        string prefix = "shell:AppsFolder\\";
                        if (aumid.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                        {
                            aumid = aumid.Substring(prefix.Length);
                        }
                        Process.Start("explorer.exe", "shell:AppsFolder\\" + aumid);
                    }
                    else
                    {
                        string target = entry.LaunchPath;
                        if (string.IsNullOrEmpty(target))
                        {
                            target = entry.Path;
                        }
                        Native.ShellOpen(target);
                    }
                }
                else if (!string.IsNullOrEmpty(entry.Path))
                {
                    Native.ShellOpen(entry.Path);
                }
            }
            catch (Exception ex)
            {
                Log.Write("打开条目失败: " + ex.Message);
                MessageBox.Show("无法打开：" + entry.Name + Environment.NewLine + ex.Message, "QuickFind", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        public void LaunchEntryAsAdmin(Entry entry)
        {
            if (entry == null)
            {
                return;
            }
            if (!entry.CanRunAsAdmin)
            {
                if (Tray != null)
                {
                    Tray.ShowMessage("无法以管理员身份运行", "Windows 应用或该类型项目不支持提权。");
                }
                return;
            }
            if (Launcher != null)
            {
                Launcher.HideLauncher(true);
            }
            AddRecent(entry);

            string target = entry.Kind == EntryKind.Application ? entry.LaunchPath : entry.Path;
            if (string.IsNullOrEmpty(target))
            {
                target = entry.Path;
            }

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = target;
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                Process.Start(psi);
            }
            catch (Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1223)
                {
                    if (Tray != null)
                    {
                        Tray.ShowMessage("已取消管理员启动", "没有获得管理员权限。");
                    }
                }
                else
                {
                    Log.Write("以管理员身份运行失败: " + ex.Message);
                    MessageBox.Show("无法以管理员身份运行：" + entry.Name + Environment.NewLine + ex.Message, "QuickFind", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                Log.Write("以管理员身份运行失败: " + ex.Message);
                MessageBox.Show("无法以管理员身份运行：" + entry.Name + Environment.NewLine + ex.Message, "QuickFind", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        public void CopyCalculator(Entry entry, bool includeExpression)
        {
            if (entry == null)
            {
                return;
            }
            string text = includeExpression
                ? ((entry.Expression == null ? "" : entry.Expression) + " = " + entry.ResultText)
                : entry.ResultText;
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            bool copied = false;
            for (int attempt = 0; attempt < 3 && !copied; attempt++)
            {
                try
                {
                    Clipboard.SetText(text);
                    copied = true;
                }
                catch (Exception)
                {
                    Thread.Sleep(40);
                }
            }

            if (Tray != null)
            {
                if (copied)
                {
                    Tray.ShowMessage("已复制计算结果", text);
                }
                else
                {
                    Tray.ShowMessage("复制失败", "剪贴板正被其他程序占用，请稍后重试。");
                }
            }
        }

        public void OpenLocation(Entry entry)
        {
            if (entry == null)
            {
                return;
            }
            if (Launcher != null)
            {
                Launcher.HideLauncher(true);
            }
            try
            {
                if (entry.Kind == EntryKind.Application)
                {
                    string target = entry.Target;
                    if (string.IsNullOrEmpty(target) && !string.IsNullOrEmpty(entry.Path) && entry.Path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                    {
                        target = AppCatalog.ResolveShortcutTarget(entry.Path);
                    }
                    if (!string.IsNullOrEmpty(target) && File.Exists(target))
                    {
                        Native.OpenContainingFolder(target, false);
                    }
                    else if (!string.IsNullOrEmpty(entry.Path) && File.Exists(entry.Path))
                    {
                        Native.OpenContainingFolder(entry.Path, false);
                    }
                    else if (Tray != null)
                    {
                        Tray.ShowMessage("无法定位", "这个应用没有可打开的文件位置。");
                    }
                    return;
                }

                if (entry.Kind == EntryKind.File || entry.Kind == EntryKind.Folder)
                {
                    if (string.IsNullOrEmpty(entry.Path))
                    {
                        return;
                    }
                    bool isDir = entry.Kind == EntryKind.Folder;
                    Native.OpenContainingFolder(entry.Path, isDir);
                }
            }
            catch (Exception ex)
            {
                Log.Write("定位文件失败: " + ex.Message);
            }
        }

        private void AddRecent(Entry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.Path))
            {
                return;
            }
            Config.AddRecent(entry.Path, entry.Name, entry.Kind, 8);
            Config.Save();
        }

        private void ExecuteCommand(string commandId)
        {
            switch (commandId)
            {
                case "settings":
                    ShowSettings();
                    break;
                case "rebuild":
                    RebuildIndex();
                    if (Tray != null)
                    {
                        Tray.ShowMessage("正在重建索引", "正在后台重新扫描文件并刷新应用列表。");
                    }
                    break;
                case "data":
                    try
                    {
                        Directory.CreateDirectory(Config.DataDirectory);
                        Native.ShellOpen(Config.DataDirectory);
                    }
                    catch (Exception ex)
                    {
                        Log.Write("打开数据目录失败: " + ex.Message);
                    }
                    break;
                case "hide":
                    HideLauncher();
                    break;
                case "quit":
                    Exit();
                    break;
            }
        }

        public void Exit()
        {
            if (IsExiting)
            {
                return;
            }
            IsExiting = true;
            Config.Save();
            if (_registeredHotkey && Launcher != null)
            {
                Native.UnregisterHotKey(Launcher.Handle, MainWindow.HotkeyId);
                _registeredHotkey = false;
            }
            if (Index != null)
            {
                Index.Stop();
            }
            if (Tray != null)
            {
                Tray.Dispose();
                Tray = null;
            }
            if (Settings != null)
            {
                try
                {
                    Settings.Close();
                }
                catch (Exception)
                {
                }
                Settings = null;
            }
            if (Launcher != null)
            {
                try
                {
                    Launcher.Close();
                }
                catch (Exception)
                {
                }
            }
            Application.Current.Shutdown();
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            if (_registeredHotkey && Launcher != null)
            {
                Native.UnregisterHotKey(Launcher.Handle, MainWindow.HotkeyId);
                _registeredHotkey = false;
            }
            if (Index != null)
            {
                Index.Stop();
            }
            if (Tray != null)
            {
                Tray.Dispose();
                Tray = null;
            }
        }
    }
}
