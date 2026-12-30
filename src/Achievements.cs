using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace Lounge
{
    class Medal
    {
        public string Id, Name, Text, Icon = "\uE735", Picture, Badge, Extra; public int Tier; public long Have, Need = 1, When; public bool Got, Hidden;
        public string Progress { get { return Need <= 1 ? "" : Math.Min(Have, Need).ToString("N0") + " of " + Need.ToString("N0"); } }
        public string Date { get { return !Got ? "" : When == 0 ? "Unlocked" : DateTimeOffset.FromUnixTimeSeconds(When).LocalDateTime.ToString("d MMM yyyy"); } }
    }

    class SteamGame { public string App, Name, Console; public int Have, Most; public long Seen; public List<Medal> Medals = new List<Medal>(); public int Got { get { return Medals.Count(m => m.Got); } } public long Last { get { return Medals.Count == 0 ? 0 : Medals.Max(m => m.When); } } }

    // Steam's achievements, from the files Steam keeps on this PC. Read only; nothing is asked of Steam or the network.
    static class SteamMedals
    {
        public static string Root;                               // tests use their own folder
        class Held { public long Stamp; public SteamGame Game; } static readonly Dictionary<string, Held> cache = new Dictionary<string, Held>(); static readonly object gate = new object(); static Dictionary<string, string> names;
        static string Dir { get { if (Root == null) using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")) Root = k == null ? "" : ((k.GetValue("SteamPath") as string) ?? "").Replace('/', '\\'); return Root == "" ? null : Path.Combine(Root, @"appcache\stats"); } }

        // The files of the account that is signed in, else of the one used last.
        static List<string> Files()
        {
            try
            {
                if (Dir == null || !Directory.Exists(Dir)) return new List<string>(); var all = new DirectoryInfo(Dir).GetFiles("UserGameStats_*_*.bin"); if (all.Length == 0) return new List<string>(); Func<FileInfo, string> who = f => f.Name.Split('_')[1];
                string me = null; using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\ActiveProcess")) { object v = k == null ? null : k.GetValue("ActiveUser"); if (v is int && (int)v != 0) me = ((uint)(int)v).ToString(); }
                if (me == null || !all.Any(f => who(f) == me)) me = who(all.OrderByDescending(f => f.LastWriteTimeUtc).First()); return all.Where(f => who(f) == me).Select(f => f.FullName).ToList();
            }
            catch (Exception e) { Store.Log("Steam achievements: " + e.Message); return new List<string>(); }
        }
        static string AppOf(string file) { return Path.GetFileNameWithoutExtension(file).Split('_')[2]; }
        public static List<SteamGame> All(List<Game> games) { return Files().Select(f => Load(f, games)).Where(g => g != null && g.Medals.Count > 0).ToList(); }
        public static SteamGame Of(Game g) { if (g == null || g.SteamId == null) return null; var f = Files().FirstOrDefault(x => AppOf(x) == g.SteamId); var s = f == null ? null : Load(f, new List<Game> { g }); return s == null || s.Medals.Count == 0 ? null : s; }

        static SteamGame Load(string file, List<Game> games)
        {
            string app = AppOf(file), plan = Path.Combine(Path.GetDirectoryName(file), "UserGameStatsSchema_" + app + ".bin");
            lock (gate)
                try
                {
                    if (!File.Exists(plan)) return null; long stamp = File.GetLastWriteTimeUtc(file).Ticks ^ File.GetLastWriteTimeUtc(plan).Ticks; Held h; if (!cache.TryGetValue(app, out h) || h.Stamp != stamp) cache[app] = h = new Held { Stamp = stamp, Game = Parse(app, plan, file) };
                    var mine = games == null ? null : games.FirstOrDefault(g => g.SteamId == app); if (mine != null) h.Game.Name = mine.Title; return h.Game;
                }
                catch (Exception e) { if (!cache.ContainsKey(app)) Store.Log("Steam achievements of " + app + ": " + e.Message); return cache.ContainsKey(app) ? cache[app].Game : null; }     // Steam may be writing it just now
        }
        static SteamGame Parse(string app, string plan, string file)
        {
            var p = Sub(Read(plan), app); var g = new SteamGame { App = app, Name = Title(app, Str(p, "gamename")) }; var user = Sub(Read(file), "cache"); var stats = Sub(p, "stats"); if (stats == null) return g;
            foreach (var s in stats)
            {
                var bits = Sub(s.Value as Dictionary<string, object>, "bits"); if (bits == null) continue; var mine = Sub(user, s.Key); object raw; long data = mine != null && mine.TryGetValue("data", out raw) && raw is long ? (long)raw : 0; var times = Sub(mine, "AchievementTimes");
                foreach (var b in bits)
                {
                    int n; var a = b.Value as Dictionary<string, object>; if (a == null || !int.TryParse(b.Key, out n) || n > 31) continue; var show = Sub(a, "display"); object t; bool got = (data >> n & 1) != 0;
                    g.Medals.Add(new Medal { Id = app + ":" + s.Key + ":" + b.Key, Name = Words(show, "name") ?? Str(a, "name") ?? "Achievement", Text = Words(show, "desc") ?? "", Hidden = Str(show, "hidden") == "1", Got = got, Icon = "\uE7C1", When = got && times != null && times.TryGetValue(b.Key, out t) && t is long ? (long)t : 0 });
                }
            }
            return g;
        }
        // Games that are not installed have no title in Lounge. Playnite may know them; some makers never named theirs.
        static string Title(string app, string own)
        {
            if (names == null) { names = new Dictionary<string, string>(); try { foreach (var e in (Store.Read<Dictionary<string, List<Playnite.Entry>>>("playnite.json") ?? new Dictionary<string, List<Playnite.Entry>>()).Values.SelectMany(x => x)) if (!string.IsNullOrEmpty(e.GameId) && e.Rom == null) names[e.GameId] = e.Name; } catch (Exception) { } }
            string s; return names.TryGetValue(app, out s) ? s : string.IsNullOrEmpty(own) || own.StartsWith("ValveTestApp") ? "Steam game " + app : own;
        }
        static string Words(Dictionary<string, object> d, string key) { if (d == null || !d.ContainsKey(key)) return null; var many = d[key] as Dictionary<string, object>; string s = many == null ? d[key] as string : Str(many, "english") ?? many.Values.OfType<string>().FirstOrDefault(); return string.IsNullOrWhiteSpace(s) ? null : s.Trim(); }
        static string Str(Dictionary<string, object> d, string key) { object o; return d != null && d.TryGetValue(key, out o) && !(o is Dictionary<string, object>) ? o.ToString() : null; }
        static Dictionary<string, object> Sub(Dictionary<string, object> d, string key) { object o; return d != null && d.TryGetValue(key, out o) ? o as Dictionary<string, object> : null; }

        // Valve's binary key-value format: a type byte, a name, a value.
        static Dictionary<string, object> Read(string file) { byte[] b; using (var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { b = new byte[f.Length]; int n = 0, k; while (n < b.Length && (k = f.Read(b, n, b.Length - n)) > 0) n += k; } int i = 0; return Block(b, ref i, 0); }
        static Dictionary<string, object> Block(byte[] b, ref int i, int deep)
        {
            var d = new Dictionary<string, object>(); if (deep > 20) throw new InvalidDataException("too deep");
            while (i < b.Length)
            {
                byte t = b[i++]; if (t == 8) return d; string key = Text(b, ref i);
                switch (t)
                {
                    case 0: d[key] = Block(b, ref i, deep + 1); break; case 1: d[key] = Text(b, ref i); break;
                    case 2: case 3: case 4: case 6: d[key] = (long)BitConverter.ToInt32(b, i); i += 4; break; case 7: case 10: d[key] = BitConverter.ToInt64(b, i); i += 8; break;
                    default: throw new InvalidDataException("kind " + t);
                }
            }
            return d;
        }
        static string Text(byte[] b, ref int i) { int from = i; while (b[i] != 0) i++; return Encoding.UTF8.GetString(b, from, i++ - from); }
    }

    // The achievements of every Steam game and of the old games on RetroAchievements.
    class AchievementsPage : Page
    {
        class Source { public string Name, Value; public List<Medal> Medals; public string App, Console; public int Retro; public long Last; }
        const int Lines = 12, Cards = 7; readonly TextBlock head = Ui.Head("Achievements", 50), sub = Ui.T("", 24, Ui.Dim), place = Ui.T("", 24, Ui.Dim), about = Ui.T("", 24, Ui.Body); readonly StackPanel left = new StackPanel(), right = new StackPanel(); readonly Grid one, two; readonly List<Capsule> rows = new List<Capsule>();
        static readonly string[] Groups = { "PC games", "Console games" }; int group; string only;       // only: the one console that is shown, null for all
        List<KeyValuePair<string, int>> consoles = new List<KeyValuePair<string, int>>(); readonly StackPanel tabs = new StackPanel { Orientation = Orientation.Horizontal };
        List<Source> all = new List<Source>(); int index, top, at, first; bool inside; public string Want;       // Want: the game to open with
        readonly System.Windows.Threading.DispatcherTimer dwell = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; int asking; readonly HashSet<int> failed = new HashSet<int>(); bool badges;

        public AchievementsPage(MainWindow h) : base(h)
        {
            Children.Add(Ui.Place(head, 236, 56, 420)); sub.VerticalAlignment = VerticalAlignment.Center; sub.Margin = new Thickness(16, 0, 0, 0); var line = new StackPanel { Orientation = Orientation.Horizontal }; line.Children.Add(tabs); line.Children.Add(sub); Children.Add(Ui.Place(line, 236, 134, 90)); left.Margin = new Thickness(24, 27, 24, 27); one = Ui.Panel(left); one.Width = 640; one.Height = 726; Children.Add(Ui.Place(one, 90, 212, 0, 0, HorizontalAlignment.Left));
            right.Margin = new Thickness(28, 27, 28, 27); two = Ui.Panel(right); two.Height = 726; Children.Add(Ui.Place(two, 754, 212, 90)); Children.Add(Ui.Place(place, 108, 962, 0, 0, HorizontalAlignment.Left));
            dwell.Tick += (s, e) => { dwell.Stop(); Look2(); };
            for (int i = 0; i < Lines; i++) { int n = i; var c = new Capsule(56, 25, true); rows.Add(c); left.Children.Add(c); c.MouseLeftButtonUp += (s, e) => { if (top + n < all.Count) { inside = false; index = top + n; at = first = 0; Sound.Move(); Fill(); } }; }
        }
        public override string[] Hints { get { return inside ? new[] { "Left|Games", "Back|Back" } : all.Count == 0 ? new[] { "PrevFilter+NextFilter|PC or consoles", "Back|Back" } : group == 1 && consoles.Count > 1 ? new[] { "Right|Look closer", "Options|Choose console", "PrevFilter+NextFilter|PC or consoles", "Back|Back" } : new[] { "Right|Look closer", "PrevFilter+NextFilter|PC or consoles", "Back|Back" }; } }
        public override void Reload() { if (IsVisible) { Gather(); Fill(); } }
        public override void Entered() { inside = false; at = first = 0; only = null; failed.Clear(); if (Want != null) group = Want.StartsWith("ra:") ? 1 : 0; Gather(); if (all.Count == 0 && Want == null) { group = 1 - group; Gather(); if (all.Count == 0) { group = 0; Gather(); } } Host.RetroSync(); Host.RetroSurvey(); if (Want != null) { index = Math.Max(0, all.FindIndex(s => s.App == Want)); Want = null; } Fill(); }
        public override void Arrive() { Ui.SlideIn(head, -80, 320, 120); Ui.SlideIn(tabs, -80, 320, 160); Ui.SlideIn(sub, -80, 320, 190); Ui.Unfold(one, 300, 100); Ui.Unfold(two, 300, 190); }
        void Gather()
        {
            string keep = index < all.Count ? all[index].App ?? "" : ""; var old = group == 1 ? Retro.Known(Host.Shown()) : new List<SteamGame>(); consoles = Consoles.All.Select(k => k.Name).Where(k => old.Any(g => g.Console == k)).Select(k => new KeyValuePair<string, int>(k, old.Count(g => g.Console == k))).ToList(); if (only != null) old = old.Where(g => g.Console == only).ToList(); var steam = group == 0 ? SteamMedals.All(Host.All) : new List<SteamGame>();
            Func<IEnumerable<Medal>, List<Medal>> sort = l => l.OrderByDescending(m => m.Got).ThenByDescending(m => m.When).ThenByDescending(m => m.Got ? 0 : (double)m.Have / m.Need).ToList();
            all = new List<Source>(); Func<int, int, string> count = (a, b) => b == 0 ? "" : a >= b ? "All " + a : a + " of " + b;
            all.AddRange((group == 0 ? steam.Select(g => new Source { Name = g.Name, App = g.App, Value = count(g.Got, g.Medals.Count), Medals = sort(g.Medals), Last = g.Last }) : old.Select(g => new Source { Name = g.Name, App = g.App, Value = count(g.Have, g.Most), Medals = sort(g.Medals), Last = g.Seen, Console = g.Console, Retro = int.Parse(g.App.Substring(3)) })).OrderByDescending(s => s.Last).ThenBy(s => s.Name));
            index = Math.Max(0, all.FindIndex(s => (s.App ?? "") == keep)); if (all.Count == 0 || all[index].Medals.Count == 0) inside = false; int won = group == 0 ? steam.Count(g => g.Got > 0) : old.Count(g => g.Have > 0), got = group == 0 ? steam.Sum(g => g.Got) : old.Sum(g => g.Have); sub.Text = all.Count == 0 ? "" : got.ToString("N0") + " earned in " + won + " of " + all.Count + (all.Count == 1 ? " game" : " games") + (group == 1 && Host.Survey != "" ? ", " + Host.Survey : ""); Tabs();
        }
        void Tabs()
        {
            tabs.Children.Clear(); for (int i = 0; i < Groups.Length; i++) { int n = i; bool on = i == group; var b = new Border { Child = Ui.T(Groups[i], 21, on ? Ui.Ink : Ui.Dim, on), CornerRadius = new CornerRadius(19 * Look.Now.Round), Height = 38, Padding = new Thickness(18, 6, 18, 0), Background = on ? Ui.Lit : Ui.Glass, Margin = new Thickness(0, 0, 8, 0), Cursor = Cursors.Hand }; b.MouseLeftButtonUp += (o, e) => { if (group != n) Switch(); }; tabs.Children.Add(b); }
            if (group == 0 || consoles.Count < 2) return; var pick = new Border { Child = Ui.T(only ?? "All consoles", 21, only == null ? Ui.Dim : Ui.Bright, only != null), CornerRadius = new CornerRadius(19 * Look.Now.Round), Height = 38, Padding = new Thickness(18, 6, 18, 0), Background = Ui.Glass, BorderBrush = Ui.Edge, BorderThickness = new Thickness(1.5), Margin = new Thickness(16, 0, 8, 0), Cursor = Cursors.Hand }; pick.MouseLeftButtonUp += (o, e) => Choose(); tabs.Children.Add(pick);
        }
        void Choose() { Sound.Ok(); Host.PickOne("Show", new[] { new KeyValuePair<string, int>("All consoles", consoles.Sum(k => k.Value)) }.Concat(consoles).ToList(), only ?? "All consoles", s => Only(s == "All consoles" ? null : s)); }
        void Only(string console) { only = console; inside = false; index = top = at = first = 0; all = new List<Source>(); Gather(); Fill(); }
        void Switch() { group = 1 - group; only = null; inside = false; index = top = at = first = 0; all = new List<Source>(); Sound.Move(); Gather(); Fill(); }
        void Fill()
        {
            if (all.Count == 0)
            {
                foreach (var c in rows) c.Visibility = Visibility.Hidden; right.Children.Clear(); place.Text = ""; dwell.Stop(); var none = Ui.T(group == 0 ? "No achievements yet. Steam games you have played show up here." : Retro.Ready ? "None of your console games is known to have achievements yet." : "Console games show up here once RetroAchievements is set up under Settings, Accounts.", 26, Ui.Dim); none.TextWrapping = TextWrapping.Wrap; none.Margin = new Thickness(24, 24, 24, 0); right.Children.Add(none); Host.ShowHints(); return;
            }
            top = Math.Max(0, Math.Min(top, all.Count - Lines)); if (index < top) top = index; if (index >= top + Lines) top = index - Lines + 1;
            for (int i = 0; i < Lines; i++) { var c = rows[i]; c.Visibility = top + i < all.Count ? Visibility.Visible : Visibility.Hidden; if (top + i >= all.Count) continue; c.Corners(); c.Set(all[top + i].Name, all[top + i].Value); c.Light(top + i == index); c.Opacity = inside && top + i == index ? .6 : 1; }
            var l = all[index].Medals; at = Math.Max(0, Math.Min(at, l.Count - 1)); if (at < first) first = at; if (at >= first + Cards) first = at - Cards + 1; right.Children.Clear();
            for (int i = first; i < Math.Min(l.Count, first + Cards); i++) right.Children.Add(Card(l[i], inside && i == at, i)); place.Text = inside ? at + 1 + " of " + l.Count : index + 1 + " of " + all.Count + (all[index].Console == null ? "" : ", " + all[index].Console);
            if (l.Count == 0) { var t = Ui.T(failed.Contains(all[index].Retro) ? "RetroAchievements did not answer. Try again later." : "Asking RetroAchievements", 26, Ui.Dim); t.Margin = new Thickness(24, 24, 0, 0); right.Children.Add(t); } dwell.Stop(); dwell.Start(); Host.ShowHints();
        }
        // What is missing for the game that is looked at is fetched once the list has come to rest.
        void Look2()
        {
            if (!IsVisible || index >= all.Count || all[index].Retro == 0) return; var s = all[index]; int id = s.Retro;
            if (Retro.Stale(id)) { if (asking != 0 || failed.Contains(id)) return; asking = id; System.Threading.Tasks.Task.Run(() => Retro.Detail(id)).ContinueWith(t => Host.Post(() => { asking = 0; if (t.IsFaulted) { failed.Add(id); Store.Log("RetroAchievements: " + (t.Exception.GetBaseException() is Retro.Failure ? t.Exception.GetBaseException().Message : t.Exception.GetBaseException().ToString())); } Reload(); })); return; }
            var want = s.Medals.Skip(first).Take(Cards).Select(m => m.Badge).Where(b => Retro.Badge(b) == null).ToList(); if (want.Count == 0 || badges) return; badges = true;
            System.Threading.Tasks.Task.Run(() => Retro.Fetch(want)).ContinueWith(t => Host.Post(() => { badges = false; if (!t.IsFaulted && t.Result && IsVisible) Fill(); }));
        }
        FrameworkElement Card(Medal m, bool lit, int n)
        {
            var d = new DockPanel { Margin = new Thickness(12, 0, 24, 0), LastChildFill = true }; var gem = Medallion.Make(74, m.Icon, m.Tier, m.Got, Look.Now, m.Picture, Retro.Badge(m.Badge)); gem.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(gem, Dock.Left); d.Children.Add(gem); Brush strong = lit ? Ui.Ink : m.Got ? Ui.Bright : Ui.Dim, soft = lit ? Ui.Ink : m.Got ? Ui.Body : Ui.Dim; bool secret = m.Hidden && !m.Got;
            var side = Ui.T(m.Got ? m.Date : m.Extra ?? m.Progress, 21, soft); side.VerticalAlignment = VerticalAlignment.Center; side.Margin = new Thickness(20, 0, 0, 0); DockPanel.SetDock(side, Dock.Right); d.Children.Add(side);
            var w = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(20, 0, 0, 0) }; w.Children.Add(Ui.T(secret ? "Secret achievement" : m.Name, 26, strong, true)); string s = secret ? "Keep playing to find out" : m.Text; if (s != "") w.Children.Add(Ui.T(s, 21, soft));
            if (!m.Got && m.Need > 1) { var bar = new Grid { Height = 6, Width = 420, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0) }; bar.Children.Add(new Border { Background = Ui.Hair, CornerRadius = new CornerRadius(3) }); if (m.Have > 0) bar.Children.Add(new Border { Background = lit ? Ui.Ink : Ui.Lit, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(6, 420.0 * Math.Min(m.Have, m.Need) / m.Need) }); w.Children.Add(bar); }
            d.Children.Add(w); var b = new Border { Height = 96, CornerRadius = new CornerRadius(48 * Look.Now.Round), Background = lit ? Ui.Lit : Brushes.Transparent, Child = d, Cursor = Cursors.Hand }; b.MouseLeftButtonUp += (o, e) => { inside = true; at = n; Sound.Move(); Fill(); }; return b;
        }
        public override void Do(Act a)
        {
            if (a == Act.PrevFilter || a == Act.NextFilter) { Switch(); return; } if (all.Count == 0) { if (a == Act.Back) { Sound.Back(); Host.Go(0); } return; } int n = inside ? all[index].Medals.Count : all.Count;
            if (a == Act.Up || a == Act.Down) { int d = a == Act.Up ? n - 1 : 1; if (inside) at = (at + d) % n; else { index = (index + d) % n; at = first = 0; } if (inside && at == 0) first = 0; Sound.Move(); Fill(); }
            else if (a == Act.PrevTab || a == Act.NextTab) { int d = (inside ? Cards : Lines) * (a == Act.PrevTab ? -1 : 1); if (inside) at = Math.Max(0, Math.Min(n - 1, at + d)); else { index = Math.Max(0, Math.Min(n - 1, index + d)); at = first = 0; } Sound.Move(); Fill(); }
            else if (a == Act.Options && !inside && group == 1 && consoles.Count > 1) Choose();
            else if (!inside && (a == Act.Right || a == Act.Accept)) { if (all[index].Medals.Count == 0) return; inside = true; Sound.Ok(); Fill(); } else if (inside && (a == Act.Left || a == Act.Back)) { inside = false; Sound.Back(); Fill(); }
            else if (a == Act.Back) { Sound.Back(); Host.Go(0); }
        }
    }
}
