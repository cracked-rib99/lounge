using System;
using System.Runtime.InteropServices;

namespace Lounge
{
    // The dark lines of a tube television over the console games Lounge plays itself. They only look even when each is as many whole pixels high as the next, so every size of screen has its own
    // distance, and other sizes have none: 240 lines on 1440p and 4K as on the television, 270 on 1080p, where 240 would be four and a half pixels each.
    static class Scanlines
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Monitor { public int Size, L, T, R, B, WL, WT, WR, WB, Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; }
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, int f);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfoW(IntPtr m, ref Monitor i);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsW(string name, int mode, byte[] dev);

        public static IntPtr Window;                  // Lounge's own
        public static int[] As;                       // tests only: the screen to pretend
        static int step, asked; static bool known; static readonly object gate = new object();
        // The pixels from one line to the next on the screen Lounge is on; 0 when the screen is none of the three. The real pixels count, whatever Windows enlarges.
        static int Step
        {
            get
            {
                lock (gate)
                {
                    if (known && unchecked(Environment.TickCount - asked) < 2000) return step; asked = Environment.TickCount; known = true; int w = 0, h = 0;
                    if (As != null) { w = As[0]; h = As[1]; }
                    else { var m = new Monitor { Size = Marshal.SizeOf(typeof(Monitor)) }; var b = new byte[220]; b[68] = 220; if (GetMonitorInfoW(MonitorFromWindow(Window, 2), ref m) && EnumDisplaySettingsW(m.Name, -1, b)) { w = BitConverter.ToInt32(b, 172); h = BitConverter.ToInt32(b, 176); } }
                    return step = w == 1920 && h == 1080 ? 4 : w == 2560 && h == 1440 ? 6 : w == 3840 && h == 2160 ? 9 : 0;
                }
            }
        }
        public static bool Fits { get { return Step > 0; } }
        public static string Say { get { return Store.Settings.Scanlines ? "On" : "Off"; } }
        public static void Turn() { Store.Settings.Scanlines = !Store.Settings.Scanlines; Store.SaveSettings(); }
        // The distance for a picture of so many rows of the game, shown so high; 0 for none. An old console has one line for each of its rows, or the two would not go together.
        public static float For(int rows, int high)
        {
            if (!Store.Settings.Scanlines) return 0; int s = Step; if (s == 0) return 0; float own = high / (float)Math.Max(1, rows); return rows <= 288 && own >= 3 ? own : s;
        }
    }
}
