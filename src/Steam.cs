using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Threading;

namespace Lounge
{
    // Steam answers the Home button by coming to the front, over any game. After a press it is minimised again and the focus given back. Nothing of Steam is changed or closed.
    // Windows shows that as a window growing and shrinking. So Steam's windows go without this animation while a game runs, and Lounge stays on top of them when the game is in Lounge itself.
    static class Steam
    {
        static DateTime until; static int tries; static Action back; static Action<IntPtr> end; static IntPtr last; static DispatcherTimer timer;
        static bool Is(IntPtr h) { string n = h == IntPtr.Zero ? "" : Path.GetFileName(Native.PathOf(Native.PidOf(h))).ToLowerInvariant(); return n == "steam.exe" || n == "steamwebhelper.exe"; }
        public static bool Took(IntPtr h) { return DateTime.UtcNow < until && Is(h); }
        // The window that was in front before Steam.
        public static IntPtr Before(IntPtr now) { return Took(now) ? last : now; }
        static System.Collections.Generic.List<int> Pids() { var l = new System.Collections.Generic.List<int>(); foreach (string n in new[] { "steam", "steamwebhelper" }) foreach (var x in Process.GetProcessesByName(n)) using (x) l.Add(x.Id); return l; }
        // While a game runs: Steam's windows come and go without the animation. Afterwards it is as before.
        public static void Quiet(bool on) { if (on == quiet && !on) return; quiet = on; System.Threading.Tasks.Task.Run(() => { try { var l = Pids(); int n = l.Count == 0 ? 0 : Native.Still(l, on); if (on && n > 0 && !told) { told = true; Store.Log("Steam: " + n + " windows without animation"); } } catch (Exception e) { Store.Log("Steam: " + e.Message); } }); } static bool quiet, told;
        // giveBack: the focus was taken. over: Steam cannot come to the front any more, or something else is there; with that window, or none.
        public static void Guard(Action giveBack, Action<IntPtr> over = null)
        {
            var p = Process.GetProcessesByName("steam"); bool runs = p.Length > 0; foreach (var x in p) x.Dispose(); if (quiet) Quiet(true);
            back = giveBack; end = over; tries = 0; until = DateTime.UtcNow.AddSeconds(runs ? 5 : 40); var now = Native.GetForegroundWindow(); last = Is(now) ? IntPtr.Zero : now;       // when it is not running, a press may start it, which takes a while
            if (timer == null) { timer = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(60) }; timer.Tick += (s, e) => Look(); } timer.Start();
        }
        static void Look()
        {
            var now = Native.GetForegroundWindow(); bool other = end != null && now != IntPtr.Zero && !Is(now) && Native.PidOf(now) != Process.GetCurrentProcess().Id;
            if (DateTime.UtcNow >= until || tries >= 12 || other) { until = DateTime.MinValue; timer.Stop(); var e = end; end = null; if (e != null) e(other ? now : IntPtr.Zero); return; }
            if (!Is(now)) return; tries++; if (quiet) Native.Still(now);      // it may have been started just now Native.PutAway(now); back();
        }
    }
}
