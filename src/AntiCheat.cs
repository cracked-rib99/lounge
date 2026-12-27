using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Lounge
{
    // Which PC games have anti-cheat, from the public AreWeAntiCheatYet list. A copy is built in; a newer one is fetched once a week.
    // The whole list is fetched and searched here, so nothing about your games is sent.
    static class AntiCheat
    {
        public static string Source = "https://raw.githubusercontent.com/AreWeAntiCheatYet/AreWeAntiCheatYet/HEAD/games.json"; const int Least = 500;
        class Book { public readonly Dictionary<string, string> Ids = new Dictionary<string, string>(), Names = new Dictionary<string, string>(); public int Count; }
        static volatile Book book; static readonly object gate = new object(), fetching = new object();
        static string Saved { get { return Path.Combine(Store.DataDir, "anticheat.txt"); } }
        public static int Count { get { return Get().Count; } }

        static string Key(string s) { s = Regex.Replace(s, @"\s*\((19|20)\d\d\)\s*$", ""); return new string(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()); }
        static Book Read(string text)
        {
            var b = new Book();
            foreach (var line in text.Split('\n'))
            {
                var p = line.TrimEnd('\r').Split('\t'); if (line.StartsWith("#") || p.Length != 3 || p[2] == "") continue; b.Count++;
                if (p[1] != "") b.Ids[p[1]] = p[2]; string k = Key(p[0]); if (k != "") b.Names[k] = p[2];
            }
            return b;
        }
        static Book Get()
        {
            if (book != null) return book;
            lock (gate)
            {
                if (book != null) return book; Book b = null;
                try { if (File.Exists(Saved)) b = Read(File.ReadAllText(Saved)); } catch (Exception e) { Store.Log("Anti-cheat list: " + e.Message); }
                if (b == null || b.Count < Least) using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("anticheat.txt"))) b = Read(r.ReadToEnd());
                return book = b;
            }
        }
        // The name of the anti-cheat, or null. Console games run in an emulator, whatever their PC version has.
        public static string Of(Game g)
        {
            if (Consoles.Of(g.Platform) != null) return null; var b = Get(); string s;
            return g.SteamId != null && b.Ids.TryGetValue(g.SteamId, out s) || b.Names.TryGetValue(Key(g.Title), out s) ? s.Split(',')[0] : null;
        }

        public static volatile bool Busy;
        public static long When { get { try { return File.Exists(Saved) ? new DateTimeOffset(File.GetLastWriteTimeUtc(Saved)).ToUnixTimeSeconds() : 0; } catch (IOException) { return 0; } } }     // of the last update, 0 for the built-in copy
        // True when a newer list was fetched and saved. "now" does not wait for the week to pass.
        public static Task<bool> Update(bool now = false)
        {
            return Task.Run(() =>
            {
                lock (fetching) try
                {
                    if (!now && File.Exists(Saved) && DateTime.UtcNow - File.GetLastWriteTimeUtc(Saved) < TimeSpan.FromDays(7)) return false; Busy = true;
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; string json;
                    using (var w = new WebClient { Encoding = Encoding.UTF8 }) { w.Headers["User-Agent"] = "Lounge"; json = w.DownloadString(Source); }
                    string made = Convert(json); var b = Read(made); if (b.Count < Least) { Store.Log("Anti-cheat list: only " + b.Count + " games, kept the old one"); return false; }
                    File.WriteAllText(Saved + ".new", made); File.Delete(Saved); File.Move(Saved + ".new", Saved); book = b; return true;
                }
                catch (Exception e) { Store.Log("Anti-cheat list: " + e.Message); return false; }      // offline: the copy at hand will do
                finally { Busy = false; }
            });
        }
        static string Convert(string json)
        {
            var t = new StringBuilder("# From https://github.com/AreWeAntiCheatYet/AreWeAntiCheatYet (MIT licence)\n"); Func<object, string> clean = o => Regex.Replace(System.Convert.ToString(o) ?? "", @"\s+", " ").Trim();
            foreach (var x in new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<List<Dictionary<string, object>>>(json))
            {
                object name, kinds, ids, steam = null; x.TryGetValue("name", out name); x.TryGetValue("anticheats", out kinds); if (x.TryGetValue("storeIds", out ids) && ids is Dictionary<string, object>) ((Dictionary<string, object>)ids).TryGetValue("steam", out steam);
                var list = kinds as System.Collections.IEnumerable; if (list == null) continue; string all = string.Join(", ", list.Cast<object>().Select(clean)); if (all != "") t.Append(clean(name)).Append('\t').Append(clean(steam)).Append('\t').Append(all).Append('\n');
            }
            return t.ToString();
        }
    }
}
