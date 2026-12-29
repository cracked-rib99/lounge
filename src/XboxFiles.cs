using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Lounge
{
    // The files from an Xbox for the core that plays its games. The chosen file is copied to where the core looks; the one it replaces is kept beside it.
    class XboxFile
    {
        public string Text, Name, About; public bool Need; public Func<string, string> Bad;
        static string Dir { get { return Path.Combine(Player.SystemDir, "xemu"); } }
        public string Place { get { return Path.Combine(Dir, Name); } }
        public bool Here { get { return File.Exists(Place); } }
        // One that lies in a folder of its own there, such as xemu\mcpx, as it does when the folders of an xemu were copied over.
        public string Near { get { try { return !Directory.Exists(Dir) ? null : Directory.GetDirectories(Dir).Where(d => !new[] { "cache", "opengl", "vulkan", "chihiro" }.Contains(Path.GetFileName(d).ToLowerInvariant())).SelectMany(d => Directory.GetFiles(d, "*" + Path.GetExtension(Name))).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault(f => new FileInfo(f).Length > 4 && Bad(f) == null); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; return null; } } }
        static byte[] Read(string f, int n) { using (var s = File.OpenRead(f)) { var b = new byte[n]; int o = 0, k; while (o < n && (k = s.Read(b, o, n - o)) > 0) o += k; return b; } }
        public static readonly XboxFile[] All = {
            new XboxFile { Text = "Boot ROM (MCPX)", Name = "mcpx_1.0.bin", Need = true, About = "From your own Xbox: 512 bytes, version 1.0.", Bad = f => { if (new FileInfo(f).Length != 512) return "A boot ROM is exactly 512 bytes"; var b = Read(f, 512); return b[0] != 0x33 || b[1] != 0xC0 || b[510] != 0x02 || b[511] != 0xEE ? "That is a bad copy, or not version 1.0" : null; } },
            new XboxFile { Text = "BIOS", Name = "Complex_4627v1.03.bin", Need = true, About = "From your own Xbox: 256 KB, 512 KB or 1 MB. Any name will do.", Bad = f => { long n = new FileInfo(f).Length; return n != 1 << 18 && n != 1 << 19 && n != 1 << 20 ? "An Xbox BIOS is 256 KB, 512 KB or 1 MB" : null; } },
            new XboxFile { Text = "Hard disk", Name = "xbox_hdd.qcow2", About = "It holds the saved games. Without one, an empty one is made.", Bad = f => { var b = Read(f, 4); return b[0] != 'Q' || b[1] != 'F' || b[2] != 'I' || b[3] != 0xFB ? "That is not a hard disk for xemu (.qcow2)" : null; } } };
        public static int Missing { get { return All.Count(f => f.Need && !f.Here && f.Near == null); } }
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

    // A few European discs only hold their films for a European console, and an American one is told that the disc is damaged: The Warriors.
    // Such a game gets a copy of the console's settings that says Europe, made anew at every start. The player's own file is only read.
    static class XboxRegion
    {
        static readonly uint[] Titles = { 0x5454009B };
        static uint U(byte[] b, long at) { return at >= 0 && at + 4 <= b.Length ? BitConverter.ToUInt32(b, (int)at) : 0; }
        static byte[] At(FileStream s, long at, int n) { s.Position = at; var b = new byte[n]; int o = 0, k; while (o < n && (k = s.Read(b, o, n - o)) > 0) o += k; return b; }
        // The title and the regions (1 America, 2 Japan, 4 the rest) from the game's program; false when it cannot be read.
        static bool Disc(string rom, out uint title, out uint regions)
        {
            title = regions = 0;
            using (var s = File.OpenRead(rom)) foreach (long start in new[] { 0L, 0x18300000L })
            {
                var h = At(s, start + 0x10000, 28); if (System.Text.Encoding.ASCII.GetString(h, 0, 20) != "MICROSOFT*XBOX*MEDIA") continue;
                uint size = U(h, 24); if (size == 0 || size > 1 << 20) return false; var dir = At(s, start + U(h, 20) * 2048L, (int)size);
                // The folder is a tree sorted by name; every entry is 14 bytes and the name, on a multiple of four.
                long at = 0; for (int steps = 0; steps < 64 && at + 14 <= dir.Length; steps++)
                {
                    int n = dir[at + 13]; if (at + 14 + n > dir.Length) return false; int way = string.CompareOrdinal("DEFAULT.XBE", System.Text.Encoding.ASCII.GetString(dir, (int)at + 14, n).ToUpperInvariant());
                    if (way == 0) { long x = start + U(dir, at + 4) * 2048L; var head = At(s, x, 0x120); if (U(head, 0) != 0x48454258) return false; long cert = (long)U(head, 0x118) - U(head, 0x104); if (cert < 0 || cert > 1 << 20) return false; var c = At(s, x + cert, 0xA8); title = U(c, 8); regions = U(c, 0xA0); return true; }
                    int next = BitConverter.ToUInt16(dir, (int)at + (way < 0 ? 0 : 2)); if (next == 0 || next == 0xFFFF) return false; at = next * 4L;
                }
                return false;
            }
            return false;
        }
        static uint Sum(byte[] b, int from, int to) { ulong all = 0; uint low = 0; for (int i = from; i < to; i += 4) { uint v = U(b, i); all += v; low += v; } return ~((uint)(all >> 32) + low); }
        // Which file the core shall take, or null for the usual one.
        public static string For(string rom)
        {
            try
            {
                uint title, regions; if (!Disc(rom, out title, out regions) || regions != 4 || Array.IndexOf(Titles, title) < 0) return null;
                string dir = Path.Combine(Player.SystemDir, "xemu"), own = Path.Combine(dir, "xbox_eeprom.bin"); if (!File.Exists(own)) return null;
                var b = File.ReadAllBytes(own); if (b.Length != 256 || Sum(b, 0x34, 0x60) != U(b, 0x30) || Sum(b, 0x64, 0xC0) != U(b, 0x60)) return null; if (U(b, 0x58) == 0x00800300) return null;
                Array.Copy(BitConverter.GetBytes(0x00800300u), 0, b, 0x58, 4); Array.Copy(BitConverter.GetBytes(Sum(b, 0x34, 0x60)), 0, b, 0x30, 4);
                Array.Copy(BitConverter.GetBytes(U(b, 0x94) | 0x00400000u), 0, b, 0x94, 4); Array.Copy(BitConverter.GetBytes(Sum(b, 0x64, 0xC0)), 0, b, 0x60, 4);      // 60 pictures a second allowed
                string f = Path.Combine(dir, "xbox_eeprom_europe.bin"); File.WriteAllBytes(f, b); Store.Log("Xbox: this disc wants a European console"); return f;
            }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Store.Log("Xbox: " + e.Message); return null; }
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
