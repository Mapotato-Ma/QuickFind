using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml.Serialization;

namespace QuickFind
{
    [XmlRoot("QuickFindConfig")]
    public sealed class Config
    {
        public bool AutoStart { get; set; }
        public bool FirstRun { get; set; }
        public bool ShowWelcome { get; set; }
        public string Hotkey { get; set; }
        public int MaxResults { get; set; }
        public List<string> Roots { get; set; }
        public List<RecentItem> Recent { get; set; }

        public Config()
        {
            AutoStart = true;
            FirstRun = true;
            ShowWelcome = true;
            Hotkey = "Alt+Space";
            MaxResults = 8;
            Roots = new List<string>();
            Recent = new List<RecentItem>();
        }

        public static string DataDirectory
        {
            get
            {
                string overrideDir = Environment.GetEnvironmentVariable("QUICKFIND_DATA_DIR");
                if (!string.IsNullOrEmpty(overrideDir))
                {
                    try
                    {
                        return Path.GetFullPath(overrideDir);
                    }
                    catch (Exception)
                    {
                    }
                }
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QuickFind");
                return dir;
            }
        }

        public static string ConfigPath
        {
            get { return Path.Combine(DataDirectory, "config.xml"); }
        }

        public static string IndexCachePath
        {
            get { return Path.Combine(DataDirectory, "index.tsv"); }
        }

        public static string LogPath
        {
            get { return Path.Combine(DataDirectory, "quickfind.log"); }
        }

        public static List<string> GetDefaultRoots()
        {
            List<string> roots = new List<string>();
            AddIfExists(roots, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            AddIfExists(roots, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
            AddIfExists(roots, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            AddIfExists(roots, Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
            AddIfExists(roots, Environment.GetFolderPath(Environment.SpecialFolder.MyMusic));
            AddIfExists(roots, Environment.GetFolderPath(Environment.SpecialFolder.MyVideos));
            return roots;
        }

        private static void AddIfExists(List<string> list, string dir)
        {
            if (string.IsNullOrEmpty(dir))
            {
                return;
            }
            try
            {
                if (!Directory.Exists(dir))
                {
                    return;
                }
                string full = Path.GetFullPath(dir).TrimEnd('\\');
                for (int i = 0; i < list.Count; i++)
                {
                    if (string.Equals(list[i], full, StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }
                }
                list.Add(full);
            }
            catch (Exception)
            {
            }
        }

        public static Config Load()
        {
            Config config = null;
            try
            {
                if (File.Exists(ConfigPath))
                {
                    XmlSerializer serializer = new XmlSerializer(typeof(Config));
                    using (FileStream fs = new FileStream(ConfigPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        config = serializer.Deserialize(fs) as Config;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("读取配置失败: " + ex.Message);
                config = null;
            }

            if (config == null)
            {
                config = new Config();
            }

            if (config.Roots == null)
            {
                config.Roots = GetDefaultRoots();
            }
            else
            {
                List<string> deduped = new List<string>();
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < config.Roots.Count; i++)
                {
                    string root = config.Roots[i];
                    if (string.IsNullOrEmpty(root))
                    {
                        continue;
                    }
                    try
                    {
                        root = Path.GetFullPath(root).TrimEnd('\\');
                    }
                    catch (Exception)
                    {
                        continue;
                    }
                    if (seen.Contains(root))
                    {
                        continue;
                    }
                    seen.Add(root);
                    deduped.Add(root);
                }
                if (deduped.Count == 0)
                {
                    deduped = GetDefaultRoots();
                }
                config.Roots = deduped;
            }
            if (config.Recent == null)
            {
                config.Recent = new List<RecentItem>();
            }
            if (string.IsNullOrEmpty(config.Hotkey))
            {
                config.Hotkey = "Alt+Space";
            }
            if (config.MaxResults < 4 || config.MaxResults > 10)
            {
                config.MaxResults = 8;
            }
            return config;
        }

        public void Save()
        {
            string ignored;
            TrySave(out ignored);
        }

        public bool TrySave(out string error)
        {
            error = null;
            try
            {
                Directory.CreateDirectory(DataDirectory);
                XmlSerializer serializer = new XmlSerializer(typeof(Config));
                string temp = ConfigPath + ".tmp";
                using (FileStream fs = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    serializer.Serialize(fs, this);
                }
                if (File.Exists(ConfigPath))
                {
                    try
                    {
                        File.Replace(temp, ConfigPath, null);
                    }
                    catch (Exception)
                    {
                        File.Copy(temp, ConfigPath, true);
                        try
                        {
                            File.Delete(temp);
                        }
                        catch (Exception)
                        {
                        }
                    }
                }
                else
                {
                    File.Move(temp, ConfigPath);
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Log.Write("保存配置失败: " + ex.Message);
                return false;
            }
        }

        public void AddRecent(string path, string name, EntryKind kind, int max)
        {
            if (string.IsNullOrEmpty(path))
            {
                return;
            }
            if (Recent == null)
            {
                Recent = new List<RecentItem>();
            }
            for (int i = Recent.Count - 1; i >= 0; i--)
            {
                if (string.Equals(Recent[i].Path, path, StringComparison.OrdinalIgnoreCase))
                {
                    Recent.RemoveAt(i);
                }
            }
            RecentItem item = new RecentItem();
            item.Path = path;
            item.Name = name;
            item.Kind = kind.ToString();
            Recent.Insert(0, item);
            while (Recent.Count > max)
            {
                Recent.RemoveAt(Recent.Count - 1);
            }
        }

        public int ClearRecent()
        {
            int removed = Recent == null ? 0 : Recent.Count;
            Recent = new List<RecentItem>();
            return removed;
        }
    }

    public sealed class RecentItem
    {
        [XmlAttribute("path")]
        public string Path { get; set; }

        [XmlAttribute("name")]
        public string Name { get; set; }

        [XmlAttribute("kind")]
        public string Kind { get; set; }
    }

    public static class Log
    {
        private static readonly object Sync = new object();

        public static void Write(string message)
        {
            try
            {
                lock (Sync)
                {
                    Directory.CreateDirectory(Config.DataDirectory);
                    string line = string.Format("{0:yyyy-MM-dd HH:mm:ss}  {1}{2}", DateTime.Now, message, Environment.NewLine);
                    File.AppendAllText(Config.LogPath, line, Encoding.UTF8);
                }
            }
            catch (Exception)
            {
            }
        }
    }
}
