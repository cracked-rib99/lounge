using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Lounge
{
    // Which games can draw a real 16:9 picture. An Xbox game is told that the television is wide and does what it can. A PlayStation 2 game is changed while it runs: by the core, which
    // knows some games, or with the widescreen patch that an installed PCSX2 has for it, which the core takes as a cheat. That file is there only while such a game is played wide.
    static class Widescreen
    {
        // The first line: games that the core itself can widen. The second: games that widen at once with PCSX2's patch. All others look at the shape only while they start.
        static readonly Lazy<HashSet<string>[]> lists = new Lazy<HashSet<string>[]>(() => { using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("wide.txt"))) return new[] { r.ReadLine(), r.ReadLine() }.Select(l => new HashSet<string>((l ?? "").Split(' '))).ToArray(); });
        public static bool AtOnce(Game g) { return g.Serial != null && lists.Value[1].Contains(g.Serial.ToUpperInvariant()); }
        static readonly ConcurrentDictionary<string, string[]> known = new ConcurrentDictionary<string, string[]>();       // a game's number: the names of its patches
        public const string Cheats = "pcsx2_enable_cheats"; const string Mine = ".lounge.pnach";
        static string Folder { get { return Path.Combine(Player.SystemDir, Ps2Core.Home, "cheats"); } }
        static string Zip { get { string exe = Emulator.Exe(Store.Console("PlayStation 2")); return exe == "" ? null : Path.Combine(Path.GetDirectoryName(exe), "resources", "patches.zip"); } }

        public static bool Knows(Game g) { return g.Platform == "Xbox" || Coded(g) || g.Platform == "PlayStation 2" && g.Serial != null && (Patched(g) || lists.Value[0].Contains(g.Serial.ToUpperInvariant())); }
        // With a patch from PCSX2 the core's own is left out: both together would widen the picture twice.
        public static bool Patched(Game g) { return g.Platform == "PlayStation 2" && g.Serial != null && Names(g.Serial.ToUpperInvariant()).Length > 0; }
        static string[] Names(string serial)
        {
            return known.GetOrAdd(serial, id =>
            {
                try { string f = Zip; if (f == null || !File.Exists(f)) return new string[0]; using (var z = ZipFile.OpenRead(f)) return z.Entries.Where(e => e.Name.StartsWith(id + "_", StringComparison.OrdinalIgnoreCase) && Lines(e).Count > 0).Select(e => e.Name).ToArray(); }
                catch (Exception e) { Store.Log("Widescreen: " + e.Message); return new string[0]; }
            });
        }
        // ---- GameCube: Dolphin's own files have widescreen codes for some games. A small file for the game switches one on; one that the player made is left alone.
        const string Head = "# Made by Lounge for 16:9";
        static readonly ConcurrentDictionary<string, string> codes = new ConcurrentDictionary<string, string>();
        static string Switch(string id) { return Path.Combine(Player.Folder("GameCube"), "User", "GameSettings", id + ".ini"); }
        static string Id(Game g) { return codes.GetOrAdd("id " + g.Rom, k => { try { return GameSettings.Cube(g.Rom) ?? ""; } catch (Exception e) { Store.Log("Widescreen: " + e.Message); return ""; } }); }
        public static bool Coded(Game g) { return g.Platform == "GameCube" && Code(g) != null; }
        static string Code(Game g)
        {
            string id = Id(g); if (id == "") return null; string c = codes.GetOrAdd(id, k => { string f = Path.Combine(Player.SystemDir, "dolphin-emu", "Sys", "GameSettings", id + ".ini"); if (!File.Exists(f)) return ""; bool inside = false; foreach (string s in File.ReadLines(f)) { if (s.StartsWith("[")) inside = s.Trim() == "[Gecko]"; else if (inside && s.StartsWith("$16:9 Widescreen")) { int at = s.IndexOf('['); return (at < 0 ? s : s.Substring(0, at)).Trim(); } } return ""; });
            return c == "" ? null : c;
        }
        // True: the code is on, and Dolphin must not widen the picture itself as well.
        public static bool Cube(Game g, bool wide)
        {
            try
            {
                string code = Code(g); if (code == null) return false; string f = Switch(Id(g)); if (File.Exists(f) && File.ReadLines(f).FirstOrDefault() != Head) return false; if (!wide) { File.Delete(f); return false; }
                Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllLines(f, new[] { Head, "[Gecko_Enabled]", code }); Store.Log("Widescreen: " + code); return true;
            }
            catch (Exception e) { Store.Log("Widescreen: " + e.Message); return false; }
        }
        static List<string> Lines(ZipArchiveEntry e)
        {
            var l = new List<string>(); bool inside = false; using (var r = new StreamReader(e.Open())) for (string s; (s = r.ReadLine()) != null;)
            {
                s = s.Trim(); if (s.StartsWith("[")) inside = s.StartsWith("[Widescreen 16:9]", StringComparison.OrdinalIgnoreCase); else if (inside && s.StartsWith("patch=")) { int at = s.IndexOf("//"); l.Add((at < 0 ? s : s.Substring(0, at)).Trim()); }
            }
            return l;
        }

        // Before a PlayStation 2 game starts: puts its patch in place, or takes the last one away. True: the core has to read it. Told are the places that the patch changes, by which
        // the program in a saved place shows whether it is the wide one.
        public static bool Ready(Game g, bool wide, out Mark[] told)
        {
            told = null; try
            {
                if (Directory.Exists(Folder)) foreach (string f in Directory.GetFiles(Folder, "*" + Mine)) File.Delete(f); if (!Patched(g)) return false;
                uint crc; byte[] elf; if (!GameSettings.Program(g.Rom, out crc, out elf)) { Store.Log("Widescreen: the game's program was not found"); return false; }
                string end = "_" + crc.ToString("X8") + ".pnach"; List<string> l; using (var z = ZipFile.OpenRead(Zip)) { var e = z.Entries.FirstOrDefault(x => x.Name.Equals(g.Serial + end, StringComparison.OrdinalIgnoreCase)); if (e == null) { Store.Log("Widescreen: no patch for this version, " + crc.ToString("X8")); return false; } l = Lines(e); }
                told = Marks(l, elf); if (!wide) return false; Directory.CreateDirectory(Folder); File.WriteAllLines(Path.Combine(Folder, crc.ToString("X8") + Mine), new[] { "// 16:9, made by Lounge while the game is played" }.Concat(l)); Store.Log("Widescreen: " + l.Count + " lines"); return true;
            }
            catch (Exception e) { Store.Log("Widescreen: " + e.Message); return false; }
        }
        public struct Mark { public int At, Size; public uint Value; }
        static Mark[] Marks(List<string> lines, byte[] elf)
        {
            var r = new List<Mark>(); foreach (string s in lines)
            {
                var p = s.Substring(6).Split(','); uint at, v; if (p.Length < 5 || !uint.TryParse(p[2].Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out at) || !uint.TryParse(p[4].Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) continue;
                string kind = p[3].Trim().ToLowerInvariant(); uint top = at >> 28; int size = kind == "word" || kind == "extended" && top == 2 ? 4 : kind == "short" || kind == "extended" && top == 1 ? 2 : kind == "byte" || kind == "extended" && top == 0 ? 1 : 0;
                at &= 0x01FFFFFF; if (size < 4) v &= (1u << size * 8) - 1; if (size > 0 && at % size == 0 && Read(elf, at, size) != v) r.Add(new Mark { At = (int)at, Size = size, Value = v });
            }
            return r.ToArray();
        }
        // Whether the game in the console's memory is the wide one. Some lines of a patch wait for a condition, so a part of them is enough.
        public static bool Inside(IntPtr ram, Mark[] told) { int n = told.Count(m => (m.Size == 4 ? (uint)Marshal.ReadInt32(ram, m.At) : m.Size == 2 ? (ushort)Marshal.ReadInt16(ram, m.At) : Marshal.ReadByte(ram, m.At)) == m.Value); return n > 0 && n * 4 >= told.Length; }
        static long Read(byte[] e, uint at, int size)
        {
            int table = BitConverter.ToInt32(e, 28), step = BitConverter.ToUInt16(e, 42), count = BitConverter.ToUInt16(e, 44); for (int i = 0; i < count; i++)
            {
                int p = table + i * step; if (p < 0 || p + 32 > e.Length || BitConverter.ToInt32(e, p) != 1) continue; uint from = BitConverter.ToUInt32(e, p + 4), to = BitConverter.ToUInt32(e, p + 8), file = BitConverter.ToUInt32(e, p + 16), all = BitConverter.ToUInt32(e, p + 20);
                if (at < to || at + size > to + all) continue; long v = 0; for (int k = 0; k < size; k++) { uint o = at - to + (uint)k; if (o < file && from + o < e.Length) v |= (long)e[from + o] << 8 * k; } return v;
            }
            return -1;
        }
    }
}
