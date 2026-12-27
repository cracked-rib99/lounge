using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace Lounge
{
    // Boxes for PC games: a banner for the shop they come from above the cover, with a spine and back to match.
    // Discs and plain installs get the look of an old PC DVD-ROM box. Shop logos are the icons of the installed shop apps.
    static class PcBox
    {
        class Style { public string Word, Line, Exe; public Color Left, Right, Ink, Rule, Body; public ImageSource Icon; public bool Looked; }
        static Color C(int v) { return Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v); }
        static readonly string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        static readonly Dictionary<string, Style> styles = new Dictionary<string, Style>
        {
            { "Steam", new Style { Word = "STEAM", Left = C(0x10151D), Right = C(0x2A5F86), Ink = Colors.White, Rule = C(0x66C0F4), Body = C(0x1B2838), Exe = SteamExe() } },
            { "PC", new Style { Word = "PC", Line = "DVD-ROM", Left = C(0xF4F5F6), Right = C(0xB4B9BF), Ink = C(0x0C0D0F), Rule = C(0x5C6168), Body = C(0x2B3440) } },
            { "GOG", new Style { Word = "GOG", Line = ".COM", Left = C(0x1D0A33), Right = C(0x6A1FA8), Ink = Colors.White, Rule = C(0xC77DFF), Body = C(0x331152), Exe = System.IO.Path.Combine(pf86, @"GOG Galaxy\GalaxyClient.exe") } },
            { "EA", new Style { Word = "EA", Line = "APP", Left = C(0x0B1230), Right = C(0x2546C8), Ink = Colors.White, Rule = C(0x7F9BFF), Body = C(0x15215A), Exe = System.IO.Path.Combine(pf, @"Electronic Arts\EA Desktop\EA Desktop\EADesktop.exe") } },
            { "Epic", new Style { Word = "EPIC", Line = "GAMES", Left = C(0x0C0C0D), Right = C(0x46484C), Ink = Colors.White, Rule = C(0xD0D0D0), Body = C(0x2A2B2E), Exe = System.IO.Path.Combine(pf86, @"Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe") } },
            { "Ubisoft", new Style { Word = "UBISOFT", Left = C(0x0A1024), Right = C(0x2C5AA8), Ink = Colors.White, Rule = C(0x8FB8FF), Body = C(0x14244A), Exe = System.IO.Path.Combine(pf86, @"Ubisoft\Ubisoft Game Launcher\UbisoftConnect.exe") } },
            { "Xbox app", new Style { Word = "XBOX", Left = C(0x0B3A08), Right = C(0x4FA81C), Ink = Colors.White, Rule = C(0xC8F56A), Body = C(0x14480C) } },
        };
        public static bool Is(Game g) { return styles.ContainsKey(g.Platform); }

        static string SteamExe() { try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")) return k == null ? null : k.GetValue("SteamExe") as string; } catch (Exception) { return null; } }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHDefExtractIconW(string file, int index, uint flags, out IntPtr big, out IntPtr small, uint size);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        static ImageSource Icon(Style s)
        {
            if (s.Looked) return s.Icon; s.Looked = true; if (s.Exe == null || !File.Exists(s.Exe)) return null; IntPtr big = IntPtr.Zero, small = IntPtr.Zero;
            try { if (SHDefExtractIconW(s.Exe, 0, 0, out big, out small, 256) == 0 && big != IntPtr.Zero) { var b = Imaging.CreateBitmapSourceFromHIcon(big, Int32Rect.Empty, null); b.Freeze(); s.Icon = b; } }
            catch (Exception e) { Store.Log("Logo from " + s.Exe + ": " + e.Message); }
            finally { if (big != IntPtr.Zero) DestroyIcon(big); if (small != IntPtr.Zero) DestroyIcon(small); }
            return s.Icon;
        }

        static LinearGradientBrush Band(Style s) { return new LinearGradientBrush(s.Left, s.Right, 0); }
        static Image Logo(Style s, double size) { var i = new Image { Source = Icon(s), Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); return i; }
        // Four tilted panes for boxes without a shop.
        static UIElement Panes(double size)
        {
            var c = new Canvas { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center, RenderTransform = new SkewTransform(0, -8, size / 2, size / 2) }; double half = size * .46; var colours = new[] { C(0xE8502A), C(0x7DB72F), C(0x2F8FD8), C(0xF2B91E) };
            for (int i = 0; i < 4; i++) c.Children.Add(Ui.At(new Rectangle { Width = half, Height = half, RadiusX = 3, RadiusY = 3, Fill = new SolidColorBrush(colours[i]) }, i % 2 * (size - half), i / 2 * (size - half))); return c;
        }
        // The shop's logo and name, in a height of 100.
        static StackPanel Sign(Style s, double k)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; var ink = new SolidColorBrush(s.Ink);
            if (Icon(s) != null) { var l = Logo(s, 66 * k); l.Margin = new Thickness(0, 0, 16 * k, 0); row.Children.Add(l); }
            var w = Ui.T(s.Word.Length > 3 ? string.Join("\u2009", s.Word.ToCharArray()) : s.Word, 56 * k, ink, true); w.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(w);
            if (s.Line != null)
            {
                bool boxed = s.Word == "PC"; var l = Ui.T(s.Line, (boxed ? 30 : 40) * k, boxed ? Brushes.White : ink, boxed); l.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(new Border { Child = l, Background = boxed ? ink : null, CornerRadius = new CornerRadius(5 * k), Padding = boxed ? new Thickness(12 * k, 3 * k, 12 * k, 4 * k) : new Thickness(), Margin = new Thickness((boxed ? 16 : s.Line[0] == '.' ? 1 : 12) * k, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            }
            return row;
        }

        public const double Top = .086;
        public static BitmapSource Front(Game g, BitmapSource art)
        {
            var s = styles[g.Platform]; const int w = 768, h = 1104; double top = Math.Round(h * Top); var all = new DockPanel { Background = Brushes.Black };
            var row = new DockPanel { LastChildFill = false, Margin = new Thickness(26, 0, 26, 0) }; row.Children.Add(Sign(s, .96));
            if (s.Word == "PC") { var p = Panes(54); DockPanel.SetDock(p, Dock.Right); row.Children.Add(p); }
            else { var pc = new Border { Child = Ui.T("PC", 32, new SolidColorBrush(s.Ink), true), BorderBrush = new SolidColorBrush(s.Ink), BorderThickness = new Thickness(3), CornerRadius = new CornerRadius(7), Padding = new Thickness(12, 2, 12, 3), VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(pc, Dock.Right); row.Children.Add(pc); }
            var band = new Border { Height = top, Background = Band(s), BorderBrush = new SolidColorBrush(s.Rule), BorderThickness = new Thickness(0, 0, 0, 5), Child = row }; DockPanel.SetDock(band, Dock.Top); all.Children.Add(band);
            if (art == null) all.Children.Add(Blank(g, s));
            else
            {
                // Up to 6% of stretch is invisible and keeps titles near the edges whole; past that, trim.
                double want = w / (h - top), have = (double)art.PixelWidth / art.PixelHeight, slack = Math.Max(1 / 1.06, Math.Min(1.06, want / have)), u = 1, v = 1; have *= slack; if (have > want) u = want / have; else v = have / want;
                all.Children.Add(new Border { Background = new ImageBrush(art) { Stretch = Stretch.Fill, Viewbox = new Rect((1 - u) / 2, (1 - v) / 2, u, v) } });
            }
            return (BitmapSource)CaseView.Picture(all, w, h).ImageSource;
        }
        // Without a cover: the shop's colours, its logo as a watermark, and the title.
        static FrameworkElement Blank(Game g, Style s)
        {
            var all = new Grid { Background = Ui.V(Ps2Box.Times(s.Body, 1.7), Ps2Box.Times(s.Body, .45)), ClipToBounds = true }; UIElement mark = Icon(s) != null ? Logo(s, 620) : s.Word == "PC" ? Panes(480) : new Grid();
            mark.Opacity = .13; ((FrameworkElement)mark).HorizontalAlignment = HorizontalAlignment.Center; ((FrameworkElement)mark).VerticalAlignment = VerticalAlignment.Center; all.Children.Add(mark);
            var t = Ui.T(g.Title, 84, Brushes.White, true); t.TextWrapping = TextWrapping.Wrap; t.TextAlignment = TextAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(50); all.Children.Add(t); return all;
        }

        public static FrameworkElement Spine(Game g, BitmapSource b)
        {
            var s = styles[g.Platform]; var c = b == null ? s.Body : Ps2Box.Tint(b); var row = new DockPanel();
            var sign = Sign(s, .74); sign.Margin = new Thickness(24, 0, 20, 0); var band = new Border { Background = Band(s), BorderBrush = new SolidColorBrush(s.Rule), BorderThickness = new Thickness(0, 0, 5, 0), Child = sign }; DockPanel.SetDock(band, Dock.Left); row.Children.Add(band);
            var tail = s.Word == "PC" ? Panes(38) : Ui.T("PC", 34, Brushes.White, true); ((FrameworkElement)tail).VerticalAlignment = VerticalAlignment.Center; ((FrameworkElement)tail).Margin = new Thickness(14, 0, 26, 0); DockPanel.SetDock(tail, Dock.Right); row.Children.Add(tail);
            var t = Ui.T(g.Title, 54, Brushes.White, true); t.TextTrimming = TextTrimming.None; row.Children.Add(new Viewbox { Child = t, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(24, 0, 8, 0) });
            return new Border { Width = 1000, Height = 100, Background = Ui.V(Ps2Box.Times(c, 1.15), Ps2Box.Times(c, .8)), Child = row, LayoutTransform = new RotateTransform(90) };
        }

        public static FrameworkElement Back(Game g, BitmapSource b)
        {
            var s = styles[g.Platform]; var mark = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; var sign = Sign(s, .8); sign.HorizontalAlignment = HorizontalAlignment.Left; mark.Children.Add(sign);
            var n = Ui.T(g.SteamId != null ? "App " + g.SteamId + "   Windows PC" : "Windows PC", 24, new SolidColorBrush(s.Ink)); n.Opacity = .8; n.Margin = new Thickness(4, 4, 0, 0); mark.Children.Add(n);
            return Ps2Box.Sheet(g, b, b == null ? s.Body : Ps2Box.Tint(b), mark, Band(s), g.Boxed ? .02 : Top + .012);
        }
    }
}
