using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Lounge
{
    // The orb: a glowing yellow core with a crossed crease, inside a lumpy shell of green glass.
    // The core is drawn once. The shell is a loop of frames, computed at start and blended while playing.
    class Orb : Canvas
    {
        const double Size = 400;                       // core diameter at scale 1
        const int C = 760, N = 560, Frames = 40; const double Extent = 2, Loop = 11;   // shell picture spans +-2 core radii; seconds per loop
        readonly WriteableBitmap shell = new WriteableBitmap(N, N, 96, 96, PixelFormats.Pbgra32, null);
        readonly int[][] frames = new int[Frames][]; readonly int[] mix = new int[N * N];
        readonly Beat timer;
        readonly ScaleTransform zoom = new ScaleTransform(1, 1), beat = new ScaleTransform(1, 1), wave = new ScaleTransform(0, 0); readonly TranslateTransform move = new TranslateTransform(), sway = new TranslateTransform();
        readonly Ellipse halo, ring; readonly Image flare; double t; int ready;

        // Lobes of the shell: centre, radius, brightness, wobble phase. Units are core radii, y down.
        static readonly double[][] Lobes = {
            new[] { .02, .02, 1.20, .80, 0.0 }, new[] { -.20, -.42, 1.00, 1.05, 1.3 }, new[] { .62, -.74, .56, .85, 2.1 }, new[] { .98, -.30, .42, .95, 4.4 },
            new[] { 1.00, .34, .40, .95, 5.2 }, new[] { .66, .80, .46, .90, .7 }, new[] { -.06, .66, .84, 1.00, 2.8 }, new[] { -.80, .58, .48, .80, 3.7 } };
        // Fins: the part of the first circle that the second does not cover.
        static readonly double[][] Fins = {
            new[] { .42, 1.22, .66, .10, 1.10, .76, .34 }, new[] { .30, -1.30, .52, .62, -1.42, .58, .30 }, new[] { -1.20, -.62, .60, -1.12, -.30, .66, .30 }, new[] { -.95, .98, .55, -.70, .72, .60, .22 } };

        public Orb()
        {
            IsHitTestVisible = false; Width = Height = 0;
            var g = new RadialGradientBrush(); g.GradientStops.Add(new GradientStop(Color.FromArgb(200, 150, 222, 30), .2)); g.GradientStops.Add(new GradientStop(Color.FromArgb(84, 80, 170, 14), .5)); g.GradientStops.Add(new GradientStop(Color.FromArgb(0, 40, 120, 0), 1)); g.Freeze();
            halo = new Ellipse { Width = Size * 2.5, Height = Size * 2.5, Fill = g, Opacity = .7 };
            ring = new Ellipse { Width = Size * 3, Height = Size * 3, Stroke = Ui.B(255, 196, 248, 90), StrokeThickness = 7, RenderTransform = wave, RenderTransformOrigin = new Point(.5, .5), Opacity = 0 };
            var fl = new RadialGradientBrush(Color.FromArgb(255, 255, 255, 214), Color.FromArgb(0, 226, 236, 60)); fl.Freeze();
            var light = new Ellipse { Width = Size * 1.15, Height = Size * 1.15, Fill = fl }; flare = new Image();
            var core = new Canvas(); core.Children.Add(Pic(DrawCore(), Size)); core.RenderTransform = sway; glow = light; light.Opacity = 0; core.Children.Add(Ui.At(light, -light.Width / 2, -light.Height / 2));
            Children.Add(Ui.At(ring, -ring.Width / 2, -ring.Height / 2)); Children.Add(Ui.At(halo, -halo.Width / 2, -halo.Height / 2)); Children.Add(core); sign.RenderTransform = sway; Children.Add(sign); var flat = Pic(shell, Size * Extent); Children.Add(flat); blend = Blend.Make(); if (blend != null) { glass = new Rectangle { Width = Size * Extent, Height = Size * Extent, Fill = Brushes.Black, Effect = blend, Visibility = Visibility.Hidden }; Children.Add(Ui.At(glass, -Size * Extent / 2, -Size * Extent / 2)); }
            var tg = new TransformGroup(); tg.Children.Add(beat); tg.Children.Add(zoom); tg.Children.Add(move); RenderTransform = tg;
            frames[0] = DrawShell(0); ready = 1; Show(); timer = new Beat(60, dt => { t += dt; sign.Step(dt); Show(); });
            if (!Ui.NoAnim) Task.Run(() => { Parallel.For(1, Frames, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, i => frames[i] = DrawShell(i * 2 * Math.PI / Frames)); if (blend != null) { var all = frames.Select(f => { var b = BitmapSource.Create(N, N, 96, 96, PixelFormats.Pbgra32, null, f, N * 4); b.Freeze(); var p = new ImageBrush(b); p.Freeze(); return p; }).ToArray(); Dispatcher.BeginInvoke(new Action(() => { shells = all; Show(); glass.Visibility = Visibility.Visible; flat.Visibility = Visibility.Hidden; Array.Clear(frames, 1, Frames - 1); })); } ready = Frames; });
        }
        readonly Blend blend; readonly Rectangle glass; ImageBrush[] shells; int at = -1;
        readonly Ellipse glow; readonly Emblem sign = new Emblem();
        // Shows the sign for a choice inside the orb. Null: just the orb.
        public void Hold(string what, string picture = null) { sign.Show(what, picture); }
        static Image Pic(ImageSource s, double w) { var i = new Image { Source = s, Width = w, Height = w, Stretch = Stretch.Fill }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); return Ui.At(i, -w / 2, -w / 2); }

        public void MoveTo(double x, double y, double size, int ms = 620)
        {
            timer.Gap = .93 / (size > 200 ? 60 : 20);      // in the corner of a page its movement is hardly seen
            Ui.To(move, TranslateTransform.XProperty, x, ms); Ui.To(move, TranslateTransform.YProperty, y, ms);
            Ui.To(zoom, ScaleTransform.ScaleXProperty, size / Size, ms); Ui.To(zoom, ScaleTransform.ScaleYProperty, size / Size, ms);
        }
        // A surge when something is chosen: the core flashes and swells, and a wave runs outwards.
        public void Kick(bool big = false)
        {
            if (Ui.NoAnim) return;
            Ui.From(glow, OpacityProperty, big ? 1 : .75, 0, big ? 900 : 480); Ui.From(beat, ScaleTransform.ScaleXProperty, big ? 1.2 : 1.07, 1, 480); Ui.From(beat, ScaleTransform.ScaleYProperty, big ? 1.2 : 1.07, 1, 480);
            Ui.From(ring, OpacityProperty, big ? .9 : .5, 0, big ? 900 : 560); Ui.From(wave, ScaleTransform.ScaleXProperty, .35, big ? 1.9 : 1.05, big ? 900 : 560); Ui.From(wave, ScaleTransform.ScaleYProperty, .35, big ? 1.9 : 1.05, big ? 900 : 560);
        }
        public void Run(bool on) { if (on && !Ui.NoAnim) timer.Start(); else timer.Stop(); }

        void Show()
        {
            sway.X = Math.Sin(t * .55) * 5; sway.Y = Math.Sin(t * .8 + 1) * 4; halo.Opacity = .72 + .2 * Math.Sin(t * 1.5);
            if (shells != null)      // the graphics card blends
            {
                double f = t / Loop * Frames; int i = (int)f % Frames; if (i != at) { at = i; blend.A = shells[i]; blend.B = shells[(i + 1) % Frames]; } blend.K = f - Math.Floor(f); return;
            }
            int[] src = frames[0];
            if (ready == Frames && blend == null)
            {
                double f = t / Loop * Frames; int i = (int)f % Frames; uint k = (uint)((f - Math.Floor(f)) * 256), j = 256 - k; int[] a = frames[i], b = frames[(i + 1) % Frames];
                for (int p = 0; p < mix.Length; p++)
                {
                    uint x = (uint)a[p], y = (uint)b[p]; if ((x | y) == 0) { mix[p] = 0; continue; }
                    mix[p] = (int)(((x & 0xFF00FF) * j + (y & 0xFF00FF) * k >> 8 & 0xFF00FF) | ((x >> 8 & 0xFF00FF) * j + (y >> 8 & 0xFF00FF) * k & 0xFF00FF00));
                }
                src = mix;
            }
            shell.WritePixels(new Int32Rect(0, 0, N, N), src, N * 4, 0);
        }

        static double Step(double a, double b, double v) { v = Math.Max(0, Math.Min(1, (v - a) / (b - a))); return v * v * (3 - 2 * v); }
        static int Pack(double r, double g, double b, double a)
        {
            a = Math.Max(0, Math.Min(1, a)); Func<double, int> q = v => (int)(Math.Max(0, Math.Min(1, v)) * a * 255); return (int)(a * 255) << 24 | q(r) << 16 | q(g) << 8 | q(b);
        }

        static BitmapSource DrawCore()
        {
            var px = new int[C * C];
            double[][] tips = { new[] { -.62, -.50 }, new[] { .60, -.52 }, new[] { -.52, .60 }, new[] { .56, .58 } };
            Parallel.For(0, C, row =>
            {
                for (int col = 0; col < C; col++)
                {
                    double x = (col + .5) / C * 2 - 1, y = (row + .5) / C * 2 - 1, r = Math.Sqrt(x * x + y * y); if (r > 1) continue;
                    double nz = Math.Sqrt(1 - r * r), heat = 1 - Math.Sqrt(x * x * .9 + (y - .22) * (y - .22)) / 1.22, v = Math.Max(0, heat) * (.72 + .28 * nz);
                    // crease: four tapering arms, each a bevel with a lit and a shaded side
                    double shade = 1, lift = 0;
                    foreach (var tip in tips)
                    {
                        double len = Math.Sqrt(tip[0] * tip[0] + tip[1] * tip[1]), ux = tip[0] / len, uy = tip[1] / len, s = (x * ux + (y - .02) * uy) / len; if (s < 0 || s > 1.05) continue;
                        double d = -x * uy + (y - .02) * ux - .022 * Math.Sin(s * Math.PI) * Math.Sign(tip[0] * tip[1]), w = .20 * Math.Pow(Math.Max(0, 1 - s), 1.25) + .005, e = Math.Abs(d) / w;
                        double inside = 1 - Step(.86, 1.08, e), up = d * ux > 0 ? 1 : -1;            // which side faces the light
                        shade *= 1 - inside * (up > 0 ? .20 : .46) - .22 * Math.Exp(-Math.Pow((e - 1.05) * 3.2, 2)); lift += inside * (up > 0 ? .08 * (1 - e) : 0) + .10 * Math.Exp(-Math.Pow(d / .012, 2)) * inside;
                    }
                    double grain = .005 * Math.Sin(x * 31 + 4 * Math.Sin(y * 17)) * Math.Sin(y * 27 + 3 * Math.Sin(x * 13));
                    v = Math.Max(0, v * shade + lift + grain);   // below zero the powers below are not numbers
                    double spec = Math.Exp(-((x + .27) * (x + .27) + (y + .42) * (y + .42)) * 900) * .9 + Math.Exp(-((x + .27) * (x + .27) + (y + .42) * (y + .42)) * 60) * .16;
                    double red = .06 + 1.10 * Math.Pow(v, .95) + spec, green = .20 + .88 * Math.Pow(v, .62) + spec, blue = .02 + .42 * Math.Pow(v, 2.4) + spec * .8;
                    px[row * C + col] = Pack(red, green, blue, Step(1, .80, r));
                }
            });
            var b = BitmapSource.Create(C, C, 96, 96, PixelFormats.Pbgra32, null, px, C * 4); b.Freeze(); return b;
        }

        static int[] DrawShell(double phase)
        {
            var px = new int[N * N]; double pixel = 2 * Extent / N; int n = Lobes.Length; var cx = new double[n]; var cy = new double[n];
            for (int i = 0; i < n; i++) { double p = Lobes[i][4]; cx[i] = Lobes[i][0] + .045 * Math.Sin(phase + p); cy[i] = Lobes[i][1] + .045 * Math.Cos(phase + p * 1.7); }
            for (int row = 0; row < N; row++)
                for (int col = 0; col < N; col++)
                {
                    double x = (col + .5) * pixel - Extent, y = (row + .5) * pixel - Extent, open = 1, white = 0, body = 0, edge = 0;
                    for (int i = 0; i < n; i++)
                    {
                        double dx = x - cx[i], dy = y - cy[i], R = Lobes[i][2] * 1.12, q = dx * dx + dy * dy; if (q > R * R) continue;
                        double th = Math.Atan2(dy, dx), p = Lobes[i][4]; R = Lobes[i][2] * (1 + .045 * Math.Sin(2 * th + p + phase) + .032 * Math.Sin(3 * th - p * 2 - phase) + .014 * Math.Sin(5 * th + p + 2 * phase));
                        double d = Math.Sqrt(q) / R; if (d >= 1) continue;
                        double nz = Math.Sqrt(1 - d * d), f = 1 - nz, aa = Math.Min(1, (1 - d) * R / (pixel * 1.6)), rim = f * f * f * aa * Lobes[i][3];
                        double lit = .55 + .45 * (-dx * .5 - dy * .8) / R;                           // light comes from above left
                        edge += rim * (.55 + .7 * lit); body = 1 - (1 - body) * (1 - (.26 + .46 * f) * aa * Lobes[i][3]);
                        double hx = dx / R + .42, hy = dy / R + .52; white += Math.Exp(-(hx * hx * 26 + hy * hy * 60)) * .20 * Lobes[i][3];
                    }
                    double fin = 0;
                    foreach (var k in Fins)
                    {
                        double wob = .05 * Math.Sin(phase + k[0] * 3), a = Math.Sqrt((x - k[0] - wob) * (x - k[0] - wob) + (y - k[1]) * (y - k[1])) / k[2], b = Math.Sqrt((x - k[3] - wob * .4) * (x - k[3] - wob * .4) + (y - k[4]) * (y - k[4])) / k[5];
                        if (a < 1 && b > 1) fin = Math.Max(fin, k[6] * Math.Min(1, (1 - a) * 14) * Math.Min(1, (b - 1) * 14) * (.55 + .45 * a * a * a));
                    }
                    double rr = Math.Sqrt(x * x + y * y), arc = .30 * Math.Exp(-Math.Pow((rr - 1.52) / .012, 2)) + .10 * Math.Exp(-Math.Pow((rr - 1.44) / .05, 2)); arc *= .45 + .55 * Math.Sin(Math.Atan2(y, x) * 1.0 + phase) * Math.Sin(Math.Atan2(y, x) * 1.0 + phase);
                    // the glass parts over the front of the core, lower down than its middle, so the hood stays over the top
                    double hole = Math.Sqrt(x * x * 1.02 + (y - .20) * (y - .20)); open = .04 + .96 * Step(.66, 1.10, hole);
                    double al = Math.Min(1, (body * .85 + edge * .9) * open + white * open), g = Math.Min(1, .30 + .22 * body + edge * .95 + white);
                    double yel = Step(1.25, .8, rr) * .35;
                    double cr = (.10 + .55 * edge + yel * g) * al, cg = g * al, cb = (.05 + .32 * edge) * al, extra = fin + arc;
                    double ta = 1 - (1 - al) * (1 - Math.Min(1, extra)); if (ta < .004) continue;
                    cr += extra * .20 * (1 - al); cg += extra * .74 * (1 - al); cb += extra * .12 * (1 - al);
                    px[row * N + col] = Pack(cr / ta, cg / ta, cb / ta, ta);
                }
            return px;
        }
    }

    // A small glass eye beside each choice. It lights up with the selection.
    class Pod : Canvas
    {
        readonly Ellipse fire, eye; public const double D = 78;
        public Pod()
        {
            IsHitTestVisible = false; Func<double, double, double, double, Brush, Ellipse> e = (cx, cy, w, h, b) => { var x = new Ellipse { Width = w, Height = h, Fill = b }; Children.Add(Ui.At(x, cx - w / 2, cy - h / 2)); return x; };
            var glass = new RadialGradientBrush { GradientOrigin = new Point(.4, .36) }; glass.GradientStops.Add(new GradientStop(Color.FromArgb(235, 4, 20, 0), .1)); glass.GradientStops.Add(new GradientStop(Color.FromArgb(225, 18, 64, 6), .62)); glass.GradientStops.Add(new GradientStop(Color.FromArgb(235, 64, 176, 34), .88)); glass.GradientStops.Add(new GradientStop(Color.FromArgb(245, 168, 250, 110), 1)); glass.Freeze();
            e(-3, 4, D * 1.12, D * 1.06, Ui.B(60, 90, 200, 40)); e(0, 0, D, D, glass);
            var hot = new RadialGradientBrush(); hot.GradientStops.Add(new GradientStop(Color.FromArgb(255, 255, 246, 150), 0)); hot.GradientStops.Add(new GradientStop(Color.FromArgb(235, 238, 190, 34), .4)); hot.GradientStops.Add(new GradientStop(Color.FromArgb(0, 170, 200, 10), 1)); hot.Freeze();
            fire = e(0, 0, D * .92, D * .92, hot); fire.Opacity = 0;
            eye = e(2, 3, 22, 22, Ui.B(230, 2, 10, 0)); eye.Stroke = Ui.B(200, 120, 220, 60); eye.StrokeThickness = 2.5; e(-14, -19, 20, 10, Ui.B(110, 230, 255, 200));
        }
        public void Light(bool on) { Ui.To(fire, OpacityProperty, on ? 1 : 0, on ? 140 : 260); }
    }

    // Deep green with a web of cells, like the inside of the machine. Drawn once.
    // One picture turning into another, done by the graphics card.
    class Blend : System.Windows.Media.Effects.ShaderEffect
    {
        static System.Windows.Media.Effects.PixelShader shader; static bool tried;
        public static Blend Make()
        {
            if (!tried) { tried = true; try { var s = new System.Windows.Media.Effects.PixelShader(); s.SetStreamSource(new System.IO.MemoryStream(Display.Build("sampler2D a : register(s0); sampler2D b : register(s1); float k : register(c0); float4 main(float2 uv : TEXCOORD) : COLOR { return lerp(tex2D(a, uv), tex2D(b, uv), k); }", "main", "ps_2_0"))); s.Freeze(); shader = s; } catch (Exception e) { Store.Log("Blend: " + e.Message); } }
            return shader == null ? null : new Blend();
        }
        Blend() { PixelShader = shader; UpdateShaderValue(AProperty); UpdateShaderValue(BProperty); UpdateShaderValue(KProperty); }
        static readonly DependencyProperty AProperty = RegisterPixelShaderSamplerProperty("A", typeof(Blend), 0), BProperty = RegisterPixelShaderSamplerProperty("B", typeof(Blend), 1), KProperty = DependencyProperty.Register("K", typeof(double), typeof(Blend), new UIPropertyMetadata(0.0, PixelShaderConstantCallback(0)));
        public Brush A { set { SetValue(AProperty, value); } } public Brush B { set { SetValue(BProperty, value); } } public double K { set { SetValue(KProperty, value); } }
    }

    class Backdrop : FrameworkElement
    {
        static ImageSource web; public static ImageSource Cells { get { return web ?? (web = Web(1920, 1080)); } }
        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, h = ActualHeight; if (w < 1) return; var c = new Point(480, 540);
            var g = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, Center = c, GradientOrigin = c, RadiusX = 1560, RadiusY = 1150 };
            g.GradientStops.Add(new GradientStop(Color.FromRgb(50, 112, 14), 0)); g.GradientStops.Add(new GradientStop(Color.FromRgb(22, 62, 6), .42)); g.GradientStops.Add(new GradientStop(Color.FromRgb(4, 17, 0), 1)); d.DrawRectangle(g, null, new Rect(0, 0, w, h));
            d.DrawImage(Cells, new Rect(0, 0, w, h));
        }
        static BitmapSource Web(int w, int h)
        {
            const int cell = 118; int cols = w / cell + 4, rows = h / cell + 4; var rnd = new Random(2001); var p = new Point[cols * rows];
            for (int i = 0; i < p.Length; i++) p[i] = new Point((i % cols - 1.5 + rnd.NextDouble() * .86) * cell, (i / cols - 1.5 + rnd.NextDouble() * .86) * cell);
            var px = new int[w * h];
            Parallel.For(0, h, y =>
            {
                for (int x = 0; x < w; x++)
                {
                    // bulge the web away from the orb, as if stretched over a dome
                    double dx = x - 480, dy = y - 540, r = Math.Sqrt(dx * dx + dy * dy), m = .62 + .38 * Math.Min(1, r / 1100), X = 480 + dx * m, Y = 540 + dy * m, a = 1e9, b = 1e9; int gx = (int)(X / cell + 1.5), gy = (int)(Y / cell + 1.5);
                    for (int j = Math.Max(0, gy - 2); j <= Math.Min(rows - 1, gy + 2); j++)
                        for (int i = Math.Max(0, gx - 2); i <= Math.Min(cols - 1, gx + 2); i++) { var q = p[j * cols + i]; double e = Math.Sqrt((q.X - X) * (q.X - X) + (q.Y - Y) * (q.Y - Y)); if (e < a) { b = a; a = e; } else if (e < b) b = e; }
                    double line = Math.Max(0, 1 - (b - a) / (2.6 * m)), soft = Math.Max(0, 1 - (b - a) / 16), al = (line * .22 + soft * soft * .08) * (1 - .55 * Math.Min(1, r / 1500));
                    int A = (int)(al * 255); px[y * w + x] = A << 24 | (int)(A * .42) << 16 | (int)(A * .86) << 8 | (int)(A * .16);
                }
            });
            var s = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, px, w * 4); s.Freeze(); return s;
        }
    }
}
