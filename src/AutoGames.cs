using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;

namespace Lounge
{
    // What single games need, from the lists of PCSX2 and DuckStation, as options of the cores Lounge plays them with. The cores bring fixes of their own and apply them;
    // this adds what they leave to the player. Only the part that is used is kept, in data\gamesettings.txt: number, tab, option=value, tab, ...
    static class AutoGames
    {
        const string Ps2 = "https://raw.githubusercontent.com/PCSX2/pcsx2/HEAD/bin/resources/GameIndex.yaml", Ps1 = "https://raw.githubusercontent.com/stenzek/duckstation/HEAD/data/resources/gamedb.yaml";
        public const string Blend = "pcsx2_blending_accuracy", Flat = "flat"; public static readonly string[] Blends = { "Minimum", "Basic", "Medium", "High", "Full", "Maximum" }; const int Least = 5000, Version = 2;
        static volatile Dictionary<string, Dictionary<string, string>> book; static readonly object gate = new object(), fetching = new object(); public static volatile bool Busy;
        static string Saved { get { return Path.Combine(Store.DataDir, "gamesettings.txt"); } }
        public static long When { get { try { return File.Exists(Saved) ? new DateTimeOffset(File.GetLastWriteTimeUtc(Saved)).ToUnixTimeSeconds() : 0; } catch (IOException) { return 0; } } }
        public static bool Covers(string platform) { return platform == "PlayStation" || platform == "PlayStation 2"; }
        static string Key(string platform, string serial) { return (platform == "PlayStation" ? "1 " : "2 ") + serial.ToUpperInvariant(); }

        static Dictionary<string, Dictionary<string, string>> Get()
        {
            if (book != null) return book;
            lock (gate)
            {
                if (book != null) return book; var b = new Dictionary<string, Dictionary<string, string>>();
                try { if (File.Exists(Saved)) b = Read(File.ReadAllText(Saved)); } catch (Exception e) { Store.Log("Game settings: " + e.Message); } return book = b;
            }
        }
        static Dictionary<string, Dictionary<string, string>> Read(string text)
        {
            var b = new Dictionary<string, Dictionary<string, string>>(); foreach (var line in text.Split('\n').Where(l => !l.StartsWith("#")))
            {
                var p = line.TrimEnd('\r').Split('\t'); if (p.Length < 2) continue; var d = new Dictionary<string, string>(); foreach (var x in p.Skip(1)) { int at = x.IndexOf('='); if (at > 0) d[x.Substring(0, at)] = x.Substring(at + 1); } b[p[0]] = d;
            }
            return b;
        }
        static readonly Dictionary<string, string> none = new Dictionary<string, string>();
        // The options for a game; empty when there are none, or the player does not want them.
        public static Dictionary<string, string> Of(Game g)
        {
            Dictionary<string, string> d; return g == null || g.Serial == null || !Store.Settings.AutoGames || g.State.NoAuto || !Covers(g.Platform) || !Get().TryGetValue(Key(g.Platform, g.Serial), out d) ? none : d;
        }
        public static int Count(IEnumerable<Game> all) { return all.Count(g => Player.Can(g) && (Of(g).Count > 0 || NewerFixes.Has(g))); }

