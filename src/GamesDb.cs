using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Media.Imaging;

namespace Lounge
{
    // What TheGamesDB says about one game. Found is false when it was looked for and not there.
    public class DbInfo { public bool Found, FrontBox; public int Db; public string Title, Released, Rating, Overview, Art; public int Players; public long Checked; }

    // Optional add-on: box fronts, box backs and details from thegamesdb.net. Does nothing until the user adds their own API key,
    // and only goes online when asked to from the menu. Each lookup costs one of the key's monthly allowance, so answers are kept.
    public static class GamesDb
    {
        public class Shelf { public int Left = -1; public Dictionary<string, DbInfo> Games = new Dictionary<string, DbInfo>(); }
        public class Failure : Exception { public Failure(string m) : base(m) { } }
        public class Match { public DbInfo Info; public string Front, Back; public List<string> Names = new List<string>(); }

        public const string KeyPage = "https://api.thegamesdb.net/key.php";
        public static string Server = "https://api.thegamesdb.net";       // tests point this at a stand-in
        public static volatile bool Busy, Stop;
        static Shelf shelf; static readonly object gate = new object(); static readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 50000000 };
        const string Fields = "players,overview,rating,alternates";

        static Shelf Kept { get { lock (gate) return shelf ?? (shelf = Store.Read<Shelf>("gamesdb.json") ?? new Shelf()); } }
        static void Save() { lock (gate) Store.Write("gamesdb.json", Kept); }
        public static int Left { get { return Kept.Left; } }

