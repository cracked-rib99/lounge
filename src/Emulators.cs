using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Lounge
{
    // What Lounge knows about each emulator beyond how to start it: where it keeps things, what it still needs, and its save state keys.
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
            if (exe == "") return "No emulator"; if (!File.Exists(exe)) return "Emulator missing";
            if (Name(exe) == "xemu" && XboxFiles(exe).Count > 0) return "Needs Xbox files";
            return Name(exe) == "duckstation" && !HasBios(Path.Combine(Home(exe), "bios")) ? "Needs a BIOS" : null;
        }
        // The files from an Xbox that xemu is set to use, but which are not there.
        public static List<string> XboxFiles(string exe)
        {
            string own = Path.Combine(Path.GetDirectoryName(exe), "xemu.toml"), toml = File.Exists(own) ? own : Path.Combine(Roaming, "xemu", "xemu", "xemu.toml"); var l = new List<string>();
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

        // ---- save states: Lounge presses the emulator's own keys, on a high slot, so states made by hand are left alone
        public class Keys { public int[][] Save, Load; public string Why; }      // each press: the key, then what is held with it. Why: the reason there are none
        const int Shift = 0x10, Ctrl = 0x11, F1 = 0x70;
        const string SaveBind = "SaveStateToSlot9", LoadBind = "LoadStateFromSlot9", SaveWith = "Keyboard/Control & Keyboard/F7", LoadWith = "Keyboard/Control & Keyboard/F11";
        static string Pcsx2Ini(string exe) { return Path.Combine(Home(exe), "inis", "PCSX2.ini"); }
        public static Keys StateKeys(string platform)
        {
            if (Consoles.Of(platform) == null) return null; string exe = Exe(Store.Console(platform)); if (exe == "") return null; Func<int, int[]> f = n => new[] { F1 + n - 1 };
            switch (Name(exe))
            {
                case "mednafen":
                    string cfg = Path.Combine(Home(exe), "mednafen.cfg"); if (File.Exists(cfg)) { string all = File.ReadAllText(cfg); foreach (var k in new[] { "9 keyboard 0x0 38", "save_state keyboard 0x0 62", "load_state keyboard 0x0 64" }) if (!Regex.IsMatch(all, @"(?m)^command\." + Regex.Escape(k) + @"\s*$")) return new Keys { Why = "Its keys were changed" }; }
                    return new Keys { Save = new[] { new[] { (int)'9' }, f(5) }, Load = new[] { new[] { (int)'9' }, f(7) } };
                case "dolphin":
                    string hot = Path.Combine(Home(exe), "Config", "Hotkeys.ini"); if (File.Exists(hot) && !Regex.IsMatch(File.ReadAllText(hot), @"Save State Slot 8\s*=\s*.*Shift.*F8", RegexOptions.IgnoreCase)) return new Keys { Why = "Its keys were changed" };
                    return new Keys { Save = new[] { new[] { F1 + 7, Shift } }, Load = new[] { f(8) } };
                case "pcsx2": return Ini(Pcsx2Ini(exe), "Hotkeys", SaveBind) == SaveWith && Ini(Pcsx2Ini(exe), "Hotkeys", LoadBind) == LoadWith ? new Keys { Save = new[] { new[] { F1 + 6, Ctrl } }, Load = new[] { new[] { F1 + 10, Ctrl } } } : new Keys { Why = "Set up" };
                case "duckstation": string s = Ini(Path.Combine(Home(exe), "settings.ini"), "Hotkeys", "SaveSelectedSaveState"), l = Ini(Path.Combine(Home(exe), "settings.ini"), "Hotkeys", "LoadSelectedSaveState"); if ((s ?? "Keyboard/F2") != "Keyboard/F2" || (l ?? "Keyboard/F1") != "Keyboard/F1") return new Keys { Why = "Its keys were changed" }; return new Keys { Save = new[] { f(2) }, Load = new[] { f(1) } };
                case "ppsspp": return new Keys { Save = new[] { f(2) }, Load = new[] { f(4) } };
                case "rmg": return new Keys { Save = new[] { new[] { (int)'9', Ctrl }, f(5) }, Load = new[] { new[] { (int)'9', Ctrl }, f(7) } };
                default: return new Keys { Why = "Not with " + Path.GetFileNameWithoutExtension(exe) };
            }
        }
        public static bool CanSetUp(string platform) { return Name(Exe(Store.Console(platform))) == "pcsx2"; }
        // PCSX2 has no keyboard keys for this slot, so two are added to its settings. It writes them anew when it closes, so it must not be running.
        public static string SetUp(string platform)
        {
            string exe = Exe(Store.Console(platform)), ini = Pcsx2Ini(exe); if (!File.Exists(ini)) return "PCSX2 has no settings yet. Start it once first.";
            if (System.Diagnostics.Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)).Length > 0) return "Close PCSX2 first.";
            var lines = File.ReadAllLines(ini).ToList(); int at = lines.FindIndex(x => x.Trim() == "[Hotkeys]"); if (at < 0) { lines.Add("[Hotkeys]"); at = lines.Count - 1; }
            int end = lines.FindIndex(at + 1, x => x.TrimStart().StartsWith("[")); if (end < 0) end = lines.Count;
            for (int i = end - 1; i > at; i--) if (Regex.IsMatch(lines[i], @"^\s*(" + SaveBind + "|" + LoadBind + @")\s*=")) return "Slot 9 already has other keys in PCSX2.";
            File.Copy(ini, ini + ".before-lounge", true); lines.InsertRange(at + 1, new[] { SaveBind + " = " + SaveWith, LoadBind + " = " + LoadWith }); File.WriteAllLines(ini, lines, new UTF8Encoding(false)); return null;
        }
        // Off the UI thread. Never types into anything but the game.
        public static bool Press(int[][] keys, Func<bool> front)
        {
            for (int i = 0; i < 20 && !front(); i++) Thread.Sleep(50); if (!front()) return false; Thread.Sleep(350);
            foreach (var k in keys) { if (!front()) return false; Native.Hold(k); Thread.Sleep(120); } return true;
        }
    }
}
