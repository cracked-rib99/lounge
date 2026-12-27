using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Lounge
{
    // A see-through window over the running game: time, volume, Discord, and the way back or out. Nothing is put into the
    // game itself, so it shows over windowed and borderless games; one in exclusive full screen is minimised by Windows first.
    class Overlay : Window
    {
        class Row { public string Text; public Func<string> Value; public Action Run; public Action<int> Turn; }
        public Func<double> Scale; public Func<Act, UIElement> Glyph; public Func<bool> PadMode; public Func<string> Battery; public Action<bool> Mode; public Action Lounge, Gone; public bool Quiet;   // Quiet: never touch the real focus

        readonly Grid root = new Grid(); readonly Border shade = new Border(); readonly Grid box; readonly TranslateTransform slide = new TranslateTransform();
        readonly Image cover = new Image { MaxWidth = 150, MaxHeight = 196, Margin = new Thickness(0, 0, 28, 0), VerticalAlignment = VerticalAlignment.Center }; readonly StackPanel list = new StackPanel { Margin = new Thickness(0, 28, 0, 0) }, hints = new StackPanel { Orientation = Orientation.Horizontal };
        readonly TextBlock title = Ui.T("", 34, null, true), platform = Ui.T("", 23, Ui.Dim), played = Ui.T("", 23, Ui.Body), note = Ui.T("", 22, Ui.Body), battery = new TextBlock { FontFamily = Ui.Icons, FontSize = 25, Foreground = Ui.Body, Margin = new Thickness(0, 0, 24, 0), VerticalAlignment = VerticalAlignment.Center };
        readonly Clock clock = new Clock(); readonly DiscordPanel panel = new DiscordPanel(); readonly Runner runner; readonly DispatcherTimer watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        readonly List<Capsule> caps = new List<Capsule>(); List<Row> rows = new List<Row>(); int at; bool asking; string told; DateTime opened; Point mouse = new Point(-1, -1);
        Game game; long since; IntPtr me, behind; volatile bool open, had;

        public bool Open { get { return open; } }
        // Both are also asked by the pad thread. "had": the focus has arrived once.
        public bool Live { get { return open && (!had || Native.GetForegroundWindow() == me || panel.Live); } }
        public bool Pointing { get { return open && panel.Pointing; } }
        public FrameworkElement View { get { return root; } }             // for tests

        public Overlay(Runner runner)
        {
            this.runner = runner; Title = "Lounge overlay"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.Manual; UseLayoutRounding = true;
            shade.Background = new LinearGradientBrush(Color.FromArgb(215, 0, 0, 0), Color.FromArgb(90, 0, 0, 0), 0); shade.MouseLeftButtonUp += (s, e) => Resume(); root.Children.Add(shade);
            foreach (bool top in new[] { true, false }) root.Children.Add(Ui.Place(new Border { Height = 260, IsHitTestVisible = false, Background = new LinearGradientBrush(Color.FromArgb((byte)(top ? 150 : 0), 0, 0, 0), Color.FromArgb((byte)(top ? 0 : 170), 0, 0, 0), 90) }, 0, 0, 0, 0, HorizontalAlignment.Stretch, top ? VerticalAlignment.Top : VerticalAlignment.Bottom));   // so the clock and the hints read over a bright game

            title.TextWrapping = TextWrapping.Wrap; title.MaxHeight = 126; var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; platform.Margin = new Thickness(0, 6, 0, 0); played.Margin = new Thickness(0, 14, 0, 0); foreach (var t in new[] { title, platform, played }) words.Children.Add(t); played.TextWrapping = TextWrapping.Wrap;
            var head = new DockPanel { Margin = new Thickness(14, 0, 14, 0) }; DockPanel.SetDock(cover, Dock.Left); head.Children.Add(cover); head.Children.Add(words);
            note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(24, 20, 24, 0); var all = new StackPanel { Margin = new Thickness(36, 40, 36, 36) }; all.Children.Add(head); all.Children.Add(note); all.Children.Add(list);
            box = Ui.Panel(all, 38); ((Border)box.Children[1]).Background = Ui.Sheet; box.Width = 660; box.RenderTransform = slide; root.Children.Add(Ui.Place(box, 80, 0, 0, 0, HorizontalAlignment.Left, VerticalAlignment.Center));

            var right = new StackPanel { Orientation = Orientation.Horizontal, Height = 144 }; right.Children.Add(battery); right.Children.Add(clock); root.Children.Add(Ui.Place(right, 0, 0, 90, 0, HorizontalAlignment.Right));
            root.Children.Add(Ui.Place(hints, 0, 0, 90, 38, HorizontalAlignment.Right, VerticalAlignment.Bottom)); root.Children.Add(panel); Content = root;

            panel.Scale = () => Scale(); panel.Glyph = a => Glyph(a); panel.PadMode = () => PadMode(); panel.Say = Say; panel.Cover = on => { hints.Visibility = box.Visibility = on ? Visibility.Hidden : Visibility.Visible; };
            panel.Restored = w => Native.Under(w, behind); panel.ToFront = () => { if (open) { Native.Float(me); Native.Focus(me); } };
            SourceInitialized += (s, e) => me = new WindowInteropHelper(this).Handle;
            Closing += (s, e) => { e.Cancel = true; Resume(); };                              // Alt+F4 means back to the game; when Lounge itself exits, this is ignored
            PreviewKeyDown += OnKey; MouseWheel += (s, e) => { Mode(false); if (!panel.Open) Do(e.Delta > 0 ? Act.Up : Act.Down); };
            watch.Tick += (s, e) => Watch();
        }

        public void Show(Game g, long started)
        {
            if (open) return; open = true; had = false; game = g; since = started; behind = Native.GetForegroundWindow(); at = 0; panel.Quiet = Quiet; opened = DateTime.UtcNow; told = null; keys = Emulator.StateKeys(g.Platform); if (keys != null && keys.Why != null && !Emulator.CanSetUp(g.Platform)) keys = null;
            title.Text = g.Title; platform.Text = g.Platform; cover.Source = null; cover.Visibility = Visibility.Collapsed;
            if (g.Cover != null) Images.Load(g.Cover, () => open && game == g, p => { if (p == null) return; cover.Source = p; cover.Visibility = Visibility.Visible; });
            double s = Scale(); root.LayoutTransform = new ScaleTransform(s, s); Ui.Corners(box, 38); Say(""); Ask(0); Hint(); Tick();
            root.BeginAnimation(OpacityProperty, null); root.Opacity = 1; Ui.From(shade, OpacityProperty, 0, 1, 200); Ui.From(slide, TranslateTransform.XProperty, -760, 0, 320); Ui.From(clock, OpacityProperty, 0, 1, 260, 120); Ui.From(hints, OpacityProperty, 0, 1, 260, 160);
            ShowActivated = !Quiet; base.Show(); clock.Run(true); Sound.Ok(); if (!Quiet) { Native.Float(me); had = Native.Focus(me); if (!had) Store.Log("Overlay: Windows kept the focus on the game"); } watch.Start();
        }

        // Every way out. The focus moves first: hiding the window that has it would let Windows pick the next one.
        void Leave(Action to, bool fade = true)
        {
            if (!open) return; open = false; watch.Stop(); panel.Close(); if (to != null && !Quiet) to();
            Action gone = () => { if (open) return; Hide(); clock.Run(false); cover.Source = null; Gone(); };
            if (!fade || Ui.NoAnim) { gone(); return; }
            Ui.To(slide, TranslateTransform.XProperty, -760, 200); var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(170)); a.Completed += (s, e) => gone(); root.BeginAnimation(OpacityProperty, a);
        }
        public void Resume() { if (open) Sound.Back(); Leave(ToGame); }
        public void Dismiss() { Leave(null, false); }
        void ToLounge() { Leave(Lounge, false); }
        void ToGame()
        {
            // The window that was in front, if it is the game's; else whichever the game has.
            var g = runner.Current; if (g == null) return; Pause.Wake(); string path = behind == IntPtr.Zero ? "" : Native.PathOf(Native.PidOf(behind));
            if (path != "" && g.Dirs.Any(d => Runner.Under(path, d))) Native.Focus(behind); else runner.Resume();
        }

        void Watch()
        {
            if (told == null && (DateTime.UtcNow - opened).TotalMilliseconds > 200) { told = ""; if (!game.State.NoPause && !Pause.On) Pause.Freeze(game); }      // the game first gets a moment to notice it lost the focus
            if (told != null && told != Pause.On + Pause.Why) { told = Pause.On + Pause.Why; Fill(); }
            Tick(); if (Quiet) return; var now = Native.GetForegroundWindow(); if (now == me || panel.Live) { had = true; return; }
            if (!had || now == IntPtr.Zero || panel.Open && !panel.Held) return;                // Held: Discord is still starting otherwise
            Leave(null);                                                                      // switched to something else
        }
        void Tick()
        {
            clock.Refresh(); battery.Text = Battery(); long m = Math.Max(0, (DateTimeOffset.UtcNow.ToUnixTimeSeconds() - since - Pause.Seconds) / 60);
            string now = Pause.On ? "Paused" + (m < 1 ? "" : " after " + (m < 60 ? m + " min" : m / 60 + " h " + m % 60 + " min")) : m < 1 ? "Just started" : "Playing for " + (m < 60 ? m + " min" : m / 60 + " h " + m % 60 + " min"), before = game.Minutes > 0 ? Ui.Hours(game) + " before" : null; played.Text = before == null ? now : now + "\n" + before;
        }
        void Say(string s) { note.Text = s; note.Visibility = s == "" ? Visibility.Collapsed : Visibility.Visible; }

        Emulator.Keys keys; int last;
        bool Front() { string path = Native.PathOf(Native.PidOf(Native.GetForegroundWindow())); return path != "" && game.Dirs.Any(d => Runner.Under(path, d)); }
        // The emulator does the work: back to the game, then its own keys.
        void State(bool save) { var k = save ? keys.Save : keys.Load; Leave(ToGame); if (!Quiet) System.Threading.Tasks.Task.Run(() => { if (!Emulator.Press(k, Front)) Store.Log("Save state: the game was not in front"); }); }
        async void Picture()
        {
            // The overlay steps aside for the picture. A paused game still shows its last frame.
            Say(""); root.BeginAnimation(OpacityProperty, null); root.Opacity = 0; await System.Threading.Tasks.Task.Delay(160); System.Windows.Media.Imaging.BitmapSource b = null; try { b = Shots.Grab(); } catch (Exception e) { Store.Log("Picture: " + e.Message); }
            Ui.From(root, OpacityProperty, 0, 1, 260); if (b == null) { Say("The picture could not be taken."); return; } string title = game.Title;
            try { await System.Threading.Tasks.Task.Run(() => Shots.Save(b, title)); Say("Picture saved. It is under Extras in Lounge."); } catch (Exception e) { Store.Log("Picture: " + e.Message); Say("The picture could not be saved."); }
        }
        void Return() { Ask(0); at = Math.Min(last, rows.Count - 1); Light(); }

        // 0: the menu, 1: quitting, 2: loading a state
        void Ask(int page)
        {
            if (page != 0) last = at; asking = page != 0; at = 0; Say(page == 1 ? "Quit " + game.Title + "? Anything not saved will be lost." : page == 2 ? "Load the saved state? What you did since then is lost." : "");
            rows = page == 2 ? new List<Row> { new Row { Text = "Cancel", Run = Return }, new Row { Text = "Load state", Run = () => State(false) } } : page == 1 ? new List<Row> { new Row { Text = "Cancel", Run = Return }, new Row { Text = "Quit", Run = Quit }, new Row { Text = "Force quit", Value = () => "If it is stuck", Run = () => { bool did = runner.Quit(true); if (did) ToLounge(); else Say("It could not be closed."); } } }
                : new List<Row> {
                    new Row { Text = "Resume game", Run = Resume },
                    new Row { Text = "Volume", Value = () => { int v = Volume.Level; return v < 0 ? "No sound device" : Volume.Muted ? "Muted" : "◄  " + v + "%  ►"; }, Run = () => { Volume.Muted = !Volume.Muted; Fill(); }, Turn = d => { Volume.Muted = false; Volume.Level = Math.Max(0, Math.Min(100, (int)Math.Round(Volume.Level / 5.0) * 5 + d * 5)); Fill(); } },
                    new Row { Text = "Pause game", Value = () => game.State.NoPause ? "Off" : Pause.Why ?? "On", Run = () => { game.State.NoPause = !game.State.NoPause; Store.SaveStates(); if (game.State.NoPause) Pause.Wake(); else Pause.Freeze(game); Fill(); Tick(); } },
                    new Row { Text = "Discord", Value = () => PadMode() ? "View" : "F5", Run = OpenDiscord },
                    new Row { Text = "Go to Lounge", Value = () => Pause.On ? "Game stays paused" : "Game keeps running", Run = ToLounge },
                    new Row { Text = "Quit game", Run = () => Ask(1) } };
            if (page == 0) { rows.Insert(1, new Row { Text = "Take a picture", Run = Picture }); if (keys != null && keys.Why == null) { rows.Insert(1, new Row { Text = "Save state", Run = () => State(true) }); rows.Insert(2, new Row { Text = "Load state", Run = () => Ask(2) }); } else if (keys != null) rows.Insert(1, new Row { Text = "Save states", Value = () => "Off", Run = () => Say("Turn them on in Lounge: open Systems, pick " + game.Platform + " and press " + (PadMode() ? "Y" : "O") + ".") }); }
            list.Children.Clear(); caps.Clear();
            for (int i = 0; i < rows.Count; i++)
            {
                int n = i; var c = new Capsule(62, 28, true); caps.Add(c); list.Children.Add(c); Ui.SlideIn(c, -50, 220, (page != 0 ? 0 : 120) + i * 25);
                c.MouseMove += (s, e) => { if (Moved(e) && at != n) { at = n; Light(); } }; c.MouseLeftButtonUp += (s, e) => { e.Handled = true; at = n; Choose(); };
            }
            Fill(); Light();
        }
        void Quit()
        {
            // The game may ask about saving, so it is brought forward to be answered.
            if (runner.Quit(false)) Leave(ToGame); else Say(game.Title + " has no window to close. Try Force quit.");
        }
        void OpenDiscord() { Say(""); if (Quiet && DiscordPanel.App == null) return; panel.Show(me); }
        void Fill() { for (int i = 0; i < rows.Count; i++) caps[i].Set(rows[i].Text, rows[i].Value == null ? null : rows[i].Value()); }
        void Light() { for (int i = 0; i < caps.Count; i++) caps[i].Light(i == at); }
        void Choose() { Light(); Sound.Ok(); rows[at].Run(); }

        public void Do(Act a)
        {
            if (!open) return; if (panel.Open) { panel.Do(a); return; }
            if (a == Act.Up || a == Act.Down) { at = (at + (a == Act.Up ? rows.Count - 1 : 1)) % rows.Count; Sound.Move(); Light(); }
            else if (a == Act.Left || a == Act.Right) { var turn = rows.FirstOrDefault(r => r.Turn != null); if (turn != null) { turn.Turn(a == Act.Left ? -1 : 1); Sound.Move(); } }     // the volume, from any line
            else if (a == Act.Accept) Choose();
            else if (a == Act.Back && asking) { Sound.Back(); Return(); }
            else if (a == Act.Back || a == Act.Menu) Resume();
            else if (a == Act.Discord) { Sound.Ok(); OpenDiscord(); }
        }
        public void Hint()
        {
            if (panel.Open) panel.Hint(); if (caps.Count > 0) Fill(); hints.Children.Clear();
            foreach (var h in new[] { "Accept|Select", "Left+Right|Volume", "Discord|Discord", "Back|Resume" })
            {
                var p = h.Split('|'); foreach (var a in p[0].Split('+')) hints.Children.Add(Glyph((Act)Enum.Parse(typeof(Act), a)));
                var t = Ui.T(p[1], 22, Brushes.White); t.Margin = new Thickness(6, 0, 30, 0); t.VerticalAlignment = VerticalAlignment.Center; hints.Children.Add(t);
            }
        }
        bool Moved(MouseEventArgs e) { var p = e.GetPosition(this); bool did = mouse.X >= 0 && (p - mouse).Length > 1; mouse = p; if (did) Mode(false); return did; }
        void OnKey(object s, KeyEventArgs e)
        {
            Act a; switch (e.Key)
            {
                case Key.Up: a = Act.Up; break; case Key.Down: a = Act.Down; break; case Key.Left: a = Act.Left; break; case Key.Right: a = Act.Right; break;
                case Key.Enter: a = Act.Accept; break; case Key.Escape: case Key.Back: a = Act.Back; break; case Key.F1: a = Act.Menu; break; case Key.F5: a = Act.Discord; break; default: return;
            }
            e.Handled = true; if (e.IsRepeat && a > Act.Right) return; Mode(false); Do(a);
        }
    }

    // The volume of the sound device Windows is using now.
    static class Volume
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Finder { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IFinder { void Skip(); [PreserveSig] int Default(int flow, int role, out IDevice d); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDevice { [PreserveSig] int Activate(ref Guid id, int context, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IVolume
        {
            void S1(); void S2(); void S3(); void S4(); [PreserveSig] int SetLevel(float v, IntPtr who); void S6(); [PreserveSig] int GetLevel(out float v); void S8(); void S9(); void S10(); void S11();
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool on, IntPtr who); [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool on);
        }
        public static bool Pretend; static int level = 60; static bool muted;      // tests leave the real volume alone
        // Asked for afresh each time, as headphones come and go.
        static T With<T>(Func<IVolume, T> f, T none)
        {
            object finder = null, o = null; IDevice d = null;
            try { finder = new Finder(); if (((IFinder)finder).Default(0, 1, out d) != 0) return none; var id = typeof(IVolume).GUID; return d.Activate(ref id, 23, IntPtr.Zero, out o) != 0 ? none : f((IVolume)o); }
            catch (Exception e) { Store.Log("Volume: " + e.Message); return none; }
            finally { foreach (var x in new[] { o, d, finder }) if (x != null) Marshal.ReleaseComObject(x); }
        }
        public static int Level    // 0 to 100, or -1 without a device
        {
            get { return Pretend ? level : With(v => { float x; return v.GetLevel(out x) == 0 ? (int)Math.Round(x * 100) : -1; }, -1); }
            set { if (Pretend) level = value; else With(v => v.SetLevel(value / 100f, IntPtr.Zero), 0); }
        }
        public static bool Muted
        {
            get { return Pretend ? muted : With(v => { bool x; return v.GetMute(out x) == 0 && x; }, false); }
            set { if (Pretend) muted = value; else With(v => v.SetMute(value, IntPtr.Zero), 0); }
        }
    }
}
