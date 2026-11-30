using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;

namespace QuickFind
{
    public sealed class MainWindow : Window
    {
        public const int HotkeyId = 0x5151;
        private const string DefaultHints = "↑↓ 选择   Enter 打开   Ctrl+Enter 位置   Ctrl+Shift+Enter 管理员   Esc 关闭";

        private readonly Controller _app;
        private readonly TextBox _input;
        private readonly TextBlock _placeholder;
        private readonly StackPanel _list;
        private readonly Grid _listHost;
        private readonly Border _emptyOverlay;
        private readonly TextBlock _emptyTitle;
        private readonly TextBlock _emptySubtitle;
        private readonly StackPanel _emptyTips;
        private readonly TextBlock _statusRight;
        private readonly TextBlock _hotkeyChip;
        private TextBlock _hints;
        private readonly DispatcherTimer _debounce;
        private readonly List<Row> _rows = new List<Row>();
        private readonly TranslateTransform _slide;
        private HwndSource _source;
        private IntPtr _handle;
        private bool _allowAutoHide;
        private bool _appsLoaded;
        private bool _wasActive;
        public bool AutoHideEnabled = true;
        private int _selected = -1;
        private DateTime _suppressHideUntil;
        private bool _focusPending;
        private bool _isHiding;
        private bool _animateRowsOnNextRender;
        private bool _contextMenuOpen;

        public MainWindow(Controller app)
        {
            _app = app;
            Title = "QuickFind";
            Width = T.Px(836);
            Height = T.Px(628);
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            FontFamily = T.Ui;
            FontSize = T.Font(14);
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            Icon = IconCache.LoadLogo();
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.Auto);

            _debounce = new DispatcherTimer();
            _debounce.Interval = TimeSpan.FromMilliseconds(45);
            _debounce.Tick += delegate
            {
                _debounce.Stop();
                RunSearch();
            };

            Grid root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition());
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid shell = new Grid();
            Border shadowLayer = T.WindowCardLayer(28, 14, true);
            Border cardLayer = T.WindowCardLayer(28, 14, false);
            cardLayer.Child = root;
            T.RoundClip(cardLayer, T.Px(13));
            shell.Children.Add(shadowLayer);
            shell.Children.Add(cardLayer);
            Content = shell;

            Border searchCard = BuildSearchCard(out _input, out _placeholder, out _hotkeyChip);
            searchCard.Margin = T.Pad(18, 16, 18, 8);
            Grid.SetRow(searchCard, 0);
            root.Children.Add(searchCard);

            _listHost = new Grid();
            _listHost.Height = T.Px(448);
            _listHost.VerticalAlignment = VerticalAlignment.Top;
            _listHost.Margin = T.Pad(10, 0, 10, 0);
            Grid.SetRow(_listHost, 1);

            _list = new StackPanel();
            _listHost.Children.Add(_list);

            _emptyOverlay = BuildEmptyOverlay(out _emptyTitle, out _emptySubtitle, out _emptyTips);
            _emptyOverlay.Visibility = Visibility.Collapsed;
            _listHost.Children.Add(_emptyOverlay);
            root.Children.Add(_listHost);

            Grid footer = BuildFooter(out _statusRight);
            Grid.SetRow(footer, 2);
            root.Children.Add(footer);

            _slide = new TranslateTransform(0, 0);
            shell.RenderTransform = _slide;

            Loaded += delegate
            {
                _allowAutoHide = true;
            };

            Activated += delegate
            {
                _wasActive = true;
            };

            Deactivated += delegate
            {
                if (!AutoHideEnabled || !_wasActive || _contextMenuOpen)
                {
                    return;
                }
                if (DateTime.UtcNow < _suppressHideUntil)
                {
                    return;
                }
                if (_allowAutoHide && IsVisible && !_app.IsSettingsOpen)
                {
                    HideLauncher(false);
                }
            };

            PreviewKeyDown += OnPreviewKeyDown;

