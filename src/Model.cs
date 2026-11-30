using System;

namespace QuickFind
{
    public enum EntryKind
    {
        Application,
        File,
        Folder,
        Command,
        Web,
        Calculator
    }

    public sealed class Entry
    {
        public string Name;
        public string Path;
        public string Target;
        public string LaunchPath;
        public EntryKind Kind;
        public string CommandId;
        public bool IsUwp;
        public string Origin;
        public string Keywords;
        public string Expression;
        public string ResultText;

        public Entry()
        {
        }

        public Entry(string name, string path, EntryKind kind)
        {
            this.Name = name;
            this.Path = path;
            this.LaunchPath = path;
            this.Kind = kind;
        }

        public string TypeLabel
        {
            get
            {
                switch (Kind)
                {
                    case EntryKind.Application:
                        return "应用";
                    case EntryKind.File:
                        return "文件";
                    case EntryKind.Folder:
                        return "文件夹";
                    case EntryKind.Command:
                        return "命令";
                    case EntryKind.Web:
                        return "链接";
                    case EntryKind.Calculator:
                        return "计算";
                    default:
                        return "";
                }
            }
        }

        public bool HasLocation
        {
            get
            {
                if (Kind == EntryKind.Command)
                {
                    return false;
                }
                if (Kind == EntryKind.Calculator)
                {
                    return false;
                }
                if (IsUwp)
                {
                    return false;
                }
                return !string.IsNullOrEmpty(Path);
            }
        }

        public bool CanRunAsAdmin
        {
            get
            {
                if (IsUwp)
                {
                    return false;
                }
                if (Kind == EntryKind.Application)
                {
                    return !string.IsNullOrEmpty(LaunchPath) || !string.IsNullOrEmpty(Path);
                }
                if (Kind == EntryKind.File)
                {
                    try
                    {
                        string ext = System.IO.Path.GetExtension(Path ?? "");
                        if (string.IsNullOrEmpty(ext))
                        {
                            return false;
                        }
                        ext = ext.ToLowerInvariant();
                        return ext == ".exe" || ext == ".bat" || ext == ".cmd" || ext == ".msi" || ext == ".com";
                    }
                    catch (Exception)
                    {
                        return false;
                    }
                }
                return false;
            }
        }

        public string Subtitle
        {
            get
            {
                switch (Kind)
                {
                    case EntryKind.Application:
                        if (IsUwp)
                        {
                            return "Windows 应用";
                        }
                        if (!string.IsNullOrEmpty(Target))
                        {
                            return Target;
                        }
                        return "应用程序";
                    case EntryKind.Command:
                        return CommandId == null ? "QuickFind 命令" : CommandDescription(CommandId);
                    case EntryKind.Calculator:
                        return (Expression == null ? "" : Expression) + "   ·   Enter 复制结果";
                    case EntryKind.Web:
                        return "在默认浏览器中打开";
                    case EntryKind.Folder:
                        return Path;
                    default:
                        try
                        {
                            string dir = System.IO.Path.GetDirectoryName(Path);
                            return dir == null ? Path : dir;
                        }
                        catch (Exception)
                        {
                            return Path;
                        }
                }
            }
        }

        private static string CommandDescription(string id)
        {
            switch (id)
            {
                case "settings":
                    return "打开 QuickFind 设置";
                case "rebuild":
                    return "重新扫描文件索引并刷新应用列表";
                case "data":
                    return "打开配置与索引所在文件夹";
                case "hide":
                    return "隐藏 QuickFind 搜索窗口";
                case "quit":
                    return "退出 QuickFind";
                default:
                    return "QuickFind 命令";
            }
        }
    }
}