        // ---- fetching
        // Null when nothing newer was there, else what to say. "now" does not wait for the week to pass.
        public static Task<string> Update(bool now)
        {
            return Task.Run(() =>
            {
                lock (fetching) try
                {
                    string old = File.Exists(Saved) ? File.ReadAllText(Saved) : ""; var tags = Regex.Match(old, "^# version " + Version + " (\\S+) (\\S+)"); if (!now && tags.Success && DateTime.UtcNow - File.GetLastWriteTimeUtc(Saved) < TimeSpan.FromDays(7)) return null; Busy = true;
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; string t2 = tags.Groups[1].Value, t1 = tags.Groups[2].Value; if (!File.Exists(NewerFixes.Raw)) t2 = ""; string two = Fetch(Ps2, ref t2), one = Fetch(Ps1, ref t1);
                    if (two == null && one == null) { File.SetLastWriteTimeUtc(Saved, DateTime.UtcNow); return "The game settings are up to date"; }
                    var lines = old.Split('\n').Where(l => l.StartsWith("1 ") && one == null || l.StartsWith("2 ") && two == null).ToList(); if (two != null) lines.AddRange(Convert(two, "2 ", Two)); if (one != null) lines.AddRange(Convert(one, "1 ", One));
                    if (two != null) { File.WriteAllText(NewerFixes.Raw + ".new", two, new UTF8Encoding(false)); File.Delete(NewerFixes.Raw); File.Move(NewerFixes.Raw + ".new", NewerFixes.Raw); NewerFixes.Build(Player.Dll(Player.Of("PlayStation 2"))); }
                    string made = "# version " + Version + " " + t2 + " " + t1 + "\n# From the game lists of PCSX2 and DuckStation, for this PC only\n" + string.Join("\n", lines.Select(l => l.TrimEnd('\r'))) + "\n";
                    File.WriteAllText(Saved + ".new", made); File.Delete(Saved); File.Move(Saved + ".new", Saved); book = Read(made); return "Game settings updated";
                }
                catch (Exception e) { Store.Log("Game settings: " + e.Message); return now ? "Could not update the game settings. The ones from before are still used." : null; }      // offline: next time
                finally { Busy = false; }
            });
        }
        // Null when it is the one from last time.
        static string Fetch(string url, ref string tag)
        {
            var r = (HttpWebRequest)WebRequest.Create(url); r.UserAgent = "Lounge"; r.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate; r.Timeout = r.ReadWriteTimeout = 30000; if (tag.StartsWith("\"") || tag.StartsWith("W/")) r.Headers["If-None-Match"] = tag;
            try { using (var a = (HttpWebResponse)r.GetResponse()) using (var s = new StreamReader(a.GetResponseStream(), Encoding.UTF8)) { string t = s.ReadToEnd(), e = a.Headers["ETag"]; tag = string.IsNullOrEmpty(e) || e.Contains(" ") ? "-" : e; return t; } }
            catch (WebException e) { var a = e.Response as HttpWebResponse; if (a != null && a.StatusCode == HttpStatusCode.NotModified) return null; throw; }
        }
        // Both lists have a game's number at the start of a line, groups two spaces in, and what belongs to them four.
        static List<string> Convert(string text, string kind, Action<string, string, string, Dictionary<string, string>> take)
        {
            var made = new List<string>(); string id = null, group = ""; int count = 0; var d = new Dictionary<string, string>(); Action end = () => { d.Remove("analog?"); if (id != null && d.Count > 0) made.Add(kind + id + "\t" + string.Join("\t", d.Select(x => x.Key + "=" + x.Value))); d.Clear(); };
            foreach (var raw in text.Split('\n'))
            {
                string line = raw.TrimEnd('\r'); int hash = line.IndexOf(" #"); if (hash >= 0) line = line.Substring(0, hash); line = line.TrimEnd(); if (line == "" || line[0] == '#') continue;
                if (line[0] != ' ') { end(); var m = Regex.Match(line, @"^([A-Z]{4}-\d{5}):$", RegexOptions.IgnoreCase); id = m.Success ? m.Groups[1].Value.ToUpperInvariant() : null; if (id != null) count++; group = ""; continue; }
                if (id == null) continue; if (line.StartsWith("  ") && line.Length > 2 && line[2] != ' ') { group = line.Trim().TrimEnd(':'); continue; } if (!line.StartsWith("    ") || line.Length < 6 || line[4] == ' ') continue;
                string x = line.Substring(4); if (x.StartsWith("- ")) take(group, x.Substring(2).Trim('"'), "", d); else { int at = x.IndexOf(':'); if (at > 0) take(group, x.Substring(0, at), x.Substring(at + 1).Trim().Trim('"'), d); }
            }
            end(); if (count < Least) throw new InvalidDataException("the list has only " + count + " games"); return made;
        }
        static void Two(string group, string key, string v, Dictionary<string, string> d)
        {
            int n; if (!int.TryParse(v, out n)) return;
            if (group == "gsHWFixes" && key == "recommendedBlendingLevel" && n > 0 && n < Blends.Length) d[Blend] = Blends[n];
            if (group == "speedHacks" && key == "mtvu" && n == 0) d["pcsx2_mtvu"] = "disabled"; if (group == "speedHacks" && key == "instantVU1" && n == 0) d["pcsx2_instant_vu1"] = "disabled";
            if (group == "speedHacks" && key == "eeCycleRate") { string s = n == -3 ? "50% (Underclock)" : n == -2 ? "60% (Underclock)" : n == -1 ? "75% (Underclock)" : n == 1 ? "130% (Overclock)" : n == 2 ? "180% (Overclock)" : n == 3 ? "300% (Overclock)" : null; if (s != null) d["pcsx2_ee_cycle_rate"] = s; }
        }
        static readonly Dictionary<string, string> traits = new Dictionary<string, string> {
            { "DisableWidescreen", Flat + "=1" }, { "ForcePGXPCPUMode", "GPU_PGXPCPU=true" }, { "DisablePGXP", "GPU_PGXPEnable=false" }, { "DisablePGXPCulling", "GPU_PGXPCulling=false" }, { "DisableUpscaling", "GPU_ResolutionScale=1" }, { "DisableTrueColor", "GPU_TrueColor=false" },
            { "DisableTextureFiltering", "GPU_TextureFilter=Nearest" }, { "DisableSpriteTextureFiltering", "GPU_TextureFilter=Nearest" }, { "ForceInterpreter", "CPU_ExecutionMode=Interpreter" }, { "ForceRecompilerICache", "CPU_RecompilerICache=true" }, { "ForceSoftwareRenderer", "GPU_Renderer=Software" },
            { "ForceSoftwareRendererForReadbacks", "GPU_UseSoftwareRendererForReadbacks=true" }, { "ForceDeinterlacing", "GPU_DisableInterlacing=false" }, { "DisableCDROMReadSpeedup", "CDROM_ReadSpeedup=1" }, { "DisableMultitap", "ControllerPorts_MultitapMode=Disabled" } };
        const string Analog = "swanstation_Controller1_ForceAnalog";
        static void One(string group, string key, string v, Dictionary<string, string> d)
        {
            string t; Action<string, string> set = (k, x) => d["swanstation_" + k] = x;
            if (group == "controllers" && key == "AnalogController" && !d.ContainsKey("analog?")) d[Analog] = "true";
            if (group == "traits" && key == "DisableAutoAnalogMode") { d.Remove(Analog); d["analog?"] = ""; }
            if (group == "traits" && traits.TryGetValue(key, out t)) { int at = t.IndexOf('='); d[(t.StartsWith(Flat) ? "" : "swanstation_") + t.Substring(0, at)] = t.Substring(at + 1); }
            if (group != "settings") return; double n; bool number = double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out n);
            if (key == "gpuPGXPPreserveProjFP") set("GPU_PGXPPreserveProjFP", v); if (key == "gpuPGXPTolerance" && number) set("GPU_PGXPTolerance", n.ToString("0.0", CultureInfo.InvariantCulture)); if (key == "cpuOverclockPercent" && number) set("CPU_Overclock", v);
            if (key == "displayActiveStartOffset" && number) set("Display_ActiveStartOffset", v); if (key == "displayActiveEndOffset" && number) set("Display_ActiveEndOffset", v); if (key == "displayLineStartOffset" && number) set("Display_LineStartOffset", v); if (key == "displayLineEndOffset" && number) set("Display_LineEndOffset", v);
        }
    }

    partial class MainWindow
    {
        void UpdateGames(bool now)
        {
            if (now) Toast("Looking for newer game settings"); AutoGames.Update(now).ContinueWith(t => Post(() => { menu.Refresh(); if (now && t.Result != null) Toast(t.Result.StartsWith("Could") ? t.Result : t.Result + ": " + AutoGames.Count(All) + " of your games have some"); }));
        }
        // The settings of one game Lounge plays itself: chosen here, else automatic, else as for the console.
        void OneGame(Game g, bool all = false)
        {
            var u = Player.Of(g.Platform); var list = Player.Listed(u); if (list == null) { Toast("Quit the game first"); return; }
            menu.Show(all ? "All settings for this game" : "Settings for this game", g.Title + (all ? "" : ". All else goes as set for " + u.Name + "."), () =>
            {
                var m = new List<MenuItemDef>(); var auto = list.Where(c => Player.From(c, g) == 2).ToList(); bool flat = Player.Shapes(u.Platform) && AutoGames.Of(g).ContainsKey(AutoGames.Flat); int known = list.Count(c => Player.Automatic(c, g)) + (flat ? 1 : 0);
                if (!all)
                {
                    if (AutoGames.Covers(g.Platform)) m.Add(I("Automatic settings", () => Player.Auto(g), !Store.Settings.AutoGames ? "Off for all games" : g.State.NoAuto ? "Off" : AutoGames.When == 0 ? "No list yet" : known == 0 ? NewerFixes.Has(g) ? "On, newer fixes" : "On, none needed" : "On, " + known + (known == 1 ? " setting" : " settings") + (NewerFixes.Has(g) ? ", newer fixes" : ""), true));
                    if (Player.Shapes(u.Platform)) m.Add(I("Picture shape", () => Player.Turn(g), Player.TurnSay(g), true));
                }
                var show = all ? list : auto.Concat(list.Where(c => Player.From(c, g) == 1)).Concat(u.Main.Select(k => list.FirstOrDefault(c => c.Key == k)).Where(c => c != null)).Distinct().ToList();
                foreach (var c in show) { var one = c; m.Add(I(Player.Title(c), () => OneChoice(g, one), Player.Say(c, g), true)); }
                if (all) return m; m.Add(I("All settings", () => OneGame(g, true), list.Count.ToString(), true)); m.Add(I("Settings for every game", () => CoreMenu(u), u.Name, true)); int n = g.State.Core == null ? 0 : g.State.Core.Count; if (n > 0) m.Add(I("Back to the usual", () => { Player.Drop(g, list); Toast(g.Title + " has no settings of its own any more"); }, n + (n == 1 ? " change" : " changes"), true)); return m;
            }, all ? null : (Action)AskRestart);
        }
        void OneChoice(Game g, Core.Choice c)
        {
            int from = Player.From(c, g); string now = Player.Value(c.Key, g) ?? c.Values[0]; string usual = Player.Without(c, g); bool auto = Player.Automatic(c, g);
            menu.Show(Player.Title(c), g.Title, () => new[] { I((auto ? "Automatic: " : "As usual: ") + Player.Show(usual), () => { Player.Own(g, c, null); menu.Back(); }, from != 1 ? "Chosen" : null, true) }.Concat(c.Values.Select(v => I(Player.Show(v), () => { Player.Own(g, c, v); menu.Back(); }, from == 1 && v == now ? "Chosen" : null, true))).ToList());
        }
    }
}
