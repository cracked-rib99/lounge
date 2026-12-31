using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Lounge
{
    // The PlayStation 2 core has PCSX2's list of fixes for single games built in, as old as the core. This takes over what a newer list says, as far as the core understands
    // it: an entry with a word the core does not know stays as it was. The core reads the result from cores\system\pcsx2\resources\GameIndex.yaml.
    static class NewerFixes
    {
        public const string Option = "pcsx2_use_external_gameindex"; const string Mark = "# Made by Lounge "; const int Way = 10;
        static readonly object gate = new object(); static HashSet<string> newer; static DateTime read;
        public static string Raw { get { return Path.Combine(Store.DataDir, "GameIndex.yaml"); } }
        static string Made { get { return Path.Combine(Player.SystemDir, "pcsx2", "resources", "GameIndex.yaml"); } }

        // Does the list have something newer for this game?
        public static bool Has(Game g)
        {
            if (g.Platform != "PlayStation 2" || g.Serial == null || !Store.Settings.AutoGames || g.State.NoAuto) return false;
            lock (gate) try
            {
                if (!File.Exists(Made)) return false; var t = File.GetLastWriteTimeUtc(Made); if (newer == null || t != read) { using (var r = new StreamReader(Made)) { bool mine = (r.ReadLine() ?? "").StartsWith(Mark); newer = new HashSet<string>(mine ? (r.ReadLine() ?? "").TrimStart('#', ' ').Split(' ') : new string[0]); } read = t; }
                return newer.Contains(g.Serial.ToUpperInvariant());
            }
            catch (IOException) { return false; }
        }
        static bool Mine() { using (var r = new StreamReader(Made)) return (r.ReadLine() ?? "").StartsWith(Mark); }

        // Builds the list anew when the core or the newer list has changed. A list the player put there is left alone.
        public static void Build(string dll)
        {
            lock (gate) try
            {
                if (!File.Exists(dll) || !File.Exists(Raw)) return; var a = new FileInfo(dll); var b = new FileInfo(Raw); string stamp = Mark + Way + " " + a.Length + " " + a.LastWriteTimeUtc.Ticks + " " + b.Length + " " + b.LastWriteTimeUtc.Ticks;
                if (File.Exists(Made)) using (var r = new StreamReader(Made)) { string first = r.ReadLine() ?? ""; if (first == stamp || !first.StartsWith(Mark)) return; }
                string old = Own(File.ReadAllBytes(dll)); if (old == null) { Store.Log("Newer fixes: the core's own list was not found"); File.Delete(Made); return; }
                var changed = new List<string>(); string text = Merge(old, File.ReadAllText(Raw).Replace("\r", ""), changed); Directory.CreateDirectory(Path.GetDirectoryName(Made));
                File.WriteAllText(Made + ".new", stamp + "\n# " + string.Join(" ", changed.Select(x => x.ToUpperInvariant())) + "\n" + text, new UTF8Encoding(false)); File.Delete(Made); File.Move(Made + ".new", Made); Store.Log("Newer fixes for " + changed.Count + " PlayStation 2 games");
            }
            catch (Exception e) { Store.Log("Newer fixes: " + e.Message); }
        }
        // The list as it is inside the core: plain text between two zero bytes.
        static string Own(byte[] b)
        {
            int at = Find(b, Encoding.ASCII.GetBytes("\nSLUS-20552:"), 0, b.Length); if (at < 0) return null; int from = at, to = at; while (from > 0 && b[from - 1] != 0) from--; while (to < b.Length && b[to] != 0) to++;
            string t = Encoding.UTF8.GetString(b, from, to - from).Replace("\r", ""); return Games(t).Count < 5000 ? null : t;
        }
        static readonly Regex game = new Regex(@"^([^\s#]\S*):.*\n(?:(?:[ #].*)?\n)*", RegexOptions.Multiline | RegexOptions.Compiled), tied = new Regex(@"[:\-] [&*]\w|<<:", RegexOptions.Compiled);
        static readonly string[] groups = { "gsHWFixes", "clampModes", "roundModes", "speedHacks", "gameFixes" };
        static Dictionary<string, string> Games(string t) { var d = new Dictionary<string, string>(); foreach (Match m in game.Matches(t)) d[m.Groups[1].Value] = m.Value; return d; }
        static string Bare(string l) { int at = l.IndexOf(" #"); return (at < 0 ? l : l.Substring(0, at)).TrimEnd(); }
        static bool Tied(string x) { return x.Split('\n').Any(l => tied.IsMatch(Bare(l))); }
        static HashSet<string> Words(string x)
        {
            var r = new HashSet<string>(); string group = ""; foreach (var raw in x.Split('\n').Skip(1))
            {
                string l = Bare(raw); if (l.Length > 2 && l.StartsWith("  ") && l[2] != ' ') { group = l.Trim().TrimEnd(':'); continue; } if (Array.IndexOf(groups, group) >= 0 && l.StartsWith("    ")) r.Add(group + " " + l.Trim());
            }
            return r;
        }
        // The core differs from PCSX2 and carries fixes of its own, which the newer list knows nothing of: Killzone stayed black without one. So what makes a game run at all is never taken
        // away, only added to. How a game is drawn is another matter: there the newer list often replaces one way by a better one, and both together would be wrong.
        static readonly string[] needed = { "clampModes", "roundModes", "speedHacks", "gameFixes" };
        static string Kept(string was, string fresh)
        {
            var have = new HashSet<string>(Words(fresh).Select(w => w.Split(':')[0])); foreach (var group in needed)
            {
                var gone = new List<string>(); bool inside = false; foreach (var raw in was.Split('\n').Skip(1)) { string l = Bare(raw); if (l.Length > 2 && l.StartsWith("  ") && l[2] != ' ') inside = l.Trim() == group + ":"; else if (inside && l.StartsWith("    ") && !have.Contains((group + " " + l.Trim()).Split(':')[0])) gone.Add(raw); }
                if (gone.Count == 0) continue; string head = "\n  " + group + ":", add = "\n" + string.Join("\n", gone); int at = fresh.IndexOf(head); if (at < 0) { fresh = fresh.TrimEnd('\n') + head + add + "\n"; continue; }
                int end = fresh.IndexOf('\n', at + 1); fresh = fresh.Substring(0, end) + add + fresh.Substring(end);
            }
            return fresh;
        }
        // The newer list gave up framebuffer conversion for a way that only the newer PCSX2 can draw; here it strews Prisoner of Azkaban with dark specks. Those games keep all drawing fixes of the core's own list.
        static string Drawn(string was, string fresh)
        {
            const string old = "cpuFramebufferConversion"; if (!was.Contains(old) || fresh.Contains(old)) return fresh; string own = Part(was); string now = Part(fresh); return now == "" ? fresh.TrimEnd('\n') + own + "\n" : fresh.Replace(now, own);
        }
        static string Part(string t) { return Regex.Match(t, @"\n  gsHWFixes:[^\n]*(\n    [^\n]*)*").Value; }
        // What neither list knows: found by trying every game. While depths are turned into pictures and back, The Getaway stays black in this core, Driver: Parallel Lines writes its dialogs as solid bars and
        // Undercover's main menu is red and green. The blur around Nightfire's rifle scope comes out in big squares above the console's own resolution unless the small pictures it is made of are drawn as the
        // console did; the clouds of Ace Combat 5 and Zero turn into tiles of white blocks for the same reason. The photo behind Driv3r's menus is noise when its colours are looked up on the processor.
        const string flat = "disableDepthSupport: 1", small = "cpuSpriteRenderBW: 2\n    cpuSpriteRenderLevel: 2", colours = "gpuPaletteConversion: 1";
        static readonly Dictionary<string, string> found = new[] {
            new[] { flat, "SCUS-97133 SCES-51159", "SLED-53954 SLES-53556 SLES-54027 SLKA-25341 SLPM-66567 SLUS-21271 SLUS-21399 SLUS-29185", "SLES-55349 SLES-55350 SLES-55351 SLES-55352 SLES-55353 SLKA-25446 SLPM-55127 SLPM-55244 SLUS-21801" },
            new[] { small, "SLUS-20579 SLES-51258 SLES-51260 SLKA-25004 SLPM-65538 SLPM-66615 SLPS-25203", "SLUS-20851 SCES-52424 SCED-53081 SCED-53115 SCAJ-20104 SCAJ-20136 SCKA-20042 SCKA-20082 SLPS-25418 SLPS-73218", "SLUS-21346 SCES-54041 SCAJ-20173 SCKA-20070 SCKA-20133 SLPS-25629 SLPS-73250" },
            new[] { colours, "SLUS-20587 SLES-50876 SLES-52153 SLKA-25196 SLPM-61092 SLPM-65741" } }.SelectMany(x => x.Skip(1).SelectMany(y => y.Split(' ')).Select(y => new { y, fix = x[0] })).ToDictionary(x => x.y, x => x.fix);
        static string Found(string id, string t)
        {
            string add; return !found.TryGetValue(id, out add) || t.Contains("\n    " + add.Split(':')[0] + ":") ? t : Put(t, add);
        }
        // PCSX2 plays the films of some games with its other way of drawing, which this core cannot switch to: such a film sends its picture in small blocks, and with every block the whole texture went to the
        // graphics card again. Ace Combat 5 took 70 ms for a picture. For these games only the part that is used is sent. The core's own list has their mark taken out, the newer one still has it.
        const string Films = "- SoftwareRendererFMVHack", Sent = "texturePreloading:";
        static string Put(string t, string add) { int at = t.IndexOf("\n  gsHWFixes:"); if (at < 0) return t.TrimEnd('\n') + "\n  gsHWFixes:\n    " + add + " # Lounge\n"; at = t.IndexOf('\n', at + 1); return t.Substring(0, at) + "\n    " + add + " # Lounge" + t.Substring(at); }
        static string Merge(string old, string fresh, List<string> changed)
        {
            if (!old.EndsWith("\n")) old += "\n"; if (!fresh.EndsWith("\n")) fresh += "\n"; var a = Games(old); var b = Games(fresh); if (b.Count < 5000) throw new InvalidDataException("the newer list has only " + b.Count + " games");
            var known = new HashSet<string>(a.Values.SelectMany(Words)); var take = new Dictionary<string, string>();
            foreach (var x in b) { string was; var w = Words(x.Value); if (Tied(x.Value) || !w.IsSubsetOf(known)) continue; if (a.TryGetValue(x.Key, out was) && (Tied(was) || w.SetEquals(Words(was)))) continue; string v = was == null ? x.Value : Drawn(was, Kept(was, x.Value)); if (was != null && Words(v).SetEquals(Words(was))) continue; take[x.Key] = v; if (was != null || w.Count > 0) changed.Add(x.Key); }
            foreach (var id in found.Keys) { string t; if (take.TryGetValue(id, out t) || a.TryGetValue(id, out t)) { take[id] = Found(id, t); if (!changed.Contains(id)) changed.Add(id); } }
            foreach (var x in b.Where(y => y.Value.Contains(Films))) { string t; if (!take.TryGetValue(x.Key, out t) && !a.TryGetValue(x.Key, out t) || t.Contains(Sent)) continue; take[x.Key] = Put(t, Sent + " 1"); if (!changed.Contains(x.Key)) changed.Add(x.Key); }
            string made = game.Replace(old, m => { string v; return take.TryGetValue(m.Groups[1].Value, out v) ? v : m.Value; }); return made + string.Concat(take.Where(x => !a.ContainsKey(x.Key)).Select(x => x.Value));
        }

        // The core reads its list before it asks for the option that says which one, so the option alone does nothing. This sets what the option would have set, where the
        // code that reads the option puts its answer. Where that is not found, nothing happens and the core uses its own list.
        public static void Choose(IntPtr dll, Game g, bool wanted)
        {
            try
            {
                if (wanted && (!File.Exists(Made) || Mine() && (!Store.Settings.AutoGames || g.State.NoAuto))) wanted = false;
                long at = Flag(dll); if (at == 0) { if (wanted) Store.Log("Newer fixes: this core does not take them"); return; } Marshal.WriteByte((IntPtr)at, wanted ? (byte)1 : (byte)0); Store.Log("Newer fixes " + (wanted ? "on" : "off"));
            }
            catch (Exception e) { Store.Log("Newer fixes: " + e.Message); }
        }
        // The core turns the programs of the PlayStation 2's vector units into its own and keeps notes on each. When the 32 MB for those notes are full, it forgets everything and starts over. Jak 3 fills them
        // eighteen times a second, long before the 61 MB for the programs themselves, and falls to a quarter of its speed. Four times the room for notes ends that. Memory is only taken as far as it is used.
        public static void Room(IntPtr dll)
        {
            try
            {
                int pe = Marshal.ReadInt32(dll, 0x3c), n = (ushort)Marshal.ReadInt16(dll, pe + 6), sections = pe + 24 + (ushort)Marshal.ReadInt16(dll, pe + 20); long at = 0;
                for (int i = 0; i < n; i++)
                {
                    int h = sections + i * 40, size = Marshal.ReadInt32(dll, h + 8), rva = Marshal.ReadInt32(dll, h + 12); if ((Marshal.ReadInt32(dll, h + 36) & 0x20000000) == 0) continue; var b = new byte[size]; Marshal.Copy(IntPtr.Add(dll, rva), b, 0, size);
                    var first = new byte[] { 0xB9, 0, 0, 0, 1, 0x48, 0x89, 0x86 };      // mov ecx, 16 MB; mov [rsi + ...], rax; mov eax, 32 MB; cmovne ecx, eax
                    for (int p = Find(b, first, 0, size - 32); p >= 0; p = Find(b, first, p + 1, size - 32))
                        if (b[p + 12] == 0xB8 && BitConverter.ToInt32(b, p + 13) == 0x2000000 && b[p + 17] == 0x0F && b[p + 18] == 0x45 && b[p + 19] == 0xC8) { if (at != 0) { Store.Log("Room for vector programs: more than one place"); return; } at = (long)dll + rva + p + 13; }
                }
                uint was; if (at == 0) { Store.Log("Room for vector programs: this core has its own"); return; }
                if (!VirtualProtect((IntPtr)at, (IntPtr)4, 0x40, out was)) return; Marshal.WriteInt32((IntPtr)at, 0x8000000); VirtualProtect((IntPtr)at, (IntPtr)4, was, out was); FlushInstructionCache((IntPtr)(-1), (IntPtr)at, (IntPtr)4); Store.Log("Room for vector programs: 128 MB");
            }
            catch (Exception e) { Store.Log("Room for vector programs: " + e.Message); }
        }
        [DllImport("kernel32")] static extern bool VirtualProtect(IntPtr at, IntPtr size, uint how, out uint was);
        [DllImport("kernel32")] static extern bool FlushInstructionCache(IntPtr process, IntPtr at, IntPtr size);
        static long Flag(IntPtr dll)
        {
            int pe = Marshal.ReadInt32(dll, 0x3c), n = (ushort)Marshal.ReadInt16(dll, pe + 6), sections = pe + 24 + (ushort)Marshal.ReadInt16(dll, pe + 20); byte[] code = null; int codeAt = 0; long name = 0; var word = Encoding.ASCII.GetBytes(Option + "\0"); var writable = new List<Tuple<long, long>>();
            for (int i = 0; i < n; i++)
            {
                int h = sections + i * 40, size = Marshal.ReadInt32(dll, h + 8), rva = Marshal.ReadInt32(dll, h + 12); uint what = (uint)Marshal.ReadInt32(dll, h + 36); if ((what & 0x80000000) != 0) { writable.Add(Tuple.Create((long)rva, (long)rva + size)); continue; }      // 80000000: may be written, 20000000: may be run
                var b = new byte[size]; if ((what & 0x40000000) == 0) continue; Marshal.Copy(IntPtr.Add(dll, rva), b, 0, size); if ((what & 0x20000000) != 0) { code = b; codeAt = rva; } else if (name == 0) { int p = Find(b, word, 0, size); if (p >= 0) name = (long)rva + p; }
            }
            if (code == null || name == 0) return 0; long found = 0;
            for (int i = 0; i + 7 < code.Length; i++)
            {
                if (code[i] != 0x48 || code[i + 1] != 0x8D || (code[i + 2] & 0xC7) != 5 || codeAt + i + 7L + BitConverter.ToInt32(code, i + 3) != name) continue;      // lea register, [name]
                for (int j = i + 7; j < i + 128 && j + 7 < code.Length; j++)
                {
                    if (code[j] == 0x48 && code[j + 1] == 0x8D && (code[j + 2] & 0xC7) == 5) break;      // the next option
                    if (code[j] != 0x0F || code[j + 1] != 0x94 || code[j + 2] != 0x05) continue; long to = codeAt + j + 7L + BitConverter.ToInt32(code, j + 3); if (!writable.Any(w => to >= w.Item1 && to < w.Item2)) break; if (found != 0 && found != to) return 0; found = to; break;      // sete [flag]
                }
            }
            return found == 0 || Marshal.ReadByte((IntPtr)((long)dll + found)) > 1 ? 0 : (long)dll + found;
        }
        static int Find(byte[] b, byte[] what, int from, int to) { for (int i = Array.IndexOf(b, what[0], from, to - from); i >= 0 && i + what.Length <= to; i = Array.IndexOf(b, what[0], i + 1, to - i - 1)) { int j = 1; while (j < what.Length && b[i + j] == what[j]) j++; if (j == what.Length) return i; } return -1; }
    }
}
