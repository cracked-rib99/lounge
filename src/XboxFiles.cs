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
