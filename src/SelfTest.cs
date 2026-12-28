using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Threading;

namespace QuickFind
{
    public static class SelfTest
    {
        private static int _failures;
        private static StringBuilder _report;
        private static string _workRoot;

        public static int Run(string[] args)
        {
            _failures = 0;
            _report = new StringBuilder();
            string output = args != null && args.Length > 1 ? args[1] : Path.Combine(Environment.CurrentDirectory, "selftest.log");
            string outputDir = Path.GetDirectoryName(Path.GetFullPath(output));
            if (string.IsNullOrEmpty(outputDir))
            {
                outputDir = Environment.CurrentDirectory;
            }
            _workRoot = Path.Combine(outputDir, "selftest-work");

            try
            {
                WriteLine("QuickFind self test");
                WriteLine("===================");
                TestScoring();
                TestCalculator();
                TestFileIndex();
                TestAppCatalog();
                TestRecentHistory();
            }
            catch (Exception ex)
            {
                _failures++;
                WriteLine("FATAL: " + ex);
            }

            WriteLine("");
            WriteLine(_failures == 0 ? "RESULT: PASS" : "RESULT: FAIL (" + _failures + ")");

            try
            {
                string dir = Path.GetDirectoryName(output);
                if (!string.IsNullOrEmpty(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                File.WriteAllText(output, _report.ToString(), new UTF8Encoding(false));
            }
            catch (Exception)
            {
            }

            try
            {
                Native.AttachConsole(-1);
                Console.WriteLine(_report.ToString());
                Native.FreeConsole();
            }
            catch (Exception)
            {
            }

            return _failures == 0 ? 0 : 1;
        }

        private static void TestScoring()
        {
            WriteLine("");
            WriteLine("[Search ranking]");
            SearchEngine engine = new SearchEngine();

            List<Entry> apps = new List<Entry>();
            Entry code = new Entry("Visual Studio Code", @"C:\Program Files\Microsoft VS Code\Code.exe", EntryKind.Application);
            code.Target = code.Path;
            apps.Add(code);
            Entry calc = new Entry("Calculator", @"C:\Windows\System32\calc.exe", EntryKind.Application);
            calc.Target = calc.Path;
            apps.Add(calc);
            engine.SetApps(apps);

            List<Entry> files = new List<Entry>();
            files.Add(new Entry("code-notes.txt", @"C:\Users\demo\Documents\code-notes.txt", EntryKind.File));
            files.Add(new Entry("Invoice 2026.pdf", @"C:\Users\demo\Downloads\Invoice 2026.pdf", EntryKind.File));
            files.Add(new Entry("Project Alpha.docx", @"C:\Users\demo\Documents\Project Alpha.docx", EntryKind.File));
            files.Add(new Entry("Summer.jpg", @"C:\Users\demo\Pictures\Summer.jpg", EntryKind.File));
            files.Add(new Entry("Project Alpha", @"C:\Users\demo\Documents\Project Alpha", EntryKind.Folder));
            engine.SetFiles(files.ToArray());

            AssertFirst("code", engine, EntryKind.Application, "Visual Studio Code");
            AssertFirst("calc", engine, EntryKind.Application, "Calculator");
            AssertFirst("invoice", engine, EntryKind.File, "Invoice 2026.pdf");
            AssertContains("2026 invoice", engine, "Invoice 2026.pdf");
            AssertContains("proj alp", engine, "Project Alpha.docx");
            AssertContains("summer", engine, "Summer.jpg");

            List<Entry> none = engine.Query("zzzzzz", 8);
            Check("no result for zzzzzz", none.Count == 0);

            List<Entry> commands = engine.Query(">", 8);
            Check("command mode lists commands", commands.Count >= 5);
            List<Entry> setting = engine.Query(">设置", 8);
            Check("command mode finds settings", setting.Count > 0 && setting[0].CommandId == "settings");

            SearchEngine engine2 = new SearchEngine();
            List<Entry> uwpApps = new List<Entry>();
            Entry calculator = new Entry("计算器", "shell:AppsFolder\\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", EntryKind.Application);
            calculator.IsUwp = true;
            calculator.Keywords = "WindowsCalculator Microsoft.WindowsCalculator calc";
            uwpApps.Add(calculator);
            engine2.SetApps(uwpApps);
            engine2.SetFiles(new Entry[] { new Entry("calculator.png", @"C:\Users\demo\Pictures\calculator.png", EntryKind.File) });
            AssertFirst("calc", engine2, EntryKind.Application, "计算器");

            Check("desktop app supports admin", code.CanRunAsAdmin);
            Check("uwp app does not support admin", !calculator.CanRunAsAdmin);
            Check("exe file supports admin", new Entry("tool.exe", @"C:\Users\demo\Downloads\tool.exe", EntryKind.File).CanRunAsAdmin);
            Check("document does not support admin", !new Entry("doc.pdf", @"C:\Users\demo\Downloads\doc.pdf", EntryKind.File).CanRunAsAdmin);
        }

        private static void TestCalculator()
        {
            WriteLine("");
            WriteLine("[Calculator]");
            AssertCalc("2+2", 4);
            AssertCalc("2 + 3 * 4", 14);
            AssertCalc("(1+2)*3", 9);
            AssertCalc("2^10", 1024);
            AssertCalc("-2^2", -4);
            AssertCalc("2^-2", 0.25);
            AssertCalc("sqrt(16)", 4);
            AssertCalc("cbrt(-27)", -3);
            AssertCalc("sin(30)", 0.5);
            AssertCalc("cos(60)", 0.5);
            AssertCalc("log(1000)", 3);
            AssertCalc("ln(e)", 1);
            AssertCalc("abs(-7)", 7);
            AssertCalc("round(2.5)", 3);
            AssertCalc("min(3, 5)", 3);
            AssertCalc("max(3, 5, 9)", 9);
            AssertCalc("50%", 0.5);
            AssertCalc("200*10%", 20);
            AssertCalc("10%3", 1);
            AssertCalc("10 mod 3", 1);
            AssertCalc("2(3+4)", 14);
            AssertCalc("2pi", Math.PI * 2);
            AssertCalc("1,234+1", 1235);
            AssertCalc("2×3", 6);
            AssertCalc("10÷4", 2.5);
            AssertCalc("（1+2）×3", 9);
            AssertCalc("1+1=", 2);
            AssertCalc("0.1+0.2", 0.3);

            AssertCalcInvalid("2026");
            AssertCalcInvalid("2+");
            AssertCalcInvalid("1/0");
            AssertCalcInvalid("sqrt(-1)");
            AssertCalcInvalid("hello");
            AssertCalcInvalid(@"C:\Windows");
            AssertCalcInvalid("1.5.2");
            AssertCalcInvalid("");

            string third = Calculator.Format(1.0 / 3.0);
            double parsedThird;
            bool thirdOk = double.TryParse(third, NumberStyles.Any, CultureInfo.CurrentCulture, out parsedThird)
                && Math.Abs(parsedThird - 1.0 / 3.0) < 1e-9;
            Check("format trims float noise (" + third + ")", thirdOk);
            string big = Calculator.Format(1234567);
            Check("format groups thousands (" + big + ")",
                big.IndexOf(CultureInfo.CurrentCulture.NumberFormat.NumberGroupSeparator, StringComparison.Ordinal) >= 0);
        }

        private static void AssertCalc(string expression, double expected)
        {
            double value;
            bool ok = Calculator.TryEvaluate(expression, out value);
            Check("calc " + expression + " = " + expected.ToString(CultureInfo.InvariantCulture),
                ok && Math.Abs(value - expected) < 1e-9);
            if (ok && Math.Abs(value - expected) >= 1e-9)
            {
                WriteLine("    got " + value.ToString("R", CultureInfo.InvariantCulture));
            }
        }

        private static void AssertCalcInvalid(string expression)
        {
            double value;
            Check("calc rejects '" + expression + "'", !Calculator.TryEvaluate(expression, out value));
        }

        private static void TestFileIndex()
        {
            WriteLine("");
            WriteLine("[File index]");
            string root = _workRoot;
            string cache = Path.Combine(root, "cache.tsv");
            try
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
                Directory.CreateDirectory(Path.Combine(root, "photos"));
                Directory.CreateDirectory(Path.Combine(root, "projects", "Project Alpha"));
                File.WriteAllText(Path.Combine(root, "Alpha Report.docx"), "x");
                File.WriteAllText(Path.Combine(root, "photos", "Summer.jpg"), "x");
                File.WriteAllText(Path.Combine(root, "projects", "Project Alpha", "notes.txt"), "x");
                string hiddenFile = Path.Combine(root, "Hidden Secret.txt");
                File.WriteAllText(hiddenFile, "x");
                File.SetAttributes(hiddenFile, FileAttributes.Hidden);

                FileIndex index = new FileIndex(Dispatcher.CurrentDispatcher, cache);
                index.StartRebuild(new List<string> { root });
                int waited = 0;
                while (index.IsBuilding && waited < 8000)
                {
                    Thread.Sleep(50);
                    waited += 50;
                }
                Check("index finishes", !index.IsBuilding);
                Check("index has entries", index.Count >= 7);
                Check("cache file created", File.Exists(cache));

                SearchEngine engine = new SearchEngine();
                engine.SetFiles(index.Files);
                AssertContains("report", engine, "Alpha Report.docx");
                AssertContains("summer", engine, "Summer.jpg");
                AssertContains("project", engine, "Project Alpha");
                AssertContains("secret", engine, "Hidden Secret.txt");

                FileIndex reloaded = new FileIndex(Dispatcher.CurrentDispatcher, cache);
                reloaded.LoadCache();
                Check("cache reload works", reloaded.Count == index.Count);
                index.Stop();
            }
            finally
            {
                try
                {
                    if (Directory.Exists(root))
                    {
                        Directory.Delete(root, true);
                    }
                }
                catch (Exception)
                {
                }
            }
        }

        private static void TestAppCatalog()
        {
            WriteLine("");
            WriteLine("[App catalog]");
            List<Entry> apps = AppCatalog.Build();
            Check("apps counted", apps.Count > 0);
            WriteLine("apps: " + apps.Count);
            for (int i = 0; i < Math.Min(5, apps.Count); i++)
            {
                WriteLine("  " + apps[i].Name + "  ->  " + apps[i].Path);
            }
        }

        private static void TestRecentHistory()
        {
            WriteLine("");
            WriteLine("[Search history]");
            string root = Path.Combine(_workRoot, "recent");
            string previousDir = Environment.GetEnvironmentVariable("QUICKFIND_DATA_DIR");
            try
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
                Directory.CreateDirectory(root);
                Environment.SetEnvironmentVariable("QUICKFIND_DATA_DIR", root);

                Config config = new Config();
                config.AddRecent(@"C:\demo\one.txt", "one.txt", EntryKind.File, 8);
                config.AddRecent(@"C:\demo\two", "two", EntryKind.Folder, 8);
                config.AddRecent(@"C:\demo\one.txt", "one.txt", EntryKind.File, 8);
                Check("recent list deduplicates and keeps newest first", config.Recent.Count == 2 && config.Recent[0].Name == "one.txt");
                string error;
                Check("recent history saves", config.TrySave(out error));

                Config loaded = Config.Load();
                Check("recent history survives reload", loaded.Recent.Count == 2 && loaded.Recent[0].Name == "one.txt");
                int removed = loaded.ClearRecent();
                Check("clear removes every recent entry", removed == 2 && loaded.Recent.Count == 0);
                Check("cleared history saves", loaded.TrySave(out error));

                Config cleared = Config.Load();
                Check("cleared history stays empty after reload", cleared.Recent.Count == 0);
                cleared.AddRecent(@"C:\demo\three.txt", "three.txt", EntryKind.File, 8);
                Check("new launches are recorded after clearing", cleared.Recent.Count == 1 && cleared.Recent[0].Name == "three.txt");
            }
            catch (Exception ex)
            {
                Check("search history test exception: " + ex.Message, false);
            }
            finally
            {
                Environment.SetEnvironmentVariable("QUICKFIND_DATA_DIR", previousDir);
                try
                {
                    if (Directory.Exists(root))
                    {
                        Directory.Delete(root, true);
                    }
                }
                catch (Exception)
                {
                }
            }
        }

