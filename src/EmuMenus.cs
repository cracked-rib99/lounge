using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Lounge
{
    // A file from the inside of a console. Lounge never has or fetches one; the user adds what comes from their own console.
    class Firm
    {
        public string Console, Text, About; public bool Need; public Func<List<KeyValuePair<string, string>>> Have; public Func<string, string> Add; public Action<string> Use; public Func<string> Used;     // Have: file and what it is. Add: null when it went well
        public bool There { get { return Have().Count > 0; } }
    }
    static class Firmware
    {
        const int K = 1024; static readonly Encoding raw = Encoding.GetEncoding(28591);
        static byte[] Read(string f, int most) { using (var s = File.OpenRead(f)) { var b = new byte[Math.Min(most, s.Length)]; int n = 0, k; while (n < b.Length && (k = s.Read(b, n, b.Length - n)) > 0) n += k; return b; } }
        static long Size(string f) { try { return new FileInfo(f).Length; } catch (Exception) { return -1; } }
        // What a PlayStation 2 or PlayStation BIOS says about itself, or null when it is none.
        static readonly Dictionary<string, string> seen = new Dictionary<string, string>();
        static string About(string f, Func<string, string> look) { try { var i = new FileInfo(f); string k = f + i.Length + i.LastWriteTimeUtc.Ticks, v; if (!seen.TryGetValue(k, out v)) seen[k] = v = look(f); return v; } catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; } }
        public static string Ps2(string f) { return Size(f) < 1024 * K || Size(f) > 16384 * K ? null : About(f, x => { var m = Regex.Match(raw.GetString(Read(x, 4096 * K)), @"(\d\d)(\d\d)([JAEHCTX])[CDTZ](20\d\d)\d{4}"); return !m.Success ? null : Region(m.Groups[3].Value) + " " + int.Parse(m.Groups[1].Value) + "." + m.Groups[2].Value + ", " + m.Groups[4].Value; }); }
        public static string Ps1(string f) { return Size(f) != 512 * K ? null : About(f, x => { string t = raw.GetString(Read(x, 512 * K)); var m = Regex.Match(t, @"System ROM Version (\d\.\d) \d\d/\d\d/(\d\d) ([AEJ])"); return m.Success ? Region(m.Groups[3].Value) + " " + m.Groups[1].Value + ", 19" + m.Groups[2].Value : t.Contains("Sony Computer Entertainment") ? "PlayStation BIOS" : null; }); }
        static string Region(string c) { return c == "J" ? "Japan" : c == "A" ? "America" : c == "E" ? "Europe" : c == "C" ? "China" : "Asia"; }
        static List<KeyValuePair<string, string>> In(string dir, Func<string, string> what) { var l = new List<KeyValuePair<string, string>>(); if (Directory.Exists(dir)) foreach (var f in Directory.GetFiles(dir)) { string s = what(f); if (s != null) l.Add(new KeyValuePair<string, string>(f, s)); } return l; }
        static List<KeyValuePair<string, string>> At(string f, string what) { return f != null && File.Exists(f) ? new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>(f, what) } : new List<KeyValuePair<string, string>>(); }
        static string Copy(string from, string to) { if (Path.GetFullPath(from).Equals(Path.GetFullPath(to), StringComparison.OrdinalIgnoreCase)) return null; if (File.Exists(to)) return "There is already a file of that name"; Directory.CreateDirectory(Path.GetDirectoryName(to)); File.Copy(from, to); return null; }

        public static List<Firm> All()
        {
            var l = new List<Firm>(); foreach (var pair in EmuSettings.Present())
            {
                string exe = pair.Key, home = Emulator.Home(exe), main = EmuSettings.Files(exe)[0]; var plays = pair.Value; switch (Emulator.Name(exe))
                {
                    case "pcsx2":
                        string dir = Path.Combine(home, Emulator.Ini(main, "Folders", "Bios") ?? "bios"); l.Add(new Firm { Console = "PlayStation 2", Text = "PlayStation 2 BIOS", Need = true, About = "From your own PlayStation 2. Pick the one PCSX2 should use.", Have = () => In(dir, Ps2), Used = () => { string f = Emulator.Ini(main, "Filenames", "BIOS"); return string.IsNullOrEmpty(f) ? null : Path.Combine(dir, f); },
                            Use = f => Tell(EmuSettings.Change(exe, main, "Filenames", "BIOS", Path.GetFileName(f))), Add = f => Ps2(f) == null ? "That is not a PlayStation 2 BIOS" : Copy(f, Path.Combine(dir, Path.GetFileName(f))) }); break;
                    case "duckstation":
                        string own = Emulator.Ini(main, "BIOS", "SearchDirectory"), dir1 = Path.Combine(home, string.IsNullOrEmpty(own) ? "bios" : own); Func<string, string> any = f => Ps1(f) ?? (Ps2(f) == null ? null : "PlayStation 2, " + Ps2(f));
                        l.Add(new Firm { Console = "PlayStation", Text = "PlayStation BIOS", Need = true, About = "From your own PlayStation or PlayStation 2. DuckStation picks the one for a game's region.", Have = () => In(dir1, any), Add = f => any(f) == null ? "That is not a PlayStation BIOS" : Copy(f, Path.Combine(dir1, Path.GetFileName(f))) }); break;
                    case "xemu":
                        Func<string, string> at = key => Emulator.Ini(main, "sys.files", key) == null ? null : Conf.Bare(Emulator.Ini(main, "sys.files", key)); Func<string, string, string> put = (key, f) => f.Contains("'") ? "Its path has a ' in it, which xemu cannot read" : EmuSettings.Change(exe, main, "sys.files", key, "'" + f + "'");
                        string from = "From your own Xbox. Lounge tells xemu where it is, so leave the file in its place.";
                        l.Add(new Firm { Console = "Xbox", Text = "Xbox boot ROM (MCPX)", Need = true, About = from, Have = () => At(at("bootrom_path"), "Chosen"), Add = f => { if (Size(f) != 512) return "A boot ROM is exactly 512 bytes"; var b = Read(f, 512); return b[0] != 0x33 || b[1] != 0xC0 || b[510] != 0x02 || b[511] != 0xEE ? "That is a bad copy, or not version 1.0" : put("bootrom_path", f); } });
                        l.Add(new Firm { Console = "Xbox", Text = "Xbox BIOS", Need = true, About = from, Have = () => At(at("flashrom_path"), "Chosen"), Add = f => { long n = Size(f); return n != 256 * K && n != 512 * K && n != 1024 * K ? "An Xbox BIOS is 256 KB, 512 KB or 1 MB" : put("flashrom_path", f); } });
                        l.Add(new Firm { Console = "Xbox", Text = "Xbox hard disk", Need = true, About = from, Have = () => At(at("hdd_path"), "Chosen"), Add = f => { var b = Size(f) < 4 ? new byte[4] : Read(f, 4); return !(b[0] == 'Q' && b[1] == 'F' && b[2] == 'I' && b[3] == 0xFB) && Size(f) < 1L << 30 ? "That is not a hard disk image" : put("hdd_path", f); } }); break;
                    case "dolphin":
                        if (plays.Contains("GameCube")) foreach (var r in new[] { "USA|America", "EUR|Europe", "JAP|Japan" }) { string file = Path.Combine(home, "GC", r.Split('|')[0], "IPL.bin"); l.Add(new Firm { Console = "GameCube", Text = "GameCube start-up, " + r.Split('|')[1], About = "Only for the GameCube's own start-up screen; games run without it. Turn off \u201CSkip the GameCube start-up\u201D to see it.", Have = () => At(file, "Added"), Add = f => Size(f) != 2048 * K || !raw.GetString(Read(f, 64)).Contains("Nintendo") ? "That is not a GameCube start-up file" : Copy(f, file) }); } break;
                    case "mednafen":
                        if (plays.Contains("NES")) { string disk = Path.Combine(home, Path.Combine(EmuSettings.Open(exe, main).Get("", "filesys.path_firmware") ?? "firmware", "disksys.rom")); l.Add(new Firm { Console = "NES", Text = "Famicom Disk System", About = "Only for Famicom Disk System games (.fds).", Have = () => At(disk, "Added"), Add = f => Size(f) != 8 * K ? "A Famicom Disk System BIOS is exactly 8 KB" : Copy(f, disk) }); } break;
                    case "rmg":
                        const string dd = "Rosalie's Mupen GUI Core 64DD"; foreach (var r in new[] { "64DD_JapaneseIPL|Japan", "64DD_AmericanIPL|America" }) { string key = r.Split('|')[0]; l.Add(new Firm { Console = "Nintendo 64", Text = "Nintendo 64DD, " + r.Split('|')[1], About = "Only for Nintendo 64DD disks. Leave the file in its place.", Have = () => At(EmuSettings.Open(exe, main).Get(dd, key), "Chosen"), Add = f => Size(f) != 4096 * K ? "A 64DD start-up file is exactly 4 MB" : EmuSettings.Change(exe, main, dd, key, "\"" + f + "\"") }); } break;
                }
            }
            return l.OrderBy(f => f.Need ? 0 : 1).ToList();
        }
        public static Action<string> Said; static void Tell(string error) { if (Said != null) Said(error ?? "Chosen"); }
    }

    partial class MainWindow
    {
        void EmulatorsMenu()
        {
            menu.Show("Emulators", "The settings and features of the separate programs.", () =>
            {
                var m = EmuSettings.Present().Select(p => I(EmuSettings.Title(Emulator.Name(p.Key)), () => EmuMenu(p.Key), string.Join(", ", p.Value), true)).ToList();
                if (m.Count == 0) m.Add(I("No emulator is chosen yet", () => { menu.Back(); ConsolesMenu(); }, "Consoles", true)); return m;
            });
        }
        MenuItemDef Firm() { int gone = Firmware.All().Count(f => f.Need && !f.There); return I("BIOS and system files", () => FirmMenu(null), gone == 0 ? "All there" : gone + " missing", true); }
        public void EmuMenu(string exe)
        {
            string name = EmuSettings.Title(Emulator.Name(exe)); var plays = EmuSettings.Present().Where(p => p.Key.Equals(exe, StringComparison.OrdinalIgnoreCase)).SelectMany(p => p.Value).ToList(); var main = EmuSettings.Files(exe)[0];
            menu.Show(name, !File.Exists(main) ? name + " has no settings yet. Open it once first." : EmuSettings.Running(exe) ? name + " is running. Close it before changing anything." : "Changes count from the next game you start.", () =>
            {
                var m = new List<MenuItemDef>(); if (File.Exists(main)) { m.AddRange(EmuSettings.Options(exe).Select(o => o.Group).Distinct().Select(g => I(g, () => EmuGroup(exe, g), null, true))); m.Add(I("Every setting", () => EmuFiles(exe), null, true)); }
                foreach (var x in plays.Where(PadMap.Can)) { string c = x; m.Add(I(plays.Count > 1 ? c + " buttons" : "Controller buttons", () => PadMenu(c), null, true)); }
                if (Firmware.All().Any(f => plays.Contains(f.Console))) m.Add(I("BIOS and system files", () => FirmMenu(plays), Firmware.All().Any(f => plays.Contains(f.Console) && f.Need && !f.There) ? "Missing" : "", true));
                if (Emulator.Name(exe) != "mednafen") m.Add(I("Open " + name, () => EmuOpen(exe))); m.Add(I("Open its folder", () => { if (!test) Process.Start("explorer.exe", "\"" + (Directory.Exists(Emulator.Home(exe)) ? Emulator.Home(exe) : System.IO.Path.GetDirectoryName(exe)) + "\""); }));
                var kept = EmuSettings.Files(exe).Concat(new[] { @"Config\GCPadNew.ini", @"PSP\SYSTEM\controls.ini" }.Select(f => System.IO.Path.Combine(Emulator.Home(exe), f))).Where(f => File.Exists(Conf.Kept(f))).ToList(); if (kept.Count > 0) m.Add(I("Put the old settings back", () => Confirm("Put the old settings back?", "Everything in " + name + " becomes as it was on " + kept.Min(f => File.GetLastWriteTime(Conf.Kept(f))).ToString("d MMMM yyyy") + ", before Lounge first changed a setting. Games, saves and states stay.", "Put them back", () => EmuUndo(exe, kept)), null, true)); return m;
            });
        }
        void EmuOpen(string exe) { if (test) return; try { Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = System.IO.Path.GetDirectoryName(exe) }); } catch (Exception e) { Store.Log("Open emulator: " + e.Message); Toast("It could not be opened"); } }
        void EmuUndo(string exe, List<string> files)
        {
            if (EmuSettings.Running(exe)) { Toast("Close " + EmuSettings.Title(Emulator.Name(exe)) + " first"); return; }
            try { foreach (var f in files) { if (File.Exists(f)) File.Copy(f, f + ".replaced", true); File.Copy(Conf.Kept(f), f, true); File.Delete(Conf.Kept(f)); } Toast("The old settings are back"); } catch (Exception e) { Store.Log("Old settings: " + e.Message); Toast("They could not be put back: " + e.Message); }
        }
        // True when it was changed.
        bool EmuSet(string exe, string file, string section, string key, string value) { string e = EmuSettings.Change(exe, file, section, key, value); if (e != null) Toast(e); return e == null; }
        void EmuGroup(string exe, string group)
        {
            string name = EmuSettings.Title(Emulator.Name(exe)); menu.Show(group, name, () =>
            {
                var files = new Dictionary<string, Conf>(); var m = new List<MenuItemDef>(); if (group == "Achievements")
                {
                    bool? on = EmuSettings.SignedIn(exe); if (on != null) m.Add(I("Sign-in", () => Confirm("Open " + name + " to sign in?", "RetroAchievements is signed in to in " + name + " itself, under Settings, Achievements, with your user name and password there. Lounge's own key cannot do it.", "Open " + name, () => EmuOpen(exe)), on == true ? "Saved" : "Not yet", true));
                }
                foreach (var o in EmuSettings.Options(exe).Where(o => o.Group == group))
                {
                    var opt = o; Conf c; if (!files.TryGetValue(o.File, out c)) files[o.File] = c = EmuSettings.Open(exe, o.File); string now = c.Get(o.Section, o.Key) ?? Conf.Bare(o.Default); int at = o.Choices.FindIndex(x => EmuSettings.Same(Conf.Bare(x.Key), now)); string label = at < 0 ? now : o.Choices[at].Value;
                    if (o.Choices.Count <= 3) m.Add(I(o.Text, () => EmuSet(exe, opt.File, opt.Section, opt.Key, opt.Choices[(at + 1) % opt.Choices.Count].Key), label, true));
                    else m.Add(I(o.Text, () => menu.Show(opt.Text, name, () => opt.Choices.Select((x, i) => I(x.Value, () => { if (EmuSet(exe, opt.File, opt.Section, opt.Key, x.Key)) menu.Back(); }, i == at ? "Chosen" : null, true)).ToList()), label, true));
                }
                return m;
            });
        }
        // Everything in the emulator's own files, by its own names.
        void EmuFiles(string exe)
        {
            string name = EmuSettings.Title(Emulator.Name(exe)); var unused = "apple2 cdplay demo gb gba gg lynx ngp pce pce_fast pcfx player psx sasplay sms ss ssfplay vb wswan".Split(' ');
            menu.Show("Every setting", "By the names " + name + " uses itself. If you are not sure what one does, leave it.", () => EmuSettings.Files(exe).Where(File.Exists).SelectMany(f => { var c = EmuSettings.Open(exe, f); string pre = EmuSettings.Files(exe).Length > 1 ? System.IO.Path.GetFileNameWithoutExtension(f) + ": " : ""; return c.Sections().Where(s => Emulator.Name(exe) != "mednafen" || !unused.Contains(s.Split('.')[0])).Select(s => new { s, n = c.Of(s).Count(k => !EmuSettings.Private(k.Key)) }).Where(x => x.n > 0).Select(x => I(pre + (x.s == "" ? "General" : x.s), () => EmuSection(exe, f, x.s), x.n.ToString(), true)); }).ToList());
        }
        void EmuSection(string exe, string file, string section)
        {
            menu.Show(section == "" ? "General" : section, EmuSettings.Title(Emulator.Name(exe)), () => EmuSettings.Open(exe, file).Of(section).Where(k => !EmuSettings.Private(k.Key)).Select(k =>
            {
                string sec = Emulator.Name(exe) == "mednafen" ? "" : section, v = k.Value; bool yes = v.Equals("true", StringComparison.OrdinalIgnoreCase), no = v.Equals("false", StringComparison.OrdinalIgnoreCase);
                if (yes || no) { bool big = char.IsUpper(v[0]); return I(k.Key, () => EmuSet(exe, file, sec, k.Key, yes ? (big ? "False" : "false") : (big ? "True" : "true")), yes ? "On" : "Off", true); }
                return I(k.Key, () => naming.Ask(k.Key, v, s => { double n; if (EmuSettings.Number(v, out n) && !EmuSettings.Number(s.Trim(), out n)) Toast("That one takes a number"); else if (s != v) EmuSet(exe, file, sec, k.Key, s); menu.Refresh(); }), v == "" ? "Empty" : v.Length > 34 ? v.Substring(0, 33) + "\u2026" : v, true);
            }).ToList());
        }

        // ---- BIOS and system files. consoles: only these, or all
        void FirmMenu(List<string> consoles)
        {
            Firmware.Said = Toast; menu.Show("BIOS and system files", "They come from your own consoles. Lounge does not include or download any; add yours here.", () =>
            {
                var m = Firmware.All().Where(f => consoles == null || consoles.Contains(f.Console)).Select(f => { var have = f.Have(); return I(f.Text, () => FirmPick(f), have.Count > 1 ? have.Count + " files" : have.Count == 1 ? have[0].Value : f.Need ? "Missing" : "Optional", true); }).ToList();
                if (consoles == null && EmuSettings.Present().Any(p => Emulator.Name(p.Key) == "ppsspp")) m.Add(I("PSP", () => Toast("PPSSPP needs no files from a PSP"), "Nothing needed", true)); if (m.Count == 0) m.Add(I("Nothing is needed", () => menu.Back(), null, true)); return m;
            });
        }
        void FirmPick(Firm f)
        {
            menu.Show(f.Text, f.About, () =>
            {
                string used = f.Used == null ? null : f.Used(); var m = f.Have().Select(h => I(System.IO.Path.GetFileName(h.Key), () => { if (f.Use != null) f.Use(h.Key); else Toast(h.Key); }, h.Value + (used != null && used.Equals(h.Key, StringComparison.OrdinalIgnoreCase) ? ", in use" : ""), true)).ToList();
                m.Add(I(m.Count > 0 && f.Used == null && f.Console != "PlayStation" ? "Choose another file" : "Add a file", () => { var level = menu.Token; Browse("Pick the file", null, x => true, x => { string e; try { e = f.Add(x); } catch (Exception ex) { Store.Log("System file: " + ex.Message); e = "It could not be added: " + ex.Message; } menu.CloseAll(); FirmMenu(null); Toast(e ?? f.Text + " added"); }); }, null, true));
                if (f.Console == "PlayStation" && Emulator.SpareBios().Count > 0) m.Add(I("Use one PCSX2 has", BiosMenu, null, true)); return m;
            });
        }
    }
}
