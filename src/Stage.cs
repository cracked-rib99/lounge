using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Lounge
{
    // What stands around a game that is shown inside Lounge: the console's own look, the title and the clock.
    class Frame : Grid
    {
        readonly Clock clock = new Clock { Calm = true }; public Frame() { tick.Tick += (s, e) => clock.Refresh(); }
        public void Dress(Game g, Rect hole, UIElement[] hint)
        {
            Children.Clear(); var l = Look.For(g.Platform); Func<Color, Brush> b = c => { var x = new SolidColorBrush(c); x.Freeze(); return x; }; var art = l.Layers();
            Children.Add(new Image { Source = art[0], Stretch = Stretch.UniformToFill }); Children.Add(new Image { Source = l == Look.Xbox ? Backdrop.Cells : art[1], Stretch = Stretch.UniformToFill }); Children.Add(new Border { Background = b(l.Light ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(70, 0, 0, 0)) });
            var font = new FontFamily(l.Font); var slant = l.Slant ? FontStyles.Oblique : FontStyles.Normal; var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(22, 0, 0, 0) }; var title = Ui.T(g.Title, 32, b(l.Bright), true); title.FontFamily = font; title.FontStyle = slant; title.MaxWidth = 1000; title.TextTrimming = TextTrimming.CharacterEllipsis; title.TextWrapping = TextWrapping.NoWrap; words.Children.Add(title); var sub = Ui.T(g.Platform, 22, b(l.Body)); sub.FontFamily = font; sub.FontStyle = slant; sub.Margin = new Thickness(0, 4, 0, 0); words.Children.Add(sub);
            var head = new StackPanel { Orientation = Orientation.Horizontal, Height = 96 }; head.Children.Add(new Image { Source = l.Face(), Width = 92, Height = 92 }); head.Children.Add(words); Children.Add(Ui.Place(head, 80, 26, 0, 0, HorizontalAlignment.Left));
            clock.Own = l; if (clock.Parent != null) ((Panel)clock.Parent).Children.Remove(clock); var right = new StackPanel { Orientation = Orientation.Horizontal, Height = 144 }; right.Children.Add(clock); Children.Add(Ui.Place(right, 0, 0, 90, 0, HorizontalAlignment.Right));
            var bezel = new Border { Width = hole.Width + 2 * Surround.Rim, Height = hole.Height + 2 * Surround.Rim, CornerRadius = new CornerRadius(10 * l.Round + 4), Background = Brushes.Black, BorderThickness = new Thickness(Surround.Rim - 3), BorderBrush = new LinearGradientBrush(l.Edge1, l.Edge2, 90), Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 46, ShadowDepth = 0, Color = l.Light ? Colors.Black : l.Glow, Opacity = l.Light ? .4 : .55 } };
            Children.Add(Ui.Place(bezel, hole.X - Surround.Rim, hole.Y - Surround.Rim, 0, 0, HorizontalAlignment.Left, VerticalAlignment.Top));
            var hints = new StackPanel { Orientation = Orientation.Horizontal }; foreach (var h in hint) hints.Children.Add(h); Children.Add(Ui.Place(hints, 0, 0, 90, Ui.HintsUp, HorizontalAlignment.Right, VerticalAlignment.Bottom));
        }
        readonly System.Windows.Threading.DispatcherTimer tick = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        public void Run(bool on) { clock.Refresh(); clock.Run(on); if (on) tick.Start(); else tick.Stop(); }
    }
    // The same as a window, for an emulator beside Lounge. It never takes the focus.
    class Surround : Window
    {
        readonly Frame root = new Frame(); public IntPtr Handle;
        public Surround() { Title = "Lounge"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false; Topmost = true; Background = Brushes.Black; WindowStartupLocation = WindowStartupLocation.Manual; UseLayoutRounding = true; Content = root; SourceInitialized += (s, e) => { Handle = new WindowInteropHelper(this).Handle; Native.NeverActivate(Handle); Native.Still(Handle); }; Closing += (s, e) => { if (!Done) e.Cancel = true; }; }
        public bool Done; public const double Top0 = 146, High = 790, Rim = 12;
        // Where the game goes, in the 1080-high layout.
        public static Rect Hole(double wide, double aspect) { double w = Math.Min(High * aspect, wide - 160); return new Rect((wide - w) / 2, Top0 + (High - w / aspect) / 2, w, w / aspect); }
        public void Dress(Game g, double scale, Rect hole, UIElement[] hint) { root.LayoutTransform = new ScaleTransform(scale, scale); root.Dress(g, hole, hint); }
        public void Run(bool on) { root.Run(on); }
        public FrameworkElement View { get { return root; } }
    }

    // Shows an emulator as a part of Lounge. Its window stays its own: a window put inside another program's shares its input, so pausing the game would freeze Lounge as well.
    // Instead Lounge stays in front until the game is ready, takes the frame off its window, and puts it where it belongs.
    // All of this happens on a thread of its own, because Windows makes a caller wait while the other window is busy.
    class Stage
    {
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern bool SetMenu(IntPtr h, IntPtr menu);
        [DllImport("user32.dll")] static extern IntPtr GetMenu(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint what);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out Native.Rect r);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [ComImport, Guid("56FDF344-FD6D-11d0-958A-006097C9A090")] class TaskbarList { }
        [ComImport, Guid("602D4995-B13A-429b-A66E-1935E44F4317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface ITaskbar { void HrInit(); void AddTab(IntPtr h); void DeleteTab(IntPtr h); void ActivateTab(IntPtr h); void SetActiveAlt(IntPtr h); void MarkFullscreenWindow(IntPtr h, [MarshalAs(UnmanagedType.Bool)] bool full); }
        const uint Quiet = 0x0010 | 0x4000;                         // without the focus, and without waiting for the other program

        // ---- the choice, per console
        public static bool Can(string platform) { string exe = Emulator.Exe(Store.Console(platform)); return exe != "" && EmuSettings.Known.Contains(Emulator.Name(exe)); }
        public static bool Can(Game g) { return g != null && g.Rom != null && g.Target != null && EmuSettings.Known.Contains(Emulator.Name(g.Target)); }
        public static bool Framed(string platform) { return Store.Settings.Framed.Contains(platform); }
        public static void Frame(string platform, bool on) { Store.Settings.Framed.Remove(platform); if (on) Store.Settings.Framed.Add(platform); Store.SaveSettings(); }
        public static string Say(string platform) { return Framed(platform) ? "Inside Lounge" : "Whole screen"; }
        static bool Wide(Game g)
        {
            try
            {
                if (g.Platform == "PSP") return true; string f = EmuSettings.Files(g.Target)[0]; Func<string, string, string, string> get = (file, s, k) => File.Exists(file) ? EmuSettings.Open(g.Target, file).Get(s, k) ?? "" : "";
                switch (Emulator.Name(g.Target)) { case "pcsx2": return get(f, "EmuCore/GS", "AspectRatio") == "16:9"; case "duckstation": return get(f, "Display", "AspectRatio") == "16:9"; case "dolphin": return get(EmuSettings.Files(g.Target)[1], "Settings", "AspectRatio") == "1"; case "xemu": return get(f, "display.ui", "aspect_ratio") == "16x9"; }
            }
            catch (Exception e) { Store.Log("Stage: " + e.Message); } return false;
        }
        // Mednafen cannot change size while it runs, so it is told beforehand how large its window is, and switched with its own key.
        public static string Args(Game g, string args)
        {
            if (!Can(g) || Emulator.Name(g.Target) != "mednafen" || !args.Contains("-video.fs 1")) return args; string sys = g.Platform == "NES" ? "nes" : g.Platform == "Super Nintendo" ? "snes" : g.Platform == "Sega Genesis" ? "md" : null; if (sys == null) return args;
            string s = (Math.Floor(Area(4 / 3.0).Height / 240 * 10) / 10).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture); string fs = Framed(g.Platform) ? "0" : "1"; Keep(g.Target, new Dictionary<string, string> { { "video.fs", fs }, { sys + ".xscale", s }, { sys + ".yscale", s } }); return args.Replace("-video.fs 1", "-video.fs " + fs + " -" + sys + ".xscale " + s + " -" + sys + ".yscale " + s);
        }
        // Mednafen writes what it was started with into its settings when it closes. The player's own values are noted before, and put back after.
        static void Keep(string exe, Dictionary<string, string> given)
        {
            try
            {
                if (EmuSettings.Running(exe)) return; GiveBack(); var kept = Store.Settings.Kept; var c = EmuSettings.Open(exe, EmuSettings.Files(exe)[0]); foreach (var x in given) { string own = c.Get("", x.Key); if (own != null && own != x.Value) kept[x.Key] = own; } if (kept.Count > 0) { kept[""] = exe; Store.SaveSettings(); }
            }
            catch (Exception e) { Store.Log("Stage: " + e.Message); }
        }
        // False while Mednafen still runs.
        public static bool GiveBack()
        {
            var kept = Store.Settings.Kept; string exe; if (!kept.TryGetValue("", out exe)) return true; if (EmuSettings.Running(exe)) return false;
            try { string f = EmuSettings.Files(exe)[0]; if (File.Exists(f)) { var c = EmuSettings.Open(exe, f); foreach (var x in kept) if (x.Key != "" && c.Get("", x.Key) != x.Value) c.Set("", x.Key, x.Value); c.Write(); } kept.Clear(); Store.SaveSettings(); } catch (IOException e) { Store.Log("Stage: " + e.Message); return false; } return true;
        }
        public static double ScreenW = 1920, ScreenH = 1080;        // in pixels, set by the main window
        static double Scale { get { return Math.Min(ScreenH / 1080, ScreenW / 1720); } }
        static Rect Area(double aspect) { double s = Scale; var r = Surround.Hole(ScreenW / s, aspect); return new Rect(Math.Round(r.X * s), Math.Round(r.Y * s), Math.Round(r.Width * s), Math.Round(r.Height * s)); }

        // ----
        public Func<IntPtr> Front = Native.GetForegroundWindow; public Func<bool> Busy = () => false; public Action Ready; public Func<UIElement[]> Hint; public Action<Action> Post; public Func<double> Dpi; public IntPtr Lounge; public Action<string> Trace;
        Surround around; volatile Game game; volatile bool holding, floated, waiting; volatile int session; IntPtr win; double aspect; bool own; string name; volatile bool shown, ours;
        public bool Around { get { return around != null && around.IsVisible; } }
        public bool Holding { get { return holding; } }
        // The part of the screen the game is in, or empty when it fills it.
        public Rect Picture { get { var g = game; return g == null || !shown ? Rect.Empty : new Rect(at.X, at.Y, at.Width, at.Height); } }
        Rect at;

        public void Begin(Game g)
        {
            End(); if (!Can(g)) return; game = g; holding = true; win = IntPtr.Zero; name = Emulator.Name(g.Target); aspect = Wide(g) ? 16 / 9.0 : 4 / 3.0; own = name == "mednafen"; at = Area(aspect); int mine = ++session;
            var t = new Thread(() => { try { Loop(g, mine); } catch (Exception e) { Store.Log("Stage: " + e); Reveal(); } }) { IsBackground = true, Name = "stage" }; t.SetApartmentState(ApartmentState.STA); t.Start();
        }
        public void End() { session++; game = null; holding = waiting = false; shown = false; if (floated && Lounge != IntPtr.Zero) { floated = false; Native.Sink(Lounge); } if (around != null) { around.Run(false); around.Hide(); } }
        public void Close() { if (around != null) { around.Done = true; around.Close(); around = null; } }
        void Reveal() { if (!holding) return; waiting = true; holding = false; Post(() => { if (Ready != null) Ready(); }); }
        // Lounge steps back. toGame: the game takes its place on the screen.
        public void LetGo(bool toGame) { holding = waiting = false; if (floated) { floated = false; Native.Sink(Lounge); } if (!toGame || win == IntPtr.Zero) return; Native.Under(Lounge, win); if (Front() == Lounge) Native.Focus(win); }
        // Lounge closes while the game goes on: the game gets its whole window back.
        public void Release()
        {
            if (game == null) return; var w = win; bool was = shown; string n = name; End(); if (w == IntPtr.Zero || !IsWindow(w)) return; try { var bar = (ITaskbar)new TaskbarList(); bar.HrInit(); bar.AddTab(w); } catch (Exception) { }
            if (was) { SetWindowPos(w, new IntPtr(-2), 0, 0, 0, 0, 0x0003 | Quiet); if (n != "mednafen") SetWindowPos(w, IntPtr.Zero, 0, 0, (int)ScreenW, (int)ScreenH, 0x0004 | 0x0020 | Quiet | (n == "ppsspp" ? 0x0400u : 0)); }
        }
        void Raise() { if (floated && Native.IsFloating(Lounge)) return; floated = true; Native.Float(Lounge); }
        void Lower() { if (!floated) return; floated = false; Native.Sink(Lounge); }

        void Loop(Game g, int mine)
        {
            ours = false; var clock = Stopwatch.StartNew(); var pids = new HashSet<int>(); long look = 0, settled = -1, wrong = 0, still = 0; Native.Rect last = new Native.Rect(); Native.Rect was = new Native.Rect(); bool placed = false; IntPtr told = IntPtr.Zero; bool toldFramed = false; long covered = 0; ITaskbar bar = null; try { bar = (ITaskbar)new TaskbarList(); bar.HrInit(); } catch (Exception) { bar = null; }      // no taskbar, nothing to take away
            Raise();
            for (; session == mine; Thread.Sleep(holding ? 60 : 150))
            {
                long now = clock.ElapsedMilliseconds; if (waiting) continue; if (Pause.On) { Asleep(); continue; }
                if (win == IntPtr.Zero || !IsWindow(win) || !Native.IsShown(win) || holding) { if (now >= look) { look = now + (holding ? 350 : 700); pids = new HashSet<int>(Runner.Find(g).Select(p => { int id = p.Id; p.Dispose(); return id; })); } if (session != mine) return; var all = Windows(pids); var w = all.Where(h => !Dialog(h)).OrderByDescending(Size).FirstOrDefault(); if (w != win) { win = w; settled = -1; } if (holding && all.Any(h => Dialog(h) && Size(h) > 20000)) { Say2("a question from the emulator"); Reveal(); } }
                var front = Front(); int fp = front == IntPtr.Zero ? 0 : Native.PidOf(front); bool mineFront = fp == Process.GetCurrentProcess().Id, gameFront = fp != 0 && pids.Contains(fp);
                if (holding)
                {
                    if (now > 20000 || front != IntPtr.Zero && !mineFront && !gameFront && now > 1500 && fp != 0) { Say2("no longer waiting"); Reveal(); continue; }
                    if (win == IntPtr.Zero) continue; var r = Native.Rect.Of(win); if (!Same(r, last)) { last = r; still = now; } bool full = now - still > 7000 || r.Left <= 0 && r.Top <= 0 && r.Right >= ScreenW && r.Bottom >= ScreenH; if (!full && !(own && Framed(g.Platform) && Size(win) > 90000)) { settled = -1; continue; }
                    if (settled < 0 || !Same(r, was)) { settled = now; was = r; continue; } if (now - settled < 450) continue;
                    if (Framed(g.Platform)) { Arrange(true); for (int i = 0; i < 12 && !Right(true); i++) { Thread.Sleep(80); Arrange(true); } }
                    Say2("ready after " + now + " ms"); Reveal(); continue;
                }
                if (win == IntPtr.Zero) { if (shown) { placed = false; Cover(false); } continue; } if (Busy()) continue;
                bool framed = Framed(g.Platform);
                if (bar != null && (told != win || toldFramed != framed))
                {
                    // Inside Lounge the game has no button of its own on the taskbar. On the whole screen it needs one: Windows only moves the taskbar out of the way for windows that it lists there.
                    told = win; toldFramed = framed; try { bar.MarkFullscreenWindow(win, !framed); if (framed) bar.DeleteTab(win); else bar.AddTab(win); } catch (Exception) { }
                }
                if (gameFront)
                {
                    Lower(); if (Dialog(front)) continue;                 // a question of the emulator stays in front
                    if (!framed && !ours) { if (!Native.TaskbarCovers(win)) covered = 0; else if (covered == 0) covered = now; else if (now - covered > 300) { if (Native.IsFloating(win)) SetWindowPos(win, new IntPtr(-2), 0, 0, 0, 0, 0x0003 | Quiet); SetWindowPos(win, new IntPtr(-1), 0, 0, 0, 0, 0x0003 | Quiet); covered = now; } continue; }      // Windows left the taskbar over the game
                    if (!Right(framed)) { if (wrong == 0) wrong = now; if (now - wrong < 4000 || (now / 150) % 14 == 0) Arrange(framed); } else { wrong = 0; if (!framed) ours = false; }
                    placed = framed;
                }
                else if ((placed || Native.IsFloating(win)) && front != IntPtr.Zero) { placed = false; Back(front, mineFront); }
            }
        }
        // The game cannot move its own window now, so Lounge goes above it instead.
        void Asleep()
        {
            if (Busy() || !shown && !floated && !Native.IsFloating(win)) return; if (Front() == Lounge) { Raise(); Cover(false); }
        }
        void Back(IntPtr front, bool mine) { if (mine && front == Lounge) Raise(); Cover(false); SetWindowPos(win, new IntPtr(-2), 0, 0, 0, 0, 0x0003 | Quiet); for (int i = 0; i < 20 && Native.IsFloating(win); i++) Thread.Sleep(15); Lower(); if (!Native.IsFloating(front)) SetWindowPos(win, front, 0, 0, 0, 0, 0x0003 | Quiet); if (mine && front == Lounge) Native.Focus(Lounge); }

        static bool Same(Native.Rect a, Native.Rect b) { return a.Left == b.Left && a.Top == b.Top && a.Right == b.Right && a.Bottom == b.Bottom; }
        static long Size(IntPtr h) { var r = Native.Rect.Of(h); return (long)(r.Right - r.Left) * (r.Bottom - r.Top); }
        static List<IntPtr> Windows(HashSet<int> pids) { return Native.WindowsOf(pids).Where(h => !IsIconic(h)).ToList(); }
        static bool Dialog(IntPtr h) { if (GetWindow(h, 4) != IntPtr.Zero) return true; var s = new StringBuilder(64); GetClassName(h, s, 64); return s.ToString() == "#32770"; }
        static bool Dressed(IntPtr h) { return ((uint)GetWindowLong(h, -16) & 0x00C40000u) == 0x00C00000u || (GetWindowLong(h, -16) & 0x40000) != 0 || GetMenu(h) != IntPtr.Zero; }
        static bool Above(IntPtr a, IntPtr b) { for (var x = GetWindow(b, 3); x != IntPtr.Zero; x = GetWindow(x, 3)) if (x == a) return true; return false; }

        // Is everything where it should be?
        bool Right(bool framed)
        {
            var r = Native.Rect.Of(win); if (!framed) return !shown && !Native.IsFloating(win) && (own || r.Left <= 0 && r.Top <= 0 && r.Right >= ScreenW && r.Bottom >= ScreenH);
            return r.Left == (int)at.X && r.Top == (int)at.Y && r.Right - r.Left == (int)at.Width && r.Bottom - r.Top == (int)at.Height && !Dressed(win) && shown && Native.IsFloating(win) && Above(win, around.Handle) && !Native.TaskbarCovers(around.Handle);
        }
        void Arrange(bool framed)
        {
            if (!framed) { Cover(false); if (Native.IsFloating(win)) SetWindowPos(win, new IntPtr(-2), 0, 0, 0, 0, 0x0003 | Quiet); if (!own) SetWindowPos(win, IntPtr.Zero, 0, 0, (int)ScreenW, (int)ScreenH, 0x0004 | 0x0020 | Quiet | (name == "ppsspp" ? 0x0400u : 0)); return; }
            ours = true; var r = Native.Rect.Of(win);
            if (own && r.Left <= 0 && r.Top <= 0 && r.Right >= ScreenW && r.Bottom >= ScreenH) return;
            if (own && Dressed(win))
            {
                // Its picture has the size it was started with; the frame fits itself to that. Still full screen: its own key is on the way.
                Native.Rect c; GetClientRect(win, out c); var all = Area(aspect); var fit = new Rect(Math.Round(all.X + (all.Width - c.Right) / 2), Math.Round(all.Y + (all.Height - c.Bottom) / 2), c.Right, c.Bottom); if (fit != at) { at = fit; Cover(false); }
            }
            bool odd = (int)at.Width != r.Right - r.Left || (int)at.Height != r.Bottom - r.Top || r.Left != (int)at.X || r.Top != (int)at.Y; if (Dressed(win)) { SetMenu(win, IntPtr.Zero); SetWindowLong(win, -16, (int)(((uint)GetWindowLong(win, -16) & ~0x00CF0000u) | 0x80000000u)); odd = true; }
            SetWindowPos(win, new IntPtr(-1), (int)at.X, (int)at.Y, (int)at.Width, (int)at.Height, (odd ? 0x0020u : 0x0003u) | Quiet | (own || name == "ppsspp" ? 0x0400u : 0)); for (int i = 0; i < 20 && !Native.IsFloating(win); i++) Thread.Sleep(10); if (!Native.IsFloating(win)) { Cover(false); return; }
            // Windows lets a program raise only what belongs to the one in front, but anything may be put lower: so what is around the game starts on top and goes under it.
            Cover(true); if (Native.TaskbarCovers(around.Handle)) Native.Float(around.Handle); if (shown && Native.IsFloating(win) && !Above(win, around.Handle)) SetWindowPos(around.Handle, win, 0, 0, 0, 0, 0x0003 | Quiet);
        }
        // Puts up or takes away what is around the game, and waits for it.
        void Cover(bool on)
        {
            if (shown == on) return; var g = game; if (on && g == null) return; var done = new ManualResetEventSlim(); var hole = at; int mine = session;
            Post(() =>
            {
                try
                {
                    if (!on) { if (around != null) { around.Hide(); around.Run(false); } } else if (session == mine)
                    {
                        double d = Dpi(), s = Scale; if (around == null) around = new Surround(); around.Left = around.Top = 0; around.Width = ScreenW / d; around.Height = ScreenH / d; around.Dress(g, s / d, new Rect(hole.X / s, hole.Y / s, hole.Width / s, hole.Height / s), Hint()); around.Show(); around.Run(true);
                    }
                }
                finally { done.Set(); }
            });
            if (done.Wait(3000)) shown = on;
        }
        void Say2(string s) { if (Trace != null) Trace(s); }
        // From the overlay. True when the emulator has to do it itself, with this key.
        public bool Turn(Game g) { Frame(g.Platform, !Framed(g.Platform)); return own; }
    }
}
