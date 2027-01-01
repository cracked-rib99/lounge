using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace Lounge
{
    // What a save looks like: the solid icon a PlayStation 2 game drew for it, or a picture.
    class SaveIcon { public BitmapSource Picture; public bool Dots; public Ps2Icon Solid; }

    // One thing on the save data screen.
    class SaveData
    {
        public enum Of { Save, State, Copy }
        public Of Kind; public string Console, Title = "", Line = "", File, Name, Cover; public int Card; public long Size; public DateTime When; public bool LookOnly; public Game Game; public SaveCopy Old; public Kept Kept; public Func<SaveIcon> Draw; SaveIcon icon; bool drawn;
        // Off the screen's thread.
        public SaveIcon Icon() { lock (this) { if (!drawn) { drawn = true; try { icon = Draw == null ? null : Draw(); } catch (Exception e) { Store.Log("Icon of " + Title + ": " + e.Message); } } return icon; } }
    }
    // A single save kept by hand, or before it was deleted: data\saves\single\<time>\ holds it and these words about it.
    public class Kept { public string Console, Form, Title, Line, Name, File, From; public int Card; public long Size; public DateTime When, Saved; internal string Dir; }

    static class SaveShelf
    {
        public static string System; public static bool Locked;               // tests: copies of the user's cards; without them nothing may be changed
        static string Root { get { return System ?? Player.SystemDir; } }
        static string Singles { get { return Path.Combine(Store.DataDir, "saves", "single"); } }
        static readonly object gate = new object();
        public static string Disk { get { return Path.Combine(Root, XboxCore.Home, "xbox_hdd.qcow2"); } }
        public static readonly string[] Endings = { ".srm", ".sav", ".dsv", ".mcr", ".mcd", ".bkr", ".brm", ".eep", ".fla", ".sra" };

        public static string Card(int n) { return Path.Combine(Root, Ps2Core.Home, "memcards", "Mcd00" + n + ".ps2"); }
        static Func<SaveIcon> Pic(BitmapSource b, bool dots) { return b == null ? null : (Func<SaveIcon>)(() => new SaveIcon { Picture = b, Dots = dots }); }
        static T Try<T>(string what, Func<T> f, T or) { try { return f(); } catch (Exception e) { Store.Log("Saves, " + what + ": " + e.Message); return or; } }

        // All saves, states and kept copies of every console. Slow the first time, so off the screen's thread. The library is handed in, as it belongs to that thread.
        public static List<SaveData> All(List<Game> games, Game one = null)
        {
            lock (gate)
            {
                if (one != null) games = games.Where(g => g.Platform == one.Platform).ToList(); var l = new List<SaveData>(); foreach (var k in Consoles.All.Where(k => one == null || k.Name == one.Platform)) { string name = k.Name; var own = games.Where(g => g.Platform == name).ToList(); l.AddRange(Try(name, () => Console(name, own), new List<SaveData>())); }
                l.AddRange(Try("copies", () => Copies(games), new List<SaveData>())); if (one != null) { var mine = Of(one); l = l.Where(mine).ToList(); } return l;
            }
        }
        // Which saves are those of one game: by its number where the console saves for all games in one place, else by its file.
        static Func<SaveData, bool> Of(Game g)
        {
            Func<string, string> bare = s => (s ?? "").Replace("-", "").ToUpperInvariant(); Func<SaveData, bool> named = null; string id = null; Func<string, string> read = null;
            if (g.Platform == "Xbox") { read = XboxRegion.Title; named = s => s.Name != null && s.Name.StartsWith(id + "\\", StringComparison.OrdinalIgnoreCase); }
            if (g.Platform == "PlayStation 2") { read = r => g.Serial; named = s => bare(s.Name).Contains(bare(id)); }
            if (g.Platform == "PSP") { read = r => GameSettings.Psp(r) ?? g.Serial; named = s => bare(s.Name).StartsWith(bare(id)); }
            if (g.Platform == "GameCube") { read = Backups.GameCube; named = s => s.Name != null && s.Name.IndexOf("-" + id + "-", StringComparison.OrdinalIgnoreCase) >= 0; }
            if (read != null) id = g.Rom == null ? null : Try("number of " + g.Title, () => read(g.Rom), null); return s => s.Game != null ? s.Game == g : named != null && !string.IsNullOrEmpty(id) && s.Kind != SaveData.Of.State && s.Old == null && named(s);
        }
        static Game GameOf(List<Game> l, string file) { return l.FirstOrDefault(g => g.Rom != null && Path.GetFileNameWithoutExtension(g.Rom).Equals(file, StringComparison.OrdinalIgnoreCase)); }
        static string Tidy(string file) { return Regex.Replace(file, @"\s*[\(\[].*?[\)\]]", "").Trim(); }

        static List<SaveData> Console(string name, List<Game> games)
        {
            var l = new List<SaveData>(); string dir = Player.Folder(name);
            if (name == "PlayStation 2") for (int i = 1; i < 3; i++) { int n = i; if (File.Exists(Card(n))) l.AddRange(Try("memory card " + n, () => Ps2(n, games), new List<SaveData>())); }
            if (name == "Xbox") { string disk = Disk; if (File.Exists(disk)) l.AddRange(Try("Xbox hard disk", () => { using (var x = new XboxDisk(disk)) return x.Saves().Select(s => new SaveData { Console = name, Title = s.Title, Line = s.Name, Size = s.Size, When = s.When, File = disk, Name = s.Id, Draw = Pic(s.Icon, false) }).ToList(); }, new List<SaveData>())); }
            if (!Directory.Exists(dir)) return l;
            if (name == "GameCube") { string gc = Path.Combine(dir, @"User\GC"); if (Directory.Exists(gc)) foreach (string f in Directory.GetFiles(gc, "*.gci", SearchOption.AllDirectories)) { var s = Try(Path.GetFileName(f), () => Gci(f, games), null); if (s != null) l.Add(s); } }
            if (name == "PSP") { string psp = Path.Combine(dir, @"PSP\SAVEDATA"); if (Directory.Exists(psp)) foreach (string d in Directory.GetDirectories(psp)) { var s = Try(Path.GetFileName(d), () => Psp(d), null); if (s != null) l.Add(s); } }
            foreach (string f in Directory.GetFiles(dir))
            {
                string end = Path.GetExtension(f).ToLowerInvariant(), rom = Path.GetFileNameWithoutExtension(f); var g = GameOf(games, rom); var i = new FileInfo(f); var m = Regex.Match(end, @"^\.(state(\d+)|auto)$");
                if (m.Success) { long goals = File.Exists(f + ".goals") ? new FileInfo(f + ".goals").Length : 0; l.Add(new SaveData { Kind = SaveData.Of.State, Console = name, Game = g, Title = g == null ? Tidy(rom) : g.Title, Line = m.Groups[2].Success ? "Save state " + m.Groups[2].Value : "Automatic save state", File = f, Name = rom, Size = i.Length + goals, When = i.LastWriteTime, Cover = g == null ? null : g.Cover }); continue; }
                if (!Endings.Contains(end)) continue;
                if (name == "PlayStation" && i.Length == 131072) { var b = Bytes(f); if (Ps1Card.Is(b)) { foreach (var s in Ps1Card.List(b)) l.Add(new SaveData { Console = name, Game = g, Title = s.Title == "" ? s.Code : s.Title, Line = g == null ? Tidy(rom) : g.Title, File = f, Name = s.Code, Size = s.Blocks.Length * 8192, When = i.LastWriteTime, Draw = Pic(s.Icon, true), Cover = g == null ? null : g.Cover }); continue; } }
                l.Add(new SaveData { Console = name, Game = g, Title = g == null ? Tidy(rom) : g.Title, Line = "Saved on the cartridge", File = f, Name = rom, Size = i.Length, When = i.LastWriteTime, Cover = g == null ? null : g.Cover });
            }
            return l;
        }
        static byte[] Bytes(string f) { using (var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { var b = new byte[s.Length]; int at = 0, k; while (at < b.Length && (k = s.Read(b, at, b.Length - at)) > 0) at += k; return b; } }

        static List<SaveData> Ps2(int n, List<Game> games)
        {
            var card = new Ps2Card(Bytes(Card(n))); var l = new List<SaveData>();
            foreach (var e in card.Saves())
            {
                var s = new SaveData { Console = "PlayStation 2", Card = n, File = Card(n), Name = e.Name, When = e.When, Title = e.Name, Line = "" }; l.Add(s);
                try
                {
                    var files = card.Inside(e); s.Size = (files.Sum(f => (f.Length + 1023) / 1024) + (files.Count + 3) / 2) * 1024L; s.LookOnly = files.Any(f => f.Folder); var sys = files.FirstOrDefault(f => f.Name.Equals("icon.sys", StringComparison.OrdinalIgnoreCase));
                    if (sys != null) { Words(card.Bytes(sys), s, name => { var f = files.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)); return f == null ? null : card.Bytes(f); }); }
                }
                catch (Exception x) { s.LookOnly = true; Store.Log("Save " + e.Name + ": " + x.Message); }
                // Without words or a picture of its own, those of the game with that number.
                if (s.Title == e.Name || s.Draw == null) { var g = games.FirstOrDefault(x => x.Serial != null && x.Platform == "PlayStation 2" && e.Name.IndexOf(x.Serial, StringComparison.OrdinalIgnoreCase) >= 0); if (g != null) { s.Cover = g.Cover; if (s.Title == e.Name) { s.Title = g.Title; s.Line = "No title of its own"; } } }
            }
            return l;
        }
        // icon.sys: two lines of title, and the file with the icon.
        static void Words(byte[] b, SaveData s, Func<string, byte[]> file)
        {
            if (b.Length < 324) return; int cut = BitConverter.ToUInt16(b, 6), n = 68; s.Title = SaveFiles.Japanese(b, 192, cut > 0 && cut < n ? cut : n); if (cut > 0 && cut < n) s.Line = SaveFiles.Japanese(b, 192 + cut, n - cut); if (s.Title == "") { s.Title = s.Line == "" ? s.Name : s.Line; s.Line = ""; }
            string icon = Encoding.ASCII.GetString(b, 260, 64).Split('\0')[0]; var data = Try("icon " + icon, () => file(icon), null); if (data != null && data.Length > 20) s.Draw = () => new SaveIcon { Solid = new Ps2Icon(data) };
        }
        static SaveData Gci(string f, List<Game> games)
        {
            var b = Bytes(f); if (b.Length < 0x2040) return null; int at = 64 + (b[0x3C] << 24 | b[0x3D] << 16 | b[0x3E] << 8 | b[0x3F]); long t = (long)b[0x28] << 24 | (long)b[0x29] << 16 | (long)b[0x2A] << 8 | b[0x2B]; bool words = at >= 64 && at + 64 <= b.Length;
            string title = words ? SaveFiles.Japanese(b, at, 32) : ""; return new SaveData { Console = "GameCube", Title = title == "" ? Path.GetFileNameWithoutExtension(f) : title, Line = words ? SaveFiles.Japanese(b, at + 32, 32) : "", File = f, Name = Path.GetFileName(f), Size = b.Length - 64, When = new DateTime(2000, 1, 1).AddSeconds(t), Draw = () => { var p = SaveFiles.Gci(b); return p == null ? null : new SaveIcon { Picture = p, Dots = true }; } };
        }
        static SaveData Psp(string d)
        {
            string sfo = Path.Combine(d, "PARAM.SFO"), png = Path.Combine(d, "ICON0.PNG"); var files = new DirectoryInfo(d).GetFiles("*", SearchOption.AllDirectories); if (files.Length == 0) return null; var w = File.Exists(sfo) ? SaveFiles.Sfo(Bytes(sfo)) : new Dictionary<string, string>(); string title, line; if (!w.TryGetValue("TITLE", out title) || title.Trim() == "") title = Path.GetFileName(d); if (!w.TryGetValue("SAVEDATA_TITLE", out line)) line = "";
            return new SaveData { Console = "PSP", Title = title.Trim(), Line = line.Trim(), File = d, Name = Path.GetFileName(d), Size = files.Sum(x => x.Length), When = files.Max(x => x.LastWriteTime), Draw = () => { if (!File.Exists(png)) return null; using (var m = new MemoryStream(Bytes(png))) { var p = new BitmapImage(); p.BeginInit(); p.CacheOption = BitmapCacheOption.OnLoad; p.StreamSource = m; p.EndInit(); p.Freeze(); return new SaveIcon { Picture = p }; } } };
        }

        // ---- copies: single ones, and the ones made after playing
        static List<SaveData> Copies(List<Game> games)
        {
            var l = new List<SaveData>();
            if (Directory.Exists(Singles)) foreach (string d in Directory.GetDirectories(Singles)) { var k = Try("copy", () => Store.ReadFile<Kept>(Path.Combine(d, "save.json")), null); if (k == null || k.Console == null || k.File == null) continue; k.Dir = d; var s = Try("copy", () => One(k, games), null); if (s != null) l.Add(s); }
            foreach (var g in games.Where(x => Consoles.Of(x.Platform) != null)) foreach (var c in Backups.Of(g)) l.Add(new SaveData { Kind = SaveData.Of.Copy, Console = g.Platform, Game = g, Title = g.Title, Line = Backups.Shared(g) ? "Both memory cards, after playing" : "Copied after playing", Old = c, File = c.Dir, Size = c.Size, When = c.When, Cover = g.Cover });
            return l;
        }
        static SaveData One(Kept k, List<Game> games)
        {
            string f = Path.Combine(k.Dir, k.File); var g = k.Form == "file" || k.Form == "mcs" ? GameOf(games.Where(x => x.Platform == k.Console).ToList(), Path.GetFileNameWithoutExtension(k.From)) : null; SaveData s = null;
            if (k.Form == "psp" ? !Directory.Exists(f) : !File.Exists(f)) return null;
            if (k.Form == "psp") s = Psp(f); if (k.Form == "gci") s = Gci(f, games);
            if (k.Form == "psu") { s = new SaveData { Name = k.Name }; var files = Ps2Card.Unpack(Bytes(f)); var sys = files.FirstOrDefault(x => x.Key.Equals("icon.sys", StringComparison.OrdinalIgnoreCase)); if (sys.Value != null) Words(sys.Value, s, n => files.FirstOrDefault(x => x.Key.Equals(n, StringComparison.OrdinalIgnoreCase)).Value); }
            if (k.Form == "zip") { var b = Bytes(f); s = new SaveData { Draw = () => { var p = XboxDisk.Look(b).Icon; return p == null ? null : new SaveIcon { Picture = p }; } }; }
            if (k.Form == "mcs") { var b = Bytes(f); var c = new byte[131072]; c[0] = (byte)'M'; c[1] = (byte)'C'; for (int i = 1; i < 16; i++) c[i * 128] = 0xA0; Ps1Card.Import(c, b); s = new SaveData { Draw = Pic(Ps1Card.List(c)[0].Icon, true) }; }
            if (s == null) s = new SaveData(); s.Kind = SaveData.Of.Copy; s.Console = k.Console; s.Title = k.Title; s.Line = k.Line; s.Size = k.Size; s.When = k.When.ToLocalTime(); s.Kept = k; s.File = k.Dir; s.Name = k.Name; s.Game = g; s.Card = k.Card; s.Cover = g == null ? null : g.Cover; return s;
        }

        // ---- changes. Each returns null when done, else why not.
        static string Do(string what, Action run)
        {
            if (Locked) return "Not in a test"; lock (gate) try { run(); return null; } catch (Exception e) { Store.Log("Saves, " + what + ": " + e); return e is IOException || e is InvalidDataException || e is UnauthorizedAccessException ? char.ToUpper(e.Message[0]) + e.Message.Substring(1).TrimEnd('.') : "It did not work. See data\\log.txt"; }
        }
        static void Tree(string from, string to) { foreach (string f in Directory.GetFiles(from, "*", SearchOption.AllDirectories)) { string o = Path.Combine(to, f.Substring(from.TrimEnd('\\').Length + 1)); Directory.CreateDirectory(Path.GetDirectoryName(o)); File.Copy(f, o); } }
        static string Form(SaveData s) { return s.Console == "PlayStation 2" ? "psu" : s.Console == "Xbox" ? "zip" : s.Console == "PSP" ? "psp" : s.Console == "GameCube" ? "gci" : s.Console == "PlayStation" && Ps1(s.File) ? "mcs" : "file"; }
        static bool Ps1(string f) { return new FileInfo(f).Length == 131072 && Ps1Card.Is(Bytes(f)); }
        static Ps1Card.Save Find1(byte[] b, string code) { var s = Ps1Card.List(b).FirstOrDefault(x => x.Code == code); if (s == null) throw new IOException("That save is no longer there"); return s; }
        static byte[] Pack(int card, string name) { var c = new Ps2Card(Bytes(Card(card))); var e = c.Find(name); if (e == null) throw new IOException("That save is no longer there"); return c.Export(e); }

        static void KeepIt(SaveData s)
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss"), dir = Path.Combine(Singles, stamp); for (int i = 2; Directory.Exists(dir); i++) dir = Path.Combine(Singles, stamp + "-" + i); string part = Path.Combine(Singles, "part"); if (Directory.Exists(part)) Directory.Delete(part, true); Directory.CreateDirectory(part);
            var k = new Kept { Console = s.Console, Form = Form(s), Title = s.Title, Line = s.Line, Name = s.Name, From = s.File, Card = s.Card, Size = s.Size, Saved = s.When, When = DateTime.Now }; byte[] b = null; k.File = k.Form == "psp" || k.Form == "gci" ? s.Name : k.Form == "file" ? Path.GetFileName(s.File) : "save." + k.Form;
            if (k.Form == "psp") Tree(s.File, Path.Combine(part, k.File)); else b = k.Form == "psu" ? Pack(s.Card, s.Name) : k.Form == "zip" ? XboxDisk.Export(s.File, s.Name) : k.Form == "mcs" ? Ps1Card.Export(Bytes(s.File), Find1(Bytes(s.File), s.Name)) : Bytes(s.File);
            if (b != null) { string f = Path.Combine(part, k.File); File.WriteAllBytes(f, b); if (!File.ReadAllBytes(f).SequenceEqual(b)) throw new IOException("the copy could not be written"); }
            File.WriteAllText(Path.Combine(part, "save.json"), new global::System.Web.Script.Serialization.JavaScriptSerializer().Serialize(k)); Directory.Move(part, dir);
        }
        static bool Bin(string f) { if (System == null) return Shots.Recycle(f) && !Directory.Exists(f); if (Directory.Exists(f)) Directory.Delete(f, true); else File.Delete(f); return true; }
        public static string Keep(SaveData s) { return Do("copy", () => KeepIt(s)); }
        // A save goes from its card only once a copy of it is safe. States and copies go to the Recycle Bin.
        public static string Delete(SaveData s)
        {
            return Do("delete", () =>
            {
                if (s.LookOnly) throw new IOException("Lounge can only look at this one");
                if (s.Kind != SaveData.Of.Save) { if (!Bin(s.File)) throw new IOException("It could not be deleted"); if (File.Exists(s.File + ".goals")) Bin(s.File + ".goals"); return; }
                KeepIt(s); string form = Form(s);
                if (form == "psu") Ps2Card.Change(s.File, s.Name, null); else if (form == "zip") XboxDisk.Change(s.File, s.Name, null); else if (form == "mcs") { var b = Bytes(s.File); Ps1Card.Remove(b, Find1(b, s.Name)); SaveFiles.Swap(s.File, b); } else if (form == "psp") Directory.Delete(s.File, true); else File.Delete(s.File);
            });
        }
        // To the other memory card.
        public static string Across(SaveData s) { return Do("copy to the other card", () => { int to = 3 - s.Card; var b = Pack(s.Card, s.Name); Replace(b, to); }); }
        public static bool There(SaveData s, int card) { return Try("memory card " + card, () => new Ps2Card(Bytes(Card(card))).Find(s.Name) != null, false); }
        static void Replace(byte[] psu, int card) { string f = Card(card), name = Ps2Card.NameOf(psu); if (!File.Exists(f)) throw new IOException("Memory card " + card + " is not there"); var old = Ps2(card, new List<Game>()).FirstOrDefault(x => x.Name == name); if (old != null) KeepIt(old); Ps2Card.Change(f, name, psu); }
        // What is in its place is kept as a copy first.
        public static string PutBack(SaveData s)
        {
            if (Locked) return "Not in a test"; if (s.Old != null) return Backups.Restore(s.Game, s.Old);
            return Do("put back", () =>
            {
                var k = s.Kept; string f = Path.Combine(k.Dir, k.File); if (k.Form == "psu") { Replace(Bytes(f), k.Card); return; } if (k.Form == "zip") { if (!File.Exists(k.From)) throw new IOException("The Xbox hard disk is not there"); List<XboxDisk.Save> on; using (var x = new XboxDisk(k.From)) on = x.Saves(); var o = on.FirstOrDefault(x => x.Id.Equals(k.Name, StringComparison.OrdinalIgnoreCase)); if (o != null) KeepIt(new SaveData { Console = "Xbox", Title = o.Title, Line = o.Name, Name = o.Id, File = k.From, Size = o.Size, When = o.When }); XboxDisk.Change(k.From, k.Name, Bytes(f)); return; } var now = new SaveData { Console = k.Console, Title = k.Title, Line = k.Line, Name = k.Name, File = k.From, Size = k.Size, When = DateTime.Now };
                if (k.Form == "mcs")
                {
                    if (!File.Exists(k.From)) throw new IOException("Its memory card is not there. Play the game once first"); var b = Bytes(k.From); if (!Ps1Card.Is(b)) throw new IOException("Its memory card is not there. Play the game once first"); var old = Ps1Card.List(b).FirstOrDefault(x => x.Code == k.Name); if (old != null) { KeepIt(now); Ps1Card.Remove(b, old); } Ps1Card.Import(b, Bytes(f)); SaveFiles.Swap(k.From, b); return;
                }
                if (k.Form == "psp") { string to = k.From + ".new"; if (Directory.Exists(to)) Directory.Delete(to, true); Tree(f, to); if (Directory.Exists(k.From)) { KeepIt(now); Directory.Delete(k.From, true); } Directory.Move(to, k.From); return; }
                if (File.Exists(k.From)) KeepIt(now); Directory.CreateDirectory(Path.GetDirectoryName(k.From)); SaveFiles.Swap(k.From, Bytes(f));
            });
        }
        // Room left on a PlayStation 2 card, in KB; -1 when it cannot be read.
        public static int Room(int card, out int whole) { int w = 0; int n = Try("memory card " + card, () => { if (!File.Exists(Card(card))) return -1; var c = new Ps2Card(Bytes(Card(card))); w = c.Whole; return c.Free; }, -1); whole = w; return n; }
    }

    // The solid icon of a PlayStation 2 save: points, a picture around them, and often a few poses it moves between.
    class Ps2Icon
    {
        readonly Vector3D[][] poses; readonly Vector3DCollection normals; readonly PointCollection skin; readonly Int32Collection order; readonly Material paint; readonly List<Key[]> keys = new List<Key[]>(); readonly List<int> who = new List<int>(); readonly double length, speed; struct Key { public float At, Much; }
        public readonly double Tall, Wide; readonly Vector3D middle; public bool Moves { get { return poses.Length > 1 && keys.Count > 1 && length > 1; } }
        public Ps2Icon(byte[] b)
        {
            int shapes = BitConverter.ToInt32(b, 4), type = BitConverter.ToInt32(b, 8), n = BitConverter.ToInt32(b, 16), step = shapes * 8 + 16; if (shapes < 1 || shapes > 64 || n < 3 || n > 60000 || 20 + (long)n * step > b.Length) throw new InvalidDataException("an unusual icon");
            poses = Enumerable.Range(0, shapes).Select(s => new Vector3D[n]).ToArray(); normals = new Vector3DCollection(n); skin = new PointCollection(n); order = new Int32Collection(n); double r = 0, g = 0, l = 0; Func<int, double> v = at => BitConverter.ToInt16(b, at) / 4096.0;
            for (int i = 0; i < n; i++)
            {
                int at = 20 + i * step; for (int s = 0; s < shapes; s++) poses[s][i] = new Vector3D(v(at + s * 8), -v(at + s * 8 + 2), -v(at + s * 8 + 4)); at += shapes * 8;
                normals.Add(new Vector3D(v(at), -v(at + 2), -v(at + 4))); skin.Add(new Point(v(at + 8), v(at + 10))); r += b[at + 12]; g += b[at + 13]; l += b[at + 14]; order.Add(i);
            }
            normals.Freeze(); skin.Freeze(); order.Freeze(); Vector3D low = poses[0][0], high = low; foreach (var p in poses[0]) { low = new Vector3D(Math.Min(low.X, p.X), Math.Min(low.Y, p.Y), Math.Min(low.Z, p.Z)); high = new Vector3D(Math.Max(high.X, p.X), Math.Max(high.Y, p.Y), Math.Max(high.Z, p.Z)); }
            middle = (low + high) / 2; Tall = Math.Max(.01, high.Y - low.Y); Wide = Math.Max(.01, Math.Sqrt(Math.Pow(high.X - low.X, 2) + Math.Pow(high.Z - low.Z, 2)));
            // How long the movement lasts, and how much each pose counts when.
            int o = 20 + n * step; if (o + 20 <= b.Length) { length = BitConverter.ToInt32(b, o + 4); speed = BitConverter.ToSingle(b, o + 8); int count = BitConverter.ToInt32(b, o + 16); o += 20; for (int i = 0; i < count && i < 64 && o + 8 <= b.Length; i++) { int shape = BitConverter.ToInt32(b, o), k = BitConverter.ToInt32(b, o + 4); if (k < 0 || k > 1024 || o + 8 + k * 8 > b.Length) break; if (shape >= 0 && shape < shapes) { int at = o + 8; who.Add(shape); keys.Add(Enumerable.Range(0, k).Select(x => new Key { At = BitConverter.ToSingle(b, at + x * 8), Much = BitConverter.ToSingle(b, at + x * 8 + 4) }).ToArray()); } o += 8 + k * 8; } }
            var dots = (type & 4) == 0 ? null : Texture(b, o, (type & 8) != 0); Brush fill; if (dots == null) fill = Solid.B(Color.FromRgb((byte)Math.Min(255, r / n * 1.6), (byte)Math.Min(255, g / n * 1.6), (byte)Math.Min(255, l / n * 1.6))); else { var i = new ImageBrush(dots) { ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 1, 1), TileMode = TileMode.Tile, Stretch = Stretch.Fill }; RenderOptions.SetCachingHint(i, CachingHint.Cache); i.Freeze(); fill = i; }
            var m = new DiffuseMaterial(fill); m.Freeze(); paint = m;
        }
        static BitmapSource Texture(byte[] b, int at, bool packed)
        {
            const int N = 128 * 128; var c = new ushort[N]; int n = 0;
            if (!packed) { for (; n < N && at + 2 <= b.Length; n++, at += 2) c[n] = BitConverter.ToUInt16(b, at); }
            else { at += 4; while (n < N && at + 4 <= b.Length) { int k = BitConverter.ToUInt16(b, at); at += 2; if (k >= 0xFF00) for (k = 0x10000 - k; k > 0 && n < N && at + 2 <= b.Length; k--, at += 2) c[n++] = BitConverter.ToUInt16(b, at); else { ushort x = BitConverter.ToUInt16(b, at); at += 2; for (; k > 0 && n < N; k--) c[n++] = x; } } }
            if (n == 0) return null; var p = new byte[N * 4]; for (int i = 0; i < N; i++) SaveFiles.Dot(p, i * 4, (c[i] & 31) * 255 / 31, (c[i] >> 5 & 31) * 255 / 31, (c[i] >> 10 & 31) * 255 / 31, 255); return SaveFiles.Picture(p, 128, 128);
        }
        // Its points at a moment, in seconds.
        public Point3DCollection Points(double t)
        {
            var w = new double[poses.Length]; double all = 0;
            if (Moves && t >= 0) { double f = t * 60 * (speed > 0 ? Math.Min(speed, 4) : 1) % length; for (int i = 0; i < keys.Count; i++) { double much = At(keys[i], f); w[who[i]] += much; all += much; } }
            if (all < .001) { w = new double[poses.Length]; w[0] = all = 1; } int n = poses[0].Length; var p = new Point3DCollection(n); for (int i = 0; i < n; i++) { var v = new Vector3D(); for (int s = 0; s < w.Length; s++) if (w[s] != 0) v += poses[s][i] * w[s]; p.Add((Point3D)(v / all - middle)); } p.Freeze(); return p;
        }
        static double At(Key[] k, double f) { if (k.Length == 0) return 0; if (f <= k[0].At) return k[0].Much; for (int i = 1; i < k.Length; i++) if (f <= k[i].At) { double d = k[i].At - k[i - 1].At; return d <= 0 ? k[i].Much : k[i - 1].Much + (k[i].Much - k[i - 1].Much) * (f - k[i - 1].At) / d; } return k[k.Length - 1].Much; }
        public GeometryModel3D Model() { return new GeometryModel3D(new MeshGeometry3D { Positions = Points(-1), Normals = normals, TextureCoordinates = skin, TriangleIndices = order }, paint) { BackMaterial = paint }; }
    }
}
