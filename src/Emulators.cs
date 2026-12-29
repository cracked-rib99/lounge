using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Lounge
{
    // What Lounge knows about each emulator beyond how to start it: where it keeps things, what it still needs, and the keys it answers to.
    static class Emulator
    {
        static string Docs { get { return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments); } }
        static string Roaming { get { return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData); } }
        static string Local { get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); } }
        public static string Exe(ConsoleConfig c) { return Environment.ExpandEnvironmentVariables(c.Exe ?? ""); }
        public static string Name(string exe)
        {
            string n = Path.GetFileNameWithoutExtension(exe ?? "").ToLowerInvariant(); return new[] { "pcsx2", "dolphin", "duckstation", "mednafen", "ppsspp", "rmg", "xemu" }.FirstOrDefault(n.StartsWith) ?? n;
        }
        // The folder with its settings, cards and states.
        public static string Home(string exe)
        {
            string dir = Path.GetDirectoryName(exe); Func<string, bool> has = f => File.Exists(Path.Combine(dir, f)); Func<string[], string> first = p => p.FirstOrDefault(Directory.Exists) ?? p[0];
            switch (Name(exe))
            {
                case "pcsx2": return has("portable.ini") || has("portable.txt") ? dir : Path.Combine(Docs, "PCSX2");
                case "duckstation": return has("portable.txt") ? dir : first(new[] { Path.Combine(Docs, "DuckStation"), Path.Combine(Local, "DuckStation") });
                case "dolphin": return has("portable.txt") ? Path.Combine(dir, "User") : first(new[] { Path.Combine(Roaming, "Dolphin Emulator"), Path.Combine(Docs, "Dolphin Emulator") });
                case "ppsspp": return Directory.Exists(Path.Combine(dir, "memstick")) || !has("installed.txt") ? Path.Combine(dir, "memstick") : Path.Combine(Docs, "PPSSPP");
                default: return dir;
            }
        }
        public static string Ini(string file, string section, string key)
        {
            if (!File.Exists(file)) return null; bool on = false;
            foreach (var line in File.ReadAllLines(file)) { string s = line.Trim(); if (s.StartsWith("[")) on = s.Equals("[" + section + "]", StringComparison.OrdinalIgnoreCase); else if (on) { int e = s.IndexOf('='); if (e > 0 && s.Substring(0, e).Trim() == key) return s.Substring(e + 1).Trim(); } }
            return null;
        }

        // ---- ready to play
        const long PS1 = 0x80000, PS2 = 0x400000, PS3 = 0x3E66F0;
        // What stops a console's games from starting, or null.
        public static string Needs(string platform)
        {
            if (Consoles.Of(platform) == null) return null; var c = Store.Console(platform); string exe = Exe(c);
            if (Player.On(platform)) return platform == "Xbox" && Bring.NoXbox() && !(Name(exe) == "xemu" && File.Exists(exe) && XboxFiles(exe).All(f => f.StartsWith("Hard disk"))) ? "Needs Xbox files" : null;
            if (exe == "") return MainWindow.NoCore(platform) ? "Core missing" : "No emulator"; if (!File.Exists(exe)) return "Emulator missing";
            if (Name(exe) == "xemu" && XboxFiles(exe).Count > 0) return "Needs Xbox files";
            return Name(exe) == "duckstation" && !HasBios(Path.Combine(Home(exe), "bios")) ? "Needs a BIOS" : null;
        }
        public static string XboxToml(string exe) { string own = Path.Combine(Path.GetDirectoryName(exe), "xemu.toml"); return File.Exists(own) ? own : Path.Combine(Roaming, "xemu", "xemu", "xemu.toml"); }
        // The files from an Xbox that xemu is set to use, but which are not there.
        public static List<string> XboxFiles(string exe)
        {
            string toml = XboxToml(exe); var l = new List<string>();
            foreach (var k in new[] { "bootrom_path|MCPX boot ROM", "flashrom_path|BIOS", "hdd_path|Hard disk" }) { var p = k.Split('|'); string f = (Ini(toml, "sys.files", p[0]) ?? "").Trim('\'', '"'); if (f == "" || !File.Exists(f)) l.Add(p[1] + "|" + (f == "" ? "not chosen" : f)); }
            return l;
        }
        static bool HasBios(string dir) { return Directory.Exists(dir) && new DirectoryInfo(dir).GetFiles().Any(f => f.Length == PS1 || f.Length == PS2 || f.Length == PS3); }
        // DuckStation can start PlayStation games with the BIOS of a PlayStation 2. These are the ones PCSX2 has.
        public static List<string> SpareBios()
        {
            string exe = Exe(Store.Console("PlayStation 2")); if (exe == "" || !File.Exists(exe)) return new List<string>(); string dir = Path.Combine(Home(exe), "bios");
            return Directory.Exists(dir) ? Directory.GetFiles(dir).Where(f => new FileInfo(f).Length == PS2).OrderBy(f => f).ToList() : new List<string>();
        }
        public static void UseBios(string file)
        {
            string dir = Path.Combine(Home(Exe(Store.Console("PlayStation"))), "bios"); Directory.CreateDirectory(dir); string to = Path.Combine(dir, Path.GetFileName(file)); if (!File.Exists(to)) File.Copy(file, to);
        }

        // ---- what the overlay can ask of an emulator. Lounge presses the emulator's own keys; states go to high slots, so the ones made by hand are left alone
        public class Tool { public string Text, Note; public int[][] Press; public bool Ask; public Action Run; public Func<string> Show; }      // each press: the key, then what is held with it. Ask: it loses progress
        public class Kit { public Func<int, bool> Keep, Fetch; public Func<int, DateTime?> When; public string Name, Why; public int Slots = 1; public Func<int, int[][]> Save, Load; public List<Tool> Tools = new List<Tool>(); }     // Why: the reason states cannot be used. Slots count from 0
        const int Shift = 0x10, Ctrl = 0x11, Esc = 0x1B;
        static int F(int n) { return 0x6F + n; }
        static int[][] One(params int[] k) { return new[] { k }; }
        // Keyboards end at F12, so F13 to F22 never clash with what is typed or already set.
        const int First = 13; static readonly string[] Slot3 = { "9", "8", "7" };
        class Bind { public string Section, Key, Value; }
        static List<Bind> Wanted(string name)
        {
            bool duck = name == "duckstation"; var l = new List<Bind>(); int n = First; Action<string, string> add = (sec, key) => l.Add(new Bind { Section = sec, Key = key, Value = "Keyboard/F" + n++ });
            foreach (var k in Slot3) { add("Hotkeys", (duck ? "SaveGameState" : "SaveStateToSlot") + k); add("Hotkeys", (duck ? "LoadGameState" : "LoadStateFromSlot") + k); }
            add("Hotkeys", duck ? "ToggleFastForward" : "ToggleTurbo"); add("Hotkeys", duck ? "Reset" : "ResetVM"); add("Hotkeys", duck ? "OpenQuickMenu" : "OpenPauseMenu"); add(duck ? "Controller1" : "Pad1", duck ? "ButtonAnalog" : "Analog"); return l;
        }
        // The Home button belongs to the overlay, so it may not do something in the emulator as well.
        static bool IsHome(string value) { return Regex.IsMatch(value, @"^((SDL|XInput)-\d+/Guide|Controller\d+/Button5)$"); }
        static string Settings(string exe)
        {
            string h = Home(exe); switch (Name(exe)) { case "pcsx2": return Path.Combine(h, "inis", "PCSX2.ini"); case "duckstation": return Path.Combine(h, "settings.ini"); case "ppsspp": return Path.Combine(h, "PSP", "SYSTEM", "controls.ini"); case "mednafen": return Path.Combine(h, "mednafen.cfg"); default: return null; }
        }
        static List<Bind> Lines(string file)
        {
            var l = new List<Bind>(); string sec = ""; if (File.Exists(file)) foreach (var raw in File.ReadAllLines(file)) { string t = raw.Trim(); int e = t.IndexOf('='); if (t.StartsWith("[")) sec = t.Trim('[', ']'); else l.Add(new Bind { Section = sec, Key = e < 0 ? "" : t.Substring(0, e).Trim(), Value = e < 0 ? t : t.Substring(e + 1).Trim() }); } return l;
        }
        const string PspHome = "20-3";
        static bool Prepared(string exe)
        {
            var l = Lines(Settings(exe)); if (l.Count == 0) return false;
            switch (Name(exe))
            {
                case "pcsx2": case "duckstation": return Wanted(Name(exe)).All(w => l.Any(x => x.Section == w.Section && x.Key == w.Key && x.Value == w.Value)) && !l.Any(x => IsHome(x.Value));
                case "ppsspp": return !l.Any(x => x.Value.Split(',').Contains(PspHome));
                case "mednafen": return l.Any(x => x.Value == "fftoggle 1");
                default: return true;
            }
        }
        public static Kit KitOf(string platform)
        {
            if (Player.On(platform)) return Player.KitFor(platform); if (Consoles.Of(platform) == null) return null; string exe = Exe(Store.Console(platform)); if (exe == "") return null; var k = new Kit(); string name = Name(exe);
            switch (name)
            {
                case "mednafen":
                    k.Name = "Mednafen"; k.Slots = 3; k.Save = s => new[] { new[] { '9' - s }, new[] { F(5) } }; k.Load = s => new[] { new[] { '9' - s }, new[] { F(7) } }; string cfg = Settings(exe), all = File.Exists(cfg) ? File.ReadAllText(cfg) : "";
                    Func<string, bool> same = b => all == "" || Regex.IsMatch(all, @"(?m)^command\." + Regex.Escape(b) + @"\s*$");
                    if (!new[] { "9 keyboard 0x0 38", "8 keyboard 0x0 37", "7 keyboard 0x0 36", "save_state keyboard 0x0 62", "load_state keyboard 0x0 64" }.All(same)) k.Why = "Its keys were changed";
                    if (Prepared(exe) && same("fast_forward keyboard 0x0 53")) k.Tools.Add(new Tool { Text = "Fast forward", Note = "On / off", Press = One(Native.KeyAt(0x29)) });
                    if (same("reset keyboard 0x0 67")) k.Tools.Add(new Tool { Text = "Reset the console", Press = One(F(10)), Ask = true }); return k;
                case "dolphin":
                    k.Name = "Dolphin"; k.Slots = 3; k.Save = s => One(F(8 - s), Shift); k.Load = s => One(F(8 - s));
                    string hot = Path.Combine(Home(exe), "Config", "Hotkeys.ini"); if (File.Exists(hot) && !Regex.IsMatch(File.ReadAllText(hot), @"Save State Slot 8\s*=\s*.*Shift.*F8", RegexOptions.IgnoreCase)) k.Why = "Its keys were changed"; return k;
                case "pcsx2": case "duckstation":
                    bool duck = name == "duckstation"; k.Name = duck ? "DuckStation" : "PCSX2"; if (!Prepared(exe)) { k.Why = "Set up"; return k; }
                    k.Slots = 3; k.Save = s => One(F(First + s * 2)); k.Load = s => One(F(First + 1 + s * 2)); int n = First + 6;
                    k.Tools.Add(new Tool { Text = "Fast forward", Note = "On / off", Press = One(F(n)) }); k.Tools.Add(new Tool { Text = duck ? "Sticks" : "Analog mode", Note = "On / off", Press = One(F(n + 3)) });
                    if (k.Name == "PCSX2") k.Tools.Add(new Tool { Text = k.Name + " menu", Press = One(F(n + 2)) }); /* DuckStation knows this key but shows no menu for it */ k.Tools.Add(new Tool { Text = "Reset the console", Press = One(F(n + 1)), Ask = true }); return k;
                case "ppsspp":
                    k.Name = "PPSSPP"; k.Save = s => One(F(2)); k.Load = s => One(F(4)); k.Tools.Add(new Tool { Text = "Fast forward", Note = "On / off", Press = One(0xC0) }); k.Tools.Add(new Tool { Text = "PPSSPP menu", Note = "All slots, settings", Press = One(Esc) }); return k;
                case "rmg":
                    k.Name = "RMG"; k.Slots = 3; k.Save = s => new[] { new[] { '9' - s, Ctrl }, new[] { F(5) } }; k.Load = s => new[] { new[] { '9' - s, Ctrl }, new[] { F(7) } };
                    k.Tools.Add(new Tool { Text = "Fast forward", Note = "On / off", Press = One(F(4)) }); k.Tools.Add(new Tool { Text = "Reset the console", Press = One(F(1)), Ask = true }); return k;
                default: k.Name = Path.GetFileNameWithoutExtension(exe); k.Why = "Not with " + k.Name; return k;
            }
        }
        public static bool CanSetUp(string platform) { string exe = Exe(Store.Console(platform)), f = exe == "" ? null : Settings(exe); return f != null && File.Exists(f) && !Prepared(exe); }
        // Adds the keys above to the emulator's own settings and takes the Home button out. It writes them anew when it closes, so it must not be running. Null when all went well.
        public static string SetUp(string platform)
        {
            string exe = Exe(Store.Console(platform)), name = Name(exe), ini = Settings(exe), title = Path.GetFileNameWithoutExtension(exe); if (ini == null || !File.Exists(ini)) return title + " has no settings yet. Start it once first.";
            if (Prepared(exe)) return null; if (System.Diagnostics.Process.GetProcessesByName(title).Length > 0) return "Close " + title + " first.";
            var raw = Encoding.GetEncoding(28591); string text = File.ReadAllText(ini, raw), nl = text.Contains("\r\n") ? "\r\n" : "\n"; var lines = text.Replace("\r\n", "\n").Split('\n').ToList();     // byte for byte, but for the lines that change
            if (name == "mednafen") { int at = lines.FindIndex(x => x.Trim() == "fftoggle 0"); if (at < 0) return "Its fast forward setting was not found."; lines[at] = "fftoggle 1"; }
            else if (name == "ppsspp") { for (int i = 0; i < lines.Count; i++) { int e = lines[i].IndexOf('='); if (e > 0 && lines[i].Substring(e + 1).Split(',').Any(v => v.Trim() == PspHome)) lines[i] = lines[i].Substring(0, e + 1) + " " + string.Join(",", lines[i].Substring(e + 1).Split(',').Select(v => v.Trim()).Where(v => v != PspHome)); } }
            else
            {
                var want = Wanted(name); if (Lines(ini).Any(x => want.Any(w => w.Value == x.Value && (w.Key != x.Key || w.Section != x.Section)))) return "Some of the keys F13 to F22 are already used in " + title + ".";
                lines.RemoveAll(x => { int e = x.IndexOf('='); return e > 0 && IsHome(x.Substring(e + 1).Trim()); });
                foreach (var group in want.GroupBy(w => w.Section))
                {
                    int at = lines.FindIndex(x => x.Trim() == "[" + group.Key + "]"); if (at < 0) { lines.Add("[" + group.Key + "]"); at = lines.Count - 1; }
                    int end = lines.FindIndex(at + 1, x => x.TrimStart().StartsWith("[")); if (end < 0) end = lines.Count; var have = lines.GetRange(at + 1, end - at - 1).Select(x => x.Trim()).ToList();
                    lines.InsertRange(at + 1, group.Select(w => w.Key + " = " + w.Value).Where(x => !have.Contains(x)).ToList());
                }
            }
            string kept = ini + ".before-lounge"; for (int i = 2; File.Exists(kept); i++) kept = ini + ".before-lounge-" + i;
            File.Copy(ini, kept); File.WriteAllText(ini, string.Join(nl, lines), raw); return Prepared(exe) ? null : "The settings did not take.";
        }
        // Off the UI thread. Never types into anything but the game.
        public static bool Press(int[][] keys, Func<bool> front)
        {
            for (int i = 0; i < 20 && !front(); i++) Thread.Sleep(50); if (!front()) return false; Thread.Sleep(350);
            foreach (var k in keys) { if (!front()) return false; Native.Hold(k); Thread.Sleep(120); } return true;
        }
    }
}
