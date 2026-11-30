using System;
using System.Drawing;
using WinForms = System.Windows.Forms;

namespace QuickFind
{
    public sealed class TrayController : IDisposable
    {
        private readonly Controller _app;
        private readonly WinForms.NotifyIcon _icon;
        private readonly WinForms.ToolStripMenuItem _autoItem;
        private readonly WinForms.ToolStripMenuItem _openItem;
        private readonly WinForms.ContextMenuStrip _menu;
        private bool _disposed;

        public TrayController(Controller app)
        {
            _app = app;

            _menu = new WinForms.ContextMenuStrip();
            _menu.Font = new Font("Microsoft YaHei UI", 11.0f, FontStyle.Regular, GraphicsUnit.Point);
            _menu.ShowImageMargin = false;

            _openItem = new WinForms.ToolStripMenuItem("打开 QuickFind");
            _openItem.ShortcutKeyDisplayString = Native.HotkeyDisplay(app.Config.Hotkey);
            _openItem.Font = new Font(_menu.Font, FontStyle.Bold);
            _openItem.Click += delegate { app.ShowLauncher(); };
            _menu.Items.Add(_openItem);

            _menu.Items.Add(new WinForms.ToolStripSeparator());

            WinForms.ToolStripMenuItem settings = new WinForms.ToolStripMenuItem("设置…");
            settings.Click += delegate { app.ShowSettings(); };
            _menu.Items.Add(settings);

            WinForms.ToolStripMenuItem rebuild = new WinForms.ToolStripMenuItem("重建索引（含应用）");
            rebuild.Click += delegate { app.RebuildIndex(); };
            _menu.Items.Add(rebuild);

            _autoItem = new WinForms.ToolStripMenuItem("开机自启动");
            _autoItem.Click += delegate { ToggleAutoStart(); };
            _menu.Items.Add(_autoItem);

            _menu.Items.Add(new WinForms.ToolStripSeparator());

            WinForms.ToolStripMenuItem quit = new WinForms.ToolStripMenuItem("退出 QuickFind");
            quit.Click += delegate { app.Exit(); };
            _menu.Items.Add(quit);

            _menu.Opening += delegate
            {
                _autoItem.Checked = AutoStart.IsEnabled();
            };

            _icon = new WinForms.NotifyIcon();
            _icon.Icon = IconCache.LoadTrayIcon();
            _icon.Text = "QuickFind  ·  " + Native.HotkeyDisplay(app.Config.Hotkey);
            _icon.ContextMenuStrip = _menu;
            _icon.Visible = true;
            _icon.DoubleClick += delegate { app.ShowLauncher(); };
        }

        public void UpdateHotkey(string spec)
        {
            _openItem.ShortcutKeyDisplayString = Native.HotkeyDisplay(spec);
            _icon.Text = "QuickFind  ·  " + Native.HotkeyDisplay(spec);
        }

        public void UpdateAutoStart()
        {
            _autoItem.Checked = AutoStart.IsEnabled();
        }

        public void ShowWelcome(string hotkeyDisplay)
        {
            try
            {
                _icon.ShowBalloonTip(4000, "QuickFind 已就绪", "随时按 " + hotkeyDisplay + " 搜索应用和文件。", WinForms.ToolTipIcon.Info);
            }
            catch (Exception)
            {
            }
        }

        public void ShowMessage(string title, string text)
        {
            try
            {
                _icon.ShowBalloonTip(3500, title, text, WinForms.ToolTipIcon.Info);
            }
            catch (Exception)
            {
            }
        }

        private void ToggleAutoStart()
        {
            bool enable = !AutoStart.IsEnabled();
            string error;
            if (!AutoStart.Apply(enable, out error))
            {
                WinForms.MessageBox.Show("无法修改开机自启动：" + error, "QuickFind", WinForms.MessageBoxButtons.OK, WinForms.MessageBoxIcon.Warning);
                _autoItem.Checked = AutoStart.IsEnabled();
                return;
            }
            _app.Config.AutoStart = enable;
            _app.Config.Save();
            _autoItem.Checked = enable;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            try
            {
                _icon.Visible = false;
                _icon.Dispose();
            }
            catch (Exception)
            {
            }
            try
            {
                _menu.Dispose();
            }
            catch (Exception)
            {
            }
        }
    }
}
