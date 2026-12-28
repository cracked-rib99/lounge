using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Lounge
{
    // What stands left and right of a 4:3 picture on a wide screen: art for each console, kept dark so it does not shine in a dark room or draw the eye from the game.
    static class Sides
    {
        static string made; static BitmapSource[] last;
        static Color C(int v, int a = 255) { return Color.FromArgb((byte)a, (byte)(v >> 16), (byte)(v >> 8), (byte)v); }
        // w and h are in the 1080-high layout; k is how many pixels of the screen one unit has.
        public static BitmapSource[] For(string platform, double w, double h, double k)
        {
            string key = platform + "|" + Math.Round(w) + "|" + Math.Round(h) + "|" + k.ToString("0.###"); if (key == made) return last; last = new[] { Render(platform, w, h, k, false), Render(platform, w, h, k, true) }; made = key; return last;
        }
        static BitmapSource Render(string platform, double w, double h, double k, bool right)
        {
            int x = Math.Max(1, (int)Math.Round(w * k)), y = Math.Max(1, (int)Math.Round(h * k)); var l = Look.For(platform); var v = new DrawingVisual();
            using (var d = v.RenderOpen())
            {
                d.PushTransform(new ScaleTransform(x / w, y / h)); d.PushClip(new RectangleGeometry(new Rect(0, 0, w, h))); Func<Color, double, Color> dark = (c, t) => Look.Mix(c, Colors.Black, t, 255); var all = new Rect(0, 0, w, h);
                d.DrawRectangle(new LinearGradientBrush(dark(l.Back[0], .66), dark(l.Back[2], .5), 90), null, all);
                // The art is laid out 240 wide and 1080 high, and grows with a wider border.
                double z = Math.Min(h / 1080, Math.Max(1, w / 240)); double wide = w / z; d.PushTransform(new ScaleTransform(z, z)); d.PushTransform(new TranslateTransform(wide / 2, (h / z - 1080) / 2)); d.PushOpacity(.62); Draw(platform, new Brushwork(d), right, wide / 2 + 2); d.Pop(); d.Pop(); d.Pop();
                // Darker towards the picture, with a thin line of the console's colour beside it.
                var shade = new LinearGradientBrush { StartPoint = new Point(right ? 1 : 0, 0), EndPoint = new Point(right ? 0 : 1, 0) }; shade.GradientStops.Add(new GradientStop(C(0, 70), 0)); shade.GradientStops.Add(new GradientStop(C(0, 0), .4)); shade.GradientStops.Add(new GradientStop(C(0, 20), .72)); shade.GradientStops.Add(new GradientStop(C(0, 215), 1)); d.DrawRectangle(shade, null, all);
                var line = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) }; var glow = l.Accent; line.GradientStops.Add(new GradientStop(Color.FromArgb(0, glow.R, glow.G, glow.B), 0)); line.GradientStops.Add(new GradientStop(Color.FromArgb(105, glow.R, glow.G, glow.B), .5)); line.GradientStops.Add(new GradientStop(Color.FromArgb(0, glow.R, glow.G, glow.B), 1)); d.DrawRectangle(line, null, new Rect(right ? 0 : w - 2, 0, 2, h));
            }
            var b = new RenderTargetBitmap(x, y, 96, 96, PixelFormats.Pbgra32); b.Render(v);
            // A trace of grain: dark colours that run into each other would show steps otherwise.
            var p = new byte[x * y * 4]; b.CopyPixels(p, x * 4, 0); var r = new Random(4); for (int i = 0; i < p.Length; i += 4) { int n = r.Next(-2, 3); for (int c = 0; c < 3; c++) { int q = p[i + c] + n; p[i + c] = (byte)(q < 0 ? 0 : q > 255 ? 255 : q); } p[i + 3] = 255; }
            var s = BitmapSource.Create(x, y, 96, 96, PixelFormats.Bgr32, null, p, x * 4); s.Freeze(); return s;
        }

        // x runs from -e to e, y from 0 to 1080; m turns the drawing round for the right-hand side.
        static void Draw(string platform, Brushwork p, bool right, double e)
        {
            int m = right ? -1 : 1; Action<double, double, double, double, Color> bar = (x, y, w, h, c) => p.Bar(right ? -x - w : x, y, w, h, c);
            switch (platform)
            {
                case "NES":         // the pad, stood on its end
                    for (double y = 0; y < 230; y += 18) { p.Bar(-e, y, 2 * e, 8, C(0, 120)); p.Bar(-e, y + 8, 2 * e, 1.5, C(0xFFFFFF, 26)); } for (double y = 860; y < 1080; y += 18) { p.Bar(-e, y, 2 * e, 8, C(0, 120)); p.Bar(-e, y + 8, 2 * e, 1.5, C(0xFFFFFF, 26)); }
                    p.Bar(-e, 236, 2 * e, 6, C(0xD02818)); p.Bar(-e, 848, 2 * e, 6, C(0xD02818)); p.Plate(176, 470, 8, C(0x1A1A1D), 0, 545); p.Bar(-88, 318, 176, 3, C(0xFFFFFF, 30));
                    if (!right) { p.Cross(0, 470, 58, C(0x48484E)); p.Round(0, 470, 13, C(0x303035)); p.Plate(104, 24, 12, C(0x3A3A3F), 0, 640); p.Plate(104, 24, 12, C(0x3A3A3F), 0, 690); }
                    else foreach (var y in new[] { 450.0, 620 }) { p.Plate(112, 112, 10, C(0x3A3A3F), 0, y); p.Jewel(0, y, 42, C(0xC81E14)); }
                    var dots = new Random(right ? 5 : 9); for (int i = 0; i < 26; i++) p.Bar(-e + dots.Next((int)(2 * e / 12)) * 12, 262 + dots.Next(4) * 12, 12, 12, C(dots.Next(3) == 0 ? 0xE0301E : 0x8A8A92, 60)); break;
                case "Super Nintendo":
                    p.Fog(m * -40, 540, 420, C(0x8F84D6, 120)); for (int i = 0; i < 5; i++) p.Arc(m * 330, 540, 300 + i * 34, 9 - i, C(0xB9AEF4, 80 - i * 13), right ? -90 : 90, 180);
                    if (!right) { p.Round(0, 540, 92, C(0x2A2546)); p.Ring(0, 540, 92, 3, C(0xB9AEF4, 90)); p.Cross(0, 540, 62, C(0x5D5684)); p.Round(0, 540, 14, C(0x46406A)); }
                    else { p.Round(0, 540, 104, C(0x2A2546)); p.Ring(0, 540, 104, 3, C(0xB9AEF4, 90)); p.Jewel(0, 482, 31, C(0x3C6BD8)); p.Jewel(58, 540, 31, C(0xD8342E)); p.Jewel(-58, 540, 31, C(0x2E9E52)); p.Jewel(0, 598, 31, C(0xE9BE2C)); }
                    foreach (var o in new[] { new Point(-50, 170), new Point(44, 262), new Point(38, 830), new Point(-46, 930) }) p.Disc(m * o.X, o.Y, 34, C(new[] { 0x3C6BD8, 0xD8342E, 0x2E9E52, 0xE9BE2C }[((int)o.Y / 90) % 4], 110)); break;
                case "Nintendo 64":
                    p.Fog(m * 60, 240, 330, C(0x4A66D8, 130)); p.Fog(m * -70, 850, 330, C(0xC63A34, 100)); int[] four = { 0xE23A2E, 0x2F6BE0, 0x2FA84C, 0xF2C230 };
                    var at = new[] { new[] { -34.0, 130, 44 }, new[] { 46.0, 300, 62 }, new[] { -30.0, 520, 86 }, new[] { 52.0, 740, 54 }, new[] { -36.0, 930, 68 } }; for (int i = 0; i < 5; i++) { int n = i + (right ? 2 : 0); p.Cube(m * at[i][0], at[i][1], at[i][2], .35 + n * .19 % 1.1, .32 + i * .07, C(four[n % 4]), C(four[(n + 1) % 4]), C(four[(n + 3) % 4]), C(four[(n + 2) % 4])); } break;
                case "GameCube":
                    for (double x = 0; x < e; x += 60) { p.Bar(x, 0, 1.5, 1080, C(0xB8AEFF, 30)); p.Bar(-x, 0, 1.5, 1080, C(0xB8AEFF, 30)); } for (double y = 0; y < 1080; y += 60) p.Bar(-e, y, 2 * e, 1.5, C(0xB8AEFF, 30)); p.Fog(m * 20, 540, 400, C(0x8A7CF0, 130));
                    p.Cube(0, 540, 92, right ? -.62 + Math.PI / 2 : .62, .52, C(0x6A5CD8), C(0x4C3EB0), C(0x8F82F0), C(0x3E3298)); foreach (var o in new[] { new[] { -44.0, 170, 40 }, new[] { 50.0, 300, 30 }, new[] { 48.0, 790, 36 }, new[] { -38.0, 930, 50 } }) p.Cube(m * o[0], o[1], o[2], .5 + o[1] / 700, .5, C(0x9A8CF0, 170), C(0x9A8CF0, 170), C(0x9A8CF0, 170), C(0x9A8CF0, 170), true); break;
                case "PlayStation":
                    p.Fog(0, right ? 760 : 320, 420, C(0xD8DAE4, 60)); var rnd = new Random(right ? 21 : 12); for (int i = 0; i < 34; i++) p.Shape(rnd.Next(4), -e + rnd.NextDouble() * 2 * e, rnd.Next(1080), 10 + rnd.Next(12), C(0xFFFFFF, 26), 2.5);
                    Action<int, double, int> big = (kind, y, c) => { p.Round(0, y, 82, C(0x15161A)); p.Ring(0, y, 82, 2.5, C(0xFFFFFF, 44)); p.Shape(kind, 0, kind == 0 ? y + 6 : y, 42, C(c, 70), 17); p.Shape(kind, 0, kind == 0 ? y + 6 : y, 42, C(c), 6); }; if (!right) { big(0, 360, 0x3AC4A6); big(3, 720, 0xE892C4); } else { big(1, 360, 0xE86256); big(2, 720, 0x809CEC); } break;
                case "PlayStation 2":
                    p.Fog(m * -20, 760, 460, C(0x2F62F0, 170)); var tall = new Random(right ? 7 : 3); for (double x = -e; x < e; x += 17) { double t = 170 + tall.NextDouble() * tall.NextDouble() * 760; for (int i = 0; i < 12; i++) p.Bar(x, 1080 - t + i * t / 12, 13, t / 12 + .5, C(0x5FA0FF, 150 - i * 11)); p.Bar(x, 1080 - t, 13, 2.5, C(0xC8E0FF, 210)); }
                    foreach (var o in new[] { new Point(-46, 150), new Point(38, 250), new Point(-10, 400) }) { p.Fog(m * o.X, o.Y, 74, C(0x9FD0FF, 190)); p.Round(m * o.X, o.Y, 6, C(0xE4F2FF)); } p.Cube(m * 44, 96, 26, .6, .5, C(0x9CC4FF, 130), C(0x9CC4FF, 130), C(0x9CC4FF, 130), C(0x9CC4FF, 130), true); p.Cube(m * -56, 330, 20, 1, .4, C(0x9CC4FF, 130), C(0x9CC4FF, 130), C(0x9CC4FF, 130), C(0x9CC4FF, 130), true); break;
                case "Sega Genesis":        // the round plate of the console, over a blue grid
                    p.Fog(0, 660, 330, C(0x2F7CF0, 150)); for (int i = 0; i < 12; i++) { double t = i / 11.0; p.Bar(-e, 660 + 420 * t * t, 2 * e, 1.5 + 2 * t, C(0x2F7CF0, (int)(70 + 130 * t))); } for (int i = 0; i < 10; i++) for (int j = 0; j < 42; j++) { double t = j / 42.0, x = m * (e + 90 - i * 46 * (1 + 2.6 * t)); if (Math.Abs(x) < e) p.Bar(x, 660 + 420 * t, 2, 11, C(0x2F7CF0, (int)(80 + 110 * t))); } p.Bar(-e, 657, 2 * e, 4, C(0x9FD0FF, 210));
                    for (int i = 0; i < 6; i++) p.Ring(m * -e, 300, 120 + i * 17, i == 0 ? 5 : 2, i == 0 ? C(0xD8242E) : C(0xFFFFFF, 44)); p.Bar(-e, 74, 2 * e, 4, C(0xD8242E)); p.Bar(-e, 84, 2 * e, 3, C(0xC9A63A)); for (int i = 0; i < 3; i++) { double x = m * (-58 + i * 58), y = 560 - i * 24; p.Jewel(x, y, 25, C(0x34343C)); p.Ring(x, y, 27, 3, C(0xD8242E)); } break;
                case "Xbox":
                    p.Fog(0, 540, 460, C(0x7FC41E, 150)); var cell = new Random(right ? 8 : 2); for (int i = 0; i < 40; i++) { double x = -e + cell.NextDouble() * 2 * e, y = cell.Next(1080), r = 10 + cell.Next(34); p.Ring(x, y, r, 2, C(0xA0E220, 34)); p.Round(x, y, r * .3, C(0xA0E220, 26)); }
                    for (int i = 0; i < 6; i++) p.Arc(m * -(e + 60), 540, 190 + i * 36, 12 - i * 1.6, C(0xA0E220, 200 - i * 30), right ? 125 + i * 4 : -55 + i * 4, 110 - i * 8); p.Jewel(m * -(e - 34), 540, 62, C(0x7FC41E)); p.Ring(m * -(e - 34), 540, 74, 4, C(0xC8F060, 170)); foreach (var y in new[] { 120.0, 960 }) { p.Bar(-e, y, 2 * e, 2, C(0xA0E220, 110)); p.Round(m * 40, y + 1, 7, C(0xC8F060, 190)); p.Bar(-e, y + 9, 2 * e, 1.5, C(0xA0E220, 50)); } break;
            }
        }
    }
}
