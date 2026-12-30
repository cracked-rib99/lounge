using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace Lounge
{
    // Every platform as a tile, dressed in its own look.
    class SystemsPage : Page
    {
        const double TW = 316, TH = 196, Gap = 24; const int Cols = 5; readonly TextBlock head = Ui.Head("Systems", 50); readonly Canvas grid = new Canvas(); readonly TranslateTransform slide = new TranslateTransform(); readonly Grid view;
        readonly List<Border> tiles = new List<Border>(); List<string> names = new List<string>(); int index;
        public SystemsPage(MainWindow h) : base(h)
        {
            Children.Add(Ui.Place(head, 236, 84, 420)); grid.RenderTransform = slide; grid.Width = Cols * (TW + Gap) - Gap; grid.HorizontalAlignment = HorizontalAlignment.Center; grid.VerticalAlignment = VerticalAlignment.Top; grid.Margin = new Thickness(0, 24, 0, 0);
            view = new Grid { ClipToBounds = true }; view.Children.Add(grid); Children.Add(Ui.Place(view, 60, 196, 60, 136, HorizontalAlignment.Stretch, VerticalAlignment.Stretch));
        }
        public override string[] Hints { get { return new[] { "Accept|Open", "Options|Set up", "Discord|Discord", "Back|Back" }; } }
        public override void Reload()
        {
            bool first = names.Count < 2; string was = index < names.Count ? names[index] : null; names = Host.Platforms().ToList(); names.Add(null); index = first ? 0 : Math.Max(0, names.IndexOf(was)); grid.Children.Clear(); tiles.Clear();
            for (int i = 0; i < names.Count; i++)
            {
                int at = i; string n = names[i]; var look = Look.For(n); var inside = new Grid(); int count = Host.Visible.Count(g => g.Platform == n); var t = new Border { Width = TW, Height = TH, BorderThickness = new Thickness(3), Child = inside, Cursor = Cursors.Hand, CornerRadius = new CornerRadius(4 + 22 * look.Round), RenderTransformOrigin = new Point(.5, .5), RenderTransform = new ScaleTransform(1, 1) };
                if (n == null) { t.Background = Ui.Glass; t.CornerRadius = new CornerRadius(26); var plus = Ui.T("+", 84, null, true); plus.HorizontalAlignment = HorizontalAlignment.Center; plus.Margin = new Thickness(0, 14, 0, 0); inside.Children.Add(plus); var l = Ui.T("Add games", 27, null, true); l.HorizontalAlignment = HorizontalAlignment.Center; l.VerticalAlignment = VerticalAlignment.Bottom; l.Margin = new Thickness(0, 0, 0, 24); inside.Children.Add(l); }
                else
                {
                    var face = new Image { Width = 104, Height = 104, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 14, 0, 0) }; inside.Children.Add(face);
                    var foot = new DockPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(20, 0, 20, 16) }; Func<string, double, Color, bool, TextBlock> text = (s, size, c, bold) => { var x = Ui.T(s, size, new SolidColorBrush(c), bold); x.VerticalAlignment = VerticalAlignment.Center; return x; };
                    var num = text(count.ToString(), 24, look.Body, false); DockPanel.SetDock(num, Dock.Right); foot.Children.Add(num); bool bare = Consoles.Of(n) != null && Logos.Of(n) != null; foot.Children.Add(text(bare ? "" : n, 26, look.Bright, true));       // a console's logo says its name already
                    inside.Children.Add(foot); bool missing = MainWindow.NoCore(n) && !Store.Settings.Outside.Contains(n); if (missing) { var sign = new Border { Background = new SolidColorBrush(Color.FromArgb(190, 0, 0, 0)), CornerRadius = new CornerRadius(13), Padding = new Thickness(12, 3, 12, 4), Margin = new Thickness(12), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Child = text("Core missing", 17, look.Light ? Colors.White : look.Bright, true) }; inside.Children.Add(sign); } t.Background = new SolidColorBrush(look.Back[1]);
                    Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, (Action)(() => { t.Background = new ImageBrush(look.Tile()) { Stretch = Stretch.UniformToFill, Viewbox = n == "PSP" ? new Rect(.07, 0, .86, .86) : new Rect(0, 0, 1, 1) };      /* the PSP's curve stays below its logo */ var logo = Logos.Small(n, look, 256, missing ? 74 : 92); if (logo == null) face.Source = look.Face(); else { RenderOptions.SetBitmapScalingMode(face, BitmapScalingMode.HighQuality); face.Source = logo; face.Width = logo.Width; face.Height = logo.Height; double aside = n == "PSP" ? 7 : 0; face.Margin = new Thickness(-20 + aside, (bare ? 92 : 76) - logo.Height / 2, -20 - aside, 0);      /* the PSP's small TM does not count for its middle */ } }));      // drawn once each, when there is time
                }
                t.MouseMove += (s, e) => { if (MainWindow.MouseReallyMoved && index != at) { index = at; Paint(); } }; t.MouseLeftButtonUp += (s, e) => { index = at; Paint(); Choose(); }; t.MouseRightButtonUp += (s, e) => { index = at; Paint(); Setup(); };
                tiles.Add(t); grid.Children.Add(Ui.At(t, i % Cols * (TW + Gap), i / Cols * (TH + Gap)));
            }
            Paint();
        }
        // The row after the last one in sight fades out above the button hints.
        static readonly Brush fade = Fade(); static Brush Fade() { var b = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Colors.Black, 0), new GradientStop(Colors.Black, .915), new GradientStop(Colors.Transparent, 1) }, new Point(0, 0), new Point(0, 748)) { MappingMode = BrushMappingMode.Absolute }; b.Freeze(); return b; }
        void Paint()
        {
            for (int i = 0; i < tiles.Count; i++)
            {
                bool on = i == index; var look = Look.For(names[i]); var t = tiles[i]; t.BorderBrush = new SolidColorBrush(on ? look.Lit1 : Look.Mix(look.Edge2, look.Edge2, 0, 190)); t.Effect = on ? new DropShadowEffect { Color = look.Glow, BlurRadius = 40, ShadowDepth = 0, Opacity = .9 } : null; Panel.SetZIndex(t, on ? 1 : 0);
                foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) Ui.To((ScaleTransform)t.RenderTransform, p, on ? 1.06 : 1, 150);
            }
            int row = index / Cols, all = (names.Count + Cols - 1) / Cols; const int seen = 3; double y = all <= seen ? 0 : Math.Max(0, Math.Min(all - seen, row - 1)) * (TH + Gap); Ui.To(slide, TranslateTransform.YProperty, -y, 200);
            view.OpacityMask = all > seen && y < (all - seen) * (TH + Gap) ? fade : null;
        }
        public override void Arrive() { Ui.SlideIn(head, -80, 320, 120); for (int i = 0; i < tiles.Count; i++) Ui.From(tiles[i], OpacityProperty, 0, 1, 220, 60 + i * 22); }
        void Choose() { if (names[index] == null) Host.AddMenu(); else { Sound.Ok(); Host.OpenList(names[index], 3); } }
        void Setup() { var k = Consoles.Of(names[index]); if (k != null) Host.ConsoleMenu(k); else if (names[index] == null) Host.AddMenu(); }
        public override void Do(Act a)
        {
            int k = index; if (a == Act.Left) k--; else if (a == Act.Right) k++; else if (a == Act.Up) k -= Cols; else if (a == Act.Down) k = Math.Min(names.Count - 1, k / Cols < (names.Count - 1) / Cols ? k + Cols : k);
            else if (a == Act.Accept) { Choose(); return; } else if (a == Act.Options) { Setup(); return; } else if (a == Act.Back) { Sound.Back(); Host.Go(0); return; }
            if (k != index && k >= 0 && k < names.Count) { index = k; Sound.Move(); Paint(); }
        }
    }

    // One line of text, typed on a keyboard or with the controller.
    class NameBox : Grid
    {
        readonly TextBox box = new TextBox { FontFamily = Ui.Text, FontSize = 34, Background = Brushes.Transparent, BorderThickness = new Thickness(0), MaxLength = 90, VerticalContentAlignment = VerticalAlignment.Center }; readonly TextBlock head = Ui.Head("", 32), help = Ui.T("", 22, Ui.Dim); readonly PasswordBox hidden = new PasswordBox { FontFamily = Ui.Text, FontSize = 34, Background = Brushes.Transparent, BorderThickness = new Thickness(0), MaxLength = 250, VerticalContentAlignment = VerticalAlignment.Center }; bool secret; Border field; KeyBoard keys; Action<string> done; readonly Grid panel;
        public Func<double> Scale; public Func<bool> Front, PadMode; public Action Closed; public bool Open { get { return Visibility == Visibility.Visible; } }
        public NameBox()
        {
            Visibility = Visibility.Collapsed; Background = Ui.Shade; box.Foreground = box.CaretBrush = hidden.Foreground = hidden.CaretBrush = Ui.Bright; head.HorizontalAlignment = help.HorizontalAlignment = HorizontalAlignment.Center; help.Margin = new Thickness(0, 18, 0, 0);
            var all = new StackPanel { Margin = new Thickness(44, 36, 44, 34) }; all.Children.Add(head); all.Children.Add(field = new Border { Child = box, Height = 68, Padding = new Thickness(24, 0, 24, 0), Margin = new Thickness(0, 24, 0, 0), BorderBrush = Ui.Edge, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(16), Background = Ui.Glass }); all.Children.Add(help);
            panel = Ui.Panel(all, 38); ((Border)panel.Children[1]).Background = Ui.Sheet; panel.Width = 1000; Children.Add(Ui.Place(panel, 0, 220, 0, 0, HorizontalAlignment.Center));
        }
        public void Ask(string title, string now, Action<string> done, bool secret = false)
        {
            this.secret = secret; hidden.Clear(); field.Child = secret ? (UIElement)hidden : box; this.done = done; head.Text = title.ToUpperInvariant(); box.Text = now; help.Text = (PadMode() ? "A types, X deletes, Menu saves, B cancels" : "Enter saves, Esc cancels").Replace("saves", secret ? "signs in" : "saves"); Ui.Corners(panel, 38); Visibility = Visibility.Visible; Ui.From(this, OpacityProperty, 0, 1, 140); UpdateLayout(); if (secret) hidden.Focus(); else box.Focus(); box.CaretIndex = box.Text.Length; if (!PadMode()) { box.SelectAll(); return; }
            double s = Scale(); var w = Window.GetWindow(this); keys = new KeyBoard(s, Front, Cancel) { Left = w.Left + (w.ActualWidth - KeyBoard.Wide * s) / 2, Top = w.Top + 540 * s }; keys.Show();
        }
        public void Set(string s) { if (secret) hidden.Password = s; else box.Text = s; }
        void Shut() { hidden.Clear(); Visibility = Visibility.Collapsed; if (keys != null) { keys.Close(); keys = null; } Closed(); }
        public void Save() { string s = secret ? hidden.Password : box.Text.Trim(); hidden.Clear(); if (s == "") { Sound.Back(); return; } Sound.Ok(); Shut(); done(s); }
        public void Cancel() { Sound.Back(); Shut(); }
        public void Do(Act a) { if (a == Act.Back || a == Act.Options) Cancel(); else if (a == Act.Menu || keys == null && a == Act.Accept) Save(); else if (keys != null) keys.Do(a); }
    }

    partial class MainWindow
    {
        readonly NameBox naming = new NameBox(); string reveal;
        // Platforms that have games: consoles by age, then the PC and its shops.
        public IEnumerable<string> Platforms() { return Visible.GroupBy(g => g.Platform).OrderBy(x => Consoles.Of(x.Key) == null ? 1 : 0).ThenBy(x => Consoles.All.FindIndex(k => k.Name == x.Key)).ThenByDescending(x => x.Count()).Select(x => x.Key); }

        // ---- adding games
        public void AddMenu()
        {
            Sound.Ok(); menu.Show("Add games", "Your files stay where they are. Lounge only remembers them.", () => new List<MenuItemDef> {
                I("One game", () => Browse("Pick the game", null, Consoles.Playable, Picked), "Any PC or console game", true), I("A folder of games", PickConsole, "For one console", true) });
        }
        void PickConsole()
        {
            menu.Show("Which console?", "", () => Consoles.All.AsEnumerable().Reverse().Select(k => I(k.Name, () => AddFolder(k), Count(k.Name), true)).ToList());
        }
        string Count(string platform) { int n = All.Count(g => g.Platform == platform); return n == 0 ? "" : n == 1 ? "1 game" : n + " games"; }
        void AddFolder(Kind k)
        {
            Browse("Where are the " + k.Name + " games?", null, null, dir =>
            {
                var c = Store.Console(k.Name); if (c.Folders.Any(f => Environment.ExpandEnvironmentVariables(f).TrimEnd('\\').Equals(dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) { Toast("That folder is already added"); return; }
                int before = All.Count(g => g.Platform == k.Name); c.Folders.Add(dir); if (!SaveConsole(c)) return;
                Rescan(false, () => { int now = All.Count(g => g.Platform == k.Name) - before; if (now > 0) OpenList(k.Name, 3); Toast(now == 0 ? "No new " + k.Name + " games in that folder. It looks for " + string.Join(", ", k.Ext) + "." : now + (now == 1 ? " game" : " games") + " added" + (c.Exe == "" ? ". Choose an emulator to play them." : "")); });
            });
        }
        bool SaveConsole(ConsoleConfig c) { try { Store.SetConsole(c); return true; } catch (Exception e) { Store.Log("config.json: " + e.Message); Toast("Could not save config.json: " + e.Message); return false; } }

        void Picked(string file)
        {
            var known = All.FirstOrDefault(g => string.Equals(g.Rom ?? g.Target, file, StringComparison.OrdinalIgnoreCase)); if (known != null) { Toast(known.Title + " is already in Lounge"); return; }
            string name = System.IO.Path.GetFileName(file); bool pc = Consoles.PcTypes.Contains(System.IO.Path.GetExtension(file).ToLowerInvariant()); var m = new MyGame { File = file, Platform = "PC", Title = pc ? System.IO.Path.GetFileNameWithoutExtension(name).Replace('_', ' ') : Library.RomTitle(name) };
            if (pc) { EditGame(m); return; } var may = Consoles.Guess(file); m.Platform = may[0].Name; if (may.Count == 1) { EditGame(m); return; }
            menu.Show("Which console is it for?", name, () => may.Select(k => I(k.Name, () => { m.Platform = k.Name; EditGame(m); })).ToList());
        }
        void EditGame(MyGame m)
        {
            bool fresh = m.Id == null; menu.Show(fresh ? "Add this game?" : "Edit game", m.File, () => new List<MenuItemDef> {
                I("Name", () => naming.Ask("Name", m.Title, s => { m.Title = s; menu.Refresh(); }), m.Title, true),
                I("System", () => SystemChoice(m), m.Platform, true),
                I(fresh ? "Add to Lounge" : "Save", () => { Mine.Save(m); reveal = m.Id; Rescan(false, () => Toast(fresh ? m.Title + " added" : "Saved")); }) });
        }
        void SystemChoice(MyGame m)
        {
            string e = System.IO.Path.GetExtension(m.File).ToLowerInvariant(); var may = Consoles.PcTypes.Contains(e) ? new List<string> { "PC" } : Consoles.All.Where(k => k.Takes(e)).Select(k => k.Name).ToList();
            menu.Show("System", "", () => may.Select(n => I(n, () => { m.Platform = n; menu.Back(); }, n == m.Platform ? "Chosen" : null, true)).ToList());
        }
        void MineItems(Game g, List<MenuItemDef> m)
        {
            var mine = g.Mine ? Mine.Of(g.Id) : null; if (mine == null) return;
            m.Add(I("Edit name or system", () => EditGame(new MyGame { Id = mine.Id, File = mine.File, Platform = mine.Platform, Title = mine.Title }), null, true));
            m.Add(I("Remove from Lounge", () => Confirm("Remove " + g.Title + "?", "It leaves this list. The file itself is not touched.", "Remove", () => { Mine.Remove(g.Id); Rescan(false, () => Toast(g.Title + " removed")); }), null, true));
        }

        // ---- consoles and their emulators
        void ConsolesMenu()
        {
            menu.Show("Consoles", "Choose one for its settings, its games and what plays them.", () => { var set = Store.Config().Consoles; return Consoles.All.AsEnumerable().Reverse().OrderBy(k => set.Any(c => c.Name == k.Name) ? 0 : 1).Select(k => { var c = set.FirstOrDefault(x => x.Name == k.Name); return I(k.Name, () => ConsoleMenu(k), Player.On(k.Name) ? "Lounge" : c != null && PlayedBy(c) != null ? PlayedBy(c) : NoCore(k.Name) ? "Download" : c == null ? "" : "No emulator", true); }).ToList(); });
        }
        static string PlayedBy(ConsoleConfig c) { string e = Environment.ExpandEnvironmentVariables(c.Exe ?? ""); return e == "" ? null : File.Exists(e) ? System.IO.Path.GetFileNameWithoutExtension(e) : "Missing"; }
        // Where the emulators for the consoles without a core are to be had.
        static readonly Dictionary<string, string[]> Sites = new Dictionary<string, string[]> { { "Xbox 360", new[] { "Xenia", "xenia.jp" } }, { "PlayStation 3", new[] { "RPCS3", "rpcs3.net" } }, { "PS Vita", new[] { "Vita3K", "vita3k.org" } }, { "Wii U", new[] { "Cemu", "cemu.info" } } };
        public void ConsoleMenu(Kind k, string note = "")
        {
            var own = Player.Of(k.Name); if (note == "" && own != null && own.Yours != null && !Store.Settings.Outside.Contains(k.Name)) note = own.Yours; if (note == "" && own == null) note = "Lounge cannot play this console itself yet. It opens the games in an emulator.";
            Sound.Ok(); menu.Show(k.Name, note, () =>
            {
                var c = Store.Console(k.Name); var m = new List<MenuItemDef> { I(PlayedBy(c) == null ? "Choose the emulator" : "Emulator", () => PickEmulator(k), PlayedBy(c) ?? "None yet", true), I("Add a folder of games", () => AddFolder(k), null, true) };
                var states = StatesItem(k); if (states != null) m.Insert(1, states); string prog = Emulator.Exe(c); if (File.Exists(prog) && EmuSettings.Known.Contains(Emulator.Name(prog))) m.Insert(1, I("Settings of " + EmuSettings.Title(Emulator.Name(prog)), () => EmuMenu(prog), null, true));
                if (Player.On(k.Name)) { var u = Player.Of(k.Name); m.Clear(); m.Add(I(u.Platform + " settings", () => CoreMenu(u), null, true)); m.Add(I("Controller buttons", () => CorePads(u), null, true)); m.Add(I("Add a folder of games", () => AddFolder(k), null, true)); }
                if (NoCore(k.Name)) { var u = Player.Of(k.Name); m.Insert(0, Cores.Busy ? I("Working", () => { }, Cores.Step, true) : I("Play inside Lounge", () => GetCores(new List<Player.Unit> { u }), "Download, " + Cores.Size(new[] { u }), true)); }
                string[] site; if (own == null && PlayedBy(c) == null && Sites.TryGetValue(k.Name, out site)) m.Insert(0, I("Get " + site[0], () => { try { if (!test) global::System.Diagnostics.Process.Start("https://" + site[1] + "/"); Toast("Its page is open in your browser. Come back here to choose the emulator"); } catch (global::System.ComponentModel.Win32Exception) { Toast("Open " + site[1] + " in your browser"); } }, site[1], true));
                if (Player.Has(k.Name)) m.Insert(0, I("Played by", () => { if (Player.Now != null) { Toast("Quit the game first"); return; } bool on = Player.On(k.Name); if (on && PlayedBy(c) == null) { Toast("There is no other emulator set for " + k.Name); return; } Player.Use(k.Name, !on); Rescan(false); }, Player.On(k.Name) ? "Lounge" : PlayedBy(c) == "mednafen" ? "Mednafen" : PlayedBy(c) ?? "None yet", true));
                if (Stage.Can(k.Name) || Player.On(k.Name)) m.Insert(1, I("Picture", () => Stage.Frame(k.Name, !Stage.Framed(k.Name)), Stage.Say(k.Name), true));
                if (own != null) m.Add(I("Save data", () => OpenSaves(k.Name)));
                foreach (var f in c.Folders) { string dir = f; m.Add(I(dir, () => Confirm("Stop using this folder?", dir + "\nIts games leave the list. No files are deleted.", "Stop using it", () => { var x = Store.Console(k.Name); x.Folders.Remove(dir); if (SaveConsole(x)) Rescan(true); }), "Remove", true)); }
                return m;
            });
        }
        void PickEmulator(Kind k)
        {
            Browse("The program that plays " + k.Name, null, f => f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase), exe =>
            {
                if (System.IO.Path.GetFileName(exe).StartsWith("retroarch", StringComparison.OrdinalIgnoreCase) && Consoles.Core(exe, k) == null) { Toast("RetroArch has no " + k.Name + " core yet. Download one in RetroArch, then choose it again."); return; }
                var c = Store.Console(k.Name); c.Exe = exe; c.Args = ""; if (SaveConsole(c)) Rescan(false, () => Toast(k.Name + " games now open with " + System.IO.Path.GetFileNameWithoutExtension(exe)));
            });
        }

        // ---- finding a file or folder with the controller. want: which files to show; null to choose a folder.
        void Browse(string title, string dir, Func<string, bool> want, Action<string> pick)
        {
            if (dir == null)
            {
                menu.Show(title, "", () =>
                {
                    var m = new List<MenuItemDef>(); Action<string, string> add = (n, d) => { if (Directory.Exists(d)) m.Add(I(n, () => Browse(title, d, want, pick), null, true)); };
                    if (!PadMode && !test) m.Add(I("Use the Windows picker", () => WindowsPick(title, want, pick)));
                    foreach (var d in DriveInfo.GetDrives()) if (d.IsReady && d.DriveType != DriveType.CDRom) m.Add(I(d.Name.TrimEnd('\\'), () => Browse(title, d.Name, want, pick), d.VolumeLabel, true));
                    add("Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)); add("Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)); add("Downloads", System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")); return m;
                }); return;
            }
            DirectoryInfo[] dirs; FileInfo[] files; const FileAttributes no = FileAttributes.Hidden | FileAttributes.System;
            try { var d = new DirectoryInfo(dir); dirs = d.GetDirectories().Where(x => (x.Attributes & no) == 0).OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToArray(); files = want == null ? new FileInfo[0] : d.GetFiles().Where(x => (x.Attributes & no) == 0 && want(x.Name)).OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToArray(); }
            catch (Exception e) { if (!(e is UnauthorizedAccessException || e is IOException)) throw; Toast("That folder cannot be opened"); return; }
            menu.Show(title, dir, () =>
            {
                var m = new List<MenuItemDef>(); if (want == null) m.Add(I("Use this folder", () => pick(dir))); m.AddRange(files.Select(f => I(f.Name, () => pick(f.FullName), Size(f.Length)))); m.AddRange(dirs.Select(d => I(d.Name, () => Browse(title, d.FullName, want, pick), "Folder", true)));
                if (m.Count == 0) m.Add(I("Nothing to pick here", () => menu.Back(), null, true)); return m;
            });
        }
        static string Size(long n) { return n >= 1L << 30 ? (n / (double)(1L << 30)).ToString("0.0") + " GB" : n >= 1 << 20 ? (n >> 20) + " MB" : Math.Max(1, n >> 10) + " KB"; }
        void WindowsPick(string title, Func<string, bool> want, Action<string> pick)
        {
            Cursor = null; var d = new Microsoft.Win32.OpenFileDialog { Title = title, DereferenceLinks = false, Filter = "All files|*.*" }; if (want == null) { d.Title = title + " Open the folder, then press Open."; d.CheckFileExists = false; d.ValidateNames = false; d.FileName = "This folder"; }
            if (d.ShowDialog(this) != true) return; if (want == null) { pick(System.IO.Path.GetDirectoryName(d.FileName)); return; } if (want(d.FileName)) pick(d.FileName); else Toast("Lounge does not know that kind of file");
        }
    }
}