        // The key is encrypted for this Windows account and never written to the log.
        static string KeyFile { get { return Path.Combine(Store.DataDir, "gamesdb.key"); } }
        public static bool Ready { get { return File.Exists(KeyFile); } }
        public static bool LooksLikeKey(string s) { return s != null && Regex.IsMatch(s.Trim(), "^[A-Za-z0-9]{24,128}$"); }
        public static void SetKey(string s) { File.WriteAllBytes(KeyFile, ProtectedData.Protect(Encoding.UTF8.GetBytes(s.Trim()), null, DataProtectionScope.CurrentUser)); }
        public static void RemoveKey() { File.Delete(KeyFile); lock (gate) Kept.Left = -1; Save(); }
        static string Key()
        {
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(KeyFile), null, DataProtectionScope.CurrentUser)); }
            catch (Exception) { throw new Failure("The saved key cannot be read. Add it again."); }
        }

        static int PlatformOf(Game g) { var k = Consoles.Of(g.Platform); return k == null ? 1 : k.Db; }
        static string Plain(string t) { return Regex.Replace(Regex.Replace(t, @"\s*[\(\[][^\)\]]*[\)\]]", ""), "[®™©]", "").Trim(); }

        // Games not looked up yet, or not found over a month ago. Those without a cover go first.
        public static List<Game> Todo(IEnumerable<Game> games)
        {
            long old = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 30 * 86400; DbInfo i;
            lock (gate) return games.Where(g => !Kept.Games.TryGetValue(g.Id, out i) || !i.Found && i.Checked < old).OrderBy(g => g.Cover == null ? 0 : 1).ToList();
        }

        // ---- asking
        static Dictionary<string, object> Ask(string path, params string[] query)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12; var q = new StringBuilder("?apikey=" + Uri.EscapeDataString(Key()));
            for (int i = 0; i < query.Length; i += 2) q.Append("&" + Uri.EscapeDataString(query[i]) + "=" + Uri.EscapeDataString(query[i + 1]));
            try
            {
                var d = json.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(Get(Server + path + q, 8000000)));
                if (d == null) throw new Failure("TheGamesDB sent an empty answer."); lock (gate) Kept.Left = Num(d, "remaining_monthly_allowance") + Num(d, "extra_allowance"); return d;
            }
            catch (WebException e)
            {
                var r = e.Response as HttpWebResponse; int code = r == null ? 0 : (int)r.StatusCode;
                throw new Failure(code == 401 || code == 403 ? "TheGamesDB refused: the key is wrong or this month's lookups are used up." : code == 0 ? "Could not reach TheGamesDB (" + e.Status + ")." : "TheGamesDB answered with error " + code + ".");
            }
            catch (ArgumentException) { throw new Failure("TheGamesDB sent an answer that makes no sense."); }
            catch (InvalidOperationException) { throw new Failure("TheGamesDB sent an answer that makes no sense."); }
        }
        static byte[] Get(string url, int limit)
        {
            var r = (HttpWebRequest)WebRequest.Create(url); r.UserAgent = "Lounge"; r.Timeout = r.ReadWriteTimeout = 20000; r.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (var a = r.GetResponse()) using (var s = a.GetResponseStream()) using (var m = new MemoryStream())
            {
                var b = new byte[65536]; int n; while ((n = s.Read(b, 0, b.Length)) > 0) { m.Write(b, 0, n); if (m.Length > limit) throw new Failure("TheGamesDB sent a file that is too large."); } return m.ToArray();
            }
        }
        static object At(object d, params string[] path) { foreach (var p in path) { var m = d as Dictionary<string, object>; if (m == null || !m.TryGetValue(p, out d)) return null; } return d; }
        static int Num(object d, string k) { var v = At(d, k); int n; return v != null && int.TryParse(v.ToString(), out n) ? n : 0; }
        static string Str(object d, string k) { var v = At(d, k) as string; return string.IsNullOrWhiteSpace(v) ? null : WebUtility.HtmlDecode(v).Trim(); }

        static List<Match> Read(Dictionary<string, object> d)
        {
            var all = new List<Match>(); var games = At(d, "data", "games") as IEnumerable; if (games == null) return all;
            string root = At(d, "include", "boxart", "base_url", "large") as string ?? At(d, "include", "boxart", "base_url", "original") as string;
            foreach (var g in games)
            {
                string over = Str(g, "overview"); if (over != null && over.Length > 1200) over = over.Substring(0, 1200);
                var m = new Match { Info = new DbInfo { Found = true, Db = Num(g, "id"), Title = Str(g, "game_title") ?? "?", Released = Str(g, "release_date"), Rating = Str(g, "rating"), Overview = over, Players = Num(g, "players"), Checked = DateTimeOffset.UtcNow.ToUnixTimeSeconds() } };
                m.Names.Add(m.Info.Title); var alt = At(g, "alternates") as IEnumerable; if (alt != null && !(alt is string)) foreach (var a in alt) if (a is string) m.Names.Add((string)a);
                var art = At(d, "include", "boxart", "data", m.Info.Db.ToString()) as IEnumerable;
                if (art != null && root != null) foreach (var a in art)
                    {
                        string f = Str(a, "filename"), side = Str(a, "side"); if (f == null || Str(a, "type") != "boxart") continue;
                        if (side == "front" && m.Front == null) m.Front = root + f; if (side == "back" && m.Back == null) m.Back = root + f;
                    }
                m.Info.Art = m.Front; all.Add(m);         // the public address of the front, shown on Discord
            }
            return all;
        }
        // everything: also search by name when the disc number is known, since the site has some numbers filed under the wrong game
        public static List<Match> Search(Game g, bool everything = false)
        {
            string p = PlatformOf(g).ToString(); var hits = new List<Match>();
            if (g.Serial != null) hits = Read(Ask("/v1/Games/ByGameUniqueID", "uid", g.Serial, "filter[platform]", p, "fields", Fields, "include", "boxart"));
            if (hits.Count > 0 && !everything) { foreach (var h in hits) h.Names.Add(g.Title); return hits; }    // the disc's own number: certain
            var named = Read(Ask("/v1.1/Games/ByGameName", "name", Plain(g.Title), "filter[platform]", p, "fields", Fields, "include", "boxart"));
            return hits.Concat(named.Where(n => hits.All(h => h.Info.Db != n.Info.Db))).ToList();
        }
        // Only a match by name or disc number counts; a wrong box is worse than none. The game's menu lets the user choose instead.
        static Match Best(Game g, List<Match> hits)
        {
            string want = Library.Key(g.Title); return hits.Where(h => h.Names.Any(n => Library.Key(n) == want)).OrderByDescending(h => (h.Front != null ? 2 : 0) + (h.Back != null ? 1 : 0)).FirstOrDefault();
        }

        // ---- keeping
        static bool Picture(string url, string file, out double shape)
        {
            shape = 0; if (url == null) return false; var u = new Uri(url);
            if (Server.StartsWith("https:") && (u.Scheme != "https" || u.Host != "thegamesdb.net" && !u.Host.EndsWith(".thegamesdb.net"))) return false;
            try
            {
                var d = Get(url, 25000000); bool jpg = d.Length > 1000 && d[0] == 0xFF && d[1] == 0xD8, png = d.Length > 1000 && d[0] == 0x89 && d[1] == 0x50; if (!jpg && !png) return false;
                var f = BitmapDecoder.Create(new MemoryStream(d), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0]; shape = (double)f.PixelWidth / f.PixelHeight;
                File.Delete(file + ".jpg"); File.Delete(file + ".png"); File.WriteAllBytes(file + (jpg ? ".jpg" : ".png"), d); return true;
            }
            catch (WebException e) { Store.Log("TheGamesDB picture: " + e.Status); return false; }
            catch (NotSupportedException) { return false; }
            catch (FileFormatException) { return false; }
        }
        public static void Keep(Game g, Match m)
        {
            var i = m == null ? new DbInfo { Checked = DateTimeOffset.UtcNow.ToUnixTimeSeconds() } : m.Info; string b = Library.ArtBase(g); double shape;
            foreach (var old in new[] { "-dbfront.jpg", "-dbfront.png", "-dbback.jpg", "-dbback.png" }) File.Delete(b + old);
            if (m != null)
            {
                var kind = Consoles.Of(g.Platform); double want = kind == null ? .71 : kind.Shape; i.FrontBox = Picture(m.Front, b + "-dbfront", out shape) && shape > .685 && shape < .74;      // the shape of a DVD case: a scan of a real box
                if (Picture(m.Back, b + "-dbback", out shape) && (shape < want * .84 || shape > want * 1.2)) { File.Delete(b + "-dbback.jpg"); File.Delete(b + "-dbback.png"); }
            }
            lock (gate) Kept.Games[g.Id] = i; Save();
        }
        static string Pic(string b) { return File.Exists(b + ".jpg") ? b + ".jpg" : File.Exists(b + ".png") ? b + ".png" : null; }
        public static void Apply(Game g)
        {
            DbInfo i; lock (gate) if (!Kept.Games.TryGetValue(g.Id, out i) || !i.Found) return; string b = Library.ArtBase(g), front = Pic(b + "-dbfront");
            g.Info = i; g.Back = Pic(b + "-dbback"); if (front != null && (g.Cover == null || g.Cover == front || Store.Settings.DbFronts && !g.Boxed)) { g.Cover = front; g.Boxed = i.FrontBox; }
        }
        // Returns how many were found. Stops when the allowance runs out.
        public static int Fetch(List<Game> todo, Action<int, int> progress, Action<Game> done)
        {
            int found = 0; Stop = false;
            for (int n = 0; n < todo.Count && !Stop; n++)
            {
                progress(n + 1, todo.Count); var m = Best(todo[n], Search(todo[n])); Keep(todo[n], m); if (m != null) { found++; done(todo[n]); }
                if (Left <= 1 && n + 1 < todo.Count) throw new Failure(found + " found. This month's lookups are used up; carry on when they renew."); Thread.Sleep(350);
            }
            return found;
        }
        public static void Check() { Ask("/v1/Games/ByGameID", "id", "1"); Save(); }
    }
}
