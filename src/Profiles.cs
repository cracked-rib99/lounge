using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

namespace Lounge
{
    // One thing a game needs: a line of profiles.txt.
    class Fix
    {
        public string Platform, What, Name, Why; public HashSet<string> Serials; public Regex Named;
        public bool Note { get { return What == "note"; } }
        public string[] Listed { get { return What.StartsWith("fix ") ? What.Substring(4).Split(new[] { ", " }, StringSplitOptions.None) : new string[0]; } }
        public string Option { get { return What.StartsWith("set ") ? What.Substring(4, What.IndexOf('=') - 4) : null; } }
        public string Value { get { return What.Substring(What.IndexOf('=') + 1); } }
    }

    // The profile of a game: what was found out about it, less what the player has switched off. Settings chosen for the game itself (GameState.Core) count before it.
    static class Profiles
    {
        static readonly Lazy<Fix[]> all = new Lazy<Fix[]>(() => { using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("profiles.txt"))) return Read(r.ReadToEnd()); });
        static Fix[] Read(string t)
        {
            return t.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l != "" && l[0] != '#').Select(l => l.Split('\t')).Where(p => p.Length < 6 || !Ps2Core.Own).Select(p => new Fix { Platform = p[0], What = p[2], Name = p[3], Why = p[4],
                Serials = new HashSet<string>(p[1][0] == '~' ? new string[0] : p[1].Split(' ')), Named = p[1][0] == '~' ? new Regex(p[1].Substring(1), RegexOptions.IgnoreCase) : null }).ToArray();
        }
        static readonly ConcurrentDictionary<string, Fix[]> seen = new ConcurrentDictionary<string, Fix[]>();
        // All that is known about a game, switched on or not.
        public static Fix[] Of(Game g)
        {
            if (g == null || g.Rom == null) return new Fix[0];
            return seen.GetOrAdd(g.Platform + "|" + g.Serial + "|" + g.Title + "|" + g.Rom, k => all.Value.Where(f => f.Platform == g.Platform && (f.Named != null ? f.Named.IsMatch(g.Title + " " + Path.GetFileName(g.Rom)) : g.Serial != null && f.Serials.Contains(g.Serial.ToUpperInvariant()))).ToArray());
        }
        public static bool Whole(Game g) { return Store.Settings.AutoGames && !g.State.NoAuto; }
        static bool Off(Game g, Fix f) { var o = g.State.Off; return o != null && o.Contains(f.Name); }
        public static bool Used(Game g, Fix f) { return !f.Note && Whole(g) && !Off(g, f); }
        public static bool Does(Game g, string own) { return Of(g).Any(f => f.What == "own " + own && Used(g, f)); }
        public static bool Option(Game g, string key, out string v) { var f = Of(g).FirstOrDefault(x => x.Option == key && Used(g, x)); v = f == null ? null : f.Value; return f != null; }
        // The game's thread may be reading, so the list is replaced as a whole.
        public static void Turn(Game g, Fix f) { var l = (g.State.Off ?? new List<string>()).Where(x => x != f.Name).ToList(); if (!Off(g, f)) l.Add(f.Name); g.State.Off = l.Count == 0 ? null : l; }

        // ---- for the list of the PlayStation 2 core
        public static IEnumerable<string> Listed { get { return all.Value.Where(f => f.Listed.Length > 0).SelectMany(f => f.Serials).Distinct(); } }
        public static IEnumerable<Fix> Lines(string serial) { return all.Value.Where(f => f.Listed.Length > 0 && f.Serials.Contains(serial)); }
        // Which of these a game goes without, as text: number:name,name. Empty for nearly all.
        public static string Without(Game g) { var o = Of(g).Where(f => f.Listed.Length > 0 && Off(g, f)).Select(f => f.Name).ToArray(); return o.Length == 0 ? "" : g.Serial.ToUpperInvariant() + ":" + string.Join(",", o); }

        public static string Sum(Game g)
        {
            int fixes = Of(g).Count(f => Used(g, f)), own = g.State.Core == null ? 0 : g.State.Core.Count; var s = new List<string>(); if (!Whole(g)) s.Add("Off"); if (fixes > 0) s.Add(fixes + (fixes == 1 ? " fix" : " fixes")); if (own > 0) s.Add(own + " of your own"); if (s.Count == 0 && Of(g).Any(f => f.Note)) s.Add("Known fault");
            return s.Count == 0 ? "Recommended" : string.Join(", ", s);
        }
    }

    // Since settings belong to single games, a game begins with what is recommended for it: the lists of PCSX2 and DuckStation, and what Lounge found out. What was set before for all games of these
    // two consoles would stand in the way, so it is put aside once. Other consoles have no such list for Lounge to read, so there it stays. All of it can be brought back.
    static class Recommended
    {
        public class Before { public Dictionary<string, string> All = new Dictionary<string, string>(); public Dictionary<string, Dictionary<string, string>> Core = new Dictionary<string, Dictionary<string, string>>(); public Dictionary<string, List<string>> Off = new Dictionary<string, List<string>>(); public List<string> NoAuto = new List<string>(); public bool AutoGames = true; }
        const string File1 = "settings-before.json"; static bool Listed(string key) { return (key.StartsWith("pcsx2_") || key.StartsWith("swanstation_") || key.StartsWith("lounge_")) && !Player.Shared(key); }
        public static void Start()
        {
            if (Store.Settings.Recommended > 0) return; string f = Path.Combine(Store.DataDir, File1); if (File.Exists(f) || File.Exists(f + ".used")) { Store.Settings.Recommended = 1; Store.SaveSettings(); return; }      // an older Lounge in the same folder forgot that it is done
            var b = new Before { AutoGames = Store.Settings.AutoGames };
            foreach (var x in Store.Settings.CoreOptions.Where(x => Listed(x.Key)).ToList()) { b.All[x.Key] = x.Value; Store.Settings.CoreOptions.Remove(x.Key); }
            foreach (var s in Store.States)
            {
                var g = s.Value; if (g == null) continue; if (g.Core != null) { var mine = g.Core.Where(x => Listed(x.Key)).ToDictionary(x => x.Key, x => x.Value); if (mine.Count > 0) { b.Core[s.Key] = mine; var rest = g.Core.Where(x => !Listed(x.Key)).ToDictionary(x => x.Key, x => x.Value); g.Core = rest.Count == 0 ? null : rest; } }
                if (g.Off != null) { b.Off[s.Key] = g.Off; g.Off = null; } if (g.NoAuto) { b.NoAuto.Add(s.Key); g.NoAuto = false; }
            }
            Store.Settings.AutoGames = true; Store.Settings.Recommended = 1; if (b.All.Count + b.Core.Count + b.Off.Count + b.NoAuto.Count > 0 || !b.AutoGames) { Store.Write(File1, b); Store.SaveStates(); Store.Log("Recommended settings: " + b.All.Count + " settings for all games and those of " + b.Core.Count + " single games put aside"); } Store.SaveSettings();
        }
        public static bool Can { get { return File.Exists(Path.Combine(Store.DataDir, File1)); } }
        public static void Undo()
        {
            var b = Store.Read<Before>(File1); if (b == null) return; foreach (var x in b.All) Store.Settings.CoreOptions[x.Key] = x.Value; Store.Settings.AutoGames = b.AutoGames;
            foreach (var x in b.Core) { var g = Of(x.Key); var d = g.Core == null ? new Dictionary<string, string>() : new Dictionary<string, string>(g.Core); foreach (var y in x.Value) d[y.Key] = y.Value; g.Core = d; } foreach (var x in b.Off) Of(x.Key).Off = x.Value; foreach (var x in b.NoAuto) Of(x).NoAuto = true;
            Store.SaveSettings(); Store.SaveStates(); string f = Path.Combine(Store.DataDir, File1); File.Delete(f + ".used"); File.Move(f, f + ".used"); Player.Reread();
        }
        static GameState Of(string id) { lock (Store.States) { GameState g; if (!Store.States.TryGetValue(id, out g) || g == null) Store.States[id] = g = new GameState(); return g; } }
    }

    partial class MainWindow
    {
        // What the profile holds, above the settings: a switch for the whole, then one for each thing found.
        void ProfileItems(Game g, List<MenuItemDef> m, int known)
        {
            bool list = AutoGames.Covers(g.Platform); var found = Profiles.Of(g); if (!list && found.Length == 0) return;
            if (list || found.Any(f => !f.Note)) m.Add(I("Use this profile", () => Player.Auto(g), !Store.Settings.AutoGames ? "Off for all games" : g.State.NoAuto ? "Off" : "On", true));
            foreach (var x in found) { var f = x; if (f.Note) m.Add(I(f.Name, () => Toast(f.Why), "No fix yet", true)); else m.Add(I(f.Name + ": " + char.ToLowerInvariant(f.Why[0]) + f.Why.Substring(1), () => Player.TurnFix(g, f), Player.Instead(g, f) ? "Your setting counts" : Profiles.Used(g, f) ? "On" : "Off", true)); }
            if (!list) return; int n = NewerFixes.Lines(g).Count; bool two = g.Platform == "PlayStation 2"; string from = two ? "PCSX2" : "DuckStation";
            if (AutoGames.When == 0) m.Add(I("From " + from + "'s list", () => UpdateGames(true), "No list yet", true)); else if (n > 0) m.Add(I("From PCSX2's list", () => ListMenu(g), !Profiles.Whole(g) ? "Off" : n + (n == 1 ? " fix" : " fixes"), true)); else if (known == 0) m.Add(I("From " + from + "'s list", () => Toast(from + " lists nothing special for this game"), "None needed", true));
        }
        void ListMenu(Game g)
        {
            menu.Show("From PCSX2's list", g.Title + ". These come with the core or from PCSX2's newest list, and go on and off with the whole profile.", () => NewerFixes.Lines(g).Select(l => I(l.Key, () => Toast(l.Value == "" ? l.Key : l.Value), l.Value == "" ? "" : Profiles.Whole(g) ? "Why?" : "Off", true)).ToList());
        }
        // Every game whose profile holds more than the lists say.
        void ProfilesMenu()
        {
            menu.Show("Game profiles", "Games with something found by Lounge or set by you. Every other console game has a profile too, in its own menu.", () =>
            {
                var l = All.Where(g => Player.Can(g) && (Profiles.Of(g).Length > 0 || g.State.Core != null && g.State.Core.Count > 0 || g.State.NoAuto)).OrderBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
                return l.Count == 0 ? new List<MenuItemDef> { I("None yet", () => { }, null, true) } : l.Select(g => I(g.Title, () => OneGame(g), Profiles.Sum(g), true)).ToList();
            });
        }
    }
}
