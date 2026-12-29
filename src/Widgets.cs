using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Lounge
{
    static partial class Ui
    {
        public static readonly FontFamily Text = new FontFamily("Bahnschrift, Segoe UI"), Icons = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        // The colours of the look being worn. These brushes are shared and never frozen: Look.Wear recolours them, and all that uses them.
        static SolidColorBrush S(Color c) { return new SolidColorBrush(c); }
        static LinearGradientBrush G(Color a, Color b) { return new LinearGradientBrush(a, b, 90); }
        public static Color Lime = Look.Xbox.Glow;
        public static readonly Brush Bright = S(Look.Xbox.Bright), Body = S(Look.Xbox.Body), Dim = S(Look.Xbox.Dim), Ink = S(Look.Xbox.Ink), Glow = B2(150, Look.Xbox.Glow), Hair = S(Look.Xbox.Hair), Rim = S(Look.Xbox.Rim), Cap = S(Look.Xbox.Cap), Shade = S(Look.Xbox.Shade);
        public static readonly Brush Glass = G(Look.Xbox.Glass1, Look.Xbox.Glass2), Lit = G(Look.Xbox.Lit1, Look.Xbox.Lit2), Edge = G(Look.Xbox.Edge1, Look.Xbox.Edge2), Sheet = G(Look.Xbox.Sheet1, Look.Xbox.Sheet2);
        static Brush B2(byte a, Color c) { return S(Color.FromArgb(a, c.R, c.G, c.B)); }
        // Panels keep to the look's corners, from square to fully round.
        public static void Corners(Grid panel, double radius) { double r = 4 + (radius - 4) * Look.Now.Round; ((Aura)panel.Children[0]).Corner = r; ((Border)panel.Children[1]).CornerRadius = new CornerRadius(r); ((Border)panel.Children[2]).CornerRadius = new CornerRadius(Math.Max(0, r - 7)); }
        public static bool NoAnim;

        public static Brush B(byte a, byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }
        public static Brush V(Color top, Color bottom) { var x = new LinearGradientBrush(top, bottom, 90); x.Freeze(); return x; }
        public static TextBlock T(string s, double size, Brush c = null, bool bold = false)
        {
            return new TextBlock { Text = s, FontSize = size, Foreground = c ?? Bright, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal, FontFamily = Text, TextTrimming = TextTrimming.CharacterEllipsis };
        }
        // Headings are stretched sideways, for the wide lettering of the era.
        public static TextBlock Head(string s, double size, Brush c = null) { var t = T(s.ToUpperInvariant(), size, c, true); t.LayoutTransform = new ScaleTransform(1.2, 1); return t; }
        public static void To(IAnimatable target, DependencyProperty p, double to, int ms = 220)
        {
            if (NoAnim) { target.BeginAnimation(p, null); ((DependencyObject)target).SetValue(p, to); return; }
            target.BeginAnimation(p, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }
        // Starts at "from" at once, holds it for "delay", then eases to "to".
        public static void From(IAnimatable target, DependencyProperty p, double from, double to, int ms, int delay = 0)
        {
            if (NoAnim) { target.BeginAnimation(p, null); ((DependencyObject)target).SetValue(p, to); return; }
            var k = new DoubleAnimationUsingKeyFrames(); Func<int, KeyTime> at = m => KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(m));
            k.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, at(0))); if (delay > 0) k.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, at(delay)));
            k.KeyFrames.Add(new EasingDoubleKeyFrame(to, at(delay + ms), new CubicEase { EasingMode = EasingMode.EaseOut })); target.BeginAnimation(p, k);
        }
        public static void SlideIn(FrameworkElement e, double dx, int ms, int delay = 0)
        {
            var t = e.RenderTransform as TranslateTransform; if (t == null || t.IsFrozen) e.RenderTransform = t = new TranslateTransform();
            From(t, TranslateTransform.XProperty, dx, 0, ms, delay); From(e, UIElement.OpacityProperty, 0, 1, ms, delay);
        }
        // A panel opens from a bright line, like a screen switching on.
        public static void Unfold(FrameworkElement e, int ms, int delay = 0)
        {
            var t = e.RenderTransform as ScaleTransform; if (t == null || t.IsFrozen) { e.RenderTransform = t = new ScaleTransform(1, 1); e.RenderTransformOrigin = new Point(.5, .5); }
            From(t, ScaleTransform.ScaleYProperty, .015, 1, ms, delay); From(t, ScaleTransform.ScaleXProperty, .82, 1, ms, delay); From(e, UIElement.OpacityProperty, 0, 1, ms / 3, delay);
        }
        public static T At<T>(T e, double x, double y) where T : UIElement { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); return e; }
        public static T Place<T>(T e, double l, double t, double r = 0, double b = 0, HorizontalAlignment h = HorizontalAlignment.Stretch, VerticalAlignment v = VerticalAlignment.Top) where T : FrameworkElement
        {
            e.Margin = new Thickness(l, t, r, b); e.HorizontalAlignment = h; e.VerticalAlignment = v; return e;
        }
        public const double HintsUp = 84;     // the button hints sit between the panels and the lines some backdrops draw near the bottom
        // A glowing frame. The glow is its own element, so changing the content does not redraw it.
        public static Grid Panel(UIElement content, double radius = 30)
        {
            var g = new Grid(); var c = new CornerRadius(radius);
            g.Children.Add(new Aura { Corner = radius });
            g.Children.Add(new Border { CornerRadius = c, BorderThickness = new Thickness(3), BorderBrush = Edge, Background = Glass });
            g.Children.Add(new Border { CornerRadius = new CornerRadius(radius - 7), BorderThickness = new Thickness(1), BorderBrush = Hair, Margin = new Thickness(8), IsHitTestVisible = false });
            g.Children.Add(content); return g;
        }

        public static string Ago(long unix)
        {
            if (unix <= 0) return "Not played yet";
            var d = DateTimeOffset.FromUnixTimeSeconds(unix).LocalDateTime; int days = (DateTime.Today - d.Date).Days;
            return days <= 0 ? "Today" : days == 1 ? "Yesterday" : days < 7 ? days + " days ago" : d.ToString(d.Year == DateTime.Today.Year ? "d MMMM" : "MMMM yyyy");
        }
        public static string Time(long seconds) { long m = seconds / 60; return m < 1 ? "Under 1 min" : m < 60 ? m + " min" : m / 60 + " h " + m % 60 + " min"; }
        public static string Hours(Game g)
        {
            long m = g.Minutes; return m >= 60 ? m / 60 + (m / 60 == 1 ? " hour" : " hours") : m > 0 ? m + " min" : "None yet";
        }
    }

    // Decodes covers off the UI thread at the size they are shown, and remembers recent ones.
    static class Images
    {
        static readonly Dictionary<string, BitmapSource> cache = new Dictionary<string, BitmapSource>(); static readonly Queue<string> order = new Queue<string>();
        public static int Pending;
        public static async void Load(string path, Func<bool> wanted, Action<BitmapSource> done)
        {
            BitmapSource b;
            if (cache.TryGetValue(path, out b)) { done(b); return; }
            Pending++;
            try
            {
                if (!Ui.NoAnim) await Task.Delay(70);          // holding a direction should not decode every cover on the way
                if (!wanted()) return;
                b = await Task.Run(() =>
                {
                    try
                    {
                        var i = new BitmapImage(); i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; i.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                        i.UriSource = new Uri(path); i.DecodePixelWidth = 760; i.EndInit(); i.Freeze(); return (BitmapSource)i;
                    }
                    catch (Exception e) { Store.Log("Picture " + path + ": " + e.Message); return null; }
                });
                if (b == null) { if (wanted()) done(null); return; }
                if (!cache.ContainsKey(path)) { cache[path] = b; order.Enqueue(path); if (order.Count > 16) cache.Remove(order.Dequeue()); }
                Press.Made(); if (wanted()) done(b);
            }
            finally { Pending--; }
        }
        public static void Forget() { cache.Clear(); order.Clear(); Press.Forget(); }
    }

    // A capsule-shaped line: label on the left, value on the right. Lights up when selected.
    class Capsule : Grid
    {
        readonly Border body; readonly Halo halo; readonly TextBlock label, value; bool lit; readonly bool bare;
        public Capsule(double height, double size, bool bare)
        {
            this.bare = bare; Height = height; Cursor = Cursors.Hand; Background = Brushes.Transparent;
            label = Ui.T("", size, null, !bare); value = Ui.T("", size * (bare ? .74 : .66)); label.VerticalAlignment = value.VerticalAlignment = VerticalAlignment.Center;
            if (!bare) label.LayoutTransform = new ScaleTransform(1.15, 1);
            value.Margin = new Thickness(24, 0, 0, 0); value.TextAlignment = TextAlignment.Right; value.MaxWidth = 430;
            var g = new Grid { Margin = new Thickness(height * .42, 0, height * .42, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); Grid.SetColumn(value, 1); g.Children.Add(label); g.Children.Add(value);
            body = new Border { CornerRadius = new CornerRadius(height / 2 * Look.Now.Round), BorderThickness = new Thickness(bare ? 0 : 3), BorderBrush = Ui.Edge }; halo = new Halo(bare); Children.Add(halo); Children.Add(body); Children.Add(g); Light(true); Light(false);
        }
        public void Corners() { body.CornerRadius = new CornerRadius(Height / 2 * Look.Now.Round); if (lit) { lit = false; Light(true); } }
        public void Set(string l, string v) { label.Text = l; value.Text = v ?? ""; }
        public void Light(bool on)
        {
            if (on == lit) return; lit = on;
            body.Background = on ? Ui.Lit : bare ? null : Ui.Glass; label.Foreground = on ? Ui.Ink : Ui.Body; value.Foreground = on ? Ui.Ink : Ui.Dim;
            halo.Opacity = on ? 1 : 0; if (on) halo.Dress(Height, body.CornerRadius.TopLeft);
        }
    }

    // The glow round a lit line. It is blurred once for each colour and shape, and stretched to the line's width: blurring it at every step made the screen wait.
    class Halo : FrameworkElement
    {
        static readonly Dictionary<string, ImageSource[]> made = new Dictionary<string, ImageSource[]>(); readonly bool small; ImageSource[] worn; string want; double reach, height, corner;
        public Halo(bool small) { this.small = small; IsHitTestVisible = false; Opacity = 0; reach = small ? 26 : 50; Loaded += (s, e) => Again(); IsVisibleChanged += (s, e) => Again(); }
        void Again() { if (Opacity > 0) Dress(height, corner); }
        public async void Dress(double height, double corner)
        {
            this.height = height; this.corner = corner; if (!IsLoaded || !IsVisible) return;      // while the window is being built, what is waited for would come back on another thread
            var c = Ui.Lime; string key = want = c + "|" + small + "|" + height + "|" + corner; ImageSource[] p;
            if (!made.TryGetValue(key, out p)) { p = await Press.Run(() => Blur(c, height, corner)); if (p == null) return; made[key] = p; }
            if (want != key || worn == p) return; worn = p; InvalidateVisual();
        }
        const double K = 2, Mid = 8; double Ends { get { return Math.Max(reach, 1) * 2; } }
        ImageSource[] Blur(Color c, double h, double corner)
        {
            double w = 2 * Ends + Mid; var b = new Border { Width = w, Height = h, CornerRadius = new CornerRadius(corner), Background = new SolidColorBrush(c), Margin = new Thickness(reach), Effect = new DropShadowEffect { Color = c, BlurRadius = small ? 22 : 46, ShadowDepth = 0, Opacity = small ? .7 : .95 } };
            var all = new Size(w + 2 * reach, h + 2 * reach); var g = new Grid(); g.Children.Add(b); g.Measure(all); g.Arrange(new Rect(all)); var r = new RenderTargetBitmap((int)(all.Width * K), (int)(all.Height * K), 96 * K, 96 * K, PixelFormats.Pbgra32); r.Render(g); r.Freeze();
            int e = (int)((reach + Ends) * K), m = (int)(Mid * K); return new[] { new Int32Rect(0, 0, e, r.PixelHeight), new Int32Rect(e, 0, m, r.PixelHeight), new Int32Rect(e + m, 0, e, r.PixelHeight) }.Select(x => { var part = new WriteableBitmap(new CroppedBitmap(r, x)); part.Freeze(); return (ImageSource)part; }).ToArray();
        }
        protected override void OnRender(DrawingContext d)
        {
            if (worn == null) return; double w = ActualWidth, h = ActualHeight, e = reach + Ends; if (w < 2 * Ends) return;
            d.DrawImage(worn[0], new Rect(-reach, -reach, e, h + 2 * reach)); d.DrawImage(worn[1], new Rect(Ends, -reach, w - 2 * Ends, h + 2 * reach)); d.DrawImage(worn[2], new Rect(w - Ends, -reach, e, h + 2 * reach));
        }
        protected override void OnRenderSizeChanged(SizeChangedInfo i) { base.OnRenderSizeChanged(i); InvalidateVisual(); }
    }

    // The glow round a panel, made the same way: the corners are kept, the sides stretched. When the look changes, the new one fades in over the old.
    class Aura : Grid
    {
        class Ring : FrameworkElement
        {
            public ImageSource[] P;
            protected override void OnRender(DrawingContext d)
            {
                double w = ActualWidth, h = ActualHeight; if (P == null || w <= 0 || h <= 0) return;
                if (w < 2 * End || h < 2 * End)      // too small for all of the corners: each fills its quarter
                {
                    double n = End + Reach, cx = w / 2, cy = h / 2; for (int i = 0; i < 4; i++) { bool r = i % 2 > 0, b = i > 1; d.PushClip(new RectangleGeometry(new Rect(new Point(r ? cx : -Reach, b ? cy : -Reach), new Point(r ? w + Reach : cx, b ? h + Reach : cy)))); d.DrawImage(P[(b ? 6 : 0) + (r ? 2 : 0)], new Rect(r ? w + Reach - n : -Reach, b ? h + Reach - n : -Reach, n, n)); if (w >= 2 * End && !r) d.DrawImage(P[b ? 7 : 1], new Rect(End, b ? h + Reach - n : -Reach, w - 2 * End, n)); d.Pop(); if (w >= 2 * End && r) { d.PushClip(new RectangleGeometry(new Rect(new Point(cx, b ? cy : -Reach), new Point(w - End, b ? h + Reach : cy)))); d.DrawImage(P[b ? 7 : 1], new Rect(End, b ? h + Reach - n : -Reach, w - 2 * End, n)); d.Pop(); } }
                    return;
                }
                double[] x = { -Reach, End, w - End, w + Reach }, y = { -Reach, End, h - End, h + Reach };
                for (int i = 0; i < 9; i++) if (i != 4) { int c = i % 3, r = i / 3; d.DrawImage(P[i], new Rect(x[c], y[r], x[c + 1] - x[c], y[r + 1] - y[r])); }
            }
            protected override void OnRenderSizeChanged(SizeChangedInfo i) { base.OnRenderSizeChanged(i); InvalidateVisual(); }
        }
        const double Reach = 30, End = 62, Mid = 8, K = 1; static readonly Dictionary<string, ImageSource[]> made = new Dictionary<string, ImageSource[]>(); Ring now; string want; double corner; bool seen;
        public Aura() { IsHitTestVisible = false; IsVisibleChanged += (s, e) => Dress(); Action<Look> l = x => Dress(); Loaded += (s, e) => { if (seen) return; seen = true; Look.Changed += l; Dress(); }; Unloaded += (s, e) => { if (seen) Look.Changed -= l; seen = false; }; }
        public double Corner { set { if (corner == value) return; corner = value; Dress(); } }
        async void Dress()
        {
            if (!seen || !IsVisible) return;
            var c = Look.Now.Glow; c.A = 150; double r = corner; string key = c + "|" + r; if (want == key) return; want = key; ImageSource[] p;
            if (!made.TryGetValue(key, out p)) { p = await Press.Run(() => Blur(c, r)); if (p == null) return; made[key] = p; } if (want != key) return;
            var old = now; now = new Ring { P = p }; Children.Add(now); if (old == null) return; if (Ui.NoAnim) { Children.Clear(); Children.Add(now); return; }
            var mine = now; Ui.From(mine, OpacityProperty, 0, 1, 260); var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(260)); a.Completed += (s, e) => Children.Remove(old); old.BeginAnimation(OpacityProperty, a);
        }
        static ImageSource[] Blur(Color c, double corner)
        {
            double w = 2 * End + Mid, all = w + 2 * Reach; var b = new Border { Width = w, Height = w, CornerRadius = new CornerRadius(corner), BorderThickness = new Thickness(5), BorderBrush = new SolidColorBrush(c), Margin = new Thickness(Reach), Effect = new BlurEffect { Radius = 26 } };
            var g = new Grid(); g.Children.Add(b); g.Measure(new Size(all, all)); g.Arrange(new Rect(0, 0, all, all)); var r = new RenderTargetBitmap((int)(all * K), (int)(all * K), 96 * K, 96 * K, PixelFormats.Pbgra32); r.Render(g); r.Freeze();
            int e = (int)((Reach + End) * K), m = (int)(Mid * K); int[] at = { 0, e, e + m }, size = { e, m, e }; return Enumerable.Range(0, 9).Select(i => { var part = new WriteableBitmap(new CroppedBitmap(r, new Int32Rect(at[i % 3], at[i / 3], size[i % 3], size[i / 3]))); part.Freeze(); return (ImageSource)part; }).ToArray();
        }
    }

    // A framed list of games. A fixed set of lines is reused while scrolling, so length does not matter.
    class GameList : Grid
    {
        const double RowH = 56; readonly Capsule[] rows; readonly TextBlock empty = Ui.T("", 27, Ui.Dim); readonly Border thumb = new Border { Width = 8, CornerRadius = new CornerRadius(4), Background = Ui.Lit, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
        public List<Game> Items = new List<Game>(); public int Index; int top; public bool Active = true; public Action Changed; public Action<Game> Chosen, Options; public Func<Game, string> Note = g => g.Platform;
        public GameList(int count)
        {
            rows = new Capsule[count]; Height = count * RowH; var stack = new StackPanel { Margin = new Thickness(0, 0, 26, 0) }; Children.Add(stack);
            for (int i = 0; i < count; i++)
            {
                int at = i; var r = rows[i] = new Capsule(RowH, 27, true); stack.Children.Add(r);
                r.MouseMove += (s, e) => { if (MainWindow.MouseReallyMoved && Active && Index != top + at && top + at < Items.Count) { Index = top + at; Update(); } };
                r.MouseLeftButtonUp += (s, e) => { if (top + at < Items.Count) { Index = top + at; Chosen(Items[Index]); Update(); } };
                r.MouseRightButtonUp += (s, e) => { if (top + at < Items.Count) { Index = top + at; Update(); Options(Items[Index]); } };
            }
            Children.Add(new Border { Width = 8, CornerRadius = new CornerRadius(4), Background = Ui.Hair, HorizontalAlignment = HorizontalAlignment.Right }); Children.Add(thumb);
            empty.TextWrapping = TextWrapping.Wrap; empty.TextAlignment = TextAlignment.Center; empty.VerticalAlignment = VerticalAlignment.Center; Children.Add(empty);
        }
        public void Corners() { foreach (var r in rows) r.Corners(); }
        public Game Current { get { return Index < Items.Count ? Items[Index] : null; } }
        public void SetItems(List<Game> items, Game keep, string whenEmpty)
        {
            Items = items; Index = Math.Max(0, keep == null ? 0 : items.FindIndex(g => g.Id == keep.Id)); top = Math.Max(0, Math.Min(Index - rows.Length / 2, items.Count - rows.Length)); empty.Text = items.Count == 0 ? whenEmpty : ""; Update();
        }
        public bool Move(int by)
        {
            int n = Math.Max(0, Math.Min(Items.Count - 1, Index + by)); if (n == Index || Items.Count == 0) return false;
            if (Math.Abs(by) > 1) top += by;
            Index = n; Update(); return true;
        }
        public void Cascade(double dx, int delay = 0) { for (int i = 0; i < rows.Length; i++) Ui.SlideIn(rows[i], dx, 240, delay + i * 18); }
        public int PageSize { get { return rows.Length; } }
        public void Update()
        {
            int n = rows.Length; if (Index < top + 1) top = Index - 1; if (Index > top + n - 2) top = Index - n + 2; top = Math.Max(0, Math.Min(top, Items.Count - n));
            for (int i = 0; i < n; i++)
            {
                var g = top + i < Items.Count ? Items[top + i] : null; rows[i].Visibility = g == null ? Visibility.Hidden : Visibility.Visible; if (g == null) continue;
                rows[i].Set((g.State.Fav ? "★ " : "") + g.Title + (g.State.Hidden ? "  (hidden)" : ""), Note(g)); rows[i].Light(Active && top + i == Index);
            }
            bool bar = Items.Count > n; thumb.Visibility = bar ? Visibility.Visible : Visibility.Hidden;
            if (bar) { thumb.Height = Math.Max(40, Height * n / Items.Count); thumb.Margin = new Thickness(0, (Height - thumb.Height) * top / (Items.Count - n), 0, 0); }
            if (Changed != null) Changed();
        }
    }

    class MenuItemDef { public string Text, Value; public Action Run; public bool Keep; }

    // A framed box in the middle of the screen, for options and settings.
    class Dialog : Grid
    {
        readonly StackPanel list = new StackPanel(); readonly TextBlock title = Ui.Head("", 34), sub = Ui.T("", 22, Ui.Dim); readonly ScaleTransform zoom = new ScaleTransform(1, 1);
        class Level { public string Title, Sub; public Func<List<MenuItemDef>> Build; public Action Left; public Action<PadCard, MenuItemDef> Beside; public int Index, Top; } const int Most = 12; Grid box; readonly TextBlock more = Ui.T("", 20, Ui.Dim);
        readonly Stack<Level> stack = new Stack<Level>(); List<MenuItemDef> items = new List<MenuItemDef>(); readonly List<Capsule> rows = new List<Capsule>();
        public bool Open { get { return stack.Count > 0; } }
        public object Token { get { return stack.Count > 0 ? stack.Peek() : null; } }   // tells whether the same box is still up
        public Action Chose; readonly PadCard card = new PadCard { Margin = new Thickness(36, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };

        public Dialog()
        {
            var shade = new Border { Background = Ui.Shade }; shade.MouseLeftButtonUp += (s, e) => CloseAll();
            title.TextWrapping = sub.TextWrapping = TextWrapping.Wrap; title.TextAlignment = sub.TextAlignment = TextAlignment.Center; sub.Margin = new Thickness(0, 8, 0, 0); list.Margin = new Thickness(0, 26, 0, 0);
            var all = new StackPanel { Margin = new Thickness(44, 40, 44, 40) }; all.Children.Add(title); all.Children.Add(sub); all.Children.Add(list); more.TextAlignment = TextAlignment.Center; more.Margin = new Thickness(0, 12, 0, -14); all.Children.Add(more);
            var p = Ui.Panel(all, 38); ((Border)p.Children[1]).Background = Ui.Sheet; box = p; p.Width = 800; p.VerticalAlignment = VerticalAlignment.Center;
            var both = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, RenderTransform = zoom, RenderTransformOrigin = new Point(.5, .5) }; both.Children.Add(p); both.Children.Add(card);
            Children.Add(shade); Children.Add(both); Visibility = Visibility.Collapsed;
        }
        // left: runs when this box is left by going back or closing it, not when a line in it closed it. beside: shows the controller next to the list, for the line that is lit.
        public void Show(string t, string s, Func<List<MenuItemDef>> build, Action left = null, Action<PadCard, MenuItemDef> beside = null, int start = 0)
        {
            bool first = !Open; stack.Push(new Level { Title = t, Sub = s, Build = build, Left = left, Beside = beside, Index = start }); Fill(); Visibility = Visibility.Visible;
            IsHitTestVisible = true; for (int i = 0; i < rows.Count; i++) Ui.SlideIn(rows[i], 50, 200, (first ? 110 : 0) + i * 20);
            if (first) { Ui.From(this, OpacityProperty, 0, 1, 140); Ui.From(zoom, ScaleTransform.ScaleXProperty, .8, 1, 240); Ui.From(zoom, ScaleTransform.ScaleYProperty, .02, 1, 240); }
        }
        public void Back() { var gone = stack.Pop(); if (Open) { Fill(); for (int i = 0; i < rows.Count; i++) Ui.SlideIn(rows[i], -50, 180, i * 15); } else Hide(); if (gone.Left != null) gone.Left(); }
        public void CloseAll(bool chosen = false) { if (!Open) return; var left = chosen ? null : stack.Select(l => l.Left).FirstOrDefault(l => l != null); stack.Clear(); Hide(); if (left != null) left(); }
        void Hide()
        {
            IsHitTestVisible = false; if (Ui.NoAnim) { Visibility = Visibility.Collapsed; return; }
            Ui.To(zoom, ScaleTransform.ScaleYProperty, .02, 150); var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(170)); a.Completed += (s, e) => { if (!Open) Visibility = Visibility.Collapsed; }; BeginAnimation(OpacityProperty, a);
        }
        void Fill()
        {
            var l = stack.Peek(); title.Text = l.Title.ToUpperInvariant(); sub.Text = l.Sub; sub.Visibility = l.Sub == "" ? Visibility.Collapsed : Visibility.Visible;
            double room = Math.Min(860, ActualWidth - box.Width - 160); bool was = card.Visibility == Visibility.Visible, on = l.Beside != null && room >= 420; card.Visibility = on ? Visibility.Visible : Visibility.Collapsed; if (on) { card.Width = room; card.Corners(); if (!was) Ui.From(card, OpacityProperty, 0, 1, 260); }
            items = l.Build(); Ui.Corners(box, 38); Rows();
        }
        // Only the lines in view exist, so a folder with a thousand files opens as fast as a short menu.
        void Rows()
        {
            var l = stack.Peek(); l.Index = Math.Max(0, Math.Min(l.Index, items.Count - 1)); l.Top = Math.Max(0, Math.Min(l.Top, items.Count - Most)); if (l.Index < l.Top) l.Top = l.Index; if (l.Index >= l.Top + Most) l.Top = l.Index - Most + 1;
            list.Children.Clear(); rows.Clear(); more.Visibility = items.Count > Most ? Visibility.Visible : Visibility.Collapsed; more.Text = l.Index + 1 + " of " + items.Count;
            for (int i = l.Top; i < Math.Min(items.Count, l.Top + Most); i++)
            {
                int at = i; var r = new Capsule(58, 27, true); r.Set(items[i].Text, items[i].Value); rows.Add(r); list.Children.Add(r);
                r.MouseMove += (s, e) => { if (MainWindow.MouseReallyMoved && Open && stack.Peek().Index != at) { stack.Peek().Index = at; Light(); } };
                r.MouseLeftButtonUp += (s, e) => { e.Handled = true; stack.Peek().Index = at; Choose(); };
            }
            Light();
        }
        void Light() { var l = stack.Peek(); if (l.Index < l.Top || l.Index >= l.Top + Most) { Rows(); return; } for (int i = 0; i < rows.Count; i++) rows[i].Light(l.Top + i == l.Index); more.Text = l.Index + 1 + " of " + items.Count; Beside(l); }
        void Beside(Level l) { if (l.Beside != null && l.Index >= 0 && l.Index < items.Count) l.Beside(card, items[l.Index]); }
        public void Refresh() { if (Open) Fill(); }
        public void Pick(string text) { int i = items.FindIndex(x => x.Text == text); if (i < 0) throw new ArgumentException("no \"" + text + "\" in " + string.Join("; ", items.Take(12).Select(x => x.Text))); stack.Peek().Index = i; Light(); Choose(); }      // for tests
        void Choose()
        {
            if (items.Count == 0) return; var it = items[stack.Peek().Index]; var level = stack.Peek(); Sound.Ok(); if (Chose != null) Chose();
            if (it.Keep) { it.Run(); if (Open && stack.Peek() == level) Fill(); } else { CloseAll(true); it.Run(); }
        }
        public void Do(Act a)
        {
            var l = stack.Peek();
            if (a == Act.Up || a == Act.Down) { l.Index = (l.Index + (a == Act.Up ? items.Count - 1 : 1)) % items.Count; Sound.Move(); Light(); }
            else if ((a == Act.Left || a == Act.Right) && items.Count > Most) { l.Index = Math.Max(0, Math.Min(items.Count - 1, l.Index + (a == Act.Left ? 1 - Most : Most - 1))); Sound.Move(); Light(); }
            else if (a == Act.Accept) Choose();
            else if (a == Act.Back) { Sound.Back(); Back(); }
            else if (a == Act.Menu || a == Act.Options) { Sound.Back(); CloseAll(); }
        }
    }
}
