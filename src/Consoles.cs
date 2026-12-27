using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Lounge
{
    public enum Box { Dvd, Card, Jewel }

    // What is known about a console: its files, its boxes and where TheGamesDB keeps it.
    public class Kind
    {
        public string Name, Folder, Cores = ""; public int Db; public double Shape; public Box Box; public string[] Ext, More = new string[0];   // Ext: found by scans; More: accepted when added by hand
        public bool Takes(string ext) { return Ext.Contains(ext) || More.Contains(ext); }
    }

    public static class Consoles
    {
        // In order of age. Folder: words that give a folder away. Shape: width over height of the front of a box.
        public static readonly List<Kind> All = new List<Kind>
        {
            K("Atari 2600", 22, .74, Box.Card, "atari|2600", ".a26", ".bin .zip", "stella"),
            K("NES", 7, .714, Box.Card, @"\bnes\b|famicom", ".nes .unf .fds", ".zip", "mesen fceumm nestopia"),
            K("Master System", 35, .75, Box.Dvd, "master ?system|\\bsms\\b", ".sms", ".zip", "genesis_plus_gx picodrive"),
            K("Arcade", 23, .708, Box.Card, "arcade|mame|fbneo", ".zip", ".7z .chd", "fbneo mame"),
            K("Sega Genesis", 18, .75, Box.Dvd, "genesis|mega ?drive", ".md .gen .smd", ".bin .zip", "genesis_plus_gx picodrive"),
            K("Game Boy", 4, 1, Box.Card, @"game ?boy$|\bgb\b", ".gb", ".zip", "gambatte mgba"),
            K("Neo Geo", 24, .75, Box.Dvd, "neo ?geo", ".neo", ".zip .cue .chd", "fbneo geolith"),
            K("Game Gear", 20, .75, Box.Card, "game ?gear", ".gg", ".zip", "genesis_plus_gx"),
            K("Super Nintendo", 6, 1.39, Box.Card, "snes|super nintendo|super famicom", ".sfc .smc", ".zip", "snes9x bsnes"),
            K("Sega CD", 21, .56, Box.Jewel, "sega ?cd|mega ?cd", ".cue .chd", ".iso", "genesis_plus_gx picodrive"),
            K("Saturn", 17, .56, Box.Jewel, "saturn", ".cue .chd .ccd", ".iso .mds", "mednafen_saturn kronos"),
            K("PlayStation", 10, 1, Box.Jewel, @"\bpsx\b|\bps1\b|playstation$|playstation 1", ".cue .chd .pbp .m3u", ".bin .img .iso .ecm", "swanstation mednafen_psx_hw pcsx_rearmed"),
            K("Nintendo 64", 3, 1.39, Box.Card, @"\bn64\b|nintendo ?64", ".z64 .n64 .v64", ".zip", "mupen64plus_next parallel_n64"),
            K("Game Boy Color", 41, 1, Box.Card, @"\bgbc\b|game ?boy color", ".gbc", ".zip", "gambatte mgba"),
            K("Dreamcast", 16, 1, Box.Jewel, "dreamcast", ".gdi .cdi .chd", ".cue", "flycast"),
            K("PlayStation 2", 11, .708, Box.Dvd, @"\bps2\b|playstation 2", ".iso .chd .cso .zso", ".bin .cue .mdf", "pcsx2"),
            K("Game Boy Advance", 5, 1, Box.Card, @"\bgba\b|advance", ".gba", ".zip", "mgba vba_next"),
            K("GameCube", 2, .708, Box.Dvd, @"game ?cube|\bgc\b|\bngc\b", ".iso .ciso .gcm .rvz .gcz", ".m3u", "dolphin"),
            K("Xbox", 14, .708, Box.Dvd, @"\bxbox\b", ".iso", ".xiso", ""),
            K("Nintendo DS", 8, 1.12, Box.Dvd, @"\bnds\b|nintendo ds|\bds\b", ".nds", ".dsi .zip", "melonds desmume"),
            K("PSP", 13, .585, Box.Dvd, @"\bpsp\b", ".iso .cso .chd .pbp", ".elf", "ppsspp"),
            K("Xbox 360", 15, .708, Box.Dvd, @"xbox ?360|\bx360\b", ".iso .xex .zar", ".god", ""),
            K("PlayStation 3", 12, .87, Box.Dvd, @"\bps3\b|playstation 3", ".iso", ".bin .self .elf", ""),
            K("Wii", 9, .708, Box.Dvd, @"\bwii\b", ".wbfs .iso .rvz .wad", ".ciso .gcz", "dolphin"),
            K("Nintendo 3DS", 4912, 1.12, Box.Dvd, @"\b3ds\b", ".3ds .cci .cxi", ".cia .app .3dsx", "citra"),
            K("PS Vita", 39, .77, Box.Dvd, "vita", ".vpk", ".zip", ""),
            K("Wii U", 38, .708, Box.Dvd, @"wii ?u", ".wua .wux .wud .rpx", "", ""),
            K("Switch", 4971, .62, Box.Dvd, "switch", ".nsp .xci .nca", ".nro .nso", ""),
        };
        static Kind K(string name, int db, double shape, Box box, string folder, string ext, string more, string cores)
        {
            Func<string, string[]> cut = s => s.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries); return new Kind { Name = name, Db = db, Shape = shape, Box = box, Folder = folder, Ext = cut(ext), More = cut(more), Cores = cores };
        }
        public static Kind Of(string name) { return All.FirstOrDefault(k => k.Name == name); }
        public static readonly string[] PcTypes = { ".exe", ".lnk", ".url", ".bat", ".cmd" };
        public static bool Playable(string file) { string e = Path.GetExtension(file).ToLowerInvariant(); return PcTypes.Contains(e) || All.Any(k => k.Takes(e)); }

        // Which consoles a file could be for, the likeliest first: what is on the disc, then its folder's name.
        public static List<Kind> Guess(string file)
        {
            string e = Path.GetExtension(file).ToLowerInvariant(), on = Disc.Read(file).System, path = Path.GetDirectoryName(file) ?? "";
            var may = All.Where(k => k.Takes(e)).ToList(); var sure = may.Where(k => k.Name == on).ToList(); if (sure.Count > 0) return sure;
            Func<Kind, int> near = k => { var parts = path.Split('\\'); for (int i = parts.Length - 1; i >= 0; i--) if (Regex.IsMatch(parts[i], k.Folder, RegexOptions.IgnoreCase)) return i; return -1; };
            return may.OrderByDescending(near).ThenBy(k => k.Ext.Contains(e) ? 0 : 1).ToList();
        }

        // How each emulator is told to open a game full screen. Anything else just gets the file.
        static readonly string[] Ways = {
            "pcsx2|-batch -fullscreen -- \"{rom}\"", "xemu|-full-screen -dvd_path \"{rom}\"", "dolphin|-b -C Dolphin.Display.Fullscreen=True -e \"{rom}\"", "duckstation|-batch -fullscreen \"{rom}\"", "ppsspp|--fullscreen \"{rom}\"",
            "mednafen|-video.fs 1 \"{rom}\"", "snes9x|-fullscreen \"{rom}\"", "mesen|\"{rom}\" --fullscreen", "rmg|--fullscreen --quit-after-emulation \"{rom}\"", "simple64|--nogui \"{rom}\"", "mupen64plus|--fullscreen \"{rom}\"", "ares|--fullscreen \"{rom}\"",
            "mgba|-f \"{rom}\"", "melonds|-f \"{rom}\"", "citra|-f \"{rom}\"", "azahar|-f \"{rom}\"", "lime3ds|-f \"{rom}\"", "cemu|-f -g \"{rom}\"", "rpcs3|--no-gui --fullscreen \"{rom}\"", "xenia|--fullscreen=true \"{rom}\"", "ryujinx|--fullscreen \"{rom}\"" };
        public static string ArgsFor(string exe, Kind k)
        {
            string n = Path.GetFileNameWithoutExtension(exe).ToLowerInvariant();
            if (n.StartsWith("retroarch")) { string core = Core(exe, k); return (core == null ? "" : "-f -L \"" + core + "\" ") + "\"{rom}\""; }
            var way = Ways.Select(w => w.Split(new[] { '|' }, 2)).FirstOrDefault(w => n.StartsWith(w[0])); return way == null ? "\"{rom}\"" : way[1];
        }
        public static string Core(string exe, Kind k)
        {
            return k == null ? null : k.Cores.Split(' ').Where(c => c != "").Select(c => Path.Combine(Path.GetDirectoryName(exe), "cores", c + "_libretro.dll")).FirstOrDefault(File.Exists);
        }
    }

    // The games added by hand, in data\mine.json.
    public class MyGame { public string Id, Title, Platform, File; }
    public static class Mine
    {
        static List<MyGame> games; public static List<MyGame> Games { get { return games ?? (games = Store.Read<List<MyGame>>("mine.json") ?? new List<MyGame>()); } }
        public static MyGame Of(string id) { return Games.FirstOrDefault(g => g.Id == id); }
        public static void Save(MyGame g)
        {
            if (g.Id == null) { int n = 1; while (Of("mine-" + n) != null || Store.States.ContainsKey("mine-" + n)) n++; g.Id = "mine-" + n; }
            var l = Games.Where(x => x.Id != g.Id).ToList(); l.Add(g); Store.Write("mine.json", games = l);
        }
        public static void Remove(string id) { Store.Write("mine.json", games = Games.Where(x => x.Id != id).ToList()); }
    }

    // What is written on a disc image: which console it is for, its number, and sometimes its name. Only the directory is read, and answers are kept.
    public class DiscInfo { public string System, Serial, Title; }
    public static class Disc
    {
        static Dictionary<string, DiscInfo> kept; static readonly object gate = new object(); static bool changed;
        static readonly string[] Types = { ".iso", ".cue", ".bin", ".img", ".pbp", ".gcm", ".ciso", ".wbfs", ".rvz" };

        public static DiscInfo Read(string file)
        {
            if (!Types.Contains(Path.GetExtension(file).ToLowerInvariant())) return new DiscInfo();
            lock (gate)
            {
                if (kept == null) kept = Store.Read<Dictionary<string, DiscInfo>>("discs.json") ?? new Dictionary<string, DiscInfo>(); DiscInfo d; string key = file.ToLowerInvariant() + "|" + new FileInfo(file).Length;
                if (kept.TryGetValue(key, out d)) return d; d = new DiscInfo(); try { Look(file, d); } catch (Exception e) { if (!(e is IOException)) Store.Log("Disc " + file + ": " + e.Message); }
                kept[key] = d; changed = true; return d;
            }
        }
        public static void Keep() { lock (gate) if (changed) { Store.Write("discs.json", kept); changed = false; } }

        static void Look(string file, DiscInfo d)
        {
            if (file.EndsWith(".cue", StringComparison.OrdinalIgnoreCase)) { var m = Regex.Match(File.ReadAllText(file), "FILE\\s+\"?(.+?)\"?\\s+(BINARY|MOTOROLA)", RegexOptions.IgnoreCase); if (!m.Success) return; file = Path.Combine(Path.GetDirectoryName(file), m.Groups[1].Value); if (!File.Exists(file)) return; }
            using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096))
            {
                var h = Bytes(s, 0, 64); if (h.Length < 64) return; string start = Encoding.ASCII.GetString(h, 0, 4);
                if (start == "\0PBP") { int a = BitConverter.ToInt32(h, 8), b = BitConverter.ToInt32(h, 12); if (a > 0 && b > a && b - a < 65536) Sfo(Bytes(s, a, b - a), d); d.System = d.Serial != null && Regex.IsMatch(d.Serial, "^(S|P)[LC]") || !Regex.IsMatch(d.Serial ?? "U", "^U") ? "PlayStation" : "PSP"; return; }
                if (start == "CISO" || start == "RVZ\u0001") { var c = Bytes(s, start == "CISO" ? 0x8000 : 0x58, 0x20); if (Cube(c, 0x1C)) d.System = "GameCube"; else if (Cube(c, 0x18)) d.System = "Wii"; return; }
                if (start == "WBFS") { d.System = "Wii"; return; }
                if (Cube(h, 0x1C)) { d.System = "GameCube"; return; } if (Cube(h, 0x18)) { d.System = "Wii"; return; }
                foreach (long at in new[] { 0x10000L, 0x18310000, 0xFDA0000, 0x2090000 }) if (at + 20 < s.Length && Encoding.ASCII.GetString(Bytes(s, at, 20)) == "MICROSOFT*XBOX*MEDIA") { d.System = at == 0x10000 || at == 0x18310000 ? "Xbox" : "Xbox 360"; return; }
                // an ordinary disc, as plain 2048-byte sectors or raw ones
                foreach (var way in new[] { new[] { 2048, 0 }, new[] { 2352, 24 }, new[] { 2352, 16 } })
                {
                    var v = Bytes(s, 16L * way[0] + way[1], 2048); if (v.Length < 2048 || Encoding.ASCII.GetString(v, 1, 5) != "CD001") continue; Func<int, int, byte[]> sectors = (at, size) => { var m = new MemoryStream(); for (int i = 0; m.Length < size; i++) { var x = Bytes(s, (long)(at + i) * way[0] + way[1], Math.Min(2048, size - (int)m.Length)); if (x.Length == 0) break; m.Write(x, 0, x.Length); } return m.ToArray(); };
                    var root = new[] { BitConverter.ToInt32(v, 158), BitConverter.ToInt32(v, 166) }; var cnf = Find(sectors, root, "SYSTEM.CNF"); var psp = Find(sectors, root, "PSP_GAME");
                    if (psp != null) { d.System = "PSP"; var sfo = Find(sectors, psp, "PARAM.SFO"); if (sfo != null && sfo[1] < 65536) Sfo(sectors(sfo[0], sfo[1]), d); }
                    else if (cnf != null && cnf[1] < 65536) { string t = Encoding.ASCII.GetString(sectors(cnf[0], cnf[1])); d.System = t.Contains("BOOT2") ? "PlayStation 2" : "PlayStation"; var m = Regex.Match(t, @"([A-Z]{4})[_-]?(\d{3})\.?(\d{2})"); if (m.Success) d.Serial = m.Groups[1].Value + "-" + m.Groups[2].Value + m.Groups[3].Value; }
                    else if (Find(sectors, root, "PS3_GAME") != null) d.System = "PlayStation 3";
                    return;
                }
            }
        }
        static bool Cube(byte[] b, int at) { return b.Length >= at + 4 && (at == 0x1C ? b[at] == 0xC2 && b[at + 1] == 0x33 && b[at + 2] == 0x9F && b[at + 3] == 0x3D : b[at] == 0x5D && b[at + 1] == 0x1C && b[at + 2] == 0x9E && b[at + 3] == 0xA3); }
        static byte[] Bytes(Stream s, long at, int n) { if (n <= 0 || at >= s.Length) return new byte[0]; s.Position = at; var b = new byte[n]; int got = 0, r; while (got < n && (r = s.Read(b, got, n - got)) > 0) got += r; Array.Resize(ref b, got); return b; }
        internal static int[] Find(Func<int, int, byte[]> sectors, int[] dir, string name)
        {
            var b = sectors(dir[0], Math.Max(0, Math.Min(dir[1], 65536)));
            for (int i = 0; i + 33 < b.Length; ) { int len = b[i]; if (len < 33) { i = (i / 2048 + 1) * 2048; continue; } if (i + 33 + b[i + 32] > b.Length) break; if (Encoding.ASCII.GetString(b, i + 33, b[i + 32]).Split(';')[0].Equals(name, StringComparison.OrdinalIgnoreCase)) return new[] { BitConverter.ToInt32(b, i + 2), BitConverter.ToInt32(b, i + 10) }; i += len; }
            return null;
        }
        internal static void Sfo(byte[] b, DiscInfo d)
        {
            if (b.Length < 20 || b[1] != 'P' || b[2] != 'S' || b[3] != 'F') return; int keys = BitConverter.ToInt32(b, 8), data = BitConverter.ToInt32(b, 12), n = BitConverter.ToInt32(b, 16);
            for (int i = 0; i < n && 36 + i * 16 <= b.Length; i++)
            {
                int e = 20 + i * 16, k = keys + BitConverter.ToUInt16(b, e), len = BitConverter.ToInt32(b, e + 4), at = data + BitConverter.ToInt32(b, e + 12); if (k < 0 || k >= b.Length || at < 0 || len < 0 || at + len > b.Length) continue;
                int z = Array.IndexOf(b, (byte)0, k); string key = Encoding.ASCII.GetString(b, k, z - k); if (key != "TITLE" && key != "DISC_ID") continue; string v = Regex.Replace(Encoding.UTF8.GetString(b, at, len).TrimEnd('\0'), @"\s+", " ").Trim();
                if (key == "TITLE") d.Title = v; else if (Regex.IsMatch(v, @"^[A-Z]{4}\d{5}$")) d.Serial = v.Insert(4, "-");
            }
        }

        // DuckStation's own list of PlayStation games, for files that are not named after the game.
        static readonly Dictionary<string, Dictionary<string, string>> lists = new Dictionary<string, Dictionary<string, string>>();
        public static string NameOf(string serial, string emulator)
        {
            if (serial == null || string.IsNullOrEmpty(emulator)) return null; string f = Path.Combine(Path.GetDirectoryName(emulator), "database", "gamedb.json"), name; Dictionary<string, string> l;
            if (!lists.TryGetValue(f, out l))
            {
                l = new Dictionary<string, string>(); string at = null; if (File.Exists(f)) foreach (var line in File.ReadLines(f)) { if (line.StartsWith("  \"serial\": \"")) at = line.Substring(13).TrimEnd(',', '"'); else if (at != null && line.StartsWith("  \"name\": ")) { try { l[at] = new JavaScriptSerializer().Deserialize<string>(line.Substring(10).TrimEnd(',')); } catch (ArgumentException) { } at = null; } }
                lists[f] = l;
            }
            return l.TryGetValue(serial, out name) ? name : null;
        }
    }
}
