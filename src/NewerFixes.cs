using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Lounge
{
    // The PlayStation 2 core that is built for Lounge: the usual one with faults of single games put right in it. When it is there, it is used, with a folder of its own for its memory cards, BIOS
    // files and states, so that nothing of the usual one is touched.
    static class Ps2Core
    {
        static readonly string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cores", "parallel_ps2_libretro.dll");
        public static readonly bool Own = File.Exists(file); public static string Dll { get { return file; } } public const string States = "PlayStation 2, new core";
        public static string Home { get { return Own ? @"parallel-ps2\pcsx2" : "pcsx2"; } }              // below cores\system
        public static string System { get { return Own ? Path.Combine(Player.SystemDir, "parallel-ps2") : Player.SystemDir; } }        // what the core is told; it looks for pcsx2 in there
        // BIOS files are taken over whenever one is missing, memory cards and states once: it reads the states of the usual core too. What that one has is only read.
        public static void Take(Action<string, string> copy)
        {
            if (!Own) return; string from = Path.Combine(Player.SystemDir, "pcsx2"), to = Path.Combine(Player.SystemDir, Home); foreach (string d in new[] { "bios", "memcards" })
            {
                string a = Path.Combine(from, d), b = Path.Combine(to, d); if (!Directory.Exists(a) || d == "memcards" && Directory.Exists(b) && Directory.GetFiles(b).Length > 0) continue;
                foreach (string f in Directory.GetFiles(a)) { string t = Path.Combine(b, Path.GetFileName(f)); if (!File.Exists(t)) { copy(f, t); Store.Log("PlayStation 2: " + Path.GetFileName(f) + " copied for the new core"); } }
            }
            string was = Path.Combine(Path.GetFullPath(Store.DataDir), "cores", "PlayStation 2"), now = Player.Folder("PlayStation 2"); if (Directory.Exists(now) && Directory.GetFiles(now).Length > 0 || !Directory.Exists(was)) return;
            var l = Directory.GetFiles(was); foreach (string f in l) copy(f, Path.Combine(now, Path.GetFileName(f))); if (l.Length > 0) Store.Log("PlayStation 2: " + l.Length + " states copied for the new core");
        }
    }

    // The PlayStation 2 core has PCSX2's list of fixes for single games built in, as old as the core. This takes over what a newer list says, as far as the core understands
    // it: an entry with a word the core does not know stays as it was. The core reads the result from cores\system\pcsx2\resources\GameIndex.yaml.
    static class NewerFixes
    {
        public const string Option = "pcsx2_use_external_gameindex"; const string Mark = "# Made by Lounge ", Less = " without "; const int Way = 15;
        static readonly object gate = new object(); static HashSet<string> newer; static DateTime read;
        public static string Raw { get { return Path.Combine(Store.DataDir, "GameIndex.yaml"); } }
        static string Made { get { return Path.Combine(Player.SystemDir, Ps2Core.Home, "resources", "GameIndex.yaml"); } }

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
        // A game that goes without one of Lounge's fixes gets a list made for it; that list stays until a game needs it otherwise.
        public static void Build(string dll, Game g = null)
        {
            lock (gate) try
            {
                if (!File.Exists(dll) || !File.Exists(Raw)) return; var a = new FileInfo(dll); var b = new FileInfo(Raw); string without = g == null ? "" : Profiles.Without(g), stamp = Mark + Way + " " + a.Length + " " + a.LastWriteTimeUtc.Ticks + " " + b.Length + " " + b.LastWriteTimeUtc.Ticks;
                if (File.Exists(Made)) using (var r = new StreamReader(Made)) { string first = r.ReadLine() ?? ""; if (!first.StartsWith(Mark)) return; int at = first.IndexOf(Less); string less = at < 0 ? "" : first.Substring(at + Less.Length); if ((at < 0 ? first : first.Substring(0, at)) == stamp && (g == null || g.Serial == null || (less.StartsWith(g.Serial.ToUpperInvariant() + ":") ? less : "") == without)) return; }
                string old = Own(File.ReadAllBytes(dll)); if (old == null) { Store.Log("Newer fixes: the core's own list was not found"); File.Delete(Made); return; }
                var changed = new List<string>(); string text = Merge(old, File.ReadAllText(Raw).Replace("\r", ""), changed, without); Directory.CreateDirectory(Path.GetDirectoryName(Made));
                File.WriteAllText(Made + ".new", stamp + (without == "" ? "" : Less + without) + "\n# " + string.Join(" ", changed.Select(x => x.ToUpperInvariant())) + "\n" + text, new UTF8Encoding(false)); File.Delete(Made); File.Move(Made + ".new", Made); Store.Log("Newer fixes for " + changed.Count + " PlayStation 2 games");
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
        // What neither list knows, or knows wrongly for this core, is in profiles.txt, unless the player has switched it off for the game.
        static string Found(string id, string t, string without)
        {
            foreach (var f in Profiles.Lines(id)) { if (without.StartsWith(id + ":") && without.Substring(id.Length + 1).Split(',').Contains(f.Name)) continue; foreach (var add in f.Listed.Reverse()) t = Put(Regex.Replace(t, "\n    " + add.Split(':')[0] + ":[^\n]*", ""), add); }
            return t;
        }
        // What the list in use says about a game, for its profile: the setting in words, and the reason where one is given.
        static string about; static List<KeyValuePair<string, string>> said = new List<KeyValuePair<string, string>>();
        public static List<KeyValuePair<string, string>> Lines(Game g)
        {
            var none = new List<KeyValuePair<string, string>>(); if (g.Platform != "PlayStation 2" || g.Serial == null) return none;
            lock (gate) try
            {
                if (!File.Exists(Made)) return none; string id = g.Serial.ToUpperInvariant(), now = id + File.GetLastWriteTimeUtc(Made).Ticks; if (now == about) return said;
                string group = null; var l = none; bool inside = false; foreach (var raw in File.ReadLines(Made))
                {
                    if (raw.Length == 0) continue; if (raw[0] != ' ') { if (inside) break; inside = raw.StartsWith(id + ":", StringComparison.OrdinalIgnoreCase); continue; } if (!inside) continue;
                    string t = Bare(raw); if (t.Length < 3) continue; if (t[2] != ' ') { group = t.Trim().TrimEnd(':'); continue; } if (Array.IndexOf(groups, group) < 0 || !t.StartsWith("    ")) continue;
                    int at = raw.IndexOf(" #"); string why = at < 0 ? "" : raw.Substring(at + 2).Trim(); if (why == "Lounge" || Profiles.Lines(id).Any(f => f.Listed.Contains(t.Trim()))) continue; t = t.Trim().TrimStart('-', ' ').Replace(":", ""); t = Regex.Replace(t, "(?<=[a-z])(?=[A-Z])", " "); l.Add(new KeyValuePair<string, string>(char.ToUpperInvariant(t[0]) + t.Substring(1), why));
                }
                about = now; return said = l;
            }
            catch (IOException) { return none; }
        }
        static string Put(string t, string add) { int at = t.IndexOf("\n  gsHWFixes:"); if (at < 0) return t.TrimEnd('\n') + "\n  gsHWFixes:\n    " + add + " # Lounge\n"; at = t.IndexOf('\n', at + 1); return t.Substring(0, at) + "\n    " + add + " # Lounge" + t.Substring(at); }
        static string Merge(string old, string fresh, List<string> changed, string without)
        {
            if (!old.EndsWith("\n")) old += "\n"; if (!fresh.EndsWith("\n")) fresh += "\n"; var a = Games(old); var b = Games(fresh); if (b.Count < 5000) throw new InvalidDataException("the newer list has only " + b.Count + " games");
            var known = new HashSet<string>(a.Values.SelectMany(Words)); var take = new Dictionary<string, string>();
            foreach (var x in b) { string was; var w = Words(x.Value); if (Tied(x.Value) || !w.IsSubsetOf(known)) continue; if (a.TryGetValue(x.Key, out was) && (Tied(was) || w.SetEquals(Words(was)))) continue; string v = was == null ? x.Value : Drawn(was, Kept(was, x.Value)); if (was != null && Words(v).SetEquals(Words(was))) continue; take[x.Key] = v; if (was != null || w.Count > 0) changed.Add(x.Key); }
            foreach (var id in Profiles.Listed) { string t; if (take.TryGetValue(id, out t) || a.TryGetValue(id, out t)) { take[id] = Found(id, t, without); if (!changed.Contains(id)) changed.Add(id); } }
            string made = game.Replace(old, m => { string v; return take.TryGetValue(m.Groups[1].Value, out v) ? v : m.Value; }); return made + string.Concat(take.Where(x => !a.ContainsKey(x.Key)).Select(x => x.Value));
        }

        // The core reads its list before it asks for the option that says which one, so the option alone does nothing. This sets what the option would have set, where the
        // code that reads the option puts its answer. Where that is not found, nothing happens and the core uses its own list.
        public static void Choose(IntPtr dll, Game g, bool wanted)
        {
            try
            {
                if (wanted && (!File.Exists(Made) || Mine() && (!Store.Settings.AutoGames || g.State.NoAuto))) wanted = false; if (Ps2Core.Own) { Inside.co_set(Inside.Text(Option), Inside.Text(wanted ? "enabled" : "disabled")); Store.Log("Newer fixes " + (wanted ? "on" : "off")); return; }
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
        // The exact renderer keeps a table of everything its programs read, with room for 524288 entries, and sets aside what the busiest moment of each of twelve frames needed. Two games need more
        // (Harry Potter and the Prisoner of Azkaban, Star Wars Battlefront II at 4x), and the core falls over. Direct3D 12 allows a million. The number stands where the table is made and where it is given out: both change or neither.
        public static void Table(IntPtr dll)
        {
            try
            {
                int pe = Marshal.ReadInt32(dll, 0x3c), n = (ushort)Marshal.ReadInt16(dll, pe + 6), sections = pe + 24 + (ushort)Marshal.ReadInt16(dll, pe + 20); var made = new byte[] { 0xC7, 0x44, 0x24, 0x44, 0, 0, 8, 0, 0x4C, 0x8D, 5 }; var given = new byte[] { 0x3D, 0, 0, 8, 0, 0x77, 0x4B, 0x89, 0x0E, 1, 0x97 };
                var at = new List<IntPtr>(); int one = 0, two = 0;
                for (int i = 0; i < n; i++)
                {
                    int h = sections + i * 40, size = Marshal.ReadInt32(dll, h + 8), rva = Marshal.ReadInt32(dll, h + 12); if ((Marshal.ReadInt32(dll, h + 36) & 0x20000000) == 0) continue; var b = new byte[size]; Marshal.Copy(IntPtr.Add(dll, rva), b, 0, size);
                    for (int p = Find(b, made, 0, size); p >= 0; p = Find(b, made, p + 1, size)) { one++; at.Add(IntPtr.Add(dll, rva + p + 4)); }
                    for (int p = Find(b, given, 0, size); p >= 0; p = Find(b, given, p + 1, size)) { two++; at.Add(IntPtr.Add(dll, rva + p + 1)); }
                }
                if (one != 1 || two != 1) { Store.Log("Table of the exact renderer: left as it is (" + one + ", " + two + ")"); return; }
                var was = new uint[2]; if (!VirtualProtect(at[0], (IntPtr)4, 0x40, out was[0])) return; if (!VirtualProtect(at[1], (IntPtr)4, 0x40, out was[1])) { VirtualProtect(at[0], (IntPtr)4, was[0], out was[1]); return; }
                for (int i = 1; i >= 0; i--) { uint x; Marshal.WriteInt32(at[i], 1000000); VirtualProtect(at[i], (IntPtr)4, was[i], out x); FlushInstructionCache((IntPtr)(-1), at[i], (IntPtr)4); } Store.Log("Table of the exact renderer: 1000000");
            }
            catch (Exception e) { Store.Log("Table of the exact renderer: " + e.Message); }
        }
        // Core.Parts: read by the start of one function, right after it has made room for itself. Nothing when that looks different or is there twice, as it may be in another build of the core.
        public static IntPtr Parts(IntPtr dll)
        {
            try
            {
                int pe = Marshal.ReadInt32(dll, 0x3c), n = (ushort)Marshal.ReadInt16(dll, pe + 6), sections = pe + 24 + (ushort)Marshal.ReadInt16(dll, pe + 20); long at = 0; var writable = new List<Tuple<long, long>>();
                for (int i = 0; i < n; i++)
                {
                    int h = sections + i * 40, size = Marshal.ReadInt32(dll, h + 8), rva = Marshal.ReadInt32(dll, h + 12); uint what = (uint)Marshal.ReadInt32(dll, h + 36); if ((what & 0x80000000) != 0) writable.Add(Tuple.Create((long)rva, (long)rva + size)); if ((what & 0x20000000) == 0) continue;
                    var b = new byte[size]; Marshal.Copy(IntPtr.Add(dll, rva), b, 0, size); byte[] first = { 0x41, 0x55, 0x41, 0x56, 0x41, 0x57, 0x48, 0x83, 0xEC, 0x30, 0x8B, 0x15 }, then = { 0x4C, 0x8D, 0x05 }, last = { 0x4C, 0x8B, 0xE9, 0x48, 0x81, 0xC1, 0, 1, 0, 0 };      // push r13, r14, r15; sub rsp, 48; mov edx, [it]; lea r8, ...; mov r13, rcx; add rcx, 256
                    for (int p = Find(b, first, 0, size - 40); p >= 0; p = Find(b, first, p + 1, size - 40)) if (then.SequenceEqual(b.Skip(p + 16).Take(3)) && last.SequenceEqual(b.Skip(p + 23).Take(10))) { if (at != 0) { Store.Log("Films in blocks: more than one place"); return IntPtr.Zero; } at = rva + p + 16L + BitConverter.ToInt32(b, p + 12); }
                }
                if (at == 0 || (at & 3) != 0 || !writable.Any(w => at >= w.Item1 && at + 4 <= w.Item2)) { Store.Log("Films in blocks: this core has its own way"); return IntPtr.Zero; } return (IntPtr)((long)dll + at);
            }
            catch (Exception e) { Store.Log("Films in blocks: " + e.Message); return IntPtr.Zero; }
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
