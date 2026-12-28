using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Lounge
{
    // Freezes the running game: its processes get no processor time until they are woken. Windows ties the freeze to a handle
    // Lounge holds, so if Lounge crashes or is closed by force the game wakes by itself. Needs Windows 11; on older ones nothing is paused.
    static class Pause
    {
        [DllImport("ntdll.dll")] static extern int NtCreateProcessStateChange(out IntPtr change, uint access, IntPtr attributes, IntPtr process, ulong reserved);
        [DllImport("ntdll.dll")] static extern int NtChangeProcessState(IntPtr change, IntPtr process, int kind, IntPtr info, IntPtr length, ulong reserved);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [StructLayout(LayoutKind.Sequential)] struct Buzz { public ushort Left, Right; }
        [DllImport("xinput1_4.dll")] static extern int XInputSetState(int i, ref Buzz b);
        public static void Shake(int pad, int strong, int weak) { var b = new Buzz { Left = (ushort)strong, Right = (ushort)weak }; XInputSetState(pad, ref b); }

        class Held { public IntPtr Process, Change; }
        static readonly List<Held> held = new List<Held>(); static readonly object gate = new object(); static volatile bool want, on; static volatile string why;
        static readonly System.Diagnostics.Stopwatch rest = new System.Diagnostics.Stopwatch();
        public static Func<bool> Inside = () => false;           // the game runs in Lounge itself, and stops by itself
        public static bool Pretend;                              // tests without a real game
        public static bool On { get { return on; } }
        public static string Why { get { return why; } }         // why the last try did nothing, or null
        public static long Seconds { get { return rest.ElapsedMilliseconds / 1000; } }     // spent paused since the game started
        public static void NewGame() { Wake(); why = null; rest.Reset(); }

        // Finding the processes takes a moment, so this is done off the UI thread.
        public static void Freeze(Game g)
        {
            want = true; why = null; if (Inside()) { on = true; rest.Start(); return; } if (Pretend) { on = true; return; }
            Task.Run(() =>
            {
                lock (gate)
                {
                    if (!want || held.Count > 0) return; string guard = AntiCheat.Of(g); if (guard != null) { why = "Not with " + guard; return; } var all = Runner.Find(g); int mine = System.Diagnostics.Process.GetCurrentProcess().Id;
                    try
                    {
                        if (Guarded(g, all.Select(p => Native.PathOf(p.Id)))) { why = "Not with anti-cheat"; return; }
                        foreach (var p in all.Where(p => p.Id != mine))
                        {
                            var h = new Held { Process = OpenProcess(0x0800 | 0x0200, false, p.Id) }; if (h.Process == IntPtr.Zero) continue;     // suspend and set information
                            int r = NtCreateProcessStateChange(out h.Change, 0x1F0001, IntPtr.Zero, h.Process, 0); if (r == 0) r = NtChangeProcessState(h.Change, h.Process, 0, IntPtr.Zero, IntPtr.Zero, 0);
                            if (r != 0) { Store.Log("Pause " + p.ProcessName + ": 0x" + r.ToString("X8")); Drop(h); } else held.Add(h);
                        }
                    }
                    catch (Exception e) { Store.Log("Pause: " + e.Message); }
                    finally { foreach (var p in all) p.Dispose(); }
                    if (held.Count == 0) { why = "Could not pause"; return; }
                    on = true; rest.Start(); for (int i = 0; i < 4; i++) { var b = new Buzz(); XInputSetState(i, ref b); }       // or a rumble would go on for as long as the game sleeps
                }
            });
        }
        public static void Wake() { want = false; lock (gate) { foreach (var h in held) { NtChangeProcessState(h.Change, h.Process, 1, IntPtr.Zero, IntPtr.Zero, 0); Drop(h); } held.Clear(); on = false; rest.Stop(); } }
        static void Drop(Held h) { if (h.Change != IntPtr.Zero) CloseHandle(h.Change); CloseHandle(h.Process); }

        // Anti-cheat may take a frozen game for tampering. The list is asked first; this finds what it does not know. Anti-cheat sits beside the game or in a folder above.
        public static bool Guarded(Game g, IEnumerable<string> running)
        {
            var look = new HashSet<string>(StringComparer.OrdinalIgnoreCase); foreach (var d in g.Dirs) if (!d.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) look.Add(d.TrimEnd('\\'));
            foreach (var path in running) { var d = Path.GetDirectoryName(path == "" ? null : path); for (int i = 0; d != null && i < 5; i++) { if (i > 0 && !g.Dirs.Any(x => Runner.Under(d + "\\", x))) break; look.Add(d); d = Path.GetDirectoryName(d); } }
            foreach (var d in look) try { if (Directory.Exists(d) && Directory.EnumerateFileSystemEntries(d).Select(Path.GetFileName).Any(n => new[] { "anticheat", "anti-cheat", "battleye", "beservice", "start_protected_game", "punkbuster" }.Any(k => n.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0))) return true; } catch (Exception) { }
            return false;
        }
    }
}
