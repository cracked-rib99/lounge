using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Lounge
{
    // The consoles Lounge plays by itself, and the game it is playing.
    class Player
    {
        public class Press { public string Text, Usual; public int Id, Key; }
        public class Unit { public string Platform, File, Name; public Press[] Buttons; public string[] Main; public Dictionary<string, string> Start = new Dictionary<string, string>(); }
        static Press P(string text, int id, string usual, int key) { return new Press { Text = text, Id = id, Usual = usual, Key = key }; }
        const int Z = 0x5A, X = 0x58, A = 0x41, S = 0x53, Q = 0x51, W = 0x57, Enter = 0x0D, Shift = 0xA1, C = 0x43;
        public static readonly Unit[] Units = {
            new Unit { Platform = "NES", File = "mesen", Name = "Mesen", Buttons = new[] { P("A", 8, "A", X), P("B", 0, "X", Z), P("Start", 3, "Start", Enter), P("Select", 2, "Back", Shift) }, Main = new[] { "mesen_aspect_ratio", "mesen_palette", "mesen_ntsc_filter", "mesen_nospritelimit", "mesen_overclock" }, Start = { { "mesen_overscan_up", "8px" }, { "mesen_overscan_down", "8px" } } },
            new Unit { Platform = "Super Nintendo", File = "snes9x", Name = "Snes9x", Buttons = new[] { P("A", 8, "B", X), P("B", 0, "A", Z), P("X", 9, "Y", S), P("Y", 1, "X", A), P("L", 10, "LB", Q), P("R", 11, "RB", W), P("Start", 3, "Start", Enter), P("Select", 2, "Back", Shift) }, Main = new[] { "snes9x_aspect", "snes9x_blargg", "snes9x_mode7_hires", "snes9x_reduce_sprite_flicker", "snes9x_overclock_superfx" } },
            new Unit { Platform = "Sega Genesis", File = "genesis_plus_gx", Name = "Genesis Plus GX", Buttons = new[] { P("A", 1, "X", Z), P("B", 0, "A", X), P("C", 8, "B", C), P("X", 10, "LB", A), P("Y", 9, "Y", S), P("Z", 11, "RB", W), P("Start", 3, "Start", Enter), P("Mode", 2, "Back", Shift) }, Main = new[] { "genesis_plus_gx_aspect_ratio", "genesis_plus_gx_blargg_ntsc_filter", "genesis_plus_gx_no_sprite_limit", "genesis_plus_gx_overclock", "genesis_plus_gx_region_detect" } } };
        public static Unit Of(string platform) { return Units.FirstOrDefault(u => u.Platform == platform); }
        static readonly string Cores = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cores");
        static string Dll(Unit u) { return Path.Combine(Cores, u.File + "_libretro.dll"); }
        static string Files(Unit u) { return Path.Combine(Path.GetFullPath(Store.DataDir), "cores"); }
        public static string Folder(string platform) { return Path.Combine(Path.GetFullPath(Store.DataDir), "cores", platform); }
        public static bool Has(string platform) { var u = Of(platform); return u != null && File.Exists(Dll(u)); }
        // On: Lounge plays this console itself, instead of an emulator beside it.
        public static bool On(string platform) { return Has(platform) && !Store.Settings.Outside.Contains(platform); }
        public static bool Can(Game g) { return g != null && g.Rom != null && On(g.Platform); }
        public static void Use(string platform, bool on) { Store.Settings.Outside.Remove(platform); if (!on) Store.Settings.Outside.Add(platform); Store.SaveSettings(); }

        // ---- the core's own settings
        // What a core starts with, unless Lounge begins elsewhere: a television hid the outer lines of the NES, and games leave rubbish there.
        static string First(string key) { string v; foreach (var u in Units) if (u.Start.TryGetValue(key, out v)) return v; return null; }
        public static string Value(string key) { string v; return Store.Settings.CoreOptions.TryGetValue(key, out v) ? v : First(key); }
        public static List<Core.Choice> Choices(Unit u) { var n = Now; if (n != null && n.unit == u) return n.core.Choices; return Core.Ask(Dll(u), Path.Combine(Cores, "system"), Folder(u.Platform)); }
        public static string Say(Core.Choice c) { string v = Value(c.Key); v = v != null && c.Values.Contains(v) ? v : c.Values[0]; v = v.Replace(" (Default)", "").Replace(" (Recommended)", ""); string l = v.ToLowerInvariant(); return l == "disabled" || l == "none" ? "Off" : l == "enabled" ? "On" : v == "" ? v : char.ToUpperInvariant(v[0]) + v.Substring(1); }
        public static string Title(Core.Choice c) { string t = c.Text.Replace("Core-Provided ", "").Replace("Preferred ", ""); int at = t.IndexOf(" ("); return at > 3 ? t.Substring(0, at) : t; }
        public static void Next(Core.Choice c)
        {
            string v = Value(c.Key); int at = Math.Max(0, Array.IndexOf(c.Values, v)); at = (at + 1) % c.Values.Length; if (c.Values[at] == (First(c.Key) ?? c.Values[0])) Store.Settings.CoreOptions.Remove(c.Key); else Store.Settings.CoreOptions[c.Key] = c.Values[at]; Store.SaveSettings(); var n = Now; if (n != null) n.core.Changed = true;
        }

        // ---- buttons
        static string Slot(Unit u, int player, Press p) { return u.Platform + "|" + player + "|" + p.Id; }
        public static string Button(Unit u, int player, Press p) { string v; return Store.Settings.CoreButtons.TryGetValue(Slot(u, player, p), out v) ? v : p.Usual; }
        // Gives the button that lost this one, or null.
        public static string Button(Unit u, int player, Press p, string pad)
        {
            string lost = null; if (pad != "") foreach (var o in u.Buttons) if (o != p && Button(u, player, o) == pad) { Store.Settings.CoreButtons[Slot(u, player, o)] = ""; lost = o.Text; } Store.Settings.CoreButtons[Slot(u, player, p)] = pad; Store.SaveSettings(); var n = Now; if (n != null) n.Learn(); return lost;
        }
        public static void Usual(Unit u, int player) { foreach (var p in u.Buttons) Store.Settings.CoreButtons.Remove(Slot(u, player, p)); Store.SaveSettings(); var n = Now; if (n != null) n.Learn(); }
        static readonly Dictionary<string, uint> bits = new Dictionary<string, uint> { { "Up", 1 }, { "Down", 2 }, { "Left", 4 }, { "Right", 8 }, { "Start", 16 }, { "Back", 32 }, { "LS", 64 }, { "RS", 128 }, { "LB", 256 }, { "RB", 512 }, { "A", 4096 }, { "B", 8192 }, { "X", 16384 }, { "Y", 32768 } };
        static bool Held(Native.Pad p, string n)
        {
            uint bit; if (n == "") return false; if (bits.TryGetValue(n, out bit)) return (p.Buttons & bit) != 0; if (n == "LT") return p.LT > 60; if (n == "RT") return p.RT > 60; int x = n[0] == 'R' ? p.RX : p.LX, y = n[0] == 'R' ? p.RY : p.LY; const int far = 14000;
            return n.EndsWith("up") ? y > far : n.EndsWith("down") ? y < -far : n.EndsWith("left") ? x < -far : n.EndsWith("right") && x > far;
        }
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);

        // ---- the game being played
        public static volatile Player Now;
        public readonly Game Game; readonly Unit unit; public readonly Core core; public volatile bool Shown; public Func<bool> Typing = () => false; bool failed;
        volatile Tuple<Press, string>[][] map; readonly int[] pad = { -1, -1 }; long looked = -9999; readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew(); readonly int[] held = new int[2]; volatile bool calm;
        public Player(Game g) { Game = g; unit = Of(g.Platform); core = new Core(Dll(unit)) { Want = Value, Button = (port, id) => (short)(held[port] >> id & 1), Older = Older }; core.Poll = Poll; Learn(); }
        void Learn() { map = new[] { 1, 2 }.Select(n => unit.Buttons.Select(p => Tuple.Create(p, Button(unit, n, p))).ToArray()).ToArray(); }
        // ready: null, or what went wrong. ended comes only after a start that went well.
        public void Start(Func<bool> go, Action<string> ready, Action<string> ended)
        {
            core.Go = go; core.Ended = e => { if (Now == this) Now = null; if (!failed) ended(e); }; Now = this; core.Start(Game.Rom, Path.Combine(Cores, "system"), Folder(unit.Platform), e => { failed = e != null; if (failed && Now == this) Now = null; ready(e); });
        }
        // What was held when the game comes to the front was meant for the menu.
        public void Calm() { calm = true; }
        void Poll()
        {
            Native.Pad p; if (clock.ElapsedMilliseconds - looked > 2000) { looked = clock.ElapsedMilliseconds; int n = 0; pad[0] = pad[1] = -1; for (int i = 0; i < 4 && n < 2; i++) if (Native.XInputGetState(i, out p) == 0) pad[n++] = i; }
            bool any = false, keys = Typing();
            for (int n = 0; n < 2; n++)
            {
                int h = 0; if (pad[n] >= 0) { if (Native.XInputGetState(pad[n], out p) == 0) { foreach (var m in map[n]) if (Held(p, m.Item2)) h |= 1 << m.Item1.Id; if (Held(p, "Up") || Held(p, "L-up")) h |= 16; if (Held(p, "Down") || Held(p, "L-down")) h |= 32; if (Held(p, "Left") || Held(p, "L-left")) h |= 64; if (Held(p, "Right") || Held(p, "L-right")) h |= 128; } else looked = -9999; }
                if (n == 0 && keys) { foreach (var b in unit.Buttons) if (GetAsyncKeyState(b.Key) < 0) h |= 1 << b.Id; for (int i = 0; i < 4; i++) if (GetAsyncKeyState(new[] { 0x26, 0x28, 0x25, 0x27 }[i]) < 0) h |= 16 << i; }
                any |= h != 0; held[n] = calm ? 0 : h;
            }
            if (!any) calm = false;
        }
        internal void Hold(int buttons, int ms) { core.Button = (port, id) => (short)(port == 0 ? buttons >> id & 1 : 0); Thread.Sleep(ms); core.Button = (port, id) => (short)(held[port] >> id & 1); }       // tests

        // The first time, a save made with Mednafen is taken along; its file stays as it is.
        byte[] Older(int size)
        {
            try { string exe = Emulator.Exe(Store.Console(unit.Platform)); if (exe == "" || Emulator.Name(exe) != "mednafen") return null; string d = Path.Combine(Emulator.Home(exe), "sav"), name = Path.GetFileNameWithoutExtension(Game.Rom); if (!Directory.Exists(d)) return null; var f = new DirectoryInfo(d).GetFiles("*.sav").Where(x => x.Name.StartsWith(name + ".", StringComparison.OrdinalIgnoreCase) && x.Length == size).OrderByDescending(x => x.LastWriteTimeUtc).FirstOrDefault(); if (f == null) return null; Store.Log("Save taken along from Mednafen: " + f.Name); return File.ReadAllBytes(f.FullName); }
            catch (Exception e) { Store.Log("Save: " + e.Message); return null; }
        }
        // Lounge closes in the middle of a game: where it was is kept for the next time.
        public void Close() { core.Keep(-1); core.Ended = null; core.Stop(3000); if (Now == this) Now = null; }
        // True when the game went on from there.
        public bool GoOn() { string f = core.StateFile(-1); if (!File.Exists(f)) return false; bool ok = core.Fetch(-1); try { if (ok) File.Delete(f); else { string old = f + ".unread"; if (File.Exists(old)) File.Delete(old); File.Move(f, old); } } catch (IOException e) { Store.Log("State: " + e.Message); } return ok; }

        // What the overlay offers.
        public static Emulator.Kit KitFor(string platform)
        {
            var u = Of(platform); var k = new Emulator.Kit { Name = u.Name, Slots = 3 }; Func<Player> n = () => Now;
            k.Keep = s => { var p = n(); return p != null && p.core.Keep(s); }; k.Fetch = s => { var p = n(); return p != null && p.core.Fetch(s); }; k.When = s => { var p = n(); if (p == null) return null; string f = p.core.StateFile(s); return File.Exists(f) ? File.GetLastWriteTime(f) : (DateTime?)null; };
            k.Tools.Add(new Emulator.Tool { Text = "Fast forward", Show = () => n() != null && n().core.Fast ? "On" : "Off", Run = () => { if (n() != null) n().core.Fast = !n().core.Fast; } });
            k.Tools.Add(new Emulator.Tool { Text = "Smooth picture", Show = () => Store.Settings.SmoothCore ? "On" : "Off", Run = () => { Store.Settings.SmoothCore = !Store.Settings.SmoothCore; Store.SaveSettings(); } });
            var now = Now; if (now != null && now.unit == u) foreach (var c in u.Main.Select(m => now.core.Choices.FirstOrDefault(x => x.Key == m)).Where(x => x != null)) { var o = c; k.Tools.Add(new Emulator.Tool { Text = Title(o), Show = () => Say(o), Run = () => Next(o) }); }
            k.Tools.Add(new Emulator.Tool { Text = "Reset the console", Ask = true, Run = () => { if (n() != null) n().core.Reset(); } }); return k;
        }
    }

    partial class MainWindow
    {
        readonly Grid game = new Grid { Background = Brushes.Black, Visibility = Visibility.Collapsed, ClipToBounds = true }; readonly Frame frame = new Frame(); readonly Image screen = new Image { Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        readonly Display display = new Display { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top }; bool direct; readonly DispatcherTimer look = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        WriteableBitmap bitmap; int seen; double shape; Rect place; bool drawing, smooth; DateTime began;
        bool InGame { get { return game.Visibility == Visibility.Visible; } }

        void ShowGame(bool on)
        {
            var p = Player.Now; if (p == null) on = false; if (on) { EndStarting(); Arrange(p); }
            game.Visibility = on ? Visibility.Visible : Visibility.Collapsed; if (p != null) { if (on) p.Calm(); p.Shown = on; } frame.Run(on && Stage.Framed(p.Game.Platform));
            if (on != drawing) { drawing = on; if (on) look.Start(); else { look.Stop(); CompositionTarget.Rendering -= Draw; } } if (!on) { bitmap = null; screen.Source = null; }
            bool alive = !on && front; Orb.Run(alive && Look.Now == Look.Xbox); scenery.Run(alive); clock.Run(alive); Pace(alive); Hear(); if (on) { stirred = DateTime.UtcNow; Cursor = Cursors.None; }
        }
        void Arrange(Player p)
        {
            shape = p.core.Aspect; smooth = Store.Settings.SmoothCore; bool framed = Stage.Framed(p.Game.Platform); double s = Scale, wide = ActualWidth / s, high = ActualHeight / s, a = shape;
            if (framed) place = Surround.Hole(wide, a); else { double w = Math.Min(wide, high * a); place = new Rect((wide - w) / 2, (high - w / a) / 2, w, w / a); }
            bool d = direct && !display.Failed; CompositionTarget.Rendering -= Draw; if (!d) CompositionTarget.Rendering += Draw; if (!game.Children.Contains(screen)) { game.Children.Add(screen); game.Children.Add(display); }
            screen.Visibility = d ? Visibility.Collapsed : Visibility.Visible; display.Visibility = d ? Visibility.Visible : Visibility.Collapsed; display.Width = place.Width; display.Height = place.Height; display.Margin = new Thickness(place.X, place.Y, 0, 0); game.Children.Remove(frame); if (framed) { frame.Dress(p.Game, place, stage.Hint()); game.Children.Insert(0, frame); } screen.Width = place.Width; screen.Height = place.Height; screen.Margin = new Thickness(place.X, place.Y, 0, 0); RenderOptions.SetBitmapScalingMode(screen, Store.Settings.SmoothCore ? BitmapScalingMode.Linear : BitmapScalingMode.NearestNeighbor); frame.Run(framed);
        }
        void Draw(object o, EventArgs e)
        {
            var p = Player.Now; if (p == null) return; var c = p.core;
            lock (c.Gate)
            {
                if (c.Wide == 0 || c.Fresh == seen && bitmap != null) return; seen = c.Fresh; if (bitmap == null || bitmap.PixelWidth != c.Wide || bitmap.PixelHeight != c.High || bitmap.Format != c.Format) screen.Source = bitmap = new WriteableBitmap(c.Wide, c.High, 96, 96, c.Format, null);
                bitmap.WritePixels(new Int32Rect(0, 0, c.Wide, c.High), c.Picture, c.Pitch, 0);
            }
        }
        // The core is ready. The console's sign gets its moment, then the game comes in.
        async void GameIn(Player p)
        {
            bool on = await Task.Run(() => p.GoOn()); int left = 1300 - (int)(DateTime.UtcNow - began).TotalMilliseconds; if (left > 0 && !Ui.NoAnim) await Task.Delay(left); if (Player.Now != p) return;
            if (starting.Visibility == Visibility.Visible) { Fade(0, 1, 220); await Task.Delay(Ui.NoAnim ? 1 : 240); if (Player.Now != p) { Fade(1, 0, 1); return; } if (starting.Visibility == Visibility.Visible) ShowGame(true); Fade(1, 0, 320); } if (!InGame) Pause.Freeze(p.Game); if (on) Toast("Going on where you left off");
        }
        Rect GamePicture() { if (!InGame || !Stage.Framed(runner.Current.Platform)) return Rect.Empty; double k = Scale * PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11; return new Rect(Math.Round(place.X * k), Math.Round(place.Y * k), Math.Floor(place.Width * k), Math.Floor(place.Height * k)); }
        void SetUpPlayer()
        {
            look.Tick += (s, e) => { var p = Player.Now; if (p != null && InGame && (Math.Abs(p.core.Aspect - shape) > .001 || smooth != Store.Settings.SmoothCore || display.Failed && display.IsVisible)) Arrange(p); }; direct = !test; runner.Prepare = p => { if (direct) p.core.Screen = display; };
            runner.ToInner = () => { Pause.Wake(); ShowGame(true); if (!test) Native.Focus(handle); Status(); }; runner.Failed = e => Post(() => { EndStarting(); Status(); Toast(e); });
            runner.Go = g => { var p = Player.Now; return p != null && p.Shown && !Pause.On && (front || test || over.Open) && (!over.Open || g.State.NoPause); }; runner.Typing = () => front && !over.Open; Pause.Inside = () => Player.Now != null;
        }

        // ---- menus
        void CoreMenu(Player.Unit u, bool all = false)
        {
            var list = Player.Choices(u); if (list == null) { Toast("Quit the game first"); return; }
            menu.Show(all ? "All settings of " + u.Name : "Settings of " + u.Name, "For " + u.Platform + " games. Some take effect the next time a game starts.", () =>
            {
                var m = (all ? list : u.Main.Select(k => list.FirstOrDefault(c => c.Key == k)).Where(c => c != null)).Select(c => I(Player.Title(c), () => Player.Next(c), Player.Say(c), true)).ToList();
                if (!all) { m.Insert(0, I("Smooth picture", () => { Store.Settings.SmoothCore = !Store.Settings.SmoothCore; Store.SaveSettings(); }, Store.Settings.SmoothCore ? "On" : "Off", true)); m.Add(I("All settings", () => CoreMenu(u, true), list.Count.ToString(), true)); m.Add(I("Put all back", () => { foreach (var c in list) Store.Settings.CoreOptions.Remove(c.Key); Store.SaveSettings(); Toast("Everything is as " + u.Name + " comes"); }, null, true)); } return m;
            });
        }
        static string PadName(string s) { return s == "" ? "None" : s == "Back" ? "View" : s == "Start" ? "Menu" : s == "LS" || s == "RS" ? s[0] + " stick, pressed" : s.Contains("-") ? s[0] + " stick " + s.Substring(2) : s.Length > 2 ? "D-pad " + s.ToLowerInvariant() : s; }
        void CorePads(Player.Unit u, int player = 1)
        {
            menu.Show(u.Platform + (player == 2 ? " player 2" : " buttons"), "Choose one, then press the button that should do it. The D-pad and the left stick always steer.", () =>
            {
                var m = u.Buttons.Select(b => I(b.Text, () => CoreAsk(u, player, b), PadName(Player.Button(u, player, b)), true)).ToList();
                m.Insert(0, I("Usual layout", () => { Player.Usual(u, player); Toast("The usual layout is set"); }, null, true)); if (player == 1) m.Insert(1, I("Player 2", () => CorePads(u, 2), null, true)); return m;
            });
        }
        void CoreAsk(Player.Unit u, int player, Player.Press b)
        {
            object level = null; var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) }; var end = DateTime.UtcNow.AddSeconds(8); Action stop = () => { t.Stop(); pads.Catch = null; }; Action done = () => { stop(); if (menu.Token == level) menu.Back(); }; Action<string> set = v => { string lost = Player.Button(u, player, b, v); if (lost != null) Toast(lost + " has no button now"); };
            menu.Show("Press the button for " + b.Text, u.Platform + (player == 2 ? ", player 2" : "") + ". It is " + PadName(Player.Button(u, player, b)) + " now. Without a press, nothing changes after 8 seconds.", () => new List<MenuItemDef> { I("Leave it", done, null, true), I("No button", () => { set(""); done(); }, null, true) }); level = menu.Token;
            t.Tick += (s, e) => { if (menu.Token != level) stop(); else if (DateTime.UtcNow > end) done(); }; t.Start(); pads.Catch = got => Post(() => { if (menu.Token != level || !t.IsEnabled) return; Sound.Ok(); set(got); done(); });
        }
    }
}
