using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Lounge
{
    // Switching on: sparks gather in the dark, the orb catches light and the room appears around it.
    class Intro
    {
        public const int Length = 3500; const int Spark = 1500;
        public readonly Border Veil = new Border { Background = Brushes.Black, IsHitTestVisible = false, Visibility = Visibility.Collapsed };      // under the orb, over the backdrop
        public readonly Canvas Sparks = new Canvas { IsHitTestVisible = false }; public volatile bool Playing;
        readonly DispatcherTimer light = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Spark) }; Orb orb; FrameworkElement word; double mid;

        public Intro() { light.Tick += (s, e) => { light.Stop(); if (Playing) Light(900); }; }
        public void Play(Orb orb, FrameworkElement word, double mid)
        {
            this.orb = orb; this.word = word; this.mid = mid; Playing = true; Veil.BeginAnimation(UIElement.OpacityProperty, null); Veil.Opacity = 1; Veil.Visibility = Visibility.Visible; word.BeginAnimation(UIElement.OpacityProperty, null); word.Opacity = 0;
            orb.MoveTo(mid, 440, 3, 1); orb.MoveTo(mid, 440, 46, Spark); Task.Run(() => Chimes.Start()); var rnd = new Random();
            Action<IAnimatable, DependencyProperty, double, double, int, int, IEasingFunction> go = (o, p, a, b, at, ms, ease) => o.BeginAnimation(p, new DoubleAnimation(a, b, TimeSpan.FromMilliseconds(ms)) { BeginTime = TimeSpan.FromMilliseconds(at), EasingFunction = ease });
            for (int i = 0; i < 80; i++)
            {
                double d = 3 + rnd.NextDouble() * 6; var far = new TranslateTransform(); var turn = new RotateTransform(); var g = new TransformGroup(); g.Children.Add(far); g.Children.Add(turn);
                var glow = new RadialGradientBrush(Color.FromRgb(255, 255, 214), Color.FromArgb(0, 150, 230, 30)); glow.Freeze(); var e = new Ellipse { Width = d * 2, Height = d * 2, Fill = glow, RenderTransform = g, RenderTransformOrigin = new Point(.5, .5), Opacity = 0 }; Sparks.Children.Add(Ui.At(e, mid - d, 440 - d));
                int wait = rnd.Next(600), ms = Spark - wait - rnd.Next(120); double from = rnd.Next(360); go(far, TranslateTransform.XProperty, 320 + rnd.NextDouble() * 760, 0, wait, ms, new CubicEase { EasingMode = EasingMode.EaseIn }); go(turn, RotateTransform.AngleProperty, from, from + 160 + rnd.Next(220), wait, ms, new QuadraticEase { EasingMode = EasingMode.EaseIn });
                var fade = new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromMilliseconds(wait) }; fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero))); fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms * .4)))); fade.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms * .94)))); fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)))); e.BeginAnimation(UIElement.OpacityProperty, fade);
            }
            light.Start(); var end = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Length) }; end.Tick += (s, e) => { end.Stop(); Playing = false; }; end.Start();
        }
        void Light(int ms)
        {
            Sparks.Children.Clear(); orb.MoveTo(mid, 440, 460, ms); orb.Kick(true); Ui.To(Veil, UIElement.OpacityProperty, 0, ms + 300); Ui.From(word, UIElement.OpacityProperty, 0, 1, 900, 250);
            var x = new ScaleTransform(1, 1); word.RenderTransform = x; word.RenderTransformOrigin = new Point(.5, .5); Ui.From(x, ScaleTransform.ScaleXProperty, 1.6, 1, 1300, 250);
        }
        public void Skip() { if (!Playing) return; bool dark = light.IsEnabled; light.Stop(); Playing = false; Chimes.Hush(); if (dark) Light(260); }
    }

    // What bursts out around a console's badge as its game starts, in the manner of its time.
    class Burst : Canvas
    {
        public Burst() { IsHitTestVisible = false; }
        public void Fire(Look l, Kind k, double x, double y)
        {
            Children.Clear(); if (Ui.NoAnim) return; var rnd = new Random(); var ink = new SolidColorBrush(l.Accent); ink.Freeze(); var pale = new SolidColorBrush(l.Light ? l.Accent : Look.Mix(l.Accent, Colors.White, .6)); pale.Freeze();
            Action<Shape, double, int, int, double> ring = (s, size, at, ms, spin) =>
            {
                s.Width = s.Height = size; s.RenderTransformOrigin = new Point(.5, .5); s.Opacity = 0; var z = new ScaleTransform(.3, .3); var r = new RotateTransform(); var g = new TransformGroup(); g.Children.Add(z); g.Children.Add(r); s.RenderTransform = g; Children.Add(Ui.At(s, x - size / 2, y - size / 2));
                Ui.From(z, ScaleTransform.ScaleXProperty, .3, 1, ms, at); Ui.From(z, ScaleTransform.ScaleYProperty, .3, 1, ms, at); if (spin != 0) Ui.From(r, RotateTransform.AngleProperty, 0, spin, ms, at); var f = new DoubleAnimation(.9, 0, TimeSpan.FromMilliseconds(ms)) { BeginTime = TimeSpan.FromMilliseconds(at) }; s.BeginAnimation(OpacityProperty, f);
            };
            if (l.Chip)
                for (int i = 0; i < 44; i++)       // square sparks that move in steps
                {
                    double a = i * Math.PI * 2 / 44 + rnd.NextDouble() * .1, far = 330 + rnd.Next(420), d = 10 + rnd.Next(3) * 5; var s = new Rectangle { Width = d, Height = d, Fill = i % 3 == 0 ? pale : ink }; Children.Add(Ui.At(s, x - d / 2, y - d / 2)); var t = new TranslateTransform(); s.RenderTransform = t;
                    Func<double, DoubleAnimationUsingKeyFrames> steps = to => { var k8 = new DoubleAnimationUsingKeyFrames(); for (int n = 0; n <= 10; n++) k8.KeyFrames.Add(new DiscreteDoubleKeyFrame(Math.Round(to * (1 - Math.Pow(1 - n / 10.0, 2)) / 10) * 10, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(150 + n * 75)))); return k8; };
                    t.BeginAnimation(TranslateTransform.XProperty, steps(far * Math.Cos(a))); t.BeginAnimation(TranslateTransform.YProperty, steps(far * Math.Sin(a))); var f = new DoubleAnimationUsingKeyFrames(); f.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero))); f.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(150)))); f.KeyFrames.Add(new DiscreteDoubleKeyFrame(.5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(700)))); f.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(900)))); s.BeginAnimation(OpacityProperty, f);
                }
            else if (k != null && k.Box != Box.Card)            // a disc spinning up
                for (int i = 0; i < 6; i++) ring(new Ellipse { Stroke = i % 2 == 0 ? ink : pale, StrokeThickness = 3 + i, StrokeDashArray = new DoubleCollection { 14 + i * 9, 5 + i * 5 }, StrokeDashCap = PenLineCap.Round }, 380 + i * 90, 100 + i * 60, 1500, (i % 2 == 0 ? 1 : -1) * (420 - i * 40));
            else for (int i = 0; i < 4; i++) ring(new Ellipse { Stroke = i % 2 == 0 ? ink : pale, StrokeThickness = 10 - i * 2 }, 620 + i * 170, 120 + i * 140, 1050, 0);
        }
    }

    // Sounds made here, not samples: the switch-on, and a short call for each console.
    static class Chimes
    {
        const int Rate = 44100; static readonly Dictionary<string, byte[]> made = new Dictionary<string, byte[]>(); static readonly object gate = new object();
        public static byte[] Wave(string key)
        {
            lock (gate) { byte[] b; if (made.TryGetValue(key, out b)) return b; made[key] = b = Pack(key == "" ? SwitchOn() : Call(key)); GCHandle.Alloc(b, GCHandleType.Pinned); return b; }      // Windows reads it while it plays, so it must stay put
        }
        static void Play(string key) { if (!Sound.Mute && Store.Settings.Sounds) Native.PlaySound(Wave(key), IntPtr.Zero, 4 | 1 | 2); }
        public static void Start() { Play(""); }
        public static void Console(Look l) { if (Store.Settings.Stings) { string n = l.Name; Task.Run(() => Play(n)); } }
        public static void Hush() { Native.PlaySound(null, IntPtr.Zero, 0); }

        static byte[] Pack(double[][] s)
        {
            int n = s[0].Length; double top = Math.Max(.001, s.Max(c => c.Max(v => Math.Abs(v)))); var m = new MemoryStream(); var w = new BinaryWriter(m); w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + n * 4); w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(Rate); w.Write(Rate * 4); w.Write((short)4); w.Write((short)16); w.Write(Encoding.ASCII.GetBytes("data")); w.Write(n * 4);
            for (int i = 0; i < n; i++) for (int c = 0; c < 2; c++) w.Write((short)(s[c][i] / top * .34 * 32767)); return m.ToArray();
        }
        static void Note(double[][] s, double at, double f, double secs, double vol, double pan, Func<double, double, double> voice, double attack = .004)
        {
            int a = (int)(at * Rate), n = Math.Min((int)(secs * Rate), s[0].Length - a); for (int i = 0; i < n; i++) { double t = (double)i / Rate, e = Math.Min(1, t / attack) * Math.Exp(-t * 4.2 / secs) * Math.Min(1, (n - i) / 900.0), v = voice(f, t) * e * vol; s[0][a + i] += v * (1 - pan); s[1][a + i] += v * pan; }
        }
        static double Sin(double f, double t) { return Math.Sin(2 * Math.PI * f * t); }
        static readonly Func<double, double, double> bell = (f, t) => Math.Sin(2 * Math.PI * f * t + 2.2 * Math.Exp(-t * 5) * Sin(f * 2.76, t)) + .3 * Sin(f * 2.01, t) * Math.Exp(-t * 3);
        static readonly Func<double, double, double> glass = (f, t) => Sin(f, t) + .35 * Sin(f * 3, t) * Math.Exp(-t * 6) + .2 * Sin(f * 6.1, t) * Math.Exp(-t * 11);
        static readonly Func<double, double, double> pad = (f, t) => Sin(f, t) + .5 * Sin(f * 1.004, t) + .33 * Sin(f * 2, t) + .16 * Sin(f * 3.003, t);
        static readonly Func<double, double, double> chip = (f, t) => Sin(f, t) >= .25 ? .6 : -.45;

        // A rumble and a rush of air that rise together, then a deep glassy chord as the orb lights.
        static double[][] SwitchOn()
        {
            int n = (int)(4.6 * Rate); var s = new[] { new double[n], new double[n] }; var rnd = new Random(3); double low = 0, mid = 0, low2 = 0, mid2 = 0;
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / Rate, up = Math.Min(1, t / 1.5), env = t < 1.5 ? up * up * up : Math.Exp(-(t - 1.5) * 5); if (env < .0005) continue; double cut = .004 + .09 * up * up;
                low += (rnd.NextDouble() * 2 - 1 - low) * cut; mid += (low - mid) * cut; low2 += (rnd.NextDouble() * 2 - 1 - low2) * cut; mid2 += (low2 - mid2) * cut; double hum = Math.Sin(2 * Math.PI * (38 * t + 9 * t * t)) * .55; s[0][i] += env * (mid * 5 + hum); s[1][i] += env * (mid2 * 5 + hum);
            }
            Note(s, 1.5, 41.2, 2.8, 1.3, .5, pad); Note(s, 1.5, 82.4, 3, .8, .42, bell); Note(s, 1.52, 123.5, 3, .5, .6, bell); foreach (var x in new[] { new[] { 1.56, 329.6, .3 }, new[] { 1.66, 415.3, .7 }, new[] { 1.78, 622.3, .38 }, new[] { 1.94, 987.8, .62 }, new[] { 2.12, 1244.5, .45 } }) Note(s, x[0], x[1], 2.4, .2, x[2], glass); return Echo(s, .19, .3);
        }
        // Every console gets its own few notes: which ones, and on what, follow from its name.
        static double[][] Call(string name)
        {
            int seed = name.Aggregate(7, (a, c) => (a * 31 + c) & 0xFFFFFF); var tunes = new[] { new[] { 0, 7, 12, 16 }, new[] { 0, 4, 11, 14 }, new[] { 12, 7, 4, 14 }, new[] { 0, 5, 7, 17 }, new[] { 0, 3, 10, 15 }, new[] { 7, 12, 14, 19 }, new[] { 0, 9, 7, 16 }, new[] { 4, 0, 11, 12 } }; var tune = tunes[seed % tunes.Length]; double root = 196 * Math.Pow(2, seed / 8 % 7 / 12.0);
            int n = (int)(2.3 * Rate); var s = new[] { new double[n], new double[n] }; bool old = Look.For(name).Chip;
            if (old) { for (int r = 0; r < 2; r++) for (int i = 0; i < 4; i++) Note(s, .02 + (r * 4 + i) * .07, root * 2 * Math.Pow(2, tune[i] / 12.0 + r), i == 3 && r == 1 ? .8 : .11, .5, .5, chip, .001); return s; }
            var voice = new[] { bell, glass, pad }[seed / 64 % 3]; double gap = .1 + seed / 256 % 4 * .025; for (int i = 0; i < 4; i++) Note(s, .03 + i * gap, root * 2 * Math.Pow(2, tune[i] / 12.0), 1.5, .5, .3 + i * .13, voice, voice == pad ? .05 : .004); Note(s, .03, root / 2, 1.8, .7, .5, pad, .03); return Echo(s, .16, .26);
        }
        static double[][] Echo(double[][] s, double gap, double much) { int d = (int)(gap * Rate); for (int i = d; i < s[0].Length; i++) { double l = s[0][i - d], r = s[1][i - d]; s[0][i] += r * much; s[1][i] += l * much; } return s; }
    }

    // Games drift by in the dark while nobody is there.
    class Saver : Grid
    {
        class Lane { public CaseView Box; public TranslateTransform X = new TranslateTransform(); public double Y, Size; public int Secs; }
        readonly List<Lane> lanes = new List<Lane>(); readonly Canvas sky = new Canvas(); readonly Clock clock = new Clock(); readonly TranslateTransform wander = new TranslateTransform(); readonly Random rnd = new Random(); readonly Queue<Game> late = new Queue<Game>(); int run; DispatcherTimer tick;
        public Func<List<Game>> Games; public Action<bool> Changed; public bool On { get; private set; }
        public Saver()
        {
            Visibility = Visibility.Collapsed; var dark = new RadialGradientBrush(Color.FromRgb(10, 34, 4), Color.FromRgb(0, 3, 0)) { RadiusX = .8, RadiusY = .9 }; dark.Freeze(); Background = dark; Cursor = System.Windows.Input.Cursors.None; Children.Add(new Image { Source = Backdrop.Cells, Stretch = Stretch.UniformToFill, Opacity = .35 }); Children.Add(sky);
            clock.RenderTransformOrigin = new Point(.5, .5); var hold = new Grid { RenderTransform = wander }; hold.Children.Add(clock); Children.Add(Ui.Place(hold, 0, 0, 0, 70, HorizontalAlignment.Center, VerticalAlignment.Bottom)); clock.Size(1.35, 1);
            tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; tick.Tick += (s, e) => clock.Refresh();
        }
        Game Next()
        {
            var all = Games(); if (all.Count == 0) return null; var with = all.Where(g => g.Cover != null).ToList(); if (with.Count > 8) all = with; Game g = null; for (int i = 0; i < 12; i++) { g = all[rnd.Next(all.Count)]; if (!late.Contains(g)) break; } late.Enqueue(g); if (late.Count > 12) late.Dequeue(); return g;
        }
        public void Start()
        {
            if (On || ActualWidthOf() < 10 || Games().Count == 0) return; On = true; int mine = ++run; Visibility = Visibility.Visible; UpdateLayout(); Ui.From(this, OpacityProperty, 0, 1, 1400); Changed(true);
            if (lanes.Count == 0) foreach (var v in new[] { new[] { 40.0, .62, 58 }, new[] { 300.0, 1.06, 40 }, new[] { 90.0, .84, 49 }, new[] { 420.0, .7, 54 } }) { var l = new Lane { Box = new CaseView { Bare = true }, Y = v[0], Size = v[1], Secs = (int)v[2] }; l.Box.LayoutTransform = new ScaleTransform(l.Size, l.Size); l.Box.RenderTransform = l.X; l.Box.Opacity = .55 + .45 * (l.Size - .6) / .46; Panel.SetZIndex(l.Box, (int)(l.Size * 100)); lanes.Add(l); sky.Children.Add(Ui.At(l.Box, 0, l.Y)); }
            double w = ActualWidth; int i = 0; foreach (var l in lanes) Send(l, w * new[] { .06, .34, .6, .86 }[i++], mine); clock.Refresh(); clock.Run(true); tick.Start(); if (!Ui.NoAnim) wander.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-260, 260, TimeSpan.FromSeconds(75)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
        }
        double ActualWidthOf() { var p = Parent as FrameworkElement; return p == null ? 0 : p.ActualWidth; }
        void Send(Lane l, double from, int mine)
        {
            if (!On || run != mine) return; var g = Next(); if (g == null) return; l.Box.Show(g); double w = ActualWidth, to = -520 * l.Size; if (Ui.NoAnim) { l.X.X = from; return; } int way = rnd.Next(2) == 0 ? 1 : -1; l.Box.Spin(() => On && run == mine ? new Vector(.27 * way, 0) : new Vector());
            var a = new DoubleAnimation(from, to, TimeSpan.FromSeconds(l.Secs * (from - to) / (w - to))); a.Completed += (s, e) => Send(l, w + 30, mine); l.X.BeginAnimation(TranslateTransform.XProperty, a);
        }
        public void Stop()
        {
            if (!On) return; On = false; run++; tick.Stop(); clock.Run(false); wander.BeginAnimation(TranslateTransform.XProperty, null); foreach (var l in lanes) { l.X.BeginAnimation(TranslateTransform.XProperty, null); l.Box.Show(null); }
            if (Ui.NoAnim) Visibility = Visibility.Collapsed; else { var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(300)); a.Completed += (s, e) => { if (!On) Visibility = Visibility.Collapsed; }; BeginAnimation(OpacityProperty, a); } Changed(false);
        }
    }

    // A piece of music for a game, chosen by the user, faded in while the game is picked.
    static class Tunes
    {
        static Dictionary<string, string> map; static MediaPlayer player; static string want, playing; static double loud; static readonly DispatcherTimer wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) }, fade = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) }; const double Full = .45;
        static Dictionary<string, string> Map { get { return map ?? (map = Store.Read<Dictionary<string, string>>("music.json") ?? new Dictionary<string, string>()); } }
        public static bool Takes(string f) { return new[] { ".mp3", ".m4a", ".aac", ".wav", ".flac", ".wma" }.Contains(System.IO.Path.GetExtension(f).ToLowerInvariant()); }
        public static string Of(Game g) { string f; return g != null && Map.TryGetValue(g.Id, out f) ? f : null; }
        public static void Set(Game g, string file) { if (file == null) Map.Remove(g.Id); else Map[g.Id] = file; Store.Write("music.json", Map); }
        public static bool On { get { return want != null; } }
        public static string State { get { return "music: want=" + System.IO.Path.GetFileName(want) + " playing=" + System.IO.Path.GetFileName(playing) + " volume=" + loud.ToString("0.00") + " at " + (player == null ? 0 : player.Position.TotalSeconds).ToString("0.0") + " s"; } }      // tests
        static Tunes()
        {
            wait.Tick += (s, e) => { wait.Stop(); fade.Start(); };
            fade.Tick += (s, e) =>
            {
                double to = playing != null && playing == want ? Full : 0; loud = to > loud ? Math.Min(to, loud + .012) : Math.Max(to, loud - .045); if (player != null) player.Volume = Sound.Mute ? 0 : loud;
                if (loud > 0 && playing == want) { if (loud >= Full) fade.Stop(); return; } if (loud > 0) return;
                if (playing != want) { if (player != null) player.Close(); playing = want; if (want == null) { fade.Stop(); return; } if (player == null) { player = new MediaPlayer(); player.MediaEnded += (a, b) => { player.Position = TimeSpan.Zero; player.Play(); }; player.MediaFailed += (a, b) => { Store.Log("Music " + playing + ": " + b.ErrorException.Message); want = playing = null; }; } player.Volume = 0; player.Open(new Uri(playing)); player.Play(); }
            };
        }
        // Waits a moment, so scrolling past a game does not start its music.
        public static void Want(string file)
        {
            if (file != null && !File.Exists(file)) file = null; if (file == want) return; want = file; wait.Stop(); if (file == null || playing != null && playing != file) fade.Start(); else wait.Start();
        }
    }
}
