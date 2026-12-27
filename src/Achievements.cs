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
        public string Id, Name, Text, Icon = "\uE735", Picture, Badge, Extra, Unit = ""; public int Tier; public long Have, Need = 1, When; public bool Got, Hidden;
        public int Points { get { return new[] { 0, 10, 25, 50, 100 }[Tier]; } }
        public string Progress { get { return Need <= 1 ? "" : Math.Min(Have, Need).ToString("N0") + " of " + Need.ToString("N0") + Unit; } }
        public string Date { get { return !Got ? "" : When == 0 ? "Unlocked" : DateTimeOffset.FromUnixTimeSeconds(When).LocalDateTime.ToString("d MMM yyyy"); } }
    }

    // Lounge's own achievements, worked out from the play history, the library and the shelves. Once earned they stay.
    static class Medals
    {
        static Dictionary<string, long> got; static readonly object gate = new object();
        static Dictionary<string, long> Kept { get { return got ?? (got = Store.Read<Dictionary<string, long>>("achievements.json") ?? new Dictionary<string, long>()); } }
        public static bool Fresh { get { lock (gate) return Kept.Count == 0; } }

        // "now" is the sitting that is going on, so an achievement can come up during the game.
        public static List<Medal> All(List<Game> games, Sitting now = null)
        {
            var log = History.All; if (now != null && now.Seconds >= 60) log.Add(now); Func<Sitting, DateTime> at = s => DateTimeOffset.FromUnixTimeSeconds(s.Start).LocalDateTime; Func<Sitting, DateTime> end = s => at(s).AddSeconds(s.Seconds);
            long hours = log.Sum(s => s.Seconds) / 3600, longest = log.Count == 0 ? 0 : log.Max(s => s.Seconds) / 3600; var titles = log.GroupBy(s => s.Id).ToList(); long most = titles.Count == 0 ? 0 : titles.Max(x => x.Sum(s => s.Seconds)) / 3600;
            var places = log.Select(s => s.Platform).Distinct().ToList(); int consoles = places.Count(p => Consoles.Of(p) != null); int run = 0, best = 0; var prev = DateTime.MinValue; foreach (var d in log.Select(s => at(s).Date).Distinct().OrderBy(d => d)) { run = d == prev.AddDays(1) ? run + 1 : 1; best = Math.Max(best, run); prev = d; }
            Func<string[], int> any = l => places.Any(p => l.Contains(p)) ? 1 : 0; int makers = any(new[] { "NES", "Super Nintendo", "Nintendo 64", "GameCube", "Wii", "Wii U", "Switch", "Game Boy", "Game Boy Color", "Game Boy Advance", "Nintendo DS", "Nintendo 3DS" }) + any(new[] { "Sega Genesis", "Sega CD", "Master System", "Game Gear", "Saturn", "Dreamcast" }) + any(new[] { "PlayStation", "PlayStation 2", "PlayStation 3", "PSP", "PS Vita" }) + any(new[] { "Xbox", "Xbox 360", "Xbox app" });
            int friday = log.Select(s => at(s).Date).Distinct().Count(d => (d.DayOfWeek == DayOfWeek.Saturday) && log.Any(s => at(s).Date == d.AddDays(1))); bool back = titles.Any(x => { var o = x.OrderBy(s => s.Start).ToList(); for (int i = 1; i < o.Count; i++) if (o[i].Start - o[i - 1].Start > 180L * 86400) return true; return false; });
            // Was the PC played on between these hours of some night or morning?
            Func<int, int, bool> between = (a, b) => log.Any(s => { for (var t = at(s); t <= end(s); t = t.AddMinutes(10)) if (t.Hour >= a && t.Hour < b) return true; return end(s).Hour >= a && end(s).Hour < b; });
            int shots = 0; try { if (Directory.Exists(Shots.Root)) shots = Directory.EnumerateFiles(Shots.Root, "*", SearchOption.AllDirectories).Count(f => MyArt.Types.Contains(Path.GetExtension(f).ToLowerInvariant())); } catch (Exception) { }
            int steam = SteamMedals.Total; var l1 = new List<Medal>(); Action<string, string, string, string, int, long, long, string> add = (id, name, text, icon, tier, have, need, unit) => l1.Add(new Medal { Id = id, Name = name, Text = text, Icon = icon, Tier = tier, Have = have, Need = need, Unit = unit }); Func<bool, long> yes = b => b ? 1 : 0;

            add("first", "Lights On", "Play your first game from Lounge", "\uE7FC", 1, titles.Count, 1, "");
            add("games5", "Taster", "Play 5 different games", "\uE8F1", 1, titles.Count, 5, " games"); add("games25", "Regular", "Play 25 different games", "\uE8F1", 2, titles.Count, 25, " games"); add("games100", "Connoisseur", "Play 100 different games", "\uE8F1", 4, titles.Count, 100, " games");
            add("hours10", "Settling In", "Play for 10 hours", "\uE823", 1, hours, 10, " hours"); add("hours50", "Part of the Furniture", "Play for 50 hours", "\uE823", 2, hours, 50, " hours"); add("hours200", "House Guest", "Play for 200 hours", "\uE823", 3, hours, 200, " hours"); add("hours1000", "The Landlord", "Play for 1,000 hours", "\uE823", 4, hours, 1000, " hours");
            add("sit3", "One More Level", "Play for 3 hours in one sitting", "\uE916", 1, longest, 3, " hours"); add("sit6", "Marathon", "Play for 6 hours in one sitting", "\uE916", 2, longest, 6, " hours");
            add("game10", "Faithful", "Give one game 10 hours", "\uEB51", 2, most, 10, " hours"); add("game50", "Devoted", "Give one game 50 hours", "\uEB51", 3, most, 50, " hours");
            add("days3", "Warming Up", "Play 3 days in a row", "\uECAD", 1, best, 3, " days"); add("days7", "On Fire", "Play 7 days in a row", "\uECAD", 2, best, 7, " days"); add("days30", "Eternal Flame", "Play 30 days in a row", "\uECAD", 4, best, 30, " days");
            add("night", "Night Owl", "Play between midnight and 4 in the morning", "\uE708", 1, yes(between(0, 4)), 1, ""); add("early", "Early Bird", "Play between 5 and 8 in the morning", "\uE706", 1, yes(between(5, 8)), 1, ""); add("weekend", "Weekender", "Play on a Saturday and the Sunday after it", "\uE787", 1, yes(friday > 0), 1, "");
            add("halloween", "Trick or Treat", "Play on 31 October", "\uE945", 2, yes(log.Any(s => at(s).Month == 10 && at(s).Day == 31)), 1, ""); add("newyear", "First of the Year", "Play on 1 January", "\uED55", 2, yes(log.Any(s => at(s).Month == 1 && at(s).Day == 1)), 1, "");
            add("consoles3", "Time Traveller", "Play on 3 consoles", "\uE81C", 1, consoles, 3, " consoles"); add("consoles6", "Museum Guide", "Play on 6 consoles", "\uE81C", 2, consoles, 6, " consoles"); add("consoles9", "Living History", "Play on 9 consoles", "\uE81C", 3, consoles, 9, " consoles"); add("makers", "Peace Treaty", "Play on a Nintendo, a Sega, a PlayStation and an Xbox", "\uE774", 3, makers, 4, " makers");
            add("return", "Long Time No See", "Go back to a game after half a year", "\uE805", 2, yes(back), 1, ""); add("save", "Safety Net", "Save a state from the overlay", "\uE74E", 1, yes(games.Any(g => g.State.Saved.Count > 0)), 1, "");
            add("shot1", "Say Cheese", "Take a picture of a game", "\uE722", 1, shots, 1, ""); add("shot25", "Photo Album", "Have 25 pictures", "\uE8B9", 2, shots, 25, " pictures"); add("fav10", "Favourites", "Mark 10 favourites", "\uE735", 1, games.Count(g => g.State.Fav), 10, " games");
            add("shelf", "Curator", "Fill a collection with 5 games", "\uE82D", 1, Shelves.All.Count == 0 ? 0 : Shelves.All.Max(s => s.Games.Count), 5, " games"); add("art", "Interior Designer", "Give a game a cover of your own", "\uE790", 1, yes(games.Any(g => MyArt.Has(g, false) || MyArt.Has(g, true))), 1, "");
            add("library100", "Full Shelves", "Have 100 games in Lounge", "\uE8F1", 1, games.Count, 100, " games"); add("library500", "Need More Shelves", "Have 500 games in Lounge", "\uE8F1", 3, games.Count, 500, " games");
            if (steam > 0) { add("steam100", "Trophy Hunter", "Unlock 100 Steam achievements", "\uE7C1", 2, steam, 100, ""); add("steam500", "Trophy Room", "Unlock 500 Steam achievements", "\uE7C1", 3, steam, 500, ""); add("perfect", "Nothing Left to Do", "Unlock every achievement of a Steam game", "\uE73E", 3, yes(SteamMedals.All(games).Any(g => g.Medals.Count > 0 && g.Got == g.Medals.Count)), 1, ""); }
            if (Retro.Ready) { int old = Retro.Total; add("retro25", "Old School", "Unlock 25 on RetroAchievements", "\uE81C", 2, old, 25, ""); add("retro250", "Old Master", "Unlock 250 on RetroAchievements", "\uE81C", 4, old, 250, ""); add("mastered", "Nothing Left to Prove", "Unlock everything in a game on RetroAchievements", "\uE73E", 4, yes(Retro.Mastered), 1, ""); }
            foreach (var k in Consoles.All.Where(k => games.Any(g => g.Platform == k.Name) || places.Contains(k.Name))) l1.Add(new Medal { Id = "on:" + k.Name, Name = k.Name + " Regular", Text = "Play " + k.Name + " games for 5 hours", Picture = k.Name, Tier = 2, Have = log.Where(s => s.Platform == k.Name).Sum(s => s.Seconds) / 3600, Need = 5, Unit = " hours" });
            lock (gate) foreach (var m in l1) { long t; if (Kept.TryGetValue(m.Id, out t)) { m.Got = true; m.When = t; m.Have = Math.Max(m.Have, m.Need); } }
            return l1;
        }
        // Keeps what has been earned since the last look, and returns it.
        public static List<Medal> Check(List<Game> games, Sitting now)
        {
            var fresh = All(games, now).Where(m => !m.Got && m.Have >= m.Need).ToList(); if (fresh.Count == 0) return fresh;
            lock (gate) { fresh.RemoveAll(m => Kept.ContainsKey(m.Id)); foreach (var m in fresh) { m.Got = true; m.When = DateTimeOffset.UtcNow.ToUnixTimeSeconds(); Kept[m.Id] = m.When; } if (fresh.Count > 0) Store.Write("achievements.json", Kept); } return fresh;
        }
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
        public static int Total { get { return Files().Select(f => Load(f, null)).Where(g => g != null).Sum(g => g.Got); } }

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

    // Lounge's achievements and those of every Steam game, side by side.
    class AchievementsPage : Page
    {
        class Source { public string Name, Value; public List<Medal> Medals; public string App, Console; public int Retro; public long Last; }
        const int Lines = 12, Cards = 7; readonly TextBlock head = Ui.Head("Achievements", 50), sub = Ui.T("", 24, Ui.Dim), place = Ui.T("", 24, Ui.Dim), about = Ui.T("", 24, Ui.Body); readonly StackPanel left = new StackPanel(), right = new StackPanel(); readonly Grid one, two; readonly List<Capsule> rows = new List<Capsule>();
        List<Source> all = new List<Source>(); int index, top, at, first; bool inside; public string Want;       // Want: the game to open with
        readonly System.Windows.Threading.DispatcherTimer dwell = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; int asking; readonly HashSet<int> failed = new HashSet<int>(); bool badges;

        public AchievementsPage(MainWindow h) : base(h)
        {
            Children.Add(Ui.Place(head, 236, 56, 420)); Children.Add(Ui.Place(sub, 238, 128, 420)); left.Margin = new Thickness(24, 27, 24, 27); one = Ui.Panel(left); one.Width = 640; one.Height = 726; Children.Add(Ui.Place(one, 90, 212, 0, 0, HorizontalAlignment.Left));
            right.Margin = new Thickness(28, 27, 28, 27); two = Ui.Panel(right); two.Height = 726; Children.Add(Ui.Place(two, 754, 212, 90)); Children.Add(Ui.Place(place, 108, 962, 0, 0, HorizontalAlignment.Left));
            dwell.Tick += (s, e) => { dwell.Stop(); Look2(); };
            for (int i = 0; i < Lines; i++) { int n = i; var c = new Capsule(56, 25, true); rows.Add(c); left.Children.Add(c); c.MouseLeftButtonUp += (s, e) => { if (top + n < all.Count) { inside = false; index = top + n; at = first = 0; Sound.Move(); Fill(); } }; }
        }
        public override string[] Hints { get { return inside ? new[] { "Left|Games", "Back|Back" } : new[] { "Right|Look closer", "Back|Back" }; } }
        public override void Reload() { if (IsVisible) { Gather(); Fill(); } }
        public override void Entered() { inside = false; at = first = 0; failed.Clear(); Gather(); Host.RetroSync(); if (Want != null) { index = Math.Max(0, all.FindIndex(s => s.App == Want)); Want = null; } Fill(); }
        public override void Arrive() { Ui.SlideIn(head, -80, 320, 120); Ui.SlideIn(sub, -80, 320, 160); Ui.Unfold(one, 300, 100); Ui.Unfold(two, 300, 190); }
        void Gather()
        {
            string keep = index < all.Count ? all[index].App ?? "" : ""; var old = Retro.Games(); var mine = Medals.All(Host.All); var steam = SteamMedals.All(Host.All).OrderByDescending(g => g.Last).ThenBy(g => g.Name).ToList();
            Func<IEnumerable<Medal>, List<Medal>> sort = l => l.OrderByDescending(m => m.Got).ThenByDescending(m => m.When).ThenByDescending(m => m.Got ? 0 : (double)m.Have / m.Need).ToList();
            all = new List<Source> { new Source { Name = "Lounge", Value = mine.Count(m => m.Got) + " of " + mine.Count, Medals = sort(mine) } }; Func<int, int, string> count = (a, b) => a >= b ? "All " + a : a + " of " + b;
            all.AddRange(steam.Select(g => new Source { Name = g.Name, App = g.App, Value = count(g.Got, g.Medals.Count), Medals = sort(g.Medals), Last = g.Last }).Concat(old.Select(g => new Source { Name = g.Name, App = g.App, Value = count(g.Have, g.Most), Medals = sort(g.Medals), Last = g.Seen, Console = g.Console, Retro = int.Parse(g.App.Substring(3)) })).OrderByDescending(s => s.Last).ThenBy(s => s.Name));
            index = Math.Max(0, all.FindIndex(s => (s.App ?? "") == keep)); if (all[index].Medals.Count == 0) inside = false; sub.Text = mine.Where(m => m.Got).Sum(m => m.Points).ToString("N0") + " Lounge points" + (steam.Count == 0 ? "" : ", " + steam.Sum(g => g.Got).ToString("N0") + " Steam achievements in " + steam.Count(g => g.Got > 0) + " games") + (Retro.Ready ? ", " + Retro.Total.ToString("N0") + " RetroAchievements" : "");
        }
        void Fill()
        {
            if (all.Count == 0) return; top = Math.Max(0, Math.Min(top, all.Count - Lines)); if (index < top) top = index; if (index >= top + Lines) top = index - Lines + 1;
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
            int n = inside ? all[index].Medals.Count : all.Count;
            if (a == Act.Up || a == Act.Down) { int d = a == Act.Up ? n - 1 : 1; if (inside) at = (at + d) % n; else { index = (index + d) % n; at = first = 0; } if (inside && at == 0) first = 0; Sound.Move(); Fill(); }
            else if (a == Act.PrevTab || a == Act.NextTab || a == Act.PrevFilter || a == Act.NextFilter) { int d = (inside ? Cards : Lines) * (a == Act.PrevTab || a == Act.PrevFilter ? -1 : 1); if (inside) at = Math.Max(0, Math.Min(n - 1, at + d)); else { index = Math.Max(0, Math.Min(n - 1, index + d)); at = first = 0; } Sound.Move(); Fill(); }
            else if (!inside && (a == Act.Right || a == Act.Accept)) { if (all[index].Medals.Count == 0) return; inside = true; Sound.Ok(); Fill(); } else if (inside && (a == Act.Left || a == Act.Back)) { inside = false; Sound.Back(); Fill(); }
            else if (a == Act.Back) { Sound.Back(); Host.Go(0); }
        }
    }
}
