using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Lounge
{
    // Optional add-on: the user's unlocks from retroachievements.org, for the emulators that hand them in. Does nothing until the user adds their own web key.
    // It only reads. Answers are kept on disk, as the site asks its guests not to ask twice.
    static class Retro
    {
        public class One { public int Id, Points; public string Name, Text, Badge; public long When; }
        public class Set { public int Id, Got, Max; public string Title, Console; public long Last, Checked; public List<One> All; public bool Peek; }        // All: null until looked at; Peek: only seen in a game's menu, neither played nor opened
        public class Shelf { public string User; public int Points; public long Checked; public Dictionary<string, Set> Games = new Dictionary<string, Set>(); public Dictionary<string, Catalog> Lists = new Dictionary<string, Catalog>(); public Dictionary<string, int> Map = new Dictionary<string, int>(); public Dictionary<string, Print> Prints = new Dictionary<string, Print>(); }
        public class Print { public string File, Hash; public long Size, When; }        // what the site knows a disc by; Hash is empty when it cannot be made
        public class Catalog { public long Checked; public Dictionary<string, int> Titles = new Dictionary<string, int>(), Hashes, Most;       // Most: how many achievements each game has
            Dictionary<string, int> plain; public int Named(string want) { if (plain == null) { plain = new Dictionary<string, int>(); foreach (var t in Titles) foreach (string n in Names(t.Key)) if (!plain.ContainsKey(n)) plain[n] = t.Value; } int id; return plain.TryGetValue(want, out id) ? id : 0; } }
        public class Unlock { public int Id, Game; public string Name, Text, Badge, Title; public long When; }
        public class Failure : Exception { public Failure(string m) : base(m) { } }

        public const string KeyPage = "https://retroachievements.org/settings"; public static string Server = "https://retroachievements.org", Media = "https://media.retroachievements.org";     // tests point these at a stand-in
        static Shelf shelf; static readonly object gate = new object(), line = new object(); static readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 60000000 }; static readonly HashSet<string> missing = new HashSet<string>();
        static readonly Dictionary<string, int> ids = new Dictionary<string, int> { { "Sega Genesis", 1 }, { "Nintendo 64", 2 }, { "Super Nintendo", 3 }, { "Game Boy", 4 }, { "Game Boy Advance", 5 }, { "Game Boy Color", 6 }, { "NES", 7 }, { "Sega CD", 9 }, { "Master System", 11 }, { "PlayStation", 12 }, { "Game Gear", 15 }, { "GameCube", 16 }, { "Nintendo DS", 18 }, { "Wii", 19 }, { "Wii U", 20 }, { "PlayStation 2", 21 }, { "Xbox", 22 }, { "Atari 2600", 25 }, { "Arcade", 27 }, { "Neo Geo", 27 }, { "Saturn", 39 }, { "Dreamcast", 40 }, { "PSP", 41 }, { "Nintendo 3DS", 62 }, { "PlayStation 3", 82 } };
        public static int Console(string platform) { int id; return ids.TryGetValue(platform, out id) ? id : 0; }
        static Shelf Kept { get { return shelf ?? (shelf = Store.Read<Shelf>("retro.json") ?? new Shelf()); } }
        static void Save() { lock (gate) Store.Write("retro.json", Kept); }
        static long Now { get { return DateTimeOffset.UtcNow.ToUnixTimeSeconds(); } }

        // ---- the key: encrypted for this Windows account, never logged
        static string KeyFile { get { return Path.Combine(Store.DataDir, "retro.key"); } }
        public static bool Ready { get { return File.Exists(KeyFile); } }
        public static string Clean(string s) { return Regex.Replace(s ?? "", "[\\s\u200B-\u200F\u2060\uFEFF\"']", ""); }
        // What is wrong with the pasted text, or null. The site shows a key as "abc123...xyz789" on a button; only pressing the button copies all 32 characters.
        public static string Wrong(string s)
        {
            if (s == "") return "There is no text on the clipboard."; if (Regex.IsMatch(s, "^[A-Za-z0-9]{1,8}(\\.{2,}|\u2026)[A-Za-z0-9]{1,8}$")) return "That is the shortened key the site shows, with dots in the middle. Press the button with the key on it instead of selecting the text; that copies the whole key.";
            return Regex.IsMatch(s, "^[A-Za-z0-9]{32}$") ? null : "The copied text is not a web API key: it has " + s.Length + " characters, and a key has 32 letters and numbers. On the site, press the button with the key on it under API Access, Web API Key.";
        }
        static string Key() { try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(KeyFile), null, DataProtectionScope.CurrentUser)); } catch (Exception) { throw new Failure("The saved RetroAchievements key cannot be read. Add it again."); } }
        public static string User { get { lock (gate) return Kept.User ?? ""; } }
        public static int Points { get { lock (gate) return Kept.Points; } }
        public static int Total { get { lock (gate) return Kept.Games.Values.Sum(g => g.Got); } }
        // Asks who this is before anything is kept, so a wrong key or name leaves nothing behind.
        public static void Connect(string key, string name)
        {
            key = key.Trim(); var d = Ask(key, "API_GetUserProfile.php", "u", name) as Dictionary<string, object>; if (d == null || Str(d, "User") == "") throw new Failure("RetroAchievements has nobody by that name.");
            lock (gate) shelf = new Shelf { User = Str(d, "User"), Points = Num(d, "TotalPoints") + Num(d, "TotalSoftcorePoints") }; Save(); File.WriteAllBytes(KeyFile, ProtectedData.Protect(Encoding.UTF8.GetBytes(key), null, DataProtectionScope.CurrentUser)); Sync();
        }
        // The name an emulator is already signed in with, to save typing. Only that line is looked at; its login stays its own.
        public static string Guess()
        {
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments); var files = new List<string> { Path.Combine(docs, @"PCSX2\inis\PCSX2.ini"), Path.Combine(docs, @"DuckStation\settings.ini") };
            foreach (var c in Store.Config().Consoles) try { string dir = Path.GetDirectoryName(Environment.ExpandEnvironmentVariables(c.Exe)); files.Add(Path.Combine(dir, @"inis\PCSX2.ini")); files.Add(Path.Combine(dir, "settings.ini")); } catch (ArgumentException) { }
            foreach (string f in files.Distinct().Where(File.Exists)) try { bool mine = false; foreach (string l in File.ReadLines(f)) { if (l.StartsWith("[")) mine = l.StartsWith("[Achievements]") || l.StartsWith("[Cheevos]"); else if (mine && Regex.IsMatch(l, @"^\s*Username\s*=")) { string n = l.Substring(l.IndexOf('=') + 1).Trim(); if (GoodName(n)) return n; } } } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return "";
        }
        public static bool GoodName(string s) { return Regex.IsMatch(s, "^[A-Za-z0-9]{2,20}$"); }
        public static void Remove() { File.Delete(KeyFile); lock (gate) shelf = new Shelf(); Save(); }

        // ---- looking at what is kept
        public static bool Covers(Game g) { return g != null && ids.ContainsKey(g.Platform); }
        public static bool Old { get { lock (gate) return Now - Kept.Checked > 600; } }
        static SteamGame Show(Set s)
        {
            var g = new SteamGame { App = "ra:" + s.Id, Name = Regex.Replace(s.Title.Split('|')[0].Trim(), "^(.+?), (The|A|An)(?=:| -|$)", "$2 $1"), Console = s.Console, Have = s.Got, Most = s.Max, Seen = s.Last }; if (s.All == null) return g;
            g.Medals = s.All.Select(o => new Medal { Id = "ra:" + o.Id, Name = o.Name, Text = o.Text, Icon = "\uE7C1", Badge = o.Badge, Got = o.When > 0 || Unsent.Waits((uint)o.Id) > 0, When = o.When > 0 ? o.When : Unsent.Waits((uint)o.Id), Extra = o.Points + (o.Points == 1 ? " point" : " points") }).ToList(); g.Have += s.All.Count(o => o.When == 0 && Unsent.Waits((uint)o.Id) > 0); return g;
        }
        public static List<SteamGame> Games() { lock (gate) return !Ready ? new List<SteamGame>() : Kept.Games.Values.Where(s => s.Max > 0 && (s.Got > 0 || !s.Peek)).Select(Show).ToList(); }
        public static SteamGame Of(Game g) { if (!Covers(g) || !Ready) return null; int id = Find(g); lock (gate) { Set s; return id > 0 && Kept.Games.TryGetValue(id.ToString(), out s) && s.All != null && s.Max > 0 ? Show(s) : null; } }
        // The site's number for a game: chosen or learnt before, else the one its disc belongs to, else the one with the same name on the same console. 0: none, -1: the console's list is not here yet.
        public static int Find(Game g)
        {
            lock (gate) { int id; if (Kept.Map.TryGetValue(g.Id, out id)) return id; Catalog c; if (!Covers(g)) return 0; if (!Kept.Lists.TryGetValue(ids[g.Platform].ToString(), out c)) return -1; if (Mark(g, c, out id)) return id; string want = Plain(Regex.Replace(g.Title, @"[\s\-(]*\bDis[ck] \d.*$", "", RegexOptions.IgnoreCase)); return c.Named(want); }
        }
        static bool Mark(Game g, Catalog c, out int id) { Print p; id = 0; return c.Hashes != null && Kept.Prints.TryGetValue(g.Id, out p) && !string.IsNullOrEmpty(p.Hash) && c.Hashes.TryGetValue(p.Hash, out id) && id > 0; }
        // The site has the game but not this copy of it, so nothing is earned with it.
        public static bool Strange(Game g) { lock (gate) { Print p; Catalog c; int id; return Covers(g) && !Kept.Map.ContainsKey(g.Id) && Kept.Lists.TryGetValue(ids[g.Platform].ToString(), out c) && c.Hashes != null && Kept.Prints.TryGetValue(g.Id, out p) && (string.IsNullOrEmpty(p.Hash) ? (p.File ?? "").EndsWith(".pbp", StringComparison.OrdinalIgnoreCase) : !c.Hashes.TryGetValue(p.Hash, out id)); } }       // a .pbp has no fingerprint, so the site never knows it
        // Consoles the site has not one game with achievements for; asked again after a month.
        public static bool Bare(Game g) { lock (gate) { Catalog c; return Kept.Lists.TryGetValue(ids[g.Platform].ToString(), out c) && c.Titles.Count == 0 && Now - c.Checked < 30 * 86400; } }
        public static void Opened(int id) { lock (gate) { Set s; if (!Kept.Games.TryGetValue(id.ToString(), out s) || !s.Peek) return; s.Peek = false; } Save(); }
        static bool Read(Game g, bool save = true)
        {
            if (g.Rom == null) return false; var f = new FileInfo(g.Rom); if (!f.Exists) return false; Print p; lock (gate) if (Kept.Prints.TryGetValue(g.Id, out p) && p.File == g.Rom && p.Size == f.Length && p.When == f.LastWriteTimeUtc.Ticks) return false;
            string h = null; try { h = Goals.Hash(g.Platform, g.Rom); } catch (Exception e) { Store.Log("RetroAchievements: " + f.Name + " could not be read, " + e.GetType().Name); }
            lock (gate) Kept.Prints[g.Id] = new Print { File = g.Rom, Hash = (h ?? "").ToLowerInvariant(), Size = f.Length, When = f.LastWriteTimeUtc.Ticks }; if (save) Save(); return true;
        }
        public static void Choose(Game g, int id) { lock (gate) Kept.Map[g.Id] = id; Save(); }
        // Names that share words with this one, the closest first.
        public static List<KeyValuePair<string, int>> Near(Game g)
        {
            Func<string, HashSet<string>> words = s => new HashSet<string>(Regex.Split(Tidy(s), " ").Where(w => w.Length > 1)); var mine = words(g.Title); Catalog c;
            lock (gate) return !Covers(g) || !Kept.Lists.TryGetValue(ids[g.Platform].ToString(), out c) ? new List<KeyValuePair<string, int>>() : c.Titles.Select(t => { var w = words(t.Key); return new { t, near = w.Count(mine.Contains) / (double)Math.Max(1, w.Union(mine).Count()) }; }).Where(x => x.near > .1).OrderByDescending(x => x.near).Take(9).Select(x => x.t).ToList();
        }
        static IEnumerable<string> Names(string title) { return title.Split('|').Select(Plain); }
        // "Legend of Zelda, The: Majora's Mask (USA)" and "The Legend of Zelda - Majora's Mask" come out the same.
        static string Tidy(string s)
        {
            s = Regex.Replace(s, @"\s*[\(\[][^\)\]]*[\)\]]", ""); s = Regex.Replace(s, "['\u2019\u00AE\u2122\u00A9.]", ""); s = new string(s.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()).ToLowerInvariant().Replace("&", " and ");
            s = Regex.Replace(s, "[^a-z0-9\u0080-\uFFFF]+", " "); s = Regex.Replace(s, @"\b(the|a|an)\b", " "); var roman = new[] { "ii", "iii", "iv", "", "vi", "vii", "viii", "ix" }; s = Regex.Replace(s, @"\b(ii|iii|iv|vi|vii|viii|ix)\b", m => (Array.IndexOf(roman, m.Value) + 2).ToString()); return Regex.Replace(s, " +", " ").Trim();
        }
        static string Plain(string s) { return Tidy(s).Replace(" ", ""); }

        // ---- asking the site; all of it off the UI thread, one question at a time
        public static void Sync()
        {
            string who = User; var l = new List<Dictionary<string, object>>(); int total = 1; for (int from = 0; from < total && from < 3000; from += 500) { var d = Ask(Key(), "API_GetUserCompletionProgress.php", "u", who, "c", "500", "o", from.ToString()) as Dictionary<string, object>; if (d == null) throw Odd(); total = Num(d, "Total"); l.AddRange(Many(d, "Results")); }
            lock (gate)
            {
                foreach (var d in l) { var s = Slot(Num(d, "GameID")); s.Title = Str(d, "Title"); s.Console = Str(d, "ConsoleName"); int got = Num(d, "NumAwarded"); if (got != s.Got) s.Checked = 0; s.Got = got; s.Max = Num(d, "MaxPossible"); s.Last = Time(Str(d, "MostRecentAwardedDate")); }
                Kept.Checked = Now;
            }
            Save();
        }
        static Set Slot(int id) { Set s; if (!Kept.Games.TryGetValue(id.ToString(), out s)) Kept.Games[id.ToString()] = s = new Set { Id = id, Title = "" }; return s; }
        public static bool Stale(int id) { lock (gate) { Set s; return !Kept.Games.TryGetValue(id.ToString(), out s) || s.All == null || Now - s.Checked > 86400; } }
        public static void Detail(int id)
        {
            var d = Ask(Key(), "API_GetGameInfoAndUserProgress.php", "u", User, "g", id.ToString()) as Dictionary<string, object>; if (d == null || Num(d, "ID") != id) throw Odd();
            var all = Many(d, "Achievements").OrderBy(a => Num(a, "DisplayOrder")).Select(a => new One { Id = Num(a, "ID"), Points = Num(a, "Points"), Name = Str(a, "Title"), Text = Str(a, "Description"), Badge = Str(a, "BadgeName"), When = First(Time(Str(a, "DateEarned")), Time(Str(a, "DateEarnedHardcore"))) }).ToList();
            lock (gate) { var s = Slot(id); s.Title = Str(d, "Title"); s.Console = Str(d, "ConsoleName"); s.All = all; s.Max = all.Count; int got = all.Count(o => o.When > 0); if (s.Last == 0 || got != s.Got) s.Last = all.Count == 0 ? 0 : all.Max(o => o.When); s.Got = got; s.Checked = Now; }     // the list is sorted by Last, and must not jump about for nothing
            Save();
        }
        static long First(long a, long b) { return a == 0 ? b : b == 0 ? a : Math.Min(a, b); }
        // Makes sure a game's achievements are here. Returns its number, or 0 when the site has none by that name.
        public static int Load(Game g, bool peek = false) { lock (loading) return Fetch(g, peek); }
        static readonly object loading = new object();
        static int Fetch(Game g, bool peek)
        {
            if (!Covers(g)) return 0; bool set; lock (gate) set = Kept.Map.ContainsKey(g.Id); if (!set) List(g.Platform);
            if (Bare(g)) return 0; Read(g); int id = Find(g); if (id > 0) { bool fresh; lock (gate) fresh = !Kept.Games.ContainsKey(id.ToString()); if (Stale(id)) Detail(id); if (peek && fresh) { lock (gate) Slot(id).Peek = true; Save(); } else if (!peek) Opened(id); } return Math.Max(0, id);
        }
        // The games of a console that have achievements, asked for once a month.
        static bool List(string platform)
        {
            string con = ids[platform].ToString(); bool old; lock (gate) { Catalog c; old = !Kept.Lists.TryGetValue(con, out c) || c.Hashes == null || c.Most == null || Now - c.Checked > 30 * 86400; }
            if (old)
            {
                var list = Ask(Key(), "API_GetGameList.php", "i", con, "f", "1", "h", "1") as IEnumerable; if (list == null) throw Odd(); var c = new Catalog { Checked = Now, Hashes = new Dictionary<string, int>(), Most = new Dictionary<string, int>() };
                foreach (var d in list.OfType<Dictionary<string, object>>()) { string t = Str(d, "Title"); if (t == "" || t[0] == '~') continue; { bool part = t.Contains("[Subset"); int n = part ? 0 : Num(d, "ID"), had; object o; if (!part) { c.Titles[t] = n; c.Most[n.ToString()] = Num(d, "NumAchievements"); } if (d.TryGetValue("Hashes", out o) && o is IEnumerable && !(o is string)) foreach (string h in ((IEnumerable)o).OfType<string>()) if (!part || !c.Hashes.TryGetValue(h.ToLowerInvariant(), out had)) c.Hashes[h.ToLowerInvariant()] = n; }        // a subset's disc is known, but the game itself goes by its name
                } lock (gate) Kept.Lists[con] = c; Save();
            }
            return old;
        }
        // Goes through all games once, so that each is known by its disc. Stops when a game starts, and goes on from there the next time.
        public static bool Survey(List<Game> games, Func<bool> halt, Action<int, int> step)
        {
            int n = 0, read = 0; bool news = false; try
            {
                foreach (var con in games.GroupBy(g => g.Platform))
                {
                    if (halt()) return news; bool list; lock (loading) list = List(con.Key); news |= list; if (Bare(con.First())) { n += con.Count(); continue; } if (list) step(n, games.Count);       // the page is only drawn again for something new
                    foreach (var g in con) { if (halt()) return news; bool was; lock (loading) was = Read(g, false); news |= was; n++; if (was && ++read % 20 == 0) step(n, games.Count); }
                }
            }
            finally { if (read > 0) Save(); }
            return news;
        }
        // Every game here that has achievements, played or not, with the ones the site remembers from elsewhere.
        static readonly Dictionary<string, string> theirs = new Dictionary<string, string> { { "Genesis/Mega Drive", "Sega Genesis" }, { "SNES/Super Famicom", "Super Nintendo" }, { "NES/Famicom", "NES" }, { "PlayStation Portable", "PSP" } };       // what the site calls them
        public static List<SteamGame> Known(List<Game> games)
        {
            var l = new List<SteamGame>(); if (!Ready) return l; var seen = new HashSet<string>(); var good = new HashSet<string>();       // good: at least one copy or disc of it can earn them
            foreach (var g in games)
            {
                int id = Find(g); if (id > 0 && !Strange(g)) good.Add("ra:" + id); if (id <= 0 || !seen.Add("ra:" + id)) continue; SteamGame s = null; lock (gate) { Set have; if (Kept.Games.TryGetValue(id.ToString(), out have) && have.Max > 0) s = Show(have); else { Catalog c; int most = 0; if (Kept.Lists.TryGetValue(ids[g.Platform].ToString(), out c) && c.Most != null) c.Most.TryGetValue(id.ToString(), out most); if (have == null || most > 0) s = new SteamGame { App = "ra:" + id, Most = most }; } }
                if (s == null) continue; s.Name = Regex.Replace(g.Title, @"[\s\-(]*\bDis[ck] \d.*$", "", RegexOptions.IgnoreCase); s.Console = g.Platform; l.Add(s);
            }
            foreach (var s in l) s.Stuck = !good.Contains(s.App) && (s.Most == 0 || s.Have < s.Most);
            foreach (var s in Games().Where(s => !seen.Contains(s.App))) { string own; if (theirs.TryGetValue(s.Console ?? "", out own)) s.Console = own; l.Add(s); } return l;
        }
        public static List<Unlock> Recent(int minutes)
        {
            var l = Ask(Key(), "API_GetUserRecentAchievements.php", "u", User, "m", minutes.ToString()) as IEnumerable; if (l == null) throw Odd();
            return l.OfType<Dictionary<string, object>>().Select(d => new Unlock { Id = Num(d, "AchievementID"), Game = Num(d, "GameID"), Name = Str(d, "Title"), Text = Str(d, "Description"), Badge = Str(d, "BadgeName"), Title = Str(d, "GameTitle"), When = Time(Str(d, "Date")) }).OrderBy(u => u.When).ToList();
        }

        // ---- badges: small pictures, fetched once
        static string BadgeFile(string name) { return Path.Combine(Store.DataDir, "badges", name + ".png"); }
        public static string Badge(string name) { if (string.IsNullOrEmpty(name) || !Regex.IsMatch(name, "^[A-Za-z0-9_]{1,20}$")) return null; string f = BadgeFile(name); return File.Exists(f) ? f : null; }
        public static bool Fetch(IEnumerable<string> names)
        {
            bool any = false; foreach (string n in names.Where(n => !string.IsNullOrEmpty(n) && Regex.IsMatch(n, "^[A-Za-z0-9_]{1,20}$")).Distinct())
            {
                if (Badge(n) != null) continue; lock (missing) if (missing.Contains(n)) continue;
                try { var b = Get(Media + "/Badge/" + n + ".png", 600000); if (b.Length < 8 || b[0] != 0x89 || b[1] != 'P') throw new InvalidDataException(); Directory.CreateDirectory(Path.Combine(Store.DataDir, "badges")); string tmp = BadgeFile(n) + ".part"; File.WriteAllBytes(tmp, b); if (!File.Exists(BadgeFile(n))) File.Move(tmp, BadgeFile(n)); else File.Delete(tmp); any = true; }
                catch (Exception) { lock (missing) missing.Add(n); }        // the plain medal does; not asked again until Lounge restarts
            }
            return any;
        }

        // ---- plumbing
        static Failure Odd() { return new Failure("RetroAchievements sent an answer that makes no sense."); }
        static object Ask(string key, string page, params string[] query)
        {
            var q = new StringBuilder("?y=" + Uri.EscapeDataString(key)); for (int i = 0; i < query.Length; i += 2) q.Append("&" + query[i] + "=" + Uri.EscapeDataString(query[i + 1]));
            try { lock (line) return json.DeserializeObject(Encoding.UTF8.GetString(Get(Server + "/API/" + page + q, 30000000))); }
            catch (WebException e)
            {
                var r = e.Response as HttpWebResponse; int code = r == null ? 0 : (int)r.StatusCode;
                throw new Failure(code == 401 || code == 403 || code == 419 ? "RetroAchievements refused the key." : code == 404 || code == 422 ? "RetroAchievements has nobody or nothing by that name." : code == 429 ? "RetroAchievements asks for a pause. Try again in a few minutes." : code == 0 ? "Could not reach RetroAchievements (" + e.Status + ")." : "RetroAchievements answered with error " + code + ".");
            }
            catch (ArgumentException) { throw Odd(); } catch (InvalidOperationException) { throw Odd(); } catch (IOException) { throw new Failure("The connection to RetroAchievements broke off."); }
        }
        static byte[] Get(string url, int limit)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; var r = (HttpWebRequest)WebRequest.Create(url); r.UserAgent = "Lounge"; r.AllowAutoRedirect = false; r.Timeout = r.ReadWriteTimeout = 20000; r.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (var a = r.GetResponse()) using (var s = a.GetResponseStream()) using (var m = new MemoryStream()) { var b = new byte[65536]; int n; while ((n = s.Read(b, 0, b.Length)) > 0) { m.Write(b, 0, n); if (m.Length > limit) throw new Failure("RetroAchievements sent a file that is too large."); } return m.ToArray(); }
        }
        // A list comes as [..] or, with numbers for names, as {..}.
        static IEnumerable<Dictionary<string, object>> Many(Dictionary<string, object> d, string key) { object o; if (!d.TryGetValue(key, out o)) return new Dictionary<string, object>[0]; var m = o as Dictionary<string, object>; var l = m != null ? m.Values : o as IEnumerable; return l == null ? new Dictionary<string, object>[0] : l.OfType<Dictionary<string, object>>(); }
        static string Str(Dictionary<string, object> d, string key) { object o; return d.TryGetValue(key, out o) && o != null ? Convert.ToString(o, CultureInfo.InvariantCulture) : ""; }
        static int Num(Dictionary<string, object> d, string key) { double v; return double.TryParse(Str(d, key), NumberStyles.Any, CultureInfo.InvariantCulture, out v) ? (int)v : 0; }
        static long Time(string s) { DateTimeOffset t; return s != "" && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out t) ? t.ToUnixTimeSeconds() : 0; }
    }

    partial class MainWindow
    {
        bool retroBusy, retroAsking; DateTime retroRest; long retroPolled;
        // Runs off the UI thread and reports back. Quiet work only leaves a line in the log.
        void RetroWork(Action work, Action done, bool quiet = false, Action<string> failed = null)
        {
            if (retroBusy) { if (!quiet) Toast("RetroAchievements is busy, try again in a moment"); return; } retroBusy = true;
            Task.Run(work).ContinueWith(t => Post(() =>
            {
                retroBusy = false; var e = t.IsFaulted ? t.Exception.GetBaseException() : null; if (e == null) { if (done != null) done(); return; }
                string s = e is Retro.Failure ? e.Message : "RetroAchievements failed. See data\\log.txt."; if (quiet || failed != null || !(e is Retro.Failure)) Store.Log("RetroAchievements: " + (e is Retro.Failure ? e.Message : e.GetType().Name + ": " + e.Message)); if (failed != null) failed(s); else if (!quiet) Toast(s);
            }));
        }
        public void RetroSync() { if (Retro.Ready && Retro.Old && !retroBusy) RetroWork(Retro.Sync, () => { page[6].Reload(); }, true); }
        // From a game's menu: its achievements, or a choice of names when the site calls it something else.
        void OpenRetro(Game g)
        {
            if (Retro.Of(g) == null) Toast("Asking RetroAchievements"); int id = 0; RetroWork(() => id = Retro.Load(g), () => { if (id > 0 && Retro.Of(g) != null) { ShowMedals("ra:" + id); return; } if (id > 0) { Toast("There are no achievements for it"); return; } PickRetro(g); });
        }
        void NoneFor(Game g) { Toast("RetroAchievements has none for " + g.Platform + " games yet"); }
        void PickRetro(Game g)
        {
            if (Retro.Bare(g)) { NoneFor(g); return; } var near = Retro.Near(g); if (near.Count == 0) { Toast("RetroAchievements has nothing like " + g.Title); return; }
            menu.Show("Which one is it?", "RetroAchievements has no " + g.Title + " by that exact name.", () => near.Select(t => I(t.Key.Replace(" | ", " / "), () => { Retro.Choose(g, t.Value); OpenRetro(g); })).ToList());
        }
        // While a game runs: asked once a minute, as the site wants guests to go easy.
        void RetroNews(Game g, bool last = false)
        {
            if (retroAsking || goalsLive || g == null || !Retro.Ready || !Retro.Covers(g) || DateTime.UtcNow < retroRest) return; long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds(), since = playingSince - 120; if (!last && (Pause.On || now - retroPolled < 60)) return;
            retroPolled = now; retroAsking = true; var known = new HashSet<string>(told); List<Retro.Unlock> l = null;
            Task.Run(() =>
            {
                l = Retro.Recent((int)Math.Min(1440, (now - since) / 60 + 2)).Where(u => u.When >= since && !known.Contains("ra:" + u.Id)).ToList(); if (l.Count == 0) return; Retro.Fetch(l.Select(u => u.Badge));
                var games = l.Select(u => u.Game).Distinct().ToList(); if (games.Count == 1 && Retro.Find(g) <= 0) Retro.Choose(g, games[0]); foreach (int id in games) Retro.Detail(id);       // now it is known which game this is there
            }).ContinueWith(t => Post(() =>
            {
                retroAsking = false; if (t.IsFaulted) { retroRest = DateTime.UtcNow.AddMinutes(5); Store.Log("RetroAchievements: " + (t.Exception.GetBaseException() is Retro.Failure ? t.Exception.GetBaseException().Message : t.Exception.GetBaseException().GetType().Name)); } if (l == null) return;
                foreach (var u in l) if (told.Add("ra:" + u.Id)) { string id = "ra:" + u.Game; Notices.Post(new Notice { Kind = Alert.Medal, Icon = "\uE7C1", Badge = u.Badge, Title = u.Name, Text = u.Text == "" ? "Unlocked in " + u.Title : u.Text, To = "medals:" + id }, Store.Settings.MedalNews && Store.Settings.RetroCards); }
                if (l.Count > 0 && tab == 6) page[6].Reload();
            }));
        }
        bool surveying; public string Survey = "";
        public void RetroSurvey()
        {
            if (surveying || !Retro.Ready || runner.Current != null) return; surveying = true; var l = Shown().Where(g => g.Rom != null).ToList(); Action<string> say = s => { Survey = s; if (tab == 6) page[6].Reload(); };
            Task.Run(() => Retro.Survey(l, () => runner.Current != null || !Retro.Ready, (n, all) => Post(() => say("looked at " + n + " of " + all + " so far")))).ContinueWith(t => Post(() => { surveying = false; if (t.IsFaulted) { var e = t.Exception.GetBaseException(); Store.Log("RetroAchievements: " + (e is Retro.Failure ? e.Message : e.GetType().Name + ": " + e.Message)); } if (Survey != "" || t.IsFaulted || t.Result) say(""); }));
        }
        // Reads what the Achievements page needs ahead of time, so that it opens without a hitch.
        async void WarmMedals()
        {
            await Task.Delay(2500); if (runner.Current != null) return; var pc = All.ToList(); var old = Shown();
            var t = new System.Threading.Thread(() => { try { SteamMedals.All(pc); Retro.Known(old); } catch (Exception e) { Store.Log("Achievements: " + e.GetType().Name + ", " + e.Message); } }) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal }; t.Start();
        }
        public List<Game> Shown() { return All.Where(g => Retro.Covers(g) && (!g.State.Hidden || Store.Settings.ShowHidden)).ToList(); }
        void RetroStart(Game g) { retroPolled = DateTimeOffset.UtcNow.ToUnixTimeSeconds(); if (Retro.Ready && Retro.Covers(g)) RetroLoad(g, false, ok => over.Renew(g)); }
        // Beside everything else, so that it is never dropped because Lounge is just asking the site something.
        int retroLoads;
        void RetroLoad(Game g, bool peek, Action<bool> done)
        {
            retroLoads++; Task.Run(() => Retro.Load(g, peek)).ContinueWith(t => Post(() => { retroLoads--; if (t.IsFaulted) { var e = t.Exception.GetBaseException(); Store.Log("RetroAchievements: " + (e is Retro.Failure ? e.Message : e.GetType().Name + ": " + e.Message)); } done(!t.IsFaulted); }));
        }

        void RetroMenu()
        {
            if (Player.Units.Any(u => Player.Has(u.Platform))) { RetroHub(); return; } RetroSite();
        }
        void RetroHub()
        {
            menu.Show("RetroAchievements", "Achievements for old games, from retroachievements.org. For games that Lounge plays itself, sign in: it then notices what you earn, and your play time counts on the site too. Signed out, play time is only kept on this PC. The list of all you have earned comes with your web key.", () => new List<MenuItemDef> {
                Goals.Ready ? I("Signed in", () => Confirm("Sign out?", "Games in Lounge will not earn achievements until you sign in again.", "Sign out", () => { Goals.Forget(); Toast("Signed out"); }), Goals.User, true) : I("Sign in", () => SignRetro(Retro.Ready ? Retro.User : Retro.Guess())),
                I("List of your achievements", RetroSite, Retro.Ready ? "On" : "Needs a key", true) });
        }
        // The user types both; the password goes to the site once and is not kept.
        void SignRetro(string user)
        {
            naming.Ask("RetroAchievements user name", user, name =>
            {
                name = name.Trim(); if (!Retro.GoodName(name)) { Toast("That is not a user name there"); return; }
                naming.Ask("RetroAchievements password", "", word => { Toast("Signing in"); RetroWork(() => Goals.SignIn(name, word), () => Toast("Signed in as " + Goals.User + ". Games in Lounge earn achievements from the next start"), false, why => { menu.CloseAll(); menu.Show("That did not work", why, () => new List<MenuItemDef> { I("Try again", () => SignRetro(name)), I("Close", () => { }) }); }); }, true);
            });
        }
        // ---- a game that Lounge plays itself
        bool goalsLive { get { var p = Player.Now; return p != null && p.Goals != null && p.Goals.Live; } }
        void Earned(Goals.News n)
        {
            string page = "medals:ra:" + n.Game; bool cards = Store.Settings.MedalNews;
            if (n.Kind == 100) { Toast("RetroAchievements wants you to sign in again"); return; } if (n.Kind == 17) { Toast("RetroAchievements is not there. What you earn is kept and sent when it is back"); return; } if (n.Kind == 20) { Arrived(n.Late); return; } if (n.Kind == 19) { Toast("No connection to RetroAchievements. Achievements count from when it is back"); return; } if (n.Kind == 18) { Toast("RetroAchievements is back, everything is sent"); return; }
            Task.Run(() => Retro.Fetch(new[] { n.Badge })).ContinueWith(t => Post(() =>
            {
                if (n.Kind == 102) Notices.Post(new Notice { Kind = Alert.Lounge, Icon = "\uE7C1", Title = n.Title, Text = n.Got + " of " + n.Most + " achievements unlocked", To = page, Brief = true }, cards);
                else if (n.Kind == 15) Notices.Post(new Notice { Kind = Alert.Medal, Tier = 4, Icon = "\uE7C1", Title = "Every achievement earned", Text = n.Title + ", all " + n.Most, To = page }, cards);
                else if (told.Add("ra:" + n.Id)) { Notices.Post(new Notice { Kind = Alert.Medal, Icon = "\uE7C1", Badge = n.Badge, Title = n.Title, Text = n.Text == "" ? n.Got + " of " + n.Most : n.Text, To = page }, cards); if (Retro.Ready && n.Game > 0) RetroWork(() => Retro.Detail((int)n.Game), () => { if (tab == 6) page6(); }, true); }
            }));
        }
        void page6() { page[6].Reload(); }
        void RetroSite()
        {
            bool on = Retro.Ready; menu.Show("RetroAchievements", on ? "Connected as " + Retro.User + ". " + Retro.Total.ToString("N0") + " unlocked." : "Achievements for old games, from retroachievements.org. It needs your own web key: sign in on the site, open Settings, and under API Access press the button with the Web API Key on it, which copies it. Then choose Paste key.", () =>
            {
                if (!Retro.Ready) return new List<MenuItemDef> { I("Open the site's settings", () => { if (!test) System.Diagnostics.Process.Start(Retro.KeyPage); }, null, true), I("Paste key", PasteRetro) };
                return new List<MenuItemDef> {
                    I("See them", () => ShowMedals("ra:")), I("Update now", () => { Toast("Asking RetroAchievements"); RetroWork(Retro.Sync, () => { page[6].Reload(); Toast(Retro.Total.ToString("N0") + " unlocked"); }); }),
                    I("Cards during a game", () => { Store.Settings.RetroCards = !Store.Settings.RetroCards; Store.SaveSettings(); }, Store.Settings.RetroCards ? "On" : "Off, the emulator shows its own", true),
                    I("Remove key", () => Confirm("Remove the key?", "Lounge forgets your unlocks. Nothing changes on the site.", "Remove", () => { Retro.Remove(); page[6].Reload(); Toast("Key removed"); }), null, true) };
            });
        }
        void PasteRetro()
        {
            string s = null; try { s = test ? fakeKey : System.Windows.Clipboard.GetText(); } catch (Exception) { } s = Retro.Clean(s); string wrong = Retro.Wrong(s); if (wrong != null) { Store.Log("RetroAchievements: no key in the pasted text, " + s.Length + " characters"); RetroWrong(wrong); return; }
            retroName = Retro.Guess(); NameRetro(s);
        }
        string retroName = "";
        // The key waits in memory, so a wrong name can be put right without copying it again.
        void NameRetro(string key)
        {
            naming.Ask("RetroAchievements user name", retroName, name =>
            {
                retroName = name = name.Trim(); if (!Retro.GoodName(name)) { RetroWrong("\u201C" + name + "\u201D cannot be a user name there: those are 2 to 20 letters and numbers, without spaces, and not an email address.", key); return; }
                Toast("Checking the key"); RetroWork(() => Retro.Connect(key, name), () => { Toast("RetroAchievements is ready, " + Retro.Total.ToString("N0") + " unlocked"); if (tab == 6) page[6].Reload(); }, false, why =>
                {
                    if (Retro.Ready) { Toast("Connected, but the list did not come: " + why); return; }
                    if (why.Contains("nobody")) RetroWrong("The key is right, but RetroAchievements has no user called \u201C" + name + "\u201D. Use the name on your profile there.", key); else RetroWrong(why + (why.EndsWith("refused the key.") ? " It may be an old one: press the button on the site again to copy the present one." : ""));
                });
            });
        }
        void RetroWrong(string why, string key = null)
        {
            var m = new List<MenuItemDef>(); if (key != null) m.Add(I("Correct the name", () => NameRetro(key))); m.Add(I("Paste key again", PasteRetro)); m.Add(I("Open the site's settings", () => { if (!test) System.Diagnostics.Process.Start(Retro.KeyPage); }, null, true)); m.Add(I("Close", () => { }));
            menu.CloseAll(); menu.Show("That did not work", why, () => m);
        }
        string fakeKey;
    }
}
