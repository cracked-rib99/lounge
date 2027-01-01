using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace Lounge
{
    // Pictures taken from the overlay: Pictures\Lounge\<game>\<time>.png
    public class Shot { public string File, Folder; public DateTime When; }
    static class Shots
    {
        public static string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Lounge");
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h); [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc); [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc); [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h); [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o); [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o); [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int fx, int fy, uint how);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct FileOp { public IntPtr Owner; public uint What; public string From, To; public ushort Flags; public bool Aborted; public IntPtr Names; public string Title; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperationW(ref FileOp op);

        public static string Folder(string title) { string s = new string(title.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? ' ' : c).ToArray()); while (s.Contains("  ")) s = s.Replace("  ", " "); s = s.Trim().TrimEnd('.'); return s == "" ? "Game" : s; }
        public static BitmapSource Grab()
        {
            int w = GetSystemMetrics(0), h = GetSystemMetrics(1); IntPtr dc = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(dc), bmp = CreateCompatibleBitmap(dc, w, h), old = SelectObject(mem, bmp);
            try { BitBlt(mem, 0, 0, w, h, dc, 0, 0, 0x00CC0020); SelectObject(mem, old); var b = Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); var c = new FormatConvertedBitmap(b, System.Windows.Media.PixelFormats.Bgr24, null, 0); c.Freeze(); return c; }
            finally { DeleteObject(bmp); DeleteDC(mem); ReleaseDC(IntPtr.Zero, dc); }
        }
        public static string Save(BitmapSource b, string title)
        {
            string dir = Path.Combine(Root, Folder(title)); Directory.CreateDirectory(dir); string name = Path.Combine(dir, DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture)), file = name + ".png"; for (int i = 2; File.Exists(file); i++) file = name + " " + i + ".png";
            var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using (var s = File.Create(file)) e.Save(s); return file;
        }
        public static List<Shot> All()
        {
            if (!Directory.Exists(Root)) return new List<Shot>();
            return new DirectoryInfo(Root).GetDirectories().SelectMany(d => { try { return d.GetFiles(); } catch (Exception) { return new FileInfo[0]; } }).Where(f => MyArt.Types.Contains(f.Extension.ToLowerInvariant())).Select(f => new Shot { File = f.FullName, Folder = f.Directory.Name, When = f.LastWriteTime }).OrderByDescending(s => s.When).ToList();
        }
        public static bool Recycle(string file) { var op = new FileOp { What = 3, From = file + "\0\0", Flags = 0x40 | 0x10 | 0x400 | 4 }; return SHFileOperationW(ref op) == 0 && !File.Exists(file); }      // to the bin, without asking again
    }

    // Every sitting with a game, for the play history.
    public class Sitting { public string Id, Title, Platform; public long Start, Seconds; }
    static class History
    {
        static List<Sitting> all; static readonly object gate = new object();
        public static List<Sitting> All { get { lock (gate) { if (all == null) all = Store.Read<List<Sitting>>("history.json") ?? new List<Sitting>(); return all.ToList(); } } }
        public static void Add(Game g, long start, long seconds) { if (seconds < 60) return; var now = All; lock (gate) { all.Add(new Sitting { Id = g.Id, Title = g.Title, Platform = g.Platform, Start = start, Seconds = seconds }); Store.Write("history.json", all); } }
    }

    // Shelves the user makes. They show up beside the platforms.
    public class Shelf { public string Name; public List<string> Games = new List<string>(); }
    static class Shelves
    {
        static List<Shelf> all; public static List<Shelf> All { get { return all ?? (all = Store.Read<List<Shelf>>("collections.json") ?? new List<Shelf>()); } }
        public static Shelf Of(string name) { return All.FirstOrDefault(s => s.Name == name); }
        public static void Save() { Store.Write("collections.json", All); }
    }

    // Copies of saved games, made after playing. data\saves\<game>\<time>\ holds the files and where they came from.
    class SaveCopy { public string Dir; public DateTime When; public long Size; }
    static class Backups
    {
        class Item { public string Stored, From; }
        const int Keep = 5; const long Most = 1L << 30; static readonly object gate = new object();
        static string Root(Game g) { return Path.Combine(Store.DataDir, "saves", Shots.Folder(g.Id)); }
        public static bool Shared(Game g) { return Kind(g) == "pcsx2" || Kind(g) == "lounge" && g.Platform == "PlayStation 2"; }                // one memory card for every game
        static string Kind(Game g) { return Player.Can(g) ? "lounge" : Consoles.Of(g.Platform) == null ? null : Emulator.Name(Emulator.Exe(Store.Console(g.Platform))); }
        public static bool Known(Game g) { return g.Platform == "Xbox" && string.IsNullOrEmpty(g.State.SaveDir) ? OnDisk(g) : !string.IsNullOrEmpty(g.State.SaveDir) || new[] { "pcsx2", "mednafen", "dolphin", "duckstation", "ppsspp", "rmg", "lounge" }.Contains(Kind(g)); }

        // Xbox games save on the hard disk of the console, each save in a folder. A copy is a zip file of one, and is known by its name there.
        const string Hard = "xbox:"; static bool OnDisk(Game g) { return g.Platform == "Xbox" && string.IsNullOrEmpty(g.State.SaveDir) && Kind(g) == "lounge"; }
        static Dictionary<string, string> Zips(Game g, string to)
        {
            var r = new Dictionary<string, string>(); string id = g.Rom == null || !File.Exists(SaveShelf.Disk) ? null : XboxRegion.Title(g.Rom); if (id == null) return r; List<string> names; using (var x = new XboxDisk(SaveShelf.Disk)) names = x.Saves().Select(s => s.Id).Where(n => n.StartsWith(id + "\\", StringComparison.OrdinalIgnoreCase)).OrderBy(n => n).ToList();
            if (names.Count > 0) Directory.CreateDirectory(to); foreach (var n in names) { string f = Path.Combine(to, r.Count.ToString("0000") + ".zip"); File.WriteAllBytes(f, XboxDisk.Export(SaveShelf.Disk, n)); r[f] = Hard + n; } return r;
        }

        // The files to keep. since: for emulators whose files do not say which game they are for, only what changed while playing.
        static IEnumerable<string> Files(Game g, DateTime since)
        {
            Func<string, IEnumerable<string>> deep = d => Directory.Exists(d) ? Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories) : new string[0];
            if (!string.IsNullOrEmpty(g.State.SaveDir)) return deep(g.State.SaveDir); string kind = Kind(g); if (kind == null || g.Rom == null) return new string[0];
            if (kind == "lounge")
            {
                string dir = Player.Folder(g.Platform); if (g.Platform == "PlayStation 2") return new[] { 1, 2 }.Select(i => Path.Combine(Player.SystemDir, Ps2Core.Home, "memcards", "Mcd00" + i + ".ps2")).Where(File.Exists);
                if (g.Platform == "PSP") return deep(Path.Combine(dir, @"PSP\SAVEDATA")).Where(f => File.GetLastWriteTimeUtc(f) >= since).Select(Path.GetDirectoryName).Distinct().SelectMany(d => Directory.GetFiles(d));
                if (g.Platform == "GameCube") { string id = GameCube(g.Rom); return id == null ? new string[0] : deep(Path.Combine(dir, @"User\GC")).Where(f => f.EndsWith(".gci", StringComparison.OrdinalIgnoreCase) && Path.GetFileName(f).IndexOf("-" + id + "-", StringComparison.OrdinalIgnoreCase) >= 0); }
                return SaveShelf.Endings.Select(x => Path.Combine(dir, Path.GetFileNameWithoutExtension(g.Rom) + x)).Where(File.Exists);
            }
            string exe = Emulator.Exe(Store.Console(g.Platform)), home = Emulator.Home(exe), rom = Path.GetFileNameWithoutExtension(g.Rom); Func<string, IEnumerable<string>> recent = d => deep(d).Where(f => File.GetLastWriteTimeUtc(f) >= since);
            switch (kind)
            {
                case "mednafen": return deep(Path.Combine(home, "sav")).Where(f => Path.GetFileName(f).StartsWith(rom + ".", StringComparison.OrdinalIgnoreCase));
                case "rmg": return recent(Path.Combine(home, "Save", "Game"));
                case "duckstation": return recent(Path.Combine(home, "memcards"));
                case "ppsspp": return recent(Path.Combine(home, "PSP", "SAVEDATA")).Select(Path.GetDirectoryName).Distinct().SelectMany(d => Directory.GetFiles(d));
                case "pcsx2":
                    string ini = Path.Combine(home, "inis", "PCSX2.ini"), cards = Emulator.Ini(ini, "Folders", "MemoryCards") ?? "memcards"; cards = Path.Combine(home, cards);
                    return new[] { "Slot1", "Slot2" }.Where(s => Emulator.Ini(ini, "MemoryCards", s + "_Enable") != "false").Select(s => Emulator.Ini(ini, "MemoryCards", s + "_Filename")).Where(n => !string.IsNullOrEmpty(n)).Select(n => Path.Combine(cards, n)).SelectMany(p => File.Exists(p) ? new[] { p } : deep(p));
                case "dolphin":
                    string code = GameCube(g.Rom); if (code == null) return new string[0]; return deep(Path.Combine(home, "GC")).Where(f => f.EndsWith(".gci", StringComparison.OrdinalIgnoreCase) && Path.GetFileName(f).IndexOf("-" + code + "-", StringComparison.OrdinalIgnoreCase) >= 0);
                default: return new string[0];
            }
        }
        public static string GameCube(string rom)
        {
            string e = Path.GetExtension(rom).ToLowerInvariant(); int at = e == ".iso" || e == ".gcm" ? 0 : e == ".rvz" || e == ".wia" ? 0x58 : e == ".ciso" ? 0x8000 : -1; if (at < 0) return null;
            var b = new byte[4]; using (var s = File.OpenRead(rom)) { s.Position = at; if (s.Read(b, 0, 4) < 4) return null; } return b.All(c => c > 47 && c < 91) ? System.Text.Encoding.ASCII.GetString(b) : null;
        }
        static string Print(IEnumerable<string> files) { using (var h = SHA256.Create()) return string.Join("|", files.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).Select(f => { using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) return BitConverter.ToString(h.ComputeHash(s)); })); }

        public static List<SaveCopy> Of(Game g)
        {
            var l = new List<SaveCopy>(); if (!Directory.Exists(Root(g))) return l;
            foreach (var d in new DirectoryInfo(Root(g)).GetDirectories()) { DateTime t; if (File.Exists(Path.Combine(d.FullName, "from.json")) && DateTime.TryParseExact(d.Name.Substring(0, Math.Min(15, d.Name.Length)), "yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out t)) l.Add(new SaveCopy { Dir = d.FullName, When = t, Size = d.GetFiles().Sum(f => f.Length) }); }
            return l.OrderByDescending(x => x.Dir).ToList();
        }
        // Null when a copy was made, else why not.
        public static string Make(Game g, DateTime since)
        {
            string fresh = Path.Combine(Root(g), "fresh"); lock (gate)
                try
                {
                    if (Directory.Exists(fresh)) Directory.Delete(fresh, true); var zips = OnDisk(g) ? Zips(g, fresh) : null; var files = zips != null ? zips.Keys.ToList() : Files(g, since).ToList(); if (files.Count == 0) return "No saved games were found"; if (files.Sum(f => new FileInfo(f).Length) > Most) return "That folder is over 1 GB";
                    var old = Of(g); if (old.Count > 0 && Print(files) == Print(Items(old[0]).Select(i => Path.Combine(old[0].Dir, i.Stored)))) return "Nothing has changed since the last copy";
                    string dir = Path.Combine(Root(g), DateTime.Now.ToString("yyyyMMdd-HHmmss")); for (int i = 2; Directory.Exists(dir); i++) dir = Path.Combine(Root(g), DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + i);
                    string part = Path.Combine(Root(g), "part"); if (Directory.Exists(part)) Directory.Delete(part, true); Directory.CreateDirectory(part); var items = new List<Item>();
                    foreach (var f in files) { var i = new Item { Stored = items.Count.ToString("0000") + Path.GetExtension(f), From = zips != null ? zips[f] : f }; using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) using (var t = File.Create(Path.Combine(part, i.Stored))) s.CopyTo(t); items.Add(i); }
                    File.WriteAllText(Path.Combine(part, "from.json"), new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(items)); Directory.Move(part, dir);
                    foreach (var x in Of(g).Skip(Keep)) Directory.Delete(x.Dir, true); return null;
                }
                catch (Exception e) { Store.Log("Saves of " + g.Title + ": " + e.Message); return "The copy failed. See data\\log.txt"; }
                finally { try { if (Directory.Exists(fresh)) Directory.Delete(fresh, true); } catch (IOException) { } }
        }
        static List<Item> Items(SaveCopy c) { return Store.ReadFile<List<Item>>(Path.Combine(c.Dir, "from.json")) ?? new List<Item>(); }
        // Puts a copy back. What is there now is kept as a copy first.
        public static string Restore(Game g, SaveCopy c)
        {
            string e = null; var held = Path.Combine(Root(g), "restoring");      // out of the way, as the new copy may push the oldest out
            lock (gate)
                try
                {
                    var items = Items(c); if (items.Count == 0) return "That copy cannot be read"; if (Directory.Exists(held)) Directory.Delete(held, true); Directory.CreateDirectory(held); foreach (var i in items) File.Copy(Path.Combine(c.Dir, i.Stored), Path.Combine(held, i.Stored));
                    e = Make(g, DateTime.MinValue); if (e != null && e.StartsWith("The copy failed")) return "The saves there now could not be kept, so nothing was changed";
                    foreach (var i in items) { if (i.From.StartsWith(Hard)) { XboxDisk.Change(SaveShelf.Disk, i.From.Substring(Hard.Length), File.ReadAllBytes(Path.Combine(held, i.Stored))); continue; } Directory.CreateDirectory(Path.GetDirectoryName(i.From)); File.Copy(Path.Combine(held, i.Stored), i.From, true); } return null;
                }
                catch (Exception x) { Store.Log("Saves of " + g.Title + ": " + x.Message); return x is IOException && OnDisk(g) ? x.Message : "It could not be put back. See data\\log.txt"; }
                finally { try { if (Directory.Exists(held)) Directory.Delete(held, true); } catch (IOException) { } }
        }
    }
}
