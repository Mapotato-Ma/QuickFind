using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace QuickFind
{
    public static class IconCache
    {
        private static readonly Dictionary<string, ImageSource> Cache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        private static readonly object Sync = new object();
        private static readonly Color[] Palette = new Color[]
        {
            Color.FromRgb(0x5B, 0x8C, 0xFF),
            Color.FromRgb(0x8A, 0x6C, 0xFF),
            Color.FromRgb(0x2F, 0xB8, 0x9A),
            Color.FromRgb(0xE0, 0x7A, 0x4C),
            Color.FromRgb(0xD4, 0x5C, 0x8E),
            Color.FromRgb(0x3E, 0xA8, 0xD8)
        };

        public static ImageSource Get(Entry entry)
        {
            if (entry == null)
            {
                return null;
            }

            string key;
            if (entry.Kind == EntryKind.Command)
            {
                key = "cmd:" + entry.CommandId;
            }
            else if (entry.Kind == EntryKind.Calculator)
            {
                key = "calculator";
            }
            else if (entry.Kind == EntryKind.Web)
            {
                key = "web:" + entry.Path;
            }
            else if (entry.IsUwp)
            {
                key = "letter:" + entry.Name;
            }
            else if (entry.Kind == EntryKind.Application && !string.IsNullOrEmpty(entry.Target) && File.Exists(entry.Target))
            {
                key = "app:" + entry.Target;
            }
            else
            {
                key = "path:" + entry.Path;
            }

            ImageSource cached;
            lock (Sync)
            {
                if (Cache.TryGetValue(key, out cached))
                {
                    return cached;
                }
            }

            ImageSource icon = null;
            if (entry.Kind == EntryKind.Command)
            {
                icon = CommandIcon(entry.CommandId);
            }
            else if (entry.Kind == EntryKind.Calculator)
            {
                icon = GlyphTile("\uE8EF", Color.FromRgb(0xE0, 0x9A, 0x3C));
            }
            else if (entry.Kind == EntryKind.Web)
            {
                icon = GlyphTile("\uE774", Color.FromRgb(0x3E, 0xA8, 0xD8));
            }
            else if (entry.IsUwp)
            {
                icon = LetterIcon(entry.Name);
            }
            else
            {
                string path = entry.Kind == EntryKind.Application && !string.IsNullOrEmpty(entry.Target) && File.Exists(entry.Target) ? entry.Target : entry.Path;
                icon = FromPath(path, entry.Kind == EntryKind.Folder);
            }

            if (icon == null)
            {
                icon = LetterIcon(entry.Name);
            }

            lock (Sync)
            {
                if (Cache.Count > 500)
                {
                    Cache.Clear();
                }
                Cache[key] = icon;
            }
            return icon;
        }

        private static ImageSource CommandIcon(string commandId)
        {
            string glyph = "\uE713";
            Color color = Color.FromRgb(0x5B, 0x8C, 0xFF);
            switch (commandId)
            {
                case "rebuild":
                    glyph = "\uE72C";
                    color = Color.FromRgb(0x2F, 0xB8, 0x9A);
                    break;
                case "data":
                    glyph = "\uE8B7";
                    color = Color.FromRgb(0xE0, 0x9A, 0x3C);
                    break;
                case "hide":
                    glyph = "\uE7B3";
                    color = Color.FromRgb(0x8A, 0x6C, 0xFF);
                    break;
                case "quit":
                    glyph = "\uE7E8";
                    color = Color.FromRgb(0xD4, 0x5C, 0x8E);
                    break;
            }
            return GlyphTile(glyph, color);
        }

        public static ImageSource FromPath(string path, bool isDirectory)
        {
            if (string.IsNullOrEmpty(path))
            {
                return null;
            }
            try
            {
                Native.SHFILEINFO info = new Native.SHFILEINFO();
                uint flags = Native.SHGFI_ICON | Native.SHGFI_LARGEICON;
                IntPtr result = Native.SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf(typeof(Native.SHFILEINFO)), flags);
                if (result == IntPtr.Zero || info.hIcon == IntPtr.Zero)
                {
                    return null;
                }
                BitmapSource source = Imaging.CreateBitmapSourceFromHIcon(
                    info.hIcon,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                Native.DestroyIcon(info.hIcon);
                return source;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static ImageSource LetterIcon(string name)
        {
            string letter = "?";
            if (!string.IsNullOrEmpty(name))
            {
                letter = name.Substring(0, 1).ToUpperInvariant();
            }
            Color color = Palette[Math.Abs(name == null ? 0 : name.GetHashCode()) % Palette.Length];
            return RenderTile(letter, color, false);
        }

        private static ImageSource GlyphTile(string glyph, Color color)
        {
            return RenderTile(glyph, color, true);
        }

        private static ImageSource RenderTile(string text, Color color, bool glyphFont)
        {
            const int size = 64;
            DrawingVisual visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                LinearGradientBrush brush = new LinearGradientBrush(
                    Color.FromArgb(255, (byte)Math.Min(255, color.R + 30), (byte)Math.Min(255, color.G + 25), (byte)Math.Min(255, color.B + 35)),
                    color,
                    new Point(0, 0),
                    new Point(1, 1));
                dc.DrawRoundedRectangle(brush, null, new Rect(0, 0, size, size), 16, 16);

                FormattedText ft;
                if (glyphFont)
                {
                    ft = new FormattedText(
                        text,
                        System.Globalization.CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight,
                        new Typeface(new FontFamily("Segoe MDL2 Assets"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                        34,
                        Brushes.White,
                        96);
                }
                else
                {
                    ft = new FormattedText(
                        text,
                        System.Globalization.CultureInfo.CurrentCulture,
                        FlowDirection.LeftToRight,
                        new Typeface(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                        30,
                        Brushes.White,
                        96);
                }
                dc.DrawText(ft, new Point((size - ft.Width) / 2, (size - ft.Height) / 2));
            }

            RenderTargetBitmap bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }

        public static ImageSource LoadLogo()
        {
            try
            {
                Stream stream = typeof(IconCache).Assembly.GetManifestResourceStream("logo.png");
                if (stream != null)
                {
                    using (stream)
                    {
                        BitmapFrame frame = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                        frame.Freeze();
                        return frame;
                    }
                }
            }
            catch (Exception)
            {
            }

            try
            {
                System.Drawing.Icon icon = System.Drawing.Icon.ExtractAssociatedIcon(AutoStart.ExecutablePath);
                if (icon != null)
                {
                    BitmapSource source = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    source.Freeze();
                    return source;
                }
            }
            catch (Exception)
            {
            }
            return null;
        }

        public static System.Drawing.Icon LoadTrayIcon()
        {
            try
            {
                System.Drawing.Icon icon = System.Drawing.Icon.ExtractAssociatedIcon(AutoStart.ExecutablePath);
                if (icon != null)
                {
                    return icon;
                }
            }
            catch (Exception)
            {
            }
            return System.Drawing.SystemIcons.Application;
        }
    }
}
