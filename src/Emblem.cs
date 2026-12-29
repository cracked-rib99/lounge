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
        public const string Play = "Continue", Games = "Games", Systems = "Systems", Recent = "Recent", Favs = "Favourites", Search = "Search", Settings = "Settings", Power = "Power", Extras = "Extras", Pictures = "Pictures", History = "Play history", Trophy = "Achievements";
        const double D = 400;                               // the orb's core at scale 1
        readonly Ellipse lens, picture; readonly Dictionary<string, Viewport3D> views = new Dictionary<string, Viewport3D>(); Viewport3D view; readonly Transform3DGroup pose = new Transform3DGroup();      // each sign has a view of its own that stays, so showing it again sends nothing to the graphics card
        readonly AxisAngleRotation3D turn = new AxisAngleRotation3D(new Vector3D(0, 1, 0), 0), tilt = new AxisAngleRotation3D(new Vector3D(1, 0, 0), 0), roll = new AxisAngleRotation3D(new Vector3D(0, 0, 1), 0), flip = new AxisAngleRotation3D(new Vector3D(0, 1, 0), 0);
        string shown, cover, wanted; int minute; double spin, t; static readonly Dictionary<string, Model3DGroup> made = new Dictionary<string, Model3DGroup>();

        static readonly Brush fade = Fade(); static Brush Fade() { var fade = new RadialGradientBrush(Color.FromArgb(150, 0, 0, 0), Color.FromArgb(0, 0, 0, 0)); fade.GradientStops.Insert(1, new GradientStop(Color.FromArgb(140, 0, 0, 0), .6)); fade.Freeze(); return fade; }

        public Emblem()
        {
            IsHitTestVisible = false; Opacity = 0;
            var dark = new RadialGradientBrush { GradientOrigin = new Point(.5, .42) };
            dark.GradientStops.Add(new GradientStop(Color.FromArgb(238, 58, 124, 6), 0)); dark.GradientStops.Add(new GradientStop(Color.FromArgb(236, 14, 54, 0), .48)); dark.GradientStops.Add(new GradientStop(Color.FromArgb(190, 14, 56, 0), .68)); dark.GradientStops.Add(new GradientStop(Color.FromArgb(0, 60, 120, 0), 1)); dark.Freeze();
            lens = new Ellipse { Width = D * .97, Height = D * .97, Fill = dark }; Children.Add(Ui.At(lens, -lens.Width / 2, -lens.Height / 2));
            picture = new Ellipse { Width = D * .9, Height = D * .9 }; Children.Add(Ui.At(picture, -picture.Width / 2, -picture.Height / 2));

            foreach (var r in new[] { roll, turn, tilt, flip }) pose.Children.Add(new RotateTransform3D(r)); Pose();
        }
        Viewport3D View()
        {
            var view = new Viewport3D { Width = D, Height = D, ClipToBounds = false, Camera = new PerspectiveCamera(new Point3D(0, 0, 640), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), 34) };
            var lights = new Model3DGroup(); lights.Children.Add(new AmbientLight(Color.FromRgb(158, 158, 158))); lights.Children.Add(new DirectionalLight(Color.FromRgb(190, 190, 190), new Vector3D(.5, -.8, -.6))); lights.Children.Add(new DirectionalLight(Color.FromRgb(70, 70, 70), new Vector3D(-.8, .5, -.3))); view.Children.Add(new ModelVisual3D { Content = lights });
            view.Children.Add(new ModelVisual3D { Transform = pose }); Children.Add(Ui.At(view, -D / 2, -D / 2)); return view;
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
            shown = what; spin = 0; minute = DateTime.Now.Minute; string key = what == Recent ? "" : what; Model3DGroup m; if (!made.TryGetValue(key, out m) || key == "") made[key] = m = Build(what);
            Viewport3D next; if (!views.TryGetValue(key, out next)) views[key] = next = View(); var held = (ModelVisual3D)next.Children[1]; if (held.Content != m) held.Content = m; if (view != null && view != next) view.Visibility = Visibility.Hidden; view = next; view.Visibility = Visibility.Visible; Pose();
        }
        void Cover(string path)
        {
            picture.Visibility = path == null ? Visibility.Collapsed : Visibility.Visible; if (path == null) return; if (path == cover && picture.Fill != null) { Ui.To(picture, OpacityProperty, 1, 260); return; }
            Action<BitmapSource> put = b => { if (b == null) return; var f = new ImageBrush(b); f.Freeze(); picture.Fill = f; if (wanted == Play) Ui.To(picture, OpacityProperty, 1, 260); };
            Func<BitmapSource> load = () => { try { var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = 420; b.UriSource = new Uri(path); b.EndInit(); b.Freeze();
                // Faded towards the edge here, once: a mask on the window would be worked out again in every frame.
                var f = new ImageBrush(b) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top, Viewbox = new Rect(0, .06, 1, .94) }; const int N = 720; var v = new DrawingVisual(); using (var d = v.RenderOpen()) { d.PushOpacityMask(fade); d.DrawEllipse(f, null, new Point(N / 2, N / 2), N / 2, N / 2); } var r = new RenderTargetBitmap(N, N, 96, 96, PixelFormats.Pbgra32); r.Render(v); r.Freeze(); return r; } catch (Exception) { return null; } };
            picture.Fill = null; if (Ui.NoAnim) put(load()); else Press.Run(load).ContinueWith(x => Dispatcher.BeginInvoke((Action)(() => { if (cover == path) put(x.Result); })));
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
                case Extras: Func<double, double, double, Geometry> twinkle = (x, y, r) => Geometry.Parse(FormattableString.Invariant($"M {x},{y - r} Q {x + r * .12},{y - r * .12} {x + r},{y} Q {x + r * .12},{y + r * .12} {x},{y + r} Q {x - r * .12},{y + r * .12} {x - r},{y} Q {x - r * .12},{y - r * .12} {x},{y - r} Z")); return Join(twinkle(-18, 14, 86), twinkle(58, -54, 44), twinkle(56, 60, 30));
                case Pictures: return Less(Join(Bar(-96, -52, 192, 124, 18), Bar(-38, -74, 76, 40, 10)), Ring(0, 10, 47, 34), Dot(72, -30, 7));
                case History: return Join(Bar(-88, 20, 36, 62, 7), Bar(-41, -22, 36, 104, 7), Bar(6, -52, 36, 134, 7), Bar(53, -84, 36, 166, 7));
                case Trophy: return Join(Geometry.Parse("M -48,-84 L 48,-84 C 48,-20 34,6 0,14 C -34,6 -48,-20 -48,-84 Z"), Less(Ring(-52, -48, 32, 18), Bar(-48, -84, 60, 80, 0)), Less(Ring(52, -48, 32, 18), Bar(-12, -84, 60, 80, 0)), Bar(-9, 8, 18, 44, 2), Bar(-30, 44, 60, 16, 5), Bar(-46, 62, 92, 22, 6));
                case Power: return Join(Less(Ring(0, 10, 76, 54), Bar(-30, -100, 60, 88, 0)), Bar(-12, -90, 24, 88, 12));
                case Search: return Join(Ring(-20, -20, 62, 43), Bar(24, -11.5, 78, 23, 11, 45));
                default:
                    var g = new List<Geometry> { Dot(0, 0, 68) }; for (int i = 0; i < 8; i++) { var tooth = Geometry.Parse("M -19,-60 L -13,-95 L 13,-95 L 19,-60 Z").Clone(); tooth.Transform = new RotateTransform(i * 45); g.Add(tooth); } return Less(Join(g.ToArray()), Dot(0, 0, 30));
            }
        }

        static readonly Color[] face = { Color.FromRgb(255, 255, 206), Color.FromRgb(246, 244, 96), Color.FromRgb(196, 226, 34), Color.FromRgb(150, 206, 20) };
        static Model3DGroup Build(string what)
        {
            Action<DrawingContext> sheen = c => { for (int i = 0; i < 2; i++) for (int k = 0; k < 10; k++) { double a = i * Math.PI + .5 + k * .05, w = .55 - k * .05; c.DrawGeometry(Ui.B(24, 255, 255, 255), null, Geometry.Parse(FormattableString.Invariant($"M 0,0 L {140 * Math.Cos(a):0.#},{140 * Math.Sin(a):0.#} L {140 * Math.Cos(a + w):0.#},{140 * Math.Sin(a + w):0.#} Z"))); } };
            return Solid.Make(Sign(what), 17, 2.33, face, Color.FromRgb(118, 200, 22), Color.FromRgb(255, 255, 232), 5, what == Games ? sheen : null);
        }
    }
}
