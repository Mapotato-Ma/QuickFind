using System;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace QuickFind
{
    public static class Program
    {
        private static Mutex _instanceMutex;

        [STAThread]
        public static int Main(string[] args)
        {
            if (HasArg(args, "--selftest"))
            {
                return SelfTest.Run(args);
            }

            bool startup = HasArg(args, "--startup");
            bool settings = HasArg(args, "--settings");
            string query = GetArgValue(args, "--query");

            bool createdNew;
            bool ownsMutex = false;
            try
            {
                _instanceMutex = new Mutex(true, "Local\\QuickFind.SingleInstance.v1", out createdNew);
                ownsMutex = createdNew;
            }
            catch (Exception)
            {
                createdNew = true;
                ownsMutex = true;
            }

            if (!createdNew)
            {
                // A named mutex can outlive a crashed instance if a handle was inherited.
                // Only treat the app as already running when its window really exists.
                IntPtr existingWindow = IntPtr.Zero;
                for (int i = 0; i < 10; i++)
                {
                    existingWindow = Native.FindWindow(null, "QuickFind");
                    if (existingWindow == IntPtr.Zero)
                    {
                        existingWindow = Native.FindWindow(null, "QuickFind 设置");
                    }
                    if (existingWindow != IntPtr.Zero)
                    {
                        break;
                    }
                    Thread.Sleep(150);
                }

                if (existingWindow != IntPtr.Zero)
                {
                    if (!startup)
                    {
                        int message = settings ? Native.WM_SHOW_SETTINGS : Native.WM_SHOW_LAUNCHER;
                        Native.PostMessage(existingWindow, (uint)message, IntPtr.Zero, IntPtr.Zero);
                        // Fallback for shells that do not deliver the message to a hidden window.
                        Native.Broadcast(message);
                    }
                    return 0;
                }

                Log.Write("检测到残留的单实例互斥体，忽略并继续启动。");
            }

            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            Controller controller = null;
            app.DispatcherUnhandledException += delegate(object sender, DispatcherUnhandledExceptionEventArgs e)
            {
                Log.Write("界面线程异常: " + e.Exception);
                e.Handled = true;
                try
                {
                    MessageBox.Show("QuickFind 遇到错误：" + e.Exception.Message, "QuickFind", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                catch (Exception)
                {
                }
            };

            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                Log.Write("未处理异常: " + e.ExceptionObject);
            };

            app.Startup += delegate
            {
                try
                {
                    Config config = Config.Load();
                    controller = new Controller(config, startup, query, settings);
                    controller.Start();
                }
                catch (Exception ex)
                {
                    Log.Write("启动失败: " + ex);
                    MessageBox.Show("QuickFind 启动失败：" + ex.Message, "QuickFind", MessageBoxButton.OK, MessageBoxImage.Error);
                    app.Shutdown();
                }
            };

            app.Exit += delegate
            {
                if (controller != null)
                {
                    controller.Dispose();
                }
                if (_instanceMutex != null)
                {
                    if (ownsMutex)
                    {
                        try
                        {
                            _instanceMutex.ReleaseMutex();
                        }
                        catch (Exception)
                        {
                        }
                    }
                    _instanceMutex.Dispose();
                    _instanceMutex = null;
                }
            };

            app.Run();
            return 0;
        }

        private static bool HasArg(string[] args, string name)
        {
            if (args == null)
            {
                return false;
            }
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static string GetArgValue(string[] args, string name)
        {
            if (args == null)
            {
                return null;
            }
            string prefix = name + "=";
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (arg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return arg.Substring(prefix.Length);
                }
                if (string.Equals(arg, name, StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    return args[i + 1];
                }
            }
            return null;
        }
    }
}
