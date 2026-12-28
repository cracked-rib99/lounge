using System;
using System.Collections.Generic;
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
    // The time as a solid object. Every look has its own model (see ClockModels); this holds the one being worn, sways it,
    // and swaps it: the old one shrinks away and the new one grows in its place.
    // One unit of the scene is one pixel of the 1080-high layout.
    class Clock : Canvas
    {
        const double Tall = 108, Pad = 60, Far = 760; public static DateTime? Fixed; public static int Slow = 1;   // both for tests only
        static DateTime Now { get { return Fixed ?? DateTime.Now; } }
        readonly Viewport3D view = new Viewport3D { ClipToBounds = false, IsHitTestVisible = false }; readonly ModelVisual3D all = new ModelVisual3D(); readonly Ellipse glow = new Ellipse();
        readonly AxisAngleRotation3D turn = new AxisAngleRotation3D(new Vector3D(0, 1, 0), 0), tilt = new AxisAngleRotation3D(new Vector3D(1, 0, 0), 0); readonly ScaleTransform zoom = new ScaleTransform(1, 1), pop = new ScaleTransform(1, 1);
        readonly Beat timer; readonly Dictionary<Look, ClockModel> made = new Dictionary<Look, ClockModel>(); ClockModel worn; Look look; string shown; int second = -1; double t; bool leaving;

        public Clock()
        {
            IsHitTestVisible = false; Height = Tall; LayoutTransform = zoom; RenderTransform = pop; RenderTransformOrigin = new Point(.5, .5); VerticalAlignment = VerticalAlignment.Center; Children.Add(glow); Children.Add(view);
            var lights = new Model3DGroup(); lights.Children.Add(new AmbientLight(Color.FromRgb(150, 150, 150))); lights.Children.Add(new DirectionalLight(Color.FromRgb(190, 190, 190), new Vector3D(.5, -.8, -.6))); lights.Children.Add(new DirectionalLight(Color.FromRgb(80, 80, 80), new Vector3D(-.8, .5, -.3)));
            view.Children.Add(new ModelVisual3D { Content = lights }); view.Children.Add(all); var tg = new Transform3DGroup(); tg.Children.Add(new RotateTransform3D(turn)); tg.Children.Add(new RotateTransform3D(tilt)); all.Transform = tg;
            timer = new Beat(30, dt => { t += dt; Pose(); }); Refresh();
        }

        public bool Calm { set { timer.Calm = value; } }
        public void Run(bool on) { if (on && !Ui.NoAnim) timer.Start(); else timer.Stop(); }
        // Larger on the opening page, where there is room for it.
        public void Size(double scale, int ms) { Ui.To(zoom, ScaleTransform.ScaleXProperty, scale, ms); Ui.To(zoom, ScaleTransform.ScaleYProperty, scale, ms); }

        void Pose()
        {
            double s = 0; var now = Time.Of(Now);
            if (Ui.NoAnim) { turn.Angle = -20 * worn.Sway; tilt.Angle = 9; }
            else { turn.Angle = (-16 + 13 * Math.Sin(t * .5)) * worn.Sway; tilt.Angle = 8 + 4 * Math.Sin(t * .37 + 1); double k = Math.Min(1, now.At.Millisecond / 190.0) - 1; s = 2.7 * k * k * k + 1.7 * k * k; }   // each second lands with a small overshoot
            foreach (var p in worn.Parts) p.Step(now, now.At.Second + s, t);
        }

        public Look Own; Look Wanted { get { return Own ?? Look.Now; } }      // Own: always this look, whatever Lounge wears
        // Called once a second, and when the look changes.
        public void Refresh()
        {
            if (worn == null || look != Wanted && Ui.NoAnim) Put(); else if (look != Wanted) Change();
            var now = Time.Of(Now); if (now.At.Second != second || now.Full != shown) { bool turned = now.Full != shown; second = now.At.Second; shown = now.Full; foreach (var p in worn.Parts) if (turned || p.EverySecond) p.Set(now, !Ui.NoAnim); Arrange(); }
            Pose();
        }
        void Scale(double to, int ms, IEasingFunction ease, Action then = null)
        {
            var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms * Slow)) { EasingFunction = ease }; if (then != null) a.Completed += (s, e) => then(); pop.BeginAnimation(ScaleTransform.ScaleXProperty, a); pop.BeginAnimation(ScaleTransform.ScaleYProperty, a.Clone());
        }
        void Change()
        {
            if (leaving) return; leaving = true;                // whatever is worn by the time it is gone comes next
            Scale(0, 170, new CubicEase { EasingMode = EasingMode.EaseIn }, () => { leaving = false; Put(); Scale(1, 420, new BackEase { Amplitude = .45, EasingMode = EasingMode.EaseOut }); });
        }
        void Put()
        {
            look = Wanted; if (!made.TryGetValue(look, out worn)) made[look] = worn = ClockModel.For(look); var now = Time.Of(Now); second = now.At.Second; shown = now.Full;
            foreach (var p in worn.Parts) p.Set(now, false); all.Children.Clear(); foreach (var p in worn.Parts) all.Children.Add(p.Body); glow.Fill = worn.Halo; Width = 0; Arrange(); if (Ui.NoAnim) { pop.BeginAnimation(ScaleTransform.ScaleXProperty, null); pop.BeginAnimation(ScaleTransform.ScaleYProperty, null); } Pose();
        }
        void Arrange()
        {
            double w = worn.Arrange(); if (Math.Abs(w - Width) < .01) return; Width = w; var first = worn.Parts.OfType<Device>().FirstOrDefault() ?? worn.Parts.First(p => !p.Under); glow.Width = first.Width + 62; glow.Height = 142; Ui.At(glow, first.Width / 2 - glow.Width / 2, Tall / 2 - glow.Height / 2);
            view.Width = w + Pad * 2; view.Height = Tall + Pad * 2; Ui.At(view, -Pad, -Pad); view.Camera = new PerspectiveCamera(new Point3D(0, 0, Far), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), 2 * Math.Atan(view.Width / 2 / Far) * 180 / Math.PI) { NearPlaneDistance = 300, FarPlaneDistance = 1300 };
        }
    }

    // Gives a flat shape depth: a painted face, and a wall along every edge. Shapes have y down, the scene has y up.
    static class Solid
    {
        // A gradient as a small picture. On a shape in space WPF paints a gradient anew for every picture of the screen, a picture only once.
        public static Brush Baked(Brush b, int w, int h) { var v = new DrawingVisual(); using (var d = v.RenderOpen()) d.DrawRectangle(b, null, new Rect(0, 0, w, h)); var r = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); r.Render(v); r.Freeze(); var i = new ImageBrush(r); i.Freeze(); return i; }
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
        public static GeometryModel3D Sheet(Rect box, double z, double fine, Action<DrawingContext> draw)
        {
            int w = (int)Math.Ceiling(box.Width * fine), h = (int)Math.Ceiling(box.Height * fine); var v = new DrawingVisual();
            using (var c = v.RenderOpen()) { c.PushTransform(new MatrixTransform(w / box.Width, 0, 0, h / box.Height, -box.X * w / box.Width, -box.Y * h / box.Height)); draw(c); c.Pop(); }
            var r = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); r.Render(v); r.Freeze(); var skin = new ImageBrush(r); RenderOptions.SetBitmapScalingMode(skin, BitmapScalingMode.HighQuality);
            var m = new MeshGeometry3D { Positions = new Point3DCollection(new[] { new Point3D(box.Left, -box.Top, z), new Point3D(box.Left, -box.Bottom, z), new Point3D(box.Right, -box.Bottom, z), new Point3D(box.Right, -box.Top, z) }), TextureCoordinates = new PointCollection(new[] { new Point(0, 0), new Point(0, 1), new Point(1, 1), new Point(1, 0) }), TriangleIndices = new Int32Collection(new[] { 0, 1, 2, 0, 2, 3 }) };
            return new GeometryModel3D(m, new DiffuseMaterial(skin));
        }

        // A colour as light falls on it from above: four steps for a painted face.
        public static Color[] Shades(Color c, double up = .34, double down = .2) { return new[] { Look.Mix(c, Colors.White, up), Look.Mix(c, Colors.White, up * .3), c, Look.Mix(c, Colors.Black, down) }; }
        public static Material Skin(Color c, double shine = 0) { if (shine <= 0) return new DiffuseMaterial(B(c)); var g = new MaterialGroup(); g.Children.Add(new DiffuseMaterial(B(c))); byte v = (byte)(shine * 255); g.Children.Add(new SpecularMaterial(B(Color.FromRgb(v, v, v)), 28)); return g; }
        // Gives off its own light, over nothing or over a colour.
        public static Material Lamp(Brush b, bool black = true) { var g = new MaterialGroup(); if (black) g.Children.Add(new DiffuseMaterial(Brushes.Black)); g.Children.Add(new EmissiveMaterial(b)); return g; }
        // Four corners anticlockwise from top left.
        public static GeometryModel3D Quad(Point3D a, Point3D b, Point3D c, Point3D d, Material m, double top = 0, double bottom = 1)
        {
            return new GeometryModel3D(new MeshGeometry3D { Positions = new Point3DCollection(new[] { a, b, c, d }), TextureCoordinates = new PointCollection(new[] { new Point(0, top), new Point(0, bottom), new Point(1, bottom), new Point(1, top) }), TriangleIndices = new Int32Collection(new[] { 0, 1, 2, 0, 2, 3 }) }, m);
        }
        public static GeometryModel3D Face(double w, double h, double z, Material m) { return Quad(new Point3D(-w / 2, h / 2, z), new Point3D(-w / 2, -h / 2, z), new Point3D(w / 2, -h / 2, z), new Point3D(w / 2, h / 2, z), m); }
        // A block, narrower at the front when "taper" is below one. Skins: front, sides, top and bottom.
        public static Model3DGroup Block(double w, double h, double d, Material front, Material side, Material cap, double taper = 1)
        {
            double x = w / 2, y = h / 2, z = d / 2, X = x * taper, Y = y * taper; var g = new Model3DGroup(); Point3D a = new Point3D(-X, Y, z), b = new Point3D(-X, -Y, z), c = new Point3D(X, -Y, z), e = new Point3D(X, Y, z), A = new Point3D(-x, y, -z), B = new Point3D(-x, -y, -z), C = new Point3D(x, -y, -z), E = new Point3D(x, y, -z);
            g.Children.Add(Quad(E, C, B, A, front)); g.Children.Add(Quad(A, B, b, a, side)); g.Children.Add(Quad(e, c, C, E, side)); g.Children.Add(Quad(A, a, e, E, cap)); g.Children.Add(Quad(b, B, C, c, cap)); g.Children.Add(Quad(a, b, c, e, front)); return g;
        }
        // Turned on a lathe round the z axis. Each step: radius, height, and the direction it faces.
        public static MeshGeometry3D Turned(IList<double[]> p, int around)
        {
            var m = new MeshGeometry3D();
            for (int i = 0; i <= around; i++) for (int j = 0; j < p.Count; j++) { var q = p[j]; double a = i * 2 * Math.PI / around, c = Math.Cos(a), s = Math.Sin(a); m.Positions.Add(new Point3D(q[0] * c, q[0] * s, q[1])); m.Normals.Add(new Vector3D(q[2] * c, q[2] * s, q[3])); m.TextureCoordinates.Add(new Point(i / (double)around, j / (p.Count - 1.0))); }
            for (int i = 0; i < around; i++) for (int j = 0; j < p.Count - 1; j++) { int a = i * p.Count + j, b = a + p.Count; foreach (int k in new[] { a, a + 1, b, a + 1, b + 1, b }) m.TriangleIndices.Add(k); }
            return m;
        }
        public static GeometryModel3D Ball(double r, Material skin, int fine = 28) { var p = new List<double[]>(); for (int i = 0; i <= fine / 2; i++) { double a = Math.PI * (.5 - i / (fine / 2.0)); p.Add(new[] { r * Math.Cos(a), r * Math.Sin(a), Math.Cos(a), Math.Sin(a) }); } return new GeometryModel3D(Turned(p, fine), skin) { BackMaterial = skin }; }
        // A round tube, "in" and "out" from the middle, with a skirt behind it.
        public static GeometryModel3D Hoop(double inner, double outer, double high, Material skin)
        {
            double mid = (inner + outer) / 2, half = (outer - inner) / 2; var p = new List<double[]>(); for (int i = 0; i <= 14; i++) { double a = Math.PI * (1.12 - i * 1.32 / 14); p.Add(new[] { mid + half * Math.Cos(a), high * .66 + high * Math.Sin(a), Math.Cos(a), Math.Sin(a) }); } p.Add(new[] { mid, -20, 1, -.4 });
            return new GeometryModel3D(Turned(p, 72), skin) { BackMaterial = skin };
        }
        public static Geometry Rounded(double w, double h, double r) { return new RectangleGeometry(new Rect(-w / 2, -h / 2, w, h), r, r); }
    }
}
