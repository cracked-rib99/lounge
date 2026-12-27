using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Lounge
{
    // The user's own Discord app, held in a frame inside Lounge. Its window is only moved and focused, never read;
    // closing the panel puts it back as it was.
    class DiscordPanel : Grid
    {
        public static string App = "Discord";                     // process name; tests use a stand-in, or null for none
        public Func<double> Scale; public Func<Act, UIElement> Glyph; public Action ToFront; public Action<IntPtr> Restored; public Action<bool> Cover; public Action<string> Say; public Action<Act> Press; public Func<bool> PadMode; public bool Quiet;
        readonly Border frame = new Border { BorderThickness = new Thickness(3), CornerRadius = new CornerRadius(14), BorderBrush = Ui.Edge, Background = Ui.B(255, 6, 18, 0) };
        readonly TextBlock head = Ui.Head("Discord", 38), status = Ui.T("", 28, Ui.Body); readonly StackPanel hints = new StackPanel { Orientation = Orientation.Horizontal };
        readonly DispatcherTimer watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        IntPtr w, me; HwndSource source; Native.Placement was; bool hidden, floating, wasFloating; public KeyBoard Keys; volatile bool open, typing; volatile int pid;
        const double Side = 90, TopGap = 92, BottomGap = 96, KeysHigh = 384; const int HotKey = 0x4C44;

        public bool Open { get { return open; } }
        public bool Held { get { return w != IntPtr.Zero; } }     // Discord's window is in the frame
        public bool Live { get { int p = pid; return open && p != 0 && Native.PidOf(Native.GetForegroundWindow()) == p; } }     // Discord has the focus; also asked by the pad thread
        public bool Pointing { get { return !typing && Live; } }

        public DiscordPanel()
        {
            Visibility = Visibility.Collapsed; Background = Ui.Shade; MouseLeftButtonDown += (s, e) => { e.Handled = true; Close(); };
            status.HorizontalAlignment = HorizontalAlignment.Center; status.VerticalAlignment = VerticalAlignment.Center; frame.Child = status; Children.Add(Ui.Place(frame, Side, TopGap, Side, BottomGap, HorizontalAlignment.Stretch, VerticalAlignment.Stretch));
            Children.Add(Ui.Place(head, Side + 6, 28, 0, 0, HorizontalAlignment.Left)); Children.Add(Ui.Place(hints, 0, 0, Side, 34, HorizontalAlignment.Right, VerticalAlignment.Bottom));
            watch.Tick += (s, e) => { if (w != IntPtr.Zero && !Native.IsShown(w)) { Close(false); Say("Discord was closed or minimised"); } else Stack(); };
        }

        public async void Show(IntPtr lounge)
        {
            if (open) return; open = true; typing = false; w = IntPtr.Zero; pid = 0; hidden = false; me = lounge; status.Text = "Starting Discord"; Visibility = Visibility.Visible; Cover(true); Ui.From(this, OpacityProperty, 0, 1, 180); Hint(); UpdateLayout();
            if (source == null) { source = HwndSource.FromHwnd(me); source.AddHook(Hook); } if (!Quiet) Native.RegisterHotKey(me, HotKey, 0, 0x74);       // F5 also works while Discord has the keyboard
            IntPtr found = Find();
            if (found == IntPtr.Zero)
            {
                hidden = true;                                    // not started, or in the tray: the link makes Discord show its window
                if (App == "Discord") try { Process.Start("discord://"); } catch (Exception e) { Store.Log("Discord: " + e.Message); Close(); Say("Discord does not seem to be installed"); return; }
                for (int i = 0; i < 100 && open && found == IntPtr.Zero; i++) { await Task.Delay(300); found = Find(); }
                if (!open) return; if (found == IntPtr.Zero) { Close(); Say("Discord did not open its window"); return; } await Task.Delay(500); if (!open) return;
            }
            was = Native.Placement.Of(found); wasFloating = Native.IsFloating(found); w = found; pid = Native.PidOf(w); Fit(); watch.Start(); Raise(); if (PadMode()) { var r = Area(); Native.SetCursorPos((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2); }
            await Task.Delay(350); if (open && w == found) { Fit(); status.Text = ""; }             // again, as a window being restored can put itself back
        }
        static IntPtr Find()
        {
            if (App == null) return IntPtr.Zero; var ids = Process.GetProcessesByName(App).Select(p => { int i = p.Id; p.Dispose(); return i; }).ToList();
            return Native.WindowsOf(ids).FirstOrDefault(Native.IsMainWindow);          // the resizable one: not the updater, not the overlay
        }
        Int32Rect Bounds()
        {
            var a = frame.PointToScreen(new Point(6, 6)); double cut = typing ? KeysHigh + 10 : 0; var b = frame.PointToScreen(new Point(frame.ActualWidth - 6, frame.ActualHeight - 6 - cut));
            return new Int32Rect((int)a.X, (int)a.Y, (int)(b.X - a.X), (int)(b.Y - a.Y));
        }
        Native.Rect Area() { return Native.Rect.Of(w); }
        void Fit() { var r = Bounds(); Native.Put(w, r.X, r.Y, r.Width, r.Height); }
        public void Raise() { if (open && w != IntPtr.Zero && !Quiet) { Native.Focus(w); Stack(); } }
        // Lounge, Discord and the keyboard stay above the taskbar while one of them is in use, and drop behind as soon as another app is.
        void Stack()
        {
            if (Quiet || w == IntPtr.Zero) return; IntPtr now = Native.GetForegroundWindow(); bool mine = now == me || Live;
            if (mine && (!floating || Native.TaskbarCovers(me))) { floating = true; Native.Float(me); Native.Float(w); if (Keys != null) Native.Float(new WindowInteropHelper(Keys).Handle); }
            else if (!mine && floating && now != IntPtr.Zero) { Sink(); Native.Under(w, now); Native.Under(me, w); if (!Native.TaskbarCovers(me)) Native.ShowTaskbar(); }
        }
        void Sink() { if (!floating) return; floating = false; Native.Sink(me); if (!wasFloating) Native.Sink(w); }

        public void Close(bool back = true)
        {
            if (!open) return; open = false; watch.Stop(); HideKeys(); Native.UnregisterHotKey(me, HotKey); Visibility = Visibility.Collapsed; Cover(false);
            Sink(); if (back && w != IntPtr.Zero) { was.Restore(w, hidden); if (Restored != null) Restored(w); } w = IntPtr.Zero; pid = 0; if (!Quiet) ToFront();
        }
        IntPtr Hook(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled) { if (msg == 0x312 && wp.ToInt32() == HotKey) { handled = true; Close(); } return IntPtr.Zero; }

        public void Do(Act a)
        {
            if (typing) { if (a == Act.Back || a == Act.Options) { Sound.Back(); HideKeys(); Fit(); Hint(); } else if (a == Act.Discord) Close(); else Keys.Do(a); return; }
            if (a == Act.Back || a == Act.Discord || a == Act.Menu) { Sound.Back(); Close(); }
            else if (a == Act.Options && w != IntPtr.Zero) ShowKeys();
        }
        void ShowKeys()
        {
            typing = true; Fit(); Hint(); double s = Scale(); var at = frame.TranslatePoint(new Point(0, frame.ActualHeight - KeysHigh), Window.GetWindow(this)); var host = Window.GetWindow(this);
            Keys = new KeyBoard(s, () => Live, () => { HideKeys(); Fit(); Hint(); }) { Left = host.Left + at.X + (frame.ActualWidth * s - KeyBoard.Wide * s) / 2, Top = host.Top + at.Y }; Keys.Show(); Raise();
        }
        void HideKeys() { typing = false; if (Keys != null) { Keys.Close(); Keys = null; } }

        public void Hint()
        {
            hints.Children.Clear();
            foreach (var h in !PadMode() ? new[] { "Discord|Close, or click outside" } : typing ? new[] { "Accept|Type", "Fav|Delete", "Menu|Send", "Back|Hide keyboard" } : new[] { "Accept|Click", "Fav|Right-click", "Options|Keyboard", "PrevTab+NextTab|Channel", "PrevFilter+NextFilter|Server", "Spin|Scroll", "Back|Close" })
            {
                var p = h.Split('|'); foreach (var a in p[0].Split('+')) hints.Children.Add(Glyph((Act)Enum.Parse(typeof(Act), a)));
                var t = Ui.T(p[1], 22, Ui.Body); t.Margin = new Thickness(6, 0, 28, 0); t.VerticalAlignment = VerticalAlignment.Center; hints.Children.Add(t);
            }
        }
    }

    // On-screen keys that type into whatever window has the focus, without taking it.
    class KeyBoard : Window
    {
        const string Low = "1234567890qwertyuiopasdfghjkl'zxcvbnm,.?", High = "!@#$%&*()-QWERTYUIOPASDFGHJKL\"ZXCVBNM;:/";
        static readonly string[] Last = { "Shift", "Space", "Delete", "Send", "Hide" }; static readonly int[] Span = { 2, 3, 2, 2, 1 }; public const double Wide = 1130;
        readonly List<Border> keys = new List<Border>(); int at = 14; bool shift; readonly Func<bool> ready; readonly Action hide;

        public KeyBoard(double scale, Func<bool> ready, Action hide)
        {
            this.ready = ready; this.hide = hide; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowActivated = false; ShowInTaskbar = false; SizeToContent = SizeToContent.WidthAndHeight; Title = "Lounge keyboard";
            var c = new Canvas { Width = Wide - 50, Height = 332, Margin = new Thickness(25, 22, 25, 22) };
            for (int i = 0; i < 45; i++)
            {
                int n = i; bool big = i >= 40; double x = big ? Span.Take(i - 40).Sum() : i % 10; int wide = big ? Span[i - 40] : 1;
                var t = Ui.T("", big ? 22 : 27, null, true); t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center;
                var b = new Border { Width = wide * 108 - 8, Height = 60, CornerRadius = new CornerRadius(30), BorderThickness = new Thickness(2), BorderBrush = Ui.Rim, Child = t, Cursor = Cursors.Hand }; b.MouseLeftButtonUp += (s, e) => { at = n; Hit(); };
                keys.Add(b); c.Children.Add(Ui.At(b, x * 108, i / 10 * 68 + (big ? 0 : 0)));
            }
            var p = Ui.Panel(c); p.LayoutTransform = new ScaleTransform(scale, scale); Content = p; Paint();
            SourceInitialized += (s, e) => Native.NeverActivate(new WindowInteropHelper(this).Handle);
        }
        void Paint()
        {
            for (int i = 0; i < 45; i++) { var t = (TextBlock)keys[i].Child; bool on = i == at || i == 40 && shift; t.Text = i < 40 ? (shift ? High : Low)[i].ToString() : Last[i - 40]; keys[i].Background = on ? Ui.Lit : Ui.Glass; t.Foreground = on ? Ui.Ink : Ui.Body; }
        }
        void Hit()
        {
            Sound.Move(); if (at == 40) { shift = !shift; Paint(); return; } if (at == 44) { hide(); return; }
            if (!ready()) { Paint(); return; }                     // never type into some other window
            if (at < 40) { Native.Type((shift ? High : Low)[at]); shift = false; } else if (at == 41) Native.Type(' '); else if (at == 42) Native.Key(8); else Native.Key(13);
            Paint();
        }
        public void Do(Act a)
        {
            int k = at, col = k < 40 ? k % 10 : Span.Take(k - 40).Sum();
            if (a == Act.Accept) { Hit(); return; } if (a == Act.Fav || a == Act.Menu) { int keep = at; at = a == Act.Fav ? 42 : 43; Hit(); at = keep; Paint(); return; } if (a == Act.PrevFilter || a == Act.NextFilter) { shift = !shift; Paint(); return; }
            if (a == Act.Left) k = k == 40 ? 44 : k < 40 && col == 0 ? k + 9 : k - 1; else if (a == Act.Right) k = k == 44 ? 40 : k < 40 && col == 9 ? k - 9 : k + 1;
            else if (a == Act.Up) k = k >= 40 ? 30 + col : k >= 10 ? k - 10 : Under(col); else if (a == Act.Down) k = k >= 40 ? col : k < 30 ? k + 10 : Under(col); else return;
            if (k != at) { at = k; Sound.Move(); Paint(); }
        }
        static int Under(int col) { int i = 0, x = 0; while (x + Span[i] <= col) x += Span[i++]; return 40 + i; }
    }

    // Turns a controller into a mouse while the panel shows Discord. Runs on the pad thread.
    public class Pointer
    {
        double fx, fy, wheel; bool left;
        public void Step(float lx, float ly, float wy, uint held, uint down, double seconds)
        {
            double speed = Native.ScreenHeight * 1.15 * seconds * Math.Sqrt(lx * lx + ly * ly); fx += lx * speed; fy -= ly * speed; int dx = (int)fx, dy = (int)fy; fx -= dx; fy -= dy; if (dx != 0 || dy != 0) Native.MoveBy(dx, dy);
            wheel += wy * Math.Abs(wy) * 2600 * seconds; if (wy == 0) wheel = 0; if (Math.Abs(wheel) >= 24) { Native.Mouse(0x800, (int)wheel); wheel -= (int)wheel; }
            if ((down & 0x1000) != 0) { left = true; Native.Mouse(2, 0); } if (left && (held & 0x1000) == 0) Release();
            if ((down & 0x4000) != 0) { Native.Mouse(8, 0); Native.Mouse(0x10, 0); } if ((down & 0x10) != 0) Native.Key(13);
            if ((down & 1) != 0) Native.Key(0x26); if ((down & 2) != 0) Native.Key(0x28); if ((down & 4) != 0) Native.Key(0x25); if ((down & 8) != 0) Native.Key(0x27);
            if ((down & 0x100) != 0) Native.Key(0x26, 0x12); if ((down & 0x200) != 0) Native.Key(0x28, 0x12);                  // Discord's own shortcuts: Alt + arrows for channels
            if ((down & 0x10000) != 0) Native.Key(0x26, 0x11, 0x12); if ((down & 0x20000) != 0) Native.Key(0x28, 0x11, 0x12);  // Ctrl + Alt + arrows for servers
        }
        public void Release() { if (left) { left = false; Native.Mouse(4, 0); } }
    }
}