            Closing += delegate(object sender, CancelEventArgs e)
            {
                if (!_app.IsExiting)
                {
                    e.Cancel = true;
                    HideLauncher(false);
                }
            };

            SourceInitialized += delegate
            {
                if (_handle == IntPtr.Zero)
                {
                    _handle = new WindowInteropHelper(this).Handle;
                }
                Native.ApplyWindowChrome(_handle, false);
            };

            UpdateHotkeyLabel(_app.Config.Hotkey);
            UpdateIndexStatus();
        }

        public IntPtr Handle
        {
            get { return _handle; }
        }

        public void Initialize()
        {
            WindowInteropHelper helper = new WindowInteropHelper(this);
            _handle = helper.EnsureHandle();
            _source = HwndSource.FromHwnd(_handle);
            if (_source != null)
            {
                _source.AddHook(WndProc);
            }
            Native.ApplyWindowChrome(_handle, false);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Native.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
            {
                Log.Write("收到 Alt+Space 全局快捷键");
                _app.ToggleLauncher();
                handled = true;
            }
            else if (msg == Native.WM_SHOW_LAUNCHER)
            {
                Log.Write("收到第二实例唤醒消息");
                _app.ShowLauncher();
                handled = true;
            }
            else if (msg == Native.WM_SHOW_SETTINGS)
            {
                Log.Write("收到第二实例设置消息");
                _app.ShowSettings();
                handled = true;
            }
            return IntPtr.Zero;
        }

        private Border BuildSearchCard(out TextBox input, out TextBlock placeholder, out TextBlock hotkeyChip)
        {
            Border card = new Border();
            card.Height = T.Px(56);
            card.CornerRadius = T.Rad(12);
            card.Background = T.SearchBg;
            card.BorderBrush = T.Hairline;
            card.BorderThickness = new Thickness(1);

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            card.Child = grid;

            TextBlock icon = T.Glyph("\uE721", 20, T.TextSecondary);
            icon.Margin = T.Pad(17, 0, 0, 0);
            icon.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);

            Grid inputHost = new Grid();
            inputHost.Margin = T.Pad(12, 0, 8, 0);
            Grid.SetColumn(inputHost, 1);
            grid.Children.Add(inputHost);

            TextBox textBox = new TextBox();
            textBox.Background = Brushes.Transparent;
            textBox.BorderThickness = new Thickness(0);
            textBox.Foreground = T.TextPrimary;
            textBox.CaretBrush = T.Accent;
            textBox.SelectionBrush = T.AccentSoft;
            textBox.FontFamily = T.Ui;
            textBox.FontSize = T.Font(21);
            textBox.Padding = new Thickness(0);
            textBox.VerticalContentAlignment = VerticalAlignment.Center;
            textBox.VerticalAlignment = VerticalAlignment.Center;
            textBox.Height = T.Px(38);
            textBox.FocusVisualStyle = null;
            textBox.TextChanged += delegate
            {
                _placeholder.Visibility = string.IsNullOrEmpty(_input.Text) ? Visibility.Visible : Visibility.Collapsed;
                _debounce.Stop();
                _debounce.Start();
            };
            inputHost.Children.Add(textBox);

            TextBlock hint = T.Label("搜索应用、文件或算式，输入 > 使用命令", 19, T.TextMuted);
            hint.VerticalAlignment = VerticalAlignment.Center;
            hint.Margin = T.Pad(2, 0, 0, 0);
            hint.IsHitTestVisible = false;
            inputHost.Children.Add(hint);

            Border chipBorder = new Border();
            chipBorder.Background = T.Brush(0x12, 0xFF, 0xFF, 0xFF);
            chipBorder.BorderBrush = T.Hairline;
            chipBorder.BorderThickness = new Thickness(1);
            chipBorder.CornerRadius = T.Rad(7);
            chipBorder.Padding = T.Pad(9, 3, 9, 3);
            chipBorder.VerticalAlignment = VerticalAlignment.Center;
            chipBorder.Margin = T.Pad(0, 0, 8, 0);
            TextBlock chipText = T.Label("Alt + Space", 10.5, T.TextSecondary);
            chipBorder.Child = chipText;
            Grid.SetColumn(chipBorder, 2);
            grid.Children.Add(chipBorder);

            Border gear = new Border();
            gear.Width = T.Px(34);
            gear.Height = T.Px(34);
            gear.CornerRadius = T.Rad(8);
            gear.Background = Brushes.Transparent;
            gear.VerticalAlignment = VerticalAlignment.Center;
            gear.Margin = T.Pad(0, 0, 10, 0);
            gear.Cursor = Cursors.Hand;
            gear.Child = T.Glyph("\uE713", 15, T.TextSecondary);
            T.WireHover(gear, Colors.Transparent, Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
            gear.MouseLeftButtonUp += delegate
            {
                HideLauncher(true);
                _app.ShowSettings();
            };
            Grid.SetColumn(gear, 3);
            grid.Children.Add(gear);

            input = textBox;
            placeholder = hint;
            hotkeyChip = chipText;
            return card;
        }

        private Border BuildEmptyOverlay(out TextBlock title, out TextBlock subtitle, out StackPanel tips)
        {
            Border overlay = new Border();
            overlay.Background = Brushes.Transparent;
            overlay.IsHitTestVisible = false;

            StackPanel stack = new StackPanel();
            stack.HorizontalAlignment = HorizontalAlignment.Center;
            stack.VerticalAlignment = VerticalAlignment.Center;
            overlay.Child = stack;

            ImageSource logo = IconCache.LoadLogo();
            if (logo != null)
            {
                Image image = new Image();
                image.Source = logo;
                image.Width = T.Px(64);
                image.Height = T.Px(64);
                image.Stretch = Stretch.Uniform;
                image.HorizontalAlignment = HorizontalAlignment.Center;
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                stack.Children.Add(image);
            }
            else
            {
                TextBlock glyph = T.Glyph("\uE721", 42, T.Accent);
                glyph.HorizontalAlignment = HorizontalAlignment.Center;
                stack.Children.Add(glyph);
            }

            TextBlock titleBlock = T.Label("QuickFind", 21, T.TextPrimary, FontWeights.SemiBold);
            titleBlock.HorizontalAlignment = HorizontalAlignment.Center;
            titleBlock.Margin = T.Pad(0, 14, 0, 0);
            stack.Children.Add(titleBlock);

            TextBlock subtitleBlock = T.Label("输入关键词搜索应用和文件，也可以直接输入算式", 12.5, T.TextSecondary);
            subtitleBlock.HorizontalAlignment = HorizontalAlignment.Center;
            subtitleBlock.Margin = T.Pad(0, 6, 0, 0);
            stack.Children.Add(subtitleBlock);

            StackPanel tipPanel = new StackPanel();
            tipPanel.Orientation = Orientation.Horizontal;
            tipPanel.HorizontalAlignment = HorizontalAlignment.Center;
            tipPanel.Margin = T.Pad(0, 18, 0, 0);
            tipPanel.Children.Add(T.Pill("Enter 打开"));
            Border gap1 = new Border();
            gap1.Width = T.Px(8);
            tipPanel.Children.Add(gap1);
            tipPanel.Children.Add(T.Pill("Ctrl+Enter 位置"));
            Border gap2 = new Border();
            gap2.Width = T.Px(8);
            tipPanel.Children.Add(gap2);
            tipPanel.Children.Add(T.Pill("> 命令"));
            Border gap3 = new Border();
            gap3.Width = T.Px(8);
            tipPanel.Children.Add(gap3);
            tipPanel.Children.Add(T.Pill("2+2 计算"));
            stack.Children.Add(tipPanel);

            title = titleBlock;
            subtitle = subtitleBlock;
            tips = tipPanel;
            return overlay;
        }

        private Grid BuildFooter(out TextBlock statusRight)
        {
            Grid footer = new Grid();
            footer.Height = T.Px(34);
            footer.Margin = T.Pad(20, 0, 20, 6);

            TextBlock hints = T.Label(DefaultHints, 11, T.TextMuted);
            hints.VerticalAlignment = VerticalAlignment.Center;
            hints.HorizontalAlignment = HorizontalAlignment.Left;
            footer.Children.Add(hints);
            _hints = hints;

            TextBlock status = T.Label("", 11, T.TextMuted);
            status.VerticalAlignment = VerticalAlignment.Center;
            status.HorizontalAlignment = HorizontalAlignment.Right;
            footer.Children.Add(status);

            statusRight = status;
            return footer;
        }

        public void ShowLauncher()
        {
            if (IsVisible)
            {
                if (_isHiding)
                {
                    _isHiding = false;
                    BeginAnimation(OpacityProperty, null);
                    _slide.BeginAnimation(TranslateTransform.YProperty, null);
                    Opacity = 1;
                    _slide.Y = 0;
                }
                Activate();
                Native.ForceForeground(_handle);
                _input.Focus();
                Keyboard.Focus(_input);
                _input.SelectAll();
                return;
            }

            PositionWindow();
            BeginAnimation(OpacityProperty, null);
            _slide.BeginAnimation(TranslateTransform.YProperty, null);
            Opacity = 0;
            _slide.Y = T.Px(8);
            _suppressHideUntil = DateTime.UtcNow.AddMilliseconds(400);
            _wasActive = false;
            Show();
            Activate();
            Native.ForceForeground(_handle);
            _input.Focus();
            Keyboard.Focus(_input);
            _input.SelectAll();
            if (!_focusPending)
            {
                _focusPending = true;
                Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate()
                {
                    _focusPending = false;
                    Activate();
                    Native.ForceForeground(_handle);
                    _input.Focus();
                    Keyboard.Focus(_input);
                }));
            }

            DoubleAnimation fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(130));
            fade.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            BeginAnimation(OpacityProperty, fade);
            DoubleAnimation slide = new DoubleAnimation(T.Px(8), 0, TimeSpan.FromMilliseconds(180));
            slide.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
            _slide.BeginAnimation(TranslateTransform.YProperty, slide);

            _animateRowsOnNextRender = true;
            if (string.IsNullOrEmpty(_input.Text))
            {
                ShowDefaultContent();
            }
            else
            {
                RunSearch();
            }
            UpdateIndexStatus();
        }

        public void HideLauncher(bool clearQuery)
        {
            if (!IsVisible)
            {
                if (clearQuery)
                {
                    ClearQueryText();
                }
                return;
            }
            if (_isHiding)
            {
                return;
            }

            _isHiding = true;
            DoubleAnimation fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(95));
            fade.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn };
            fade.Completed += delegate
            {
                _isHiding = false;
                BeginAnimation(OpacityProperty, null);
                Opacity = 1;
                _slide.BeginAnimation(TranslateTransform.YProperty, null);
                _slide.Y = 0;
                Hide();
                if (clearQuery)
                {
                    ClearQueryText();
                }
            };
            BeginAnimation(OpacityProperty, fade);

            DoubleAnimation slide = new DoubleAnimation(0, T.Px(6), TimeSpan.FromMilliseconds(115));
            slide.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn };
            _slide.BeginAnimation(TranslateTransform.YProperty, slide);
        }

        private void ClearQueryText()
        {
            _input.Text = "";
            _placeholder.Visibility = Visibility.Visible;
        }

        public void SetQuery(string query)
        {
            _input.Text = query ?? "";
            _input.CaretIndex = _input.Text.Length;
            _placeholder.Visibility = string.IsNullOrEmpty(_input.Text) ? Visibility.Visible : Visibility.Collapsed;
            RunSearch();
        }

        public void UpdateHotkeyLabel(string spec)
        {
            if (_hotkeyChip != null)
            {
                _hotkeyChip.Text = Native.HotkeyDisplay(spec);
            }
        }

        public void SetAppsLoaded(bool loaded)
        {
            _appsLoaded = loaded;
            UpdateIndexStatus();
        }

        public void RefreshAfterIndexChange()
        {
            UpdateIndexStatus();
            if (IsVisible)
            {
                RunSearch();
            }
        }

        public void UpdateIndexStatus()
        {
            if (_statusRight == null)
            {
                return;
            }
            string text;
            if (!_appsLoaded)
            {
                text = "正在加载应用…";
            }
            else if (_app.Index.IsBuilding)
            {
                int count = _app.Index.Count;
                text = count > 0 ? string.Format(CultureInfo.CurrentCulture, "正在索引 {0:N0} 项…", count) : "正在建立索引…";
            }
            else if (_app.Index.Count > 0)
            {
                text = string.Format(CultureInfo.CurrentCulture, "{0:N0} 项 · 索引于 {1:HH:mm}", _app.Index.Count, _app.Index.LastBuilt);
            }
            else
            {
                text = "文件索引为空";
            }
            _statusRight.Text = text;
        }

        private void PositionWindow()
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
                int dpi = Native.GetDpiSafe(_handle);
                double scale = dpi / 96.0;
                double physicalWidth = Width * scale;
                double physicalHeight = Height * scale;
                double left = (info.rcWork.Left + (info.rcWork.Right - info.rcWork.Left - physicalWidth) / 2.0) / scale;
                double top = (info.rcWork.Top + (info.rcWork.Bottom - info.rcWork.Top) * 0.20) / scale - T.Px(28);
                double maxTop = (info.rcWork.Bottom - 12 - physicalHeight) / scale;
                if (top > maxTop)
                {
                    top = maxTop;
                }
                if (top < 8)
                {
                    top = 8;
                }
                Left = Math.Round(left);
                Top = Math.Round(Math.Max(0, top));
            }
            catch (Exception)
            {
            }
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                HideLauncher(true);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Down)
            {
                MoveSelection(1);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Up)
            {
                MoveSelection(-1);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.PageDown)
            {
                MoveSelection(5);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.PageUp)
            {
                MoveSelection(-5);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Home && Keyboard.Modifiers == ModifierKeys.None)
            {
                SetSelected(0);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.End && Keyboard.Modifiers == ModifierKeys.None)
            {
                SetSelected(_rows.Count - 1);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Enter)
            {
                if (_selected < 0 || _selected >= _rows.Count)
                {
                    return;
                }
                Entry entry = _rows[_selected].Entry;
                if (entry.Kind == EntryKind.Calculator)
                {
                    _app.LaunchEntry(entry);
                    e.Handled = true;
                    return;
                }
                if ((Keyboard.Modifiers & ModifierKeys.Control) != 0 && (Keyboard.Modifiers & ModifierKeys.Shift) != 0)
                {
                    _app.LaunchEntryAsAdmin(entry);
                }
                else if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
                {
                    OpenLocation(entry);
                }
                else
                {
                    _app.LaunchEntry(entry);
                }
                e.Handled = true;
            }
        }

        private void MoveSelection(int delta)
        {
            if (_rows.Count == 0)
            {
                return;
            }
            int next = _selected + delta;
            while (next < 0)
            {
                next += _rows.Count;
            }
            if (next >= _rows.Count)
            {
                next = next % _rows.Count;
            }
            SetSelected(next);
        }

        private void RunSearch()
        {
            string text = _input.Text;
            string trimmed = text == null ? "" : text.Trim();
            if (trimmed.Length == 0)
            {
                ShowDefaultContent();
                return;
            }

            int max = Math.Min(8, _app.Config.MaxResults);
            if (max < 1)
            {
                max = 8;
            }
            List<Entry> results = _app.Engine.Query(trimmed, max);

            if (SearchEngine.LooksLikeTarget(trimmed))
            {
                bool already = false;
                for (int i = 0; i < results.Count; i++)
                {
                    if (string.Equals(results[i].Path, trimmed, StringComparison.OrdinalIgnoreCase))
                    {
                        already = true;
                        break;
                    }
                }
                if (!already)
                {
                    Entry typed = new Entry(trimmed, trimmed, EntryKind.File);
                    typed.Origin = "Typed";
                    if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
                    {
                        typed.Kind = EntryKind.Web;
                    }
                    else
                    {
                        try
                        {
                            if (Directory.Exists(trimmed))
                            {
                                typed.Kind = EntryKind.Folder;
                            }
                        }
                        catch (Exception)
                        {
                        }
                    }
                    results.Insert(0, typed);
                    while (results.Count > max)
                    {
                        results.RemoveAt(results.Count - 1);
                    }
                }
            }

            double calcValue;
            if (Calculator.TryEvaluate(trimmed, out calcValue))
            {
                results.Insert(0, BuildCalculatorEntry(trimmed, calcValue));
                while (results.Count > max)
                {
                    results.RemoveAt(results.Count - 1);
                }
            }

            if (results.Count == 0)
            {
                ShowEmptyState("没有找到匹配项", "试试更短的关键词，或检查搜索范围设置", false);
                return;
            }
            RenderResults(results, null);
        }

        private static Entry BuildCalculatorEntry(string expression, double value)
        {
            string formatted = Calculator.Format(value);
            Entry entry = new Entry(formatted, null, EntryKind.Calculator);
            entry.Expression = expression;
            entry.ResultText = formatted;
            entry.Keywords = "计算 calculator calc";
            return entry;
        }

        private void ShowDefaultContent()
        {
            int max = Math.Min(7, _app.Config.MaxResults);
            List<Entry> recent = _app.GetRecentEntries(max);
            if (recent.Count > 0)
            {
                RenderResults(recent, "最近使用");
            }
            else
            {
                ShowEmptyState("QuickFind", "输入关键词搜索应用和文件，也可以直接输入算式", true);
            }
        }

        private void RenderResults(List<Entry> entries, string header)
        {
            _list.Visibility = Visibility.Visible;
            _emptyOverlay.Visibility = Visibility.Collapsed;
            _list.Children.Clear();
            _rows.Clear();

            if (!string.IsNullOrEmpty(header))
            {
                TextBlock headerBlock = T.Label(header, 10.5, T.TextMuted, FontWeights.SemiBold);
                headerBlock.Margin = T.Pad(16, 8, 0, 4);
                _list.Children.Add(headerBlock);
            }

            for (int i = 0; i < entries.Count; i++)
            {
                Border row = BuildRow(entries[i], i);
                _list.Children.Add(row);
            }
            _selected = -1;
            if (_rows.Count > 0)
            {
                SetSelected(0);
            }

            if (_animateRowsOnNextRender)
            {
                _animateRowsOnNextRender = false;
                for (int i = 0; i < _rows.Count; i++)
                {
                    Border row = _rows[i].Container;
                    row.Opacity = 0;
                    DoubleAnimation rowFade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160));
                    rowFade.BeginTime = TimeSpan.FromMilliseconds(i * 18);
                    rowFade.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut };
                    row.BeginAnimation(UIElement.OpacityProperty, rowFade);
                }
            }
        }

        private Border BuildRow(Entry entry, int index)
        {
            Border row = new Border();
            row.Height = T.Px(55);
            row.CornerRadius = T.Rad(9);
            row.Background = Brushes.Transparent;
            row.BorderBrush = Brushes.Transparent;
            row.BorderThickness = new Thickness(1);
            row.Margin = new Thickness(T.Px(8), 0, T.Px(8), 1);
            row.Cursor = Cursors.Hand;
            row.SnapsToDevicePixels = true;

            Grid outer = new Grid();
            Border highlight = new Border();
            highlight.Background = T.SelectedBg;
            highlight.BorderBrush = T.SelectedBorder;
            highlight.BorderThickness = new Thickness(1);
            highlight.CornerRadius = T.Rad(9);
            highlight.Opacity = 0;
            highlight.IsHitTestVisible = false;
            outer.Children.Add(highlight);

            Grid grid = new Grid();
            grid.Margin = T.Pad(8, 0, 12, 0);
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            outer.Children.Add(grid);
            row.Child = outer;

            Border accent = new Border();
            accent.Width = T.Px(3);
            accent.Height = T.Px(24);
            accent.CornerRadius = T.Rad(2);
            accent.Background = T.Accent;
            accent.VerticalAlignment = VerticalAlignment.Center;
            accent.Margin = T.Pad(0, 0, 9, 0);
            accent.Opacity = 0;
            Grid.SetColumn(accent, 0);
            grid.Children.Add(accent);

            Border iconTile = T.IconTile(IconCache.Get(entry), 38, 24);
            iconTile.Margin = T.Pad(0, 0, 12, 0);
            Grid.SetColumn(iconTile, 1);
            grid.Children.Add(iconTile);

            StackPanel textStack = new StackPanel();
            textStack.VerticalAlignment = VerticalAlignment.Center;
            TextBlock title = T.Label(entry.Name, 14.5, T.TextPrimary, FontWeights.SemiBold);
            textStack.Children.Add(title);
            TextBlock subtitle = T.Label(entry.Subtitle, 10.5, T.TextMuted);
            subtitle.Margin = T.Pad(1, 2, 0, 0);
            textStack.Children.Add(subtitle);
            Grid.SetColumn(textStack, 2);
            grid.Children.Add(textStack);

            Border tag = new Border();
            tag.Background = T.Brush(0x12, 0xFF, 0xFF, 0xFF);
            tag.CornerRadius = T.Rad(6);
            tag.Padding = T.Pad(8, 3, 8, 3);
            tag.VerticalAlignment = VerticalAlignment.Center;
            tag.Child = T.Label(entry.TypeLabel, 10.5, T.TextSecondary);
            Grid.SetColumn(tag, 3);
            grid.Children.Add(tag);

            row.MouseEnter += delegate
            {
                if (index < _rows.Count)
                {
                    SetSelected(index);
                }
            };
            row.MouseLeftButtonUp += delegate
            {
                _app.LaunchEntry(entry);
            };
            row.MouseRightButtonDown += delegate
            {
                SetSelected(index);
            };
            row.ContextMenu = BuildEntryMenu(entry);

            Row record = new Row();
            record.Container = row;
            record.Accent = accent;
            record.Highlight = highlight;
            record.Entry = entry;
            _rows.Add(record);
            return row;
        }

        private ContextMenu BuildEntryMenu(Entry entry)
        {
            ContextMenu menu = new ContextMenu();
            menu.FontFamily = T.Ui;
            menu.FontSize = T.Font(12);
            menu.Background = T.CardBg;
            menu.Foreground = T.TextPrimary;
            menu.BorderBrush = T.HairlineStrong;
            menu.BorderThickness = new Thickness(0);
            menu.Padding = new Thickness(0);
            menu.Template = T.DarkContextMenuTemplate();

            Style itemStyle = new Style(typeof(MenuItem));
            itemStyle.Setters.Add(new Setter(Control.ForegroundProperty, T.TextPrimary));
            itemStyle.Setters.Add(new Setter(Control.BackgroundProperty, T.CardBg));
            itemStyle.Setters.Add(new Setter(Control.FontFamilyProperty, T.Ui));
            itemStyle.Setters.Add(new Setter(Control.FontSizeProperty, T.Font(12)));
            itemStyle.Setters.Add(new Setter(Control.PaddingProperty, T.Pad(10, 6, 18, 6)));
            menu.ItemContainerStyle = itemStyle;

            if (entry.Kind == EntryKind.Calculator)
            {
                MenuItem copyResult = new MenuItem();
                copyResult.Header = "复制结果";
                copyResult.InputGestureText = "Enter";
                copyResult.Click += delegate { _app.CopyCalculator(entry, false); };
                menu.Items.Add(copyResult);

                MenuItem copyBoth = new MenuItem();
                copyBoth.Header = "复制表达式与结果";
                copyBoth.Click += delegate { _app.CopyCalculator(entry, true); };
                menu.Items.Add(copyBoth);
            }
            else
            {
                MenuItem open = new MenuItem();
                open.Header = "打开";
                open.InputGestureText = "Enter";
                open.Click += delegate { _app.LaunchEntry(entry); };
                menu.Items.Add(open);

                MenuItem admin = new MenuItem();
                admin.Header = "以管理员身份运行";
                admin.InputGestureText = "Ctrl+Shift+Enter";
                admin.IsEnabled = entry.CanRunAsAdmin;
                admin.Click += delegate { _app.LaunchEntryAsAdmin(entry); };
                menu.Items.Add(admin);

                MenuItem locate = new MenuItem();
                locate.Header = "打开所在位置";
                locate.InputGestureText = "Ctrl+Enter";
                locate.IsEnabled = entry.HasLocation && entry.Kind != EntryKind.Web;
                locate.Click += delegate { OpenLocation(entry); };
                menu.Items.Add(locate);
            }

            menu.Opened += delegate { _contextMenuOpen = true; };
            menu.Closed += delegate
            {
                _contextMenuOpen = false;
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate()
                {
                    if (IsVisible && !IsActive && !_app.IsSettingsOpen)
                    {
                        HideLauncher(false);
                    }
                }));
            };
            return menu;
        }

        private void SetSelected(int index)
        {
            if (index < 0 || index >= _rows.Count)
            {
                return;
            }
            if (index == _selected)
            {
                return;
            }
            _selected = index;
            for (int i = 0; i < _rows.Count; i++)
            {
                bool selected = i == index;
                DoubleAnimation fade = new DoubleAnimation(selected ? 1 : 0, TimeSpan.FromMilliseconds(110));
                fade.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut };
                _rows[i].Highlight.BeginAnimation(UIElement.OpacityProperty, fade, HandoffBehavior.SnapshotAndReplace);
                _rows[i].Accent.BeginAnimation(UIElement.OpacityProperty, fade, HandoffBehavior.SnapshotAndReplace);
            }
            UpdateHints();
        }

        private void UpdateHints()
        {
            if (_hints == null)
            {
                return;
            }
            string text = DefaultHints;
            if (_selected >= 0 && _selected < _rows.Count)
            {
                Entry entry = _rows[_selected].Entry;
                if (entry != null && entry.Kind == EntryKind.Calculator)
                {
                    text = "↑↓ 选择   Enter 复制结果   Esc 关闭   ·   输入算式后按 Enter 直接计算";
                }
            }
            if (!string.Equals(_hints.Text, text, StringComparison.Ordinal))
            {
                _hints.Text = text;
            }
        }

        private void ShowEmptyState(string title, string subtitle, bool showTips)
        {
            bool wasVisible = _emptyOverlay.Visibility == Visibility.Visible;
            _list.Visibility = Visibility.Collapsed;
            _list.Children.Clear();
            _rows.Clear();
            _selected = -1;
            if (_hints != null)
            {
                _hints.Text = DefaultHints;
            }
            _emptyOverlay.Visibility = Visibility.Visible;
            _emptyTitle.Text = title;
            _emptySubtitle.Text = subtitle;
            _emptyTips.Visibility = showTips ? Visibility.Visible : Visibility.Collapsed;
            if (!wasVisible)
            {
                _emptyOverlay.Opacity = 0;
                DoubleAnimation fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160));
                fade.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut };
                _emptyOverlay.BeginAnimation(UIElement.OpacityProperty, fade);
            }
        }

        private void OpenLocation(Entry entry)
        {
            _app.OpenLocation(entry);
        }

        private sealed class Row
        {
            public Border Container;
            public Border Accent;
            public Border Highlight;
            public Entry Entry;
        }
    }
}
