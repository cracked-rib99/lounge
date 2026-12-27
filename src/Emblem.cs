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
    // What the orb holds: a solid sign for the choice that is lit, turning slowly inside the glass.
    class Emblem : Canvas
    {
        public const string Play = "Continue", Games = "Games", Systems = "Systems", Recent = "Recent", Favs = "Favourites", Search = "Search", Settings = "Settings";
        const double D = 400;                               // the orb's core at scale 1
        readonly Ellipse lens, picture; readonly Viewport3D view; readonly ModelVisual3D holder = new ModelVisual3D();
        readonly AxisAngleRotation3D turn = new AxisAngleRotation3D(new Vector3D(0, 1, 0), 0), tilt = new AxisAngleRotation3D(new Vector3D(1, 0, 0), 0), roll = new AxisAngleRotation3D(new Vector3D(0, 0, 1), 0), flip = new AxisAngleRotation3D(new Vector3D(0, 1, 0), 0);
        string shown, cover, wanted; int minute; double spin, t; static readonly Dictionary<string, Model3DGroup> made = new Dictionary<string, Model3DGroup>();

        public Emblem()
        {
            IsHitTestVisible = false; Opacity = 0;
            var dark = new RadialGradientBrush { GradientOrigin = new Point(.5, .42) };
            dark.GradientStops.Add(new GradientStop(Color.FromArgb(238, 58, 124, 6), 0)); dark.GradientStops.Add(new GradientStop(Color.FromArgb(236, 14, 54, 0), .48)); dark.GradientStops.Add(new GradientStop(Color.FromArgb(190, 14, 56, 0), .68)); dark.GradientStops.Add(new GradientStop(Color.FromArgb(0, 60, 120, 0), 1)); dark.Freeze();
            lens = new Ellipse { Width = D * .97, Height = D * .97, Fill = dark }; Children.Add(Ui.At(lens, -lens.Width / 2, -lens.Height / 2));
            var fade = new RadialGradientBrush(Color.FromArgb(150, 0, 0, 0), Color.FromArgb(0, 0, 0, 0)); fade.GradientStops.Insert(1, new GradientStop(Color.FromArgb(140, 0, 0, 0), .6)); fade.Freeze();
            picture = new Ellipse { Width = D * .9, Height = D * .9, OpacityMask = fade }; Children.Add(Ui.At(picture, -picture.Width / 2, -picture.Height / 2));

            view = new Viewport3D { Width = D, Height = D, ClipToBounds = false, Camera = new PerspectiveCamera(new Point3D(0, 0, 640), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), 34) };
            var lights = new Model3DGroup(); lights.Children.Add(new AmbientLight(Color.FromRgb(158, 158, 158))); lights.Children.Add(new DirectionalLight(Color.FromRgb(190, 190, 190), new Vector3D(.5, -.8, -.6))); lights.Children.Add(new DirectionalLight(Color.FromRgb(70, 70, 70), new Vector3D(-.8, .5, -.3))); view.Children.Add(new ModelVisual3D { Content = lights });
            var tg = new Transform3DGroup(); foreach (var r in new[] { roll, turn, tilt, flip }) tg.Children.Add(new RotateTransform3D(r)); holder.Transform = tg; view.Children.Add(holder); Children.Add(Ui.At(view, -D / 2, -D / 2)); Pose();
        }

        // Called on every frame of the orb.
        public void Step(double seconds) { if (Opacity == 0) return; t += seconds; if (shown == Settings) spin += seconds * 26; else if (shown == Games) spin += seconds * 40; if (shown == Recent && DateTime.Now.Minute != minute) Swap(shown); Pose(); }
        void Pose()
        {
            if (Ui.NoAnim) { turn.Angle = -20; tilt.Angle = 9; roll.Angle = 0; return; }
            double swing = shown == Settings || shown == Games ? 26 : 30; turn.Angle = -6 + swing * Math.Sin(t * .8); tilt.Angle = 7 + 6 * Math.Sin(t * .57 + 1); roll.Angle = -spin % 360;
        }

        // The old sign turns away edge on, the new one comes round behind it. Null leaves the orb as it is by itself.
        public void Show(string what, string picturePath = null)
        {
            if (what == wanted && picturePath == cover) return; bool same = what == wanted; wanted = what; Cover(what == Play ? picturePath : null); cover = picturePath; if (same) return;
            if (what == null) { Ui.To(this, OpacityProperty, 0, 260); return; }
            bool empty = Opacity < .05; Ui.To(this, OpacityProperty, 1, 260);
            if (Ui.NoAnim || empty) { Swap(what); In(); return; }
            var a = new DoubleAnimation(90, TimeSpan.FromMilliseconds(110)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } }; a.Completed += (s, e) => { if (wanted == what) { Swap(what); In(); } }; flip.BeginAnimation(AxisAngleRotation3D.AngleProperty, a);
        }
        void In() { Ui.From(flip, AxisAngleRotation3D.AngleProperty, -90, 0, 340); }
        void Swap(string what)
        {
            shown = what; spin = 0; minute = DateTime.Now.Minute; string key = what == Recent ? "" : what; Model3DGroup m; if (!made.TryGetValue(key, out m) || key == "") made[key] = m = Solid(Sign(what), what == Games); holder.Content = m; Pose();
        }
        void Cover(string path)
        {
            picture.Visibility = path == null ? Visibility.Collapsed : Visibility.Visible; if (path == null) return; if (path == cover && picture.Fill != null) { Ui.To(picture, OpacityProperty, 1, 260); return; }
            Action<BitmapSource> put = b => { if (b == null) return; var f = new ImageBrush(b) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top, Viewbox = new Rect(0, .06, 1, .94) }; f.Freeze(); picture.Fill = f; if (wanted == Play) Ui.To(picture, OpacityProperty, 1, 260); };
            Func<BitmapSource> load = () => { try { var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = 420; b.UriSource = new Uri(path); b.EndInit(); b.Freeze(); return b; } catch (Exception) { return null; } };
            picture.Fill = null; if (Ui.NoAnim) put(load()); else Task.Run(load).ContinueWith(x => Dispatcher.BeginInvoke((Action)(() => { if (cover == path) put(x.Result); })));
        }

        // ---- the signs, about 100 units from the middle to the edge, y down
        static Geometry Ring(double x, double y, double outer, double inner) { return Less(new EllipseGeometry(new Point(x, y), outer, outer), new EllipseGeometry(new Point(x, y), inner, inner)); }
        static Geometry Dot(double x, double y, double r) { return new EllipseGeometry(new Point(x, y), r, r); }
        static Geometry Bar(double x, double y, double w, double h, double round, double angle = 0, double cx = 0, double cy = 0) { return new RectangleGeometry(new Rect(x, y, w, h), round, round, new RotateTransform(angle, cx, cy)); }
        static Geometry Join(params Geometry[] g) { var a = g[0]; for (int i = 1; i < g.Length; i++) a = Geometry.Combine(a, g[i], GeometryCombineMode.Union, null, .05, ToleranceType.Absolute); return a; }
        static Geometry Less(Geometry a, params Geometry[] b) { foreach (var x in b) a = Geometry.Combine(a, x, GeometryCombineMode.Exclude, null, .05, ToleranceType.Absolute); return a; }
        static Geometry Soft(string path, double round) { var g = Geometry.Parse(path); return Join(g, g.GetWidenedPathGeometry(new Pen(Brushes.Black, round) { LineJoin = PenLineJoin.Round }, .05, ToleranceType.Absolute)); }
        static Geometry Sign(string what)
        {
            switch (what)
            {
                case Play: return Soft("M -40,-62 L 66,0 L -40,62 Z", 26);
                case Games: return Less(Ring(0, 0, 96, 13), Ring(0, 0, 33, 28));
                case Systems:
                    return Less(Geometry.Parse("M -46,-52 C -20,-58 20,-58 46,-52 C 84,-46 96,-8 101,32 C 105,66 74,76 56,46 C 46,30 40,24 24,24 L -24,24 C -40,24 -46,30 -56,46 C -74,76 -105,66 -101,32 C -96,-8 -84,-46 -46,-52 Z"),
                        Join(Bar(-55, -40, 13, 41, 2), Bar(-69, -26, 41, 13, 2)), Dot(49, -36, 7.5), Dot(49, -5, 7.5), Dot(33.5, -20.5, 7.5), Dot(64.5, -20.5, 7.5), Ring(0, -22, 16, 11));
                case Recent:
                    var now = DateTime.Now; var parts = new List<Geometry> { Ring(0, 0, 96, 80), Dot(0, 0, 10), Bar(-6, -46, 12, 52, 6, now.Hour % 12 * 30 + now.Minute * .5), Bar(-4.5, -68, 9, 74, 4.5, now.Minute * 6) };
                    for (int i = 0; i < 12; i++) parts.Add(Bar(i % 3 == 0 ? -4 : -2.5, -82, i % 3 == 0 ? 8 : 5, i % 3 == 0 ? 15 : 9, 1, i * 30)); return Join(parts.ToArray());
                case Favs: return Soft("M " + string.Join(" L ", Enumerable.Range(0, 10).Select(i => { double a = i * Math.PI / 5, r = i % 2 == 0 ? 88 : 41; return FormattableString.Invariant($"{r * Math.Sin(a):0.##},{5 - r * Math.Cos(a):0.##}"); })) + " Z", 15);
                case Search: return Join(Ring(-20, -20, 62, 43), Bar(24, -11.5, 78, 23, 11, 45));
                default:
                    var g = new List<Geometry> { Dot(0, 0, 68) }; for (int i = 0; i < 8; i++) { var tooth = Geometry.Parse("M -19,-60 L -13,-95 L 13,-95 L 19,-60 Z").Clone(); tooth.Transform = new RotateTransform(i * 45); g.Add(tooth); } return Less(Join(g.ToArray()), Dot(0, 0, 30));
            }
        }

        // Gives a flat sign depth: a painted face, and a wall along every edge.
        static Model3DGroup Solid(Geometry g, bool disc)
        {
            const double deep = 17, half = 110; const int px = 512; var group = new Model3DGroup(); var wall = new MeshGeometry3D();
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
            var side = new DiffuseMaterial(Ui.B(255, 118, 200, 22)); group.Children.Add(new GeometryModel3D(wall, side) { BackMaterial = side });
            var v = new DrawingVisual();
            using (var c = v.RenderOpen())
            {
                c.PushTransform(new MatrixTransform(px / (half * 2), 0, 0, px / (half * 2), px / 2.0, px / 2.0));
                var fill = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Color.FromRgb(255, 255, 206), 0), new GradientStop(Color.FromRgb(246, 244, 96), .35), new GradientStop(Color.FromRgb(196, 226, 34), .75), new GradientStop(Color.FromRgb(150, 206, 20), 1) }, new Point(.25, 0), new Point(.7, 1));
                c.DrawGeometry(fill, null, g); c.PushClip(g);
                if (disc) for (int i = 0; i < 2; i++) for (int k = 0; k < 10; k++) { double a = i * Math.PI + .5 + k * .05, w = .55 - k * .05; c.DrawGeometry(Ui.B(24, 255, 255, 255), null, Geometry.Parse(FormattableString.Invariant($"M 0,0 L {140 * Math.Cos(a):0.#},{140 * Math.Sin(a):0.#} L {140 * Math.Cos(a + w):0.#},{140 * Math.Sin(a + w):0.#} Z"))); }
                c.DrawGeometry(null, new Pen(Ui.B(255, 255, 255, 232), 5), g); c.Pop(); c.Pop();
            }
            var r = new RenderTargetBitmap(px, px, 96, 96, PixelFormats.Pbgra32); r.Render(v); r.Freeze();
            var face = new MeshGeometry3D { Positions = new Point3DCollection(new[] { new Point3D(-half, half, deep), new Point3D(-half, -half, deep), new Point3D(half, -half, deep), new Point3D(half, half, deep) }), TextureCoordinates = new PointCollection(new[] { new Point(0, 0), new Point(0, 1), new Point(1, 1), new Point(1, 0) }), TriangleIndices = new Int32Collection(new[] { 0, 1, 2, 0, 2, 3 }) };
            var skin = new ImageBrush(r); RenderOptions.SetBitmapScalingMode(skin, BitmapScalingMode.HighQuality); group.Children.Add(new GeometryModel3D(face, new DiffuseMaterial(skin))); group.Freeze(); return group;
        }
    }
}
