using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace Lounge
{
    enum Alert { Medal, Message, App, Pad, Time, Lounge }
    class Notice { public Alert Kind; public string Title = "", Text = "", Icon = "\uE7E7", Picture, Badge, To = "", From = ""; public Game Game; public int Tier; public DateTime When = DateTime.Now; public bool Seen, Brief; }      // To: where choosing it leads. From: the program it came from. Brief: only matters at that moment, so it is a card and nothing more

    // Everything Lounge has to tell: shown one at a time as a card at the top of the screen, over a game too, and kept in a list, also after Lounge closes.
    static class Notices
    {
        public static readonly List<Notice> All = new List<Notice>(); public static int Unseen { get { return All.Count(n => !n.Seen); } } public static Func<Look> Worn = () => Look.Now; public static Func<double> Scale = () => 1; public static Action Changed; public static bool Test;
        static readonly List<Notice> wait = new List<Notice>(); static NoticeCard card; static bool busy; static int turn;
        public static FrameworkElement View { get { return card == null ? null : (FrameworkElement)card.Content; } }     // for tests

        public static void Post(Notice n, bool show = true)
        {
            if (!n.Brief && n.Kind != Alert.Pad && n.Kind != Alert.Time) { All.Insert(0, n); if (All.Count > Most) All.RemoveAt(Most); Tell(); } if (!show || !Store.Settings.Notices) return;
            wait.Add(n); if (!busy) Next();
        }
        // ---- the list on disk. What others wrote is left out of it unless that is wanted: then only who it came from is kept.
        const int Most = 100, Days = 30; public class Line { public int Kind, Tier; public string Title, Text, Icon, Picture, Badge, To, From; public long When; public bool Seen; } static bool due;
        public static void Load()
        {
            var l = Store.Read<List<Line>>("notices.json"); if (l == null) return; var old = DateTime.Now.AddDays(-Days); Version v;
            foreach (var x in l.Where(x => x != null && Enum.IsDefined(typeof(Alert), x.Kind)).Take(Most))
            {
                var n = new Notice { Kind = (Alert)x.Kind, Tier = Math.Max(0, Math.Min(4, x.Tier)), Title = x.Title ?? "", Text = x.Text ?? "", Icon = string.IsNullOrEmpty(x.Icon) ? "\uE7E7" : x.Icon, Picture = x.Picture, Badge = x.Badge, To = x.To ?? "", From = x.From ?? "", Seen = x.Seen, When = DateTimeOffset.FromUnixTimeSeconds(Math.Max(0, Math.Min(4102444800, x.When))).LocalDateTime };
                if (n.When < old || n.To == "medals" || n.To == "update" && Version.TryParse(n.From, out v) && v <= Renew.Mine) continue; All.Add(n);      // Lounge had achievements of its own once ("medals"); and an update that is there by now
            }
            if (Changed != null) Changed();
        }
        public static void Save()
        {
            due = false; bool words = Store.Settings.NewsText; Store.Write("notices.json", All.Select(n =>
            {
                bool other = !words && (n.Kind == Alert.Message || n.Kind == Alert.App); return new Line { Kind = (int)n.Kind, Tier = n.Tier, Title = other && n.Kind == Alert.App ? n.From == "" ? "A program" : n.From : n.Title, Text = !other ? n.Text : n.Kind == Alert.App ? "Notification" : "Message on Discord", Icon = n.Icon, Picture = n.Picture, Badge = n.Badge, To = n.To, From = n.From, When = new DateTimeOffset(n.When).ToUnixTimeSeconds(), Seen = n.Seen };
            }).ToList());
        }
        // Several at once are written once.
        static void Tell() { if (!due) { due = true; After(500, () => { if (due) Save(); }); } if (Changed != null) Changed(); }
        public static void Flush() { if (due) Save(); }
        public static void Rewrite() { Tell(); }
        public static void Read() { bool any = Unseen > 0; foreach (var n in All) n.Seen = true; if (any) Tell(); }
        public static void Drop(Notice n) { if (All.Remove(n)) Tell(); }
        public static void Clear() { All.Clear(); Tell(); }

        static void Next()
        {
            if (wait.Count == 0) { busy = false; if (card != null) card.Hide(); return; }
            busy = true; var n = wait[0]; var same = wait.Where(x => x.Kind == n.Kind).ToList();
            // A pile of the same kind becomes one card, so a busy chat does not talk over a game for minutes.
            if (same.Count > 3) { foreach (var x in same) wait.Remove(x); n = new Notice { Kind = n.Kind, Icon = n.Icon, Tier = same.Max(x => x.Tier), Title = same.Count + (n.Kind == Alert.Medal ? " achievements" : n.Kind == Alert.Message ? " new messages" : " notifications"), Text = string.Join(", ", same.Select(x => x.Title).Distinct().Take(4)) }; }
            else wait.RemoveAt(0);
            if (card == null) card = new NoticeCard(); int mine = ++turn; card.Tell(n, Worn(), Scale()); Bell.Ring(n.Kind, n.Tier);
            if (Test) return;                                    // tests take their picture, then ask for the next one
            After(n.Kind == Alert.Medal ? 6200 : 5200, () => { if (mine != turn) return; card.Fold(); After(420, () => { if (mine == turn) Next(); }); });
        }
        public static bool Showing { get { return card != null && card.IsVisible; } }
        public static void Skip() { Next(); }
        static void After(int ms, Action a) { var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (s, e) => { t.Stop(); a(); }; t.Start(); }
        public static string Ago(DateTime t) { var d = DateTime.Now - t; return d.TotalMinutes < 1 ? "Just now" : d.TotalMinutes < 60 ? (int)d.TotalMinutes + " min ago" : t.Date == DateTime.Today ? t.ToString("t") : (DateTime.Today - t.Date).TotalDays < 7 ? t.ToString("ddd") + " " + t.ToString("t") : t.ToString("d MMM"); }
    }

    // A jewel drops in and opens sideways into a capsule. It wears the colours of the console being played. Clicks go through it and it never takes the focus.
    class NoticeCard : Window
    {
        const double W = 1000, H = 190; readonly Grid root = new Grid { Width = W, Height = H }, row = new Grid { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Height = 124 };
        readonly Border body = new Border { Height = 96, VerticalAlignment = VerticalAlignment.Center, BorderThickness = new Thickness(3), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(44, 0, 0, 0), ClipToBounds = true }; readonly Grid gem = new Grid { Width = 116, Height = 116, HorizontalAlignment = HorizontalAlignment.Left, RenderTransformOrigin = new Point(.5, .5) };
        readonly ScaleTransform zoom = new ScaleTransform(); readonly RotateTransform spin = new RotateTransform(); readonly TextBlock title = Ui.T("", 28, Brushes.White, true), text = Ui.T("", 22, Brushes.White); const double Small = .3; readonly CaseView box = new CaseView { Bare = true, Shadow = false, LayoutTransform = new ScaleTransform(Small, Small) }; readonly Canvas shelf = new Canvas { Width = 116, Height = 116 };      // a message about a game shows its box in place of the jewel
        readonly StackPanel words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left }; double wide;

        public NoticeCard()
        {
            Title = "Lounge notification"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowActivated = false; ShowInTaskbar = false; IsHitTestVisible = false; WindowStartupLocation = WindowStartupLocation.Manual; UseLayoutRounding = true;
            title.HorizontalAlignment = text.HorizontalAlignment = HorizontalAlignment.Left; words.Margin = new Thickness(88, 0, 0, 2); words.Children.Add(title); words.Children.Add(text); body.Child = words; gem.RenderTransform = new TransformGroup { Children = { zoom, spin } }; row.Children.Add(body); row.Children.Add(gem); root.Children.Add(row); Content = root;
            Ui.At(box, 58 - 230 * Small, 58 - 240 * Small); shelf.Children.Add(box); SourceInitialized += (s, e) => Native.Ghost(new WindowInteropHelper(this).Handle);
        }
        public void Tell(Notice n, Look l, double scale)
        {
            title.Text = n.Title; text.Text = n.Text; text.Visibility = n.Text == "" ? Visibility.Collapsed : Visibility.Visible; title.FontFamily = new FontFamily(l.Font == "Bahnschrift" ? "Bahnschrift, Segoe UI" : l.Font); title.FontStyle = l.Slant ? FontStyles.Oblique : FontStyles.Normal; title.FontWeight = l.Font.StartsWith("Arial Black") || l.Font.StartsWith("Impact") ? FontWeights.Normal : FontWeights.Bold;
            title.Foreground = new SolidColorBrush(l.Bright); text.Foreground = new SolidColorBrush(l.Body); words.Width = double.NaN; title.FontSize = 28; title.MaxWidth = double.PositiveInfinity; title.Measure(new Size(9999, 200)); if (title.DesiredSize.Width > 690) title.FontSize = Math.Max(20, Math.Floor(28 * 690 / title.DesiredSize.Width * 2) / 2);      // a long name gets smaller letters before it is cut
            title.MaxWidth = text.MaxWidth = 690; words.Measure(new Size(2000, 200)); wide = Math.Max(300, Math.Min(690, Math.Max(title.DesiredSize.Width, text.DesiredSize.Width)) + 88 + 58); words.Width = wide - 6 - 88;
            Func<Color, Color> solid = c => Color.FromArgb(246, c.R, c.G, c.B); body.Background = new LinearGradientBrush(solid(l.Sheet1), solid(l.Sheet2), 90); body.BorderBrush = new LinearGradientBrush(l.Edge1, l.Edge2, 90); body.CornerRadius = new CornerRadius(6 + 42 * l.Round); row.Effect = new DropShadowEffect { Color = l.Light ? Colors.Black : l.Glow, BlurRadius = 34, ShadowDepth = 0, Opacity = l.Light ? .5 : .75 };
            gem.Children.Clear(); if (n.Game != null) { box.Show(n.Game); box.Enter(); gem.Children.Add(shelf); } else gem.Children.Add(Medallion.Make(116, n.Icon, n.Tier, true, l, n.Picture, Retro.Badge(n.Badge))); root.LayoutTransform = new ScaleTransform(scale, scale); Width = W * scale; Height = H * scale; var host = Application.Current.MainWindow; Left = host.Left + (host.Width - Width) / 2; Top = host.Top;
            if (!IsVisible) Show(); Native.Float(new WindowInteropHelper(this).Handle);
            Ui.From(row, OpacityProperty, 0, 1, 120); foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.From(zoom, p, .1, 1, 380); Ui.From(spin, RotateTransform.AngleProperty, n.Game != null ? 0 : -200, 0, 460);
            Ui.From(body, WidthProperty, 30, wide, 380, 330); Ui.From(words, OpacityProperty, 0, 1, 220, 560);
        }
        public void Fold() { Ui.To(words, OpacityProperty, 0, 110); Ui.To(body, WidthProperty, 30, 260); Ui.From(row, OpacityProperty, 1, 0, 150, 230); }
    }

    // The round badge of an achievement or a notification.
    static class Medallion
    {
        static readonly Color[] Metal = { default(Color), Color.FromRgb(196, 122, 62), Color.FromRgb(186, 194, 206), Color.FromRgb(240, 188, 52), Color.FromRgb(150, 220, 236) };
        static ImageSource Load(string file) { if (file == null) return null; try { var b = new System.Windows.Media.Imaging.BitmapImage(); b.BeginInit(); b.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; b.UriSource = new Uri(file); b.EndInit(); b.Freeze(); return b; } catch (Exception) { return null; } }
        public static FrameworkElement Make(double size, string icon, int tier, bool got, Look l, string picture = null, string file = null)
        {
            var g = new Grid { Width = size, Height = size }; Color c = !got ? Look.Mix(l.Dim, l.Sheet2, .55) : tier == 0 ? l.Accent : Metal[tier]; double rim = Math.Max(2, size * .045);
            var ring = new LinearGradientBrush(Look.Mix(c, Colors.White, got ? .7 : .1), Look.Mix(c, Colors.Black, .5), 60); var face = new RadialGradientBrush { GradientOrigin = new Point(.38, .22), Center = new Point(.5, .45), RadiusX = .62, RadiusY = .62 };
            if (got) { face.GradientStops.Add(new GradientStop(Look.Mix(c, Colors.White, .55), 0)); face.GradientStops.Add(new GradientStop(c, .5)); face.GradientStops.Add(new GradientStop(Look.Mix(c, Colors.Black, .45), 1)); }
            else { face.GradientStops.Add(new GradientStop(Look.Mix(l.Sheet1, l.Dim, .18), 0)); face.GradientStops.Add(new GradientStop(l.Sheet2, 1)); }
            g.Children.Add(new System.Windows.Shapes.Ellipse { Fill = face, Stroke = ring, StrokeThickness = rim }); if (got) g.Children.Add(new System.Windows.Shapes.Ellipse { Margin = new Thickness(size * .1), Stroke = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), StrokeThickness = Math.Max(1, size * .014) });
            var shot = Load(file); if (shot != null) g.Children.Add(new System.Windows.Shapes.Ellipse { Margin = new Thickness(rim), Fill = new ImageBrush(shot) { Stretch = Stretch.UniformToFill }, Opacity = got ? 1 : .28 });
            else if (picture != null) g.Children.Add(new Image { Source = Look.For(picture).Face(), Width = size * .7, Height = size * .7, Opacity = got ? 1 : .3 });
            else
            {
                bool dark = got && .3 * c.R + .59 * c.G + .11 * c.B > 110; var t = new TextBlock { Text = icon, FontFamily = Ui.Icons, FontSize = size * .42, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = new SolidColorBrush(!got ? Look.Mix(l.Dim, l.Sheet1, .25) : dark ? Look.Mix(c, Colors.Black, .82) : Colors.White) }; g.Children.Add(t);
            }
            return g;
        }
    }

    // The sound that comes with a card: small bells, or beeps for the 8-bit consoles.
    static class Bell
    {
        static readonly Dictionary<string, byte[]> made = new Dictionary<string, byte[]>();
        public static void Ring(Alert k, int tier)
        {
            if (Sound.Mute || !Store.Settings.NoticeSound) return; bool chip = Notices.Worn().Chip; string key = (k == Alert.Medal ? "medal" + Math.Min(tier, 4) : k == Alert.Message ? "message" : "plain") + chip; byte[] b;
            if (!made.TryGetValue(key, out b)) { made[key] = b = Wave(k, tier, chip); GCHandle.Alloc(b, GCHandleType.Pinned); } Native.PlaySound(b, IntPtr.Zero, 4 | 1 | 2);          // Windows reads it while it plays, so it must stay put
        }
        public static byte[] Wave(Alert k, int tier, bool chip)
        {
            double[] notes = k == Alert.Medal ? (tier >= 3 ? new[] { 523.3, 659.3, 784, 1046.5, 1318.5 } : new[] { 523.3, 784, 1046.5 }) : k == Alert.Message ? new[] { 784, 1174.7 } : new[] { 440, 587.3 }; const int rate = 44100; double step = k == Alert.Medal ? .095 : .12, tail = k == Alert.Medal ? 1.3 : .7; int n = (int)(rate * (notes.Length * step + tail)); var s = new double[n];
            for (int i = 0; i < notes.Length; i++)
            {
                double f = notes[i], hold = i == notes.Length - 1 ? tail : tail * .6; int at = (int)(i * step * rate);
                for (int j = 0; j < hold * rate && at + j < n; j++) { double t = j / (double)rate, e = Math.Min(1, t * 400) * Math.Exp(-t * (chip ? 7 : 5) / hold); s[at + j] += chip ? (Math.Sin(2 * Math.PI * f * t) > 0 ? .35 : -.35) * e : e * (Math.Sin(2 * Math.PI * f * t) + .35 * Math.Exp(-t * 9) * Math.Sin(2 * Math.PI * f * 2.76 * t) + .15 * Math.Exp(-t * 16) * Math.Sin(2 * Math.PI * f * 5.4 * t)); }
            }
            double top = s.Max(v => Math.Abs(v)), loud = chip ? .07 : .2; var m = new MemoryStream(); var w = new BinaryWriter(m); w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + n * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16); w.Write(Encoding.ASCII.GetBytes("data")); w.Write(n * 2);
            foreach (var v in s) w.Write((short)(v / top * loud * 32767)); return m.ToArray();
        }
    }

    // Notifications other programs give to Windows, read through Windows' own interface for it. Windows asks the user once and can be told to stop at any time.
    // Nothing is sent anywhere or dismissed, and what they say is only written to disk if the user wants that.
    static class Toasts
    {
        public class Item { public uint Id; public string App = "", Key = "", Title = "", Text = ""; public bool Discord { get { return Key.IndexOf("discord", StringComparison.OrdinalIgnoreCase) >= 0; } } }
        public static Action<Item> Came; static volatile bool running; static volatile string state = ""; public static string State { get { return state; } }      // "" when it works
        public static bool Wanted { get { return Store.Settings.Notices && (Store.Settings.DiscordNews > 0 || Store.Settings.AppNews); } }

        // Called on the UI thread, as the first time Windows shows a question.
        public static void Start()
        {
            if (running || !Wanted) return; running = true; try { Ask(); } catch (Exception e) { state = "Not on this Windows"; Store.Log("Notifications: " + e.Message); running = false; return; }
            new Thread(() => { try { Loop(); } catch (Exception e) { state = "Stopped"; Store.Log("Notifications: " + e.Message); } running = false; }) { IsBackground = true, Name = "toasts" }.Start();
        }
        [MethodImpl(MethodImplOptions.NoInlining)] static void Ask() { var l = UserNotificationListener.Current; if (l.GetAccessStatus() == UserNotificationListenerAccessStatus.Unspecified) { var ask = l.RequestAccessAsync(); } }
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Loop()
        {
            var l = UserNotificationListener.Current; HashSet<uint> seen = null; int slips = 0;
            while (Wanted)
            {
                Thread.Sleep(1500); if (l.GetAccessStatus() != UserNotificationListenerAccessStatus.Allowed) { state = "Windows does not allow it"; continue; } state = "";
                try
                {
                    var o = l.GetNotificationsAsync(NotificationKinds.Toast); for (int i = 0; i < 1000 && (int)o.Status == 0; i++) Thread.Sleep(5); if ((int)o.Status != 1) { if (++slips == 5) Store.Log("Notifications: Windows does not answer"); continue; }
                    var now = o.GetResults(); if (seen == null) { seen = new HashSet<uint>(now.Select(x => x.Id)); continue; }       // what was there before Lounge started is old news
                    foreach (var x in now.Where(x => !seen.Contains(x.Id)).OrderBy(x => x.CreationTime)) { seen.Add(x.Id); var t = Read(x); if (t != null && Came != null) Came(t); }
                    seen.IntersectWith(now.Select(x => x.Id)); slips = 0;
                }
                catch (Exception e) { if (++slips == 5) Store.Log("Notifications: " + e.Message); }
            }
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        static Item Read(UserNotification n)
        {
            var i = new Item { Id = n.Id }; try { i.Key = n.AppInfo.AppUserModelId; i.App = n.AppInfo.DisplayInfo.DisplayName; } catch (Exception) { }     // some programs have no name to give
            var b = n.Notification.Visual.GetBinding("ToastGeneric"); if (b == null) return null; var lines = b.GetTextElements().Select(t => (t.Text ?? "").Replace("\r", "").Replace('\n', ' ').Trim()).Where(t => t != "").ToList(); if (lines.Count == 0) return null;
            i.Title = lines[0]; i.Text = string.Join(" ", lines.Skip(1)); return i;
        }
    }
}
