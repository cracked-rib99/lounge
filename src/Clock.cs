using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Lounge
{
    // The time as a solid object: a glass dial with raised hands, and thick numerals that turn over as they change.
    // It takes its colours from the look being worn. One unit of the scene is one pixel of the 1080-high layout.
    class Clock : Canvas
    {
        const double Tall = 92, R = 43, Gap = 20, Pad = 60, Far = 760, Em = 54, SmallEm = 26;
        public static DateTime? Fixed;                          // tests only
        static DateTime Now { get { return Fixed ?? DateTime.Now; } }

        class Cell { public char C; public double Em, X, Width; public readonly ModelVisual3D Body = new ModelVisual3D(); public readonly AxisAngleRotation3D Flip = new AxisAngleRotation3D(new Vector3D(1, 0, 0), 0); public readonly TranslateTransform3D Place = new TranslateTransform3D(); }
        readonly Viewport3D view = new Viewport3D { ClipToBounds = false, IsHitTestVisible = false }; readonly ModelVisual3D all = new ModelVisual3D(), dial = new ModelVisual3D(), text = new ModelVisual3D(); readonly Ellipse glow = new Ellipse { Width = R * 3.3, Height = R * 3.3 };
        readonly AxisAngleRotation3D turn = new AxisAngleRotation3D(new Vector3D(0, 1, 0), 0), tilt = new AxisAngleRotation3D(new Vector3D(1, 0, 0), 0), hour = Hand(), minute = Hand(), second = Hand(); readonly TranslateTransform3D dialAt = new TranslateTransform3D();
        readonly List<Cell> cells = new List<Cell>(); readonly Dictionary<string, Model3DGroup> made = new Dictionary<string, Model3DGroup>(); readonly ScaleTransform zoom = new ScaleTransform(1, 1);
        readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) }; string shown = ""; Look look; double t; Paint paint;

        static AxisAngleRotation3D Hand() { return new AxisAngleRotation3D(new Vector3D(0, 0, 1), 0); }

        public Clock()
        {
            IsHitTestVisible = false; Height = Tall; LayoutTransform = zoom; VerticalAlignment = VerticalAlignment.Center; Children.Add(glow); Children.Add(view);
            var lights = new Model3DGroup(); lights.Children.Add(new AmbientLight(Color.FromRgb(150, 150, 150))); lights.Children.Add(new DirectionalLight(Color.FromRgb(190, 190, 190), new Vector3D(.5, -.8, -.6))); lights.Children.Add(new DirectionalLight(Color.FromRgb(80, 80, 80), new Vector3D(-.8, .5, -.3)));
            view.Children.Add(new ModelVisual3D { Content = lights }); view.Children.Add(all); all.Children.Add(dial); all.Children.Add(text);
            var tg = new Transform3DGroup(); tg.Children.Add(new RotateTransform3D(turn)); tg.Children.Add(new RotateTransform3D(tilt)); all.Transform = tg;
            var dg = new Transform3DGroup(); dg.Children.Add(new ScaleTransform3D(R / 100, R / 100, R / 100)); dg.Children.Add(dialAt); dial.Transform = dg;
            timer.Tick += (s, e) => { t += .033; Pose(); }; Refresh();
        }

        public void Run(bool on) { if (on && !Ui.NoAnim) timer.Start(); else timer.Stop(); }
        // Larger on the opening page, where there is room for it.
        public void Size(double scale, int ms) { Ui.To(zoom, ScaleTransform.ScaleXProperty, scale, ms); Ui.To(zoom, ScaleTransform.ScaleYProperty, scale, ms); }

        void Pose()
        {
            var n = Now; double s = n.Second;
            if (Ui.NoAnim) { turn.Angle = -20; tilt.Angle = 9; }
            else { turn.Angle = -17 + 13 * Math.Sin(t * .5); tilt.Angle = 8 + 4 * Math.Sin(t * .37 + 1); double k = Math.Min(1, n.Millisecond / 190.0) - 1; s += 2.7 * k * k * k + 1.7 * k * k; }   // each second lands with a small overshoot
            second.Angle = -s * 6; minute.Angle = -(n.Minute * 6 + n.Second * .1); hour.Angle = -(n.Hour % 12 * 30 + n.Minute * .5);
        }

        // Called once a second, and when the look changes.
        public void Refresh()
        {
            string now = Now.ToShortTimeString(); bool dressed = look != Look.Now;
            if (dressed) { look = Look.Now; paint = new Paint(look); made.Clear(); Dress(); glow.Fill = paint.Halo; }
            if (dressed || now != shown)
            {
                bool first = shown == ""; shown = now;
                while (cells.Count > now.Length) { cells.RemoveAt(0); text.Children.RemoveAt(0); }      // counted from the right, so 9:59 turns over into 10:00
                while (cells.Count < now.Length) { var cell = new Cell(); var g = new Transform3DGroup(); g.Children.Add(new RotateTransform3D(cell.Flip)); g.Children.Add(cell.Place); cell.Body.Transform = g; cells.Insert(0, cell); text.Children.Insert(0, cell.Body); }
                for (int i = 0; i < now.Length; i++)
                {
                    var cell = cells[i]; if (cell.C == now[i] && !dressed) continue; cell.C = now[i]; cell.Em = char.IsDigit(now[i]) || now[i] == ':' || now[i] == '.' && i < 3 ? Em : SmallEm; cell.Width = Shape(cell.C).WidthIncludingTrailingWhitespace * cell.Em / 100 * (cell.C == ' ' ? 1.1 : 1) + cell.Em * .055;
                    if (first || Ui.NoAnim) { cell.Flip.BeginAnimation(AxisAngleRotation3D.AngleProperty, null); cell.Body.Content = Glyph(cell.C, cell.Em); continue; }
                    var c = cell; int wait = (now.Length - 1 - i) * 45;
                    var a = new DoubleAnimation(0, 90, TimeSpan.FromMilliseconds(150)) { BeginTime = TimeSpan.FromMilliseconds(wait), EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
                    a.Completed += (s, e) => { c.Body.Content = Glyph(c.C, c.Em); Ui.From(c.Flip, AxisAngleRotation3D.AngleProperty, -90, 0, 380); }; c.Flip.BeginAnimation(AxisAngleRotation3D.AngleProperty, a);
                }
                Arrange();
            }
            Pose();
        }

        void Arrange()
        {
            double w = R * 2 + Gap + cells.Sum(c => c.Width), x = -w / 2; Width = w; dialAt.OffsetX = x + R; x += R * 2 + Gap; Ui.At(glow, R - glow.Width / 2, Tall / 2 - glow.Height / 2);
            foreach (var c in cells) { c.Place.OffsetX = x + c.Width / 2; c.Place.OffsetY = c.Em == Em ? 0 : -(Em - c.Em) * .355; x += c.Width; }   // small letters stand on the same line
            view.Width = w + Pad * 2; view.Height = Tall + Pad * 2; Ui.At(view, -Pad, -Pad); view.Camera = new PerspectiveCamera(new Point3D(0, 0, Far), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), 2 * Math.Atan(view.Width / 2 / Far) * 180 / Math.PI);
        }

        // ---- the numerals, 100 units to the em, centred on the middle of a digit
        static readonly Typeface face = new Typeface(Ui.Text, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        static FormattedText Shape(char c) { return new FormattedText(c.ToString(), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, 100, Brushes.Black, 1); }
        Model3DGroup Glyph(char c, double em)
        {
            Model3DGroup m; string key = c + "/" + em; if (made.TryGetValue(key, out m)) return m;
            var f = Shape(c); var g = f.BuildGeometry(new Point(-f.WidthIncludingTrailingWhitespace / 2, -f.Baseline + 35.5)); double k = em / 100;
            m = new Model3DGroup(); if (!g.IsEmpty()) { var b = Solid.Make(g, 15, 2.4, paint.Face, paint.Side, paint.Line, 3.2).Clone(); b.Transform = new ScaleTransform3D(k, k, k); m.Children.Add(b); }
            m.Freeze(); return made[key] = m;
        }

        // ---- the dial, 100 units from the middle to the edge
        class Paint
        {
            public readonly Color[] Face; public readonly Color Side, Line, Fire; public readonly Brush Plate, Halo; public readonly bool Light;
            public Paint(Look l)
            {
                Color k = Colors.Black, w = Colors.White; Light = l.Light;
                Face = Light ? new[] { Look.Mix(l.Accent, w, .12), Look.Mix(l.Accent, k, .12), Look.Mix(l.Accent, k, .28), Look.Mix(l.Accent, k, .4) } : new[] { Look.Mix(l.Lit1, w, .72, 255), Look.Mix(l.Lit1, w, .12, 255), Look.Mix(l.Lit1, l.Lit2, .7, 255), l.Lit2 };
                Side = Light ? Look.Mix(l.Accent, k, .55) : Look.Mix(l.Accent, k, .24); Line = Light ? Look.Mix(l.Accent, w, .5) : Look.Mix(l.Lit1, w, .85, 255); Fire = l == Look.Xbox ? Color.FromRgb(255, 186, 40) : Look.Mix(l.Accent, w, .35);
                var p = new RadialGradientBrush { GradientOrigin = new Point(.5, .4) }; Color halo = l == Look.Xbox ? Color.FromRgb(104, 214, 24) : l.Glow, mid = Light ? w : Look.Mix(l.Glass2, l.Accent, .1, 255), rim = Light ? Look.Mix(w, l.Accent, .4) : Look.Mix(l.Glass1, l.Accent, .62, 255);
                p.GradientStops.Add(new GradientStop(mid, .35)); p.GradientStops.Add(new GradientStop(Look.Mix(mid, rim, .3), .74)); p.GradientStops.Add(new GradientStop(rim, 1)); p.Freeze(); Plate = p;
                var h = new RadialGradientBrush(Color.FromArgb((byte)(Light ? 50 : 100), halo.R, halo.G, halo.B), Color.FromArgb(0, halo.R, halo.G, halo.B)); h.GradientStops.Insert(1, new GradientStop(Color.FromArgb((byte)(Light ? 36 : 66), halo.R, halo.G, halo.B), .58)); h.Freeze(); Halo = h;
            }
        }
        void Dress()
        {
            dial.Children.Clear(); Action<Model3D, AxisAngleRotation3D, double> add = (m, spin, z) => { var g = new Transform3DGroup(); if (spin != null) g.Children.Add(new RotateTransform3D(spin)); g.Children.Add(new TranslateTransform3D(0, 0, z)); dial.Children.Add(new ModelVisual3D { Content = m, Transform = g }); };
            Func<double, double, double, double, double, Geometry> bar = (x, y, w, h, r) => new RectangleGeometry(new Rect(x, y, w, h), r, r);
            add(Solid.Picture(90, 2.4, d => d.DrawEllipse(paint.Plate, null, new Point(), 90, 90)), null, -4); add(Rim(), null, 0);
            var ticks = new GeometryGroup { FillRule = FillRule.Nonzero }; for (int i = 0; i < 12; i++) { bool big = i % 3 == 0; ticks.Children.Add(new RectangleGeometry(new Rect(big ? -4.5 : -2.5, -78, big ? 9 : 5, big ? 19 : 10), 2, 2, new RotateTransform(i * 30))); }
            add(Solid.Make(ticks, 3, 2.4, paint.Face, paint.Side, null, 0), null, 0);
            add(Solid.Make(bar(-6.5, -45, 13, 56, 6.5), 4, 2.4, paint.Face, paint.Side, paint.Line, 2.5), hour, 9); add(Solid.Make(bar(-4.8, -68, 9.6, 82, 4.8), 4, 2.4, paint.Face, paint.Side, paint.Line, 2), minute, 19);
            var fire = new[] { Look.Mix(paint.Fire, Colors.White, .45), paint.Fire, paint.Fire, Look.Mix(paint.Fire, Colors.Black, .2) }; Color dark = Look.Mix(paint.Fire, Colors.Black, .45);
            add(Solid.Make(bar(-1.9, -74, 3.8, 98, 1.9), 2, 2.4, fire, dark, null, 0), second, 27); add(Solid.Make(new EllipseGeometry(new Point(), 9.5, 9.5), 5, 2.4, fire, dark, null, 0), null, 30);
            // the glass over it all
            var shine = new LinearGradientBrush(Color.FromArgb((byte)(paint.Light ? 150 : 105), 255, 255, 255), Color.FromArgb(8, 255, 255, 255), 90); shine.Freeze();
            add(Solid.Picture(90, 2.4, d => { d.PushTransform(new RotateTransform(-24)); d.DrawEllipse(shine, null, new Point(0, -48), 56, 28); d.Pop(); }), null, 38);
        }
        // A round tube around the dial, with a flared skirt behind it.
        Model3D Rim()
        {
            var m = new MeshGeometry3D(); const int Around = 72; var p = new List<double[]>(); for (int i = 0; i <= 14; i++) { double a = Math.PI * (1.12 - i * 1.32 / 14); p.Add(new[] { 91 + 10 * Math.Cos(a), 8 + 12 * Math.Sin(a), Math.Cos(a), Math.Sin(a) }); } p.Add(new[] { 92.0, -20, 1, -.4 });
            for (int i = 0; i <= Around; i++) foreach (var q in p) { double a = i * 2 * Math.PI / Around, c = Math.Cos(a), s = Math.Sin(a); m.Positions.Add(new Point3D(q[0] * c, q[0] * s, q[1])); m.Normals.Add(new Vector3D(q[2] * c, q[2] * s, q[3])); }
            for (int i = 0; i < Around; i++) for (int j = 0; j < p.Count - 1; j++) { int a = i * p.Count + j, b = a + p.Count; foreach (int k in new[] { a, a + 1, b, a + 1, b + 1, b }) m.TriangleIndices.Add(k); }
            var skin = new MaterialGroup(); skin.Children.Add(new DiffuseMaterial(Solid.B(paint.Light ? Color.FromRgb(214, 220, 224) : paint.Side))); skin.Children.Add(new SpecularMaterial(Solid.B(Color.FromRgb(210, 220, 190)), 26)); var g = new GeometryModel3D(m, skin) { BackMaterial = skin }; g.Freeze(); return g;
        }
    }

    // Gives a flat shape depth: a painted face, and a wall along every edge. Shapes have y down, the scene has y up.
    static class Solid
    {
        public static Brush B(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        static readonly double[] steps = { 0, .35, .75, 1 };
        // "deep" is half the thickness; "fine" is how many pixels the face is painted with per unit.
        public static Model3DGroup Make(Geometry g, double deep, double fine, Color[] face, Color side, Color? line, double lineWidth, Action<DrawingContext> extra = null)
        {
            var group = new Model3DGroup(); var wall = new MeshGeometry3D();
            foreach (var f in g.GetFlattenedPathGeometry(.12, ToleranceType.Absolute).Figures)
            {
                var p = new List<Point> { f.StartPoint }; foreach (var s in f.Segments) { var poly = s as PolyLineSegment; if (poly != null) p.AddRange(poly.Points); else p.Add(((LineSegment)s).Point); }
                for (int i = 0; i < p.Count; i++)
                {
                    Point a = p[i], b = p[(i + 1) % p.Count]; var dir = b - a; if (dir.Length < .001) continue; var n = new Vector3D(-dir.Y, -dir.X, 0); n.Normalize(); int at = wall.Positions.Count;
                    foreach (var q in new[] { new Point3D(a.X, -a.Y, deep), new Point3D(b.X, -b.Y, deep), new Point3D(b.X, -b.Y, -deep), new Point3D(a.X, -a.Y, -deep) }) { wall.Positions.Add(q); wall.Normals.Add(n); }
                    foreach (int k in new[] { 0, 1, 2, 0, 2, 3 }) wall.TriangleIndices.Add(at + k);
                }
            }
            var skin = new DiffuseMaterial(B(side)); group.Children.Add(new GeometryModel3D(wall, skin) { BackMaterial = skin });
            var box = g.Bounds; box.Inflate(1, 1);              // tight, so that its clear corners never hide a neighbour
            group.Children.Add(Sheet(box, deep, fine, c =>
            {
                var fill = new LinearGradientBrush(new GradientStopCollection(face.Select((x, i) => new GradientStop(x, steps[i]))), new Point(.25, 0), new Point(.7, 1));
                c.DrawGeometry(fill, null, g); c.PushClip(g); if (extra != null) extra(c); if (line != null) c.DrawGeometry(null, new Pen(B(line.Value), lineWidth), g); c.Pop();
            }));
            group.Freeze(); return group;
        }
        public static Model3D Picture(double half, double fine, Action<DrawingContext> draw) { var m = Sheet(new Rect(-half, -half, half * 2, half * 2), 0, fine, draw); m.Freeze(); return m; }
        static GeometryModel3D Sheet(Rect box, double z, double fine, Action<DrawingContext> draw)
        {
            int w = (int)Math.Ceiling(box.Width * fine), h = (int)Math.Ceiling(box.Height * fine); var v = new DrawingVisual();
            using (var c = v.RenderOpen()) { c.PushTransform(new MatrixTransform(w / box.Width, 0, 0, h / box.Height, -box.X * w / box.Width, -box.Y * h / box.Height)); draw(c); c.Pop(); }
            var r = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); r.Render(v); r.Freeze(); var skin = new ImageBrush(r); RenderOptions.SetBitmapScalingMode(skin, BitmapScalingMode.HighQuality);
            var m = new MeshGeometry3D { Positions = new Point3DCollection(new[] { new Point3D(box.Left, -box.Top, z), new Point3D(box.Left, -box.Bottom, z), new Point3D(box.Right, -box.Bottom, z), new Point3D(box.Right, -box.Top, z) }), TextureCoordinates = new PointCollection(new[] { new Point(0, 0), new Point(0, 1), new Point(1, 1), new Point(1, 0) }), TriangleIndices = new Int32Collection(new[] { 0, 1, 2, 0, 2, 3 }) };
            return new GeometryModel3D(m, new DiffuseMaterial(skin));
        }
    }
}
