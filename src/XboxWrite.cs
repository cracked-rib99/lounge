using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Lounge
{
    // Changing the hard disk of the Xbox: always on a copy of the disk, checked, and only then swapped in.
    // The disk may be damaged already (an old save state can make the console write over newer files), so nothing is freed or used that anything else on it lays claim to.
    partial class XboxDisk
    {
        const long Where = 0x00FFFFFFFFFFFE00; bool changes; long table; int tables;
        // Which things on the disk claim a cluster, and every file's print.
        readonly Dictionary<int, int> claims = new Dictionary<int, int>(); readonly Dictionary<string, string> prints = new Dictionary<string, string>();

        // Opens a copy for changing.
        public static XboxDisk ToChange(string file)
        {
            var x = new XboxDisk(file, true); try
            {
                var h = x.At(0, 104); int v = Big4(h, 4); if (v == 3 ? Big(h, 72) != 0 || Big(h, 88) != 0 || Big4(h, 96) != 4 : v != 2) throw new InvalidDataException("the Xbox hard disk has an unusual form"); if (Big4(h, 60) != 0) throw new InvalidDataException("the Xbox hard disk has snapshots");
                x.table = Big(h, 48); x.tables = Big4(h, 56); x.changes = true; x.l1 = Big(h, 40); if (x.wide != 4) throw new InvalidDataException("the Xbox hard disk has an unusual form"); return x;
            }
            catch { x.Dispose(); throw; }
        }
        long l1;

        // ---- the qcow2 file: a cluster of it is written in place, or added at the end when it was never used
        void Put(long pos, byte[] b, int at, int n) { f.Position = pos; f.Write(b, at, n); }
        static byte[] Big(long v) { var b = BitConverter.GetBytes(v); Array.Reverse(b); return b; }
        long Added()
        {
            int size = 1 << bits; long spot = (f.Length + size - 1) / size, per2 = size / 2; Func<long, long> block = s => { if (s / per2 * 8 >= (long)tables * size) throw new IOException("The Xbox hard disk file cannot grow further"); return Big(At(table + s / per2 * 8, 8), 0); };
            if (block(spot) == 0) { f.SetLength((spot + 1) * size); Put(spot * size, new byte[size], 0, size); Put(table + spot / per2 * 8, Big(spot * size), 0, 8); Put(spot * size + spot % per2 * 2, new byte[] { 0, 1 }, 0, 2); spot++; if (block(spot) == 0) throw new IOException("The Xbox hard disk file cannot grow further"); }
            Put(spot * size, new byte[size], 0, size); Put(block(spot) + spot % per2 * 2, new byte[] { 0, 1 }, 0, 2); return spot * size;
        }
        void Write(long pos, byte[] b)
        {
            if (!changes || pos < Start || pos + b.Length > Start + Length) throw new InvalidOperationException("outside the saves"); int done = 0, size = 1 << bits;
            while (done < b.Length)
            {
                long i = pos >> bits; int k = (int)(i >> bits - 3), slot = (int)(i & (size / 8 - 1)), some = (int)Math.Min(b.Length - done, size - (pos & size - 1)); if (k >= top.Length) throw new InvalidDataException("the Xbox hard disk is damaged");
                if ((top[k] & Where) == 0) { long a = Added(); top[k] = a | long.MinValue; Put(l1 + k * 8, Big(top[k]), 0, 8); maps[k] = new byte[size]; }
                long map = top[k] & Where; byte[] m; if (!maps.TryGetValue(k, out m)) maps[k] = m = At(map, size); long e = Big(m, slot * 8);
                if ((e & Where) == 0) { e = Added() | long.MinValue; Buffer.BlockCopy(Big(e), 0, m, slot * 8, 8); Put(map + slot * 8, m, slot * 8, 8); } else if (e >= 0 || (e & 1) != 0 || (e >> 62 & 1) != 0) throw new InvalidDataException("the Xbox hard disk has an unusual form");
                Put((e & Where) + (pos & size - 1), b, done, some); done += some; pos += some;
            }
        }

        // ---- the file system
        int Count { get { return (int)Math.Min(Length / per, (Start + Length - data) / per + 1); } }
        int After(int c) { return BitConverter.ToInt32(Read(Start + 4096 + (long)c * 4, 4), 0); }
        void Join(int c, int v) { Write(Start + 4096 + (long)c * 4, BitConverter.GetBytes(v)); }
        long Place(int c) { return data + (long)(c - 1) * per; }
        List<int> Links(int c) { var l = new List<int>(); while (c > 0 && c < Count && !l.Contains(c)) { l.Add(c); c = After(c); } return l; }
        byte[] Whole(Item i) { if (i.Size == 0) return new byte[0]; var b = Chain(i.First, i.Size); if (b.Length < i.Size) throw new InvalidDataException("the Xbox hard disk is damaged at this save"); Array.Resize(ref b, (int)i.Size); return b; }
        static bool Like(string a, string b) { return a.Equals(b, StringComparison.OrdinalIgnoreCase); }
        Item Folder(string title) { var u = List(root).FirstOrDefault(i => i.Folder && Like(i.Name, "UDATA")); if (u == null) throw new InvalidDataException("the Xbox hard disk has no place for saves"); return List(u.First).FirstOrDefault(i => i.Folder && Like(i.Name, title)); }

        void Walk(int c, string path, int deep)
        {
            foreach (int k in Links(c)) { int n; claims.TryGetValue(k, out n); claims[k] = n + 1; } if (deep > 12) return;
            foreach (var i in List(c)) { string p = path + "\\" + i.Name; if (i.Folder) { prints[p] = "folder"; Walk(i.First, p, deep + 1); } else { var l = i.Size == 0 ? new List<int>() : Links(i.First); foreach (int k in l) { int n; claims.TryGetValue(k, out n); claims[k] = n + 1; } using (var h = SHA256.Create()) prints[p] = i.Size + " " + i.When.Ticks + " " + ((long)l.Count * per < i.Size || i.Size > 1L << 30 ? "damaged" : BitConverter.ToString(h.ComputeHash(Whole(i)))); } }
        }
        void Survey() { claims.Clear(); prints.Clear(); Walk(root, "", 0); }

        // ---- one save as a zip file, laid out as on the console: UDATA\<game>\<save>\...
        public static byte[] Export(string disk, string name)
        {
            var v = name.Split('\\'); using (var x = new XboxDisk(disk)) using (var m = new MemoryStream())
            {
                var t = x.Folder(v[0]); var s = t == null ? null : x.List(t.First).FirstOrDefault(i => i.Folder && Like(i.Name, v[1])); if (s == null) throw new IOException("That save is no longer there");
                using (var z = new ZipArchive(m, ZipArchiveMode.Create, true))
                {
                    Action<Item, string> file = (i, p) => { var e = z.CreateEntry(p + i.Name); e.ExternalAttributes = i.Marks & 0x27; if (i.When.Year > 1980) e.LastWriteTime = i.When; using (var o = e.Open()) { var b = x.Whole(i); o.Write(b, 0, b.Length); } }; Action<Item, string, int> dir = null;
                    dir = (d, p, deep) => { if (deep > 8) throw new InvalidDataException("the Xbox hard disk is damaged at this save"); z.CreateEntry(p); foreach (var i in x.List(d.First)) if (i.Folder) dir(i, p + i.Name + "/", deep + 1); else file(i, p); };
                    string at = "UDATA/" + t.Name + "/"; foreach (var i in x.List(t.First).Where(i => !i.Folder)) file(i, at); dir(s, at + s.Name + "/", 0);
                }
                return m.ToArray();
            }
        }
        public static Save Look(byte[] zip)
        {
            using (var z = new ZipArchive(new MemoryStream(zip))) { Func<string, byte[]> get = n => { var e = z.Entries.Where(x => Like(x.Name, n)).OrderByDescending(x => x.FullName.Count(c => c == '/')).FirstOrDefault(); if (e == null) return null; using (var o = e.Open()) using (var m = new MemoryStream()) { o.CopyTo(m); return m.ToArray(); } }; var p = get("SaveImage.xbx"); var i = p == null ? null : SaveFiles.Xpr(p); if (i == null || !z.Entries.Any(e => Like(e.Name, "SaveImage.xbx") && e.FullName.Count(c => c == '/') > 2)) { p = get("TitleImage.xbx"); i = (p == null ? null : SaveFiles.Xpr(p)) ?? i; } return new Save { Icon = i }; }
        }

        // ---- changes
        void Remove(Item title, Item save)
        {
            var give = new List<int>(); Action<Item, int> take = null; take = (d, deep) => { give.AddRange(Links(d.First)); if (deep < 12) foreach (var i in List(d.First)) if (i.Folder) take(i, deep + 1); else if (i.Size > 0) give.AddRange(Links(i.First)); }; take(save, 0);
            Write(save.Spot, new byte[] { 0xE5 }); foreach (int c in give.Distinct()) if (claims[c] == 1) Join(c, 0);        // space that something else claims too stays taken
        }
        Queue<int> room; int Take(int before)
        {
            if (room == null) { var fat = Read(Start + 4096, Count * 4); room = new Queue<int>(Enumerable.Range(1, Count - 1).Where(c => BitConverter.ToInt32(fat, c * 4) == 0 && !claims.ContainsKey(c))); }
            if (room.Count == 0) throw new IOException("There is not enough room on the Xbox hard disk"); int n = room.Dequeue(); claims[n] = 1; Join(n, -1); if (before > 0) Join(before, n); return n;
        }
        int NewFolder() { int c = Take(0); Write(Place(c), Enumerable.Repeat((byte)0xFF, per).ToArray()); return c; }
        int NewFile(byte[] b) { int first = 0, last = 0; for (int at = 0; at < b.Length; at += per) { last = Take(last); if (first == 0) first = last; var p = new byte[per]; Buffer.BlockCopy(b, at, p, 0, Math.Min(per, b.Length - at)); Write(Place(last), p); } return first; }
        void Enter(int dir, string name, bool folder, int first, int size, DateTime when, int marks = 0)
        {
            if (name.Length == 0 || name.Length > 42 || name.Any(c => c < 32 || c > 126 || "\\/:*?\"<>|".IndexOf(c) >= 0)) throw new InvalidDataException("the copy has a name the Xbox cannot keep"); var e = Enumerable.Repeat((byte)0xFF, 64).ToArray(); e[0] = (byte)name.Length; e[1] = (byte)(folder ? 16 : marks & 0x27); Encoding.ASCII.GetBytes(name).CopyTo(e, 2); BitConverter.GetBytes(first).CopyTo(e, 0x2C); BitConverter.GetBytes(size).CopyTo(e, 0x30);
            if (when.Year < 2000 || when.Year > 2100) when = DateTime.Now; int t = when.Hour << 11 | when.Minute << 5 | when.Second / 2, d = when.Year - 2000 << 9 | when.Month << 5 | when.Day; for (int i = 0; i < 3; i++) { BitConverter.GetBytes((ushort)t).CopyTo(e, 0x34 + i * 4); BitConverter.GetBytes((ushort)d).CopyTo(e, 0x36 + i * 4); }
            var l = Links(dir); foreach (int c in l) { var b = Read(Place(c), per); for (int i = 0; i < per; i += 64) if (b[i] == 0xE5 || b[i] == 0xFF || b[i] == 0) { bool last = b[i] != 0xE5; Write(Place(c) + i, e); if (last && i + 64 < per && b[i + 64] != 0xFF && b[i + 64] != 0) Write(Place(c) + i + 64, new byte[] { 0xFF }); return; } }
            int more = NewFolder(); Join(l.Last(), more); Write(Place(more), e);
        }
        void Import(string name, byte[] zip)
        {
            var v = name.Split('\\'); using (var z = new ZipArchive(new MemoryStream(zip)))
            {
                var u = List(root).First(i => i.Folder && Like(i.Name, "UDATA")); var t = Folder(v[0]); int dir; if (t == null) { dir = NewFolder(); Enter(u.First, v[0], true, dir, 0, DateTime.Now); } else { dir = t.First; if (Links(dir).Any(c => claims[c] > 1)) throw new InvalidDataException("the folder of this game on the Xbox hard disk is damaged"); }
                var made = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { { "", dir } }; var there = List(dir).Where(i => !i.Folder).Select(i => i.Name).ToList(); Func<string, int> folder = null;
                folder = p => { int c; if (made.TryGetValue(p, out c)) return c; int k = p.LastIndexOf('/'); int up = folder(k < 0 ? "" : p.Substring(0, k)); c = NewFolder(); Enter(up, p.Substring(k + 1), true, c, 0, DateTime.Now); return made[p] = c; }; string at = "UDATA/" + v[0] + "/"; folder(v[1]);
                foreach (var e in z.Entries)
                {
                    if (!e.FullName.StartsWith(at, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("the copy is damaged"); string p = e.FullName.Substring(at.Length); if (p == "") continue; if (p.EndsWith("/")) { folder(p.TrimEnd('/')); continue; }
                    int k = p.LastIndexOf('/'); if (k < 0 && there.Any(n => Like(n, p))) continue; if (e.Length > 1 << 30) throw new InvalidDataException("the copy is damaged"); byte[] b; using (var o = e.Open()) using (var m = new MemoryStream()) { o.CopyTo(m); b = m.ToArray(); } int d = folder(k < 0 ? "" : p.Substring(0, k)); Enter(d, p.Substring(k + 1), false, NewFile(b), b.Length, e.LastWriteTime.DateTime, e.ExternalAttributes);
                }
            }
        }

        // Takes a save off the disk, or puts one there in place of what has its name.
        public static void Change(string disk, string name, byte[] zip)
        {
            var stamp = File.GetLastWriteTimeUtc(disk); string t = disk + ".new"; var v = name.Split('\\'); if (v.Length != 2) throw new InvalidDataException("the copy is damaged");
            try { using (new FileStream(disk, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } } catch (IOException) { throw new IOException("The Xbox hard disk is still in use. Restart Lounge and try again"); }
            if (new DriveInfo(Path.GetPathRoot(Path.GetFullPath(disk))).AvailableFreeSpace < new FileInfo(disk).Length + (1L << 28)) throw new IOException("There is not enough free space on this PC to change the Xbox hard disk safely");
            try
            {
                File.Copy(disk, t, true); File.SetAttributes(t, FileAttributes.Normal); Dictionary<string, string> before; string own = "\\UDATA\\" + v[0], mine = own + "\\" + v[1];
                using (var x = ToChange(t))
                {
                    x.Survey(); before = new Dictionary<string, string>(x.prints); var f = x.Folder(v[0]); var s = f == null ? null : x.List(f.First).FirstOrDefault(i => i.Folder && Like(i.Name, v[1])); if (s == null && zip == null) throw new IOException("That save is no longer there"); if (s != null) x.Remove(f, s);
                    if (zip != null) { x.Survey(); x.Import(name, zip); } x.f.Flush(true);
                }
                using (var x = new XboxDisk(t))
                {
                    x.Survey(); Func<string, bool> inside = p => Like(p, mine) || p.StartsWith(mine + "\\", StringComparison.OrdinalIgnoreCase); foreach (var p in before) { string now; if (!inside(p.Key) && (!x.prints.TryGetValue(p.Key, out now) || now != p.Value)) throw new InvalidDataException("the changed Xbox hard disk did not pass its check"); }
                    foreach (var p in x.prints.Keys) if (!before.ContainsKey(p) && !(zip != null && (inside(p) || Like(p, own) || Like(Path.GetDirectoryName(p), own)))) throw new InvalidDataException("the changed Xbox hard disk did not pass its check"); if (zip == null && x.prints.Keys.Any(inside)) throw new InvalidDataException("the changed Xbox hard disk did not pass its check");
                }
                if (zip != null) { Func<byte[], List<string>> list = b => { using (var z = new ZipArchive(new MemoryStream(b))) using (var h = SHA256.Create()) return z.Entries.Where(e => e.FullName.Count(c => c == '/') > 2).Select(e => { using (var o = e.Open()) return e.FullName.ToUpperInvariant() + " " + BitConverter.ToString(h.ComputeHash(o)); }).OrderBy(e => e, StringComparer.Ordinal).ToList(); }; if (!list(zip).SequenceEqual(list(Export(t, name)))) throw new InvalidDataException("the changed Xbox hard disk did not pass its check"); }
                if (File.GetLastWriteTimeUtc(disk) != stamp) throw new IOException("the Xbox hard disk was changed by something else meanwhile"); File.Replace(t, disk, null);
            }
            finally { if (File.Exists(t)) File.Delete(t); }
        }
    }
}
