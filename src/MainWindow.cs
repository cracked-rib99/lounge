using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.IO.Path;

[assembly: AssemblyTitle("Lounge")]
[assembly: AssemblyProduct("Lounge")]
[assembly: AssemblyDescription("Fullscreen game launcher")]
[assembly: AssemblyCompany("Personal build")]
[assembly: AssemblyVersion("2.3.0.0")]

namespace Lounge
{
    abstract class Page : Grid
    {
        protected readonly MainWindow Host;
        protected Page(MainWindow h) { Host = h; }
        public abstract void Do(Act a);
        public abstract void Reload();                 // the library or a game's state changed
        public virtual void Entered() { }
        public virtual void Arrive() { }               // play the entrance
        public virtual bool Typed(string s) { return false; }
        public abstract string[] Hints { get; }        // "Accept|Play"
        protected bool GameKeys(Act a, Game g)
        {
            if (g == null || (a != Act.Accept && a != Act.Options && a != Act.Fav)) return false;
            if (a == Act.Accept) Host.Play(g); else if (a == Act.Options) Host.GameMenu(g); else Host.ToggleFav(g);
            return true;
        }
    }

    // The orb, with a pipe to each choice.
    class HubPage : Page
    {
        class Item { public string Text, Value; public Action Run; public Game Game; }
        const double CX = 480, CY = 540, Pitch = 108, H = 78; List<Item> items = new List<Item>(); int index;
        readonly Canvas body = new Canvas(); readonly List<Capsule> rows = new List<Capsule>(); readonly List<Pod> pods = new List<Pod>();
        readonly TextBlock now = Ui.T("", 33, null, true), total = Ui.T("", 33, null, true), nowName = Ui.T("", 21, Ui.Dim), totalName = Ui.T("Total play time", 21, Ui.Dim); readonly Grid times, two = new Grid { Margin = new Thickness(20, 0, 20, 2) }; readonly Border line = new Border { Width = 1, Background = Ui.Hair, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 24, 0, 24) };
        public HubPage(MainWindow h) : base(h)
        {
            Look.Changed += l => { foreach (var r in rows) r.Corners(); }; Children.Add(body);
            for (int i = 0; i < 2; i++)
            {
                two.ColumnDefinitions.Add(new ColumnDefinition()); var name = i == 0 ? nowName : totalName; var time = i == 0 ? now : total; name.HorizontalAlignment = time.HorizontalAlignment = HorizontalAlignment.Center;
                var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; s.Children.Add(name); s.Children.Add(time); Grid.SetColumn(s, i); two.Children.Add(s);
            }
            two.Children.Add(line);
            times = Ui.Panel(two, 30); times.Width = 560; times.Height = 112; times.IsHitTestVisible = false; times.Visibility = Visibility.Collapsed; Children.Add(Ui.Place(times, CX - 280, 892, 0, 0, HorizontalAlignment.Left));
        }
        // Under the orb: how long the game on Continue was played in all, and while it runs also this session. Without a game running it belongs to Continue alone.
        public void Times()
        {
            var g = items.Count > 0 ? Host.Playing ?? items[0].Game : null; var s = Host.Playing == null ? null : Host.Now(); if (g == null || s == null && index != 0) { times.Visibility = Visibility.Collapsed; return; }
            if (s != null) { nowName.Text = Pause.On ? "This session, paused" : "This session"; now.Text = Ui.Time(s.Seconds); } total.Text = Ui.Time(g.Minutes * 60 + (s == null ? 0 : s.Seconds));
            double w = s == null ? 280 : 560; bool shown = times.Visibility == Visibility.Visible; if (shown && times.Width == w) return;
            two.ColumnDefinitions[0].Width = new GridLength(s == null ? 0 : 1, GridUnitType.Star); line.Visibility = s == null ? Visibility.Collapsed : Visibility.Visible;
            times.Width = w; times.Margin = new Thickness(CX - w / 2, 892, 0, 0); times.Visibility = Visibility.Visible; Ui.Unfold(times, 320);
        }
        public override string[] Hints { get { return new[] { "Accept|Select", "Search|Search game library", "News|Notifications", "Discord|Discord" }; } }
        public override void Reload()
        {
            string keep = index < items.Count ? items[index].Text : null; var v = Host.Visible; items = new List<Item>();
            var last = Host.Playing ?? v.Where(g => g.LastPlayed > 0).OrderByDescending(g => g.LastPlayed).FirstOrDefault();
            if (last != null) items.Add(new Item { Text = "Continue", Value = last.Title, Game = last, Run = () => Host.Play(last) });
            items.Add(new Item { Text = "Games", Value = v.Count.ToString(), Run = () => Host.OpenList(ListPage.All) });
            items.Add(new Item { Text = "Systems", Value = Host.Platforms().Count().ToString(), Run = () => Host.Go(3) });
            int favs = v.Count(g => g.State.Fav); if (favs > 0) items.Add(new Item { Text = "Favourites", Value = favs.ToString(), Run = () => Host.OpenList(ListPage.Favs) });
            items.Add(new Item { Text = "Extras", Value = Notices.Unseen > 0 ? Notices.Unseen + " new" : null, Run = () => Host.ExtrasMenu() });
            items.Add(new Item { Text = "Settings", Run = () => Host.SystemMenu() });
            items.Add(new Item { Text = "Power", Run = () => Host.PowerMenu() });
            index = Math.Max(0, items.FindIndex(i => i.Text == keep)); body.Children.Clear(); rows.Clear(); pods.Clear();
            for (int i = 0; i < items.Count; i++)
            {
                int at = i; double dy = (i - (items.Count - 1) / 2.0) * Pitch, x = CX + Math.Sqrt(490 * 490 - dy * dy);
                double px = x - 62;
                var pod = new Pod(); pods.Add(pod); body.Children.Add(Ui.At(pod, px, CY + dy));
                var c = new Capsule(H, 34, false) { Width = 720 }; c.Set(items[i].Text.ToUpperInvariant(), items[i].Value); rows.Add(c);
                c.MouseMove += (s, e) => { if (MainWindow.MouseReallyMoved && index != at) { index = at; Paint(); } };
                c.MouseLeftButtonUp += (s, e) => { index = at; Paint(); Choose(); };
            }
            for (int i = 0; i < rows.Count; i++) { double dy = (i - (items.Count - 1) / 2.0) * Pitch; body.Children.Add(Ui.At(rows[i], CX + Math.Sqrt(490 * 490 - dy * dy), CY + dy - H / 2)); }
            Paint();
        }
        void Paint() { for (int i = 0; i < rows.Count; i++) { rows[i].Light(i == index); pods[i].Light(i == index); } Times(); Host.HoldSign(); Host.Hear(); }
        public Game LitGame { get { return index < items.Count ? items[index].Game : null; } }
        public string Lit { get { return index < items.Count ? items[index].Text : null; } }
        public string LitCover { get { return index < items.Count && items[index].Game != null ? items[index].Game.Cover : null; } }
        public override void Arrive()
        {
            for (int i = 0; i < rows.Count; i++)
            {
                Ui.SlideIn(rows[i], 260, 380, 160 + i * 45); var z = new ScaleTransform(1, 1); pods[i].RenderTransform = z; Ui.From(z, ScaleTransform.ScaleXProperty, 0, 1, 320, 120 + i * 45); Ui.From(z, ScaleTransform.ScaleYProperty, 0, 1, 320, 120 + i * 45);
            }
        }
        // A game has started: Continue leads back to it.
        public void Playing() { index = 0; Reload(); index = 0; Paint(); }
        void Choose() { Host.Orb.Kick(); if (items[index].Game == null) Sound.Ok(); items[index].Run(); }
        public override void Do(Act a)
        {
            if (a == Act.Up || a == Act.Down) { index = (index + (a == Act.Up ? items.Count - 1 : 1)) % items.Count; Sound.Move(); Paint(); }
            else if (a == Act.Accept) Choose();
            else if (a == Act.Options || a == Act.Fav) GameKeys(a, items[index].Game);
        }
    }

    class ListPage : Page
    {
        public const string All = "All games", Recent = "Recent", Favs = "Favourites";
        readonly GameList list = new GameList(12); readonly CaseView box = new CaseView(); readonly Wordmark title = new Wordmark(); readonly TextBlock count = Ui.T("", 24, Ui.Dim); public int From;      // the page to go back to
        readonly Grid left, right, strip = new Grid { ClipToBounds = true, Height = 38, VerticalAlignment = VerticalAlignment.Top }; readonly Border bar; readonly StackPanel tabs = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left }; readonly TranslateTransform slide = new TranslateTransform(); List<string> filters = new List<string> { All }; int filter;
        public static readonly string[] Sorts = { "Name", "Recently played", "Most played" };

        public ListPage(MainWindow h) : base(h)
        {
            Children.Add(Ui.Place(title, 236, 56, 420)); var hold = new Canvas(); hold.Children.Add(tabs); tabs.RenderTransform = slide; strip.Children.Add(hold); strip.Margin = new Thickness(5, 0, 5, 0); bar = new Border { Child = strip, Background = Ui.Glass, CornerRadius = new CornerRadius(24), Height = 48, Padding = new Thickness(0, 5, 0, 0) }; Children.Add(Ui.Place(bar, 232, 130, 90)); strip.SizeChanged += (s, e) => Centre();
            Look.Changed += l => { Ui.Corners(left, 30); Ui.Corners(right, 30); list.Corners(); bar.CornerRadius = new CornerRadius(4 + 20 * l.Round); };
            list.Margin = new Thickness(30, 28, 24, 26); left = Ui.Panel(list); Children.Add(Ui.Place(left, 90, 212, 640)); left.Height = 12 * 56 + 54;
            box.VerticalAlignment = VerticalAlignment.Center; box.Margin = new Thickness(28, 20, 28, 20); right = Ui.Panel(box); right.Width = 520; right.Height = left.Height; Children.Add(Ui.Place(right, 0, 212, 90, 0, HorizontalAlignment.Right));
            Children.Add(Ui.Place(count, 108, 962, 0, 0, HorizontalAlignment.Left));
            list.Changed = () => { box.Show(list.Current); count.Text = list.Items.Count == 0 ? "" : list.Index + 1 + " of " + list.Items.Count; Host.Hear(); };
            list.Chosen = Host.Play; list.Options = Host.GameMenu; list.Note = g => filters[filter] == Recent ? Ui.Ago(g.LastPlayed) : Own(filters[filter]) ? (g.Minutes > 0 ? Ui.Hours(g) : "") : g.Platform;
        }
        public override string[] Hints { get { var h = new List<string> { "Accept|Play", "Fav|Favourite", "Options|Options", "Left+Right|Page", "PrevFilter+NextFilter|Category", "Back|Back" }; if (Host.PadMode) h.Insert(5, "Spin|Spin case"); return h.ToArray(); } }
        public void Spin(Func<Vector> stick) { box.Spin(stick); }
        public override void Arrive() { box.Wake(); Ui.SlideIn(title, -80, 320, 120); Ui.SlideIn(bar, -80, 320, 170); Ui.Unfold(left, 300, 100); Ui.Unfold(right, 300, 190); list.Cascade(70, 230); Ui.From(count, OpacityProperty, 0, 1, 240, 300); }
        void Turn(bool next) { filter = (filter + (next ? 1 : filters.Count - 1)) % filters.Count; Sound.Move(); Apply(null); list.Cascade(next ? 110 : -110); Ui.SlideIn(title, next ? 60 : -60, 240); Ui.SlideIn(box, next ? 60 : -60, 260); }
        public void Open(string f) { filter = Math.Max(0, filters.IndexOf(f)); Apply(null); }
        public override void Reload()
        {
            string was = filters[filter]; filters = new List<string> { All, Recent, Favs }; filters.AddRange(Shelves.All.Select(s => s.Name)); filters.AddRange(Host.Platforms());
            filter = Math.Max(0, filters.IndexOf(was)); Apply(list.Current);
        }
        void Apply(Game keep)
        {
            string f = filters[filter], s = Store.Settings.Sort; var shelf = Shelves.Of(f); IEnumerable<Game> l = Host.Visible;
            if (f == Recent) l = l.Where(g => g.LastPlayed > 0).OrderByDescending(g => g.LastPlayed).Take(40);
            else { l = l.Where(g => f == All || (f == Favs ? g.State.Fav : shelf != null ? shelf.Games.Contains(g.Id) : g.Platform == f)); if (s == Sorts[1]) l = l.OrderByDescending(g => g.LastPlayed); else if (s == Sorts[2]) l = l.OrderByDescending(g => g.Minutes); }
            if (Showing) { Host.Wear(Worn); Host.HoldSign(); } title.Set(f, Worn);
            if (!tabs.Children.Cast<Border>().Select(b => ((TextBlock)b.Child).Text).SequenceEqual(filters)) { tabs.Children.Clear(); for (int i = 0; i < filters.Count; i++) tabs.Children.Add(Tab(i)); }
            for (int i = 0; i < filters.Count; i++)
            {
                bool on = i == filter; var b = (Border)tabs.Children[i]; var t = (TextBlock)b.Child; b.CornerRadius = new CornerRadius(3 + 16 * Worn.Round); b.Background = on ? Ui.Lit : Brushes.Transparent; t.Foreground = on ? Ui.Ink : Ui.Dim; t.FontWeight = on ? FontWeights.Bold : FontWeights.Normal;
            }
            Centre(); list.SetItems(l.ToList(), keep, f == Favs ? "No favourites yet. Pick a game and press " + (Host.PadMode ? "X" : "F") + "." : f == Recent ? "Nothing played yet." : shelf != null ? "Empty. Open a game's options and choose Collections to add it." : "No games found. Use Add games in Settings.");
        }
        Border Tab(int at)
        {
            var b = new Border { Child = Ui.T(filters[at], 21), Height = 38, Padding = new Thickness(18, 6, 18, 0), Margin = new Thickness(0, 0, 4, 0), Cursor = Cursors.Hand };
            b.MouseLeftButtonUp += (o, e) => { int d = at < filter ? -110 : 110; filter = at; Sound.Move(); Apply(null); list.Cascade(d); }; return b;
        }
        public string Sign { get { return filters[filter] == Recent ? Emblem.Recent : filters[filter] == Favs ? Emblem.Favs : Emblem.Games; } }
        public bool Showing; static bool Own(string f) { return f != All && f != Recent && f != Favs && Shelves.Of(f) == null; } public Game Picked { get { return list.Current; } }   // Own: a platform, with a look of its own
        public Look Worn { get { return Own(filters[filter]) ? Look.For(filters[filter]) : Look.Xbox; } }
        // One line of categories, moved so that the open one is in the middle.
        void Centre()
        {
            double x = 0, at = 0, all; for (int i = 0; i < tabs.Children.Count; i++) { var c = tabs.Children[i]; c.Measure(new Size(double.PositiveInfinity, 60)); if (i == filter) at = x + c.DesiredSize.Width / 2; x += c.DesiredSize.Width; } all = strip.ActualWidth; if (all < 1) return;
            Ui.To(slide, TranslateTransform.XProperty, -Math.Max(0, Math.Min(x - all, at - all / 2)), 240);
        }
        public void Reveal(Game g) { filter = Math.Max(0, filters.IndexOf(g.Platform)); Apply(g); }
        public void NextSort() { Store.Settings.Sort = Sorts[(Array.IndexOf(Sorts, Store.Settings.Sort) + 1) % Sorts.Length]; Store.SaveSettings(); Apply(null); }
        public override void Do(Act a)
        {
            if (a == Act.Up || a == Act.Down) { if (list.Move(a == Act.Up ? -1 : 1)) Sound.Move(); }
            else if (a == Act.Left || a == Act.Right) { if (list.Move((a == Act.Left ? -1 : 1) * (list.PageSize - 2))) Sound.Move(); }
            else if (a == Act.PrevFilter || a == Act.NextFilter || a == Act.PrevTab || a == Act.NextTab) Turn(a == Act.NextFilter || a == Act.NextTab);
            else if (a == Act.Back) { Sound.Back(); Host.Go(From); }
            else GameKeys(a, list.Current);
        }
    }

    class SearchPage : Page
    {
        const string Keys = "abcdefghijklmnopqrstuvwxyz0123456789";
        readonly GameList list = new GameList(12) { Active = false }; readonly List<Border> keys = new List<Border>(); readonly TextBlock query = Ui.T("", 38, null, true), count = Ui.T("", 24, Ui.Dim);
        readonly Grid left, right; readonly TextBlock head = Ui.Head("Search game library", 50); string text = ""; int key; bool inList; public bool InList { get { return inList; } }
        public void Letters() { inList = false; Paint(); }

        public SearchPage(MainWindow h) : base(h)
        {
            Children.Add(Ui.Place(head, 236, 84, 420));
            var pad = new Canvas { Width = 480, Margin = new Thickness(36, 34, 36, 0) }; var line = new Border { Width = 480, Height = 66, CornerRadius = new CornerRadius(33), BorderBrush = Ui.Edge, BorderThickness = new Thickness(2), Background = Ui.B(160, 0, 8, 0), Padding = new Thickness(28, 9, 20, 0), Child = query }; pad.Children.Add(line);
            for (int i = 0; i < 38; i++)
            {
                int at = i; bool wide = i >= 36; var t = Ui.T(i < 36 ? Keys[i].ToString().ToUpperInvariant() : i == 36 ? "Space" : "Delete", 27, null, true); t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center;
                var b = new Border { Width = wide ? 234 : 70, Height = 70, CornerRadius = new CornerRadius(35), BorderThickness = new Thickness(2), BorderBrush = Ui.B(255, 58, 104, 12), Child = t, Cursor = Cursors.Hand }; b.MouseLeftButtonUp += (s, e) => { key = at; inList = false; Press(); };
                keys.Add(b); pad.Children.Add(Ui.At(b, wide ? (i - 36) * 246 : i % 6 * 82, 100 + (wide ? 492 : i / 6 * 82)));
            }
            left = Ui.Panel(pad); left.Width = 552; left.Height = 726; Children.Add(Ui.Place(left, 90, 212, 0, 0, HorizontalAlignment.Left));
            list.Margin = new Thickness(30, 28, 24, 26); right = Ui.Panel(list); right.Height = 726; Children.Add(Ui.Place(right, 676, 212, 90)); Children.Add(Ui.Place(count, 700, 962, 0, 0, HorizontalAlignment.Left));
            list.Chosen = g => { inList = true; Paint(); Host.Play(g); }; list.Options = Host.GameMenu;
        }
        public override string[] Hints { get { return inList ? new[] { "Accept|Play", "Fav|Favourite", "Options|Options", "Back|Keyboard" } : new[] { "Accept|Type", "Fav|Delete", "Back|Back" }; } }
        public override void Reload() { Find(list.Current); }
        public override void Entered() { Paint(); }
        public override void Arrive() { Ui.SlideIn(head, -80, 320, 120); Ui.Unfold(left, 300, 100); Ui.Unfold(right, 300, 190); }
        void Find(Game keep)
        {
            string q = Library.Norm(text);
            var hits = q == "" ? new List<Game>() : Host.Visible.Select(g => new { g, at = Library.Norm(g.Title).IndexOf(q, StringComparison.Ordinal) }).Where(x => x.at >= 0).OrderBy(x => x.at == 0 ? 0 : 1).Select(x => x.g).ToList();
            query.Text = text == "" ? "_" : text.ToUpperInvariant(); count.Text = hits.Count == 0 ? "" : hits.Count == 1 ? "1 game" : hits.Count + " games"; if (hits.Count == 0) inList = false;
            list.SetItems(hits, keep, q == "" ? "Pick letters, or just type." : "No games match."); Paint();
        }
        void Paint()
        {
            for (int i = 0; i < keys.Count; i++) { bool on = !inList && i == key; keys[i].Background = on ? Ui.Lit : Ui.Glass; ((TextBlock)keys[i].Child).Foreground = on ? Ui.Ink : Ui.Body; }
            list.Active = inList; list.Update(); Host.ShowHints();
        }
        void Press()
        {
            Sound.Move();
            if (key == 37) Delete(); else { if (key == 36) { if (text != "" && !text.EndsWith(" ")) text += " "; } else if (text.Length < 18) text += Keys[key]; Find(null); }
        }
        void Delete() { if (text.Length > 0) text = text.Substring(0, text.Length - 1); Find(null); }
        public override bool Typed(string s) { foreach (char c in s) { if (c == '\b') { Delete(); continue; } if (!char.IsControl(c) && text.Length < 18) text += char.ToLower(c); } inList = false; Find(null); return true; }
        public override void Do(Act a)
        {
            if (inList)
            {
                if (a == Act.Up || a == Act.Down) { if (list.Move(a == Act.Up ? -1 : 1)) Sound.Move(); }
                else if (a == Act.Left || a == Act.Back) { inList = false; Paint(); Sound.Back(); }
                else GameKeys(a, list.Current);
                return;
            }
            int k = key;
            if (a == Act.Left) { if (k < 36 ? k % 6 > 0 : k > 36) k--; }
            else if (a == Act.Right)
            {
                if (k < 36 ? k % 6 < 5 : k < 37) k++;
                else if (list.Items.Count > 0) { inList = true; Paint(); Sound.Move(); return; }
            }
            else if (a == Act.Up) { if (k >= 36) k = k == 36 ? 31 : 34; else if (k >= 6) k -= 6; }
            else if (a == Act.Down) { if (k < 30) k += 6; else if (k < 36) k = k < 33 ? 36 : 37; }
            else if (a == Act.Accept) { Press(); return; }
            else if (a == Act.Fav) { Delete(); return; }
            else if (a == Act.Back) { Sound.Back(); Host.Go(0); return; }
            if (k != key) { key = k; Sound.Move(); Paint(); }
        }
    }

    partial class MainWindow : Window
    {
        public static bool MouseReallyMoved;
        public List<Game> All = new List<Game>(), Visible = new List<Game>(); public bool Loaded_, PadMode; public readonly Orb Orb = new Orb();
        readonly Grid root = new Grid(), pages = new Grid();
        readonly StackPanel hints = new StackPanel { Orientation = Orientation.Horizontal };
        readonly Clock clock = new Clock(); readonly TranslateTransform corner = new TranslateTransform(); readonly TextBlock battery = new TextBlock { FontFamily = Ui.Icons, FontSize = 25, Foreground = Ui.Body, Margin = new Thickness(0, 0, 24, 0), VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock running = Ui.T("", 22, Ui.Bright, true), toastText = Ui.T("", 24), startText = Ui.Head("", 44), startNote = Ui.T("", 24, Ui.Body), splash = Ui.Head("Lounge", 64);
        readonly Grid toast, starting = new Grid { Background = Brushes.Transparent, Visibility = Visibility.Collapsed };
        readonly Border black = new Border { Background = Brushes.Black, Opacity = 0, IsHitTestVisible = false }; readonly Dialog menu = new Dialog(); readonly DiscordPanel panel = new DiscordPanel(); readonly Runner runner = new Runner(); readonly PadReader pads = new PadReader();
        readonly DispatcherTimer toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) }, idle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
        Page[] page; int tab; bool scanning; volatile bool front; readonly bool test; Point lastMouse = new Point(-1, -1); IntPtr handle;

        public static string Fell; public static bool Big;                                  // tests only: as large as the real screen, to measure speed
        public static bool OnScreen;                             // tests only: use the real screen and focus
        public MainWindow(bool test)
        {
            this.test = test; SaveShelf.Locked = test; Title = "Lounge"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; Background = Brushes.Black;
            WindowStartupLocation = WindowStartupLocation.Manual; UseLayoutRounding = true; TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            if (test) { if (OnScreen) { Left = Top = 0; Width = SystemParameters.PrimaryScreenWidth; Height = SystemParameters.PrimaryScreenHeight; } else { Left = -9000; Top = 0; Width = Big ? SystemParameters.PrimaryScreenWidth : 1920; Height = Big ? SystemParameters.PrimaryScreenHeight : 1080; ShowActivated = false; if (Scanlines.As != null) SourceInitialized += (s, e) => { var m = PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice; Width = Scanlines.As[0] * m.M11; Height = Scanlines.As[1] * m.M22; }; } ShowInTaskbar = false; runner.DryRun = true; Sound.Mute = true; Ui.NoAnim = true; }
            else { Left = 0; Top = 0; Width = SystemParameters.PrimaryScreenWidth; Height = SystemParameters.PrimaryScreenHeight; }
            root.Children.Add(new Backdrop { IsHitTestVisible = false }); root.Children.Add(scenery);
            var orbs = new Canvas { IsHitTestVisible = false }; orbs.Children.Add(Orb); orbs.Children.Add(badge); root.Children.Add(intro.Veil); root.Children.Add(orbs); root.Children.Add(burst); root.Children.Add(intro.Sparks);
            page = new Page[] { new HubPage(this), new ListPage(this), new SearchPage(this), new SystemsPage(this), new PicturesPage(this), new HistoryPage(this), new AchievementsPage(this), new SavesPage(this) };
            foreach (var p in page) { p.Visibility = Visibility.Hidden; pages.Children.Add(p); }
            root.Children.Add(pages);

            var right = new StackPanel { Orientation = Orientation.Horizontal, Height = 144, RenderTransform = corner };
            running.Margin = new Thickness(0, 0, 32, 0); running.MaxWidth = 560; running.VerticalAlignment = VerticalAlignment.Center; running.Cursor = Cursors.Hand; running.MouseLeftButtonUp += (s, e) => SystemMenu();
            right.Children.Add(running); right.Children.Add(bell = new NoticeBell(() => { if (!Blocked) OpenCenter(); })); right.Children.Add(battery); right.Children.Add(clock); root.Children.Add(Ui.Place(right, 0, 0, 90, 0, HorizontalAlignment.Right));
            root.Children.Add(Ui.Place(hints, 0, 0, 90, Ui.HintsUp, HorizontalAlignment.Right, VerticalAlignment.Bottom));

            toastText.Margin = new Thickness(38, 16, 38, 18); toast = Ui.Panel(toastText, 32); toast.Opacity = 0; toast.IsHitTestVisible = false; root.Children.Add(game); Panel.SetZIndex(toast, 5); root.Children.Add(Ui.Place(toast, 0, 0, 0, 150, HorizontalAlignment.Center, VerticalAlignment.Bottom));
            var st = new StackPanel(); startText.MaxWidth = 900; startText.TextWrapping = TextWrapping.Wrap; startText.TextAlignment = TextAlignment.Center; startText.HorizontalAlignment = startNote.HorizontalAlignment = HorizontalAlignment.Center; startNote.Margin = new Thickness(0, 16, 0, 0); st.Children.Add(startText); st.Children.Add(startNote); starting.Children.Add(Ui.Place(st, 0, 0, 0, 90, HorizontalAlignment.Center, VerticalAlignment.Bottom));
            starting.MouseLeftButtonUp += (s, e) => EndStarting(); root.Children.Add(starting); root.Children.Add(menu); root.Children.Add(center); center.Hinted = () => { Panel.SetZIndex(hints, center.Open ? 3 : 0); ShowHints(); }; center.PadMode = () => PadMode; center.Follow = Follow; root.Children.Add(naming); root.Children.Add(panel); naming.Scale = () => Scale; naming.PadMode = () => PadMode; naming.Front = () => Native.GetForegroundWindow() == handle; naming.Closed = () => { if (IsActive) Keyboard.Focus(this); };
            panel.Scale = () => Scale; panel.Cover = on => { hints.Opacity = on ? 0 : 1; hints.BeginAnimation(OpacityProperty, null); }; panel.Glyph = Glyph; panel.PadMode = () => PadMode; panel.Say = Toast; panel.ToFront = () => Native.Focus(handle); panel.Quiet = test && !OnScreen; Closing += (s, e) => { panel.Close(); Notices.Flush(); };
            root.Children.Add(Ui.Place(splash, 0, 0, 0, 90, HorizontalAlignment.Center, VerticalAlignment.Bottom));
            root.Children.Add(saver); saver.Games = () => Visible; saver.Changed = on => { Orb.Run(!on && front && Look.Now == Look.Xbox); scenery.Run(!on && front); clock.Run(!on && front); stirred = DateTime.UtcNow; };
            root.Children.Add(black); root.Children.Add(Pulse.Dot); Content = root;

            if (Fell != null) Loaded += (x, y) => { var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) }; t.Tick += (s, e) => { t.Stop(); Toast(Fell + " stopped because of a fault in its core. Lounge was started again"); }; t.Start(); };
            SizeChanged += (s, e) => Fit(); Loaded += (s, e) => { Fit(); Orb.MoveTo(Mid, 440, test ? 460 : 8, 1); if (!test && Store.Settings.Intro && Fell == null) { intro.Play(Orb, splash, Mid); Ui.From((UIElement)clock.Parent, OpacityProperty, 0, 1, 900, 1700); Fade(1, 0, 300); } else if (!test) { Orb.MoveTo(Mid, 440, 460, 1000); Orb.Kick(true); Ui.From(splash, OpacityProperty, 0, 1, 600, 450); Fade(1, 0, 500); } Rescan(false); };
            SourceInitialized += (s, e) => { handle = new WindowInteropHelper(this).Handle; Native.Still(handle); Scanlines.Window = handle; if (!test || OnScreen || Big) pacer = new Display.Pacer(handle); };
            Activated += async (s, e) => { front = true; Hear(); if (InGame) Player.Now.Calm(); else { Orb.Run(Look.Now == Look.Xbox); scenery.Run(true); clock.Run(true); Pace(true); } if (panel.Open) { await Task.Delay(250); if (front) panel.Raise(); } }; Deactivated += (s, e) => { front = false; Hear(); Orb.Run(false); scenery.Run(false); clock.Run(false); Pace(false); };   // no drawing behind a game
            menu.Chose = () => Orb.Kick();
            PreviewKeyDown += OnKey; PreviewTextInput += (s, e) => { if (!Blocked && page[tab].Typed(e.Text)) e.Handled = true; };
            MouseWheel += (s, e) => { if (InGame || Stir()) return; SetMode(false); Handle(e.Delta > 0 ? Act.Up : Act.Down); };
            toastTimer.Tick += (s, e) => { toastTimer.Stop(); Ui.To(toast, OpacityProperty, 0); };
            idle.Tick += (s, e) => { idle.Stop(); Cursor = Cursors.None; };
            var tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; tick.Tick += (s, e) => Status(); tick.Start(); Status();

            runner.Started = () => { var g = runner.Current; playingSince = DateTimeOffset.UtcNow.ToUnixTimeSeconds(); Post(() => { if (Player.Now != null) GameIn(Player.Now); else if (!stage.Holding) EndStarting(); Status(); ((HubPage)page[0]).Playing(); Claim(true); if (g != null && runner.Current == g) { Discord.Show(g, playingSince); RetroStart(g); Images.Forget(); Look.Trim(); Press.Made(); } }); };
            runner.NotDetected = () => Post(() => { stage.End(); EndStarting(); Status(); });
            runner.Ended = g => Post(() => { bool covered = InGame || stage.Around; parting = false; ShowGame(false); stage.End(); GiveBack(); Claim(false); KeepSaves(g, playingSince); LastNews(g); reminded = 0; stirred = DateTime.UtcNow; over.Dismiss(); Discord.Clear(); Status(); Changed(); Orb.Kick(); if (covered) { page[tab].Arrive(); Fade(1, 0, 600); } if (Player.Left == g && after == null) Toast("Your place is saved"); Player.Left = null; if (!test) Native.Focus(handle); var next = afresh; afresh = null; if (next == g) Play(g); else if (after != null) { next = after; after = null; Play(next); } });
            over = new Overlay(runner) { Left = Left, Top = Top, Width = Width, Height = Height, Quiet = test && !OnScreen, Scale = () => Scale, Glyph = Glyph, PadMode = () => PadMode, Battery = () => battery.Text, Mode = SetMode, Lounge = () => { if (InGame) { Pause.Freeze(runner.Current); ShowGame(false); } Native.Focus(handle); }, Gone = () => Wear(Own) }; over.Follow = Follow; over.Part = Part; Mixer.Pretend = test; if (test) Shots.Root = Path.Combine(Store.DataDir, "pictures"); Pause.Pretend = test && !OnScreen; Closed += (s, e) => { runner.Finish(); Pause.Wake(); stage.Release(); stage.Close(); };
            stage.Post = Post; stage.Busy = () => over.Open || panel.Open; stage.Trace = s => Store.Log("Stage: " + s); stage.Dpi = () => PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11; stage.Hint = () => { var t = Ui.T("Overlay", 22, Brushes.White); t.Margin = new Thickness(6, 0, 0, 0); t.VerticalAlignment = VerticalAlignment.Center; return new UIElement[] { KeyCap(PadMode ? "Home" : "Ctrl + Shift + L"), t }; };
            over.Listen = f => pads.Catch = f == null ? null : (Action<string>)(got => Post(() => f(got))); over.Again = Again; over.Flip = g => { if (Player.Now == null) return stage.Turn(g); Stage.Frame(g.Platform, !Stage.Framed(g.Platform)); Arrange(Player.Now); return false; }; over.Crop = () => Player.Now != null ? GamePicture() : stage.Picture; SetUpPlayer(); Core.Silent = test; stage.Ready = GameReady; SourceInitialized += (s, e) => { stage.Lounge = handle; Stage.ScreenW = Native.ScreenWidth; Stage.ScreenH = Native.ScreenHeight; };
            // The game sleeps only while Lounge, the overlay or their Discord panel is in front. Switching to it, or to anything else, wakes it.
            var doze = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) }; doze.Tick += (s, e) => { if (Player.Now != null) { if (InGame && front && !over.Open && !parting && Pause.On) { Pause.Wake(); Status(); } return; } if (!Pause.On || over.Open || panel.Open && !panel.Held || Pause.Pretend) return; var now = Native.GetForegroundWindow(); if (now != IntPtr.Zero && !panel.Live && Native.PidOf(now) != Process.GetCurrentProcess().Id) { Pause.Wake(); Status(); } }; doze.Start();
            StartNews(); SourceInitialized += (s, e) => HwndSource.FromHwnd(handle).AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool done) => { if (msg == 0x312 && w.ToInt32() == OverKey) { done = true; if (parting) return IntPtr.Zero; SetMode(false); if (over.Open) over.Resume(); else if (front && !InGame) runner.Resume(); else OpenOver(); } if (msg == 0x312 && w.ToInt32() == SnapKey) { done = true; SnapGame(); } return IntPtr.Zero; });
            if (!test)
            {
                pads.IsForeground = () => front && !(Player.Now != null && Player.Now.Shown) || panel.Live || over.Live; pads.Pointing = () => panel.Pointing || over.Pointing;
                pads.OnAct = a => Post(() => { if (parting) return; if (a == Act.Home) { HomeButton(); return; } if (a == Act.Summon) { if (OpenOver()) return; panel.Close(); Native.Focus(handle); SystemMenu(); return; } Native.SetThreadExecutionState(3); if (Stir()) return; FromPad(a); });
                pads.OnStick = () => Post(() => { Native.SetThreadExecutionState(3); if (Stir()) return; SetMode(true); Stick(); });
                pads.Start(); GiveBack(); AntiCheat.Update(); if (Store.Settings.AutoGames) UpdateGames(false); LookForUpdate();
            }
        }

        // The overlay over a running game: held View + Menu, or Ctrl + Shift + L, which is only claimed while a game runs.
        readonly Overlay over; const int OverKey = 0x4C45, SnapKey = 0x4C46;
        // Ctrl + Shift + P: a picture of the game as it is, without opening anything.
        void SnapGame() { var g = runner.Current; if (g == null || !runner.Seen) return; if (over.Open) { over.Do(Act.Shot); return; } if (GameInFront()) over.Snap(g, s => Notices.Post(new Notice { Kind = Alert.Lounge, Icon = "\uE722", Title = s, Text = g.Title, To = "pictures" }, true)); }
        void Claim(bool on)
        {
            Steam.Quiet(on && runner.Current != null && runner.Current.SteamId == null); if (test && !OnScreen) return; Native.UnregisterHotKey(handle, OverKey); Native.UnregisterHotKey(handle, SnapKey);
            if (on && !Native.RegisterHotKey(handle, OverKey, 0x4000 | 2 | 4, 0x4C)) Store.Log("Overlay: another program already uses Ctrl + Shift + L");
            if (on && !Native.RegisterHotKey(handle, SnapKey, 0x4000 | 2 | 4, 0x50)) Store.Log("Picture: another program already uses Ctrl + Shift + P");
        }
        // The Home button opens and closes the overlay. Steam wants that button too and jumps in front, so for a moment it is put away again. In Steam's own games the button stays Steam's.
        void HomeButton()
        {
            var g = runner.Current; if (!Store.Settings.Home || g == null || !runner.Seen || g.SteamId != null) return; Native.SetThreadExecutionState(3); if (InGame && (front || over.Open) && (!test || OnScreen)) { Native.Float(handle); if (over.Open) over.Regain(); Steam.Guard(() => { if (over.Open) over.Regain(); else runner.Resume(); }, other => { if (other != IntPtr.Zero) Native.Under(handle, other); if (Native.IsFloating(handle)) Native.Sink(handle); }); } else Steam.Guard(() => { if (over.Open) over.Regain(); else runner.Resume(); });
            SetMode(true); if (over.Open) over.Resume(); else if (front && !InGame) runner.Resume(); else OpenOver();
        }
        Display.Pacer pacer; void Pace(bool on) { if (pacer != null) pacer.Run(on); }
        readonly Stage stage = new Stage();
        async void GiveBack() { for (int i = 0; i < 40 && !Stage.GiveBack(); i++) await Task.Delay(500); }
        // The game is there behind Lounge: darken, and step aside.
        async void GameReady()
        {
            if (starting.Visibility != Visibility.Visible) { stage.LetGo(front); return; } Fade(0, 1, 220); await Task.Delay(260); bool here = starting.Visibility == Visibility.Visible; stage.LetGo(here); EndStarting(); await Task.Delay(300); Fade(1, 0, 1);
        }
        static UIElement KeyCap(string s) { var t = Ui.T(s, 17, Brushes.White, true); t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; return new Border { Child = t, Height = 34, MinWidth = 34, Padding = new Thickness(11, 0, 11, 0), CornerRadius = new CornerRadius(17), Background = new SolidColorBrush(Color.FromArgb(170, 0, 0, 0)), BorderThickness = new Thickness(1.5), BorderBrush = new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)), VerticalAlignment = VerticalAlignment.Center }; }
        // Out of a game in Lounge: it stays as it is and sinks into the dark, then it is closed, and the dashboard comes up from there.
        bool parting;
        async void Part()
        {
            var p = Player.Now; if (p == null || parting) return; if (!InGame || Ui.NoAnim) { runner.Quit(false); return; } parting = true; if (!test) Native.Focus(handle);
            display.Sink(); Fade(0, 1, Display.Fall); await Task.Delay(Display.Fall + 30); if (Player.Now == p) runner.Quit(false); else parting = false;
        }
        bool OpenOver()
        {
            var g = runner.Current; if (over.Open) return true; if (g == null || !runner.Seen || parting) return false;
            EndStarting(); panel.Close(); center.Close(false); Wear(Look.For(g.Platform)); over.Show(g, playingSince); return true;
        }
        Look Own { get { return tab == 1 ? ((ListPage)page[1]).Worn : tab == 7 ? Look.Browser : Look.Xbox; } }     // what the open page wears

        // Dresses the whole screen for a platform.
        readonly Scenery scenery = new Scenery(); readonly Badge badge = new Badge();
        public void Wear(Look l)
        {
            if (l == Look.Now) return; Look.Wear(l); clock.Refresh(); scenery.Show(l); badge.Show(l); bool own = l == Look.Xbox; Ui.To(Orb, OpacityProperty, own ? 1 : 0, 220); if (front) Orb.Run(own); if (Loaded_) ShowHints();
        }
        void MoveOrb(double x, double y, double size, int ms) { Orb.MoveTo(x, y, size, ms); badge.MoveTo(x, y, Math.Min(size * 1.55, 420), ms); }
        // The orb holds the sign of the lit choice, or of the open page. Starting a game empties it.
        public void HoldSign()
        {
            if (page == null || !Loaded_) return; var hub = (HubPage)page[0];
            if (starting.Visibility == Visibility.Visible) Orb.Hold(null); else if (tab == 0) Orb.Hold(hub.Lit, hub.LitCover); else Orb.Hold(tab == 1 ? ((ListPage)page[1]).Sign : tab == 2 ? Emblem.Search : tab == 4 ? Emblem.Pictures : tab == 5 ? Emblem.History : tab == 6 ? Emblem.Trophy : Emblem.Systems);
        }
        // Night sounds play while Lounge is what you are looking at: not over a game, another program or a Discord call.
        // A game's own music takes the place of the night while that game is picked.
        public void Hear()
        {
            if (page == null) return; bool here = front && !InGame && !leaving && starting.Visibility != Visibility.Visible; var g = tab == 1 ? ((ListPage)page[1]).Picked : tab == 0 ? ((HubPage)page[0]).LitGame : null;
            Tunes.Want(here && Loaded_ && Store.Settings.Music ? Tunes.Of(g) : null); Night.Play(here && !Tunes.On && !intro.Playing);
        }
        readonly Intro intro = new Intro(); readonly Burst burst = new Burst(); readonly Saver saver = new Saver(); DateTime stirred = DateTime.UtcNow;
        // Someone is there. True when that only woke the screen.
        bool Stir() { stirred = DateTime.UtcNow; if (!saver.On) return false; saver.Stop(); return true; }
        bool leaving; long playingSince;
        Vector? testStick;
        void Stick() { if (!Blocked && tab == 1) ((ListPage)page[1]).Spin(() => Blocked || tab != 1 ? new Vector() : testStick ?? new Vector(pads.StickX, pads.StickY)); }
        public void ToFront() { Native.Focus(handle); }
        public void Post(Action a) { Dispatcher.BeginInvoke(DispatcherPriority.Input, a); }
        double Mid { get { return ActualHeight > 0 ? ActualWidth / Scale / 2 : 960; } }
        double Scale { get { return Math.Min(ActualHeight / 1080, ActualWidth / 1720); } }
        // Everything is laid out for a 1080-high screen and scaled to the real one.
        void Fit() { double s = Scale; if (s > 0) root.LayoutTransform = new ScaleTransform(s, s); }
        bool Blocked { get { return InGame || panel.Open || naming.Open || menu.Open || center.Open || starting.Visibility == Visibility.Visible || !Loaded_; } }
        void PlaceOrb(int ms = 620) { clock.Size(tab == 0 ? 1.3 : 1, ms); Ui.To(corner, TranslateTransform.YProperty, tab == 0 ? 22 : 0, ms); if (tab == 0) MoveOrb(480, 540, 470, ms); else MoveOrb(156, 118, 80, ms); }
        void EndStarting() { if (starting.Visibility != Visibility.Visible) return; if (stage.Holding) stage.LetGo(false); starting.Visibility = Visibility.Collapsed; pages.Visibility = hints.Visibility = Visibility.Visible; Wear(Own); PlaceOrb(); HoldSign(); Hear(); page[tab].Arrive(); }

        public bool GameOn { get { return runner.Current != null || Player.Now != null; } }
        public void OpenSaves(string console, Game g = null) { var p = (SavesPage)page[7]; p.Want = g == null ? console : g.Platform; p.Only = g; if (tab != 7) p.From = tab; Go(7); }
        public Game Playing { get { return runner != null && runner.Seen ? runner.Current : null; } }      // the game that runs, also while Lounge is in front
        void Status()
        {
            if (InGame && front) Native.SetThreadExecutionState(3); clock.Refresh(); if (page != null && !InGame) ((HubPage)page[0]).Times(); if (!test && front && !Blocked && !saver.On && Store.Settings.Saver > 0 && DateTime.UtcNow - stirred > TimeSpan.FromMinutes(Store.Settings.Saver)) saver.Start();
            battery.Text = !pads.Connected ? "" : pads.BatteryLevel < 0 ? "\uE7FC" : new[] { "\uE850", "\uE853", "\uE856", "\uE83F" }[Math.Min(3, pads.BatteryLevel)];
            if (!test) PadNews(pads.Connected, pads.BatteryLevel); running.Text = runner.Current != null && runner.Seen ? (Pause.On ? "Paused: " : "Running: ") + runner.Current.Title : "";
        }

        public void Rescan(bool say, Action after = null)
        {
            if (scanning) { if (after != null) again = after; return; } scanning = true; var shown = Stopwatch.StartNew();
            Task.Run(() => { var l = Library.Scan(); if (!say && !test) while (shown.ElapsedMilliseconds < 1300 && !skipped || intro.Playing) Thread.Sleep(30); return l; }).ContinueWith(t => Post(() =>
            {
                scanning = false; splash.Visibility = intro.Veil.Visibility = Visibility.Collapsed; bool first = !Loaded_; Loaded_ = true; Player.Look12(); if (first) Hear();
                if (t.IsFaulted) { Store.Log("Scan: " + t.Exception); Changed(); Go(tab); Toast("The scan failed. See data\\log.txt."); return; }
                int before = All.Count; All = t.Result; Store.SaveStates(); Images.Forget(); CaseView.Edition++; Changed(); if (first) { Go(0); WarmMedals(); WatchUnsent(); }
                if (again != null) { var next = again; again = null; Rescan(false, next); return; }
                var g = reveal == null ? null : All.FirstOrDefault(x => x.Id == reveal); reveal = null; if (g != null) { ((ListPage)page[1]).Reveal(g); ((ListPage)page[1]).From = tab == 3 ? 3 : 0; Go(1); } if (after != null) after();
                if (say) Toast(All.Count == before ? "Library is up to date" : All.Count + " games, was " + before);
            }));
        }
        volatile bool skipped; Action again;                                         // asked for while a scan was running
        public void Changed() { Visible = All.Where(g => !g.State.Hidden || Store.Settings.ShowHidden).ToList(); foreach (var p in page) p.Reload(); }
        bool tracing; double lastFrame; readonly List<double> gaps = new List<double>(), stalls = new List<double>(); TimeSpan spent; readonly Stopwatch measured = new Stopwatch();   // for the fps test step
        // The whole screen to or from black.
        void Fade(double from, double to, int ms) { black.Visibility = Visibility.Visible; Ui.From(black, OpacityProperty, from, to, ms); }
        void Leave() { if (test || Ui.NoAnim) { Close(); return; } leaving = true; Hear(); Sound.Back(); Orb.MoveTo(Mid, 540, 4, 420); Fade(0, 1, 380); var d = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(430) }; d.Tick += (s, e) => { d.Stop(); Close(); }; d.Start(); }
        public void OpenList(string filter, int from = 0) { var l = (ListPage)page[1]; l.From = from; l.Showing = true; l.Open(filter); Go(1); }
        public void Go(int n)
        {
            bool moved = page[n].Visibility != Visibility.Visible || n != tab; tab = n; menu.CloseAll(); var list = (ListPage)page[1]; list.Showing = n == 1; Wear(Own); Bare(n == 7); PlaceOrb(); HoldSign();
            for (int i = 0; i < page.Length; i++) if (i == n) { page[i].BeginAnimation(OpacityProperty, null); page[i].Visibility = Visibility.Visible; } else page[i].Visibility = Visibility.Hidden;      // at once: fading a whole page out makes the screen wait, and the next one is coming in anyway
            page[n].Entered(); if (moved) page[n].Arrive(); Hear(); ShowHints(); if (moved) Ui.From(hints, OpacityProperty, 0, 1, 300, 260);
        }
        public void Bare(bool on) { ((UIElement)clock.Parent).Visibility = on ? Visibility.Hidden : Visibility.Visible; }      // a picture fills the screen
        public void ShowHints()
        {
            hints.Children.Clear(); if (!Loaded_) return;
            foreach (var h in center.Open ? center.Hints : page[tab].Hints)
            {
                var p = h.Split('|'); foreach (var a in p[0].Split('+')) { var act = (Act)Enum.Parse(typeof(Act), a); hints.Children.Add(Glyph(PadMode && act == Act.Search ? Act.Options : act)); }
                var t = Ui.T(p[1], 22, Ui.Body); t.Margin = new Thickness(6, 0, 30, 0); t.VerticalAlignment = VerticalAlignment.Center; hints.Children.Add(t);
                if (center.Open || p[0] == "Search" || p[0] == "News") { var act = (Act)Enum.Parse(typeof(Act), p[0]); t.Cursor = Cursors.Hand; t.MouseLeftButtonUp += (s, e) => { e.Handled = true; if (center.Open || !Blocked) Handle(act); }; }
            }
        }
        // Face buttons are drawn as coloured jewels; everything else as a small cap.
        UIElement Glyph(Act a)
        {
            bool search = tab == 2 && !center.Open;
            string s = PadMode
                ? new Dictionary<Act, string> { { Act.Accept, "A" }, { Act.Back, "B" }, { Act.Fav, "X" }, { Act.Options, "Y" }, { Act.Menu, "\uE700" }, { Act.Left, "◄" }, { Act.Right, "►" }, { Act.PrevFilter, "LT" }, { Act.NextFilter, "RT" }, { Act.PrevTab, "LB" }, { Act.NextTab, "RB" }, { Act.Spin, "RS" }, { Act.Discord, "View" }, { Act.News, "LS" } }[a]
                : new Dictionary<Act, string> { { Act.Accept, "Enter" }, { Act.Back, "Esc" }, { Act.Fav, search ? "F2" : "F" }, { Act.Options, search ? "F3" : "O" }, { Act.Menu, "F1" }, { Act.Left, "◄" }, { Act.Right, "►" }, { Act.PrevFilter, "[" }, { Act.NextFilter, "]" }, { Act.Search, "S" }, { Act.Shot, "P" }, { Act.Discord, "F5" }, { Act.News, "N" } }[a];
            if (!PadMode && a == Act.Fav && search && !((SearchPage)page[2]).InList) s = "Backspace";
            bool jewel = PadMode && a >= Act.Accept && a <= Act.Fav; var t = Ui.T(s, jewel ? 19 : 17, jewel ? Brushes.White : Ui.Bright, true); if (s[0] > 0xE000) t.FontFamily = Ui.Icons;
            t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center;
            Brush fill = Ui.Cap;
            if (jewel)
            {
                Color c = a == Act.Accept ? Color.FromRgb(56, 158, 24) : a == Act.Back ? Color.FromRgb(196, 32, 22) : a == Act.Fav ? Color.FromRgb(30, 84, 204) : Color.FromRgb(214, 158, 0);
                fill = new RadialGradientBrush(Color.FromRgb((byte)Math.Min(255, c.R + 70), (byte)Math.Min(255, c.G + 70), (byte)Math.Min(255, c.B + 60)), Color.FromRgb((byte)(c.R * .75), (byte)(c.G * .75), (byte)(c.B * .75))) { GradientOrigin = new Point(.35, .22), RadiusX = .62, RadiusY = .62 };
            }
            return new Border { Child = t, Height = 34, MinWidth = 34, Padding = new Thickness(s.Length == 1 ? 0 : 11, 0, s.Length == 1 ? 0 : 11, 0), CornerRadius = new CornerRadius(17), Background = fill, BorderThickness = new Thickness(jewel ? 0 : 1.5), BorderBrush = Ui.Rim, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
        }
        void SetMode(bool pad) { if (pad) Cursor = Cursors.None; if (PadMode != pad) { PadMode = pad; ShowHints(); if (panel.Open) panel.Hint(); if (over.Open) over.Hint(); } }
        public void Toast(string s) { Toast(s, null); }
        public void Toast(string s, Game about) { if ((!front || InGame) && !test && !over.Open && runner.Current != null && runner.Seen) { Notices.Post(new Notice { Kind = Alert.Lounge, Icon = "\uE73E", Title = s, Game = about, Brief = true }); return; } toastText.Text = s; toast.Margin = new Thickness(0, 0, 0, menu.Open ? 8 : 150); Ui.To(toast, OpacityProperty, 1); toastTimer.Stop(); toastTimer.Start(); }

        public void Play(Game g)
        {
            if (g == null) return; if (g.Target == null && !Player.Can(g) && !NoCore(g)) { ConsoleMenu(Consoles.Of(g.Platform), "Lounge does not know which program plays " + g.Platform + " games on this PC yet."); return; }
            bool other = runner.Current != null && runner.Seen;
            if (other && runner.Current == g) { runner.Resume(); return; } if (after != null) { after = g; return; }
            if (other && !(Store.Settings.KeepPlace && Player.Now != null))
            {
                Toast(runner.Current.Title + " is still running. Quit it from the menu first."); Sound.Back(); return;
            }
            if (Cores.Busy && (Player.Can(g) || NoCore(g))) { Toast("The cores are being updated. Try again in a moment"); Sound.Back(); return; }
            if (NoCore(g)) { OfferCore(g); return; } if (Protected.Missing(g)) { Sound.Ok(); ProtectMenu(g); return; }
            if (!runner.DryRun) { var need = Emulator.Needs(g.Platform); if (need == "Needs a BIOS") { Sound.Ok(); BiosMenu(); return; } if (need == "Needs Xbox files") { Sound.Ok(); XboxMenu(); return; } }
            Sound.Ok(); if (other) { Switch(g); return; }
            try { began = DateTime.UtcNow; runner.Launch(g); if (!runner.DryRun && !Player.Can(g)) stage.Begin(g); } catch (Exception e) { Store.Log("Launch " + g.Title + ": " + e.Message); Toast("Could not start " + g.Title + ": " + e.Message); return; }
            toastTimer.Stop(); Ui.To(toast, OpacityProperty, 0, 80); startText.Text = g.Title.ToUpperInvariant(); startNote.Text = PadMode ? "Starting. Press B to go back. In the game, press the Home button, or hold View + Menu, for the overlay." : "Starting. Press Esc to go back. In the game, press Ctrl + Shift + L for the overlay.";
            starting.Visibility = Visibility.Visible; pages.Visibility = hints.Visibility = Visibility.Hidden; Wear(Look.For(g.Platform)); HoldSign(); Hear(); Orb.Kick(true); MoveOrb(Mid, 430, 500, 620); if (Store.Settings.Stings) { badge.Pop(); var late = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(340) }; late.Tick += (o, e) => { late.Stop(); if (starting.Visibility == Visibility.Visible) burst.Fire(Look.For(g.Platform), Consoles.Of(g.Platform), Mid, 430); }; late.Start(); Chimes.Console(Look.For(g.Platform)); } Ui.SlideIn(startText, 0, 400, 200); Ui.SlideIn(startNote, 0, 400, 420);
        }
        // Another game is started while one runs: that one keeps its place and ends, then the new one starts.
        Game after;
        void Switch(Game g)
        {
            Action go = () => { if (runner.Current == null) { Play(g); return; } after = g; if (!runner.Quit(false)) after = null; };
            if (Player.KeepsPlace && Player.KeepPlace()) { go(); return; }
            Confirm("Quit " + runner.Current.Title + "?", "Your place in it cannot be saved this time. Anything not saved in the game will be lost.", "Quit and start " + g.Title, go);
        }
        public void ToggleFav(Game g)
        {
            if (g == null) return; g.State.Fav = !g.State.Fav; Store.SaveStates(); Sound.Ok(); Toast(g.State.Fav ? "Added to favourites" : "Removed from favourites"); Changed();
        }
        static MenuItemDef I(string t, Action run, string value = null, bool keep = false) { return new MenuItemDef { Text = t, Run = run, Value = value, Keep = keep }; }
        // A short list to choose one from, each with a count.
        public void PickOne(string title, List<KeyValuePair<string, int>> l, string now, Action<string> pick) { menu.Show(title, "", () => l.Select(x => I(x.Key == now ? "\u25CF  " + x.Key : x.Key, () => pick(x.Key), x.Value.ToString("N0"))).ToList()); }
        public void GameMenu(Game g)
        {
            if (g == null) return; Sound.Ok(); bool looking = Retro.Ready && Retro.Covers(g) && !Retro.Bare(g), failed = false; if (looking) RetroLoad(g, true, ok => { looking = false; failed = !ok; menu.Refresh(); });
            menu.Show(g.Title, g.Platform, () =>
            {
                var m = new List<MenuItemDef> { I("Play", () => Play(g), Player.HasPlace(g) && runner.Current != g ? "From where you left off" : null), I(g.State.Fav ? "Remove from favourites" : "Add to favourites", () => ToggleFav(g)),
                    I(g.State.Hidden ? "Unhide" : "Hide", () => { g.State.Hidden = !g.State.Hidden; Store.SaveStates(); Changed(); Toast(g.State.Hidden ? "Hidden. The menu can show hidden games." : "Visible again"); }) };
                if (Player.HasPlace(g) && runner.Current == null) m.Insert(1, I("Start from the beginning", () => Confirm("Start from the beginning?", "The place Lounge kept when you quit is dropped. Saves made in the game and your save states stay.", "Start", () => { if (Player.DropPlace(g)) Play(g); else Toast("The kept place could not be dropped"); }), null, true));
                if (GamesDb.Ready && !GamesDb.Busy) m.Add(I("Look up on TheGamesDB", () => DbPick(g)));
                m.Add(I("Set cover", () => CoverMenu(g), MyArt.Has(g, false) || MyArt.Has(g, true) ? "Yours" : null, true));
                if (Player.Can(g)) m.Add(I("Game profile", () => OneGame(g), Profiles.Sum(g), true));
                var keys = Protected.Discs(g); if (keys.Count > 0) m.Add(I("Protection file", () => ProtectMenu(g), keys.All(Protected.Has) ? "In place" : "Missing", true));
                if (GameSettings.Can(g)) m.Add(I("Settings for this game", () => GameSettingsMenu(g), EmuSettings.Title(Emulator.Name(g.Target)), true));
                m.Add(I("Collections", () => GameShelves(g), string.Join(", ", Shelves.All.Where(s => s.Games.Contains(g.Id)).Select(s => s.Name)), true)); m.Add(I("Game music", () => MusicMenu(g), Tunes.Of(g) == null ? null : "On", true)); m.Add(Player.Can(g) ? I("Saved games", () => OpenSaves(null, g)) : I("Saved games", () => SavesMenu(g), null, true));
                var medals = SteamMedals.Of(g); if (medals != null) m.Add(I("Achievements", () => ShowMedals(g.SteamId), medals.Got + " of " + medals.Medals.Count)); else if (Retro.Ready && Retro.Covers(g) && Retro.Bare(g)) m.Add(I("Achievements", () => NoneFor(g), "None for " + g.Platform, true)); else if (Retro.Ready && Retro.Covers(g)) { var r = Retro.Of(g); m.Add(I("Achievements", () => OpenRetro(g), r != null ? r.Got + " of " + r.Medals.Count + (r.Got < r.Medals.Count && Retro.Strange(g) ? ", not with this copy" : "") : looking ? "Looking" : failed ? null : "None found")); }
                MineItems(g, m);
                string dir = g.Rom != null ? Path.GetDirectoryName(g.Rom) : g.Dirs.Select(d => d.EndsWith(".exe") ? Path.GetDirectoryName(d) : d).FirstOrDefault(Directory.Exists);
                if (dir != null) m.Add(I("Open folder", () => { if (!test) Process.Start("explorer.exe", "\"" + dir + "\""); }));
                return m;
            });
        }
        // Pictures chosen by hand: a recent one (works with a controller), any file, or whatever was copied.
        void CoverMenu(Game g)
        {
            menu.Show("Set cover", g.Title, () => new List<MenuItemDef> { I("Front", () => SideMenu(g, false), MyArt.Has(g, false) ? "Your picture" : "Automatic", true), I("Back", () => SideMenu(g, true), MyArt.Has(g, true) ? "Your picture" : "Automatic", true) });
        }
        void SideMenu(Game g, bool back)
        {
            var recent = MyArt.Recent(6);
            menu.Show(back ? "Back of the box" : "Front of the box", recent.Count > 0 ? "Pick one of your newest pictures from Downloads, Pictures or Desktop, or choose another." : "", () =>
            {
                var m = recent.Select(f => I(f.Name, () => UseArt(g, back, () => MyArt.Open(f.FullName)), Ui.Ago(new DateTimeOffset(f.LastWriteTimeUtc).ToUnixTimeSeconds()))).ToList();
                m.Add(I("Choose a file", () => BrowseArt(g, back)));
                m.Add(I("Paste copied picture", () => UseArt(g, back, CopiedArt)));
                if (MyArt.Has(g, back)) m.Add(I("Go back to automatic", () => { MyArt.Remove(g, back); CaseView.Edition++; Rescan(false); Toast("Your picture was removed"); }));
                return m;
            });
        }
        void BrowseArt(Game g, bool back)
        {
            if (test) return; var d = new Microsoft.Win32.OpenFileDialog { Title = (back ? "Back" : "Front") + " of the box for " + g.Title, Filter = "Pictures|" + string.Join(";", MyArt.Types.Select(t => "*" + t)) };
            Cursor = null; if (d.ShowDialog(this) == true) UseArt(g, back, () => MyArt.Open(d.FileName));
        }
        static System.Windows.Media.Imaging.BitmapSource CopiedArt()
        {
            if (Clipboard.ContainsImage()) return Clipboard.GetImage();
            if (Clipboard.ContainsFileDropList()) { var f = Clipboard.GetFileDropList().Cast<string>().FirstOrDefault(x => MyArt.Types.Contains(Path.GetExtension(x).ToLowerInvariant())); if (f != null) return MyArt.Open(f); }
            return null;
        }
        void UseArt(Game g, bool back, Func<System.Windows.Media.Imaging.BitmapSource> get)
        {
            try
            {
                var p = get(); if (p == null) { Toast("There is no copied picture"); return; }
                MyArt.Set(g, back, p); MyArt.Apply(g); menu.CloseAll(); Refresh(); Toast(back ? "Back saved. Spin the case to see it." : "Cover saved");
            }
            catch (InvalidDataException e) { Toast(e.Message); }
            catch (Exception e) { Store.Log("Cover for " + g.Title + ": " + e.GetType().Name + ": " + e.Message); Toast("That picture could not be used"); }
        }
        static string StartupLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Lounge.lnk"); } }
        // Thirty seconds of how evenly the menus run, for finding the cause of stutter.
        async void RecordFrames()
        {
            Toast("Recording for 30 seconds. Use the menus until it says saved."); await Task.Delay(300);
            try { var r = await Frames.Record(this, 30, Place, true, Path.Combine(Store.DataDir, "frames.txt"), () => pacer == null ? 0 : pacer.Shown); if (r != null) Toast(r); } catch (Exception e) { Store.Log("Recording: " + e); Toast("The recording failed. See data\\log.txt."); }
        }
        string Place() { return InGame ? "a game" : saver.On ? "screensaver" : over.Open ? "overlay" : (new[] { "main menu", "games", "search", "systems", "pictures", "history", "achievements" }[tab]) + (scanning ? " scanning" : "") + (menu.Open ? " + menu" : "") + (panel.Open ? " + Discord" : "") + (front ? "" : " behind"); }
        public void SystemMenu()
        {
            menu.CloseAll(); Sound.Ok();
            menu.Show("Settings", "", () =>
            {
                var m = new List<MenuItemDef>();
                if (runner.Current != null && runner.Seen)
                {
                    m.Add(I("Return to game", () => runner.Resume(), null)); m.Add(I("Quit game", () => { if (Player.KeepsPlace && !Player.KeepPlace()) { Confirm("Quit anyway?", "Your place could not be saved. Anything not saved in the game will be lost.", "Quit", () => runner.Quit(false)); return; } var name = runner.Current.Title; bool kept = Player.Left != null; Toast(runner.Quit(false) ? kept ? "Saving your place in " + name : "Asked " + name + " to close" : name + " has no window to close. Try Force quit."); }, Player.KeepsPlace ? "Saves your place" : null));
                    m.Add(I("Force quit", () => Confirm("Force quit " + runner.Current.Title + "?", "Anything not saved will be lost.", "Force quit", () => runner.Quit(true)), null, true));
                }
                m.Add(I("Game library and cores", LibraryMenu, Cores.Busy ? "Working" : Visible.Count + " games", true));
                m.Add(I("Notification settings", NewsMenu, Store.Settings.Notices ? "Messages, achievements, sounds" : "All off", true));
                m.Add(I("Controllers", PadSettings, null, true));
                m.Add(I("Accounts", AccountsMenu, null, true));
                m.Add(I("Sounds", SoundMenu, null, true));
                m.Add(I("Start-up and screensaver", StartMenu, null, true));
                m.Add(I("Update Lounge", UpdateMenu, Renew.Busy ? "Working" : Newer != null ? Newer + " is ready" : "Version " + Renew.Say(Renew.Mine), true));
                m.Add(I("Advanced", MoreMenu, Frames.On ? "Recording" : null, true));
                return m;
            });
        }
        public void PowerMenu()
        {
            menu.CloseAll(); menu.Show("Power", "", () => new List<MenuItemDef> {
                I("Exit to desktop", Leave), I("Sleep", () => { if (!test) Native.SetSuspendState(false, false, false); }),
                I("Restart", () => Confirm("Restart the PC?", "", "Restart", () => Shutdown("/r")), null, true), I("Shut down", () => Confirm("Shut down the PC?", "", "Shut down", () => Shutdown("/s")), null, true) });
        }
        public const string KeepNote = "Quit game no longer asks. The next start goes on from the same place.";
        void PlayersMenu()
        {
            menu.Show("Cores and emulators", "What plays the games of old consoles.", () => new List<MenuItemDef> {
                I("Consoles", ConsolesMenu, "What plays each one", true), I("Cores", CoresMenu, Cores.Busy ? "Working" : Player.Kinds.Count(Cores.Here) + " of " + Player.Kinds.Length, true), I("Emulators", EmulatorsMenu, null, true), Firm(),
                I("Game profiles", ProfilesMenu, null, true), Recommended.Can ? I("Bring back my old settings", () => Confirm("Bring back your old settings?", "PlayStation and PlayStation 2 games go back to what you had set before the recommended settings.", "Bring back", () => { Recommended.Undo(); Toast("Your old settings are back"); }), null, true) : null,
                I("Automatic game settings", () => { Store.Settings.AutoGames = !Store.Settings.AutoGames; Store.SaveSettings(); if (Store.Settings.AutoGames) UpdateGames(false); }, Store.Settings.AutoGames ? "On" : "Off", true),
                I("Update game settings", () => UpdateGames(true), AutoGames.Busy ? "Updating" : AutoGames.When == 0 ? "Never" : Ui.Ago(AutoGames.When), true) }.Where(x => x != null).ToList());
        }
        void SlackMenu()
        {
            menu.Show("Stick dead zones", "How far a stick may move before a game notices. A core's own is added to Lounge's.", () =>
            {
                var m = new List<MenuItemDef> { I("Lounge, for every console", () => Slack.Turn(), Slack.Say(), true) }; foreach (var x in Slack.Units) { var u = x; m.Add(I(Slack.Title(u), () => Slack.Turn(u), Slack.Say(u), true)); }
                m.Add(I("Usual values", () => { Slack.Reset(); Toast("The usual dead zones are set"); }, null, true)); return m;
            });
        }
        void PadSettings()
        {
            menu.Show("Controllers", "", () => new List<MenuItemDef> {
                I("Controller buttons", PadsMenu, "For each console", true), I("Stick dead zones", SlackMenu, Slack.Say(), true), I("Home button", () => { Store.Settings.Home = !Store.Settings.Home; Store.SaveSettings(); }, Store.Settings.Home ? "Opens the overlay" : "Left alone", true) });
        }
        void AccountsMenu()
        {
            menu.Show("Accounts", "Lounge works without them.", () => new List<MenuItemDef> {
                I("Discord", DiscordMenu, !Discord.Ready ? "Not set up" : Store.Settings.Discord ? "On" : "Off", true), I("RetroAchievements", RetroMenu, Retro.Ready ? "On" : "Not set up", true),
                I("TheGamesDB", GamesDbMenu, GamesDb.Busy ? "Working" : !GamesDb.Ready ? "Not set up" : "On", true) });
        }
        void MoreMenu()
        {
            menu.Show("Advanced", "", () => new List<MenuItemDef> {
                I("Update anti-cheat list", UpdateAntiCheat, AntiCheat.Busy ? "Updating" : AntiCheat.When == 0 ? "Built-in copy" : Ui.Ago(AntiCheat.When)), I("Record stutter", RecordFrames, Frames.On ? "Recording" : "30 seconds") });
        }
        void UpdateAntiCheat()
        {
            Toast("Updating the anti-cheat list");
            AntiCheat.Update(true).ContinueWith(t => Post(() => Toast(t.Result ? "Anti-cheat list updated: " + AntiCheat.Count.ToString("N0") + " games, " + All.Count(g => AntiCheat.Of(g) != null) + " of them yours" : "Could not update the anti-cheat list. The one from before is still used.")));
        }
        void SoundMenu()
        {
            menu.Show("Sounds", "Night ambience is mixed live and never repeats. It stops while you are in a game or another program.", () => new List<MenuItemDef> {
                I("Night ambience", () => { Store.Settings.Ambience = (Math.Max(0, Math.Min(3, Store.Settings.Ambience)) + 1) % 4; Store.SaveSettings(); Hear(); }, Night.Levels[Math.Max(0, Math.Min(3, Store.Settings.Ambience))], true),
                I("Game music", () => { Store.Settings.Music = !Store.Settings.Music; Store.SaveSettings(); Hear(); }, Store.Settings.Music ? "On" : "Off", true),
                I("Menu sounds", () => { Store.Settings.Sounds = !Store.Settings.Sounds; Store.SaveSettings(); }, Store.Settings.Sounds ? "On" : "Off", true) });
        }
        void DiscordMenu()
        {
            menu.Show("Discord", Discord.Ready ? "Shows the game you started from Lounge on your Discord profile. Hidden games are never shown." : "Shows the game you are playing on your Discord profile. It needs an application ID: open the setup page, make an application called Lounge, copy its Application ID, then choose Paste application ID.", () =>
            {
                var m = new List<MenuItemDef>();
                if (Discord.Ready) m.Add(I("Show what I am playing", () => { Store.Settings.Discord = !Store.Settings.Discord; Store.SaveSettings(); ShowPlaying(); }, Store.Settings.Discord ? "On" : "Off", true));
                m.Add(I("Open Discord", OpenDiscord, PadMode ? "View" : "F5"));
                if (!Discord.Ready) { m.Add(I("Open the setup page", () => { if (!test) Process.Start(Discord.Portal); }, null, true)); m.Add(I("Paste application ID", PasteDiscord)); }
                else m.Add(I("Remove application ID", () => { Store.Settings.DiscordId = null; Store.SaveSettings(); Discord.Clear(); Toast("Application ID removed"); }));
                return m;
            });
        }
        void ShowPlaying() { if (runner.Current != null && runner.Seen) Discord.Show(runner.Current, playingSince); else Discord.Clear(); }
        void PasteDiscord()
        {
            string s = null; try { s = Clipboard.GetText(); } catch (Exception) { }
            if (!Discord.LooksLikeId(s)) { Toast("There is no application ID on the clipboard. It is a number of 17 to 20 digits."); return; }
            s = s.Trim(); Toast("Checking with Discord");
            Task.Run(() => Discord.Check(s)).ContinueWith(t => Post(() =>
            {
                if (t.IsFaulted) { var e = t.Exception.GetBaseException(); Store.Log("Discord: " + e.Message); Toast(e is Discord.Failure ? e.Message : "Could not reach Discord. See data\\log.txt."); return; }
                Store.Settings.DiscordId = s; Store.Settings.Discord = true; Store.SaveSettings(); ShowPlaying(); Toast("Discord is ready" + (t.Result == "" ? "" : ", " + t.Result));
            }));
        }
        // The TheGamesDB add-on: set up with the user's own key, then fetch for everything or for one game.
        void GamesDbMenu()
        {
            Func<string> state = () => GamesDb.Busy ? "Looking up games" : !GamesDb.Ready ? "Box art and details from thegamesdb.net. It needs your own free key: make an account there, open the key page, copy the key, then choose Paste key." : "Data from TheGamesDB.net" + (GamesDb.Left >= 0 ? ". " + GamesDb.Left + " lookups left this month" : "");
            menu.Show("TheGamesDB", state(), () =>
            {
                var m = new List<MenuItemDef>(); if (GamesDb.Busy) { m.Add(I("Stop looking", () => { GamesDb.Stop = true; Toast("Stopping"); })); return m; }
                if (!GamesDb.Ready) { m.Add(I("Open the key page", () => { if (!test) Process.Start(GamesDb.KeyPage); }, null, true)); m.Add(I("Paste key", PasteKey)); return m; }
                var todo = GamesDb.Todo(Visible);
                m.Add(I("Get box art and details", () => { if (todo.Count == 0) { Toast("Every game has been looked up"); return; } Confirm("Look up " + todo.Count + " games?", "Sends each game's title or disc number to thegamesdb.net and saves the pictures it finds. Uses one or two lookups a game" + (GamesDb.Left >= 0 ? "; you have " + GamesDb.Left + " left this month." : "."), "Look them up", () => FetchDb(todo)); }, todo.Count.ToString(), true));
                m.Add(I("Use its box fronts", () => { Store.Settings.DbFronts = !Store.Settings.DbFronts; Store.SaveSettings(); Rescan(true); }, Store.Settings.DbFronts ? "Where it has one" : "If no cover", true));
                m.Add(I("Remove key", () => Confirm("Remove the key?", "Pictures and details already saved stay.", "Remove", () => { GamesDb.RemoveKey(); Toast("Key removed"); }), null, true)); return m;
            });
        }
        void PasteKey()
        {
            string s = null; try { s = Clipboard.GetText(); } catch (Exception) { }
            if (!GamesDb.LooksLikeKey(s)) { Toast("There is no key on the clipboard. Copy it from the key page first."); return; }
            GamesDb.SetKey(s); Toast("Checking the key"); DbWork(() => { GamesDb.Check(); return "TheGamesDB is ready. " + GamesDb.Left + " lookups left this month."; }, GamesDb.RemoveKey);
        }
        // Runs off the UI thread and reports back; a failure is shown, not thrown.
        void DbWork(Func<string> work, Action failed = null)
        {
            if (GamesDb.Busy) { Toast("TheGamesDB is already busy"); return; } GamesDb.Busy = true;
            Task.Run(work).ContinueWith(t => Post(() =>
            {
                GamesDb.Busy = false; var e = t.IsFaulted ? t.Exception.GetBaseException() : null; if (e != null) { if (failed != null) failed(); if (!(e is GamesDb.Failure)) Store.Log("TheGamesDB: " + e.GetType().Name + ": " + e.Message); }
                if (e == null && t.Result == null) return; Refresh(); Toast(e == null ? t.Result : e is GamesDb.Failure ? e.Message : "The lookup failed. See data\\log.txt.");
            }));
        }
        void Refresh() { Images.Forget(); CaseView.Edition++; Changed(); }
        void FetchDb(List<Game> todo) { DbWork(() => { int n = GamesDb.Fetch(todo, (i, all) => Post(() => Toast("TheGamesDB: " + i + " of " + all)), g => Post(() => { GamesDb.Apply(g); MyArt.Apply(g); })); return n == 0 ? "TheGamesDB had none of them" : n + " of " + todo.Count + " games found on TheGamesDB"; }); }
        // One game, chosen by hand: for when the name differs or the wrong box came up.
        void DbPick(Game g)
        {
            // The box opens at once and waits for the answer, so nothing behind it can be pressed. Closing it drops the answer.
            menu.CloseAll(); bool waiting = true; menu.Show("Searching TheGamesDB", g.Title, () => new List<MenuItemDef> { I("Cancel", () => { waiting = false; }) }); var box = menu.Token;
            DbWork(() =>
            {
                List<GamesDb.Match> hits; try { hits = GamesDb.Search(g, true); } catch (Exception) { Post(() => { if (waiting && menu.Token == box) menu.CloseAll(); }); throw; }
                Post(() =>
                {
                    if (!waiting || menu.Token != box) return; menu.CloseAll(); if (hits.Count == 0) return;
                    menu.Show("Which one is it?", g.Title, () => hits.Take(7).Select(h => I(h.Info.Title, () => DbWork(() => { GamesDb.Keep(g, h); Post(() => { GamesDb.Apply(g); MyArt.Apply(g); }); return "Saved from TheGamesDB"; }), (h.Info.Released ?? "").Split('-')[0] + (h.Back != null ? "  front and back" : h.Front != null ? "  front" : "  no art"))).Concat(new[] { I("None of these", () => { GamesDb.Keep(g, null); Rescan(false); Toast("Removed what TheGamesDB had for this game"); }) }).ToList());
                });
                return hits.Count == 0 ? "TheGamesDB has nothing by that name" : null;
            });
        }
        public void Confirm(string t, string s, string yes, Action run) { menu.Show(t, s, () => new List<MenuItemDef> { I("Cancel", () => menu.Back(), null, true), I(yes, run) }); }
        void Shutdown(string how) { if (!test) Process.Start(new ProcessStartInfo("shutdown.exe", how + " /t 0") { CreateNoWindow = true, UseShellExecute = false }); }
        void ToggleStartup()
        {
            if (test) return;
            try
            {
                if (File.Exists(StartupLink)) { File.Delete(StartupLink); return; }
                dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); dynamic l = sh.CreateShortcut(StartupLink);
                l.TargetPath = Assembly.GetExecutingAssembly().Location; l.WorkingDirectory = Store.AppDir; l.Save();
            }
            catch (Exception e) { Toast("Could not change that: " + e.Message); }
        }
        void FindCovers()
        {
            if (test) return; var list = All.ToList(); Toast("Looking for covers");
            Task.Run(() => OnlineArt.Fetch(list, (i, n) => Post(() => Toast("Looking for covers, " + i + " of " + n)))).ContinueWith(t => Post(() => { Refresh(); Toast(t.IsFaulted ? "The search failed. See data\\log.txt." : t.Result == 0 ? "No new covers found" : t.Result + " covers added"); }));
        }

        void OpenDiscord() { menu.CloseAll(); Sound.Ok(); panel.Show(handle); }
        // On the main menu Y searches; everywhere else it opens the options.
        void FromPad(Act a) { SetMode(true); Handle(a == Act.Options && tab == 0 && !over.Open && !Blocked ? Act.Search : a); }
        void Handle(Act a)
        {
            if (parting) return; if (Frames.On) Frames.Did(a); Display.Pacer.Hurry();
            if (over.Open) { over.Do(a); return; } if (Stir()) return;
            if (starting.Visibility == Visibility.Visible) { if (a == Act.Back) { EndStarting(); Sound.Back(); } return; }
            if (!Loaded_) { if (a == Act.Accept || a == Act.Back || a == Act.Menu) { skipped = true; intro.Skip(); } return; }
            if (panel.Open) panel.Do(a); else if (naming.Open) naming.Do(a); else if (a == Act.Discord) { center.Close(); OpenDiscord(); } else if (center.Open) center.Do(a); else if (a == Act.News) OpenCenter(); else if (menu.Open) menu.Do(a); else if (a == Act.Menu) SystemMenu(); else if (a == Act.Search) FindGame(); else page[tab].Do(a);
        }
        void FindGame() { if (tab != 0) return; Sound.Ok(); Go(2); ((SearchPage)page[2]).Letters(); }
        void OnMouse(object s, MouseEventArgs e)
        {
            var p = e.GetPosition(this); MouseReallyMoved = lastMouse.X >= 0 && (Math.Abs(p.X - lastMouse.X) > 1 || Math.Abs(p.Y - lastMouse.Y) > 1); lastMouse = p;
            if (!MouseReallyMoved) return; Stir(); Cursor = Cursors.Arrow; SetMode(false); idle.Stop(); idle.Start();
        }
        protected override void OnPreviewMouseMove(MouseEventArgs e) { OnMouse(this, e); base.OnPreviewMouseMove(e); }
        void OnKey(object s, KeyEventArgs e)
        {
            var k = e.Key; if (k == Key.System) return; if (InGame) { e.Handled = true; if (k == Key.Escape && !e.IsRepeat) { SetMode(false); OpenOver(); } return; } if (Stir()) { e.Handled = true; return; } if (naming.Open) { if (k == Key.Enter) { e.Handled = true; naming.Save(); } else if (k == Key.Escape) { e.Handled = true; naming.Cancel(); } return; } SetMode(false); Act a = Act.None; bool typing = tab == 2 && !Blocked;
            switch (k)
            {
                case Key.Up: a = Act.Up; break; case Key.Down: a = Act.Down; break; case Key.Left: a = Act.Left; break; case Key.Right: a = Act.Right; break;
                case Key.Enter: a = Act.Accept; break; case Key.Escape: a = Act.Back; break; case Key.F1: a = Act.Menu; break; case Key.F5: a = Act.Discord; break; case Key.F2: a = Act.Fav; break; case Key.F3: case Key.Apps: a = Act.Options; break;
                case Key.PageUp: a = tab == 1 ? Act.Left : Act.None; break; case Key.PageDown: a = tab == 1 ? Act.Right : Act.None; break; case Key.Tab: a = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? Act.PrevTab : Act.NextTab; break;
                case Key.OemOpenBrackets: a = Act.PrevFilter; break; case Key.OemCloseBrackets: a = Act.NextFilter; break;
                case Key.Back: if (typing) { page[2].Typed("\b"); e.Handled = true; return; } a = Act.Back; break;
                case Key.F: if (!typing) a = Act.Fav; break; case Key.O: if (!typing) a = Act.Options; break; case Key.S: if (tab == 0) a = Act.Search; break; case Key.N: if (!typing) a = Act.News; break; case Key.Delete: if (center.Open) a = Act.Fav; break;
            }
            if (a != Act.None) { e.Handled = true; if (e.IsRepeat && a > Act.Right) return; Handle(a); }
        }

        // Test hook: "Right,Right,shot:home,type:halo" drives the page and saves pictures, without starting any game.
        Task<string> recording;
        public async Task Script(string steps, string dir)
        {
            while (!Loaded_) await Task.Delay(50);
            foreach (var s in steps.Split(','))
            {
                if (s.StartsWith("fps:"))   // logs how evenly frames came since the last one
                {
                    if (!tracing) { tracing = true; new Thread(() => { while (true) { var w = Stopwatch.StartNew(); Dispatcher.Invoke(DispatcherPriority.Input, new Action(() => { })); lock (gaps) stalls.Add(w.Elapsed.TotalMilliseconds); Thread.Sleep(4); } }) { IsBackground = true }.Start(); CompositionTarget.Rendering += (o, e) => { var at = ((RenderingEventArgs)e).RenderingTime.TotalMilliseconds; if (lastFrame > 0 && at > lastFrame) gaps.Add(at - lastFrame); if (at > lastFrame) lastFrame = at; }; }
                    else if (gaps.Count > 0) { var by = gaps.OrderBy(v => v).ToList(); Store.Log("fps " + s.Substring(4) + ": " + (1000 / gaps.Average()).ToString("0") + " average, 95% of frames within " + by[(int)(by.Count * .95)].ToString("0") + " ms, lost refreshes " + by.Sum(v => Math.Max(0, (int)Math.Round(v / 8.333) - 1)) + ", longest " + by.Last().ToString("0") + " ms, input waited up to " + stalls.DefaultIfEmpty(0).Max().ToString("0") + " ms, processor " + ((Process.GetCurrentProcess().TotalProcessorTime - spent).TotalMilliseconds / measured.Elapsed.TotalSeconds / 10).ToString("0") + "% of a core"); }
                    gaps.Clear(); lock (gaps) stalls.Clear(); spent = Process.GetCurrentProcess().TotalProcessorTime; measured.Restart(); continue;
                }
                if (s.StartsWith("record:")) { var v = s.Split(':'); var f = Frames.Record(this, int.Parse(v[1]), Place, v.Length > 2, Path.Combine(dir, "frames.txt"), () => pacer == null ? 0 : pacer.Shown); recording = f; continue; }
                if (s == "recorded") { Store.Log("Record: " + await recording); continue; }
                if (s == "mem") { using (var q = Process.GetCurrentProcess()) Store.Log("fps memory " + (q.PrivateMemorySize64 >> 20) + " MB"); continue; }
                if (s == "anim") { Ui.NoAnim = false; CaseView.Force = true; Orb.Run(true); clock.Run(true); Pace(true); continue; }
                if (s.StartsWith("shot:") || s.StartsWith("snap:"))
                {
                    for (int i = 0, calm = 0; s[1] == 'h' && i < 200 && calm < 5; i++) { await Task.Delay(20); calm = Images.Pending == 0 ? calm + 1 : 0; }
                    UpdateLayout(); var r = new RenderTargetBitmap(1920, 1080, 96, 96, PixelFormats.Pbgra32); r.Render(root);
                    var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(r)); using (var f = File.Create(Path.Combine(dir, s.Substring(5) + ".png"))) enc.Save(f);
                }
                else if (s.StartsWith("over:")) { runner.Current = s[5] == '@' ? All.Where(g => g.Platform == s.Substring(6)).OrderByDescending(g => g.Cover != null).FirstOrDefault() ?? new Game { Id = "test", Title = "A game for " + s.Substring(6), Platform = s.Substring(6), Rom = "test" } : All.First(g => g.Title == s.Substring(5)); runner.Seen = true; playingSince = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 4380; OpenOver(); }   // as if that game were running
                else if (s == "over") Store.Log("overlay: opened=" + OpenOver() + " live=" + over.Live);
                else if (s.StartsWith("oshot:")) { await Task.Delay(300); over.UpdateLayout(); var r = new RenderTargetBitmap(1920, 1080, 96, 96, PixelFormats.Pbgra32); r.Render(over.View); var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(r)); using (var f = File.Create(Path.Combine(dir, s.Substring(6) + ".png"))) enc.Save(f); }
                else if (s.StartsWith("play:")) { runner.Inner = true; Play(All.FirstOrDefault(g => g.Title == s.Substring(5) && Player.Can(g)) ?? All.First(g => Player.Can(g) && g.Rom.IndexOf(s.Substring(5), StringComparison.OrdinalIgnoreCase) >= 0)); for (int i = 0; i < 200 && !InGame; i++) await Task.Delay(50); Store.Log("in game " + InGame); }
                else if (s == "keep" || s == "fetch") { var c = Player.Now.core; var w = System.Diagnostics.Stopwatch.StartNew(); long f0 = c.Frames; bool ok = await Task.Run(() => s == "keep" ? c.Keep(0) : c.Fetch(0)); Store.Log(s + " " + ok + " in " + w.ElapsedMilliseconds + " ms, " + (File.Exists(c.StateFile(0)) ? new FileInfo(c.StateFile(0)).Length >> 10 : 0) + " KB, frame " + f0); }
                else if (s == "disc") { int at = 0, n = 0; bool ok = await Task.Run(() => { var c = Player.Now.core; n = c.Discs(out at); return n > 1 && c.Disc((at + 1) % n); }); Store.Log("disc " + at + " of " + n + " changed " + ok); }
                else if (s.StartsWith("goalsign:")) { var v = s.Split(':'); try { await Task.Run(() => Goals.SignIn(v[1], v[2])); Store.Log("signed in as " + Goals.User); } catch (Exception e) { Store.Log("sign-in: " + e.Message); } }
                else if (s == "goals") { var o = Player.Now.Goals; Store.Log("goals live=" + o.Live + " " + o.Title + ": " + string.Join(" | ", o.List.Select(m => m.Name + (m.Got ? " got" : "") + " " + m.Extra))); }
                else if (s.StartsWith("hashes:")) { string h = s.Substring(7); foreach (var g in All.Where(x => x.Platform == h && x.Rom != null)) Store.Log("hash " + (await Task.Run(() => Goals.Hash(h, g.Rom)) ?? "none") + " " + System.IO.Path.GetFileName(g.Rom)); }
                else if (s == "backup") { var g = runner.Current ?? Player.Now.Game; Store.Log("backup: " + (Backups.Make(g, DateTime.UtcNow.AddYears(-20)) ?? "made, " + Backups.Of(g)[0].Size + " bytes")); }
                else if (s.StartsWith("xbox:")) { var v = s.Substring(5).Split(new[] { ':' }, 2); await XboxAdd(XboxFile.All[int.Parse(v[0])], v[1]); await Task.Delay(300); Store.Log("xbox " + v[0] + " " + System.IO.Path.GetFileName(v[1]) + ": " + (Emulator.Needs("Xbox") ?? "ready")); }
                else if (s == "hints") { var p = Player.Now; Store.Log("hints: " + (p == null ? "no game" : p.core.Name + " " + p.core.Wide + "x" + p.core.High + " aspect " + p.core.Aspect.ToString("0.###") + " shown " + p.Aspect.ToString("0.###") + " fps " + p.core.Fps + (p.core.Hard ? " card" : " plain") + " | " + string.Join("; ", p.core.Hints) + " | " + string.Join("; ", p.core.Choices.Select(c => c.Key + "=" + string.Join(",", c.Values.Take(8)))))); }
                else if (s == "mixer") { bool q; Mixer.Pretend = false; int v = Mixer.Get("Discord", out q); Mixer.Pretend = true; Store.Log("Test: Discord " + (v >= 0 ? "found" : "missing")); }      // reads the real one, changes nothing
                else if (s.StartsWith("mixer:")) { bool q; Mixer.Pretend = false; string app = s.Substring(6); int a = Mixer.Get(app, out q); Mixer.Set(app, 30, true); int b = Mixer.Get(app, out q); Mixer.Set(app, a, false); Mixer.Pretend = true; Store.Log("Test: " + app + " " + a + ", then " + b + (q ? " muted" : "")); }      // only for a helper of the test
                else if (s == "pads") PadArt.Proof(dir);
                else if (s.StartsWith("cards:")) { SaveShelf.System = s.Substring(6); SaveShelf.Locked = false; }
                else if (s == "coresdone") { while (Cores.Busy) await Task.Delay(50); await Task.Delay(300); Store.Log("cores: " + string.Join(" | ", Player.Kinds.Select(u => u.File + " " + Cores.Say(u) + " " + Cores.Built(u) + (Cores.HasOld(u) ? " +old" : "")))); }
                else if (s == "hints") { var c = Player.Now.core; Store.Log("Buttons: " + string.Join("; ", c.Hints) + " | " + c.Frames + " frames"); }
                else if (s.StartsWith("hold:")) { var v = s.Split(':'); await Task.Run(() => Player.Now.Hold(int.Parse(v[1]), int.Parse(v[2]))); }
                else if (s == "frames") Store.Log("frames " + (Player.Now == null ? "none" : Player.Now.core.Frames + " drawn " + seen + " paused " + Pause.On));
                else if (s == "direct" || s == "beat") { direct = true; Display.Beat = s == "beat"; }
                else if (s.StartsWith("gshot:")) { var got = new TaskCompletionSource<BitmapSource>(); display.Wanted = b => got.TrySetResult(b); if (await Task.WhenAny(got.Task, Task.Delay(3000)) == got.Task) { var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(got.Task.Result)); using (var f = File.Create(Path.Combine(dir, s.Substring(6) + ".png"))) e.Save(f); } else Store.Log("no picture"); }
                else if (s == "choices") foreach (var c in Player.Now.core.Choices) Store.Log("choice " + c.Key + " | " + c.Text + " | " + string.Join(" ; ", c.Values) + " | " + Player.Value(c.Key, Player.Now.Game));
                else if (s.StartsWith("opt:")) { var o = s.Substring(4).Split(new[] { '=' }, 2); var n = Player.Now; var c = n.core.Choices.First(x => x.Key == o[0]); Player.Own(n.Game, c, o[1] == "" ? null : o[1]); }
                else if (s == "games") Store.Log("games: " + await AutoGames.Update(true) + ", " + AutoGames.Count(All));
                else if (s.StartsWith("start:")) { runner.Inner = true; Play(All.First(g => g.Rom != null && g.Rom.IndexOf(s.Substring(6), StringComparison.OrdinalIgnoreCase) >= 0)); }     // with or without a core
                else if (s == "profiles") ProfilesMenu();
                else if (s.StartsWith("own:")) { var g = All.First(x => Player.Can(x) && x.Rom.IndexOf(s.Substring(4), StringComparison.OrdinalIgnoreCase) >= 0); OneGame(g); }
                else if (s == "again") { for (int i = 0; i < 300 && InGame; i++) await Task.Delay(20); for (int i = 0; i < 400 && !InGame; i++) await Task.Delay(50); Store.Log("again in game " + InGame + ", toast: " + toastText.Text); }
                else if (s.StartsWith("down:")) { int b = int.Parse(s.Substring(5)); Player.Now.Press2(b); }
                else if (s.StartsWith("widen:")) { Player.Turn(Player.Now.Game); Store.Log("widen " + Player.TurnSay(Player.Now.Game)); }
                else if (s.StartsWith("whole:"))          // all of the window, with the game's picture in its place
                {
                    var got = new TaskCompletionSource<BitmapSource>(); display.Wanted = b => got.TrySetResult(b); bool ok = await Task.WhenAny(got.Task, Task.Delay(3000)) == got.Task; double k = 1920 / ActualWidth, z = Scale * k; var v = new DrawingVisual();
                    using (var d = v.RenderOpen()) { d.DrawRectangle(new VisualBrush(root) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, ActualWidth, ActualHeight) }, null, new Rect(0, 0, 1920, ActualHeight * k)); if (ok) d.DrawImage(got.Task.Result, new Rect(place.X * z, place.Y * z, place.Width * z, place.Height * z)); }
                    var r = new RenderTargetBitmap(1920, 1080, 96, 96, PixelFormats.Pbgra32); r.Render(v); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(r)); using (var f = File.Create(Path.Combine(dir, s.Substring(6) + ".png"))) e.Save(f); Store.Log("shape " + place.Width.ToString("0") + " x " + place.Height.ToString("0") + ", core " + Player.Now.core.Aspect.ToString("0.000"));
                }
                else if (s == "resume") over.Resume(); else if (s == "back") runner.Resume(); else if (s == "snap") { SnapGame(); await Task.Delay(1200); } else if (s == "hub") { Pause.Freeze(runner.Current); ShowGame(false); } else if (s == "quit") { runner.Quit(false); await Task.Delay(700); }
                else if (s.StartsWith("go:")) Go(int.Parse(s.Substring(3)));
                else if (s == "saver") saver.Start();
                else if (s == "intro") { Loaded_ = false; pages.Visibility = Visibility.Hidden; splash.Visibility = Visibility.Visible; intro.Play(Orb, splash, Mid); }
                else if (s == "infront") { front = true; Hear(); }
                else if (s == "music") Store.Log(Tunes.State);
                else if (s == "chimes") foreach (var n in new[] { "" }.Concat(Consoles.All.Select(k => k.Name))) File.WriteAllBytes(Path.Combine(dir, "chime-" + (n == "" ? "start" : n) + ".wav"), Chimes.Wave(n));
                else if (s.StartsWith("today:")) HistoryPage.Today = DateTime.Parse(s.Substring(6), System.Globalization.CultureInfo.InvariantCulture);
                else if (s == "seen") for (int i = 0; i < 100 && !runner.Seen; i++) await Task.Delay(100);
                else if (s == "state") Store.Log("state: overlay=" + over.Open + " live=" + over.Live + " lounge=" + front + " running=" + (runner.Current == null ? "none" : runner.Current.Title) + " look=" + Look.Now.Name + " paused=" + Pause.On + " " + Pause.Why);
                else if (s.StartsWith("type:")) page[tab].Typed(s.Substring(5));
                else if (s == "pad") SetMode(true); else if (s == "Home") HomeButton();
                else if (s == "steamnews") { playingSince = 0; SteamNews(runner.Current); await Task.Delay(500); }
                else if (s.StartsWith("rakey:")) fakeKey = s.Substring(6);
                else if (s == "ranews") { playingSince = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 600; retroPolled = 0; retroRest = DateTime.MinValue; RetroNews(runner.Current, true); while (retroAsking) await Task.Delay(20); }
                else if (s == "raload") { RetroStart(runner.Current); while (retroLoads > 0) await Task.Delay(20); }
                else if (s.StartsWith("gm:")) GameMenu(All.First(g => g.Rom != null && g.Rom.IndexOf(s.Substring(3), StringComparison.OrdinalIgnoreCase) >= 0));
                else if (s.StartsWith("sbi:")) { var v = s.Split('|'); var g = All.First(x => x.Rom != null && x.Rom.IndexOf(v[1], StringComparison.OrdinalIgnoreCase) >= 0); ProtectWith(g, Protected.Discs(g)[0], v[0].Substring(4)); }
                else if (s == "raidle") { while (retroBusy || surveying || retroLoads > 0) await Task.Delay(20); }
                else if (s.StartsWith("steamwatch:")) for (int i = int.Parse(s.Substring(11)); i > 0; i--) { SteamNews(runner.Current); await Task.Delay(1000); }
                else if (s.StartsWith("padnews:")) { var v = s.Split(':'); PadNews(v[1] == "1", int.Parse(v[2])); }
                else if (s.StartsWith("toast:")) { var v = s.Split(':'); Heard(new Toasts.Item { Key = v[1], App = v[2], Title = v[3], Text = v[4] }); }
                else if (s == "next") Notices.Skip();
                else if (s == "live") Notices.Test = false; else if (s == "cards") Store.Log("cards: " + Notices.All.Count + ", new " + Notices.Unseen + ", showing " + Notices.Showing);
                else if (s == "newer") LookForUpdate();
                else if (s == "renewed") { for (int i = 0; i < 1200 && Renew.Busy; i++) await Task.Delay(50); await Task.Delay(300); Store.Log("renewed: " + Renew.Mine + " found " + (Newer ?? "nothing") + ", " + toastText.Text); }
                else if (s == "told") Store.Log("told: " + toastText.Text + " " + toast.Opacity.ToString("0.0"));
                else if (s.StartsWith("say:")) Notices.Post(new Notice { Kind = Alert.Lounge, Icon = "\uE73E", Title = s.Substring(4), Brief = true, Game = s.EndsWith("resumed") ? runner.Current : null });
                else if (s.StartsWith("nshot:")) { await Task.Delay(250); var v = Notices.View; if (v == null) Store.Log("no card"); else { v.UpdateLayout(); var r = new RenderTargetBitmap(1000, 190, 96, 96, PixelFormats.Pbgra32); r.Render(v); var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(r)); using (var f = File.Create(Path.Combine(dir, s.Substring(6) + ".png"))) enc.Save(f); } }
                else if (s.StartsWith("choose:")) menu.Pick(s.Substring(7));
                else if (s.StartsWith("note:")) Store.Log(s.Substring(5) + ": " + string.Join(", ", All.GroupBy(g => g.Platform).Select(x => x.Key + " " + x.Count())));
                else if (s == "keyboard") { var k = OwnedWindows.Count + Application.Current.Windows.Count; Store.Log("windows " + k + ", naming " + naming.Open); }
                else if (s.StartsWith("list:")) OpenList(s.Substring(5));
                else if (s.StartsWith("gamesaves:")) OpenSaves(null, All.First(g => Player.Can(g) && g.Rom.IndexOf(s.Substring(10), StringComparison.OrdinalIgnoreCase) >= 0));
                else if (s.StartsWith("saves:")) OpenSaves(s.Length > 6 ? s.Substring(6) : null);
                else if (s.StartsWith("pick:")) { menu.CloseAll(); Picked(s.Substring(5)); }
                else if (s.StartsWith("press:")) { var c = pads.Catch; if (c == null) throw new ArgumentException("nothing waits for a button"); pads.Catch = null; c(s.Substring(6)); }
                else if (s.StartsWith("name:")) naming.Set(s.Substring(5));
                else if (s.StartsWith("find:")) { reveal = All.First(g => g.Title == s.Substring(5) || g.Id == s.Substring(5)).Id; Rescan(false); while (scanning) await Task.Delay(30); }
                else if (s == "scanned") while (scanning) await Task.Delay(30);
                else if (s.StartsWith("night:")) { var v = s.Split(':'); Store.Log(await Task.Run(() => Night.Save(Path.Combine(dir, "night" + v[2] + ".wav"), int.Parse(v[1]), int.Parse(v[2])))); }
                else if (s == "hear") { Sound.Mute = false; Hear(); } else if (s == "hush") { Sound.Mute = true; Night.Play(false); } else if (s == "heard") Store.Log("night: " + Night.Played + " buffers played");
                else if (s.StartsWith("slow:")) Clock.Slow = int.Parse(s.Substring(5));
                else if (s.StartsWith("culture:")) Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo(s.Substring(8));
                else if (s.StartsWith("time:")) { Clock.Fixed = DateTime.Today.Add(TimeSpan.Parse(s.Substring(5).Replace('.', ':'))); clock.Refresh(); }
                else if (s == "fetched") while (GamesDb.Busy || AntiCheat.Busy) await Task.Delay(300);
                else if (s.StartsWith("keys:")) { var v = (FrameworkElement)panel.Keys.Content; var r = new RenderTargetBitmap((int)(v.ActualWidth * v.LayoutTransform.Value.M11) + 40, (int)(v.ActualHeight * v.LayoutTransform.Value.M22) + 40, 96, 96, PixelFormats.Pbgra32); r.Render(v); var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(r)); using (var f = File.Create(Path.Combine(dir, s.Substring(5) + ".png"))) enc.Save(f); }
                else if (s.StartsWith("stick:")) { var v = s.Split(':'); float x, y; PadReader.Ease(int.Parse(v[1]), int.Parse(v[2]), out x, out y); testStick = new Vector(x, y); if (x != 0 || y != 0) Stick(); }
                else if (s == "real") runner.DryRun = false;
                else if (s == "focus") { bool was = front, ok = Native.Focus(handle); await Task.Delay(200); Store.Log("focus: before=" + was + " returned=" + ok + " active=" + front); }
                else if (s.StartsWith("opt:")) { var o = s.Substring(4).Split(new[] { '=' }, 2); var n = Player.Now; var c = n.core.Choices.First(x => x.Key == o[0]); Player.Own(n.Game, c, o[1] == "" ? null : o[1]); }
                else if (s.StartsWith("wait:")) await Task.Delay(int.Parse(s.Substring(5)));
                else if (s.StartsWith("pad:")) FromPad((Act)Enum.Parse(typeof(Act), s.Substring(4)));
                else Handle((Act)Enum.Parse(typeof(Act), s));
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
            }
        }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] a)
        {
            if (a.Length == 1 && a[0] == "--ready") return Renew.Ready;      // the trial start of a new version, see Renew.Check
            Func<string, string> arg = n => { int i = Array.IndexOf(a, n); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; };
            if (arg("--data") != null) Store.DataDir = Path.GetFullPath(arg("--data"));
            if (arg("--pictures") != null) MyArt.Folders = new List<string> { arg("--pictures") };   // tests only
            if (arg("--config") != null) Store.ConfigFile = Path.GetFullPath(arg("--config"));       // tests only
            MainWindow.Big = Array.IndexOf(a, "--big") >= 0;
            if (arg("--screen") != null) Scanlines.As = arg("--screen").Split('x').Select(int.Parse).ToArray();     // tests only
            MainWindow.OnScreen = Array.IndexOf(a, "--onscreen") >= 0;
            if (arg("--test") != null) DiscordPanel.App = arg("--discordapp");
            if (arg("--test") != null) Discord.Pipe = arg("--discord");             // a test never touches the real Discord
            if (arg("--cores") != null && arg("--cores").StartsWith("http://localhost:")) Cores.Server = arg("--cores");   // tests only
            if (arg("--updates") != null && arg("--updates").StartsWith("http://localhost:")) Renew.Server = arg("--updates");   // tests only
            if (arg("--retro") != null && arg("--retro").StartsWith("http://localhost:")) Retro.Server = Retro.Media = arg("--retro");   // tests only
            if (arg("--test") != null && arg("--config") != null) Store.ConfigFile = arg("--config");
            if (arg("--steam") != null) SteamMedals.Root = arg("--steam");           // tests only
            if (arg("--shots") != null) Shots.Root = arg("--shots");                 // tests only
            if (arg("--anticheat") != null && arg("--anticheat").StartsWith("http://localhost:")) AntiCheat.Source = arg("--anticheat");   // tests only
            if (arg("--gamesdb") != null && arg("--gamesdb").StartsWith("http://localhost:")) GamesDb.Server = arg("--gamesdb");   // tests only
            Store.Load();
            if (arg("--list") != null)
            {
                var sw = Stopwatch.StartNew(); var games = Library.Scan();
                File.WriteAllLines(arg("--list"), new[] { games.Count + " games in " + sw.ElapsedMilliseconds + " ms" }.Concat(games.Select(g => string.Join(" | ", g.Platform, g.Title, g.Minutes + "m", g.LastPlayed, g.Cover ?? "NO COVER", g.Target + " " + g.Args, string.Join(";", g.Dirs)))));
                return 0;
            }
            if (arg("--fell") != null) { int old, i = Array.IndexOf(a, "--fell"); if (int.TryParse(a[i + 1], out old)) try { Process.GetProcessById(old).WaitForExit(10000); } catch (ArgumentException) { } if (i + 2 < a.Length) MainWindow.Fell = a[i + 2]; }     // see Core.GaveUp
            string script = arg("--test"); bool first; Mutex mutex = null; EventWaitHandle wake = null;
            if (script == null)
            {
                mutex = new Mutex(true, "Lounge.SingleInstance", out first);
                wake = new EventWaitHandle(false, EventResetMode.AutoReset, "Lounge.Wake");
                if (!first) { wake.Set(); return 0; }   // the running copy brings itself to the front
            }
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose }; int code = 0;
            app.DispatcherUnhandledException += (s, e) => { Store.Log("Error: " + e.Exception); e.Handled = script == null; };
            var w = new MainWindow(script != null);
            if (script != null) w.Loaded += async (s, e) => { try { await w.Script(script, arg("--out")); } catch (Exception x) { Store.Log("Test: " + x); code = 1; } w.Close(); };
            if (wake != null) new Thread(() => { while (wake.WaitOne()) w.Dispatcher.BeginInvoke((Action)w.ToFront); }) { IsBackground = true, Name = "wake" }.Start();
            app.Run(w); if (Core.Broken) { if (mutex != null) mutex.Dispose(); Process.GetCurrentProcess().Kill(); } GC.KeepAlive(mutex); return code;
        }
    }
}
