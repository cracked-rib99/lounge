using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;

namespace Lounge
{
    // The selected game as a 3D case with its cover and a printed spine, and its details below.
    class CaseView : StackPanel
    {
        const double Rest = 35; double W = 1, H = 1.42, R = .035;      // resting angle and case size
        public static int Edition; int edition;                          // goes up when pictures or details change
        public bool Bare { set { name.Visibility = facts.Visibility = value ? Visibility.Collapsed : Visibility.Visible; } }
        // Comes round once, as it drops into a message.
        public void Enter() { Turn(swing, -290, 900); } public bool Shadow { set { ground.Visibility = value ? Visibility.Visible : Visibility.Collapsed; } } readonly Ellipse ground = new Ellipse { Width = 400, Height = 44, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, -8) };
        public static bool Force;                                        // test runs: move although the window is not active
        readonly TextBlock name = Ui.T("", 30, null, true), facts = Ui.T("", 22, Ui.Body); Game shown;
        readonly GeometryModel3D front = new GeometryModel3D(), sides = new GeometryModel3D(), spine = new GeometryModel3D(), art = new GeometryModel3D(), back = new GeometryModel3D(), under = new GeometryModel3D(), gloss = new GeometryModel3D();
        readonly AxisAngleRotation3D swing = new AxisAngleRotation3D(new Vector3D(0, 1, 0), 0), sway = new AxisAngleRotation3D(new Vector3D(0, 1, 0), 0);
        readonly TranslateTransform shine = new TranslateTransform(-.1, 0); readonly List<AnimationClock> clocks = new List<AnimationClock>(); Window window;

