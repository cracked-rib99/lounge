using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Lounge
{
    public enum Act { None, Up, Down, Left, Right, Accept, Back, Options, Fav, Menu, PrevTab, NextTab, PrevFilter, NextFilter, Summon, Spin, Discord, Home, Search, Shot, News }

    static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct Pad { public uint Packet; public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; public uint Reserved; }
        [StructLayout(LayoutKind.Sequential)] public struct Battery { public byte Type, Level; }
        [DllImport("xinput1_4.dll", EntryPoint = "#100")] public static extern int XInputGetState(int i, out Pad s);     // the unnamed twin of XInputGetState, which also tells of the Home button (0x400)
        [DllImport("xinput1_4.dll")] public static extern int XInputGetBatteryInformation(int i, byte dev, out Battery b);
        [DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint f);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder sb, ref int size);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool attach);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [StructLayout(LayoutKind.Sequential)] struct Input { public int Type, Pad; public int Dx, Dy, Data, Flags, Time; public IntPtr Extra; }   // type 0: mouse
        [DllImport("user32.dll")] static extern uint SendInput(uint n, Input[] inputs, int size);
        delegate bool EachWindow(IntPtr h, IntPtr arg);
        [DllImport("user32.dll")] static extern bool EnumWindows(EachWindow each, IntPtr arg);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        // Process.MainWindowHandle misses windows that another one owns, so look through them all.
        public static List<IntPtr> WindowsOf(IEnumerable<int> pids)
        {
            var want = new HashSet<int>(pids); var found = new List<IntPtr>();
            EnumWindows((h, a) => { uint pid; GetWindowThreadProcessId(h, out pid); if (want.Contains((int)pid) && IsWindowVisible(h)) found.Add(h); return true; }, IntPtr.Zero);
            return found;
        }
        // ---- for the Discord panel
        [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; public static Rect Of(IntPtr h) { Rect r; GetWindowRect(h, out r); return r; } }
        [StructLayout(LayoutKind.Sequential)] public struct Placement
        {
            public int Length, Flags, Show, MinX, MinY, MaxX, MaxY; public Rect Normal;
            public static Placement Of(IntPtr h) { var p = new Placement { Length = Marshal.SizeOf(typeof(Placement)) }; GetWindowPlacement(h, ref p); return p; }
            public void Restore(IntPtr h, bool minimised) { var p = this; p.Show = minimised || p.Show == 2 || p.Show == 6 || p.Show == 7 ? 7 : p.Show == 3 ? 3 : 4; SetWindowPlacement(h, ref p); }   // 7: minimised, 4: normal, neither takes the focus
        }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Rect r);
        [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr h, ref Placement p);
        [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr h, ref Placement p);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint vk, uint kind);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [StructLayout(LayoutKind.Sequential)] struct ScreenPoint { public int X, Y; }
        [DllImport("user32.dll")] static extern bool GetCursorPos(out ScreenPoint p);
        public static int KeyAt(int scan) { return (int)MapVirtualKey((uint)scan, 1); }      // the key in that place, whatever the layout
        // Windows grows a window from small when it opens and shrinks it when it closes. Over a game that looks as if the game were put away.
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int what, ref int v, int size);
        public static bool Still(IntPtr h, bool still = true) { int on = still ? 1 : 0, r = DwmSetWindowAttribute(h, 3, ref on, 4); if (r < 0) Store.Log("Still: 0x" + r.ToString("X8")); return r >= 0; }
        // The same for every window of other programs, also those that are hidden. How many it worked for.
        public static int Still(IEnumerable<int> pids, bool still)
        {
            var want = new HashSet<int>(pids); int n = 0; EnumWindows((h, a) => { uint pid; GetWindowThreadProcessId(h, out pid); if (want.Contains((int)pid) && (GetWindowLong(h, -16) & 0x40000000) == 0 && Still(h, still)) n++; return true; }, IntPtr.Zero); return n;
        }
        public static void PutAway(IntPtr h) { ShowWindow(h, 7); }       // minimised, without the focus going anywhere
        public static int ScreenWidth { get { return GetSystemMetrics(0); } }
        public static int ScreenHeight { get { return GetSystemMetrics(1); } }
        public static int PidOf(IntPtr h) { uint p; GetWindowThreadProcessId(h, out p); return (int)p; }
        public static bool IsMainWindow(IntPtr h) { return (GetWindowLong(h, -16) & 0x40000) != 0; }
        public static bool IsAway(IntPtr h) { return h != IntPtr.Zero && IsIconic(h); }
        public static bool IsShown(IntPtr h) { return IsWindowVisible(h) && !IsIconic(h); }
        public static void Put(IntPtr h, int x, int y, int cx, int cy) { if (IsIconic(h)) ShowWindow(h, 9); if (IsZoomed(h)) ShowWindow(h, 9); SetWindowPos(h, IntPtr.Zero, x, y, cx, cy, 0x0010 | 0x0040); }   // on top, shown, without the focus
        // ---- staying above the taskbar, which Windows brings back whenever a window that is not full screen has the focus
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint what);
        const uint Keep = 0x0001 | 0x0002 | 0x0010;                // same size, same place, no focus
        public static bool IsFloating(IntPtr h) { return (GetWindowLong(h, -20) & 8) != 0; }
        public static void Float(IntPtr h) { SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, Keep); }
        public static void Sink(IntPtr h) { SetWindowPos(h, new IntPtr(-2), 0, 0, 0, 0, Keep); }
        public static void Under(IntPtr h, IntPtr other) { if (other != IntPtr.Zero && !IsFloating(other)) SetWindowPos(h, other, 0, 0, 0, 0, Keep); }
        public static void ShowTaskbar() { IntPtr bar = FindWindow("Shell_TrayWnd", null); if (bar != IntPtr.Zero && IsWindowVisible(bar)) Float(bar); }   // its usual place, on top
        public static bool TaskbarCovers(IntPtr h)
        {
            IntPtr bar = FindWindow("Shell_TrayWnd", null); if (bar == IntPtr.Zero || !IsWindowVisible(bar)) return false;
            for (var x = GetWindow(h, 3); x != IntPtr.Zero; x = GetWindow(x, 3)) if (x == bar) return true; return false;       // 3: the next window above
        }
        public static void NeverActivate(IntPtr h) { SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x08000080); }
        public static void Ghost(IntPtr h) { SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x080800A0); }       // never takes the focus, and clicks go through it
        public static void Mouse(int flags, int data) { Send(new Input { Data = data, Flags = flags }); }
        public static void MoveBy(int dx, int dy) { ScreenPoint p; GetCursorPos(out p); SetCursorPos(p.X + dx, p.Y + dy); }
        static void Send(params Input[] i) { SendInput((uint)i.Length, i, Marshal.SizeOf(typeof(Input))); }
        static Input Stroke(int vk, int scan, int flags) { return new Input { Type = 1, Dx = vk | scan << 16, Dy = flags }; }      // for keys the same bytes are: code and scan, then flags
        public static void Type(char c) { Send(Stroke(0, c, 4), Stroke(0, c, 6)); }
        // Held for a moment, for programs that look at the keyboard now and then instead of listening.
        public static void Hold(int[] keys)
        {
            foreach (var v in keys.Reverse()) { Send(Stroke(v, (int)MapVirtualKey((uint)v, 0), 0)); Thread.Sleep(25); } Thread.Sleep(90); foreach (var v in keys) Send(Stroke(v, (int)MapVirtualKey((uint)v, 0), 2));
        }
        public static void Key(int vk, params int[] with)
        {
            Func<int, int, Input> k = (v, up) => Stroke(v, (int)MapVirtualKey((uint)v, 0), up | (v >= 0x25 && v <= 0x28 ? 1 : 0));
            Send(with.Select(v => k(v, 0)).Concat(new[] { k(vk, 0), k(vk, 2) }).Concat(with.Reverse().Select(v => k(v, 2))).ToArray());
        }
        [DllImport("powrprof.dll")] public static extern bool SetSuspendState(bool hibernate, bool force, bool noWake);
        [DllImport("winmm.dll")] public static extern bool PlaySound(byte[] data, IntPtr mod, uint flags);

        public static string PathOf(int pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return "";
            try { int n = 1024; var sb = new StringBuilder(n); return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : ""; }
            finally { CloseHandle(h); }
        }

        // Windows only lets the foreground app hand focus over, so join its input queue for a moment.
        public static bool Focus(IntPtr h)
        {
            if (h == IntPtr.Zero) return false;
            if (IsIconic(h)) ShowWindow(h, 9);
            for (int i = 0; i < 8; i++)
            {
                if (GetForegroundWindow() == h) return true;
                uint pid, me = GetCurrentThreadId(), other = GetWindowThreadProcessId(GetForegroundWindow(), out pid);
                bool joined = other != 0 && other != me && AttachThreadInput(me, other, true);
                // Windows refuses focus changes from background apps unless they produced the latest input: send an empty mouse event.
                SendInput(1, new Input[1], Marshal.SizeOf(typeof(Input)));
                BringWindowToTop(h);
                SetForegroundWindow(h);
                if (joined) AttachThreadInput(me, other, false);
                Thread.Sleep(60);                 // a closing game can grab focus back for a moment
            }
            return GetForegroundWindow() == h;
        }
    }

    // Polls Xbox-style controllers and turns them into actions, with key repeat on directions.
    public class PadReader
    {
        public volatile Action<string> Catch; bool letGo;      // set: the next press goes there by its name, and nothing else happens
        public Action<Act> OnAct;              // called on the polling thread
        public Func<bool> IsForeground, Pointing;   // Pointing: act as a mouse for now
        readonly Pointer pointer = new Pointer();
        public volatile int BatteryLevel = -1; // 0 empty .. 3 full, -1 unknown or wired
        public volatile bool Connected;
        public Action OnStick;                 // right stick is held over: called ten times a second
        public volatile float StickX, StickY;  // right stick, -1 to 1, 0 at rest

        // Ignores the slack around the middle, then runs smoothly from 0 to 1.
        public static void Ease(int x, int y, out float ox, out float oy)
        {
            double slack = Math.Max(8700, Slack.All * 327.67), m = Math.Sqrt((double)x * x + (double)y * y); if (m <= slack) { ox = oy = 0; return; }
            double k = Math.Min(1, (m - slack) / (32767 - slack)) / m; ox = (float)(x * k); oy = (float)(y * k);
        }

        public void Start() { new Thread(Loop) { IsBackground = true, Name = "pads" }.Start(); }

        static readonly string[] names = { "Up", "Down", "Left", "Right", "Start", "Back", "LS", "RS", "LB", "RB", null, null, "A", "B", "X", "Y", "LT", "RT" };
        // The button or direction held: "" for none, null for one that cannot be used or a stick on its way.
        internal static string Pressed(Native.Pad p, uint btn)
        {
            for (int i = 0; i < names.Length; i++) if (names[i] != null && (btn & 1u << i) != 0) return names[i]; if ((btn & 0x400) != 0 || p.LT > 30 || p.RT > 30) return null;
            foreach (var s in new[] { new { n = "L", x = (int)p.LX, y = (int)p.LY }, new { n = "R", x = (int)p.RX, y = (int)p.RY } }) { int m = Math.Max(Math.Abs(s.x), Math.Abs(s.y)); if (m > 22000) return s.n + (Math.Abs(s.x) > Math.Abs(s.y) ? s.x > 0 ? "-right" : "-left" : s.y > 0 ? "-up" : "-down"); if (m > 12000) return null; } return "";
        }
        void Loop()
        {
            bool quiet = false;
            var on = new bool[4]; var prev = new uint[4];
            long last = 0, nextStick = 0, nextProbe = 0, repeatAt = 0, comboSince = 0; Act held = Act.None; int repeats = 0; bool comboFired = false;
            var clock = Stopwatch.StartNew();
            while (true)
            {
                long now = clock.ElapsedMilliseconds;
                bool probe = now >= nextProbe;
                if (probe) nextProbe = now + 2000;
                bool front = IsForeground(), point = front && Pointing != null && Pointing(); float lx = 0, ly = 0; uint heldAll = 0, downAll = 0; double gone = Math.Min(.05, (now - last) / 1000.0); last = now;
                Act dir = Act.None; bool combo = false, any = false, catching = false, idle = true; int battery = -1; float sx = 0, sy = 0;
                for (int i = 0; i < 4; i++)
                {
                    if (!on[i] && !probe) continue;           // asking about empty slots is slow
                    Native.Pad p;
                    bool was = on[i];
                    on[i] = Native.XInputGetState(i, out p) == 0;
                    if (!on[i]) { prev[i] = 0; continue; }
                    any = true;
                    if (probe) { Native.Battery b; if (Native.XInputGetBatteryInformation(i, 0, out b) == 0 && b.Type > 1 && b.Type != 255) battery = b.Level; }
                    uint btn = p.Buttons;
                    if (p.LT > 100) btn |= 0x10000;
                    if (p.RT > 100) btn |= 0x20000;
                    uint down = was ? btn & ~prev[i] : 0;     // ignore what is already held when a pad connects
                    prev[i] = btn;
                    if ((btn & 0x30) == 0x30) combo = true;
                    if ((down & 0x400) != 0) OnAct(Act.Home);
                    if (Catch != null) { string name = Pressed(p, btn); if (name != "") idle = false; if (letGo && !string.IsNullOrEmpty(name) && front) { var c = Catch; Catch = null; letGo = false; if (c != null) c(name); } catching = true; continue; }
                    if (!front) continue;
                    float px, py; Ease(p.RX, p.RY, out px, out py); if (px * px + py * py > sx * sx + sy * sy) { sx = px; sy = py; }
                    if (point)
                    {
                        heldAll |= btn; downAll |= down; Ease(p.LX, p.LY, out px, out py); if (px * px + py * py > lx * lx + ly * ly) { lx = px; ly = py; }
                        if ((down & 0x2000) != 0) OnAct(Act.Back); if ((down & 0x8000) != 0) OnAct(Act.Options); if ((down & 0x20) != 0) OnAct(Act.Discord); continue;
                    }
                    if ((down & 0x0020) != 0 && (btn & 0x10) == 0) OnAct(Act.Discord);
                    if ((down & 0x1000) != 0) OnAct(Act.Accept);
                    if ((down & 0x2000) != 0) OnAct(Act.Back);
                    if ((down & 0x4000) != 0) OnAct(Act.Fav);
                    if ((down & 0x8000) != 0) OnAct(Act.Options);
                    if ((down & 0x0010) != 0) OnAct(Act.Menu);
                    if ((down & 0x0040) != 0) OnAct(Act.News);
                    if ((down & 0x0100) != 0) OnAct(Act.PrevTab);
                    if ((down & 0x0200) != 0) OnAct(Act.NextTab);
                    if ((down & 0x10000) != 0) OnAct(Act.PrevFilter);
                    if ((down & 0x20000) != 0) OnAct(Act.NextFilter);
                    if ((btn & 1) != 0) dir = Act.Up; else if ((btn & 2) != 0) dir = Act.Down;
                    else if ((btn & 4) != 0) dir = Act.Left; else if ((btn & 8) != 0) dir = Act.Right;
                    else if (Math.Max(Math.Abs((int)p.LX), Math.Abs((int)p.LY)) > 17000)
                        dir = Math.Abs((int)p.LX) > Math.Abs((int)p.LY) ? (p.LX > 0 ? Act.Right : Act.Left) : (p.LY > 0 ? Act.Up : Act.Down);
                }
                if (point) { pointer.Step(lx, ly, sy, heldAll, downAll, gone); sx = sy = 0; } else pointer.Release();
                StickX = sx; StickY = sy; if ((sx != 0 || sy != 0) && now >= nextStick) { nextStick = now + 100; if (OnStick != null) OnStick(); }
                if (probe) { Connected = any; BatteryLevel = battery; }

                if (Catch == null) letGo = false; else if (catching && idle) letGo = true; if (catching) { quiet = true; Thread.Sleep(8); continue; } if (quiet) { if (dir == Act.None) quiet = false; else { Thread.Sleep(8); continue; } }       // the stick that was just pressed for a button may not move the menu
                if (dir != held) { held = dir; repeats = 0; repeatAt = now + 380; if (dir != Act.None) OnAct(dir); }
                else if (dir != Act.None && now >= repeatAt) { repeats++; repeatAt = now + (repeats > 8 ? 65 : 110); OnAct(dir); }

                // View + Menu held for a second, inside a game: come back here
                if (!combo || front) { comboSince = 0; comboFired = false; }
                else if (comboSince == 0) comboSince = now;
                else if (!comboFired && now - comboSince > 1000) { comboFired = true; OnAct(Act.Summon); }
                Thread.Sleep(any ? 8 : 100);
            }
        }
    }

    // Starts a game, notices when its processes appear and when they are gone.
    public class Runner
    {
        public Game Current; public bool Seen;
        public Action Started, NotDetected; public Action<Game> Ended;   // called on the watcher thread
        public bool DryRun;
        volatile int session;

        public void Launch(Game g)
        {
            Current = g; Seen = false; Pause.NewGame();
            const string Stay = "SDL_VIDEO_MINIMIZE_ON_FOCUS_LOSS"; int mine = ++session;
            if (Player.Can(g) && (!DryRun || Inner)) { Inside(g, mine); return; } if (DryRun) return;
            try
            {
                PadMap.Ready(g); bool stay = Stage.Can(g);
                // Emulators that draw with SDL, like Mednafen, would put their full screen away whenever the overlay takes the focus.
                if (stay) Environment.SetEnvironmentVariable(Stay, "0");
                try { Process.Start(new ProcessStartInfo(g.Target, Stage.Args(g, GameSettings.Args(g))) { UseShellExecute = true, WorkingDirectory = Directory.Exists(g.WorkDir) ? g.WorkDir : "" }); }
                finally { if (stay) Environment.SetEnvironmentVariable(Stay, null); }
            }
            catch { Current = null; throw; }
            g.State.Last = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            Store.SaveStates();
            new Thread(() => Watch(g, mine)) { IsBackground = true, Name = "watch" }.Start();
        }

        // The game runs in Lounge itself.
        public bool Inner; public Func<Game, bool> Go; public Func<bool> Typing; public Action ToInner; internal Action<Player> Prepare; public Action<string> Failed;     // Inner: tests may
        void Inside(Game g, int mine)
        {
            var p = new Player(g) { Typing = Typing }; clock = Stopwatch.StartNew(); since = lastAlive = 0; began = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            Prepare(p); p.Start(() => Go(g), e => { if (session != mine) return; if (e != null) { Current = null; Failed(e); return; } Seen = true; since = clock.ElapsedMilliseconds; g.State.Last = began; Store.SaveStates(); Started(); },
                e => { if (session != mine) return; lastAlive = clock.ElapsedMilliseconds; Count(g); Pause.Wake(); Current = null; Ended(g); if (e != null) Failed(e); });
        }

        Stopwatch clock; long since, lastAlive, began;
        void Count(Game g) { long s = Math.Max(0, (lastAlive - since) / 1000 - Pause.Seconds); g.State.Seconds += s; Store.SaveStates(); History.Add(g, began, s); }
        // A core takes Lounge down with it: the time played still counts.
        public Game Lost() { var g = Current; if (g != null && Seen && clock != null) { lastAlive = clock.ElapsedMilliseconds; Count(g); } return g; }
        // Lounge closes while the game goes on: what was played so far still counts.
        public void Finish() { var g = Current; if (g == null || !Seen || DryRun && !Inner || clock == null) return; session++; var p = Player.Now; if (p != null) { lastAlive = clock.ElapsedMilliseconds; p.Close(); } Count(g); }

        // Most of the time only the processes already known are looked at, which costs next to nothing; all of them only every two seconds, and when none is left.
        // How long none may be there before the game counts as closed: launchers hand over between processes, mostly at the start. If it does come back a little later, it is taken up again.
        volatile bool asked;
        void Watch(Game g, int mine)
        {
            clock = Stopwatch.StartNew(); since = lastAlive = 0; var known = new Dictionary<int, string>(); long all = -9999, gone = -1; bool over = false; asked = false;
            while (session == mine)
            {
                long now = clock.ElapsedMilliseconds; bool alive = now - all < 2000 && known.Any(k => Native.PathOf(k.Key) == k.Value);
                if (!alive) { known.Clear(); foreach (var p in Find(g)) { string path = Native.PathOf(p.Id); if (path != "") known[p.Id] = path; p.Dispose(); } alive = known.Count > 0; all = clock.ElapsedMilliseconds; }
                if (session != mine) return;
                if (alive)
                {
                    gone = -1; lastAlive = clock.ElapsedMilliseconds; if (over) { if (Current != null) return; over = false; Current = g; Seen = false; asked = false; Pause.NewGame(); Store.Log("Back again: " + g.Title); }
                    if (!Seen) { Seen = true; since = clock.ElapsedMilliseconds; began = DateTimeOffset.UtcNow.ToUnixTimeSeconds(); Started(); }
                }
                else if (Seen || over)
                {
                    if (gone < 0) gone = now; long wait = asked || g.Rom != null ? 400 : gone - since < 120000 ? 4500 : 1000;
                    if (over) { if (now - gone > 10000) return; }
                    else if (now - gone >= wait) { over = true; Count(g); Pause.Wake(); Current = null; Seen = false; Ended(g); if (g.Rom != null) return; }
                }
                else if (g.Dirs.Count == 0 ? clock.ElapsedMilliseconds > 8000 : clock.ElapsedMilliseconds > 300000)
                {
                    Current = null; NotDetected();
                    return;
                }
                Thread.Sleep(Seen || over ? 250 : 700);
            }
        }

        public static List<Process> Find(Game g)
        {
            var hit = new List<Process>();
            foreach (var p in Process.GetProcesses())
            {
                string path = p.Id < 8 ? "" : Native.PathOf(p.Id);
                if (path != "" && g.Dirs.Any(d => Under(path, d))) hit.Add(p); else p.Dispose();
            }
            return hit;
        }
        public static bool Under(string path, string dir)
        {
            if (string.IsNullOrEmpty(dir) || dir.Length < 4) return false;
            if (dir.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return path.Equals(dir, StringComparison.OrdinalIgnoreCase);
            if (!dir.EndsWith("_")) dir = dir.TrimEnd('\\') + "\\";   // "Package_" also covers "Package_1.2.3"
            return path.StartsWith(dir, StringComparison.OrdinalIgnoreCase);
        }

        public void Resume()
        {
            if (Current == null) return; if (Player.Now != null) { ToInner(); return; } Pause.Wake();     // a sleeping window cannot take the focus
            var w = Native.WindowsOf(Find(Current).Select(p => p.Id));   // front-most first
            if (w.Count > 0) Native.Focus(w[0]);
        }
        // False when there was nothing to ask.
        public bool Quit(bool force)
        {
            var inner = Player.Now; if (Current != null && inner != null) { inner.core.Stop(0); return true; } if (Current == null || DryRun) return false;
            asked = true; Pause.Wake(); var all = Find(Current);
            if (!force) { var w = Native.WindowsOf(all.Select(p => p.Id)); foreach (var h in w) Native.PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); return w.Count > 0; }
            foreach (var p in all) try { p.Kill(); } catch (Exception e) { Store.Log("Quit: " + e.Message); }
            return all.Count > 0;
        }
    }

    // Only runs when chosen from the menu. Looks up GOG games by ID and sends the titles of the others to the Steam store search.
    public static class OnlineArt
    {
        public static int Fetch(List<Game> games, Action<int, int> progress)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            var todo = games.Where(g => g.Cover == null && Consoles.Of(g.Platform) == null).ToList(); int found = 0;
            for (int i = 0; i < todo.Count; i++)
            {
                progress(i + 1, todo.Count);
                try { if (One(todo[i])) found++; } catch (Exception e) { Store.Log("Cover for " + todo[i].Title + ": " + e.Message); }
                Thread.Sleep(300);
            }
            return found;
        }
        public static bool One(Game g)
        {
            using (var web = new WebClient { Encoding = Encoding.UTF8 })
            {
                string id = g.SteamId;
                if (g.Id.StartsWith("gog-") && Gog(web, g.Id.Substring(4), Library.ArtBase(g))) { Library.FindArt(g); return true; }
                if (id == null)
                {
                    var r = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(web.DownloadString("https://store.steampowered.com/api/storesearch/?l=english&cc=US&term=" + Uri.EscapeDataString(g.Title)));
                    foreach (Dictionary<string, object> item in (System.Collections.IEnumerable)r["items"])
                        if (Library.Norm(item["name"].ToString()) == Library.Norm(g.Title)) { id = item["id"].ToString(); break; }
                }
                if (id == null) return false;
                string cdn = "https://cdn.cloudflare.steamstatic.com/steam/apps/" + id + "/", b = Library.ArtBase(g);
                Save(web, cdn + "library_600x900.jpg", b + "-cover.jpg");
                Library.FindArt(g);
                return true;
            }
        }
        public static bool Gog(WebClient web, string id, string file)
        {
            try
            {
                var r = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(web.DownloadString("https://api.gog.com/v2/games/" + id));
                var links = (Dictionary<string, object>)r["_links"];
                Func<string, string> link = n => links.ContainsKey(n) ? (string)((Dictionary<string, object>)links[n])["href"] : null;
                if (link("boxArtImage") == null) return false;
                Save(web, link("boxArtImage"), file + "-cover.jpg");
                return File.Exists(file + "-cover.jpg");
            }
            catch (WebException) { return false; }
        }
        static void Save(WebClient web, string url, string path)
        {
            byte[] d = web.DownloadData(url);
            if (d.Length > 1000 && d[0] == 0xFF && d[1] == 0xD8) File.WriteAllBytes(path, d);
        }
    }

    public static class Sound
    {
        static readonly byte[] move = Tone(300, 240, 60, .10), ok = Tone(130, 420, 260, .16), back = Tone(330, 110, 200, .13), move8 = Tone(660, 660, 45, .05, true), ok8 = Tone(494, 988, 170, .06, true), back8 = Tone(494, 247, 130, .06, true);
        public static bool Chip;                      // the 8-bit consoles beep
        public static bool Mute;
        public static void Move() { Play(Chip ? move8 : move); }
        public static void Ok() { Play(Chip ? ok8 : ok); }
        public static void Back() { Play(Chip ? back8 : back); }
        static void Play(byte[] d) { if (!Mute && Store.Settings.Sounds) Native.PlaySound(d, IntPtr.Zero, 0x0004 | 0x0001 | 0x0002); }
        static byte[] Tone(double f0, double f1, int ms, double vol, bool square = false)
        {
            int rate = 44100, n = rate * ms / 1000; var m = new MemoryStream(); var w = new BinaryWriter(m);
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + n * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16);
            w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(n * 2);
            double ph = 0;
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / n; if (square) { ph += 2 * Math.PI * (t < .4 ? f0 : f1) / rate; w.Write((short)(Math.Sign(Math.Sin(ph)) * vol * 32767 * Math.Min(1, (1 - t) * 1.6))); continue; } ph += 2 * Math.PI * (f0 + (f1 - f0) * t) / rate;
                w.Write((short)((Math.Sin(ph) + .4 * Math.Sin(ph * 2.76) * (1 - t) + .2 * Math.Sin(ph * 5.4) * (1 - t) * (1 - t)) / 1.6 * vol * 32767 * Math.Min(1, i / 80.0) * (1 - t) * (1 - t)));
            }
            var b = m.ToArray(); GCHandle.Alloc(b, GCHandleType.Pinned); return b;      // Windows reads it while it plays, so it must stay put
        }
    }
}
