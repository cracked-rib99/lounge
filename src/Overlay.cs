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
        class Row { public string Text; public Func<string> Value; public Action Run; public Action<int> Turn; public int Mark = -1; }
        public Func<double> Scale; public Func<Act, UIElement> Glyph; public Func<bool> PadMode; public Func<string> Battery; public Action<bool> Mode; public Action Lounge, Gone; public bool Quiet;   // Quiet: never touch the real focus

        readonly Grid root = new Grid(); readonly Border shade = new Border(); readonly Grid box; readonly TranslateTransform slide = new TranslateTransform();
        readonly Image cover = new Image { MaxWidth = 150, MaxHeight = 196, Margin = new Thickness(0, 0, 28, 0), VerticalAlignment = VerticalAlignment.Center }; const double Tall = 880, Line = 56; readonly ScrollViewer view = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Margin = new Thickness(-28, 24, -28, 0) }; readonly StackPanel list = new StackPanel { Margin = new Thickness(28, 4, 28, 4) }, hints = new StackPanel { Orientation = Orientation.Horizontal };
        readonly TextBlock title = Ui.T("", 34, null, true), platform = Ui.T("", 23, Ui.Dim), played = Ui.T("", 23, Ui.Body), note = Ui.T("", 22, Ui.Body), battery = new TextBlock { FontFamily = Ui.Icons, FontSize = 25, Foreground = Ui.Body, Margin = new Thickness(0, 0, 24, 0), VerticalAlignment = VerticalAlignment.Center };
        readonly Clock clock = new Clock(); readonly DiscordPanel panel = new DiscordPanel(); readonly Runner runner; readonly DispatcherTimer watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        readonly List<Capsule> caps = new List<Capsule>(); List<Row> rows = new List<Row>(); int at; bool asking; string told; DateTime opened; Point mouse = new Point(-1, -1);
        // The console's own backdrop: whole behind the menu, thinning out towards the game.
        readonly Grid wash = new Grid { IsHitTestVisible = false, ClipToBounds = true, OpacityMask = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Color.FromArgb(250, 0, 0, 0), 0), new GradientStop(Color.FromArgb(240, 0, 0, 0), .4), new GradientStop(Color.FromArgb(120, 0, 0, 0), .58), new GradientStop(Color.FromArgb(0, 0, 0, 0), .84) }, new Point(0, 0), new Point(1, 0)) };
        readonly Image far = new Image { Stretch = Stretch.UniformToFill }, near = new Image { Stretch = Stretch.UniformToFill }, badge = new Image { Width = 158, Height = 158, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -58, -58, 0), IsHitTestVisible = false }; readonly TranslateTransform drift = new TranslateTransform(); readonly RotateTransform turn = new RotateTransform(); readonly ScaleTransform grow = new ScaleTransform();
        readonly PadCard pad = new PadCard { MaxWidth = 960, Visibility = Visibility.Collapsed };      // the controller, beside its settings
        Game game; long since; IntPtr me, behind; volatile bool open, had;

        public bool Open { get { return open; } }
        // Both are also asked by the pad thread. "had": the focus has arrived once.
        public bool Live { get { return open && (!had || Native.GetForegroundWindow() == me || panel.Live); } }
        public bool Pointing { get { return open && panel.Pointing; } }
        public FrameworkElement View { get { return root; } }             // for tests

        public Overlay(Runner runner)
        {
            this.runner = runner; Title = "Lounge overlay"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.Manual; UseLayoutRounding = true;
            shade.Background = new SolidColorBrush(Color.FromArgb(105, 0, 0, 0)); shade.MouseLeftButtonUp += (s, e) => Resume(); root.Children.Add(shade); near.RenderTransform = drift; wash.Children.Add(far); wash.Children.Add(near); root.Children.Add(wash); badge.RenderTransformOrigin = new Point(.5, .5); badge.RenderTransform = new TransformGroup { Children = { grow, turn } };
            foreach (bool top in new[] { true, false }) root.Children.Add(Ui.Place(new Border { Height = 260, IsHitTestVisible = false, Background = new LinearGradientBrush(Color.FromArgb((byte)(top ? 150 : 0), 0, 0, 0), Color.FromArgb((byte)(top ? 0 : 170), 0, 0, 0), 90) }, 0, 0, 0, 0, HorizontalAlignment.Stretch, top ? VerticalAlignment.Top : VerticalAlignment.Bottom));   // so the clock and the hints read over a bright game

            title.TextWrapping = TextWrapping.Wrap; title.MaxHeight = 126; var words = new StackPanel { Margin = new Thickness(0, 0, 66, 0), VerticalAlignment = VerticalAlignment.Center }; platform.Margin = new Thickness(0, 6, 0, 0); played.Margin = new Thickness(0, 14, 0, 0); foreach (var t in new[] { title, platform, played }) words.Children.Add(t); played.TextWrapping = TextWrapping.Wrap;
            var head = new DockPanel { Margin = new Thickness(14, 0, 14, 0) }; DockPanel.SetDock(cover, Dock.Left); head.Children.Add(cover); head.Children.Add(words);
            note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(24, 20, 24, 0); var all = new DockPanel { Margin = new Thickness(36, 40, 36, 36) }; DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(note, Dock.Top); all.Children.Add(head); all.Children.Add(note); all.Children.Add(view); view.Content = list; view.ScrollChanged += (s, e) => Edges(); view.PreviewMouseWheel += (s, e) => { e.Handled = true; Mode(false); if (!panel.Open) Do(e.Delta > 0 ? Act.Up : Act.Down); };
            box = Ui.Panel(all, 38); ((Border)box.Children[1]).Background = Ui.Sheet; box.Width = 660; box.RenderTransform = slide; box.Children.Add(badge); root.Children.Add(Ui.Place(box, 80, 0, 0, 0, HorizontalAlignment.Left, VerticalAlignment.Center));
            // The same size on every page and for every console; a longer list scrolls. 66 is what the badge needs over the box.
            box.Height = Tall; root.SizeChanged += (s, e) => box.Height = Math.Min(Tall, Math.Max(400, root.ActualHeight - 132));

            root.Children.Add(Ui.Place(pad, 830, 0, 90, 0, HorizontalAlignment.Stretch, VerticalAlignment.Center));

            var right = new StackPanel { Orientation = Orientation.Horizontal, Height = 144 }; right.Children.Add(battery); right.Children.Add(clock); root.Children.Add(Ui.Place(right, 0, 0, 90, 0, HorizontalAlignment.Right));
            root.Children.Add(Ui.Place(hints, 0, 0, 90, Ui.HintsUp, HorizontalAlignment.Right, VerticalAlignment.Bottom)); root.Children.Add(panel); Content = root;

            panel.Scale = () => Scale(); panel.Glyph = a => Glyph(a); panel.PadMode = () => PadMode(); panel.Say = Say; panel.Cover = on => { hints.Visibility = box.Visibility = on ? Visibility.Hidden : Visibility.Visible; pad.Opacity = on ? 0 : 1; };
            panel.Restored = w => Native.Under(w, behind); panel.ToFront = () => { if (open) { Native.Float(me); Native.Focus(me); } };
            SourceInitialized += (s, e) => { me = new WindowInteropHelper(this).Handle; Native.Still(me); };
            Closing += (s, e) => { e.Cancel = true; Resume(); };                              // Alt+F4 means back to the game; when Lounge itself exits, this is ignored
            PreviewKeyDown += OnKey; MouseWheel += (s, e) => { Mode(false); if (!panel.Open) Do(e.Delta > 0 ? Act.Up : Act.Down); };
            watch.Tick += (s, e) => Watch();
        }

        public void Show(Game g, long started)
        {
            if (open) return; open = true; had = false; root.Background = null; game = g; since = started; behind = Steam.Before(Native.GetForegroundWindow()); at = 0; panel.Quiet = Quiet; opened = DateTime.UtcNow; told = null; kit = Emulator.KitOf(g.Platform); steam = MainWindow.InGoals(g) ?? SteamMedals.Of(g) ?? Retro.Of(g);
            cover.Source = null; talks = Mixer.Runs(DiscordPanel.App); Hear();
            if (g.Cover != null) Images.Load(g.Cover, () => open && game == g, p => { if (p == null) return; cover.Source = p; Head(); });
            Dress(Look.For(g.Platform)); double s = Scale(); root.LayoutTransform = new ScaleTransform(s, s); Ui.Corners(box, 38); pad.Corners(); Say(""); Ask(0); Tick();
            root.BeginAnimation(OpacityProperty, null); root.Opacity = 1; Ui.From(shade, OpacityProperty, 0, 1, 200); Ui.From(slide, TranslateTransform.XProperty, -760, 0, 320); Ui.From(clock, OpacityProperty, 0, 1, 260, 120); Ui.From(hints, OpacityProperty, 0, 1, 260, 160);
            ShowActivated = !Quiet; base.Show(); clock.Run(true); Sound.Ok(); if (!Quiet) { Native.Float(me); had = Native.Focus(me); if (!had) Store.Log("Overlay: Windows kept the focus on the game"); } watch.Start();
        }

        void Dress(Look l)
        {
            var art = l.Layers(); far.Source = art[0]; near.Source = l == Look.Xbox ? Backdrop.Cells : art[1]; badge.Source = l.Face(); pixel = l.Pixel;
            title.FontFamily = platform.FontFamily = new FontFamily(l.Font); title.FontStyle = platform.FontStyle = l.Slant ? FontStyles.Oblique : FontStyles.Normal; platform.Foreground = Ui.Body;
            Ui.From(wash, OpacityProperty, 0, 1, 260); Ui.From(drift, TranslateTransform.XProperty, -90, 0, 700); Ui.From(turn, RotateTransform.AngleProperty, -140, 0, 560, 120); foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.From(grow, p, 0, 1, 460, 120);
        }
        bool pixel;

        // Every way out. The focus moves first: hiding the window that has it would let Windows pick the next one.
        void Leave(Action to, bool fade = true)
        {
            if (!open) return; open = false; watch.Stop(); Listen(null); panel.Close(); if (to != null && !Quiet) to();
            Action gone = () => { if (open) return; Hide(); clock.Run(false); cover.Source = far.Source = near.Source = null; Gone(); };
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
            if (page == 8 && DateTime.UtcNow > until) Return(); if (page == 0 && ++beat % 6 == 0 && DateTime.UtcNow > spoke) Hear();          // a call may start while the menu is open
            if (told == null && (DateTime.UtcNow - opened).TotalMilliseconds > 200) { told = ""; if (!game.State.NoPause && !Pause.On) Pause.Freeze(game); }      // the game first gets a moment to notice it lost the focus
            if (told != null && told != Pause.On + Pause.Why) { told = Pause.On + Pause.Why; Fill(); }
            if (Native.IsAway(behind) && root.Background == null) root.Background = Brushes.Black;       // a game that put itself away leaves whatever was behind it
            Tick(); if (Quiet) return; var now = Native.GetForegroundWindow(); if (now == me || panel.Live) { had = true; return; } if (Steam.Took(now)) return;        // it is put away and the focus comes back
            if (!had || now == IntPtr.Zero || panel.Open && !panel.Held) return;                // Held: Discord is still starting otherwise
            Leave(null);                                                                      // switched to something else
        }
        void Tick()
        {
            clock.Refresh(); battery.Text = Battery(); long m = Math.Max(0, (DateTimeOffset.UtcNow.ToUnixTimeSeconds() - since - Pause.Seconds) / 60);
            string now = Pause.On ? "Paused" + (m < 1 ? "" : " after " + (m < 60 ? m + " min" : m / 60 + " h " + m % 60 + " min")) : m < 1 ? "Just started" : "Playing for " + (m < 60 ? m + " min" : m / 60 + " h " + m % 60 + " min"), before = game.Minutes > 0 ? Ui.Hours(game) + " before" : null; played.Text = before == null ? now : now + "\n" + before;
        }
        public void Tell(string s) { Say(s + "."); }
        void Say(string s) { note.Text = s; note.Visibility = s == "" ? Visibility.Collapsed : Visibility.Visible; }

        public void Regain() { if (open && !Quiet) { Native.Float(me); Native.Focus(me); } }
        public Func<Game, bool> Flip; public Func<Rect> Crop = () => Rect.Empty;        // Flip: true when the emulator switches the picture with its own key, Alt + Enter
        void Turn() { if (Flip(game)) Press(new[] { new[] { 13, 18 } }); else Leave(ToGame); }
        public Func<Game, List<Medal>> Trophies; SteamGame steam;
        Emulator.Kit kit; int last;
        bool Front() { string path = Native.PathOf(Native.PidOf(Native.GetForegroundWindow())); return path != "" && game.Dirs.Any(d => Runner.Under(path, d)); }
        // The emulator does the work: back to the game, then its own keys.
        void Press(int[][] keys, Action done = null)
        {
            var g = game; Leave(ToGame); if (Quiet) return;
            System.Threading.Tasks.Task.Run(() => { if (!Emulator.Press(keys, Front)) Store.Log("Overlay: " + g.Title + " was not in front, so no key was pressed"); else if (done != null) Dispatcher.BeginInvoke(done); });
        }
        int Slot { get { return Math.Max(0, Math.Min(kit.Slots - 1, game.State.Slot)); } }
        void State(bool save)
        {
            if (kit.Keep != null) { if (save) { Say(kit.Keep(Slot) ? "" : "The state could not be saved."); Fill(); } else if (kit.Fetch(Slot)) Leave(ToGame); else { Return(); Say(kit.When(Slot) == null ? "Nothing is saved here yet." : "The state could not be loaded."); } return; }
 var g = game; int n = Slot; Press((save ? kit.Save : kit.Load)(n), save ? () => { g.State.Saved[n.ToString()] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(); Store.SaveStates(); } : (Action)null); }
        void NextSlot(int d) { game.State.Slot = (Slot + d + kit.Slots) % kit.Slots; Store.SaveStates(); Fill(); }
        string Saved()
        {
            if (kit.When != null) { var w = kit.When(Slot); return w == null ? "Not saved here yet" : Day(w.Value); }
            long at; if (!game.State.Saved.TryGetValue(Slot.ToString(), out at)) return kit.Slots > 1 ? "Not saved here yet" : ""; return Day(DateTimeOffset.FromUnixTimeSeconds(at).LocalDateTime);
        }
        static string Day(DateTime t)
        {
            return "Saved " + (t.Date == DateTime.Today ? t.ToString("t") : t.Date == DateTime.Today.AddDays(-1) ? "yesterday" : t.ToString("d MMM"));
        }
        // Without the overlay in the way: Ctrl + Shift + P in the game.
        public async void Snap(Game g, Action<string> done)
        {
            System.Windows.Media.Imaging.BitmapSource b = null; try { b = Cut(Shots.Grab()); await System.Threading.Tasks.Task.Run(() => Shots.Save(b, g.Title)); done("Picture saved"); } catch (Exception e) { Store.Log("Picture: " + e.Message); done("The picture could not be saved"); }
        }
        System.Windows.Media.Imaging.BitmapSource Cut(System.Windows.Media.Imaging.BitmapSource b) { var cut = Crop(); if (cut.IsEmpty) return b; b = new System.Windows.Media.Imaging.CroppedBitmap(b, new Int32Rect((int)cut.X, (int)cut.Y, (int)cut.Width, (int)cut.Height)); b.Freeze(); return b; }
        async void Picture()
        {
            // The overlay steps aside for the picture. A paused game still shows its last frame.
            Say(""); root.BeginAnimation(OpacityProperty, null); root.Opacity = 0; await System.Threading.Tasks.Task.Delay(160); System.Windows.Media.Imaging.BitmapSource b = null; try { b = Cut(Shots.Grab()); } catch (Exception e) { Store.Log("Picture: " + e.Message); }
            Ui.From(root, OpacityProperty, 0, 1, 260); if (b == null) { Say("The picture could not be taken."); return; } string title = game.Title;
            try { await System.Threading.Tasks.Task.Run(() => Shots.Save(b, title)); Say("Picture saved. It is under Extras in Lounge."); } catch (Exception e) { Store.Log("Picture: " + e.Message); Say("The picture could not be saved."); }
        }
        public Func<bool, bool> Again;
        int page; void Return() { if (page == 3 && Player.AskAgain) { Ask(6); return; } if (page == 6) Player.Refused = Player.Waiting; if (page == 4) { Ask(3); return; } if (page == 8) { Listen(null); int keep = padAt; Ask(7); at = Math.Min(keep, rows.Count - 1); Light(); return; } Ask(0); at = Math.Min(last, rows.Count - 1); Light(); }

        // 0: the menu, 1: quitting, 2: loading a state, 3: the emulator's own things, 4: resetting, 5: achievements, 6: restarting for changed settings, 7: the controller, 8: waiting for a button of it
        void Ask(int page)
        {
            if (!asking) last = at; asking = page != 0; this.page = page; at = 0; var reset = kit == null ? null : kit.Tools.FirstOrDefault(t => t.Ask); Say(page == 6 ? "Restart the game for your changes to take effect?" + (Player.CanGoOn ? "" : " Anything not saved will be lost.") : page == 4 ? "Reset the console? Anything not saved will be lost." : page == 1 ? "Quit " + game.Title + "? Anything not saved will be lost." : page == 2 ? "Load the saved state? What you did since then is lost." : "");
            Head(); rows = page == 7 ? PadRows() : page == 8 ? new List<Row> { new Row { Text = "Leave it", Run = Return }, new Row { Text = "No button", Run = () => Give("") } } : page == 6 ? new[] { true, false }.Where(on => !on || Player.CanGoOn).Select(on => new Row { Text = on ? "Restart, go on from here" : Player.CanGoOn ? "Restart from the start" : "Restart the game", Run = () => { if (Again(on)) Leave(ToGame); else Say("The place in the game could not be kept, so it was not restarted."); } }).Concat(new[] { new Row { Text = "Not now", Run = Return } }).OrderBy(r => !Player.CanGoOn && r.Text != "Not now").ToList() : page == 5 ? Trophies(game).Select(m => { bool secret = m.Hidden && !m.Got; return new Row { Text = secret ? "Secret achievement" : m.Name, Value = () => m.Got ? m.Date : m.Extra != null ? m.Extra : m.Progress == "" ? "Locked" : m.Progress, Run = () => Say(secret || m.Text == "" ? "Keep playing to find out." : m.Text + ".") }; }).Concat(new[] { new Row { Text = "Back", Run = Return } }).ToList() : page == 4 ? new List<Row> { new Row { Text = "Cancel", Run = Return }, new Row { Text = "Reset", Run = () => { if (reset.Run != null) { reset.Run(); Leave(ToGame); } else Press(reset.Press); } } } : page == 3 ? Common().Concat(kit == null ? new Row[0] : kit.Tools.Select(t => new Row { Text = t.Text, Value = t.Show ?? (t.Note == null ? (Func<string>)null : () => t.Note), Run = () => { if (t.Ask) Ask(4); else if (t.Run != null) { t.Run(); Fill(); } else Press(t.Press); } })).Concat(new[] { new Row { Text = "Back", Run = Return } }).ToList() : page == 2 ? new List<Row> { new Row { Text = "Cancel", Run = Return }, new Row { Text = "Load state", Run = () => State(false) } } : page == 1 ? new List<Row> { new Row { Text = "Cancel", Run = Return }, new Row { Text = "Quit", Run = Quit }, new Row { Text = "Force quit", Value = () => "If it is stuck", Run = () => { bool did = runner.Quit(true); if (did) ToLounge(); else Say("It could not be closed."); } } }
                : new List<Row> {
                    new Row { Text = "Resume game", Run = Resume },
                    new Row { Text = "Volume", Value = () => { int v = Volume.Level; return v < 0 ? "No sound device" : Volume.Muted ? "Muted" : "◄  " + v + "%  ►"; }, Run = () => { Volume.Muted = !Volume.Muted; Fill(); }, Turn = d => { Volume.Muted = false; Volume.Level = Math.Max(0, Math.Min(100, (int)Math.Round(Volume.Level / 5.0) * 5 + d * 5)); Fill(); } },
                    new Row { Text = Set, Run = () => Ask(3) },
                    new Row { Text = "Go to Lounge", Value = () => Pause.On ? "Game stays paused" : "Game keeps running", Run = ToLounge },
                    new Row { Text = "Quit game", Run = () => Ask(1) } };
            if (page == 0)
            {
                if (talks) rows.Insert(2, new Row { Text = "Discord volume", Value = () => voice < 0 ? "No sound yet" : hush ? "Muted" : "◄  " + voice + "%  ►", Run = () => Speak(voice, !hush), Turn = d => Speak(Math.Max(0, Math.Min(100, (int)Math.Round(voice / 5.0) * 5 + d * 5)), false) });
                if (Unit != null) rows.Insert(rows.FindIndex(r => r.Text == Set) + 1, new Row { Text = "Controller", Run = () => { player = 1; Ask(7); at = rows.FindIndex(r => r.Mark >= 0); Light(); } });
                rows.Insert(1, new Row { Text = "Achievements", Value = () => steam == null ? null : steam.Got + " of " + steam.Medals.Count, Run = () => Ask(5) });
                if (kit != null && kit.Why == null)
                {
                    Action<int> turn = kit.Slots > 1 ? NextSlot : (Action<int>)null;
                    rows.Insert(1, new Row { Text = "Save state", Value = () => kit.Slots > 1 ? "◄  Slot " + (Slot + 1) + "  ►" : null, Run = () => State(true), Turn = turn }); rows.Insert(2, new Row { Text = "Load state", Value = Saved, Run = () => Ask(2), Turn = turn });
                }
                else if (kit != null && Emulator.CanSetUp(game.Platform)) rows.Insert(1, new Row { Text = "Save states", Value = () => "Off", Run = () => Say("Turn them on in Lounge, with the game closed: open Systems, pick " + game.Platform + " and press " + (PadMode() ? "Y" : "O") + ".") });
            }
            list.Children.Clear(); caps.Clear(); view.ScrollToVerticalOffset(0);
            for (int i = 0; i < rows.Count; i++)
            {
                int n = i; var c = new Capsule(Line, 28, true); caps.Add(c); list.Children.Add(c); Ui.SlideIn(c, -50, 220, (page != 0 ? 0 : 120) + i * 25);
                c.MouseMove += (s, e) => { if (Moved(e) && at != n) { at = n; Light(); } }; c.MouseLeftButtonUp += (s, e) => { e.Handled = true; at = n; Choose(); };
            }
            Fill(); Light(); Hint();
        }
        string Set { get { return (Consoles.Of(game.Platform) != null ? game.Platform : "Game") + " settings"; } }
        // On a page of its own the menu needs the room more than the cover does.
        void Head()
        {
            bool sub = page == 3 || page == 5 || page == 7 || page == 8; title.Text = page == 3 ? Set : page == 5 ? "Achievements" : page == 7 ? "Controller" : page == 8 ? "Press the button for " + press.Text : game.Title; platform.Text = sub ? game.Title : game.Platform;
            played.Visibility = sub ? Visibility.Collapsed : Visibility.Visible; cover.Visibility = sub || cover.Source == null ? Visibility.Collapsed : Visibility.Visible; bool was = pad.Visibility == Visibility.Visible, on = page >= 7 && PadArt.Has(game.Platform); pad.Visibility = on ? Visibility.Visible : Visibility.Collapsed; if (on && !was) Ui.Unfold(pad, 300, 60);
        }
        // What is the same for every game: where it is shown, and whether it waits while this menu is open.
        IEnumerable<Row> Common()
        {
            if (Stage.Can(game) || Player.Can(game)) yield return new Row { Text = "Picture", Value = () => Stage.Say(game.Platform), Run = Turn };
            yield return new Row { Text = "Pause in this menu", Value = () => game.State.NoPause ? "Off" : Pause.Why ?? "On", Run = () => { game.State.NoPause = !game.State.NoPause; Store.SaveStates(); if (game.State.NoPause) Pause.Wake(); else Pause.Freeze(game); Fill(); Tick(); } };
        }

        // ---- Discord's own volume, in Windows' mixer
        bool talks, hush; int voice = -1, beat; DateTime spoke;
        void Hear() { if (!talks) return; string app = DiscordPanel.App; System.Threading.Tasks.Task.Run(() => { bool m; int v = Mixer.Get(app, out m); Dispatcher.BeginInvoke((Action)(() => { if (DateTime.UtcNow < spoke || v == voice && m == hush) return; voice = v; hush = m; if (open && caps.Count > 0) Fill(); })); }); }
        void Speak(int to, bool quiet) { if (voice < 0) { Say("Discord has made no sound yet. Its volume can be set once it does."); return; } voice = to; hush = quiet; spoke = DateTime.UtcNow.AddSeconds(1.5); Mixer.Set(DiscordPanel.App, to, quiet); Fill(); }

        // ---- the controller: only for games Lounge plays itself, where a change counts at once
        public Action<Action<string>> Listen = f => { }; int player = 1, padAt; Player.Press press; DateTime until;
        Player.Unit Unit { get { return Player.Can(game) ? Player.Of(game.Platform) : null; } }
        List<Row> PadRows()
        {
            var u = Unit; Action<int> other = d => { player = 3 - player; Sound.Move(); Fill(); Light(); };
            return (u.Alone ? new Row[0] : new[] { new Row { Text = "Player", Value = () => "◄  " + player + "  ►", Run = () => other(1), Turn = other } }).Concat(u.Buttons.Select(b => new Row { Text = b.Text, Mark = b.Id, Value = () => MainWindow.PadName(Player.Button(u, player, b)), Run = () => {
                press = b; padAt = at; Ask(8); until = DateTime.UtcNow.AddSeconds(8); Light(); Listen(got => { if (!open || page != 8) return; Sound.Ok(); Give(got); }); } }))
                .Concat(new[] { new Row { Text = "Usual layout", Run = () => { Player.Usual(u, player); Fill(); Light(); Say("The usual layout is set."); } }, new Row { Text = "Back", Run = Return } }).ToList();
        }
        void Give(string pad) { string lost = Player.Button(Unit, player, press, pad); if (page == 8) Return(); if (lost != null) Say(lost + " has no button now."); }
        void Draw()
        {
            var u = Unit; if (page < 7 || u == null) return; var b = page == 8 ? press : u.Buttons.FirstOrDefault(x => x.Id == rows[at].Mark); pad.Show(u, b, page == 8 ? null : b == null ? "" : MainWindow.PadName(Player.Button(u, player, b)));
        }
        void Quit()
        {
            // The game may ask about saving, so it is brought forward to be answered.
            if (runner.Quit(false)) Leave(ToGame); else Say(game.Title + " has no window to close. Try Force quit.");
        }
        void OpenDiscord() { if (page == 8) return; Say(""); if (Quiet && DiscordPanel.App == null) return; panel.Show(me); }
        void Fill() { for (int i = 0; i < rows.Count; i++) caps[i].Set((pixel ? i == at ? "► " : "    " : "") + rows[i].Text, rows[i].Value == null ? null : rows[i].Value()); }
        void Light() { if (pixel) Fill(); for (int i = 0; i < caps.Count; i++) caps[i].Light(i == at); See(); Draw(); }
        // The lit line stays in sight with one more beside it, and the list fades out where it goes on.
        void See()
        {
            view.UpdateLayout(); double h = view.ViewportHeight, y = view.VerticalOffset, top = at * Line; if (h <= 0) return; view.ScrollToVerticalOffset(Math.Max(0, top - Line < y ? top - Line : top + 2 * Line + 8 > y + h ? top + 2 * Line + 8 - h : y)); Edges();
        }
        void Edges()
        {
            double h = view.ActualHeight; bool up = view.VerticalOffset > 1, down = view.VerticalOffset < view.ScrollableHeight - 1; if (h <= 0 || !up && !down) { view.OpacityMask = null; return; } double f = Math.Min(.4, Line / h);
            view.OpacityMask = new LinearGradientBrush(new GradientStopCollection { new GradientStop(up ? Colors.Transparent : Colors.Black, 0), new GradientStop(Colors.Black, f), new GradientStop(Colors.Black, 1 - f), new GradientStop(down ? Colors.Transparent : Colors.Black, 1) }, new Point(0, 0), new Point(0, 1));
        }
        void Choose() { Light(); Sound.Ok(); rows[at].Run(); }

        public void Do(Act a)
        {
            if (!open) return; if (panel.Open) { panel.Do(a); return; }
            if (a == Act.Up || a == Act.Down) { at = (at + (a == Act.Up ? rows.Count - 1 : 1)) % rows.Count; Sound.Move(); Light(); }
            else if (a == Act.Left || a == Act.Right) { var turn = rows[at].Turn != null ? rows[at] : rows.FirstOrDefault(r => r.Text == "Volume"); if (turn != null) { turn.Turn(a == Act.Left ? -1 : 1); Sound.Move(); } }     // the lit line, else the volume
            else if (a == Act.Accept) Choose();
            else if (a == Act.Back && asking) { Sound.Back(); Return(); }
            else if (a == Act.Menu && page == 3 && Player.AskAgain) Return(); else if (a == Act.Back || a == Act.Menu) Resume();
            else if (a == Act.Discord) { Sound.Ok(); OpenDiscord(); }
            else if ((a == Act.Fav || a == Act.Shot) && page == 0) Picture();
        }
        public void Hint()
        {
            if (panel.Open) panel.Hint(); if (caps.Count > 0) Fill(); hints.Children.Clear();
            foreach (var h in page == 0 ? new[] { "Accept|Select", "Left+Right|Volume", (PadMode() ? "Fav" : "Shot") + "|Take a picture", "Discord|Discord", "Back|Resume" } : new[] { "Accept|Select", "Back|Back" })
            {
                var p = h.Split('|'); foreach (var a in p[0].Split('+')) hints.Children.Add(Glyph((Act)Enum.Parse(typeof(Act), a)));
                var t = Ui.T(p[1], 22, Brushes.White); t.Margin = new Thickness(6, 0, 30, 0); t.VerticalAlignment = VerticalAlignment.Center; hints.Children.Add(t);
                if (p[0] == "Discord" || p[1] == "Take a picture") { var act = (Act)Enum.Parse(typeof(Act), p[0]); t.Cursor = Cursors.Hand; t.MouseLeftButtonUp += (s, e) => { e.Handled = true; Do(act); }; }
            }
        }
        bool Moved(MouseEventArgs e) { var p = e.GetPosition(this); bool did = mouse.X >= 0 && (p - mouse).Length > 1; mouse = p; if (did) Mode(false); return did; }
        void OnKey(object s, KeyEventArgs e)
        {
            Act a; switch (e.Key)
            {
                case Key.Up: a = Act.Up; break; case Key.Down: a = Act.Down; break; case Key.Left: a = Act.Left; break; case Key.Right: a = Act.Right; break;
                case Key.Enter: a = Act.Accept; break; case Key.Escape: case Key.Back: a = Act.Back; break; case Key.F1: a = Act.Menu; break; case Key.F5: a = Act.Discord; break; case Key.P: a = Act.Shot; break; default: return;
            }
            e.Handled = true; if (e.IsRepeat && a > Act.Right) return; Mode(false); Do(a);
        }
    }

    // The volume of the sound device Windows is using now.
    static class Volume
    {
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
            try { finder = Devices.Finder(); if (((IFinder)finder).Default(0, 1, out d) != 0) return none; var id = typeof(IVolume).GUID; return d.Activate(ref id, 23, IntPtr.Zero, out o) != 0 ? none : f((IVolume)o); }
            catch (Exception e) { Store.Log("Volume: " + e.Message); return none; }
            finally { foreach (var x in new[] { o, d }) if (x != null) Marshal.ReleaseComObject(x); }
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