        public CaseView()
        {
            var all = new Model3DGroup();
            all.Children.Add(new AmbientLight(Color.FromRgb(150, 150, 150))); all.Children.Add(new DirectionalLight(Color.FromRgb(150, 150, 150), new Vector3D(.25, -.35, -1)));
            var box = new Model3DGroup(); all.Children.Add(box); foreach (var m in new[] { front, sides, spine, under, art, back }) box.Children.Add(m);
            under.Material = new DiffuseMaterial(Ui.V(Color.FromRgb(18, 46, 4), Color.FromRgb(4, 14, 0)));
            var g = new LinearGradientBrush { StartPoint = new Point(0, .1), EndPoint = new Point(1, .55), RelativeTransform = shine };
            foreach (var p in new[] { new[] { .22, 0 }, new[] { .40, 46 }, new[] { .47, 22 }, new[] { .50, 56 }, new[] { .53, 0 } }) g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)p[1], 255, 255, 255), p[0]));
            gloss.Material = new DiffuseMaterial(g); box.Children.Add(gloss); Shape(null);
            var turn = new Transform3DGroup(); turn.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0, 1, 0), Rest))); turn.Children.Add(new RotateTransform3D(swing)); turn.Children.Add(new RotateTransform3D(sway)); turn.Children.Add(new RotateTransform3D(yaw)); turn.Children.Add(new RotateTransform3D(pitch)); turn.Children.Add(drop); box.Transform = turn;

            var view = new Viewport3D { Width = 460, Height = 480, ClipToBounds = false, IsHitTestVisible = false, Camera = new PerspectiveCamera(new Point3D(0, .2, 3.3), new Vector3D(0, -.2, -3.3), new Vector3D(0, 1, 0), 26) { NearPlaneDistance = 1, FarPlaneDistance = 8 } };
            view.Children.Add(new ModelVisual3D { Content = all });
            var dark = new RadialGradientBrush(Color.FromArgb(190, 0, 0, 0), Color.FromArgb(0, 0, 0, 0)); dark.Freeze();
            var stage = new Grid { HorizontalAlignment = HorizontalAlignment.Center }; ground.Fill = dark; stage.Children.Add(ground); stage.Children.Add(view);
            name.TextWrapping = TextWrapping.Wrap; name.MaxHeight = 74; name.TextAlignment = facts.TextAlignment = TextAlignment.Center; name.Margin = new Thickness(0, 12, 0, 6); facts.LineHeight = 31;
            Children.Add(stage); Children.Add(name); Children.Add(facts);

            IsVisibleChanged += (a, b) => Sync();
            Loaded += (a, b) => { if (window != null) return; window = Window.GetWindow(this); if (window == null) return; window.Activated += (x, y) => Sync(); window.Deactivated += (x, y) => Sync(); Sync(); };
        }
        Func<Rect, MeshGeometry3D> place; string made; readonly TranslateTransform3D drop = new TranslateTransform3D();

        // PS2 and PC boxes are true to size: a thin case, with the paper insert running almost to the edges. Others are thicker, with a plastic hinge.
        // Older consoles came in card boxes, printed to the edges, and discs in flat square cases.
        void Shape(Game g)
        {
            var k = g == null ? null : Consoles.Of(g.Platform); bool thick = g == null || g.Platform == "Xbox" || k == null && !PcBox.Is(g); var kind = k == null || thick ? Box.Dvd : k.Box; double a = k == null || Math.Abs(k.Shape - .708) < .01 ? 1 / 1.42 : k.Shape; string key = thick + "|" + kind + "|" + a; if (made == key) return; made = key;
            bool card = kind == Box.Card, jewel = kind == Box.Jewel; if (a < .9) { H = 1.42; W = H * a; } else if (a < 1.25) { W = 1.22; H = W / a; } else { W = 1.36; H = W / a; } R = card ? .006 : jewel ? .012 : .035; drop.OffsetY = (H - 1.42) * .28;
            double D = thick ? .21 : card ? .2 : jewel ? .1 : .135; var o = Outline(); var full = new Rect(0, 0, 1, 1);
            double l = -W / 2 + (thick ? .055 : card ? .002 : jewel ? .085 : .016), r = W / 2 - (thick ? .022 : card ? .002 : .012), t = H / 2 - (thick ? .024 : card ? .002 : .014), z = D / 2, s = -W / 2 - .002, e = D / 2 - (thick ? .012 : card ? .001 : .006), h = H / 2 - (thick ? R : card ? .002 : .018);
            front.Geometry = Face(o, D); sides.Geometry = Walls(o, D); spine.Geometry = Quad(new Point3D(s, h, -D / 2), new Point3D(s, h, e), new Point3D(s, -h, e), new Point3D(s, -h, -D / 2), full);
            Func<double, Rect, MeshGeometry3D> sheet = (d, uv) => Quad(new Point3D(l, t, z + d), new Point3D(r, t, z + d), new Point3D(r, -t, z + d), new Point3D(l, -t, z + d), uv);
            place = uv => sheet(.004, uv); under.Geometry = sheet(.002, full); gloss.Geometry = sheet(.006, full); shape = (r - l) / (2 * t);
            // Seen from behind, the spine is on the right.
            back.Geometry = Quad(new Point3D(r, t, -z - .004), new Point3D(l, t, -z - .004), new Point3D(l, -t, -z - .004), new Point3D(r, -t, -z - .004), full);
        }
        double shape;

        // Turning by hand. The stick pushes the case round, it coasts when let go, and settles back after a few seconds.
        readonly AxisAngleRotation3D yaw = new AxisAngleRotation3D(new Vector3D(0, 1, 0), 0), pitch = new AxisAngleRotation3D(new Vector3D(1, 0, 0), 0);
        Func<Vector> stick; bool held, printed, real; double speed, tilt, idle; TimeSpan last;
        public void Spin(Func<Vector> from)
        {
            if (shown == null) return; stick = from; if (held) return;
            held = true; idle = speed = tilt = 0; last = TimeSpan.Zero; Print(); Sync(); CompositionTarget.Rendering += Step;
        }
        void Step(object o, EventArgs e)
        {
            var now = ((RenderingEventArgs)e).RenderingTime; if (now == last) return; double dt = last == TimeSpan.Zero ? 0 : Math.Min(.05, (now - last).TotalSeconds); last = now;
            var v = stick(); bool push = v.X != 0 || v.Y != 0; idle = push ? 0 : idle + dt; double grip = 1 - Math.Exp(-dt * (push ? 9 : 2.4));
            speed += (v.X * Math.Abs(v.X) * 340 - speed) * grip; tilt += (-v.Y * 34 - tilt) * (1 - Math.Exp(-dt * 7)); pitch.Angle = tilt; yaw.Angle += speed * dt;
            if (idle < 3) return;
            double home = Math.Round(yaw.Angle / 360) * 360, left = home - yaw.Angle; yaw.Angle += left * (1 - Math.Exp(-dt * 4)); if (Math.Abs(left) < .15) Let();
        }
        void Let() { if (!held) return; held = printed = false;   // printed afresh next time, in case the details change
            CompositionTarget.Rendering -= Step; yaw.Angle = pitch.Angle = 0; Sync(); }
        void Print() { if (printed || shown == null) return; printed = true; Color a, b; Colours(shown.Platform, out a, out b); var g = shown; var art = cover; int w = Wide, h = Tall; Press.Run(() => Shot(Ps2Box.Is(g) ? Ps2Box.Back(g, art) : PcBox.Is(g) ? PcBox.Back(g, art) : Reverse(g, b, art), w, h), () => shown == g).ContinueWith(t => { if (t.Result != null && shown == g && cover == art && !real) back.Material = new DiffuseMaterial(new ImageBrush(t.Result)); }, TaskScheduler.FromCurrentSynchronizationContext());
            if (g.Back != null) Images.Load(g.Back, () => shown == g, p => { if (p == null || shown != g) return; var i = new ImageBrush(p) { ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 1, 1), Stretch = Stretch.Fill };
                double shape = (double)p.PixelWidth / p.PixelHeight; var kind = Consoles.Of(g.Platform); if (g.Platform != "Xbox app" && (kind == null || Math.Abs(kind.Shape - .708) < .01) && shape > .77 && shape < .805) i.Viewbox = new Rect(0, 0, .708 / shape, 1);   // the scan includes the spine, on its right
                RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); back.Material = new DiffuseMaterial(i); real = true; });   // the real one
        }
        BitmapSource cover; int Wide { get { return shape > 1.2 ? 920 : 640; } } int Tall { get { return (int)(Wide / shape); } }

        public void Show(Game g)
        {
            Visibility = g == null ? Visibility.Hidden : Visibility.Visible; if (g == null) { shown = null; return; }
            facts.Text = g.Platform + (g.Info != null && g.Info.Released != null && g.Info.Released.Length >= 4 ? ", " + g.Info.Released.Substring(0, 4) : "") + "\nPlay time: " + Ui.Hours(g) + "\nLast played: " + Ui.Ago(g.LastPlayed).Replace("Not played yet", "never"); name.Text = g.Title;
            if (shown == g && art.Material != null && edition == Edition) return; edition = Edition;
            shown = g; Shape(g); art.Material = null; cover = null; printed = real = false; Color shell, print; Colours(g.Platform, out shell, out print); back.Material = new DiffuseMaterial(new SolidColorBrush(print));
            yaw.Angle = 0; speed = 0; if (held) Print();
            front.Material = new DiffuseMaterial(Across(shell, 1.5, .04, .5, .052, 1.15, .07, 1, 1, .85)); sides.Material = new DiffuseMaterial(Across(shell, 1.5, .1, 1, .44, .9, .5, .35, .56, 1)); spine.Material = new DiffuseMaterial(new SolidColorBrush(print));
            Turn(swing, 78, 520);
            var done = Press.Kept(Key(g)); if (done != null) { Put(g, done); return; }
            Print(g, "side|" + Key(g), () => new[] { Side(g, null, print) }, p => { if (cover == null) spine.Material = new DiffuseMaterial(new ImageBrush(p[0])); });
            if (g.Cover == null) Dress(null); else Images.Load(g.Cover, () => shown == g, Dress);
        }
        // In step with the gentle turning, at 60 a second: drawing the box more often than that makes the screen wait.
        static void Turn(AxisAngleRotation3D r, double from, int ms) { if (Ui.NoAnim) { Ui.From(r, AxisAngleRotation3D.AngleProperty, from, 0, ms); return; } var k = new DoubleAnimation(from, 0, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }; Timeline.SetDesiredFrameRate(k, 60); r.BeginAnimation(AxisAngleRotation3D.AngleProperty, k); }
        string Key(Game g) { return g.Id + "|" + g.Cover + "|" + g.Boxed + "|" + Edition + "|" + shape; }
        static BitmapSource Side(Game g, BitmapSource front, Color print) { return Ps2Box.Is(g) ? Shot(Ps2Box.Spine(g, front), 100, 1000) : PcBox.Is(g) ? Shot(PcBox.Spine(g, front), 100, 1000) : Shot(Spine(g, print), 150, 1000); }
        async void Print(Game g, string key, Func<BitmapSource[]> make, Action<BitmapSource[]> use)
        {
            var p = Press.Kept(key); if (p == null) { p = await Press.Run(make, () => shown == g); if (p == null) return; Press.Keep(key, p); } if (shown == g) use(p);
        }
        // Prints the front and the spine: what goes on the box, whether that is a cover (which may be trimmed), and the side.
        void Dress(BitmapSource b)
        {
            var g = shown; int w = Wide, h = Tall; Color shell, print; Colours(g.Platform, out shell, out print);
            Print(g, Key(g), () =>
            {
                var x = b; if (Ps2Box.Is(g) && !g.Boxed) x = Ps2Box.Front(b, Plain(g)) ?? b; if (PcBox.Is(g) && (b == null || !g.Boxed)) x = PcBox.Front(g, b); return new[] { x ?? Shot(Plain(g), w, h), x, Side(g, x, print) };
            }, p => Put(g, p));
        }
        void Put(Game g, BitmapSource[] p)
        {
            cover = p[1]; spine.Material = new DiffuseMaterial(new ImageBrush(p[2])); if (printed) { printed = false; Print(); } Put(new ImageBrush(p[0]), p[1] != null);
        }

        void Put(ImageBrush b, bool crop)
        {
            // Covers near the insert's shape are fitted whole; others are trimmed rather than squashed.
            double want = shape, have = b.ImageSource.Width / b.ImageSource.Height, u = 1, v = 1; if (crop && Math.Abs(have / want - 1) > .13) { if (have > want) u = want / have; else v = have / want; }
            b.ViewportUnits = BrushMappingMode.Absolute; b.Viewport = new Rect(0, 0, 1, 1); b.Stretch = Stretch.Fill; RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.HighQuality);
            art.Geometry = place(new Rect((1 - u) / 2, (1 - v) / 2, u, v)); art.Material = new DiffuseMaterial(b); Ui.From(b, Brush.OpacityProperty, .1, 1, 220);
        }

        // Turns gently from side to side, but only while someone can see it.
        void Sync()
        {
            bool on = IsVisible && !held && !Ui.NoAnim && (Force || window != null && window.IsActive);
            if (on && clocks.Count == 0)
            {
                Action<IAnimatable, DependencyProperty, double, double> go = (o, p, a, b) =>
                {
                    var k = new DoubleAnimation(a, b, TimeSpan.FromSeconds(3.6)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                    Timeline.SetDesiredFrameRate(k, 60); var c = k.CreateClock(); o.ApplyAnimationClock(p, c); clocks.Add(c);
                };
                go(sway, AxisAngleRotation3D.AngleProperty, 9, -13); go(shine, TranslateTransform.XProperty, -.32, .34);
            }
            foreach (var c in clocks) if (on) c.Controller.Resume(); else c.Controller.Pause();
        }
        public void Wake() { Sync(); }

        static void Colours(string platform, out Color shell, out Color print)
        {
            var l = Look.For(platform); shell = l.Shell; print = l.Print;
        }
        // Lettering that can be read on a print colour.
        static Brush On(Color c) { return .3 * c.R + .59 * c.G + .11 * c.B > 140 ? Ui.B(255, 34, 40, 46) : Brushes.White; }

        // A plastic surface: brightness at positions from one edge to the other. Starts with the brightness at 0.
        static Brush Across(Color c, double first, params double[] stops)
        {
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) }; Func<double, Color> k = m => Color.FromRgb((byte)Math.Min(255, c.R * m), (byte)Math.Min(255, c.G * m), (byte)Math.Min(255, c.B * m));
            g.GradientStops.Add(new GradientStop(k(first), 0)); for (int i = 0; i + 1 < stops.Length; i += 2) g.GradientStops.Add(new GradientStop(k(stops[i + 1]), stops[i])); g.Freeze(); return g;
        }
        public static BitmapSource Shot(FrameworkElement e, int w, int h)
        {
            e.Measure(new Size(w, h)); e.Arrange(new Rect(0, 0, w, h)); var b = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); b.Render(e); b.Freeze(); return b;
        }
        static FrameworkElement Spine(Game g, Color print)
        {
            var row = new DockPanel { Margin = new Thickness(34, 0, 34, 0) }; var p = Ui.T(g.Platform.ToUpperInvariant(), 40, On(print), true); p.VerticalAlignment = VerticalAlignment.Center; p.Margin = new Thickness(30, 0, 0, 0); DockPanel.SetDock(p, Dock.Right);
            var t = Ui.T(g.Title, 68, On(print), true); t.TextTrimming = TextTrimming.None; row.Children.Add(p); row.Children.Add(new Viewbox { Child = t, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left });
            return new Border { Width = 1000, Height = 150, Background = new SolidColorBrush(print), Child = row, LayoutTransform = new RotateTransform(90) };
        }
        // The back of the box: a strip of the cover, what is known about the game, and a barcode for looks.
        FrameworkElement Reverse(Game g, Color print, BitmapSource cover)
        {
            var all = new DockPanel { LastChildFill = true };
            if (cover != null) { var strip = new Border { Height = shape > .9 ? 200 : 330, Background = new ImageBrush(cover) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Center }, BorderBrush = Ui.B(255, 200, 240, 120), BorderThickness = new Thickness(0, 0, 0, 4) }; DockPanel.SetDock(strip, Dock.Top); all.Children.Add(strip); }
            var foot = new DockPanel { Margin = new Thickness(44, 0, 44, 40), LastChildFill = false }; DockPanel.SetDock(foot, Dock.Bottom); all.Children.Add(foot);
            var bars = Bars(g);
            DockPanel.SetDock(bars, Dock.Right); foot.Children.Add(bars); var p = Ui.T(g.Platform.ToUpperInvariant(), 34, On(print), true); p.VerticalAlignment = VerticalAlignment.Bottom; foot.Children.Add(p);
            var text = new StackPanel { Margin = new Thickness(44, 36, 44, 20) }; var t = Ui.T(g.Title, 52, On(print), true); t.TextWrapping = TextWrapping.Wrap; t.MaxHeight = 190; t.Margin = new Thickness(0, 0, 0, 22); text.Children.Add(t);
            foreach (var line in new[] { "Play time: " + Ui.Hours(g), "Last played: " + Ui.Ago(g.LastPlayed).Replace("Not played yet", "never"), g.State.Fav ? "One of your favourites" : "" }) if (line != "") { var f = Ui.T(line, 34, On(print)); f.Margin = new Thickness(0, 0, 0, 10); text.Children.Add(f); }
            all.Children.Add(text); return new Border { Background = Ui.V(Color.FromRgb((byte)Math.Min(255, print.R * 1.5 + 12), (byte)Math.Min(255, print.G * 1.5 + 12), (byte)Math.Min(255, print.B * 1.5 + 12)), print), Child = all };
        }
        public static Canvas Bars(Game g)
        {
            var bars = new Canvas { Width = 170, Height = 84, Background = Brushes.White }; var rnd = new Random(g.Title.Length * 7919 + g.Title[0]);
            for (double x = 12; x < 154; ) { double w = 2 + rnd.Next(3) * 2; bars.Children.Add(Ui.At(new Rectangle { Width = w, Height = 66, Fill = Brushes.Black }, x, 9)); x += w + 2 + rnd.Next(3) * 2; }
            return bars;
        }
        // A front for games without a cover: the platform's colours and badge with the title.
        static FrameworkElement Plain(Game g)
        {
            var l = Look.For(g.Platform); var all = new Grid { Background = new ImageBrush(l.Tile()) { Stretch = Stretch.UniformToFill } }; all.Children.Add(new Border { Background = Ui.V(Color.FromArgb(40, l.Back[2].R, l.Back[2].G, l.Back[2].B), Color.FromArgb(225, l.Back[2].R, l.Back[2].G, l.Back[2].B)) });
            var ink = new SolidColorBrush(l.Bright); var rows = new DockPanel { Margin = new Thickness(40, 44, 40, 36) }; all.Children.Add(rows); var foot = Ui.T(g.Platform.ToUpperInvariant(), 34, new SolidColorBrush(l.Body), true); foot.HorizontalAlignment = HorizontalAlignment.Center; DockPanel.SetDock(foot, Dock.Bottom); rows.Children.Add(foot);
            var face = new Image { Source = l.Face(), Height = 210 }; DockPanel.SetDock(face, Dock.Top); rows.Children.Add(face);
            var t = Ui.T(g.Title, 64, ink, true); t.TextWrapping = TextWrapping.Wrap; t.TextAlignment = TextAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; t.Width = 540; rows.Children.Add(new Viewbox { Child = t, StretchDirection = StretchDirection.DownOnly }); return all;
        }

        // The case seen from the front: a rounded rectangle, anticlockwise. Each entry is a point and its outward direction.
        List<Tuple<Point, Vector>> Outline()
        {
            var o = new List<Tuple<Point, Vector>>(); var at = new[] { new Point(W / 2 - R, H / 2 - R), new Point(R - W / 2, H / 2 - R), new Point(R - W / 2, R - H / 2), new Point(W / 2 - R, R - H / 2) };
            for (int c = 0; c < 4; c++) for (int i = 0; i <= 8; i++) { double a = (c + i / 8.0) * Math.PI / 2; var n = new Vector(Math.Cos(a), Math.Sin(a)); o.Add(Tuple.Create(at[c] + n * R, n)); }
            return o;
        }
        MeshGeometry3D Face(List<Tuple<Point, Vector>> o, double D)
        {
            var m = new MeshGeometry3D(); int n = o.Count;
            foreach (int side in new[] { 1, -1 })
            {
                int b = m.Positions.Count; Action<double, double> add = (x, y) => { m.Positions.Add(new Point3D(x, y, side * D / 2)); m.Normals.Add(new Vector3D(0, 0, side)); m.TextureCoordinates.Add(new Point(x / W + .5, .5 - y / H)); };
                add(0, 0); foreach (var p in o) add(p.Item1.X, p.Item1.Y);
                for (int i = 0; i < n; i++) { int p = b + 1 + i, q = b + 1 + (i + 1) % n; m.TriangleIndices.Add(b); m.TriangleIndices.Add(side > 0 ? p : q); m.TriangleIndices.Add(side > 0 ? q : p); }
            }
            m.Freeze(); return m;
        }
        MeshGeometry3D Walls(List<Tuple<Point, Vector>> o, double D)
        {
            var m = new MeshGeometry3D(); int n = o.Count;
            foreach (var p in o) for (int k = 0; k < 2; k++) { m.Positions.Add(new Point3D(p.Item1.X, p.Item1.Y, k == 0 ? D / 2 : -D / 2)); m.Normals.Add(new Vector3D(p.Item2.X, p.Item2.Y, 0)); m.TextureCoordinates.Add(new Point(k, .5 - p.Item1.Y / H)); }
            for (int i = 0; i < n; i++) { int p = i * 2, q = (i + 1) % n * 2; foreach (int v in new[] { p, p + 1, q + 1, p, q + 1, q }) m.TriangleIndices.Add(v); }
            m.Freeze(); return m;
        }
        // Corners clockwise from top left, as seen from outside.
        static MeshGeometry3D Quad(Point3D a, Point3D b, Point3D c, Point3D d, Rect uv)
        {
            var m = new MeshGeometry3D(); var n = Vector3D.CrossProduct(d - a, b - a); n.Normalize(); foreach (var p in new[] { a, b, c, d }) { m.Positions.Add(p); m.Normals.Add(n); }
            m.TextureCoordinates.Add(uv.TopLeft); m.TextureCoordinates.Add(uv.TopRight); m.TextureCoordinates.Add(uv.BottomRight); m.TextureCoordinates.Add(uv.BottomLeft);
            foreach (int v in new[] { 0, 3, 2, 0, 2, 1 }) m.TriangleIndices.Add(v); m.Freeze(); return m;
        }
    }

    // Prints a PlayStation 2 box around the scan of its front. The logos are cut from the scan's own banner.
    static class Ps2Box
    {
        static readonly Rect Banner = new Rect(0, 0, 1, .092), Word = new Rect(.02, .012, .53, .072), Mark = new Rect(.845, .006, .14, .078);
        static BitmapSource sample; static string from;
        public static bool Is(Game g) { return g.Platform == "PlayStation 2"; }

        static ImageSource Cut(BitmapSource b, Rect r)
        {
            int w = b.PixelWidth, h = b.PixelHeight; var c = new CroppedBitmap(b, new Int32Rect((int)(r.X * w), (int)(r.Y * h), Math.Max(1, (int)(r.Width * w)), Math.Max(1, (int)(r.Height * h)))); c.Freeze(); return c;
        }
        static Image Logo(BitmapSource b, Rect r, double height, Thickness gap) { var i = new Image { Source = Cut(b, r), Height = height, Stretch = Stretch.Uniform, Margin = gap, VerticalAlignment = VerticalAlignment.Center }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); return i; }
        static BitmapSource Sample()
        {
            if (from == Library.BoxSample) return sample; from = Library.BoxSample; sample = null; if (from == null) return null;
            try { var i = new BitmapImage(); i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; i.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; i.UriSource = new Uri(from); i.EndInit(); i.Freeze(); sample = i; } catch (Exception e) { Store.Log("Banner: " + e.Message); }
            return sample;
        }
        // For games without a scan: the banner from another box above their ordinary cover.
        public static BitmapSource Front(BitmapSource art, FrameworkElement plain)
        {
            var s = Sample(); if (s == null) return null; var all = new DockPanel { Background = Brushes.Black }; var top = new Image { Source = Cut(s, Banner), Height = 101, Width = 768, Stretch = Stretch.Fill }; DockPanel.SetDock(top, Dock.Top); all.Children.Add(top);
            all.Children.Add(art == null ? plain : new Border { Background = new ImageBrush(art) { Stretch = Stretch.UniformToFill } }); return CaseView.Shot(all, 768, 1104);
        }
        // The banner's own black, so the cut-out logos blend in.
        static Brush Ink(BitmapSource b)
        {
            if (b == null) return Brushes.Black; var c = new FormatConvertedBitmap(new CroppedBitmap(b, new Int32Rect((int)(b.PixelWidth * .62), (int)(b.PixelHeight * .03), (int)(b.PixelWidth * .16), (int)(b.PixelHeight * .03))), PixelFormats.Bgra32, null, 0);
            int w = c.PixelWidth, h = c.PixelHeight; var px = new byte[w * h * 4]; c.CopyPixels(px, w * 4, 0); long r = 0, g = 0, l = 0; for (int i = 0; i < px.Length; i += 4) { l += px[i]; g += px[i + 1]; r += px[i + 2]; } int n = w * h; return Ui.B(255, (byte)(r / n), (byte)(g / n), (byte)(l / n));
        }
        // The colour of the cover along its spine edge, dark enough for white print.
        public static Color Tint(BitmapSource b)
        {
            var small = new FormatConvertedBitmap(new TransformedBitmap(b, new ScaleTransform(24.0 / b.PixelWidth, 36.0 / b.PixelHeight)), PixelFormats.Bgra32, null, 0); int w = small.PixelWidth, h = small.PixelHeight; var px = new byte[w * h * 4]; small.CopyPixels(px, w * 4, 0);
            double r = 0, g = 0, l = 0, n = 0; for (int y = h / 8; y < h * 7 / 8; y++) for (int x = 0; x < w / 4; x++) { int i = (y * w + x) * 4; double k = 1 + Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])) - Math.Min(px[i], Math.Min(px[i + 1], px[i + 2])); l += px[i] * k; g += px[i + 1] * k; r += px[i + 2] * k; n += k; }   // colourful spots count for more
            r /= n; g /= n; l /= n; double light = .3 * r + .59 * g + .11 * l, m = Math.Min(1, 74 / Math.Max(1, light)); return Color.FromRgb((byte)(r * m), (byte)(g * m), (byte)(l * m));
        }
        public static Color Times(Color c, double m) { return Color.FromRgb((byte)Math.Min(255, c.R * m), (byte)Math.Min(255, c.G * m), (byte)Math.Min(255, c.B * m)); }

        public static FrameworkElement Spine(Game g, BitmapSource b)
        {
            var row = new DockPanel(); var c = b == null ? Color.FromRgb(8, 9, 11) : Tint(b);
            if (b != null) { var logos = new StackPanel { Orientation = Orientation.Horizontal, Background = Ink(b) }; logos.Children.Add(Logo(b, Mark, 66, new Thickness(20, 0, 8, 0))); logos.Children.Add(Logo(b, Word, 48, new Thickness(0, 0, 18, 0))); DockPanel.SetDock(logos, Dock.Left); row.Children.Add(logos); }
            if (g.Serial != null) { var s = Ui.T(g.Serial, 24, Ui.B(255, 226, 226, 226)); s.VerticalAlignment = VerticalAlignment.Center; s.Margin = new Thickness(16, 0, 22, 0); DockPanel.SetDock(s, Dock.Right); row.Children.Add(s); }
            var t = Ui.T(g.Title, 54, Brushes.White, true); t.TextTrimming = TextTrimming.None; row.Children.Add(new Viewbox { Child = t, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(24, 0, 8, 0) });
            return new Border { Width = 1000, Height = 100, Background = Ui.V(Times(c, 1.15), Times(c, .8)), Child = row, LayoutTransform = new RotateTransform(90) };
        }

        public static FrameworkElement Back(Game g, BitmapSource b)
        {
            var mark = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; if (b != null) { var i = Logo(b, Word, 50, new Thickness()); i.HorizontalAlignment = HorizontalAlignment.Left; mark.Children.Add(i); }
            string area = g.Serial == null || g.Serial.Length < 3 ? "" : g.Serial[2] == 'U' ? "   NTSC U/C" : g.Serial[2] == 'E' ? "   PAL" : "   NTSC J"; if (g.Serial != null) { var n = Ui.T(g.Serial + area, 24, Ui.B(255, 200, 200, 200)); n.Margin = new Thickness(4, 8, 0, 0); mark.Children.Add(n); }
            return Sheet(g, b, b == null ? Color.FromRgb(24, 26, 32) : Tint(b), mark, Ink(b), .124);
        }
        // A box back: part of the cover from below its banner, the title, a panel of facts, and a foot with the maker's mark and a barcode.
        public static FrameworkElement Sheet(Game g, BitmapSource b, Color c, FrameworkElement mark, Brush ink, double top)
        {
            var all = new DockPanel(); var foot = new DockPanel { Background = ink, Height = 150, LastChildFill = false }; DockPanel.SetDock(foot, Dock.Bottom); all.Children.Add(foot);
            var bars = CaseView.Bars(g); bars.Margin = new Thickness(0, 0, 34, 0); DockPanel.SetDock(bars, Dock.Right); foot.Children.Add(bars); mark.Margin = new Thickness(34, 0, 0, 0); foot.Children.Add(mark);
            // the white panel where a real box lists players and memory card space
            var facts = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new Thickness(34, 0, 34, 28) }; DockPanel.SetDock(facts, Dock.Bottom); all.Children.Add(facts);
            foreach (var f in new[] { new[] { "PLAY TIME", Ui.Hours(g) }, new[] { "LAST PLAYED", Ui.Ago(g.LastPlayed).Replace("Not played yet", "Never") }, new[] { "FAVOURITE", g.State.Fav ? "Yes" : "No" } })
            {
                var cell = new StackPanel { Margin = new Thickness(8, 10, 8, 10) }; foreach (var line in new[] { Ui.T(f[0], 18, Ui.B(255, 70, 70, 70), true), Ui.T(f[1], 25, Brushes.Black, true) }) { line.HorizontalAlignment = HorizontalAlignment.Center; cell.Children.Add(line); }
                facts.Children.Add(new Border { Background = Ui.B(255, 236, 236, 232), BorderBrush = Brushes.Black, BorderThickness = new Thickness(1.5), Child = cell });
            }
            if (b != null) { var strip = new Border { Height = g.Info != null && g.Info.Overview != null ? 270 : 400, Background = new ImageBrush(Cut(b, new Rect(0, top, 1, .476))) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top }, OpacityMask = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Colors.Black, .72), new GradientStop(Colors.Transparent, 1) }, 90) }; DockPanel.SetDock(strip, Dock.Top); all.Children.Add(strip); }
            var t = Ui.T(g.Title, 50, Brushes.White, true); t.TextWrapping = TextWrapping.Wrap; t.TextAlignment = TextAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(34, 0, 34, 10);
            if (g.Info == null || g.Info.Overview == null) all.Children.Add(t);
            else
            {
                t.FontSize = 36; t.MaxHeight = 90; t.Margin = new Thickness(34, 0, 34, 8); DockPanel.SetDock(t, Dock.Top); all.Children.Add(t);
                var small = string.Join("   ", new[] { g.Info.Released == null ? null : g.Info.Released.Split('-')[0], g.Info.Players > 0 ? (g.Info.Players == 1 ? "1 player" : "1-" + g.Info.Players + " players") : null, g.Info.Rating }.Where(x => x != null));
                if (small != "") { var l = Ui.T(small, 21, Ui.B(255, 232, 226, 170), true); l.HorizontalAlignment = HorizontalAlignment.Center; l.Margin = new Thickness(34, 0, 34, 8); DockPanel.SetDock(l, Dock.Top); all.Children.Add(l); }
                var o = Ui.T(g.Info.Overview, 21, Ui.B(255, 236, 236, 236)); o.TextWrapping = TextWrapping.Wrap; o.TextTrimming = TextTrimming.WordEllipsis; o.LineHeight = 27; o.Margin = new Thickness(38, 0, 38, 14); all.Children.Add(o);
            }
            return new Border { Background = Ui.V(Times(c, 1.3), Times(c, .55)), Child = all };
        }
    }
}
