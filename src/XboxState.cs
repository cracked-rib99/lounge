using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Lounge
{
    // A save state of the Xbox holds the console's memory, and with it up to sixteen pages of the hard disk as they were back then: the table of free space, folders.
    // The hard disk itself is not in the state. Loading an old one made the console write its old table over the present one, and new saves over those of other games.
    // So the pages are marked as unused in the state before the core gets it, as the console itself does with a disk that was changed; it then reads the disk again.
    class XboxState
    {
        const long Saves = 0x1312D6000; const uint Tables = 0xF000;       // the length of the partition with the saves; where the console keeps its page tables
        readonly byte[] s; readonly Dictionary<uint, int> spot = new Dictionary<uint, int>(), fill = new Dictionary<uint, int>(); readonly Dictionary<uint, uint> map = new Dictionary<uint, uint>();
        public class Page { public long Block; public int At; public uint Where; public bool Busy; }       // At: where in the state its owner is written
        public readonly List<Page> Pages = new List<Page>(); public bool Found;

        long Big(int o, int n) { long v = 0; for (int i = 0; i < n; i++) v = v << 8 | s[o + i]; return v; }
        // The state is a stream of QEMU: the memory in pages of 4 KB, those of one repeated byte shortened.
        public XboxState(byte[] state)
        {
            s = state; int o = 0; while (o < 256 && !(s[o] == 'Q' && s[o + 1] == 'E' && s[o + 2] == 'V' && s[o + 3] == 'M')) o++; if (o == 256) throw new FormatException("no such state"); o += 8;
            if (s[o] == 7) o += 5 + (int)Big(o + 1, 4); if (s[o] != 1) throw new FormatException("no memory in the state"); o += 6 + s[o + 5] + 8;
            string name = ""; bool done = false; while (!done)
            {
                while (true)
                {
                    long a = Big(o, 8); int flags = (int)(a & 0xFFF); a &= ~0xFFFL; o += 8; if ((flags & 0x10) != 0) break;
                    if ((flags & 4) != 0) { while (a > 0) { o += 1 + s[o]; a -= Big(o, 8); o += 8; } continue; }
                    if ((flags & 0x0A) == 0) throw new FormatException("an unknown part in the state"); if ((flags & 0x20) == 0) { name = Encoding.ASCII.GetString(s, o + 1, s[o]); o += 1 + s[o]; }
                    bool mine = name == "xbox.ram"; if ((flags & 2) != 0) { if (mine) { fill[(uint)a] = s[o]; spot.Remove((uint)a); } o++; } else { if (mine) { spot[(uint)a] = o; fill.Remove((uint)a); } o += 4096; }
                }
                if (s[o] == 0x7E) o += 5; while (s[o] == 8) o += 5 + (int)Big(o + 3, 2); if (s[o] == 2 || s[o] == 3) o += 5; else done = true;
            }
            if (spot.Count == 0) throw new FormatException("no memory in the state"); Search();
        }
        uint Word(uint at) { int o; uint page = at & ~0xFFFu; if (spot.TryGetValue(page, out o)) return BitConverter.ToUInt32(s, o + (int)(at & 0xFFF)); int f; return fill.TryGetValue(page, out f) ? (uint)f * 0x01010101 : 0; }
        // By the console's own addresses, which its page tables lead to a place in the memory.
        uint Read(uint at) { uint p; return map.TryGetValue(at >> 12, out p) ? Word(p | at & 0xFFF) : 0; }
        void Search()
        {
            for (uint i = 0x340; i < 0x380; i++) { uint e = Word(Tables + i * 4); if ((e & 0x81) != 1) continue; for (uint k = 0; k < 1024; k++) { uint q = Word((e & ~0xFFFu) + k * 4); if ((q & 1) != 0) map[i << 10 | k] = q & ~0xFFFu; } }
            var owners = new HashSet<uint>(); foreach (uint v in map.Keys) for (uint k = 0; k < 4096; k += 4) { uint a = v << 12 | k; if (Read(a) == (uint)(Saves & 0xFFFFFFFF) && Read(a + 4) == (uint)(Saves >> 32) && Read(a + 8) == 512) owners.Add(a - 4); } Found = owners.Count > 0; if (!Found) return;
            foreach (uint v in map.Keys.ToList()) for (uint k = 0; k < 4096; k += 4)
            {
                uint a = v << 12 | k, own = Read(a); if (own < 0xD0000000 || !owners.Contains(own)) continue; uint buffer = Read(a + 4), page = buffer >> 12, block = Read(a - 4); if (page >> 16 != 0xD || !map.ContainsKey(page) || block >= Saves >> 12) continue;
                if (Read(a - 16) >> 12 != page - 1 && Read(a + 24) >> 12 != page + 1) continue;       // the entries of the list lie side by side, and so do their pages
                Pages.Add(new Page { Block = block, At = spot[map[v]] + (int)k, Where = page << 12, Busy = (buffer & 0xFFF) != 0 });
            }
        }
        public byte[] Bytes(Page p) { var b = new byte[4096]; for (uint i = 0; i < 4096; i += 4) BitConverter.GetBytes(Read(p.Where + i)).CopyTo(b, i); return b; }
        // False: the console was in the middle of writing a page that the disk now holds differently.
        public bool Renew(Func<long, byte[]> disk)
        {
            if (Pages.Any(p => p.Busy && !Bytes(p).SequenceEqual(disk(p.Block)))) return false; foreach (var p in Pages.Where(p => !p.Busy)) Array.Clear(s, p.At, 4); return true;
        }

        // Before the core gets a state. False: it must not be loaded.
        public static bool Ready(byte[] state, string disk)
        {
            try
            {
                var w = System.Diagnostics.Stopwatch.StartNew(); var x = new XboxState(state); bool ok = x.Renew(b => { using (var d = new XboxDisk(disk)) return d.Page(b); });
                Store.Log("Xbox disk: " + (ok ? x.Pages.Count + " old pages taken out of the state" : "the state was made while the game was saving, and the disk has changed since") + (x.Found ? "" : ", the saves were not open") + ", " + w.ElapsedMilliseconds + " ms"); return ok;
            }
            catch (Exception e) { Store.Log("Xbox disk: the state could not be checked, so it was not loaded. " + e.GetType().Name + ": " + e.Message); return false; }
        }
        // After making a state: not while a page is on its way to the disk.
        public static bool Quiet(byte[] state) { try { return !new XboxState(state).Pages.Any(p => p.Busy); } catch (Exception e) { Store.Log("Xbox disk: " + e.GetType().Name + ": " + e.Message); return true; } }
    }
    partial class XboxDisk { public byte[] Page(long block) { return Read(Start + block * 4096, 4096); } }
}