        private static void AssertFirst(string query, SearchEngine engine, EntryKind kind, string name)
        {
            List<Entry> results = engine.Query(query, 8);
            Check("query " + query + " has results", results.Count > 0);
            if (results.Count == 0)
            {
                return;
            }
            Check(string.Format("query {0} first is {1} ({2}), got {3} ({4})", query, name, kind, results[0].Name, results[0].Kind),
                results[0].Kind == kind && string.Equals(results[0].Name, name, StringComparison.OrdinalIgnoreCase));
        }

        private static void AssertContains(string query, SearchEngine engine, string name)
        {
            List<Entry> results = engine.Query(query, 8);
            bool found = false;
            for (int i = 0; i < results.Count; i++)
            {
                if (string.Equals(results[i].Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    found = true;
                    break;
                }
            }
            Check("query " + query + " contains " + name, found);
            if (!found)
            {
                for (int i = 0; i < results.Count; i++)
                {
                    WriteLine("  result: " + results[i].Name);
                }
            }
        }

        private static void Check(string name, bool condition)
        {
            if (condition)
            {
                WriteLine("  PASS  " + name);
            }
            else
            {
                _failures++;
                WriteLine("  FAIL  " + name);
            }
        }

        private static void WriteLine(string text)
        {
            _report.AppendLine(text);
        }
    }
}
