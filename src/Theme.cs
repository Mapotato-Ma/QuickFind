using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Markup;
using System.Windows.Shapes;

namespace QuickFind
{
    public static class T
    {
        // 1.5x interface. Everything is scaled at construction time (real font sizes
        // and layout sizes), never by a render/layout transform, so glyphs stay crisp.
        public const double UiScale = 1.5;

        public static readonly FontFamily Ui = new FontFamily("Microsoft YaHei UI");
        public static readonly FontFamily UiDisplay = new FontFamily("Segoe UI Variable Display, Segoe UI");
        public static readonly FontFamily Icons = new FontFamily("Segoe MDL2 Assets");

        public static readonly SolidColorBrush TextPrimary = Brush(0xF4, 0xF4, 0xF8);
        public static readonly SolidColorBrush TextSecondary = Brush(0xA6, 0xA6, 0xB6);
        public static readonly SolidColorBrush TextMuted = Brush(0x74, 0x74, 0x84);
        public static readonly SolidColorBrush Accent = Brush(0x6C, 0x9C, 0xFF);
        public static readonly SolidColorBrush AccentSoft = Brush(0x2B, 0x3B, 0x5E);
        public static readonly SolidColorBrush Hairline = Brush(0x22, 0xFF, 0xFF, 0xFF);
        public static readonly SolidColorBrush HairlineStrong = Brush(0x38, 0xFF, 0xFF, 0xFF);
        public static readonly SolidColorBrush SearchBg = Brush(0x14, 0xFF, 0xFF, 0xFF);
        public static readonly SolidColorBrush CardBg = Brush(0x23, 0x23, 0x2C);
        public static readonly SolidColorBrush FieldBg = Brush(0x1A, 0x1A, 0x21);
        public static readonly SolidColorBrush SelectedBg = Brush(0x25, 0x2D, 0x42);
        public static readonly SolidColorBrush SelectedBorder = Brush(0x38, 0x54, 0x88);
        public static readonly SolidColorBrush HoverBg = Brush(0x1C, 0xFF, 0xFF, 0xFF);
        public static readonly SolidColorBrush Danger = Brush(0xE0, 0x6C, 0x6C);

        public static double Px(double value)
        {
            return Math.Round(value * UiScale, MidpointRounding.AwayFromZero);
        }

        public static double Font(double value)
        {
            return Math.Round(value * UiScale, 1);
        }

        public static Thickness Pad(double uniform)
        {
            double v = Px(uniform);
            return new Thickness(v);
        }

        public static Thickness Pad(double left, double top, double right, double bottom)
        {
            return new Thickness(Px(left), Px(top), Px(right), Px(bottom));
        }

        public static CornerRadius Rad(double radius)
        {
            return new CornerRadius(Px(radius));
        }

        public static SolidColorBrush Brush(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
            brush.Freeze();
            return brush;
        }

        public static SolidColorBrush Brush(byte r, byte g, byte b)
        {
            return Brush(0xFF, r, g, b);
        }

        public static LinearGradientBrush WindowBackground()
        {
            LinearGradientBrush brush = new LinearGradientBrush(
                Color.FromRgb(0x22, 0x22, 0x2A),
                Color.FromRgb(0x17, 0x17, 0x1D),
                new Point(0.5, 0),
                new Point(0.5, 1));
            brush.Freeze();
            return brush;
        }

        public static TextBlock Label(string text, double size, Brush foreground)
        {
            return Label(text, size, foreground, FontWeights.Normal);
        }

        public static TextBlock Label(string text, double size, Brush foreground, FontWeight weight)
        {
            TextBlock block = new TextBlock();
            block.Text = text;
            block.FontFamily = Ui;
            block.FontSize = Font(size);
            block.Foreground = foreground;
            block.FontWeight = weight;
            block.TextTrimming = TextTrimming.CharacterEllipsis;
            block.TextWrapping = TextWrapping.NoWrap;
            return block;
        }

        public static TextBlock Glyph(string glyph, double size, Brush foreground)
        {
            TextBlock block = new TextBlock();
            block.Text = glyph;
            block.FontFamily = Icons;
            block.FontSize = Font(size);
            block.Foreground = foreground;
            block.TextAlignment = TextAlignment.Center;
            block.VerticalAlignment = VerticalAlignment.Center;
            block.HorizontalAlignment = HorizontalAlignment.Center;
            return block;
        }

