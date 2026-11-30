using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Threading;

namespace QuickFind
{
    public sealed class FileIndex
    {
        private const int MaxEntries = 150000;
        private const int MaxDepth = 10;
        private static readonly string[] SkipDirectoryNames = new string[]
        {
            "node_modules", ".git", ".svn", ".hg", "$RECYCLE.BIN", "System Volume Information",
            "AppData", "Windows", "ProgramData", "Program Files", "Program Files (x86)",
            "OneDriveTemp", "Config.Msi", "Recovery"
        };

        private readonly Dispatcher _dispatcher;
        private readonly string _cachePath;
        private volatile Entry[] _files = new Entry[0];
        private Thread _worker;
        private volatile bool _cancel;
        private volatile bool _isBuilding;
        private volatile int _generation;
        private DateTime _lastBuilt;
        private int _lastProgress;

        public event Action Changed;
        public event Action<int> Progress;

        public FileIndex(Dispatcher dispatcher)
            : this(dispatcher, Config.IndexCachePath)
        {
        }

        public FileIndex(Dispatcher dispatcher, string cachePath)
        {
            _dispatcher = dispatcher;
            _cachePath = cachePath;
        }

        public Entry[] Files
        {
            get { return _files; }
        }

        public int Count
        {
            get { return _files.Length; }
        }

        public bool IsBuilding
        {
            get { return _isBuilding; }
        }

        public DateTime LastBuilt
        {
            get { return _lastBuilt; }
        }

