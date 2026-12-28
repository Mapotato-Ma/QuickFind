using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace QuickFind
{
    public sealed class SettingsWindow : Window
    {
        private readonly Controller _app;
        private readonly CheckBox _autoStart;
        private readonly List<RadioButton> _hotkeyRadios = new List<RadioButton>();
        private readonly List<string> _roots;
        private readonly StackPanel _rootsPanel;
        private readonly TextBlock _indexStatus;
        private readonly TextBlock _historyStatus;
        private readonly Button _clearHistory;
        private readonly DispatcherTimer _refresh;
        private readonly TranslateTransform _slide;
        private bool _isClosing;
        private bool _isClosed;

        public SettingsWindow(Controller app)
        {
            _app = app;
            _roots = new List<string>();
            for (int i = 0; i < app.Config.Roots.Count; i++)
            {
                _roots.Add(app.Config.Roots[i]);
            }

            Title = "QuickFind 设置";
            Width = T.Px(688);
            Height = T.Px(660);
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            WindowStartupLocation = WindowStartupLocation.Manual;
            ShowInTaskbar = true;
            FontFamily = T.Ui;
            FontSize = T.Font(13);
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            Icon = IconCache.LoadLogo();
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.Auto);

            Grid root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(T.Px(56)) });
            root.RowDefinitions.Add(new RowDefinition());
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(T.Px(64)) });

            Grid shell = new Grid();
            Border shadowLayer = T.WindowCardLayer(24, 14, true);
            Border cardLayer = T.WindowCardLayer(24, 14, false);
            cardLayer.Child = root;
            T.RoundClip(cardLayer, T.Px(13));
            shell.Children.Add(shadowLayer);
            shell.Children.Add(cardLayer);
            _slide = new TranslateTransform(0, 0);
            shell.RenderTransform = _slide;
            Content = shell;
            Opacity = 0;

            root.Children.Add(BuildHeader());

            Border contentBorder = new Border();
            contentBorder.Background = T.Brush(0x14, 0xFF, 0xFF, 0xFF);
            Grid.SetRow(contentBorder, 1);
            root.Children.Add(contentBorder);

            ScrollViewer scroll = new ScrollViewer();
            scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            scroll.Padding = T.Pad(22, 18, 22, 18);
            scroll.Background = Brushes.Transparent;
            Style scrollBarStyle = T.DarkScrollBarStyle();
            if (scrollBarStyle != null)
            {
                scroll.Resources.Add(typeof(ScrollBar), scrollBarStyle);
            }
            contentBorder.Child = scroll;

            StackPanel content = new StackPanel();

            CheckBox autoStart = new CheckBox();
            autoStart.Content = "开机自动启动 QuickFind";
            autoStart.Style = T.DarkCheckBoxStyle();
            autoStart.IsChecked = app.Config.AutoStart;
            _autoStart = autoStart;

            StackPanel startPanel = new StackPanel();
            startPanel.Children.Add(SectionTitle("启动"));
            startPanel.Children.Add(autoStart);
            startPanel.Children.Add(Hint("登录 Windows 后自动在后台运行，按快捷键随时呼出。"));
            content.Children.Add(T.Card(startPanel));

            StackPanel hotkeyPanel = new StackPanel();
            hotkeyPanel.Children.Add(SectionTitle("呼出快捷键"));
            string currentHotkey = app.Config.Hotkey;
            AddHotkeyRadio(hotkeyPanel, "Alt+Space", "Alt + Space（推荐）", currentHotkey);
            AddHotkeyRadio(hotkeyPanel, "Ctrl+Alt+Space", "Ctrl + Alt + Space", currentHotkey);
            AddHotkeyRadio(hotkeyPanel, "Ctrl+Shift+Space", "Ctrl + Shift + Space", currentHotkey);
            hotkeyPanel.Children.Add(Hint("快捷键全局生效。若被其他程序占用，QuickFind 会提示并保留原快捷键。"));
            content.Children.Add(T.Card(hotkeyPanel));

            StackPanel historyPanel = new StackPanel();
            historyPanel.Children.Add(SectionTitle("搜索历史"));
            _historyStatus = T.Label("", 12, T.TextSecondary);
            _historyStatus.Margin = T.Pad(0, 4, 0, 8);
            historyPanel.Children.Add(_historyStatus);
            Button clearHistory = T.CreateDangerButton("清除搜索历史", true);
            clearHistory.HorizontalAlignment = HorizontalAlignment.Left;
            clearHistory.Click += delegate { ClearHistory(); };
            _clearHistory = clearHistory;
            historyPanel.Children.Add(clearHistory);
            historyPanel.Children.Add(Hint("只会清空“最近使用”记录，不会删除应用、文件或搜索范围。"));
            content.Children.Add(T.Card(historyPanel));

            StackPanel rootsPanel = new StackPanel();
            rootsPanel.Children.Add(SectionTitle("文件搜索范围"));
            _rootsPanel = new StackPanel();
            _rootsPanel.Margin = T.Pad(0, 2, 0, 8);
            rootsPanel.Children.Add(_rootsPanel);

            StackPanel rootButtons = new StackPanel();
            rootButtons.Orientation = Orientation.Horizontal;
            Button addRoot = T.CreateButton("添加文件夹", false, true);
            addRoot.Margin = T.Pad(0, 0, 8, 0);
            addRoot.Click += delegate { AddRoot(); };
            rootButtons.Children.Add(addRoot);

            Button defaultRoots = T.CreateButton("恢复默认", false, true);
            defaultRoots.Click += delegate
            {
                _roots.Clear();
                List<string> defaults = Config.GetDefaultRoots();
                for (int i = 0; i < defaults.Count; i++)
                {
                    _roots.Add(defaults[i]);
                }
                RenderRoots();
            };
            rootButtons.Children.Add(defaultRoots);
            rootsPanel.Children.Add(rootButtons);
            rootsPanel.Children.Add(Hint("只索引文件名和路径，不读取文件内容。默认包含桌面、下载、文档、图片、音乐和视频。"));
            content.Children.Add(T.Card(rootsPanel));

            StackPanel indexPanel = new StackPanel();
            indexPanel.Children.Add(SectionTitle("索引"));
            _indexStatus = T.Label("", 12, T.TextSecondary);
            _indexStatus.Margin = T.Pad(0, 4, 0, 8);
            indexPanel.Children.Add(_indexStatus);
            Button rebuild = T.CreateButton("立即重建索引", false, true);
            rebuild.HorizontalAlignment = HorizontalAlignment.Left;
            rebuild.Click += delegate
            {
                _app.Config.Roots = new List<string>(_roots);
                _app.Config.Save();
                _app.RebuildIndex();
                UpdateIndexStatus();
            };
            indexPanel.Children.Add(rebuild);
            indexPanel.Children.Add(Hint("重建在后台进行，不会阻塞搜索。"));
            content.Children.Add(T.Card(indexPanel));

            scroll.Content = content;

            Grid footer = BuildFooter();
            Grid.SetRow(footer, 2);
            root.Children.Add(footer);

            RenderRoots();
            UpdateHistoryStatus(false);
            UpdateIndexStatus();

            _refresh = new DispatcherTimer();
            _refresh.Interval = TimeSpan.FromMilliseconds(800);
            _refresh.Tick += delegate { UpdateIndexStatus(); };
            Loaded += delegate
            {
                _refresh.Start();
                Activate();
                _slide.Y = T.Px(10);
                DoubleAnimation fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150));
                fade.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
                BeginAnimation(OpacityProperty, fade);
                DoubleAnimation slide = new DoubleAnimation(T.Px(10), 0, TimeSpan.FromMilliseconds(180));
                slide.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
                _slide.BeginAnimation(TranslateTransform.YProperty, slide);
            };
            Closed += delegate
            {
                _refresh.Stop();
                _app.SettingsClosed(this);
            };
            Closing += delegate(object sender, CancelEventArgs e)
            {
                if (_app.IsExiting || _isClosed)
                {
                    return;
                }
                e.Cancel = true;
                if (_isClosing)
                {
                    return;
                }
                _isClosing = true;
                double currentOpacity = Opacity;
                DoubleAnimation fade = new DoubleAnimation(currentOpacity, 0, TimeSpan.FromMilliseconds(95));
                fade.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn };
                fade.Completed += delegate
                {
                    _isClosed = true;
                    Close();
                };
                BeginAnimation(OpacityProperty, fade);
                DoubleAnimation slide = new DoubleAnimation(0, T.Px(8), TimeSpan.FromMilliseconds(115));
                slide.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn };
                _slide.BeginAnimation(TranslateTransform.YProperty, slide);
            };
            SourceInitialized += delegate
            {
                IntPtr handle = new WindowInteropHelper(this).Handle;
                Native.ApplyWindowChrome(handle, false);
                PositionOnCursorMonitor(handle);
            };
        }

        public void BringToFront()
        {
            Activate();
            try
            {
                IntPtr handle = new WindowInteropHelper(this).Handle;
                Native.ForceForeground(handle);
            }
            catch (Exception)
            {
            }
        }

        private void PositionOnCursorMonitor(IntPtr handle)
        {
            try
            {
                Native.POINT point;
                Native.GetCursorPos(out point);
                IntPtr monitor = Native.MonitorFromPoint(point, Native.MONITOR_DEFAULTTONEAREST);
                Native.MONITORINFO info = new Native.MONITORINFO();
                info.cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.MONITORINFO));
                if (!Native.GetMonitorInfo(monitor, ref info))
                {
                    return;
                }
                int dpi = Native.GetDpiSafe(handle);
                double scale = dpi / 96.0;
                double width = Width * scale;
                double height = Height * scale;
                double left = (info.rcWork.Left + (info.rcWork.Right - info.rcWork.Left - width) / 2.0) / scale;
                double top = (info.rcWork.Top + (info.rcWork.Bottom - info.rcWork.Top - height) / 2.0) / scale;
                if (top < info.rcWork.Top / scale + 8)
                {
                    top = info.rcWork.Top / scale + 8;
                }
                Left = Math.Round(left);
                Top = Math.Round(top);
            }
            catch (Exception)
            {
            }
        }

        private UIElement BuildHeader()
        {
            Grid header = new Grid();
            header.Height = T.Px(56);

            TextBlock title = T.Label("QuickFind 设置", 16, T.TextPrimary, FontWeights.SemiBold);
            title.VerticalAlignment = VerticalAlignment.Center;
            title.Margin = T.Pad(22, 0, 0, 0);
            title.Cursor = Cursors.SizeAll;
            title.MouseLeftButtonDown += delegate
            {
                try
                {
                    DragMove();
                }
                catch (Exception)
                {
                }
            };
            header.Children.Add(title);

            Border close = new Border();
            close.Width = T.Px(36);
            close.Height = T.Px(36);
            close.CornerRadius = T.Rad(8);
            close.HorizontalAlignment = HorizontalAlignment.Right;
            close.VerticalAlignment = VerticalAlignment.Center;
            close.Margin = T.Pad(0, 0, 16, 0);
            close.Background = Brushes.Transparent;
            close.Cursor = Cursors.Hand;
            close.Child = T.Glyph("\uE711", 12, T.TextSecondary);
            T.WireHover(close, Colors.Transparent, Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
            close.MouseLeftButtonUp += delegate { Close(); };
            header.Children.Add(close);

            Border line = new Border();
            line.Height = 1;
            line.Background = T.Hairline;
            line.VerticalAlignment = VerticalAlignment.Bottom;
            header.Children.Add(line);
            return header;
        }

        private Grid BuildFooter()
        {
            Grid footer = new Grid();
            footer.Background = T.Brush(0x12, 0xFF, 0xFF, 0xFF);

            Border line = new Border();
            line.Height = 1;
            line.Background = T.Hairline;
            line.VerticalAlignment = VerticalAlignment.Top;
            footer.Children.Add(line);

            TextBlock info = T.Label("QuickFind 1.0  ·  设置保存在本机", 10, T.TextMuted);
            info.VerticalAlignment = VerticalAlignment.Center;
            info.HorizontalAlignment = HorizontalAlignment.Left;
            info.Margin = T.Pad(22, 0, 0, 0);
            footer.Children.Add(info);

            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            buttons.VerticalAlignment = VerticalAlignment.Center;
            buttons.Margin = T.Pad(0, 0, 18, 0);

            Button cancel = T.CreateButton("取消", false);
            cancel.Margin = T.Pad(0, 0, 10, 0);
            cancel.Click += delegate { Close(); };
            buttons.Children.Add(cancel);

            Button save = T.CreateButton("保存", true);
            save.Click += delegate { Save(); };
            buttons.Children.Add(save);

            footer.Children.Add(buttons);
            return footer;
        }

        private TextBlock SectionTitle(string text)
        {
            TextBlock block = T.Label(text, 11, T.Accent, FontWeights.SemiBold);
            block.Margin = new Thickness(0, 0, 0, T.Px(10));
            return block;
        }

        private TextBlock Hint(string text)
        {
            TextBlock block = T.Label(text, 10.5, T.TextMuted);
            block.Margin = new Thickness(0, T.Px(9), 0, 0);
            block.TextWrapping = TextWrapping.Wrap;
            return block;
        }

        private void AddHotkeyRadio(StackPanel panel, string spec, string label, string current)
        {
            RadioButton radio = new RadioButton();
            radio.Content = label;
            radio.GroupName = "QuickFindHotkey";
            radio.Style = T.DarkRadioStyle();
            radio.Tag = spec;
            radio.IsChecked = string.Equals(spec, current, StringComparison.OrdinalIgnoreCase);
            panel.Children.Add(radio);
            _hotkeyRadios.Add(radio);
        }

        private void RenderRoots()
        {
            _rootsPanel.Children.Clear();
            if (_roots.Count == 0)
            {
                TextBlock empty = T.Label("尚未添加搜索目录", 11, T.TextMuted);
                empty.Margin = T.Pad(0, 2, 0, 4);
                _rootsPanel.Children.Add(empty);
                return;
            }

            for (int i = 0; i < _roots.Count; i++)
            {
                string path = _roots[i];
                Border row = new Border();
                row.Background = T.FieldBg;
                row.CornerRadius = T.Rad(7);
                row.BorderBrush = T.Hairline;
                row.BorderThickness = new Thickness(1);
                row.Margin = new Thickness(0, 0, 0, T.Px(4));
                row.Padding = T.Pad(10, 6, 6, 6);

                Grid grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                TextBlock icon = T.Glyph("\uE8B7", 13, T.TextMuted);
                icon.Margin = T.Pad(0, 0, 8, 0);
                grid.Children.Add(icon);

                TextBlock label = T.Label(path, 11, T.TextSecondary);
                label.Margin = T.Pad(0, 0, 8, 0);
                label.ToolTip = path;
                Grid.SetColumn(label, 1);
                grid.Children.Add(label);

                int removeIndex = i;
                Border remove = new Border();
                remove.Padding = T.Pad(8, 3, 8, 3);
                remove.CornerRadius = T.Rad(5);
                remove.Cursor = Cursors.Hand;
                remove.Child = T.Label("移除", 10.5, T.TextMuted);
                T.WireHover(remove, Colors.Transparent, Color.FromArgb(0x1C, 0xFF, 0xFF, 0xFF));
                remove.MouseLeftButtonUp += delegate
                {
                    if (removeIndex < _roots.Count)
                    {
                        _roots.RemoveAt(removeIndex);
                        RenderRoots();
                    }
                };
                Grid.SetColumn(remove, 2);
                grid.Children.Add(remove);

                row.Child = grid;
                _rootsPanel.Children.Add(row);
            }
        }

        private void AddRoot()
        {
            try
            {
                WinForms.FolderBrowserDialog dialog = new WinForms.FolderBrowserDialog();
                dialog.Description = "选择要加入 QuickFind 文件搜索的文件夹";
                dialog.ShowNewFolderButton = true;
                if (dialog.ShowDialog() != WinForms.DialogResult.OK)
                {
                    return;
                }
                string path = dialog.SelectedPath;
                if (string.IsNullOrEmpty(path))
                {
                    return;
                }
                path = System.IO.Path.GetFullPath(path).TrimEnd('\\');
                for (int i = 0; i < _roots.Count; i++)
                {
                    if (string.Equals(_roots[i], path, StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }
                }
                _roots.Add(path);
                RenderRoots();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法添加文件夹：" + ex.Message, "QuickFind", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void UpdateIndexStatus()
        {
            if (_indexStatus == null)
            {
                return;
            }
            if (_app.Index.IsBuilding)
            {
                _indexStatus.Text = string.Format(CultureInfo.CurrentCulture, "正在建立索引… 已扫描 {0:N0} 项", _app.Index.Count);
            }
            else if (_app.Index.Count > 0)
            {
                _indexStatus.Text = string.Format(CultureInfo.CurrentCulture, "已索引 {0:N0} 项，最近完成于 {1:yyyy-MM-dd HH:mm}", _app.Index.Count, _app.Index.LastBuilt);
            }
            else
            {
                _indexStatus.Text = "索引为空，请添加搜索目录或点击重建。";
            }
        }

        private void UpdateHistoryStatus(bool justCleared)
        {
            int count = _app.RecentCount;
            if (count > 0)
            {
                _historyStatus.Text = string.Format(CultureInfo.CurrentCulture, "最近使用记录：{0} 条", count);
                _historyStatus.Foreground = T.TextSecondary;
            }
            else if (justCleared)
            {
                _historyStatus.Text = "搜索历史已清除";
                _historyStatus.Foreground = T.Accent;
            }
            else
            {
                _historyStatus.Text = "暂无搜索历史";
                _historyStatus.Foreground = T.TextSecondary;
            }
            _clearHistory.IsEnabled = count > 0;
            _clearHistory.Opacity = count > 0 ? 1.0 : 0.42;
            _clearHistory.Cursor = count > 0 ? Cursors.Hand : Cursors.Arrow;
        }

        private void ClearHistory()
        {
            if (_app.RecentCount == 0)
            {
                return;
            }
            MessageBoxResult answer = MessageBox.Show(
                this,
                "确定要清除全部搜索历史吗？" + Environment.NewLine + Environment.NewLine + "只会清空“最近使用”记录，不会删除应用、文件或搜索范围。",
                "清除搜索历史",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question,
                MessageBoxResult.No);
            if (answer != MessageBoxResult.Yes)
            {
                return;
            }

            string error;
            if (!_app.ClearSearchHistory(out error))
            {
                UpdateHistoryStatus(false);
                MessageBox.Show(
                    this,
                    "清除搜索历史失败：" + (string.IsNullOrEmpty(error) ? "无法保存配置。" : error),
                    "QuickFind",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }
            UpdateHistoryStatus(true);
        }

        private void Save()
        {
            string hotkey = "Alt+Space";
            for (int i = 0; i < _hotkeyRadios.Count; i++)
            {
                if (_hotkeyRadios[i].IsChecked == true)
                {
                    hotkey = (string)_hotkeyRadios[i].Tag;
                    break;
                }
            }

            string error;
            bool ok = _app.ApplySettings(hotkey, new List<string>(_roots), _autoStart.IsChecked == true, out error);
            if (!ok)
            {
                MessageBox.Show(this, error, "无法保存设置", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            Close();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }
    }
}
