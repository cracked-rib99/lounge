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
        public static void Corners(Grid panel, double radius) { double r = 4 + (radius - 4) * Look.Now.Round; ((Border)((Decorator)panel.Children[0]).Child).CornerRadius = ((Border)panel.Children[1]).CornerRadius = new CornerRadius(r); ((Border)panel.Children[2]).CornerRadius = new CornerRadius(Math.Max(0, r - 7)); }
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
            g.Children.Add(new Decorator { Child = new Border { CornerRadius = c, BorderThickness = new Thickness(5), BorderBrush = Glow, Effect = new BlurEffect { Radius = 26 } }, CacheMode = new BitmapCache(.75), IsHitTestVisible = false });       // kept as a picture, or it would be blurred again whenever a line inside changes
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
        readonly Border body; readonly TextBlock label, value; bool lit; readonly bool bare;
        public Capsule(double height, double size, bool bare)
        {
            this.bare = bare; Height = height; Cursor = Cursors.Hand; Background = Brushes.Transparent;
            label = Ui.T("", size, null, !bare); value = Ui.T("", size * (bare ? .74 : .66)); label.VerticalAlignment = value.VerticalAlignment = VerticalAlignment.Center;
            if (!bare) label.LayoutTransform = new ScaleTransform(1.15, 1);
            value.Margin = new Thickness(24, 0, 0, 0); value.TextAlignment = TextAlignment.Right; value.MaxWidth = 430;
            var g = new Grid { Margin = new Thickness(height * .42, 0, height * .42, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); Grid.SetColumn(value, 1); g.Children.Add(label); g.Children.Add(value);
            body = new Border { CornerRadius = new CornerRadius(height / 2 * Look.Now.Round), BorderThickness = new Thickness(bare ? 0 : 3), BorderBrush = Ui.Edge }; Children.Add(body); Children.Add(g); Light(true); Light(false);
        }
        public void Corners() { body.CornerRadius = new CornerRadius(Height / 2 * Look.Now.Round); if (lit) { lit = false; Light(true); } }
        public void Set(string l, string v) { label.Text = l; value.Text = v ?? ""; }
        public void Light(bool on)
        {
            if (on == lit) return; lit = on;
            body.Background = on ? Ui.Lit : bare ? null : Ui.Glass; label.Foreground = on ? Ui.Ink : Ui.Body; value.Foreground = on ? Ui.Ink : Ui.Dim;
            body.Effect = on ? Ui.Halo(bare) : null;
        }
    }

    // The glow round a lit line, made once for each colour.
    static partial class Ui
    {
        static readonly Dictionary<string, Effect> halos = new Dictionary<string, Effect>();
        public static Effect Halo(bool small) { Effect e; string k = Lime + "|" + small; if (!halos.TryGetValue(k, out e)) { halos[k] = e = new DropShadowEffect { Color = Lime, BlurRadius = small ? 22 : 46, ShadowDepth = 0, Opacity = small ? .7 : .95 }; e.Freeze(); } return e; }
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
        class Level { public string Title, Sub; public Func<List<MenuItemDef>> Build; public int Index, Top; } const int Most = 12; Grid box; readonly TextBlock more = Ui.T("", 20, Ui.Dim);
        readonly Stack<Level> stack = new Stack<Level>(); List<MenuItemDef> items = new List<MenuItemDef>(); readonly List<Capsule> rows = new List<Capsule>();
        public bool Open { get { return stack.Count > 0; } }
        public object Token { get { return stack.Count > 0 ? stack.Peek() : null; } }   // tells whether the same box is still up
        public Action Chose;

        public Dialog()
        {
            var shade = new Border { Background = Ui.Shade }; shade.MouseLeftButtonUp += (s, e) => CloseAll();
            title.TextWrapping = sub.TextWrapping = TextWrapping.Wrap; title.TextAlignment = sub.TextAlignment = TextAlignment.Center; sub.Margin = new Thickness(0, 8, 0, 0); list.Margin = new Thickness(0, 26, 0, 0);
            var all = new StackPanel { Margin = new Thickness(44, 40, 44, 40) }; all.Children.Add(title); all.Children.Add(sub); all.Children.Add(list); more.TextAlignment = TextAlignment.Center; more.Margin = new Thickness(0, 12, 0, -14); all.Children.Add(more);
            var p = Ui.Panel(all, 38); ((Border)p.Children[1]).Background = Ui.Sheet; box = p; p.Width = 800; p.HorizontalAlignment = HorizontalAlignment.Center; p.VerticalAlignment = VerticalAlignment.Center; p.RenderTransform = zoom; p.RenderTransformOrigin = new Point(.5, .5);
            Children.Add(shade); Children.Add(p); Visibility = Visibility.Collapsed;
        }
        public void Show(string t, string s, Func<List<MenuItemDef>> build)
        {
            bool first = !Open; stack.Push(new Level { Title = t, Sub = s, Build = build }); Fill(); Visibility = Visibility.Visible;
            IsHitTestVisible = true; for (int i = 0; i < rows.Count; i++) Ui.SlideIn(rows[i], 50, 200, (first ? 110 : 0) + i * 20);
            if (first) { Ui.From(this, OpacityProperty, 0, 1, 140); Ui.From(zoom, ScaleTransform.ScaleXProperty, .8, 1, 240); Ui.From(zoom, ScaleTransform.ScaleYProperty, .02, 1, 240); }
        }
        public void Back() { stack.Pop(); if (Open) { Fill(); for (int i = 0; i < rows.Count; i++) Ui.SlideIn(rows[i], -50, 180, i * 15); } else Hide(); }
        public void CloseAll() { if (!Open) return; stack.Clear(); Hide(); }
        void Hide()
        {
            IsHitTestVisible = false; if (Ui.NoAnim) { Visibility = Visibility.Collapsed; return; }
            Ui.To(zoom, ScaleTransform.ScaleYProperty, .02, 150); var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(170)); a.Completed += (s, e) => { if (!Open) Visibility = Visibility.Collapsed; }; BeginAnimation(OpacityProperty, a);
        }
        void Fill()
        {
            var l = stack.Peek(); title.Text = l.Title.ToUpperInvariant(); sub.Text = l.Sub; sub.Visibility = l.Sub == "" ? Visibility.Collapsed : Visibility.Visible;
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
        void Light() { var l = stack.Peek(); if (l.Index < l.Top || l.Index >= l.Top + Most) { Rows(); return; } for (int i = 0; i < rows.Count; i++) rows[i].Light(l.Top + i == l.Index); more.Text = l.Index + 1 + " of " + items.Count; }
        public void Refresh() { if (Open) Fill(); }
        public void Pick(string text) { int i = items.FindIndex(x => x.Text == text); if (i < 0) throw new ArgumentException("no \"" + text + "\" in " + string.Join("; ", items.Take(12).Select(x => x.Text))); stack.Peek().Index = i; Light(); Choose(); }      // for tests
        void Choose()
        {
            if (items.Count == 0) return; var it = items[stack.Peek().Index]; var level = stack.Peek(); Sound.Ok(); if (Chose != null) Chose();
            if (it.Keep) { it.Run(); if (Open && stack.Peek() == level) Fill(); } else { CloseAll(); it.Run(); }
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