        public void LoadCache()
        {
            try
            {
                if (!File.Exists(_cachePath))
                {
                    return;
                }
                List<Entry> list = new List<Entry>();
                using (StreamReader reader = new StreamReader(_cachePath, Encoding.UTF8))
                {
                    string first = reader.ReadLine();
                    if (first == null || !first.StartsWith("# QuickFind index", StringComparison.Ordinal))
                    {
                        return;
                    }
                    string line;
                    int lineCount = 0;
                    while ((line = reader.ReadLine()) != null)
                    {
                        lineCount++;
                        if (lineCount > MaxEntries)
                        {
                            break;
                        }
                        string[] parts = line.Split(new char[] { '\t' }, 3);
                        if (parts.Length != 3)
                        {
                            continue;
                        }
                        long ticks;
                        if (!long.TryParse(parts[0], out ticks))
                        {
                            continue;
                        }
                        bool isDir = parts[1] == "1";
                        string path = parts[2];
                        if (string.IsNullOrEmpty(path))
                        {
                            continue;
                        }
                        string name;
                        try
                        {
                            name = System.IO.Path.GetFileName(path.TrimEnd('\\'));
                        }
                        catch (Exception)
                        {
                            continue;
                        }
                        if (string.IsNullOrEmpty(name))
                        {
                            continue;
                        }
                        Entry entry = new Entry(name, path, isDir ? EntryKind.Folder : EntryKind.File);
                        entry.Origin = "Cache";
                        list.Add(entry);
                    }
                    if (list.Count > 0)
                    {
                        _files = list.ToArray();
                        _lastBuilt = File.GetLastWriteTime(_cachePath);
                        Log.Write("已从缓存载入文件索引: " + _files.Length);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("载入索引缓存失败: " + ex.Message);
            }
        }

        public void StartRebuild(List<string> roots)
        {
            Stop();
            _cancel = false;
            _isBuilding = true;
            int generation = ++_generation;
            List<string> copy = new List<string>();
            if (roots != null)
            {
                for (int i = 0; i < roots.Count; i++)
                {
                    if (!string.IsNullOrEmpty(roots[i]))
                    {
                        copy.Add(roots[i]);
                    }
                }
            }

            _worker = new Thread(delegate()
            {
                Build(copy, generation);
            });
            _worker.IsBackground = true;
            _worker.Priority = ThreadPriority.BelowNormal;
            _worker.Name = "QuickFind.FileIndex";
            _worker.Start();
        }

        public void Stop()
        {
            _cancel = true;
            _generation++;
            Thread worker = _worker;
            if (worker != null && worker.IsAlive)
            {
                try
                {
                    worker.Join(400);
                }
                catch (Exception)
                {
                }
            }
            _worker = null;
        }

        private void Build(List<string> roots, int generation)
        {
            Stopwatch watch = Stopwatch.StartNew();
            List<Entry> list = new List<Entry>(60000);
            bool limitReached = false;
            try
            {
                for (int r = 0; r < roots.Count && !_cancel; r++)
                {
                    string root = roots[r];
                    try
                    {
                        if (!Directory.Exists(root))
                        {
                            continue;
                        }
                        DirectoryInfo rootInfo = new DirectoryInfo(root);
                        string rootName = rootInfo.Name;
                        if (string.IsNullOrEmpty(rootName))
                        {
                            rootName = root;
                        }
                        Entry rootEntry = new Entry(rootName, rootInfo.FullName, EntryKind.Folder);
                        rootEntry.Origin = "Root";
                        list.Add(rootEntry);

                        Stack<DirTask> stack = new Stack<DirTask>();
                        stack.Push(new DirTask(rootInfo, 0));
                        while (stack.Count > 0 && !_cancel && !limitReached)
                        {
                            DirTask task = stack.Pop();
                            FileSystemInfo[] children;
                            try
                            {
                                children = task.Dir.GetFileSystemInfos();
                            }
                            catch (Exception)
                            {
                                continue;
                            }

                            for (int i = 0; i < children.Length; i++)
                            {
                                if (_cancel)
                                {
                                    break;
                                }
                                FileSystemInfo info = children[i];
                                try
                                {
                                    FileAttributes attrs = info.Attributes;
                                    if ((attrs & FileAttributes.System) != 0)
                                    {
                                        continue;
                                    }
                                    if ((attrs & FileAttributes.ReparsePoint) != 0)
                                    {
                                        continue;
                                    }
                                    string name = info.Name;
                                    if (string.IsNullOrEmpty(name) || name == "desktop.ini" || name == "Thumbs.db" || name.StartsWith("~$", StringComparison.Ordinal))
                                    {
                                        continue;
                                    }
                                    bool isDir = (attrs & FileAttributes.Directory) != 0;
                                    // Hidden files are searchable; hidden folders are still skipped
                                    // to avoid pulling in large private/cache trees.
                                    if (isDir && (attrs & FileAttributes.Hidden) != 0)
                                    {
                                        continue;
                                    }
                                    if (isDir)
                                    {
                                        if (IsSkippedDirectory(name))
                                        {
                                            continue;
                                        }
                                    }
                                    else
                                    {
                                        string ext = info.Extension;
                                        if (string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase) || string.Equals(ext, ".url", StringComparison.OrdinalIgnoreCase))
                                        {
                                            continue;
                                        }
                                    }
                                    Entry entry = new Entry(name, info.FullName, isDir ? EntryKind.Folder : EntryKind.File);
                                    entry.Origin = "Scan";
                                    list.Add(entry);

                                    if (isDir && task.Depth < MaxDepth)
                                    {
                                        stack.Push(new DirTask((DirectoryInfo)info, task.Depth + 1));
                                    }

                                    if (list.Count >= MaxEntries)
                                    {
                                        limitReached = true;
                                        break;
                                    }
                                    if (list.Count % 400 == 0)
                                    {
                                        ReportProgress(list.Count);
                                    }
                                }
                                catch (Exception)
                                {
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Write("扫描目录失败 " + root + ": " + ex.Message);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("建立索引失败: " + ex.Message);
            }

            if (_cancel || generation != _generation)
            {
                return;
            }

            _files = list.ToArray();
            _lastBuilt = DateTime.Now;
            watch.Stop();
            Log.Write(string.Format("索引完成: {0} 项，用时 {1} ms", _files.Length, watch.ElapsedMilliseconds));

            SaveCache(_files);
            _isBuilding = false;
            RaiseChanged();
        }

        private static bool IsSkippedDirectory(string name)
        {
            for (int i = 0; i < SkipDirectoryNames.Length; i++)
            {
                if (string.Equals(name, SkipDirectoryNames[i], StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private void ReportProgress(int count)
        {
            if (count - _lastProgress < 500)
            {
                return;
            }
            _lastProgress = count;
            try
            {
                _dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate()
                {
                    if (Progress != null)
                    {
                        Progress(count);
                    }
                }));
            }
            catch (Exception)
            {
            }
        }

        private void RaiseChanged()
        {
            try
            {
                _dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate()
                {
                    if (Changed != null)
                    {
                        Changed();
                    }
                }));
            }
            catch (Exception)
            {
            }
        }

        private void SaveCache(Entry[] entries)
        {
            try
            {
                Directory.CreateDirectory(Config.DataDirectory);
                string temp = _cachePath + ".tmp";
                using (StreamWriter writer = new StreamWriter(temp, false, new UTF8Encoding(false)))
                {
                    writer.WriteLine("# QuickFind index v1");
                    for (int i = 0; i < entries.Length; i++)
                    {
                        Entry entry = entries[i];
                        writer.Write(DateTime.Now.Ticks.ToString());
                        writer.Write('\t');
                        writer.Write(entry.Kind == EntryKind.Folder ? "1" : "0");
                        writer.Write('\t');
                        writer.WriteLine(entry.Path);
                    }
                }
                if (File.Exists(_cachePath))
                {
                    try
                    {
                        File.Replace(temp, _cachePath, null);
                    }
                    catch (Exception)
                    {
                        File.Copy(temp, _cachePath, true);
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
                    File.Move(temp, _cachePath);
                }
                Log.Write("索引缓存已保存: " + entries.Length);
            }
            catch (Exception ex)
            {
                Log.Write("保存索引缓存失败: " + ex.Message);
            }
        }

        private struct DirTask
        {
            public DirectoryInfo Dir;
            public int Depth;

            public DirTask(DirectoryInfo dir, int depth)
            {
                this.Dir = dir;
                this.Depth = depth;
            }
        }
    }
}
