using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Lounge
{
    // There are two cores for the Xbox: the usual one, and one built for Lounge with faults of Manhunt, GTA III and Conker cured. When that one is there, it is used.
    // It cannot read the other's save states, and the other cannot read its own, so those lie in a folder of their own, and so do the hard disk and what else is from the console.
    static class XboxCore
    {
        static readonly string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cores", "parallel_xbox_libretro.dll");
        public static readonly bool Own = File.Exists(file); public static string Dll { get { return file; } }
        public const string States = "Xbox, new core", Usual = "xemu"; public static string Home { get { return Own ? "parallel-xbox" : Usual; } }
        public static string Dir { get { return Path.Combine(Player.SystemDir, Home); } } public static string Disk { get { return Path.Combine(Dir, "xbox_hdd.qcow2"); } }
        // The first time, it gets a copy of what the usual core has. That one's files are only read.
        public static void Take(Action<string, string> copy)
        {
            if (!Own) return; string from = Path.Combine(Player.SystemDir, Usual); foreach (string n in XboxFile.All.Select(f => f.Name).Concat(new[] { "xbox_eeprom.bin" })) { string a = Path.Combine(from, n), b = Path.Combine(Dir, n); if (File.Exists(a) && !File.Exists(b)) { copy(a, b); Store.Log("Xbox: " + n + " copied for the new core"); } }
        }
    }

    // The files from an Xbox for the core that plays its games. The chosen file is copied to where the core looks; the one it replaces is kept beside it.
    class XboxFile
    {
        public string Text, Name, About; public bool Need; public Func<string, string> Bad;
        static string Dir { get { return XboxCore.Dir; } }
        public string Place { get { return Path.Combine(Dir, Name); } }
        public bool Here { get { return File.Exists(Place); } }
        // One that lies in a folder of its own there, such as xemu\mcpx, as it does when the folders of an xemu were copied over.
        public string Near { get { try { return !Directory.Exists(Dir) ? null : Directory.GetDirectories(Dir).Where(d => !new[] { "cache", "opengl", "vulkan", "chihiro", "shader_modules", "shader_seeds" }.Contains(Path.GetFileName(d).ToLowerInvariant())).SelectMany(d => Directory.GetFiles(d, "*" + Path.GetExtension(Name))).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault(f => new FileInfo(f).Length > 4 && Bad(f) == null); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; return null; } } }
        static byte[] Read(string f, int n) { using (var s = File.OpenRead(f)) { var b = new byte[n]; int o = 0, k; while (o < n && (k = s.Read(b, o, n - o)) > 0) o += k; return b; } }
        public static readonly XboxFile[] All = {
            new XboxFile { Text = "Boot ROM (MCPX)", Name = "mcpx_1.0.bin", Need = true, About = "From your own Xbox: 512 bytes, version 1.0.", Bad = f => { if (new FileInfo(f).Length != 512) return "A boot ROM is exactly 512 bytes"; var b = Read(f, 512); return b[0] != 0x33 || b[1] != 0xC0 || b[510] != 0x02 || b[511] != 0xEE ? "That is a bad copy, or not version 1.0" : null; } },
            new XboxFile { Text = "BIOS", Name = "Complex_4627v1.03.bin", Need = true, About = "From your own Xbox: 256 KB, 512 KB or 1 MB. Any name will do.", Bad = f => { long n = new FileInfo(f).Length; return n != 1 << 18 && n != 1 << 19 && n != 1 << 20 ? "An Xbox BIOS is 256 KB, 512 KB or 1 MB" : null; } },
            new XboxFile { Text = "Hard disk", Name = "xbox_hdd.qcow2", About = "It holds the saved games. Without one, an empty one is made.", Bad = f => { var b = Read(f, 4); return b[0] != 'Q' || b[1] != 'F' || b[2] != 'I' || b[3] != 0xFB ? "That is not a hard disk for xemu (.qcow2)" : null; } } };
        public static int Missing { get { return All.Count(f => f.Need && !f.Here && f.Near == null && !(XboxCore.Own && File.Exists(Path.Combine(Player.SystemDir, XboxCore.Usual, f.Name)))); } }
        // Null, or why not.
        public string Add(string from)
        {
            if (Path.GetFullPath(from).Equals(Path.GetFullPath(Place), StringComparison.OrdinalIgnoreCase)) return "That is the one in use"; string e = Bad(from); if (e != null) return e;
            Directory.CreateDirectory(Dir); string part = Place + ".new", kept = null; long room = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(Dir))).AvailableFreeSpace; if (new FileInfo(from).Length > room - (1L << 28)) return "There is not enough room on this drive"; 
            try
            {
                File.Copy(from, part, true); File.SetAttributes(part, FileAttributes.Normal);
                if (Here) { kept = Path.Combine(Dir, Path.GetFileNameWithoutExtension(Name) + ".before-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + Path.GetExtension(Name)); File.Move(Place, kept); }
                try { File.Move(part, Place); } catch { if (kept != null) File.Move(kept, Place); throw; }
            }
            finally { if (File.Exists(part)) File.Delete(part); }
            File.Delete(Place + ".made"); Store.Log("Xbox: " + Text + " added" + (kept == null ? "" : "; the one before is kept as " + kept)); return null;
        }
    }

    // A disc says which consoles it is for. When the player's own is not one of them, the game gets a copy of the console's settings with a region that fits,
    // made anew at every start; the own file is only read. Some games merely look at the language, but The Warriors calls its disc damaged on an American console.
    static class XboxRegion
    {
        // The bit on the disc, what the console calls it, and the name of the copy.
        static readonly Tuple<uint, uint, string>[] Kinds = { Tuple.Create(1u, 0x00400100u, "america"), Tuple.Create(4u, 0x00800300u, "europe"), Tuple.Create(2u, 0x00400200u, "japan") };
        static uint U(byte[] b, long at) { return at >= 0 && at + 4 <= b.Length ? BitConverter.ToUInt32(b, (int)at) : 0; }
        static byte[] At(FileStream s, long at, int n) { s.Position = at; var b = new byte[n]; int o = 0, k; while (o < n && (k = s.Read(b, o, n - o)) > 0) o += k; return b; }
        // The regions (1 America, 2 Japan, 4 the rest) from the game's program; false when it cannot be read.
        static bool Disc(string rom, out uint regions, out uint title)
        {
            regions = title = 0;
            using (var s = File.OpenRead(rom)) foreach (long start in new[] { 0L, 0x18300000L })
            {
                var h = At(s, start + 0x10000, 28); if (System.Text.Encoding.ASCII.GetString(h, 0, 20) != "MICROSOFT*XBOX*MEDIA") continue;
                uint size = U(h, 24); if (size == 0 || size > 1 << 20) return false; var dir = At(s, start + U(h, 20) * 2048L, (int)size);
                // The folder is a tree sorted by name; every entry is 14 bytes and the name, on a multiple of four.
                long at = 0; for (int steps = 0; steps < 64 && at + 14 <= dir.Length; steps++)
                {
                    int n = dir[at + 13]; if (at + 14 + n > dir.Length) return false; int way = string.CompareOrdinal("DEFAULT.XBE", System.Text.Encoding.ASCII.GetString(dir, (int)at + 14, n).ToUpperInvariant());
                    if (way == 0) { long x = start + U(dir, at + 4) * 2048L; var head = At(s, x, 0x120); if (U(head, 0) != 0x48454258) return false; long cert = (long)U(head, 0x118) - U(head, 0x104); if (cert < 0 || cert > 1 << 20) return false; var c = At(s, x + cert, 0xA4); regions = U(c, 0xA0) & 7; title = U(c, 8); return true; }
                    int next = BitConverter.ToUInt16(dir, (int)at + (way < 0 ? 0 : 2)); if (next == 0 || next == 0xFFFF) return false; at = next * 4L;
                }
                return false;
            }
            return false;
        }
        static uint Sum(byte[] b, int from, int to) { ulong all = 0; uint low = 0; for (int i = from; i < to; i += 4) { uint v = U(b, i); all += v; low += v; } return ~((uint)(all >> 32) + low); }
        // The number of the game, the name of its folder on the hard disk. Null when it cannot be read.
        public static string Title(string rom) { try { uint r, t; return Disc(rom, out r, out t) && t != 0 ? t.ToString("x8") : null; } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Store.Log("Xbox: " + e.Message); return null; } }
        // Which file the core shall take, or null for the usual one.
        public static string For(string rom)
        {
            try
            {
                uint regions, title; if (!Disc(rom, out regions, out title) || regions == 0) return null;
                string dir = XboxCore.Dir, own = Path.Combine(dir, "xbox_eeprom.bin"); if (!File.Exists(own)) return null;
                var b = File.ReadAllBytes(own); if (b.Length != 256 || Sum(b, 0x34, 0x60) != U(b, 0x30) || Sum(b, 0x64, 0xC0) != U(b, 0x60)) return null;
                if (Kinds.Any(k => k.Item2 == U(b, 0x58) && (regions & k.Item1) != 0)) return null; var kind = Kinds.First(k => (regions & k.Item1) != 0);
                Array.Copy(BitConverter.GetBytes(kind.Item2), 0, b, 0x58, 4); Array.Copy(BitConverter.GetBytes(Sum(b, 0x34, 0x60)), 0, b, 0x30, 4);
                Array.Copy(BitConverter.GetBytes(U(b, 0x94) | 0x00400000u), 0, b, 0x94, 4); Array.Copy(BitConverter.GetBytes(Sum(b, 0x64, 0xC0)), 0, b, 0x60, 4);      // 60 pictures a second allowed
                string f = Path.Combine(dir, "xbox_eeprom_" + kind.Item3 + ".bin"); File.WriteAllBytes(f, b); Store.Log("Region: this disc is for " + kind.Item3); return f;
            }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Store.Log("Xbox: " + e.Message); return null; }
        }
    }

    // The same for the PlayStation 2: of the BIOS files that are there, one from the region of the disc.
    static class Ps2Region
    {
        static Dictionary<string, string> all; static DateTime seen;      // the file and its version, such as 0160AC20020207; the fifth letter is the region
        static Dictionary<string, string> Files()
        {
            string dir = Path.Combine(Player.SystemDir, Ps2Core.Home, "bios"); var when = Directory.Exists(dir) ? Directory.GetLastWriteTimeUtc(dir) : DateTime.MinValue; var l = all; if (l != null && when == seen) return l; l = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try { if (Directory.Exists(dir)) foreach (var f in Directory.GetFiles(dir)) { if (new FileInfo(f).Length != 1 << 22) continue; var m = System.Text.RegularExpressions.Regex.Match(System.Text.Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(f)), @"\d{4}[A-Z][CDZ]\d{8}"); if (m.Success) l[Path.GetFileName(f)] = m.Value; } }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Store.Log("Region: " + e.Message); }
            seen = when; return all = l;
        }
        // The BIOS that fits better than the usual one, or null.
        public static string For(string serial, string usual)
        {
            if (serial == null || serial.Length < 4 || serial[0] != 'S') return null; char c = char.ToUpperInvariant(serial[2]);
            string fit = c == 'U' ? "A" : c == 'E' ? "E" : c == 'P' ? "J" : c == 'K' ? "HJ" : c == 'A' || c == 'C' ? "HCJ" : ""; if (fit == "") return null; var l = Files(); string was; if (usual == null || !l.TryGetValue(usual, out was)) was = "";
            if (was.Length > 4 && fit.IndexOf(was[4]) >= 0) return null;
            return fit.Select(r => l.Where(f => f.Value[4] == r).OrderByDescending(f => was != "" && f.Value.Substring(0, 4) == was.Substring(0, 4)).ThenByDescending(f => f.Value).Select(f => f.Key).FirstOrDefault()).FirstOrDefault(f => f != null);
        }
    }

    partial class MainWindow
    {
        bool xboxBusy;
        string XboxSay { get { int n = XboxFile.Missing; return xboxBusy ? "Copying" : n > 0 ? n + " missing" : "Ready"; } }
        void XboxCoreMenu()
        {
            menu.Show("Xbox files", "They come from your own Xbox. Lounge does not include or download any. A chosen file is copied, so yours stays where it is.", () => XboxFile.All.Select(f => I(f.Text, () => XboxPick(f), f.Here || f.Near != null ? "Added" : f.Need ? "Missing" : "Optional", true)).ToList());
        }
        void XboxPick(XboxFile f)
        {
            menu.Show(f.Text, f.About + (f.Here ? " The one here now is kept beside it." : ""), () => new List<MenuItemDef> { I(f.Here ? "Choose another file" : "Choose the file", () => { if (runner.Current != null || Player.Now != null) { Toast("Quit the game first"); return; } Browse("Pick the file", null, x => true, x => XboxAdd(f, x)); }, xboxBusy ? "Copying" : null, true) });
        }
        // A hard disk can be large, so it is copied beside the menus.
        Task XboxAdd(XboxFile f, string file)
        {
            if (xboxBusy) { Toast("Still copying the other file"); return Task.FromResult(0); } xboxBusy = true; menu.CloseAll(); XboxCoreMenu();
            return Task.Run(() => { try { return f.Add(file); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Store.Log("Xbox: " + e.Message); return "It could not be added: " + e.Message; } }).ContinueWith(t => Post(() => { xboxBusy = false; menu.Refresh(); Toast(t.IsFaulted ? "It could not be added" : t.Result ?? f.Text + " added" + (XboxFile.Missing == 0 ? ". Xbox games can start" : "")); }));
        }
    }
}