        public static ControlTemplate DarkContextMenuTemplate()
        {
            ControlTemplate template = new ControlTemplate(typeof(ContextMenu));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, CardBg);
            border.SetValue(Border.BorderBrushProperty, HairlineStrong);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            border.SetValue(Border.CornerRadiusProperty, Rad(8));
            border.SetValue(Border.PaddingProperty, Pad(6));

            DropShadowEffect shadow = new DropShadowEffect();
            shadow.BlurRadius = Px(20);
            shadow.ShadowDepth = Px(5);
            shadow.Direction = 270;
            shadow.Opacity = 0.5;
            shadow.Color = Colors.Black;
            border.SetValue(UIElement.EffectProperty, shadow);

            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ItemsPresenter));
            border.AppendChild(presenter);
            template.VisualTree = border;
            return template;
        }

        public static Border Card(UIElement content)
        {
            Border border = new Border();
            border.Background = CardBg;
            border.CornerRadius = Rad(12);
            border.Padding = Pad(18, 16, 18, 16);
            border.Margin = new Thickness(0, 0, 0, Px(12));
            border.BorderBrush = Hairline;
            border.BorderThickness = new Thickness(1);
            border.Child = content;
            return border;
        }

        public static Border WindowCardLayer(double margin, double radius, bool withShadow)
        {
            Border border = new Border();
            border.Margin = new Thickness(Px(margin));
            border.CornerRadius = Rad(radius);
            border.Background = WindowBackground();
            border.BorderBrush = Brush(0x2E, 0xFF, 0xFF, 0xFF);
            border.BorderThickness = new Thickness(1);
            if (withShadow)
            {
                DropShadowEffect effect = new DropShadowEffect();
                effect.BlurRadius = Px(30);
                effect.ShadowDepth = Px(8);
                effect.Direction = 270;
                effect.Opacity = 0.55;
                effect.Color = Colors.Black;
                border.Effect = effect;
            }
            return border;
        }

        public static void RoundClip(Border border, double radius)
        {
            border.SizeChanged += delegate
            {
                if (border.ActualWidth > 0 && border.ActualHeight > 0)
                {
                    border.Clip = new RectangleGeometry(new Rect(0, 0, border.ActualWidth, border.ActualHeight), radius, radius);
                }
            };
        }

        public static Button CreateButton(string text, bool primary)
        {
            return CreateButton(text, primary, false);
        }

        public static Button CreateButton(string text, bool primary, bool small)
        {
            if (primary)
            {
                return CreateButtonCore(
                    text,
                    small,
                    Color.FromRgb(0x6C, 0x9C, 0xFF),
                    Color.FromRgb(0x7D, 0xAB, 0xFF),
                    Color.FromRgb(0x55, 0x84, 0xE8),
                    Brushes.White,
                    Brush(0x00, 0, 0, 0));
            }
            return CreateButtonCore(
                text,
                small,
                Color.FromRgb(0x1A, 0x1A, 0x21),
                Color.FromRgb(0x2A, 0x2A, 0x34),
                Color.FromRgb(0x20, 0x20, 0x28),
                TextPrimary,
                HairlineStrong);
        }

        public static Button CreateDangerButton(string text, bool small)
        {
            return CreateButtonCore(
                text,
                small,
                Color.FromRgb(0x31, 0x21, 0x26),
                Color.FromRgb(0x45, 0x2B, 0x32),
                Color.FromRgb(0x24, 0x18, 0x1D),
                Danger,
                Brush(0x66, 0xE0, 0x6C, 0x6C));
        }

        private static Button CreateButtonCore(string text, bool small, Color normalColor, Color hoverColor, Color pressedColor, Brush foreground, Brush borderBrush)
        {
            Button button = new Button();
            button.Content = text;
            button.FocusVisualStyle = null;
            button.MinWidth = small ? Px(64) : Px(88);
            button.Height = small ? Px(30) : Px(36);

            SolidColorBrush animatedBackground = new SolidColorBrush(normalColor);

            Style style = new Style(typeof(Button));
            style.Setters.Add(new Setter(Button.TemplateProperty, ButtonTemplate()));
            style.Setters.Add(new Setter(Button.ForegroundProperty, foreground));
            style.Setters.Add(new Setter(Button.BorderBrushProperty, borderBrush));
            style.Setters.Add(new Setter(Button.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(Button.PaddingProperty, new Thickness(small ? Px(12) : Px(20), 0, small ? Px(12) : Px(20), 0)));
            style.Setters.Add(new Setter(Button.FontFamilyProperty, Ui));
            style.Setters.Add(new Setter(Button.FontSizeProperty, Font(small ? 12.0 : 13.0)));
            style.Setters.Add(new Setter(Button.CursorProperty, Cursors.Hand));
            style.Setters.Add(new Setter(Button.HorizontalContentAlignmentProperty, HorizontalAlignment.Center));
            style.Setters.Add(new Setter(Button.VerticalContentAlignmentProperty, VerticalAlignment.Center));

            button.Style = style;
            button.Background = animatedBackground;
            button.MouseEnter += delegate { AnimateBrush(animatedBackground, hoverColor, 120); };
            button.MouseLeave += delegate { AnimateBrush(animatedBackground, normalColor, 160); };
            button.PreviewMouseLeftButtonDown += delegate { AnimateBrush(animatedBackground, pressedColor, 70); };
            button.PreviewMouseLeftButtonUp += delegate
            {
                AnimateBrush(animatedBackground, button.IsMouseOver ? hoverColor : normalColor, 110);
            };
            return button;
        }

        private static ControlTemplate ButtonTemplate()
        {
            ControlTemplate template = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "RootBorder";
            border.SetValue(Border.CornerRadiusProperty, Rad(8));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            border.SetValue(Border.SnapsToDevicePixelsProperty, true);

            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.MarginProperty, new TemplateBindingExtension(Button.PaddingProperty));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);
            template.VisualTree = border;
            return template;
        }

        public static Border Pill(string text)
        {
            Border border = new Border();
            border.Background = Brush(0x14, 0xFF, 0xFF, 0xFF);
            border.BorderBrush = Hairline;
            border.BorderThickness = new Thickness(1);
            border.CornerRadius = Rad(7);
            border.Padding = Pad(8, 3, 8, 3);
            border.Child = Label(text, 10.5, TextSecondary);
            border.VerticalAlignment = VerticalAlignment.Center;
            return border;
        }

        public static Border IconTile(ImageSource source, double outer, double inner)
        {
            double outerSize = Px(outer);
            double innerSize = Px(inner);
            Border border = new Border();
            border.Width = outerSize;
            border.Height = outerSize;
            border.CornerRadius = new CornerRadius(outerSize * 0.25);
            border.Background = Brush(0x12, 0xFF, 0xFF, 0xFF);
            border.VerticalAlignment = VerticalAlignment.Center;
            border.HorizontalAlignment = HorizontalAlignment.Left;

            if (source != null)
            {
                Image image = new Image();
                image.Source = source;
                image.Width = innerSize;
                image.Height = innerSize;
                image.Stretch = Stretch.Uniform;
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                border.Child = image;
            }
            return border;
        }

        public static Style DarkTextBoxStyle()
        {
            Style style = new Style(typeof(TextBox));
            style.Setters.Add(new Setter(TextBox.BackgroundProperty, FieldBg));
            style.Setters.Add(new Setter(TextBox.ForegroundProperty, TextPrimary));
            style.Setters.Add(new Setter(TextBox.BorderBrushProperty, Hairline));
            style.Setters.Add(new Setter(TextBox.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(TextBox.PaddingProperty, Pad(10, 7, 10, 7)));
            style.Setters.Add(new Setter(TextBox.FontFamilyProperty, Ui));
            style.Setters.Add(new Setter(TextBox.FontSizeProperty, Font(13.0)));
            style.Setters.Add(new Setter(TextBox.CaretBrushProperty, Accent));
            style.Setters.Add(new Setter(TextBox.SelectionBrushProperty, AccentSoft));
            style.Setters.Add(new Setter(TextBox.FocusVisualStyleProperty, null));
            return style;
        }

        public static Style DarkScrollBarStyle()
        {
            double barWidth = Px(8);
            double thumbWidth = Px(6);
            double thumbRadius = Px(3);
            string xaml = string.Format(
                @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{{x:Type ScrollBar}}'>
  <Grid Width='{0}' Background='Transparent'>
    <Track x:Name='PART_Track' IsDirectionReversed='True'>
      <Track.Thumb>
        <Thumb Width='{1}' HorizontalAlignment='Center'>
          <Thumb.Template>
            <ControlTemplate TargetType='{{x:Type Thumb}}'>
              <Border CornerRadius='{2}' Background='#3AFFFFFF'/>
            </ControlTemplate>
          </Thumb.Template>
        </Thumb>
      </Track.Thumb>
    </Track>
  </Grid>
</ControlTemplate>",
                barWidth,
                thumbWidth,
                thumbRadius);
            try
            {
                ControlTemplate template = (ControlTemplate)XamlReader.Parse(xaml);
                Style style = new Style(typeof(ScrollBar));
                style.Setters.Add(new Setter(ScrollBar.WidthProperty, barWidth));
                style.Setters.Add(new Setter(ScrollBar.BackgroundProperty, Brushes.Transparent));
                style.Setters.Add(new Setter(ScrollBar.TemplateProperty, template));
                return style;
            }
            catch (Exception ex)
            {
                Log.Write("创建滚动条样式失败: " + ex.Message);
                return null;
            }
        }

        public static Style DarkCheckBoxStyle()
        {
            ControlTemplate template = new ControlTemplate(typeof(CheckBox));
            FrameworkElementFactory root = new FrameworkElementFactory(typeof(StackPanel));
            root.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);

            FrameworkElementFactory box = new FrameworkElementFactory(typeof(Border));
            box.Name = "Box";
            box.SetValue(FrameworkElement.WidthProperty, Px(20));
            box.SetValue(FrameworkElement.HeightProperty, Px(20));
            box.SetValue(Border.BackgroundProperty, FieldBg);
            box.SetValue(Border.BorderBrushProperty, HairlineStrong);
            box.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            box.SetValue(Border.CornerRadiusProperty, Rad(5));
            box.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

            FrameworkElementFactory check = new FrameworkElementFactory(typeof(TextBlock));
            check.Name = "Check";
            check.SetValue(TextBlock.TextProperty, "\uE73E");
            check.SetValue(TextBlock.FontFamilyProperty, Icons);
            check.SetValue(TextBlock.FontSizeProperty, Font(12));
            check.SetValue(TextBlock.ForegroundProperty, Brushes.White);
            check.SetValue(TextBlock.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            check.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
            check.SetValue(UIElement.OpacityProperty, 0.0);
            box.AppendChild(check);
            root.AppendChild(box);

            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(FrameworkElement.MarginProperty, Pad(10, 0, 0, 0));
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            root.AppendChild(content);
            template.VisualTree = root;

            Trigger checkedTrigger = new Trigger();
            checkedTrigger.Property = ToggleButton.IsCheckedProperty;
            checkedTrigger.Value = true;
            checkedTrigger.Setters.Add(TargetSetter(Border.BackgroundProperty, Accent, "Box"));
            checkedTrigger.Setters.Add(TargetSetter(Border.BorderBrushProperty, Accent, "Box"));
            checkedTrigger.EnterActions.Add(FadeStoryboard("Check", 0, 1, 130));
            checkedTrigger.ExitActions.Add(FadeStoryboard("Check", 1, 0, 110));
            template.Triggers.Add(checkedTrigger);

            Trigger hoverTrigger = new Trigger();
            hoverTrigger.Property = UIElement.IsMouseOverProperty;
            hoverTrigger.Value = true;
            hoverTrigger.Setters.Add(TargetSetter(Border.BorderBrushProperty, TextSecondary, "Box"));
            template.Triggers.Add(hoverTrigger);

            Style style = new Style(typeof(CheckBox));
            style.Setters.Add(new Setter(CheckBox.TemplateProperty, template));
            style.Setters.Add(new Setter(CheckBox.ForegroundProperty, TextPrimary));
            style.Setters.Add(new Setter(CheckBox.FontFamilyProperty, Ui));
            style.Setters.Add(new Setter(CheckBox.FontSizeProperty, Font(13.0)));
            style.Setters.Add(new Setter(CheckBox.CursorProperty, Cursors.Hand));
            style.Setters.Add(new Setter(CheckBox.FocusVisualStyleProperty, null));
            style.Setters.Add(new Setter(CheckBox.VerticalContentAlignmentProperty, VerticalAlignment.Center));
            return style;
        }

        public static Style DarkRadioStyle()
        {
            ControlTemplate template = new ControlTemplate(typeof(RadioButton));
            FrameworkElementFactory root = new FrameworkElementFactory(typeof(StackPanel));
            root.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);

            FrameworkElementFactory ring = new FrameworkElementFactory(typeof(Border));
            ring.Name = "Ring";
            ring.SetValue(FrameworkElement.WidthProperty, Px(20));
            ring.SetValue(FrameworkElement.HeightProperty, Px(20));
            ring.SetValue(Border.CornerRadiusProperty, new CornerRadius(Px(10)));
            ring.SetValue(Border.BackgroundProperty, FieldBg);
            ring.SetValue(Border.BorderBrushProperty, HairlineStrong);
            ring.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            ring.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

            FrameworkElementFactory dot = new FrameworkElementFactory(typeof(Ellipse));
            dot.Name = "Dot";
            dot.SetValue(FrameworkElement.WidthProperty, Px(10));
            dot.SetValue(FrameworkElement.HeightProperty, Px(10));
            dot.SetValue(Shape.FillProperty, Accent);
            dot.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            dot.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            dot.SetValue(UIElement.OpacityProperty, 0.0);
            ring.AppendChild(dot);
            root.AppendChild(ring);

            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(FrameworkElement.MarginProperty, Pad(10, 0, 0, 0));
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            root.AppendChild(content);
            template.VisualTree = root;

            Trigger checkedTrigger = new Trigger();
            checkedTrigger.Property = ToggleButton.IsCheckedProperty;
            checkedTrigger.Value = true;
            checkedTrigger.Setters.Add(TargetSetter(Border.BorderBrushProperty, Accent, "Ring"));
            checkedTrigger.EnterActions.Add(FadeStoryboard("Dot", 0, 1, 130));
            checkedTrigger.ExitActions.Add(FadeStoryboard("Dot", 1, 0, 110));
            template.Triggers.Add(checkedTrigger);

            Trigger hoverTrigger = new Trigger();
            hoverTrigger.Property = UIElement.IsMouseOverProperty;
            hoverTrigger.Value = true;
            hoverTrigger.Setters.Add(TargetSetter(Border.BorderBrushProperty, TextSecondary, "Ring"));
            template.Triggers.Add(hoverTrigger);

            Style style = new Style(typeof(RadioButton));
            style.Setters.Add(new Setter(RadioButton.TemplateProperty, template));
            style.Setters.Add(new Setter(RadioButton.ForegroundProperty, TextPrimary));
            style.Setters.Add(new Setter(RadioButton.FontFamilyProperty, Ui));
            style.Setters.Add(new Setter(RadioButton.FontSizeProperty, Font(13.0)));
            style.Setters.Add(new Setter(RadioButton.CursorProperty, Cursors.Hand));
            style.Setters.Add(new Setter(RadioButton.FocusVisualStyleProperty, null));
            style.Setters.Add(new Setter(RadioButton.MarginProperty, Pad(0, 4, 0, 4)));
            return style;
        }

        private static Setter TargetSetter(DependencyProperty property, object value, string targetName)
        {
            Setter setter = new Setter(property, value);
            setter.TargetName = targetName;
            return setter;
        }

        public static void WireHover(Border border, Color normal, Color hover)
        {
            SolidColorBrush brush = new SolidColorBrush(normal);
            border.Background = brush;
            border.MouseEnter += delegate { AnimateBrush(brush, hover, 110); };
            border.MouseLeave += delegate { AnimateBrush(brush, normal, 150); };
        }

        private static void AnimateBrush(SolidColorBrush brush, Color target, int milliseconds)
        {
            ColorAnimation animation = new ColorAnimation(target, TimeSpan.FromMilliseconds(milliseconds));
            animation.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut };
            brush.BeginAnimation(SolidColorBrush.ColorProperty, animation, HandoffBehavior.SnapshotAndReplace);
        }

        private static BeginStoryboard FadeStoryboard(string targetName, double from, double to, int milliseconds)
        {
            Storyboard storyboard = new Storyboard();
            DoubleAnimation animation = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(milliseconds));
            animation.EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut };
            Storyboard.SetTargetName(animation, targetName);
            Storyboard.SetTargetProperty(animation, new PropertyPath(UIElement.OpacityProperty));
            storyboard.Children.Add(animation);
            BeginStoryboard begin = new BeginStoryboard();
            begin.Storyboard = storyboard;
            return begin;
        }

        public static Border SmallTag(string text)
        {
            Border border = new Border();
            border.Background = Brush(0x18, 0x6C, 0x9C, 0xFF);
            border.BorderBrush = Brush(0x30, 0x6C, 0x9C, 0xFF);
            border.BorderThickness = new Thickness(1);
            border.CornerRadius = Rad(6);
            border.Padding = Pad(7, 2, 7, 2);
            border.Child = Label(text, 10.5, Brush(0xB8, 0xCB, 0xFF));
            border.VerticalAlignment = VerticalAlignment.Center;
            return border;
        }
    }
}
