using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Threading;

namespace Lounge
{
    // Steam answers the Home button by coming to the front, over any game. After a press it is minimised again and the focus given back. Nothing of Steam is changed or closed.
    static class Steam
    {
        static DateTime until; static int tries; static Action back; static IntPtr last; static DispatcherTimer timer;
        static bool Is(IntPtr h) { string n = h == IntPtr.Zero ? "" : Path.GetFileName(Native.PathOf(Native.PidOf(h))).ToLowerInvariant(); return n == "steam.exe" || n == "steamwebhelper.exe"; }
        public static bool Took(IntPtr h) { return DateTime.UtcNow < until && Is(h); }
        // The window that was in front before Steam.
        public static IntPtr Before(IntPtr now) { return Took(now) ? last : now; }
        public static void Guard(Action giveBack)
        {
            var p = Process.GetProcessesByName("steam"); bool runs = p.Length > 0; foreach (var x in p) x.Dispose();
            back = giveBack; tries = 0; until = DateTime.UtcNow.AddSeconds(runs ? 5 : 40); var now = Native.GetForegroundWindow(); last = Is(now) ? IntPtr.Zero : now;       // when it is not running, a press may start it, which takes a while
            if (timer == null) { timer = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(60) }; timer.Tick += (s, e) => Look(); } timer.Start();
        }
        static void Look()
        {
            if (DateTime.UtcNow >= until || tries >= 12) { until = DateTime.MinValue; timer.Stop(); return; }
            var now = Native.GetForegroundWindow(); if (!Is(now)) return; tries++; Native.PutAway(now); back();
        }
    }
}
