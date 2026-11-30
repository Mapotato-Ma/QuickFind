using System;
using System.Diagnostics;
using Microsoft.Win32;

namespace QuickFind
{
    public static class AutoStart
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "QuickFind";

        public static string ExecutablePath
        {
            get
            {
                try
                {
                    return Process.GetCurrentProcess().MainModule.FileName;
                }
                catch (Exception)
                {
                    return System.Reflection.Assembly.GetEntryAssembly().Location;
                }
            }
        }

        public static string BuildCommand()
        {
            return "\"" + ExecutablePath + "\" --startup";
        }

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null)
                    {
                        return false;
                    }
                    object value = key.GetValue(ValueName);
                    return value != null;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static bool Apply(bool enabled, out string error)
        {
            error = null;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKeyPath))
                {
                    if (key == null)
                    {
                        error = "无法打开当前用户启动项注册表键。";
                        return false;
                    }
                    if (enabled)
                    {
                        key.SetValue(ValueName, BuildCommand(), RegistryValueKind.String);
                    }
                    else
                    {
                        if (key.GetValue(ValueName) != null)
                        {
                            key.DeleteValue(ValueName, false);
                        }
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Log.Write("设置开机自启动失败: " + ex.Message);
                return false;
            }
        }

        public static bool PointsToCurrentExecutable()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null)
                    {
                        return false;
                    }
                    string value = key.GetValue(ValueName) as string;
                    if (string.IsNullOrEmpty(value))
                    {
                        return false;
                    }
                    return value.IndexOf(ExecutablePath, StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
