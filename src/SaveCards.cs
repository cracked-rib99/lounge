using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Lounge
{
    // A memory card of the PlayStation 2, as PCSX2 keeps it: a small file system in pages of 512 bytes, each followed by 16 bytes to check it by.
    // It is read whole and changed in memory. Save() writes the new card beside the old one and only then swaps them.
    class Ps2Card
    {
        public class Entry { public int Index, Length, Cluster; public string Name; public DateTime When; public bool Folder; public byte[] Raw; }
        const int None = 0x7FFFFFFF; readonly string path; readonly byte[] d; readonly DateTime stamp; readonly int raw, off, end, root; readonly int[] fats = new int[32];
        public Ps2Card(string file) : this(File.ReadAllBytes(file)) { path = file; stamp = File.GetLastWriteTimeUtc(file); }
        public Ps2Card(byte[] b)
        {
            d = b; if (d.Length < 0x2000 || Encoding.ASCII.GetString(d, 0, 28) != "Sony PS2 Memory Card Format ") throw new InvalidDataException("not a formatted memory card"); if (BitConverter.ToUInt16(d, 0x28) != 512 || BitConverter.ToUInt16(d, 0x2A) != 2) throw new InvalidDataException("an unusual memory card");
            int all = BitConverter.ToInt32(d, 0x30); raw = (long)all * 2 * 528 == d.Length ? 528 : (long)all * 2 * 512 == d.Length ? 512 : 0; if (raw == 0) throw new InvalidDataException("the memory card has the wrong size");
            off = BitConverter.ToInt32(d, 0x34); end = BitConverter.ToInt32(d, 0x38); root = BitConverter.ToInt32(d, 0x3C); for (int i = 0; i < 32; i++) fats[i] = BitConverter.ToInt32(d, 0x50 + i * 4); if (off < 1 || end < 1 || off + end > all) throw new InvalidDataException("the memory card is damaged");
        }

        // ---- pages and clusters. A cluster is two pages.
        int Spot(int cluster, int at) { int s = (cluster * 2 + at / 512) * raw + at % 512; if (cluster < 0 || s < 0 || s + 4 > d.Length) throw new InvalidDataException("the memory card is damaged"); return s; }
        void Load(int cluster, byte[] to, int at) { for (int i = 0; i < 2; i++) Buffer.BlockCopy(d, Spot(cluster, i * 512), to, at + i * 512, 512); }
        void Put(int cluster, byte[] from, int at) { for (int i = 0; i < 2; i++) { int s = Spot(cluster, i * 512); for (int k = 0; k < 512; k++) d[s + k] = at + i * 512 + k < from.Length ? from[at + i * 512 + k] : (byte)0; Seal(s); } }
        static readonly byte[] odd = Enumerable.Range(0, 256).Select(i => { int n = 0; for (; i > 0; i >>= 1) n ^= i & 1; return (byte)n; }).ToArray();
        static readonly byte[] columns = Enumerable.Range(0, 256).Select(b => (byte)(odd[b & 0x55] | odd[b & 0x33] << 1 | odd[b & 0x0F] << 2 | odd[b & 0xAA] << 4 | odd[b & 0xCC] << 5 | odd[b & 0xF0] << 6)).ToArray();
        void Seal(int page)
        {
            if (raw != 528) return;
            for (int k = 0; k < 4; k++)
            {
                int c = 0x77, a = 0x7F, b = 0x7F; for (int i = 0; i < 128; i++) { byte x = d[page + k * 128 + i]; c ^= columns[x]; if (odd[x] != 0) { a ^= ~i & 0xFF; b ^= i; } }
                d[page + 512 + k * 3] = (byte)c; d[page + 513 + k * 3] = (byte)(a & 0x7F); d[page + 514 + k * 3] = (byte)b;
            }
            for (int i = 12; i < 16; i++) d[page + 512 + i] = 0;
        }

        // ---- which cluster follows which. The top bit says that one is in use.
        int Link(int c) { if (c < 0 || c >= end) throw new InvalidDataException("the memory card is damaged"); return Spot(BitConverter.ToInt32(d, Spot(fats[c / 65536], c / 256 % 256 * 4)), c % 256 * 4); }
        int Next(int c) { return BitConverter.ToInt32(d, Link(c)); }
        void Join(int c, int v) { int s = Link(c); Buffer.BlockCopy(BitConverter.GetBytes(v), 0, d, s, 4); Seal(s / raw * raw); }
        List<int> Chain(int c) { var l = new List<int>(); while (c != -1 && c != None) { c &= None; l.Add(c); if (l.Count > end) throw new InvalidDataException("the memory card is damaged"); int n = Next(c); if (n >= 0) throw new InvalidDataException("the memory card is damaged"); c = n; } return l; }
        byte[] Read(int cluster, int size) { if (size < 0 || size > d.Length) throw new InvalidDataException("the memory card is damaged"); var b = new byte[(size + 1023) / 1024 * 1024]; if (size == 0) return b; int at = 0; foreach (int c in Chain(cluster)) { if (at >= b.Length) break; Load(off + c, b, at); at += 1024; } if (at < b.Length) throw new InvalidDataException("the memory card is damaged"); Array.Resize(ref b, size); return b; }
        public int Free { get { int n = 0; for (int c = 0; c < end; c++) if (Next(c) >= 0) n++; return n; } }       // in KB
        public int Whole { get { return end; } }
        List<int> Take(int n) { var l = new List<int>(); for (int c = 0; c < end && l.Count < n; c++) if (Next(c) >= 0) l.Add(c); if (l.Count < n) throw new IOException("There is not enough room on that memory card"); for (int i = 0; i < n; i++) Join(l[i], i + 1 < n ? l[i + 1] | int.MinValue : -1); return l; }
        int Store(byte[] b, int size) { if (size == 0) return -1; var l = Take((size + 1023) / 1024); for (int i = 0; i < l.Count; i++) Put(off + l[i], b, i * 1024); return l[0]; }

        // ---- folders
        static DateTime Time(byte[] b, int at) { try { return new DateTime(BitConverter.ToUInt16(b, at + 6), b[at + 5], b[at + 4], b[at + 3], b[at + 2], b[at + 1], DateTimeKind.Utc).AddHours(-9).ToLocalTime(); } catch (ArgumentException) { return DateTime.MinValue; } }      // the console keeps the time of Japan
        static string Name(byte[] b, int at) { int n = 0; while (n < 32 && b[at + 64 + n] != 0) n++; return Encoding.Default.GetString(b, at + 64, n); }
        List<Entry> List(int cluster, int count)
        {
            var b = Read(cluster, count * 512); var l = new List<Entry>();
            for (int i = 0; i < count; i++) { int at = i * 512; var e = new Entry { Index = i, Length = BitConverter.ToInt32(b, at + 4), Cluster = BitConverter.ToInt32(b, at + 16), Name = Name(b, at), When = Time(b, at + 24), Raw = b.Skip(at).Take(512).ToArray() }; int mode = BitConverter.ToUInt16(b, at); e.Folder = (mode & 0x20) != 0; if ((mode & 0x8000) != 0) l.Add(e); }
            return l;
        }
        int Rooms { get { var b = new byte[1024]; Load(off + root, b, 0); return BitConverter.ToInt32(b, 4); } }
        public List<Entry> Saves() { return List(root, Rooms).Where(e => e.Index > 1 && e.Folder).ToList(); }
        public List<Entry> Inside(Entry save) { return List(save.Cluster, save.Length).Where(e => e.Name != "." && e.Name != "..").ToList(); }
        public byte[] Bytes(Entry file) { return Read(file.Cluster, file.Length); }
        public Entry Find(string name) { return Saves().FirstOrDefault(e => e.Name == name); }

        // ---- a whole save as one file, in the .psu form other tools use too
        static byte[] Clean(byte[] raw, int length) { var b = (byte[])raw.Clone(); Buffer.BlockCopy(BitConverter.GetBytes(length), 0, b, 4, 4); for (int i = 16; i < 24; i++) b[i] = 0; return b; }
        public byte[] Export(Entry save)
        {
            var all = List(save.Cluster, save.Length); var files = all.Skip(2).ToList(); if (all.Count < 2 || all[0].Name != "." || files.Any(f => f.Folder)) throw new InvalidDataException("this save is laid out in an unusual way");
            using (var m = new MemoryStream()) { Action<byte[]> w = b => m.Write(b, 0, b.Length); w(Clean(save.Raw, files.Count + 2)); w(Clean(all[0].Raw, 0)); w(Clean(all[1].Raw, 0)); foreach (var f in files) { w(Clean(f.Raw, f.Length)); var b = Bytes(f); w(b); w(new byte[(1024 - b.Length % 1024) % 1024]); } return m.ToArray(); }
        }
        public static List<KeyValuePair<string, byte[]>> Unpack(byte[] psu)
        {
            var l = new List<KeyValuePair<string, byte[]>>(); int n = BitConverter.ToInt32(psu, 4) - 2, at = 1536; for (int i = 0; i < n; i++) { int size = BitConverter.ToInt32(psu, at + 4); if (size < 0 || at + 512 + (long)size > psu.Length) throw new InvalidDataException("the copy is damaged"); var b = new byte[size]; Buffer.BlockCopy(psu, at + 512, b, 0, size); l.Add(new KeyValuePair<string, byte[]>(Name(psu, at), b)); at += 512 + (size + 1023) / 1024 * 1024; } return l;
        }
        public static string NameOf(byte[] psu) { return Name(psu, 0); }
        static void Set(byte[] b, int at, int v) { Buffer.BlockCopy(BitConverter.GetBytes(v), 0, b, at, 4); }

        public void Import(byte[] psu)
        {
            var files = Unpack(psu); if (Find(Name(psu, 0)) != null) throw new IOException("That save is on the memory card already");
            int rooms = Rooms, slot = -1; var top = Read(root, rooms * 512); for (int i = 2; i < rooms && slot < 0; i++) if ((BitConverter.ToUInt16(top, i * 512) & 0x8000) == 0) slot = i;
            int need = (files.Count + 3) / 2 + files.Sum(f => (f.Value.Length + 1023) / 1024) + (slot < 0 && rooms % 2 == 0 ? 1 : 0); if (need > Free) throw new IOException("There is not enough room on that memory card: " + need + " KB needed, " + Free + " KB free");
            if (slot < 0)
            {
                slot = rooms; if (rooms % 2 == 0) { int last = Chain(root).Last(), more = Take(1)[0]; Put(off + more, new byte[1024], 0); Join(last, more | int.MinValue); }
                var first = new byte[1024]; Load(off + root, first, 0); Set(first, 4, rooms + 1); Put(off + root, first, 0);
            }
            var dir = new byte[(files.Count + 2) * 512]; Buffer.BlockCopy(psu, 512, dir, 0, 1024); Set(dir, 4, 0); Set(dir, 16, 0); Set(dir, 20, slot); int at = 1536;
            for (int i = 0; i < files.Count; i++) { int to = (i + 2) * 512, size = files[i].Value.Length; Buffer.BlockCopy(psu, at, dir, to, 512); Set(dir, to + 16, Store(files[i].Value, size)); at += 512 + (size + 1023) / 1024 * 1024; }
            int start = Store(dir, dir.Length); var e = new byte[512]; Buffer.BlockCopy(psu, 0, e, 0, 512); Set(e, 4, files.Count + 2); Set(e, 16, start); Write(slot, e);
        }
        void Write(int slot, byte[] entry) { int c = off + Chain(root)[slot / 2]; var b = new byte[1024]; Load(c, b, 0); Buffer.BlockCopy(entry, 0, b, slot % 2 * 512, 512); Put(c, b, 0); }
        public void Remove(Entry save)
        {
            var give = new List<int>(); foreach (var f in Inside(save)) { if (f.Folder) throw new InvalidDataException("this save is laid out in an unusual way"); if (f.Length > 0) give.AddRange(Chain(f.Cluster)); } give.AddRange(Chain(save.Cluster));
            foreach (int c in give) Join(c, Next(c) & None); var e = (byte[])save.Raw.Clone(); e[1] &= 0x7F; Write(save.Index, e);
        }

        // ---- every save's print, to be sure that a change touched nothing else
        static string Print(byte[] b) { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(b)); }
        public Dictionary<string, string> Prints() { return Saves().ToDictionary(e => e.Name, e => Print(Export(e))); }
        // Changes the card in the file: opened anew, checked after, and swapped in one go.
        public static void Change(string file, string name, byte[] add)
        {
            var c = new Ps2Card(file); var before = c.Prints(); var old = c.Find(name); if (old != null) c.Remove(old); if (add != null) c.Import(add);
            before.Remove(name); if (add != null) before[name] = Print(new Ps2Card(c.d).Export(c.Find(name)));
            var now = new Ps2Card(c.d); var after = now.Prints(); if (after.Count != before.Count || before.Any(p => !after.ContainsKey(p.Key) || after[p.Key] != p.Value)) throw new InvalidDataException("the changed card did not pass its check");
            if (add != null) { var a = Unpack(add); var b = Unpack(now.Export(now.Find(name))); if (a.Count != b.Count || a.Where((x, i) => x.Key != b[i].Key || !x.Value.SequenceEqual(b[i].Value)).Any()) throw new InvalidDataException("the changed card did not pass its check"); }
            if (File.GetLastWriteTimeUtc(file) != c.stamp) throw new IOException("the memory card was changed by something else meanwhile"); SaveFiles.Swap(file, c.d);
        }
    }

    // A memory card of the first PlayStation: 15 blocks of 8 KB, and one that lists them.
    static class Ps1Card
    {
        public class Save { public int Block; public int[] Blocks; public string Code, Title; public BitmapSource Icon; }
        public static bool Is(byte[] b) { return b.Length == 131072 && b[0] == 'M' && b[1] == 'C'; }
        static int State(byte[] b, int i) { return BitConverter.ToInt32(b, i * 128); }
        public static List<Save> List(byte[] b)
        {
            var l = new List<Save>(); for (int i = 1; i < 16; i++) if (State(b, i) == 0x51) { var at = new List<int>(); int k = i; while (k > 0 && k < 16 && !at.Contains(k)) { at.Add(k); int n = BitConverter.ToUInt16(b, k * 128 + 8); k = n == 0xFFFF ? 0 : n + 1; } l.Add(new Save { Block = i, Blocks = at.ToArray(), Code = Encoding.ASCII.GetString(b, i * 128 + 10, 20).Split('\0')[0], Title = SaveFiles.Japanese(b, i * 8192 + 4, 64), Icon = Face(b, i * 8192) }); }
            return l;
        }
        // 16 x 16 dots in 16 colours.
        static BitmapSource Face(byte[] b, int at)
        {
            if (b[at] != 'S' || b[at + 1] != 'C') return null; var p = new byte[1024]; for (int i = 0; i < 256; i++) { int n = b[at + 128 + i / 2] >> (i % 2 * 4) & 15, c = BitConverter.ToUInt16(b, at + 0x60 + n * 2); if (c != 0) SaveFiles.Dot(p, i * 4, (c & 31) * 255 / 31, (c >> 5 & 31) * 255 / 31, (c >> 10 & 31) * 255 / 31, 255); } return SaveFiles.Picture(p, 16, 16);
        }
        static void Sum(byte[] b, int i) { byte x = 0; for (int k = 0; k < 127; k++) x ^= b[i * 128 + k]; b[i * 128 + 127] = x; }
        // One save as a file, in the .mcs form: its line in the list, then its blocks.
        public static byte[] Export(byte[] b, Save s) { var r = new byte[128 + s.Blocks.Length * 8192]; Buffer.BlockCopy(b, s.Block * 128, r, 0, 128); for (int i = 0; i < s.Blocks.Length; i++) Buffer.BlockCopy(b, s.Blocks[i] * 8192, r, 128 + i * 8192, 8192); return r; }
        public static void Remove(byte[] b, Save s) { foreach (int k in s.Blocks) { b[k * 128] = (byte)(0xA0 | State(b, k) & 15); Sum(b, k); } }
        public static void Import(byte[] b, byte[] mcs)
        {
            int n = (mcs.Length - 128) / 8192; var free = Enumerable.Range(1, 15).Where(i => (State(b, i) & 0xF0) == 0xA0).Take(n).ToArray(); if (n < 1) throw new InvalidDataException("the copy is damaged"); if (free.Length < n) throw new IOException("There is not enough room on that memory card");
            for (int i = 0; i < n; i++)
            {
                int k = free[i]; Array.Clear(b, k * 128, 128); if (i == 0) Buffer.BlockCopy(mcs, 0, b, k * 128, 128); b[k * 128] = (byte)(i == 0 ? 0x51 : i == n - 1 ? 0x53 : 0x52); b[k * 128 + 1] = b[k * 128 + 2] = b[k * 128 + 3] = 0;
                int next = i == n - 1 ? 0xFFFF : free[i + 1] - 1; b[k * 128 + 8] = (byte)next; b[k * 128 + 9] = (byte)(next >> 8); Sum(b, k); Buffer.BlockCopy(mcs, 128 + i * 8192, b, k * 8192, 8192);
            }
        }
        public static string CodeOf(byte[] mcs) { return Encoding.ASCII.GetString(mcs, 10, 20).Split('\0')[0]; }
    }

    // The hard disk of the Xbox: which saves are on it. The disk is a qcow2 file with a FATX file system inside. Changing it is in XboxWrite.cs.
    partial class XboxDisk : IDisposable
    {
        public class Save { public string Title, Name, Id; public long Size; public DateTime When; public BitmapSource Icon; }
        class Item { public string Name; public bool Folder; public int First, Marks; public long Size, Spot; public DateTime When; }
        const long Start = 0xABE80000, Length = 0x1312D6000; readonly FileStream f; readonly long[] top; readonly int bits, per, wide; readonly long data; readonly int root; readonly Dictionary<int, byte[]> maps = new Dictionary<int, byte[]>();
        static long Big(byte[] b, int at) { long v = 0; for (int i = 0; i < 8; i++) v = v << 8 | b[at + i]; return v; } static int Big4(byte[] b, int at) { return b[at] << 24 | b[at + 1] << 16 | b[at + 2] << 8 | b[at + 3]; }
        public XboxDisk(string file) : this(file, false) { }
        XboxDisk(string file, bool write)
        {
            f = write ? new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None) : new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            try
            {
                var h = At(0, 104); if (Big4(h, 0) != 0x514649FB || Big(h, 8) != 0 || Big4(h, 32) != 0) throw new InvalidDataException("not a plain qcow2 disk"); bits = Big4(h, 20); int n = Big4(h, 36); if (bits < 9 || bits > 21 || n < 1 || n > 1 << 20) throw new InvalidDataException("not a plain qcow2 disk");
                var t = At(Big(h, 40), n * 8); top = Enumerable.Range(0, n).Select(i => Big(t, i * 8)).ToArray(); var s = Read(Start, 16); if (Encoding.ASCII.GetString(s, 0, 4) != "FATX") throw new InvalidDataException("the disk is not formatted"); per = BitConverter.ToInt32(s, 8) * 512; root = BitConverter.ToInt32(s, 12); if (per < 512 || per > 1 << 20) throw new InvalidDataException("the disk is not formatted");
                long count = Length / per; wide = count < 0xFFF0 ? 2 : 4; data = Start + 4096 + (count * wide + 4095) / 4096 * 4096;
            }
            catch { f.Dispose(); throw; }
        }
        public void Dispose() { f.Dispose(); }
        byte[] At(long pos, int n) { var b = new byte[n]; f.Position = pos; int got = 0, k; while (got < n && (k = f.Read(b, got, n - got)) > 0) got += k; return b; }
        byte[] Read(long pos, int n)
        {
            var r = new byte[n]; int done = 0, size = 1 << bits;
            while (done < n)
            {
                long i = pos >> bits; int k = (int)(i >> bits - 3), some = (int)Math.Min(n - done, size - (pos & size - 1)); long map = k < top.Length ? top[k] & Where : 0;
                if (map != 0) { byte[] m; if (!maps.TryGetValue(k, out m)) maps[k] = m = At(map, size); long e = Big(m, (int)(i & (size / 8 - 1)) * 8); if ((e >> 62 & 1) != 0) throw new InvalidDataException("the disk is packed"); if ((e & Where) != 0 && (e & 1) == 0) Buffer.BlockCopy(At((e & Where) + (pos & size - 1), some), 0, r, done, some); }
                done += some; pos += some;
            }
            return r;
        }
        byte[] Chain(int c, long most) { var m = new MemoryStream(); for (int i = 0; c > 0 && (wide == 4 ? (uint)c < 0xFFFFFFF0 : c < 0xFFF0) && m.Length < most && i < 4096; i++) { m.Write(Read(data + (long)(c - 1) * per, per), 0, per); var b = Read(Start + 4096 + (long)c * wide, wide); c = wide == 2 ? BitConverter.ToUInt16(b, 0) : BitConverter.ToInt32(b, 0); } return m.ToArray(); }
        List<Item> List(int c)
        {
            var b = Chain(c, 1 << 20); var l = new List<Item>(); int here = c;
            for (int i = 0; i + 64 <= b.Length && b[i] != 0 && b[i] != 255; i += 64)
            {
                if (i > 0 && i % per == 0) here = wide == 2 ? BitConverter.ToUInt16(Read(Start + 4096 + (long)here * 2, 2), 0) : After(here);
                if (b[i] == 0xE5) continue; if (b[i] > 42) break; int t = BitConverter.ToUInt16(b, i + 0x34), d = BitConverter.ToUInt16(b, i + 0x36); DateTime w = DateTime.MinValue; try { w = new DateTime(2000 + (d >> 9), d >> 5 & 15, d & 31, t >> 11, t >> 5 & 63, (t & 31) * 2 % 60); } catch (ArgumentException) { }
                l.Add(new Item { Name = Encoding.ASCII.GetString(b, i + 2, b[i]), Folder = (b[i + 1] & 16) != 0, Marks = b[i + 1], First = BitConverter.ToInt32(b, i + 0x2C), Size = BitConverter.ToUInt32(b, i + 0x30), When = w, Spot = data + (long)(here - 1) * per + i % per });
            }
            return l;
        }
        long Weigh(int c, int deep) { return deep > 6 ? 0 : List(c).Sum(i => i.Folder ? Weigh(i.First, deep + 1) : i.Size); }
        string Meta(List<Item> l, string file, string key)
        {
            var i = l.FirstOrDefault(x => x.Name.Equals(file, StringComparison.OrdinalIgnoreCase)); if (i == null) return null; var b = Chain(i.First, 65536); int n = (int)Math.Min(i.Size, b.Length); string s = Encoding.Unicode.GetString(b, 0, n).TrimStart('\uFEFF'); var lines = s.Split('\r', '\n'); var hit = lines.FirstOrDefault(x => x.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase)); return hit == null ? null : hit.Substring(key.Length + 1).Trim();
        }
        BitmapSource Face(List<Item> l, string file) { var i = l.FirstOrDefault(x => x.Name.Equals(file, StringComparison.OrdinalIgnoreCase)); return i == null || i.Size > 1 << 20 ? null : SaveFiles.Xpr(Chain(i.First, i.Size)); }
        public List<Save> Saves()
        {
            var r = new List<Save>(); var u = List(root).FirstOrDefault(i => i.Folder && i.Name.Equals("UDATA", StringComparison.OrdinalIgnoreCase)); if (u == null) return r;
            foreach (var g in List(u.First).Where(i => i.Folder))
            {
                var l = List(g.First); string title = Meta(l, "TitleMeta.xbx", "TitleName") ?? g.Name; var face = Face(l, "TitleImage.xbx");
                foreach (var s in l.Where(i => i.Folder)) { var x = List(s.First); if (x.Count > 0) r.Add(new Save { Id = g.Name + "\\" + s.Name, Title = title, Name = Meta(x, "SaveMeta.xbx", "Name") ?? s.Name, Size = Weigh(s.First, 0), When = x.Max(i => i.When), Icon = Face(x, "SaveImage.xbx") ?? face }); }
            }
            return r;
        }
    }

    // Small helpers for reading what consoles write.
    static class SaveFiles
    {
        public static void Swap(string path, byte[] b) { string t = path + ".new"; File.WriteAllBytes(t, b); if (!File.ReadAllBytes(t).SequenceEqual(b)) { File.Delete(t); throw new IOException("the disk did not keep what was written"); } if (File.Exists(path)) File.Replace(t, path, null); else File.Move(t, path); }
        // Titles are in Japanese full-width letters even when they are English.
        public static string Japanese(byte[] b, int at, int n) { int k = 0; while (k < n && b[at + k] != 0) k++; string s = Encoding.GetEncoding(932).GetString(b, at, k).Normalize(NormalizationForm.FormKC); return string.Join(" ", new string(s.Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)); }
        public static void Dot(byte[] p, int at, int r, int g, int b, int a) { p[at] = (byte)b; p[at + 1] = (byte)g; p[at + 2] = (byte)r; p[at + 3] = (byte)a; }
        public static BitmapSource Picture(byte[] p, int w, int h) { var s = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, p, w * 4); s.Freeze(); return s; }

        // GameCube: the banner of a save, else the first of its small pictures. Colours of 16 bits, in tiles.
        static void Five(byte[] p, int at, int c) { if ((c & 0x8000) != 0) Dot(p, at, (c >> 10 & 31) * 255 / 31, (c >> 5 & 31) * 255 / 31, (c & 31) * 255 / 31, 255); else Dot(p, at, (c >> 8 & 15) * 17, (c >> 4 & 15) * 17, (c & 15) * 17, (c >> 12 & 7) * 255 / 7); }
        static BitmapSource Tiles(byte[] b, int at, int w, int h, int palette)
        {
            int tw = palette < 0 ? 4 : 8, unit = palette < 0 ? 2 : 1; if (at < 0 || at + w * h * unit > b.Length || palette >= 0 && palette + 512 > b.Length) return null; var p = new byte[w * h * 4];
            for (int ty = 0; ty < h; ty += 4) for (int tx = 0; tx < w; tx += tw) for (int y = 0; y < 4; y++) for (int x = 0; x < tw; x++) { int c; if (palette < 0) { c = b[at] << 8 | b[at + 1]; at += 2; } else { int i = palette + b[at++] * 2; c = b[i] << 8 | b[i + 1]; } Five(p, ((ty + y) * w + tx + x) * 4, c); }
            return Picture(p, w, h);
        }
        public static BitmapSource Gci(byte[] b)
        {
            int banner = b[7] & 3, at = 64 + (b[0x2C] << 24 | b[0x2D] << 16 | b[0x2E] << 8 | b[0x2F]), kinds = b[0x30] << 8 | b[0x31]; if (at < 64 || at >= b.Length) return null; if (banner == 1) return Tiles(b, at, 96, 32, at + 3072); if (banner == 2) return Tiles(b, at, 96, 32, -1);
            int first = kinds & 3; if (first == 2) return Tiles(b, at, 32, 32, -1); if (first == 3) return Tiles(b, at, 32, 32, at + 1024); if (first != 1) return null; int end = at; for (int i = 0; i < 8; i++) { int k = kinds >> i * 2 & 3; end += k == 2 ? 2048 : k == 1 ? 1024 : k == 3 ? 1536 : 0; } return Tiles(b, at, 32, 32, end);
        }
        // Xbox: a texture with its header. DXT1, or 32 bits a dot in the order the graphics card likes.
        public static BitmapSource Xpr(byte[] b)
        {
            if (b.Length < 64 || b[0] != 'X' || b[1] != 'P' || b[2] != 'R') return null; int at = BitConverter.ToInt32(b, 8), f = BitConverter.ToInt32(b, 24), kind = f >> 8 & 255, w = 1 << (f >> 20 & 15), h = 1 << (f >> 24 & 15); if (w > 512 || h > 512 || at < 0) return null; var p = new byte[w * h * 4];
            if (kind == 0x0C)
            {
                if (at + w * h / 2 > b.Length) return null;
                for (int y = 0; y < h; y += 4) for (int x = 0; x < w; x += 4, at += 8)
                    {
                        int a = BitConverter.ToUInt16(b, at), c = BitConverter.ToUInt16(b, at + 2); uint bits = BitConverter.ToUInt32(b, at + 4); Func<int, int[]> rgb = v => new[] { (v >> 11) * 255 / 31, (v >> 5 & 63) * 255 / 63, (v & 31) * 255 / 31 }; int[] i = rgb(a), j = rgb(c);
                        for (int k = 0; k < 16; k++, bits >>= 2) { int n = (int)(bits & 3), px = x + k % 4, py = y + k / 4; if (px >= w || py >= h) continue; if (n == 3 && a <= c) continue; Func<int, int> m = z => n == 0 ? i[z] : n == 1 ? j[z] : a > c ? (n == 2 ? (2 * i[z] + j[z]) / 3 : (i[z] + 2 * j[z]) / 3) : (i[z] + j[z]) / 2; Dot(p, (py * w + px) * 4, m(0), m(1), m(2), 255); }
                    }
                return Picture(p, w, h);
            }
            if (kind == 6 || kind == 7)
            {
                if (at + w * h * 4 > b.Length) return null; int low = Math.Min(w, h);
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { int n = 0, s = 0; for (int k = 1; k < low; k <<= 1) { if ((x & k) != 0) n |= 1 << s; s++; if ((y & k) != 0) n |= 1 << s; s++; } n += (w > h ? x / low : y / low) * low * low; for (int q = 0; q < 4; q++) p[(y * w + x) * 4 + q] = q == 3 && kind == 7 ? (byte)255 : b[at + n * 4 + q]; }
                return Picture(p, w, h);
            }
            return null;
        }
        // PSP: names and words about a save.
        public static Dictionary<string, string> Sfo(byte[] b)
        {
            var r = new Dictionary<string, string>(); if (b.Length < 20 || BitConverter.ToInt32(b, 0) != 0x46535000) return r; int keys = BitConverter.ToInt32(b, 8), data = BitConverter.ToInt32(b, 12), n = BitConverter.ToInt32(b, 16);
            for (int i = 0; i < n && 36 + i * 16 <= b.Length; i++) { int at = 20 + i * 16, k = keys + BitConverter.ToUInt16(b, at), e = k, len = BitConverter.ToInt32(b, at + 4), d = data + BitConverter.ToInt32(b, at + 12); if (b[at + 3] != 2 || k < 0 || d < 0 || len < 0 || (long)d + len > b.Length) continue; while (e < b.Length && b[e] != 0) e++; r[Encoding.ASCII.GetString(b, k, e - k)] = Encoding.UTF8.GetString(b, d, len).Split('\0')[0]; }
            return r;
        }
    }
}
