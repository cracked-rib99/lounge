using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace Lounge
{
    // Save data, in the manner of the PlayStation 2's own browser: a memory card for each console, its saves standing in rows, and the chosen one large with what can be done to it.
    class SavesPage : Page
    {
        const double Far = 3400; static readonly Brush gold = Ui.B(255, 255, 232, 120), white = Ui.B(255, 244, 247, 252), pale = Ui.B(255, 190, 200, 218);
        // One solid thing on the screen.
        class Tile
        {
            public readonly ModelVisual3D Body = new ModelVisual3D(); public readonly ScaleTransform3D Zoom = new ScaleTransform3D(); public readonly AxisAngleRotation3D Turn = new AxisAngleRotation3D(new Vector3D(0, 1, 0), 0); public readonly TranslateTransform3D Place = new TranslateTransform3D(); public double Fit = 1; public Ps2Icon Icon; public GeometryModel3D Skin; public int Index;
            public Tile() { var g = new Transform3DGroup(); g.Children.Add(Zoom); g.Children.Add(new RotateTransform3D(Turn)); g.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1, 0, 0), 9))); g.Children.Add(Place); Body.Transform = g; }
            public void Size(double k, int ms) { foreach (var p in new[] { ScaleTransform3D.ScaleXProperty, ScaleTransform3D.ScaleYProperty, ScaleTransform3D.ScaleZProperty }) Ui.To(Zoom, p, k * Fit, ms); }
        }
        class Shelf { public string Name; public List<SaveData> Items; public int Card; }

        readonly Grid stage = new Grid { Width = 1920, HorizontalAlignment = HorizontalAlignment.Center }; readonly Viewport3D view = new Viewport3D { IsHitTestVisible = false }; readonly ModelVisual3D world = new ModelVisual3D(); readonly TranslateTransform3D depth = new TranslateTransform3D(); readonly Canvas touch = new Canvas(), glows = new Canvas { IsHitTestVisible = false };
        readonly TextBlock head = Ui.Head("Save data", 50, white), under = Ui.T("", 24, pale), title = Ui.T("", 42, gold), line = Ui.T("", 27, white), about = Ui.T("", 23, pale), none = Ui.T("", 30, pale), more = Ui.T("", 22, pale); readonly StackPanel tabs = new StackPanel { Orientation = Orientation.Horizontal }, words = new StackPanel(), sheet = new StackPanel { Width = 760 }, acts = new StackPanel { Margin = new Thickness(0, 34, 0, 0) };
        readonly System.Windows.Shapes.Ellipse glow = new System.Windows.Shapes.Ellipse { Width = 330, Height = 330, IsHitTestVisible = false }; readonly List<Tile> tiles = new List<Tile>(); readonly Beat beat; double spin; bool odd, loading, working; int asked;
        List<SaveData> all; List<string> consoles = new List<string>(); List<Shelf> shelves = new List<Shelf>(); string console; int level, card, shelf, index, top, choice; List<KeyValuePair<string, Action>> choices = new List<KeyValuePair<string, Action>>();
        public Game Only; public int From;       // the saves of one game, and the page it was opened from
        public string Want;             // opens this console's card at once

        public SavesPage(MainWindow h) : base(h)
        {
            var light = new RadialGradientBrush(Color.FromArgb(120, 226, 236, 255), Color.FromArgb(0, 226, 236, 255)); light.Freeze(); glow.Fill = light; glows.Children.Add(glow); stage.Children.Add(glows);
            view.Camera = new PerspectiveCamera(new Point3D(0, 0, Far), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), 2 * Math.Atan(960 / Far) * 180 / Math.PI) { NearPlaneDistance = 400, FarPlaneDistance = 9000 };
            var lamps = new Model3DGroup(); lamps.Children.Add(new AmbientLight(Color.FromRgb(122, 124, 132))); lamps.Children.Add(new DirectionalLight(Color.FromRgb(150, 150, 146), new Vector3D(-.45, -.6, -1))); lamps.Children.Add(new DirectionalLight(Color.FromRgb(44, 52, 72), new Vector3D(.9, .1, -.5))); lamps.Freeze();
            view.Children.Add(new ModelVisual3D { Content = lamps }); world.Transform = depth; view.Children.Add(world); stage.Children.Add(view); stage.Children.Add(touch); Children.Add(stage);
            Children.Add(Ui.Place(head, 236, 56, 0, 0, HorizontalAlignment.Left)); Children.Add(Ui.Place(under, 238, 128, 0, 0, HorizontalAlignment.Left)); Children.Add(Ui.Place(tabs, 238, 126, 0, 0, HorizontalAlignment.Left));
            foreach (var t in new[] { title, line, about }) { t.HorizontalAlignment = HorizontalAlignment.Right; t.TextAlignment = TextAlignment.Right; words.Children.Add(t); } line.Margin = new Thickness(0, 2, 0, 0); about.Margin = new Thickness(0, 6, 0, 0); words.MaxWidth = 860; Children.Add(Ui.Place(words, 0, 52, 90, 0, HorizontalAlignment.Right)); Children.Add(Ui.Place(more, 108, 972, 0, 0, HorizontalAlignment.Left));
            none.TextAlignment = TextAlignment.Center; none.TextWrapping = TextWrapping.Wrap; none.MaxWidth = 1100; Children.Add(Ui.Place(none, 0, 480, 0, 0, HorizontalAlignment.Center)); stage.Children.Add(Ui.Place(sheet, 1010, 0, 0, 0, HorizontalAlignment.Left, VerticalAlignment.Center));
            beat = new Beat(120, Step); IsVisibleChanged += (s, e) => Turning(); h.Activated += (s, e) => Turning(); h.Deactivated += (s, e) => beat.Stop();
        }
        void Turning() { if (IsVisible && (Host.IsActive || Ui.NoAnim)) beat.Start(); else beat.Stop(); }

        public override string[] Hints
        {
            get
            {
                if (level == 0) return consoles.Count == 0 ? new[] { "Back|Back" } : new[] { "Accept|Enter", "Back|Back" }; var l = new List<string>(); if (level == 1 && Now.Items.Count > 0) l.Add("Accept|Enter"); if (level == 2 && choices.Count > 0) l.Add("Accept|Select"); if (level == 1 && shelves.Count > 1) l.Add("PrevFilter+NextFilter|Switch"); l.Add("Back|Back"); return l.ToArray();
            }
        }
        public override void Reload() { }
        public override void Entered() { level = 0; console = null; all = null; consoles.Clear(); shelves.Clear(); Show(); Read(); }
        public override void Arrive() { Ui.SlideIn(head, -80, 320, 120); }
        Shelf Now { get { return shelves[shelf]; } }
        SaveData Picked { get { return level > 0 && shelf < shelves.Count && index < Now.Items.Count ? Now.Items[index] : null; } }

        // Reads everything anew, beside the screen. The place on the screen stays.
        async void Read(Action then = null)
        {
            int mine = ++asked; loading = true; var games = Host.All.ToList(); var one = Only; var l = await Task.Run(() => SaveShelf.All(games, one)); if (mine != asked) return; loading = false; if (!IsVisible && !Ui.NoAnim) return;
            all = l; var order = Consoles.All.Select(k => k.Name).ToList(); consoles = all.Select(s => s.Console).Distinct().OrderBy(c => order.IndexOf(c)).ToList(); if (one != null) consoles = new List<string> { one.Platform }; card = Math.Max(0, Math.Min(card, consoles.Count - 1));
            if (Want != null) { int i = consoles.IndexOf(Want); Want = null; if (i >= 0) { card = i; Enter(); if (then != null) then(); return; } }
            if (level > 0) { if (!consoles.Contains(console)) level = 0; else { string was = Now.Name; Sort(); shelf = Math.Max(0, shelves.FindIndex(s => s.Name == was)); index = Math.Max(0, Math.Min(index, Now.Items.Count - 1)); if (level == 2) level = 1; } } Show(); if (then != null) then();
        }
        void Sort()
        {
            var mine = all.Where(s => s.Console == console).ToList(); shelves = new List<Shelf>(); Func<IEnumerable<SaveData>, List<SaveData>> tidy = l => l.OrderBy(s => s.Title, StringComparer.CurrentCultureIgnoreCase).ThenByDescending(s => s.When).ToList();
            if (console == "PlayStation 2") { for (int i = 1; i < 3; i++) if (File.Exists(SaveShelf.Card(i))) { int n = i; shelves.Add(new Shelf { Name = "Memory card " + n, Card = n, Items = tidy(mine.Where(s => s.Kind == SaveData.Of.Save && s.Card == n)) }); } } else shelves.Add(new Shelf { Name = "Saves", Items = tidy(mine.Where(s => s.Kind == SaveData.Of.Save)) });
            var states = tidy(mine.Where(s => s.Kind == SaveData.Of.State)); if (states.Count > 0) shelves.Add(new Shelf { Name = "Save states", Items = states }); var copies = mine.Where(s => s.Kind == SaveData.Of.Copy).OrderByDescending(s => s.When).ToList(); if (copies.Count > 0) shelves.Add(new Shelf { Name = "Kept copies", Items = copies }); if (shelves.Count == 0) shelves.Add(new Shelf { Name = "Saves", Items = new List<SaveData>() });
        }
        void Enter() { console = consoles[card]; level = 1; Sort(); shelf = Math.Max(0, shelves.FindIndex(s => s.Items.Count > 0)); index = top = 0; Show(); Fly(-1500); }
        void Fly(double from) { Ui.From(depth, TranslateTransform3D.OffsetZProperty, from, 0, 460); Ui.From(view, OpacityProperty, 0, 1, 260); }

        // ---- drawing
        int Cols { get { return level == 0 ? 5 : 6; } } int Rows { get { return level == 0 ? 2 : 3; } } int Count { get { return level == 0 ? consoles.Count : Now.Items.Count; } } int At { get { return level == 0 ? card : index; } }
        Point Spot(int i)
        {
            int cols = Cols, row = i / cols - top, col = i % cols; if (level > 0) return new Point(960 + (col - 2.5) * 284, 336 + row * 226);
            int rows = Math.Min(Rows, (Count + cols - 1) / cols), here = Math.Min(cols, Count - i / cols * cols); return new Point(960 + (col - (here - 1) / 2.0) * 330, 570 + (row - (rows - 1) / 2.0) * 350);
        }
        void Show()
        {
            head.Text = (Only != null ? Only.Title : level == 0 ? "Save data" : console).ToUpperInvariant(); head.FontSize = head.Text.Length > 22 ? 36 : 50; head.MaxWidth = 960; words.MaxWidth = Only != null ? 600 : 860; title.TextTrimming = line.TextTrimming = TextTrimming.CharacterEllipsis; head.TextTrimming = TextTrimming.CharacterEllipsis; if (Only != null && level == 0) { none.Text = "Reading the saves"; Build(); Host.ShowHints(); tabs.Visibility = sheet.Visibility = Visibility.Collapsed; under.Text = ""; return; } tabs.Children.Clear(); tabs.Visibility = level > 0 ? Visibility.Visible : Visibility.Collapsed; under.Text = level == 0 && all != null && all.Count > 0 ? Say(all.Sum(s => s.Size)) + " on " + consoles.Count + (consoles.Count == 1 ? " console" : " consoles") : "";
            if (level > 0) for (int i = 0; i < shelves.Count; i++) { int at = i; var t = Ui.T(shelves[i].Name, 25, i == shelf ? gold : pale); t.Margin = new Thickness(0, 0, 34, 0); t.Cursor = Cursors.Hand; t.MouseLeftButtonUp += (s, e) => { if (level == 1 && shelf != at) { shelf = at; index = top = 0; Sound.Move(); Show(); } }; tabs.Children.Add(t); }
            sheet.Visibility = level == 2 ? Visibility.Visible : Visibility.Collapsed; words.Visibility = level == 2 ? Visibility.Collapsed : Visibility.Visible;
            none.Text = Count > 0 ? "" : level == 0 ? loading ? "Reading the memory cards" : "There is no save data yet. It appears here once you have saved in a console game." : Only != null && all.Count == 0 ? "Nothing is saved for this game yet. It appears here once you have saved in it." : "There is no data here."; Build(); Host.ShowHints();
        }
        void Build()
        {
            world.Children.Clear(); tiles.Clear(); touch.Children.Clear(); glow.Visibility = Count == 0 ? Visibility.Collapsed : Visibility.Visible; if (Count == 0) { Pick(false); return; }
            if (level == 2) { var t = new Tile { Index = index }; t.Place.OffsetX = -450; t.Place.OffsetY = -10; tiles.Add(t); world.Children.Add(t.Body); Fill(t, Picked); t.Size(470, 0); glow.Width = glow.Height = 860; Ui.At(glow, 80, 120); return; }
            int row = At / Cols; if (row < top) top = row; if (row >= top + Rows) top = row - Rows + 1; glow.Width = glow.Height = level == 0 ? 420 : 330;
            for (int i = top * Cols; i < Math.Min(Count, (top + Rows) * Cols); i++)
            {
                int at = i; var p = Spot(i); var t = new Tile { Index = i }; t.Place.OffsetX = p.X - 960; t.Place.OffsetY = 540 - p.Y; tiles.Add(t); world.Children.Add(t.Body); if (level == 0) { t.Body.Content = MemoryCard(consoles[i]); t.Fit = 1; } else Fill(t, Now.Items[i]); double w = level == 0 ? 320 : 276, h = level == 0 ? 330 : 220;
                var b = new Border { Width = w, Height = h, Background = Brushes.Transparent, Cursor = Cursors.Hand }; touch.Children.Add(Ui.At(b, p.X - w / 2, p.Y - h / 2)); b.MouseMove += (s, e) => { if (MainWindow.MouseReallyMoved && At != at) { Move(at); } }; b.MouseLeftButtonUp += (s, e) => { if (At != at) Move(at); Do(Act.Accept); };
            }
            Pick(false);
        }
        void Move(int i) { if (level == 0) card = i; else index = i; Sound.Move(); int row = i / Cols; if (row < top || row >= top + Rows) Build(); else Pick(true); }
        void Pick(bool slow)
        {
            foreach (var t in tiles) { bool on = t.Index == At; t.Size((level == 0 ? 1 : 150) * (on ? 1.22 : level == 0 ? .92 : .86), slow ? 200 : 0); if (!on) { Ui.To(t.Turn, AxisAngleRotation3D.AngleProperty, 0, slow ? 260 : 0); Still(t); } else { t.Turn.BeginAnimation(AxisAngleRotation3D.AngleProperty, null); t.Turn.Angle = 0; spin = 0; } }
            if (Count == 0) { title.Text = line.Text = about.Text = more.Text = ""; Free(); return; } var p = Spot(At); Ui.At(glow, p.X - glow.Width / 2, p.Y - glow.Height / 2);
            if (level == 0)
            {
                var l = all.Where(s => s.Console == consoles[card]).ToList(); title.Text = consoles[card]; var say = new List<string>(); Action<SaveData.Of, string, string> n = (k, one, many) => { int c = l.Count(s => s.Kind == k); if (c > 0) say.Add(c + " " + (c == 1 ? one : many)); }; n(SaveData.Of.Save, "save", "saves"); n(SaveData.Of.State, "save state", "save states"); n(SaveData.Of.Copy, "kept copy", "kept copies"); line.Text = string.Join(", ", say); about.Text = Say(l.Sum(s => s.Size)); more.Text = ""; return;
            }
            var d = Now.Items[index]; bool same = Only != null && d.Line != "" && d.Title.Equals(Only.Title, StringComparison.OrdinalIgnoreCase); title.Text = same ? d.Line : d.Title; line.Text = same ? "" : d.Line; about.Text = Say(d.Size) + ", " + Day(d.When); Free();
        }
        int freeAt = -1; void Free()
        {
            string n = Count == 0 ? "" : (index + 1) + " of " + Count; more.Text = n; int c = level > 0 ? Now.Card : 0; if (c == 0) return; int mine = ++freeAt; Task.Run(() => { int w; return SaveShelf.Room(c, out w); }).ContinueWith(t => Host.Post(() => { if (mine == freeAt && level == 1 && Now.Card == c && t.Result >= 0) more.Text = (n == "" ? "" : n + ", ") + t.Result.ToString("N0") + " KB free"; }));
        }
        static string Day(DateTime t) { return t.Year < 1990 ? "no date" : t.ToString("d MMMM yyyy") + ", " + t.ToString("t"); }
        static string Say(long n) { return n >= 1L << 30 ? (n / (double)(1L << 30)).ToString("0.0") + " GB" : n >= 1 << 20 ? (n / (double)(1 << 20)).ToString("0.0") + " MB" : Math.Max(1, (n + 1023) >> 10).ToString("N0") + " KB"; }

        // Its icon, once it is read. Until then the place stays empty.
        async void Fill(Tile t, SaveData d)
        {
            var i = await Task.Run(() => d.Icon()); BitmapSource p = null; if (i != null && i.Picture != null) p = await Task.Run(() => i.Dots ? Larger(i.Picture) : i.Picture); if (i == null || i.Solid == null && p == null) p = await Task.Run(() => Cover(d.Cover)); if (!tiles.Contains(t)) return;
            if (i != null && i.Solid != null) { t.Icon = i.Solid; t.Skin = i.Solid.Model(); t.Fit = 1 / Math.Max(i.Solid.Tall, i.Solid.Wide * .82); t.Body.Content = t.Skin; }
            else if (p != null) { double w = p.PixelWidth, h = p.PixelHeight, k = 1 / Math.Max(h, w * .72); t.Body.Content = Slab(p, w * k, h * k); } else t.Body.Content = Cube(Look.For(d.Console).Accent);
            if (level == 2) t.Size(470, 0); else t.Size(150 * (t.Index == At ? 1.22 : .86), 0); if (!Ui.NoAnim) Ui.From(t.Zoom, ScaleTransform3D.ScaleYProperty, 0, t.Fit * (level == 2 ? 470 : 150 * (t.Index == At ? 1.22 : .86)), 260);
        }
        static BitmapSource Cover(string f) { if (f == null || !File.Exists(f)) return null; try { var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = 320; b.UriSource = new Uri(f); b.EndInit(); b.Freeze(); return b; } catch (Exception e) { if (!(e is IOException || e is NotSupportedException || e is ArgumentException || e is InvalidOperationException || e is FileFormatException)) throw; return null; } }
        // Small pictures keep their square dots.
        static BitmapSource Larger(BitmapSource s)
        {
            int k = Math.Max(1, 384 / s.PixelWidth), w = s.PixelWidth, h = s.PixelHeight; var a = new int[w * h]; new FormatConvertedBitmap(s, PixelFormats.Bgra32, null, 0).CopyPixels(a, w * 4, 0); var b = new int[w * k * h * k]; for (int y = 0; y < h * k; y++) for (int x = 0; x < w * k; x++) b[y * w * k + x] = a[y / k * w + x / k]; var r = BitmapSource.Create(w * k, h * k, 96, 96, PixelFormats.Bgra32, null, b, w * k * 4); r.Freeze(); return r;
        }
        static GeometryModel3D Face(Point3D a, Point3D b, Point3D c, Point3D d, Material m) { var g = new MeshGeometry3D { Positions = new Point3DCollection(new[] { a, b, c, d }), TextureCoordinates = new PointCollection(new[] { new Point(0, 0), new Point(0, 1), new Point(1, 1), new Point(1, 0) }), TriangleIndices = new Int32Collection(new[] { 0, 1, 2, 0, 2, 3 }) }; return new GeometryModel3D(g, m); }
        static Model3D Box(double w, double h, double z, Material front, Material side)
        {
            double x = w / 2, y = h / 2, q = z / 2; var g = new Model3DGroup(); Func<double, double, double, Point3D> p = (a, b, c) => new Point3D(a * x, b * y, c * q);
            g.Children.Add(Face(p(-1, 1, -1), p(-1, -1, -1), p(-1, -1, 1), p(-1, 1, 1), side)); g.Children.Add(Face(p(1, 1, 1), p(1, -1, 1), p(1, -1, -1), p(1, 1, -1), side)); g.Children.Add(Face(p(-1, 1, -1), p(-1, 1, 1), p(1, 1, 1), p(1, 1, -1), side)); g.Children.Add(Face(p(-1, -1, 1), p(-1, -1, -1), p(1, -1, -1), p(1, -1, 1), side)); g.Children.Add(Face(p(-1, 1, 1), p(-1, -1, 1), p(1, -1, 1), p(1, 1, 1), front)); g.Children.Add(Face(p(1, 1, -1), p(1, -1, -1), p(-1, -1, -1), p(-1, 1, -1), front)); g.Freeze(); return g;
        }
        static Material M(Brush b) { var m = new DiffuseMaterial(b); m.Freeze(); return m; }
        static Model3D Slab(BitmapSource p, double w, double h) { var b = new ImageBrush(p); RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.HighQuality); b.Freeze(); var g = new Model3DGroup(); g.Children.Add(Box(w, h, .1, M(Solid.B(Color.FromRgb(38, 43, 56))), M(Solid.B(Color.FromRgb(196, 204, 220))))); g.Children.Add(Box(w, h, .104, M(b), M(Brushes.Transparent))); g.Freeze(); return g; }
        static Model3D Cube(Color c) { var m = M(Solid.B(Look.Mix(c, Colors.White, .2))); return Box(.72, .72, .72, m, m); }

        // A memory card in the console's colours, with its name on the label.
        static readonly Dictionary<string, Model3D> cards = new Dictionary<string, Model3D>();
        static Model3D MemoryCard(string name)
        {
            Model3D m; if (cards.TryGetValue(name, out m)) return m; var l = Look.For(name); Color shell = Look.Mix(l.Shell, Colors.White, l.Light ? 0 : .1), ink = Colors.White;
            var body = Geometry.Combine(new RectangleGeometry(new Rect(-86, -112, 172, 224), 14, 14), Geometry.Combine(new RectangleGeometry(new Rect(-96, 62, 18, 30)), new RectangleGeometry(new Rect(78, 62, 18, 30)), GeometryCombineMode.Union, null), GeometryCombineMode.Exclude, null);
            var g = new Model3DGroup(); g.Children.Add(Solid.Make(body, 15, 2, Solid.Shades(shell), Look.Mix(shell, Colors.Black, .3), Look.Mix(shell, Colors.White, .35), 2.5, d =>
            {
                for (int i = 0; i < 5; i++) { d.DrawRectangle(Ui.B(70, 0, 0, 0), null, new Rect(-58, 72 + i * 7, 116, 2.5)); d.DrawRectangle(Ui.B(50, 255, 255, 255), null, new Rect(-58, 74.5 + i * 7, 116, 1)); }
                var box = new Rect(-66, -88, 132, 142); d.DrawRoundedRectangle(Ui.V(Look.Mix(l.Accent, Colors.White, .12), Look.Mix(l.Accent, Colors.Black, .45)), new Pen(Ui.B(120, 255, 255, 255), 1.5), box, 6, 6); d.DrawImage(l.Face(), new Rect(-42, -80, 84, 84));
                var t = new FormattedText(name, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Ui.Text, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 19, new SolidColorBrush(ink), 1) { MaxTextWidth = 124, TextAlignment = TextAlignment.Center, MaxLineCount = 2 }; d.DrawText(t, new Point(-62, 26 - t.Height / 2 + 2));
            })); g.Freeze(); return cards[name] = g;
        }
        void Step(double dt)
        {
            var t = tiles.FirstOrDefault(x => x.Index == At); if (t == null) return; spin += dt; t.Turn.BeginAnimation(AxisAngleRotation3D.AngleProperty, null); t.Turn.Angle = level == 0 ? Math.Sin(spin * 1.1) * 32 : spin * 52 % 360; odd = !odd; if (odd && t.Icon != null && t.Icon.Moves) ((MeshGeometry3D)t.Skin.Geometry).Positions = t.Icon.Points(spin);
        }
        void Still(Tile t) { if (t.Icon != null && t.Icon.Moves) ((MeshGeometry3D)t.Skin.Geometry).Positions = t.Icon.Points(-1); }

        // ---- one save, large
        void Open()
        {
            var d = Picked; if (d == null) return; level = 2; choice = 0; sheet.Children.Clear(); Action<string, double, Brush, double> add = (s, size, c, gap) => { if (string.IsNullOrEmpty(s)) return; var t = Ui.T(s, size, c); t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, gap, 0, 0); sheet.Children.Add(t); };
            add(d.Title, 48, gold, 0); add(d.Line, 30, white, 4); add(Say(d.Size), 25, pale, 26); add(Day(d.When), 25, pale, 4); add(d.Kept != null ? "Copy of a save from " + Day(d.Kept.Saved.ToLocalTime()) : d.Old != null && Backups.Shared(d.Game) ? "Putting it back takes the saves of all games back to that day." : "", 22, pale, 4);
            choices = new List<KeyValuePair<string, Action>>(); Action<string, Action> can = (s, run) => choices.Add(new KeyValuePair<string, Action>(s, run)); string where = d.Card > 0 ? "memory card " + d.Card : d.Console == "PlayStation" ? "its memory card" : d.Console == "Xbox" ? "the Xbox hard disk" : "";
            if (d.LookOnly) add("This save is laid out in an unusual way. Lounge can look at it, but not change it.", 23, white, 30);
            else if (d.Kind == SaveData.Of.Save)
            {
                if (d.Card > 0 && File.Exists(SaveShelf.Card(3 - d.Card))) can("Copy to memory card " + (3 - d.Card), () => { bool there = SaveShelf.There(d, 3 - d.Card); Action go = () => Work(() => SaveShelf.Across(d), "Copied to memory card " + (3 - d.Card)); if (there) Host.Confirm("Replace the save there?", "Memory card " + (3 - d.Card) + " already has this save. The one there is kept as a copy.", "Replace", go); else go(); });
                can("Keep a copy", () => Work(() => SaveShelf.Keep(d), "Copied. It is under Kept copies")); can("Delete", () => Host.Confirm("Delete this save?", d.Title + (d.Line == "" ? "" : "\n" + d.Line) + "\nA copy stays under Kept copies, so it can be put back.", "Delete", () => Work(() => SaveShelf.Delete(d), "Deleted. A copy is under Kept copies")));
            }
            else if (d.Kind == SaveData.Of.State) can("Delete", () => Host.Confirm("Delete this save state?", d.Title + "\n" + d.Line + "\nIt goes to the Recycle Bin.", "Delete", () => Work(() => SaveShelf.Delete(d), "Moved to the Recycle Bin")));
            else
            {
                can("Put it back", () => Host.Confirm("Put this copy back?", Day(d.When) + (d.Old != null && Backups.Shared(d.Game) ? "\nThese are whole memory cards, so other games go back to that day too." : where == "" ? "" : "\nIt goes back to " + where + ".") + "\nWhat is there now is copied first.", "Put it back", () => Work(() => SaveShelf.PutBack(d), "The save is back in place")));
                can("Delete", () => Host.Confirm("Delete this copy?", d.Title + "\nIt goes to the Recycle Bin.", "Delete", () => Work(() => SaveShelf.Delete(d), "Moved to the Recycle Bin")));
            }
            acts.Children.Clear(); for (int i = 0; i < choices.Count; i++) { int at = i; var t = Ui.T(choices[i].Key, 34); t.Padding = new Thickness(0, 7, 0, 7); t.Cursor = Cursors.Hand; t.MouseMove += (s, e) => { if (MainWindow.MouseReallyMoved && choice != at) { choice = at; Mark(); } }; t.MouseLeftButtonUp += (s, e) => { choice = at; Mark(); Do(Act.Accept); }; acts.Children.Add(t); } sheet.Children.Add(acts); Mark(); Show(); spin = 0; Fly(-900); Ui.SlideIn(sheet, 90, 340, 60);
        }
        void Mark() { for (int i = 0; i < acts.Children.Count; i++) ((TextBlock)acts.Children[i]).Foreground = i == choice ? gold : pale; }
        async void Work(Func<string> run, string done)
        {
            if (Host.GameOn) { Host.Toast("Quit the game first"); return; } if (working) return; working = true; string e; try { e = await Task.Run(run); } finally { working = false; } Store.Log("Save data: " + (e ?? done)); Host.Toast(e ?? done); if (e == null) Read();
        }

        public override void Do(Act a)
        {
            if (working) return;
            if (level == 2)
            {
                if ((a == Act.Up || a == Act.Down) && choices.Count > 1) { choice = (choice + (a == Act.Up ? choices.Count - 1 : 1)) % choices.Count; Sound.Move(); Mark(); } else if (a == Act.Accept && choices.Count > 0) { Sound.Ok(); choices[choice].Value(); } else if (a == Act.Back) { Sound.Back(); level = 1; Show(); Fly(700); } return;
            }
            if (a == Act.Back) { Sound.Back(); if (level == 0 || Only != null) Host.Go(level == 0 && Only == null ? 0 : From); else { level = 0; top = 0; Show(); Fly(700); } return; }
            if (level == 1 && shelves.Count > 1 && (a == Act.PrevFilter || a == Act.NextFilter || a == Act.PrevTab || a == Act.NextTab)) { shelf = (shelf + (a == Act.NextFilter || a == Act.NextTab ? 1 : shelves.Count - 1)) % shelves.Count; index = top = 0; Sound.Move(); Show(); Fly(-700); return; }
            if (Count == 0) return; if (a == Act.Accept) { Sound.Ok(); if (level == 0) Enter(); else Open(); return; }
            int k = At; if (a == Act.Left) k--; else if (a == Act.Right) k++; else if (a == Act.Up) k -= Cols; else if (a == Act.Down) k = k / Cols < (Count - 1) / Cols ? Math.Min(Count - 1, k + Cols) : k; if (k != At && k >= 0 && k < Count) Move(k);
        }
    }
}
