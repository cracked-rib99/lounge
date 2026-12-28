using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace Lounge
{
    // A moment, as Windows writes it: "10:08 AM" is Main "10:08", Tail "AM", Hour "10" and Minute "08".
    class Time
    {
        public DateTime At; public string Full, Main, Tail, Hour, Minute;
        public static Time Of(DateTime at)
        {
            string s = at.ToShortTimeString(); int a = s.IndexOfAny("0123456789".ToCharArray()), b = s.LastIndexOfAny("0123456789".ToCharArray()); if (a < 0) { s = at.ToString("HH:mm", CultureInfo.InvariantCulture); a = 0; b = 4; }
            var t = new Time { At = at, Full = s, Main = s.Substring(a, b - a + 1), Tail = (s.Substring(0, a) + s.Substring(b + 1)).Trim() }; t.Hour = new string(t.Main.TakeWhile(char.IsDigit).ToArray()); t.Minute = at.ToString("mm", CultureInfo.InvariantCulture); return t;
        }
    }

    // A piece of a clock. Pieces stand in a row, or behind the whole row when Under.
    abstract class Part
    {
        public readonly ModelVisual3D Body = new ModelVisual3D(); public readonly TranslateTransform3D Place = new TranslateTransform3D(); public double Width; public bool EverySecond, Under;
        protected Part() { Body.Transform = Place; }
        // The text changed (or a second passed, for those that ask). "move": show the change happening.
        public virtual void Set(Time t, bool move) { }
        // Every frame. "second" runs smoothly, "clock" is the time since start.
        public virtual void Step(Time t, double second, double clock) { }
        public ModelVisual3D Put(Model3D m, double x = 0, double y = 0, double z = 0, params Rotation3D[] turns)
        {
            var g = new Transform3DGroup(); foreach (var r in turns) g.Children.Add(new RotateTransform3D(r)); g.Children.Add(new TranslateTransform3D(x, y, z)); var v = new ModelVisual3D { Content = m, Transform = g }; Body.Children.Add(v); return v;
        }
        protected static AxisAngleRotation3D Axis(double x, double y, double z, double angle = 0) { return new AxisAngleRotation3D(new Vector3D(x, y, z), angle); }
        protected static void Animate(AxisAngleRotation3D a, double from, double to, int ms, IEasingFunction ease, Action then, int wait = 0) { var k = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms * Clock.Slow)) { EasingFunction = ease, BeginTime = TimeSpan.FromMilliseconds(wait * Clock.Slow) }; if (then != null) k.Completed += (s, e) => then(); a.BeginAnimation(AxisAngleRotation3D.AngleProperty, k); }
        protected static void Stop(AxisAngleRotation3D a, double at) { a.BeginAnimation(AxisAngleRotation3D.AngleProperty, null); a.Angle = at; }
    }

    // Solid letters in one style.
    class Letters
    {
        readonly Typeface face; readonly Color[] paint; readonly Color side; readonly Color? line; readonly double lineWidth, deep, rise, lean; readonly Dictionary<string, Model3DGroup[]> made = new Dictionary<string, Model3DGroup[]>(); public readonly double Cap;
        public Letters(string font, FontWeight weight, Color[] paint, Color side, Color? line, double lineWidth = 3.2, double deep = 15, bool slant = false)
        {
            face = new Typeface(new FontFamily(font), FontStyles.Normal, weight, FontStretches.Normal); lean = slant ? .27 : 0; this.paint = paint; this.side = side; this.line = line; this.lineWidth = lineWidth; this.deep = deep; var b = Shape('0').BuildGeometry(new Point()).Bounds; Cap = b.Height; rise = b.Top + b.Height / 2;
        }
        FormattedText Shape(char c) { return new FormattedText(c.ToString(), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, 100, Brushes.Black, 1); }
        public double Width(char c, double em) { return Shape(c).WidthIncludingTrailingWhitespace * em / 100 * (c == ' ' ? 1.1 : 1) + em * .055; }
        public Model3DGroup Make(char c, double em) { var two = Pair(c, em); var m = new Model3DGroup(); m.Children.Add(two[0]); m.Children.Add(two[1]); m.Freeze(); return m; }
        // The walls and the face, 100 units to the em, centred on the middle of a digit. Slanted letters are made upright and then leaned over,
        // so that the clear corners of one face stay off the letter next to it.
        public Model3DGroup[] Pair(char c, double em)
        {
            Model3DGroup[] m; string key = c + "/" + em; if (made.TryGetValue(key, out m)) return m; var f = Shape(c); var g = f.BuildGeometry(new Point(-f.WidthIncludingTrailingWhitespace / 2, -rise)); double k = em / 100; m = new[] { new Model3DGroup(), new Model3DGroup() };
            if (!g.IsEmpty()) { var b = Solid.Make(g, deep, 2.4, paint, side, line, lineWidth); var t = new MatrixTransform3D(new Matrix3D(k, 0, 0, 0, k * lean, k, 0, 0, 0, 0, k, 0, 0, 0, 0, 1)); for (int i = 0; i < 2; i++) { m[i].Children.Add(b.Children[i]); m[i].Transform = t; } }
            foreach (var x in m) x.Freeze(); return made[key] = m;
        }
    }

    // Thick numerals in a row. The ones that change turn over.
    class Numerals : Part
    {
        class Cell { public char C; public double Em, Width; public readonly ModelVisual3D Wall = new ModelVisual3D(), Face = new ModelVisual3D(); public readonly AxisAngleRotation3D Flip = Axis(1, 0, 0); public readonly TranslateTransform3D Place = new TranslateTransform3D(); public void Show(Model3DGroup[] m) { Wall.Content = m[0]; Face.Content = m[1]; } }
        readonly ModelVisual3D walls = new ModelVisual3D(), faces = new ModelVisual3D();       // all walls are drawn before any face: a face is clear around its letter, and would hide what is drawn behind it later
        readonly Letters letters; readonly double em, small, z; readonly List<Cell> cells = new List<Cell>(); readonly Func<Time, string> what;
        public Numerals(Letters letters, double em = 54, double small = 26, Func<Time, string> what = null, double z = 0) { this.letters = letters; this.em = em; this.small = small; this.z = z; this.what = what ?? (t => t.Full); Body.Children.Add(walls); Body.Children.Add(faces); }
        public override void Set(Time t, bool move)
        {
            string now = what(t);
            while (cells.Count > now.Length) { cells.RemoveAt(0); walls.Children.RemoveAt(0); faces.Children.RemoveAt(0); }      // counted from the right, so 9:59 turns over into 10:00
            while (cells.Count < now.Length) { var cell = new Cell(); var g = new Transform3DGroup(); g.Children.Add(new RotateTransform3D(cell.Flip)); g.Children.Add(cell.Place); cell.Wall.Transform = cell.Face.Transform = g; cells.Insert(0, cell); walls.Children.Insert(0, cell.Wall); faces.Children.Insert(0, cell.Face); }
            for (int i = 0; i < now.Length; i++)
            {
                var c = cells[i]; if (c.C == now[i] && move) continue; c.C = now[i]; c.Em = char.IsDigit(now[i]) || now[i] == ':' || now[i] == '.' && i < 3 ? em : small; c.Width = letters.Width(c.C, c.Em);
                if (!move) { Stop(c.Flip, 0); c.Show(letters.Pair(c.C, c.Em)); continue; }
                Animate(c.Flip, 0, 90, 150, new QuadraticEase { EasingMode = EasingMode.EaseIn }, () => { c.Show(letters.Pair(c.C, c.Em)); Ui.From(c.Flip, AxisAngleRotation3D.AngleProperty, -90, 0, 380); }, (now.Length - 1 - i) * 45);
            }
            Width = cells.Sum(c => c.Width); double x = -Width / 2; foreach (var c in cells) { c.Place.OffsetX = x + c.Width / 2; c.Place.OffsetY = c.Em == em ? 0 : -(em - c.Em) * letters.Cap / 200; c.Place.OffsetZ = z; x += c.Width; }   // small letters stand on the same line
        }
    }

    // A dial with hands, 100 units from the middle to the edge. What lies under the hands is up to the look.
    class Dial : Part
    {
        readonly ModelVisual3D inside = new ModelVisual3D(); readonly AxisAngleRotation3D hour = Axis(0, 0, 1), minute = Axis(0, 0, 1), sweep = Axis(0, 0, 1); public Action<Time> OnSet; public Action<double> OnStep; public readonly double R;
        public Dial(double r) { R = r; Width = r * 2; inside.Transform = new ScaleTransform3D(r / 100, r / 100, r / 100); Body.Children.Add(inside); }
        public ModelVisual3D Add(Model3D m, double z = 0, Rotation3D spin = null) { var g = new Transform3DGroup(); if (spin != null) g.Children.Add(new RotateTransform3D(spin)); g.Children.Add(new TranslateTransform3D(0, 0, z)); var v = new ModelVisual3D { Content = m, Transform = g }; inside.Children.Add(v); return v; }
        public Dial Plate(Brush b, double r = 90) { Add(Solid.Picture(r, 2.4, d => d.DrawEllipse(b, null, new Point(), r, r)), -4); return this; }
        public Dial Paint(Action<DrawingContext> draw, double z = -3, double half = 100) { Add(Solid.Picture(half, 2.4, draw), z); return this; }
        public Dial Rim(Color c, double shine = .85, double inner = 81, double outer = 101, double high = 12) { Add(Solid.Hoop(inner, outer, high, Solid.Skin(c, shine))); return this; }
        public Dial Ticks(Color[] face, Color side, int big = 3, double at = 78, Func<int, bool> skip = null)
        {
            var g = new GeometryGroup { FillRule = FillRule.Nonzero }; for (int i = 0; i < 12; i++) { if (skip != null && skip(i)) continue; bool b = i % big == 0; g.Children.Add(new RectangleGeometry(new Rect(b ? -4.5 : -2.5, -at, b ? 9 : 5, b ? 19 : 10), 2, 2, new RotateTransform(i * 30))); }
            Add(Solid.Make(g, 3, 2.4, face, side, null, 0)); return this;
        }
        // Glossy buttons at 12, 3, 6 and 9.
        public Dial Buttons(double at, double r, params Color[] c)
        {
            for (int i = 0; i < 4; i++) { double a = i * Math.PI / 2; var m = Solid.Ball(r, Solid.Skin(c[i], .8)).Clone(); m.Transform = new ScaleTransform3D(1, 1, .55); var g = new Model3DGroup(); g.Children.Add(m); g.Transform = new TranslateTransform3D(at * Math.Sin(a), at * Math.Cos(a), 0); Add(g); } return this;
        }
        static Geometry Bar(double x, double y, double w, double h, double r) { return new RectangleGeometry(new Rect(x, y, w, h), r, r); }
        public Dial Hands(Color[] face, Color side, Color? line, Color fire, double z = 9)
        {
            Add(Solid.Make(Bar(-6.5, -45, 13, 56, 6.5), 4, 2.4, face, side, line, 2.5), z, hour); Add(Solid.Make(Bar(-4.8, -68, 9.6, 82, 4.8), 4, 2.4, face, side, line, 2), z + 10, minute);
            var hot = new[] { Look.Mix(fire, Colors.White, .45), fire, fire, Look.Mix(fire, Colors.Black, .2) }; Color dark = Look.Mix(fire, Colors.Black, .45);
            Add(Solid.Make(Bar(-1.9, -74, 3.8, 98, 1.9), 2, 2.4, hot, dark, null, 0), z + 18, sweep); Add(Solid.Make(new EllipseGeometry(new Point(), 9.5, 9.5), 5, 2.4, hot, dark, null, 0), z + 21); return this;
        }
        public Dial Glass(int strength = 105)
        {
            var shine = new LinearGradientBrush(Color.FromArgb((byte)strength, 255, 255, 255), Color.FromArgb(8, 255, 255, 255), 90); shine.Freeze(); Add(Solid.Picture(90, 2.4, d => { d.PushTransform(new RotateTransform(-24)); d.DrawEllipse(shine, null, new Point(0, -48), 56, 28); d.Pop(); }), 40); return this;
        }
        public override void Set(Time t, bool move) { if (OnSet != null) OnSet(t); }
        public override void Step(Time t, double second, double clock) { sweep.Angle = -second * 6; minute.Angle = -(t.At.Minute * 6 + t.At.Second * .1); hour.Angle = -(t.At.Hour % 12 * 30 + t.At.Minute * .5); if (OnStep != null) OnStep(clock); }
    }

    // Something with a screen: a printed body, raised buttons, and a picture that is drawn again when the time changes.
    class Device : Part
    {
        const double Fine = 3; readonly List<Tuple<Rect, RenderTargetBitmap, Action<DrawingContext, Time>>> screens = new List<Tuple<Rect, RenderTargetBitmap, Action<DrawingContext, Time>>>(); public readonly double Deep;
        public Device(double w, Geometry outline, double deep, Color body, Action<Brushwork, DrawingContext> print = null, Color? line = null) { Width = w; Deep = deep; Put(Solid.Make(outline, deep, Fine, Solid.Shades(body), Look.Mix(body, Colors.Black, .34), line ?? Look.Mix(body, Colors.White, .4), 1.6, d => { if (print != null) print(new Brushwork(d), d); })); }
        // The screen is given by its middle and size; drawing starts from its middle, y down. "lit": it glows by itself.
        public Device Screen(double x, double y, double w, double h, bool lit, Action<DrawingContext, Time> draw, double z = .8)
        {
            var b = new RenderTargetBitmap((int)(w * Fine), (int)(h * Fine), 96, 96, PixelFormats.Pbgra32); var skin = new ImageBrush(b); RenderOptions.SetBitmapScalingMode(skin, BitmapScalingMode.HighQuality); screens.Add(Tuple.Create(new Rect(0, 0, w, h), b, draw)); Put(Solid.Face(w, h, 0, lit ? Solid.Lamp(skin) : new DiffuseMaterial(skin)), x, -y, Deep + z); return this;
        }
        public Device Button(double x, double y, double r, Color c) { var m = Solid.Ball(r, Solid.Skin(c, .7), 18).Clone(); m.Transform = new ScaleTransform3D(1, 1, .6); var g = new Model3DGroup(); g.Children.Add(m); Put(g, x, -y, Deep); return this; }
        public Device Cross(double x, double y, double r, Color c) { double t = r * .36; var g = Geometry.Combine(new RectangleGeometry(new Rect(-r, -t, 2 * r, 2 * t), 1, 1), new RectangleGeometry(new Rect(-t, -r, 2 * t, 2 * r), 1, 1), GeometryCombineMode.Union, null); Put(Solid.Make(g, 2, 4, Solid.Shades(c), Look.Mix(c, Colors.Black, .5), null, 0), x, -y, Deep + 1.5); return this; }
        public override void Set(Time t, bool move)
        {
            foreach (var s in screens) { var v = new DrawingVisual(); using (var d = v.RenderOpen()) { d.PushTransform(new MatrixTransform(Fine, 0, 0, Fine, s.Item1.Width * Fine / 2, s.Item1.Height * Fine / 2)); s.Item3(d, t); d.Pop(); } s.Item2.Clear(); s.Item2.Render(v); }
        }
    }

    // Two flaps on a hinge, like the bedside clocks of the eighties: the top half falls forward and shows the next number.
    class Flap : Part
    {
        readonly double w, h; readonly Func<Time, string> what; readonly Action<DrawingContext, string> draw; string shown; readonly AxisAngleRotation3D hinge = Axis(1, 0, 0); readonly ImageBrush top = new ImageBrush(), bottom = new ImageBrush(), front = new ImageBrush(), back = new ImageBrush();
        public Flap(double w, double h, Func<Time, string> what, Action<DrawingContext, string> draw)
        {
            Width = w; this.w = w; this.h = h; this.what = what; this.draw = draw; foreach (var b in new[] { top, bottom, front, back }) { b.ViewportUnits = BrushMappingMode.Absolute; b.Viewport = new Rect(0, 0, 1, 1); RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.HighQuality); }
            Put(Half(true, top, 0)); Put(Half(false, bottom, 0)); var fall = new Model3DGroup(); fall.Children.Add(Half(true, front, .2)); var rear = Half(false, back, .2); rear.Transform = new RotateTransform3D(Axis(1, 0, 0, 180)); fall.Children.Add(rear); Put(fall, 0, 0, 1.4, hinge);
        }
        GeometryModel3D Half(bool up, Brush b, double z) { double a = up ? h / 2 : -.5, c = up ? .5 : -h / 2; return Solid.Quad(new Point3D(-w / 2, a, z), new Point3D(-w / 2, c, z), new Point3D(w / 2, c, z), new Point3D(w / 2, a, z), new DiffuseMaterial(b), up ? 0 : .5, up ? .5 : 1); }
        BitmapSource Card(string s) { const double k = 3; var v = new DrawingVisual(); using (var d = v.RenderOpen()) { d.PushTransform(new MatrixTransform(k, 0, 0, k, w * k / 2, h * k / 2)); draw(d, s); d.Pop(); } var r = new RenderTargetBitmap((int)(w * k), (int)(h * k), 96, 96, PixelFormats.Pbgra32); r.Render(v); r.Freeze(); return r; }
        public override void Set(Time t, bool move)
        {
            string s = what(t); if (s == shown) return; bool fall = move && shown != null; shown = s; var next = Card(s); var old = front.ImageSource; top.ImageSource = back.ImageSource = next; Action rest = () => { if (shown != s) return; bottom.ImageSource = front.ImageSource = next; Stop(hinge, 0); };
            if (!fall) { rest(); return; } bottom.ImageSource = front.ImageSource = old; Animate(hinge, 0, 180, 520, new BounceEase { Bounces = 1, Bounciness = 7, EasingMode = EasingMode.EaseOut }, rest);
        }
    }

    // One block for each digit. A block rolls forward to show a new digit, or is pressed like a key.
    class Blocks : Part
    {
        class Block { public string S; public double Wide; public readonly ModelVisual3D Body = new ModelVisual3D(); public readonly AxisAngleRotation3D Roll = Axis(1, 0, 0), Yaw = Axis(0, 1, 0), Pitch = Axis(1, 0, 0); public readonly TranslateTransform3D Place = new TranslateTransform3D(), Press = new TranslateTransform3D(); public ImageBrush Front = new ImageBrush(), Next = new ImageBrush(); }
        readonly List<Block> blocks = new List<Block>(); readonly double size, gap; readonly bool keys; readonly Func<int, Tuple<Color, Color>> colours; readonly Action<DrawingContext, string> draw; readonly Color dot;
        public Blocks(double size, double gap, bool keys, Func<int, Tuple<Color, Color>> colours, Color dot, Action<DrawingContext, string> draw) { this.size = size; this.gap = gap; this.keys = keys; this.colours = colours; this.dot = dot; this.draw = draw; }
        static List<string> Cut(Time t) { var l = t.Main.Select(c => c.ToString()).ToList(); if (t.Tail != "") l.Add(t.Tail); return l; }
        BitmapSource Print(string s, double w) { const double k = 3; double z = keys ? .8 : 1; var v = new DrawingVisual(); using (var d = v.RenderOpen()) { d.PushTransform(new MatrixTransform(k, 0, 0, k, w * z * k / 2, size * z * k / 2)); draw(d, s); d.Pop(); } var r = new RenderTargetBitmap((int)(w * z * k), (int)(size * z * k), 96, 96, PixelFormats.Pbgra32); r.Render(v); r.Freeze(); return r; }
        void Build(List<string> now)
        {
            Body.Children.Clear(); blocks.Clear(); int n = 0;
            foreach (var s in now)
            {
                var b = new Block { S = s }; bool digit = char.IsDigit(s[0]), wide = s.Length > 1 || char.IsLetter(s[0]); b.Wide = digit ? size : wide ? size * (keys ? 1.25 : .9) : size * .26; var g = new Model3DGroup(); RenderOptions.SetBitmapScalingMode(b.Front, BitmapScalingMode.HighQuality); RenderOptions.SetBitmapScalingMode(b.Next, BitmapScalingMode.HighQuality);
                if (!digit && !wide) foreach (int side in new[] { -1, 1 }) { double e = size * .2; var m = keys ? (Model3D)Solid.Ball(e * .5, Solid.Lamp(Solid.B(dot)), 14) : Solid.Block(e, e, e, Solid.Skin(dot), Solid.Skin(Look.Mix(dot, Colors.Black, .3)), Solid.Skin(Look.Mix(dot, Colors.White, .3))); var h = new Model3DGroup(); h.Children.Add(m); h.Transform = new TranslateTransform3D(0, side * size * .2, 0); g.Children.Add(h); }
                else
                {
                    var c = colours(digit ? n++ : -1); double d = keys ? size * .46 : size; Color lid = keys ? Look.Mix(c.Item1, Colors.White, .14) : c.Item1;
                    g.Children.Add(Solid.Block(b.Wide, size, d, Solid.Skin(c.Item1), Solid.Skin(c.Item2), Solid.Skin(lid), keys ? .8 : 1)); double z = keys ? .8 : 1; g.Children.Add(Solid.Face(b.Wide * z, size * z, d / 2 + .5, new DiffuseMaterial(b.Front)));
                    if (!keys) { var up = Solid.Face(b.Wide, size, d / 2 + .5, new DiffuseMaterial(b.Next)); up.Transform = new RotateTransform3D(Axis(1, 0, 0, -90)); g.Children.Add(up); }
                    b.Front.ImageSource = Print(s, b.Wide);
                }
                b.Body.Content = g; var t = new Transform3DGroup(); foreach (var r in new[] { b.Roll, b.Yaw, b.Pitch }) t.Children.Add(new RotateTransform3D(r)); t.Children.Add(b.Press); t.Children.Add(b.Place); b.Body.Transform = t; blocks.Add(b); Body.Children.Add(b.Body);
            }
            Width = blocks.Sum(b => b.Wide) + gap * (blocks.Count - 1); double x = -Width / 2; foreach (var b in blocks) { b.Place.OffsetX = x + b.Wide / 2; x += b.Wide + gap; }
        }
        public override void Set(Time t, bool move)
        {
            var now = Cut(t); if (now.Count != blocks.Count) { Build(now); return; }
            for (int i = 0; i < now.Count; i++)
            {
                var b = blocks[i]; if (b.S == now[i]) continue; b.S = now[i]; if (b.Front.ImageSource == null) continue; var next = Print(b.S, b.Wide); string s = b.S; int wait = (now.Count - 1 - i) * 70;
                if (!move) { b.Front.ImageSource = next; Stop(b.Roll, 0); }
                else if (keys) { var a = new DoubleAnimation(-size * .3, TimeSpan.FromMilliseconds(90)) { BeginTime = TimeSpan.FromMilliseconds(wait) }; a.Completed += (o, e) => { b.Front.ImageSource = next; b.Press.BeginAnimation(TranslateTransform3D.OffsetZProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(240)) { EasingFunction = new BackEase { Amplitude = .6, EasingMode = EasingMode.EaseOut } }); }; b.Press.BeginAnimation(TranslateTransform3D.OffsetZProperty, a); }
                else { b.Next.ImageSource = next; Animate(b.Roll, 0, 90, 620, new BackEase { Amplitude = .3, EasingMode = EasingMode.EaseInOut }, () => { if (b.S != s) return; b.Front.ImageSource = next; b.Next.ImageSource = null; Stop(b.Roll, 0); }, wait); }
            }
        }
        public override void Step(Time t, double second, double clock) { for (int i = 0; i < blocks.Count; i++) { var b = blocks[i]; if (keys) { b.Yaw.Angle = 0; b.Pitch.Angle = -14; } else { b.Yaw.Angle = 4 + 9 * Math.Sin(clock * .9 + i * 1.1); b.Pitch.Angle = 7 + 4 * Math.Sin(clock * .7 + i); } } }
    }

    // Twelve rods of glass standing in a ring, one for each hour. The hour's own rod shines; lights drift round to the minute and the second.
    class Rods : Part
    {
        readonly ModelVisual3D ring = new ModelVisual3D(); readonly ModelVisual3D[] rod = new ModelVisual3D[12]; readonly AxisAngleRotation3D[] spin = new AxisAngleRotation3D[12]; readonly Model3D dim, lit; readonly TranslateTransform3D[] orb = new TranslateTransform3D[3]; const double R = 47, Tip = -54; int hour = -1;
        public Rods()
        {
            Width = 122; Func<Color, double, double, Model3D> glass = (c, body, edge) =>
            {
                // clear in the middle, bright along the edges, as thick glass is
                Func<double, Brush> pane = k => { var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) }; foreach (var q in new[] { new Point(0, edge), new Point(.14, edge * .8), new Point(.3, body), new Point(.62, body * .7), new Point(.84, edge * .55), new Point(1, edge) }) g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(255 * q.Y * k), c.R, c.G, c.B), q.X)); g.Freeze(); return Solid.Baked(g, 64, 8); };
                var m = new MaterialGroup(); m.Children.Add(new DiffuseMaterial(pane(1))); m.Children.Add(new EmissiveMaterial(pane(.55))); m.Children.Add(new SpecularMaterial(Solid.B(Color.FromRgb(230, 240, 255)), 40)); var b = Solid.Block(10, 10, 40, m, m, m); b.Freeze(); return b;
            };
            dim = glass(Color.FromRgb(112, 160, 240), .2, .72); lit = glass(Color.FromRgb(190, 236, 255), .72, 1); ring.Transform = new RotateTransform3D(Axis(1, 0, 0, Tip)); Body.Children.Add(ring);
            foreach (int i in new[] { 0, 11, 1, 10, 2, 9, 3, 8, 4, 7, 5, 6 })        // the far ones first, so that they show through the near ones
            {
                double a = i * Math.PI / 6; spin[i] = Axis(0, 0, 1); var g = new Transform3DGroup(); g.Children.Add(new RotateTransform3D(spin[i])); g.Children.Add(new RotateTransform3D(Axis(Math.Sin(a), Math.Cos(a), 0, 17))); g.Children.Add(new TranslateTransform3D(R * Math.Sin(a), R * Math.Cos(a), 0)); rod[i] = new ModelVisual3D { Content = dim, Transform = g }; ring.Children.Add(rod[i]);
            }
            var tint = new[] { Color.FromRgb(150, 220, 255), Color.FromRgb(255, 255, 255), Color.FromRgb(120, 140, 255) }; for (int i = 0; i < 3; i++) { var c = tint[i]; var b = new RadialGradientBrush(new GradientStopCollection { new GradientStop(Colors.White, 0), new GradientStop(Color.FromArgb(230, c.R, c.G, c.B), .22), new GradientStop(Color.FromArgb(70, c.R, c.G, c.B), .5), new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1) }); b.Freeze(); double s = i == 0 ? 30 : i == 1 ? 21 : 17; orb[i] = new TranslateTransform3D(); Body.Children.Add(new ModelVisual3D { Content = Solid.Face(s, s, 0, Solid.Lamp(Solid.Baked(b, 96, 96), false)), Transform = orb[i] }); }
        }
        public override void Set(Time t, bool move) { int h = t.At.Hour % 12; if (h == hour) return; hour = h; for (int i = 0; i < 12; i++) rod[i].Content = i == h ? lit : dim; }
        public override void Step(Time t, double second, double clock)
        {
            for (int i = 0; i < 12; i++) spin[i].Angle = clock * 26 + i * 15; double tip = Tip * Math.PI / 180; var at = new[] { (t.At.Minute + t.At.Second / 60.0) / 60, (t.At.Second + (Ui.NoAnim ? 0 : t.At.Millisecond / 1000.0)) / 60, -clock * .07 };
            for (int i = 0; i < 3; i++) { double a = at[i] * 2 * Math.PI, r = i == 2 ? R * .45 : R, x = r * Math.Sin(a), y = r * Math.Cos(a), z = 8 * Math.Sin(clock * 1.3 + i * 2); orb[i].OffsetX = x; orb[i].OffsetY = y * Math.Cos(tip) - z * Math.Sin(tip); orb[i].OffsetZ = y * Math.Sin(tip) + z * Math.Cos(tip) + 34; }
        }
    }

    // A ringed planet. The ring is the dial, and two moons are the hands.
    class Planet : Part
    {
        readonly AxisAngleRotation3D day = Axis(0, 0, 1); readonly TranslateTransform3D[] moon = { new TranslateTransform3D(), new TranslateTransform3D() };
        public Planet()
        {
            Width = 124; var g = new Transform3DGroup(); g.Children.Add(new RotateTransform3D(Axis(1, 0, 0, -62))); g.Children.Add(new RotateTransform3D(Axis(0, 0, 1, 14))); var tipped = new ModelVisual3D { Transform = g }; Body.Children.Add(tipped);
            var v = new DrawingVisual(); using (var d = v.RenderOpen()) { var c = new[] { 0x3C4F8E, 0x6D84C4, 0xA9BCE8, 0x8098D6, 0xD8D2C0, 0x90A6DE, 0xB8C6EC, 0x6A80C0, 0x9FB2E2, 0x4A5E9E }; for (int i = 0; i < c.Length; i++) d.DrawRectangle(Solid.B(Color.FromRgb((byte)(c[i] >> 16), (byte)(c[i] >> 8), (byte)c[i])), null, new Rect(0, i * 13, 128, 14)); }
            var r = new RenderTargetBitmap(128, 128, 96, 96, PixelFormats.Pbgra32); r.Render(v); r.Freeze(); var skin = new MaterialGroup(); skin.Children.Add(new DiffuseMaterial(new ImageBrush(r))); skin.Children.Add(new SpecularMaterial(Solid.B(Color.FromRgb(120, 130, 160)), 20)); tipped.Children.Add(new ModelVisual3D { Content = Solid.Ball(25, skin, 40), Transform = new RotateTransform3D(day) });
            Func<double, double, Color, Model3D> ball = (s, _, c) => Solid.Ball(s, Solid.Skin(c, .8), 18); tipped.Children.Add(new ModelVisual3D { Content = ball(6, 0, Color.FromRgb(255, 206, 110)), Transform = moon[0] }); tipped.Children.Add(new ModelVisual3D { Content = ball(4, 0, Color.FromRgb(236, 244, 255)), Transform = moon[1] });
            var ring = Solid.Picture(62, 3, d => { Action<double, double, Color> band = (q, w, c) => d.DrawEllipse(null, new Pen(Solid.B(c), w), new Point(), q, q); band(37, 7, Color.FromArgb(150, 214, 204, 176)); band(46, 9, Color.FromArgb(200, 176, 196, 246)); band(55, 5, Color.FromArgb(170, 226, 216, 190)); for (int i = 0; i < 12; i++) { d.PushTransform(new RotateTransform(i * 30)); d.DrawRectangle(Brushes.White, null, i % 3 == 0 ? new Rect(-1.6, -58, 3.2, 17) : new Rect(-1, -58, 2, 9)); d.Pop(); } }).Clone();
            ((GeometryModel3D)ring).BackMaterial = ((GeometryModel3D)ring).Material; tipped.Children.Add(new ModelVisual3D { Content = ring });
        }
        public override void Step(Time t, double second, double clock) { day.Angle = clock * 12; for (int i = 0; i < 2; i++) { double a = (i == 0 ? (t.At.Hour % 12 + t.At.Minute / 60.0) / 12 : (t.At.Minute + t.At.Second / 60.0) / 60) * 2 * Math.PI, r = i == 0 ? 43 : 55; moon[i].OffsetX = r * Math.Sin(a); moon[i].OffsetY = r * Math.Cos(a); moon[i].OffsetZ = 5; } }
    }

    // A cube with a dial on every side, always turning.
    class CubeDial : Part
    {
        readonly RenderTargetBitmap face; readonly AxisAngleRotation3D turn = Axis(0, 1, 0, 34); readonly Color ink, body; const double S = 62, K = 4;
        public CubeDial(Color body, Color ink)
        {
            Width = 92; EverySecond = true; this.ink = ink; this.body = body; face = new RenderTargetBitmap((int)(S * K), (int)(S * K), 96, 96, PixelFormats.Pbgra32); var b = new ImageBrush(face); RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.HighQuality);
            var skin = new MaterialGroup(); skin.Children.Add(new DiffuseMaterial(b)); skin.Children.Add(new SpecularMaterial(Solid.B(Color.FromRgb(90, 84, 130)), 30)); var g = Solid.Block(S, S, S, skin, skin, Solid.Skin(Look.Mix(body, Colors.White, .18), .5));
            var lid = Solid.Picture(26, 3, d => { d.DrawEllipse(Solid.B(Look.Mix(body, Colors.Black, .25)), null, new Point(), 25, 25); d.DrawEllipse(Solid.B(Look.Mix(body, Colors.White, .32)), null, new Point(), 22, 22); d.DrawEllipse(Solid.B(Look.Mix(body, Colors.White, .7)), null, new Point(), 7, 7); }).Clone(); var up = new Transform3DGroup(); up.Children.Add(new RotateTransform3D(Axis(1, 0, 0, -90))); up.Children.Add(new TranslateTransform3D(0, S / 2 + .6, 0)); lid.Transform = up; g.Children.Add(lid); Put(g, 0, 0, 0, turn, Axis(1, 0, 0, 17));
        }
        public override void Set(Time t, bool move)
        {
            var v = new DrawingVisual(); using (var d = v.RenderOpen()) { d.PushTransform(new MatrixTransform(K, 0, 0, K, S * K / 2, S * K / 2)); var fill = new LinearGradientBrush(Look.Mix(body, Colors.White, .16), Look.Mix(body, Colors.Black, .16), 90); d.DrawRectangle(fill, new Pen(Solid.B(Look.Mix(body, Colors.White, .5)), 2.4), new Rect(-S / 2 + 1, -S / 2 + 1, S - 2, S - 2)); d.DrawEllipse(Solid.B(Look.Mix(body, Colors.Black, .62)), new Pen(Solid.B(Look.Mix(body, Colors.White, .62)), 1.6), new Point(), 25, 25); Draw.Hands(d, t, 25, Solid.B(ink), Solid.B(Look.Mix(ink, Color.FromRgb(255, 190, 80), .85))); d.Pop(); } face.Clear(); face.Render(v);
        }
        public override void Step(Time t, double second, double clock) { turn.Angle = 38 + clock * 16; }
    }

    // Each character floats in a bubble of its own.
    class Bubbles : Part
    {
        class Bubble { public char C; public readonly ModelVisual3D Body = new ModelVisual3D(), Mark = new ModelVisual3D(); public readonly TranslateTransform3D Place = new TranslateTransform3D(); public readonly AxisAngleRotation3D Flip = Axis(0, 1, 0); public double R; }
        readonly List<Bubble> all = new List<Bubble>(); readonly Letters letters; readonly Color[] tint; public Bubbles(Letters letters, params Color[] tint) { this.letters = letters; this.tint = tint; }
        public override void Set(Time t, bool move)
        {
            string s = t.Full.Replace(" ", "");
            if (s.Length != all.Count)
            {
                all.Clear(); Body.Children.Clear(); int n = 0;
                foreach (char c in s)
                {
                    bool digit = char.IsDigit(c); var b = new Bubble { R = digit ? 27 : char.IsLetter(c) ? 16 : 8 }; var k = tint[n++ % tint.Length]; b.Mark.Transform = new RotateTransform3D(b.Flip); b.Body.Children.Add(b.Mark);
                    var glass = new MaterialGroup(); glass.Children.Add(new DiffuseMaterial(Solid.B(Color.FromArgb(70, k.R, k.G, k.B)))); glass.Children.Add(new SpecularMaterial(Solid.B(Color.FromRgb(200, 210, 230)), 60)); var ball = Solid.Ball(b.R, glass, 32); ball.BackMaterial = null; b.Body.Children.Add(new ModelVisual3D { Content = ball });
                    var rim = new RadialGradientBrush(new GradientStopCollection { new GradientStop(Color.FromArgb(0, k.R, k.G, k.B), .7), new GradientStop(Color.FromArgb(120, k.R, k.G, k.B), .92), new GradientStop(Color.FromArgb(230, 255, 255, 255), 1) }); rim.Freeze(); double r = b.R; b.Body.Children.Add(new ModelVisual3D { Content = Solid.Picture(r, 4, d => { d.DrawEllipse(rim, null, new Point(), r - .5, r - .5); d.PushTransform(new RotateTransform(-28)); d.DrawEllipse(Solid.B(Color.FromArgb(120, 255, 255, 255)), null, new Point(0, -r * .66), r * .4, r * .17); d.Pop(); }), Transform = new TranslateTransform3D(0, 0, r) });
                    b.Body.Transform = b.Place; all.Add(b); Body.Children.Add(b.Body);
                }
                Width = all.Sum(b => b.R * 2) - 3 * (all.Count - 1); double x = -Width / 2; foreach (var b in all) { b.Place.OffsetX = x + b.R; x += b.R * 2 - 3; } move = false;
            }
            for (int i = 0; i < s.Length; i++)
            {
                var b = all[i]; char c = s[i]; if (b.C == c && move) continue; b.C = c; if (c == ':' || c == '.') continue; double em = char.IsDigit(c) ? 40 : 20;
                if (!move) { Stop(b.Flip, 0); b.Mark.Content = letters.Make(c, em); } else Animate(b.Flip, 0, 90, 160, null, () => { b.Mark.Content = letters.Make(b.C, em); Ui.From(b.Flip, AxisAngleRotation3D.AngleProperty, -90, 0, 420); }, (s.Length - i) * 60);
            }
        }
        public override void Step(Time t, double second, double clock) { for (int i = 0; i < all.Count; i++) { all[i].Place.OffsetY = (all[i].R < 27 ? -9 : 0) + 4.5 * Math.Sin(clock * 1.1 + i * 1.7); all[i].Place.OffsetZ = 6 * Math.Sin(clock * .8 + i * 2.3); } }
    }

    // A slow ribbon of light behind the time.
    class Ribbon : Part
    {
        readonly MeshGeometry3D[] mesh = { new MeshGeometry3D(), new MeshGeometry3D(), new MeshGeometry3D() }; readonly double[] high = { 26, 16, 2.4 }; const int N = 44; public double Span = 300;
        public Ribbon(Color c)
        {
            Under = true; var alpha = new byte[] { 44, 62, 210 };
            for (int k = 0; k < 3; k++) { for (int i = 0; i < N - 1; i++) foreach (int q in new[] { 0, 1, 2, 2, 1, 3 }) mesh[k].TriangleIndices.Add(i * 2 + q); for (int i = 0; i < N; i++) { mesh[k].TextureCoordinates.Add(new Point(i / (N - 1.0), 0)); mesh[k].TextureCoordinates.Add(new Point(i / (N - 1.0), 1)); } Color full = Color.FromArgb(alpha[k], c.R, c.G, c.B), none = Color.FromArgb(0, c.R, c.G, c.B); var b = new LinearGradientBrush(new GradientStopCollection { new GradientStop(none, 0), new GradientStop(full, .25), new GradientStop(full, .75), new GradientStop(none, 1) }, 0); b.Freeze(); var m = Solid.Lamp(b, false); Put(new GeometryModel3D(mesh[k], m) { BackMaterial = m }, 0, 0, -26 + k); }
        }
        public override void Step(Time t, double second, double clock) { double u = Ui.NoAnim ? 1.3 : clock * .6; for (int k = 0; k < 3; k++) { var p = new Point3DCollection(N * 2); for (int i = 0; i < N; i++) { double f = i / (N - 1.0), x = (f - .5) * (Span + 70), y = 17 * Math.Sin(f * 6 + u + k * .7) + 8 * Math.Sin(f * 11 - u * 1.4 + k), h = high[k] * (.6 + .4 * Math.Sin(f * 5 + u * .8 + k)), z = 14 * Math.Sin(f * 7 + u); p.Add(new Point3D(x, y + h, z)); p.Add(new Point3D(x, y - h, z)); } mesh[k].Positions = p; } }
    }

    // Lettering for screens.
    static class Draw
    {
        public static void Type(DrawingContext d, string s, double x, double y, double size, string font, FontWeight weight, Brush b)
        {
            var face = new Typeface(new FontFamily(font), FontStyles.Normal, weight, FontStretches.Normal); Func<string, FormattedText> f = q => new FormattedText(q, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, b, 1); var t = f(s); var cap = f("0").BuildGeometry(new Point()).Bounds; d.DrawText(t, new Point(x - t.WidthIncludingTrailingWhitespace / 2, y - cap.Top - cap.Height / 2));
        }
        // Square pixels, "p" to a side. The widths of a colon and a space are smaller than a letter's.
        static readonly string[] bits = Wordmark.Bits.Split(' ');
        public static double PixelWidth(string s) { return s.Sum(c => c == ':' || c == ' ' ? 3 : 6) - 1; }
        public static void Pixels(DrawingContext d, string s, double x, double y, double p, params Brush[] b)
        {
            s = s.ToUpperInvariant(); x -= PixelWidth(s) * p / 2; y -= 3.5 * p; int n = 0;
            foreach (char c in s)
            {
                var ink = b[n++ % b.Length]; if (c == ':') { d.DrawRectangle(ink, null, new Rect(x + p * .5, y + p * 1.5, p, p)); d.DrawRectangle(ink, null, new Rect(x + p * .5, y + p * 4.5, p, p)); }
                int k = Wordmark.Keys.IndexOf(c); if (k < 0) { x += p * 3; continue; }
                for (int col = 0; col < 5; col++) { int v = Convert.ToInt32(bits[k].Substring(col * 2, 2), 16); for (int row = 0; row < 7; row++) if ((v >> row & 1) != 0) d.DrawRectangle(ink, null, new Rect(x + col * p, y + row * p, p * .94, p * .94)); }
                x += p * 6;
            }
        }
        // Seven-segment digits of height h, with the unlit segments faintly there.
        static readonly int[] segs = { 0x3F, 0x06, 0x5B, 0x4F, 0x66, 0x6D, 0x7D, 0x07, 0x7F, 0x6F };
        public static double SegWidth(string s, double h) { return s.Sum(c => c == ':' ? h * .3 : h * .7) - h * .14; }
        public static void Segments(DrawingContext d, string s, double x, double y, double h, Brush on, Brush off)
        {
            d.PushTransform(new MatrixTransform(1, 0, -.09, 1, x, y)); double w = h * .56, t = h * .115, at = -SegWidth(s, h) / 2, m = h / 2;
            Action<double, double, bool, double, Brush> bar = (X, Y, flat, len, b) => { double q = t / 2, e = len / 2 - h * .018; var g = new StreamGeometry(); using (var o = g.Open()) { var p = new[] { new Point(-e, 0), new Point(-e + q, -q), new Point(e - q, -q), new Point(e, 0), new Point(e - q, q), new Point(-e + q, q) }; if (!flat) p = p.Select(v => new Point(-v.Y, v.X)).ToArray(); o.BeginFigure(new Point(p[0].X + X, p[0].Y + Y), true, true); foreach (var v in p.Skip(1)) o.LineTo(new Point(v.X + X, v.Y + Y), true, false); } d.DrawGeometry(b, null, g); };
            foreach (char c in s)
            {
                if (!char.IsDigit(c)) { d.DrawRectangle(on, null, new Rect(at + h * .04, -h * .22, t, t)); d.DrawRectangle(on, null, new Rect(at + h * .04, h * .22 - t, t, t)); at += h * .3; continue; }
                int v = segs[c - '0']; double l = at + t / 2, r = at + w - t / 2, c0 = at + w / 2, u = m - t / 2; var spots = new[] { Tuple.Create(c0, -u, true), Tuple.Create(r, -u / 2, false), Tuple.Create(r, u / 2, false), Tuple.Create(c0, u, true), Tuple.Create(l, u / 2, false), Tuple.Create(l, -u / 2, false), Tuple.Create(c0, 0.0, true) };
                for (int i = 0; i < 7; i++) { var b = (v >> i & 1) != 0 ? on : off; if (b != null) bar(spots[i].Item1, spots[i].Item2, spots[i].Item3, spots[i].Item3 ? w - t : u, b); } at += h * .7;
            }
            d.Pop();
        }
        // A plain dial of radius r: marks and hands.
        public static void Hands(DrawingContext d, Time t, double r, Brush ink, Brush hot)
        {
            for (int i = 0; i < 12; i++) { d.PushTransform(new RotateTransform(i * 30)); double w = r * (i % 3 == 0 ? .09 : .05); d.DrawRectangle(ink, null, new Rect(-w / 2, -r * .9, w, r * (i % 3 == 0 ? .2 : .11))); d.Pop(); }
            Action<double, double, double, Brush> hand = (a, len, w, b) => { d.PushTransform(new RotateTransform(a)); d.DrawRoundedRectangle(b, null, new Rect(-w * r / 2, -len * r, w * r, (len + .14) * r), w * r / 2, w * r / 2); d.Pop(); };
            hand(t.At.Hour % 12 * 30 + t.At.Minute * .5, .5, .13, ink); hand(t.At.Minute * 6 + t.At.Second * .1, .76, .09, ink); if (hot != null) hand(t.At.Second * 6, .8, .05, hot); d.DrawEllipse(hot ?? ink, null, new Point(), r * .09, r * .09);
        }
    }
}
