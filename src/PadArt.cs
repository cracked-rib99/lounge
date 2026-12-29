using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Lounge
{
    // A photo of a console's controller with one of its buttons lit. The photos in pads\ are by Evan-Amos, given to the public domain on Wikimedia Commons: colours as JPEG, outline as a grey PNG.
    // Where each button is stands in pixels of its photo. Buttons that the photo doesn't show, such as triggers, get a small sign at their place.
    class PadArt : FrameworkElement
    {
        const int B = 0, Y = 1, Select = 2, Start = 3, A = 8, X = 9, L = 10, R = 11, L2 = 12, R2 = 13, L3 = 14, R3 = 15;
        class Spot { public int Id; public double X, Y, W, H, Turn; public string Sign; }
        class Pad { public readonly string File; public readonly Spot[] Spots; public BitmapSource Photo; public Pad(string file, params Spot[] spots) { File = file; Spots = spots; } }
        static Spot O(int id, double x, double y, double r) { return new Spot { Id = id, X = x, Y = y, W = r * 2, H = r * 2 }; }
        static Spot P(int id, double x, double y, double w, double h, double turn, string sign = null) { return new Spot { Id = id, X = x, Y = y, W = w, H = h, Turn = turn, Sign = sign }; }
        static readonly Dictionary<string, Pad> pads = new Dictionary<string, Pad>
        {
            { "NES", new Pad("nes", P(Select, 485, 448, 102, 46, 0), P(Start, 640, 448, 102, 46, 0), O(B, 851, 448, 58), O(A, 1006, 448, 58)) },
            { "Super Nintendo", new Pad("snes", P(Select, 424, 337, 104, 49, -30), P(Start, 543, 366, 104, 49, -30), O(X, 873, 322, 47), O(A, 954, 429, 47), O(Y, 742, 377, 47), O(B, 821, 486, 47), P(L, 258, 23, 146, 52, 0, "L"), P(R, 980, 181, 146, 52, 14, "R")) },
            { "Sega Genesis", new Pad("genesis", P(Start, 598, 346, 109, 51, 5), O(L, 772, 376, 45), O(X, 890, 366, 45), O(R, 1011, 366, 45), O(Y, 761, 512, 54), O(B, 886, 476, 54), O(A, 1024, 474, 54), P(Select, 1060, 259, 141, 54, 24, "MODE")) },
            { "Nintendo 64", new Pad("n64", O(Start, 622, 446, 44), O(B, 942, 529, 49), O(Y, 853, 440, 49), O(R2, 1030, 368, 99), P(L, 165, 157, 157, 59, -10, "L"), P(R, 1092, 157, 157, 59, 10, "R"), P(L2, 628, 1050, 118, 59, 0, "Z")) },
            { "GameCube", new Pad("gamecube", O(A, 950, 347, 70), O(B, 811, 358, 45), P(Y, 988, 249, 129, 75, 15), P(X, 1069, 367, 125, 79, -68), O(Start, 682, 283, 29), P(R, 1135, 270, 150, 50, 51), P(L2, 383, 18, 150, 57, 0, "L"), P(R2, 1201, 437, 107, 57, 72, "R")) },
            { "PlayStation", new Pad("ps1", O(X, 1032, 298, 46), O(A, 1084, 382, 46), O(B, 946, 431, 46), O(Y, 893, 333, 46), P(Select, 572, 266, 70, 46, 12), P(Start, 763, 317, 70, 49, 15), O(L3, 418, 326, 88), O(R3, 737, 414, 84), P(L2, 453, 14, 116, 49, 8, "L2"), P(L, 453, 77, 116, 49, 8, "L1"), P(R2, 1098, 179, 116, 49, 14, "R2"), P(R, 1095, 242, 116, 49, 14, "R1")) },
            { "PlayStation 2", new Pad("ps2", O(X, 1032, 317, 46), O(A, 1086, 406, 46), O(B, 951, 450, 46), O(Y, 900, 352, 46), P(Select, 572, 280, 70, 46, 12), P(Start, 767, 331, 70, 49, 15), O(L3, 418, 341, 86), O(R3, 735, 433, 82), P(L2, 474, 22, 116, 49, 8, "L2"), P(L, 474, 85, 116, 49, 8, "L1"), P(R2, 1109, 194, 116, 49, 14, "R2"), P(R, 1109, 257, 116, 49, 14, "R1")) },
            { "PSP", new Pad("psp", O(X, 1073, 303, 41), O(A, 1132, 384, 41), O(B, 1044, 446, 41), O(Y, 987, 362, 41), P(Select, 787, 587, 75, 43, 10), P(Start, 867, 602, 75, 43, 10), P(L, 195, 15, 132, 50, 6, "L"), P(R, 1128, 169, 132, 50, 14, "R")) },
            { "Xbox", new Pad("xbox", O(B, 985, 447, 48), O(A, 1099, 395, 48), O(Y, 919, 338, 48), O(X, 1037, 287, 48), O(L, 957, 596, 48), O(R, 1066, 559, 48), O(L3, 370, 170, 85), O(R3, 790, 460, 83), O(Select, 220, 307, 29), O(Start, 261, 382, 35), P(L2, 311, 67, 136, 55, -28, "L"), P(R2, 1107, 176, 136, 55, 38, "R")) },
        };

        public static bool Has(string platform) { return pads.ContainsKey(platform); }
        Pad pad; int lit = -1; public PadArt() { Width = 1000; Height = 740; IsHitTestVisible = false; RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality); }
        public void Show(string platform, int button) { Pad p; pads.TryGetValue(platform, out p); if (p == pad && button == lit) return; pad = p; lit = button; if (p != null && p.Photo == null) try { p.Photo = Load(p.File); } catch (Exception e) { Store.Log("Controller photo: " + e.Message); } InvalidateVisual(); }

        static BitmapSource Part(string name, PixelFormat f) { using (var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) return new FormatConvertedBitmap(BitmapDecoder.Create(s, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0], f, null, 0); }
        static BitmapSource Load(string file)
        {
            var c = Part(file + ".jpg", PixelFormats.Bgra32); var m = Part(file + ".png", PixelFormats.Gray8); int w = c.PixelWidth, h = c.PixelHeight; var p = new byte[w * h * 4]; var a = new byte[w * h]; c.CopyPixels(p, w * 4, 0); m.CopyPixels(a, w, 0);
            for (int i = 0; i < a.Length; i++) p[i * 4 + 3] = a[i]; var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, p, w * 4); b.Freeze(); return b;
        }

        static readonly Typeface face = new Typeface(Ui.Text, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        static Brush S(Color c, double a = 1) { var b = new SolidColorBrush(Color.FromArgb((byte)(a * 255), c.R, c.G, c.B)); b.Freeze(); return b; }
        protected override void OnRender(DrawingContext d)
        {
            if (pad == null || pad.Photo == null) return; double w = pad.Photo.PixelWidth, h = pad.Photo.PixelHeight, k = Math.Min((Width - 70) / w, (Height - 50) / h), left = (Width - w * k) / 2, top = (Height - h * k) / 2 + 8; Color glow = Look.Now.Glow;
            // A light behind it, so that a black controller stands out from a dark menu.
            var back = new RadialGradientBrush { GradientStops = { new GradientStop(Color.FromArgb(120, glow.R, glow.G, glow.B), 0), new GradientStop(Color.FromArgb(70, glow.R, glow.G, glow.B), .55), new GradientStop(Color.FromArgb(0, glow.R, glow.G, glow.B), 1) } }; back.Freeze(); d.DrawEllipse(back, null, new Point(Width / 2, Height / 2), Width / 2, Height / 2);
            d.DrawImage(pad.Photo, new Rect(left, top, w * k, h * k));
            foreach (var s in pad.Spots.OrderBy(s => s.Id == lit))
            {
                bool on = s.Id == lit; if (!on && s.Sign == null) continue; double sw = s.W * k, sh = s.H * k, x = left + s.X * k, y = top + s.Y * k, grow = on && s.Sign == null ? 5 : 0; var r = new Rect(x - sw / 2 - grow, y - sh / 2 - grow, sw + 2 * grow, sh + 2 * grow); double round = Math.Min(r.Width, r.Height) / 2;
                d.PushTransform(new RotateTransform(s.Turn, x, y));
                if (on) foreach (var ring in new[] { 34, 22, 13 }) d.DrawRoundedRectangle(null, new Pen(S(glow, .28), ring), r, round, round);
                if (s.Sign != null) { d.DrawRoundedRectangle(S(on ? glow : Color.FromRgb(20, 20, 26), on ? 1 : .82), on ? null : new Pen(S(Colors.White, .4), 2), r, round, round); var t = new FormattedText(s.Sign, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, 24, S(on ? Colors.Black : Colors.White, on ? .9 : .8), 1); d.DrawText(t, new Point(x - t.Width / 2, y - t.Height / 2)); }
                if (on) d.DrawRoundedRectangle(null, new Pen(Brushes.White, 5), r, round, round); d.Pop();
            }
        }
    }

    // The photo in a frame with the button's name under it, beside a list of buttons.
    class PadCard : Grid
    {
        readonly PadArt art = new PadArt(); readonly TextBlock name = Ui.T("", 34, null, true), what = Ui.T("", 25, Ui.Body); readonly Grid frame;
        public PadCard()
        {
            var all = new StackPanel { Margin = new Thickness(40, 30, 40, 34) }; all.Children.Add(new Viewbox { Child = art, Stretch = Stretch.Uniform }); foreach (var t in new[] { name, what }) { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 6, 0, 0); all.Children.Add(t); }
            frame = Ui.Panel(all, 38); ((Border)frame.Children[1]).Background = Ui.Sheet; Children.Add(frame); IsHitTestVisible = false;
        }
        public void Corners() { Ui.Corners(frame, 38); }
        // now: the name of the button that does it, "" for none, null while waiting for a press.
        public void Show(Player.Unit u, Player.Press b, string now, string rest = null)
        {
            art.Show(u.Platform, b == null ? -1 : b.Id); name.Text = b == null ? u.Platform + " controller" : b.Text;
            what.Text = b == null ? rest ?? (u.Stick ? "The D-pad and the sticks stay as they are" : "The D-pad and the left stick always steer") : now == null ? "Press a button on your controller" : now == "" || now == "None" ? "No button does this" : "On your controller: " + now;
        }
    }
}
