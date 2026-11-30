using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace QuickFind
{
    public static class AppCatalog
    {
        private static readonly string[] SkipNameParts = new string[]
        {
            "readme", "documentation", "release notes", "license", "帮助文档", "网站"
        };

        public static List<Entry> Build()
        {
            List<Entry> apps = new List<Entry>();
            HashSet<string> seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            bool comOk = false;
            try
            {
                comOk = AddAppsFolder(apps, seenNames, seenPaths);
            }
            catch (Exception ex)
            {
                Log.Write("枚举 AppsFolder 失败: " + ex.Message);
            }

            try
            {
                AddStartMenuShortcuts(apps, seenNames, seenPaths);
            }
            catch (Exception ex)
            {
                Log.Write("枚举开始菜单失败: " + ex.Message);
            }

            try
            {
                AddDesktopShortcuts(apps, seenNames, seenPaths);
            }
            catch (Exception ex)
            {
                Log.Write("枚举桌面快捷方式失败: " + ex.Message);
            }

            AddBuiltins(apps, seenNames, seenPaths);

            if (!comOk && apps.Count == 0)
            {
                Log.Write("应用目录为空，请检查系统开始菜单。");
            }

            apps.Sort(delegate(Entry a, Entry b)
            {
                return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });
            Log.Write("已加载应用: " + apps.Count);
            return apps;
        }

        private static bool AddAppsFolder(List<Entry> apps, HashSet<string> seenNames, HashSet<string> seenPaths)
        {
            object shellObject = null;
            object folderObject = null;
            object itemsObject = null;
            try
            {
                Type shellType = Type.GetTypeFromProgID("Shell.Application");
                if (shellType == null)
                {
                    return false;
                }
                dynamic shell = Activator.CreateInstance(shellType);
                shellObject = shell;
                dynamic folder = shell.NameSpace("shell:AppsFolder");
                if (folder == null)
                {
                    return false;
                }
                folderObject = folder;
                dynamic items = folder.Items();
                if (items == null)
                {
                    return false;
                }
                itemsObject = items;

                int count = items.Count;
                for (int i = 0; i < count; i++)
                {
                    object itemObject = null;
                    try
                    {
                        dynamic item = items.Item(i);
                        if (item == null)
                        {
                            continue;
                        }
                        itemObject = item;
                        string name = Convert.ToString(item.Name);
                        string path = Convert.ToString(item.Path);
                        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(path))
                        {
                            continue;
                        }
                        name = name.Trim();

                        if (ShouldSkipName(name))
                        {
                            continue;
                        }

                        bool isUwp = IsAumid(path);
                        if (IsUninstallerShortcut(name, isUwp ? null : path))
                        {
                            continue;
                        }
                        if (!isUwp)
                        {
                            string ext = System.IO.Path.GetExtension(path);
                            if (string.IsNullOrEmpty(ext))
                            {
                                continue;
                            }
                            ext = ext.ToLowerInvariant();
                            if (ext != ".exe" && ext != ".bat" && ext != ".cmd" && ext != ".msc")
                            {
                                continue;
                            }
                            if (!File.Exists(path) && ext == ".exe")
                            {
                                continue;
                            }
                        }

                        string launchPath = isUwp ? "shell:AppsFolder\\" + path : path;
                        if (seenNames.Contains(name))
                        {
                            continue;
                        }
                        if (!isUwp && seenPaths.Contains(path))
                        {
                            continue;
                        }

                        Entry entry = new Entry(name, launchPath, EntryKind.Application);
                        entry.Target = isUwp ? null : path;
                        entry.IsUwp = isUwp;
                        entry.Origin = "AppsFolder";
                        entry.Keywords = BuildKeywords(entry, null);
                        apps.Add(entry);
                        seenNames.Add(name);
                        if (!isUwp)
                        {
                            seenPaths.Add(path);
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Write("读取开始菜单应用失败: " + ex.Message);
                    }
                    finally
                    {
                        ReleaseCom(itemObject);
                    }
                }
                return true;
            }
            finally
            {
                ReleaseCom(itemsObject);
                ReleaseCom(folderObject);
                ReleaseCom(shellObject);
            }
        }

        private static bool IsAumid(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }
            if (path.IndexOf('\\') >= 0 || path.IndexOf('/') >= 0 || path.IndexOf(':') >= 0)
            {
                return false;
            }
            return path.IndexOf('!') > 0 || path.IndexOf('_') > 0;
        }

        private static bool ShouldSkipName(string name)
        {
            string lower = name.ToLowerInvariant();
            for (int i = 0; i < SkipNameParts.Length; i++)
            {
                if (lower.IndexOf(SkipNameParts[i], StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool IsUninstallerShortcut(string name, string target)
        {
            string trimmed = (name ?? "").Trim();
            string lower = trimmed.ToLowerInvariant();
            if (lower.StartsWith("uninstall", StringComparison.Ordinal) || lower.StartsWith("卸载", StringComparison.Ordinal))
            {
                return true;
            }

            if (!string.IsNullOrEmpty(target))
            {
                try
                {
                    string file = System.IO.Path.GetFileName(target).ToLowerInvariant();
                    if (file == "uninstall.exe" || file == "uninst.exe" || file == "unins000.exe" ||
                        file == "unins001.exe" || file == "uninst000.exe")
                    {
                        return true;
                    }
                }
                catch (Exception)
                {
                }
            }
            return false;
        }

        private static void AddStartMenuShortcuts(List<Entry> apps, HashSet<string> seenNames, HashSet<string> seenPaths)
        {
            List<string> dirs = new List<string>();
            try
            {
                string common = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu);
                if (!string.IsNullOrEmpty(common))
                {
                    dirs.Add(System.IO.Path.Combine(common, "Programs"));
                }
            }
            catch (Exception)
            {
            }
            try
            {
                string user = Environment.GetFolderPath(Environment.SpecialFolder.StartMenu);
                if (!string.IsNullOrEmpty(user))
                {
                    dirs.Add(System.IO.Path.Combine(user, "Programs"));
                }
            }
            catch (Exception)
            {
            }

            dynamic shell = CreateShortcutShell();
            try
            {
                for (int d = 0; d < dirs.Count; d++)
                {
                    string dir = dirs[d];
                    if (!Directory.Exists(dir))
                    {
                        continue;
                    }
                    List<string> files;
                    try
                    {
                        files = new List<string>(Directory.GetFiles(dir, "*.lnk", SearchOption.AllDirectories));
                    }
                    catch (Exception)
                    {
                        continue;
                    }
                    for (int i = 0; i < files.Count; i++)
                    {
                        string file = files[i];
                        string name = System.IO.Path.GetFileNameWithoutExtension(file);
                        if (string.IsNullOrEmpty(name) || ShouldSkipName(name))
                        {
                            continue;
                        }
                        if (seenNames.Contains(name) || seenPaths.Contains(file))
                        {
                            continue;
                        }
                        string target = ResolveShortcut(shell, file);
                        if (shell != null)
                        {
                            if (!LooksLikeApplication(target))
                            {
                                continue;
                            }
                        }
                        if (IsUninstallerShortcut(name, target))
                        {
                            continue;
                        }
                        Entry entry = new Entry(name, file, EntryKind.Application);
                        entry.Target = target;
                        entry.Origin = "StartMenu";
                        entry.Keywords = BuildKeywords(entry, null);
                        apps.Add(entry);
                        seenNames.Add(name);
                        seenPaths.Add(file);
                        if (!string.IsNullOrEmpty(target))
                        {
                            seenPaths.Add(target);
                        }
                    }
                }
            }
            finally
            {
                ReleaseCom(shell);
            }
        }

        private static void AddDesktopShortcuts(List<Entry> apps, HashSet<string> seenNames, HashSet<string> seenPaths)
        {
            List<string> dirs = new List<string>();
            try
            {
                dirs.Add(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            }
            catch (Exception)
            {
            }
            try
            {
                dirs.Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory));
            }
            catch (Exception)
            {
            }

            dynamic shell = CreateShortcutShell();
            try
            {
                for (int d = 0; d < dirs.Count; d++)
                {
                    string dir = dirs[d];
                    if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                    {
                        continue;
                    }
                    List<string> files;
                    try
                    {
                        files = new List<string>(Directory.GetFiles(dir, "*.lnk", SearchOption.TopDirectoryOnly));
                    }
                    catch (Exception)
                    {
                        continue;
                    }
                    for (int i = 0; i < files.Count; i++)
                    {
                        string file = files[i];
                        string name = System.IO.Path.GetFileNameWithoutExtension(file);
                        if (string.IsNullOrEmpty(name) || ShouldSkipName(name))
                        {
                            continue;
                        }
                        if (seenNames.Contains(name) || seenPaths.Contains(file))
                        {
                            continue;
                        }
                        string target = ResolveShortcut(shell, file);
                        if (shell != null && !string.IsNullOrEmpty(target) && !LooksLikeApplication(target))
                        {
                            continue;
                        }
                        if (IsUninstallerShortcut(name, target))
                        {
                            continue;
                        }
                        Entry entry = new Entry(name, file, EntryKind.Application);
                        entry.Target = target;
                        entry.Origin = "Desktop";
                        entry.Keywords = BuildKeywords(entry, null);
                        apps.Add(entry);
                        seenNames.Add(name);
                        seenPaths.Add(file);
                        if (!string.IsNullOrEmpty(target))
                        {
                            seenPaths.Add(target);
                        }
                    }
                }
            }
            finally
            {
                ReleaseCom(shell);
            }
        }

        private static dynamic CreateShortcutShell()
        {
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType != null)
                {
                    return Activator.CreateInstance(shellType);
                }
            }
            catch (Exception)
            {
            }
            return null;
        }

        private static string ResolveShortcut(dynamic shell, string shortcutPath)
        {
            if (shell == null)
            {
                return null;
            }
            object shortcutObject = null;
            try
            {
                dynamic shortcut = shell.CreateShortcut(shortcutPath);
                if (shortcut == null)
                {
                    return null;
                }
                shortcutObject = shortcut;
                return Convert.ToString(shortcut.TargetPath);
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                ReleaseCom(shortcutObject);
            }
        }

        private static bool LooksLikeApplication(string target)
        {
            if (string.IsNullOrEmpty(target))
            {
                return false;
            }
            try
            {
                string ext = System.IO.Path.GetExtension(target);
                if (string.IsNullOrEmpty(ext))
                {
                    return false;
                }
                ext = ext.ToLowerInvariant();
                return ext == ".exe" || ext == ".bat" || ext == ".cmd" || ext == ".msc";
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static void AddBuiltins(List<Entry> apps, HashSet<string> seenNames, HashSet<string> seenPaths)
        {
            AddBuiltin(apps, seenNames, seenPaths, "记事本", "notepad.exe", "notepad 文本 编辑器");
            AddBuiltin(apps, seenNames, seenPaths, "计算器", "calc.exe", "calc calculator 计算");
            AddBuiltin(apps, seenNames, seenPaths, "画图", "mspaint.exe", "paint mspaint 绘图");
            AddBuiltin(apps, seenNames, seenPaths, "命令提示符", "cmd.exe", "cmd command prompt 终端");
            AddBuiltin(apps, seenNames, seenPaths, "Windows PowerShell", "WindowsPowerShell\\v1.0\\powershell.exe", "powershell ps 终端");
            AddBuiltin(apps, seenNames, seenPaths, "任务管理器", "taskmgr.exe", "taskmgr task manager");
            AddBuiltin(apps, seenNames, seenPaths, "控制面板", "control.exe", "control panel 控制");
            AddBuiltin(apps, seenNames, seenPaths, "文件资源管理器", "explorer.exe", "explorer 文件 资源管理器");
            AddBuiltin(apps, seenNames, seenPaths, "注册表编辑器", "regedit.exe", "regedit registry");
            AddBuiltin(apps, seenNames, seenPaths, "服务", "services.msc", "services msc");
            AddBuiltin(apps, seenNames, seenPaths, "系统信息", "msinfo32.exe", "msinfo32 system information");
            AddBuiltin(apps, seenNames, seenPaths, "远程桌面连接", "mstsc.exe", "mstsc rdp remote desktop");
            AddBuiltin(apps, seenNames, seenPaths, "字符映射表", "charmap.exe", "charmap character map");
            AddBuiltin(apps, seenNames, seenPaths, "磁盘清理", "cleanmgr.exe", "cleanmgr disk cleanup");
        }

        private static void AddBuiltin(List<Entry> apps, HashSet<string> seenNames, HashSet<string> seenPaths, string name, string relative, string aliases)
        {
            string path;
            try
            {
                path = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), relative);
            }
            catch (Exception)
            {
                return;
            }
            if (!File.Exists(path))
            {
                return;
            }
            if (seenNames.Contains(name) || seenPaths.Contains(path))
            {
                return;
            }
            Entry entry = new Entry(name, path, EntryKind.Application);
            entry.Target = path;
            entry.Origin = "Builtin";
            entry.Keywords = BuildKeywords(entry, aliases);
            apps.Add(entry);
            seenNames.Add(name);
            seenPaths.Add(path);
        }

        private static string BuildKeywords(Entry entry, string explicitAliases)
        {
            StringBuilder builder = new StringBuilder();
            if (!string.IsNullOrEmpty(explicitAliases))
            {
                builder.Append(explicitAliases);
            }
            try
            {
                if (entry.IsUwp)
                {
                    string aumid = entry.Path ?? "";
                    int bang = aumid.IndexOf('!');
                    if (bang > 0)
                    {
                        aumid = aumid.Substring(0, bang);
                    }
                    int underscore = aumid.IndexOf('_');
                    if (underscore > 0)
                    {
                        aumid = aumid.Substring(0, underscore);
                    }
                    string[] parts = aumid.Split('.');
                    if (parts.Length > 0)
                    {
                        builder.Append(' ').Append(parts[parts.Length - 1]);
                    }
                    builder.Append(' ').Append(aumid);
                }
                else
                {
                    string path = entry.Target;
                    if (string.IsNullOrEmpty(path))
                    {
                        path = entry.Path;
                    }
                    if (!string.IsNullOrEmpty(path))
                    {
                        string file = System.IO.Path.GetFileName(path);
                        if (!string.IsNullOrEmpty(file))
                        {
                            string noExt = System.IO.Path.GetFileNameWithoutExtension(file);
                            if (!string.IsNullOrEmpty(noExt) && !string.Equals(noExt, entry.Name, StringComparison.OrdinalIgnoreCase))
                            {
                                builder.Append(' ').Append(noExt);
                            }
                        }
                    }
                }
            }
            catch (Exception)
            {
            }
            return builder.ToString().Trim();
        }

        public static string ResolveShortcutTarget(string shortcutPath)
        {
            if (string.IsNullOrEmpty(shortcutPath) || !shortcutPath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            object shellObject = null;
            object shortcutObject = null;
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null)
                {
                    return null;
                }
                dynamic shell = Activator.CreateInstance(shellType);
                shellObject = shell;
                dynamic shortcut = shell.CreateShortcut(shortcutPath);
                if (shortcut == null)
                {
                    return null;
                }
                shortcutObject = shortcut;
                string target = Convert.ToString(shortcut.TargetPath);
                return target;
            }
            catch (Exception)
            {
                return null;
            }
            finally
            {
                ReleaseCom(shortcutObject);
                ReleaseCom(shellObject);
            }
        }

        public static List<Entry> BuildCommands()
        {
            List<Entry> commands = new List<Entry>();
            commands.Add(MakeCommand("设置", "cmd:settings", "settings"));
            commands.Add(MakeCommand("重建索引", "cmd:rebuild", "rebuild"));
            commands.Add(MakeCommand("打开数据目录", "cmd:data", "data"));
            commands.Add(MakeCommand("隐藏窗口", "cmd:hide", "hide"));
            commands.Add(MakeCommand("退出 QuickFind", "cmd:quit", "quit"));
            return commands;
        }

        private static Entry MakeCommand(string name, string path, string id)
        {
            Entry entry = new Entry(name, path, EntryKind.Command);
            entry.CommandId = id;
            return entry;
        }

        private static void ReleaseCom(object obj)
        {
            if (obj == null)
            {
                return;
            }
            try
            {
                if (Marshal.IsComObject(obj))
                {
                    Marshal.ReleaseComObject(obj);
                }
            }
            catch (Exception)
            {
            }
        }
    }
}
