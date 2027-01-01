using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Lounge
{
    // What a core needs beside the game: the console's own software, support files and earlier saves. The emulator used before has them on this PC already. They are copied, never moved, and nothing that is there is replaced.
    static class Bring
    {
        static string Home(string platform) { string exe = Emulator.Exe(Store.Console(platform)); return exe == "" ? null : Path.GetDirectoryName(exe); }
        static string Docs(string more) { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), more); }
        public static void Copy(string from, string to) { if (File.Exists(to)) return; Directory.CreateDirectory(Path.GetDirectoryName(to)); string t = to + ".new"; File.Copy(from, t, true); File.Move(t, to); }
        static void Tree(string from, string to) { if (!Directory.Exists(from) || Directory.Exists(to)) return; string t = to + ".new"; if (Directory.Exists(t)) Directory.Delete(t, true); foreach (string f in Directory.GetFiles(from, "*", SearchOption.AllDirectories)) { string o = Path.Combine(t, f.Substring(from.TrimEnd('\\').Length + 1)); Directory.CreateDirectory(Path.GetDirectoryName(o)); File.Copy(f, o, true); } Directory.CreateDirectory(Path.GetDirectoryName(to)); if (Directory.Exists(t)) Directory.Move(t, to); Store.Log("Copied " + from + " to " + to); }
        static IEnumerable<string> Files(string dir, string what) { return dir != null && Directory.Exists(dir) ? Directory.GetFiles(dir, what) : new string[0]; }
        static string Line(string file, string key) { if (file == null || !File.Exists(file)) return null; foreach (string l in File.ReadLines(file)) { var m = Regex.Match(l, "^" + key + @"\s*=\s*(.+?)\s*$"); if (m.Success) return m.Groups[1].Value; } return null; }

        static readonly Dictionary<string, string> Xbox = new Dictionary<string, string> { { "bootrom_path", "mcpx_1.0.bin" }, { "flashrom_path", "Complex_4627v1.03.bin" }, { "eeprom_path", "xbox_eeprom.bin" } };
        public static bool NoXbox() { return XboxFile.Missing > 0; }
        // The BIOS chosen in PCSX2, for when there are several.
        static string ps2; public static string Ps2Bios { get { if (ps2 == null) { string home = Home("PlayStation 2"); ps2 = new[] { home == null ? null : Path.Combine(home, @"inis\PCSX2.ini"), Docs(@"PCSX2\inis\PCSX2.ini") }.Where(f => f != null && File.Exists(f)).Select(f => Line(f, "BIOS")).FirstOrDefault() ?? ""; if (!File.Exists(Path.Combine(Player.SystemDir, Ps2Core.Home, "bios", ps2)) && !File.Exists(Path.Combine(Player.SystemDir, "pcsx2", "bios", ps2))) ps2 = ""; } return ps2 == "" ? null : ps2; } }
        // What is missing, in words, or null.
        public static string Ready(string platform, string system, string saves)
        {
            string home = Home(platform);
            if (platform == "PlayStation")
            {
                var names = new[] { "scph5500.bin", "scph5501.bin", "scph5502.bin" }; var there = names.Where(n => File.Exists(Path.Combine(system, n))).ToList();
                if (there.Count == 0)
                {
                    var l = Files(home == null ? null : Path.Combine(home, "bios"), "*.bin").Concat(Files(Docs(@"DuckStation\bios"), "*.bin")).Where(f => { long n = new FileInfo(f).Length; return n == 1 << 19 || n == 1 << 22; }).ToList(); if (l.Count == 0) return "PlayStation games need the console's BIOS from you: put scph5501.bin in " + system;
                    foreach (string n in names) Copy(l.FirstOrDefault(f => Path.GetFileName(f).Equals(n, StringComparison.OrdinalIgnoreCase)) ?? l[0], Path.Combine(system, n));
                }
                else foreach (string n in names) Copy(Path.Combine(system, there[0]), Path.Combine(system, n));
            }
            if (platform == "PlayStation 2")
            {
                Ps2Core.Take(Copy); string to = Path.Combine(system, Ps2Core.Home, "bios"); if (!Files(to, "*.bin").Any(f => new FileInfo(f).Length == 1 << 22))
                {
                    string ini = new[] { home == null ? null : Path.Combine(home, @"inis\PCSX2.ini"), Docs(@"PCSX2\inis\PCSX2.ini") }.FirstOrDefault(f => f != null && File.Exists(f)), root = ini == null ? null : Path.GetDirectoryName(Path.GetDirectoryName(ini)), dir = root == null ? null : Path.Combine(root, Line(ini, "Bios") ?? "bios"), used = Line(ini, "BIOS");
                    string f0 = Files(dir, "*.bin").Where(f => new FileInfo(f).Length == 1 << 22).OrderByDescending(f => Path.GetFileName(f).Equals(used, StringComparison.OrdinalIgnoreCase)).FirstOrDefault(); if (f0 == null) return "PlayStation 2 games need the console's BIOS from you: put its .bin file in " + to;
                    // Its two memory cards, in the order of their slots.
                    if (root != null) for (int i = 1; i < 3; i++) { string card = Line(ini, "Slot" + i + "_Filename"); if (card == null) continue; card = Path.Combine(root, Line(ini, "MemoryCards") ?? "memcards", card); if (File.Exists(card)) { Copy(card, Path.Combine(system, Ps2Core.Home, "memcards", "Mcd00" + i + ".ps2")); Store.Log("Memory card taken along: " + card); } }
                    foreach (string f in Files(dir, Path.GetFileNameWithoutExtension(f0) + ".*").Where(f => Regex.IsMatch(f, @"\.(bin|nvm|mec|rom1|rom2|erom)$", RegexOptions.IgnoreCase))) Copy(f, Path.Combine(to, Path.GetFileName(f)));
                }
            }
            if (platform == "Xbox")
            {
                XboxCore.Take(Copy); string to = Path.Combine(system, XboxCore.Home), exe = Emulator.Exe(Store.Console(platform)), toml = exe == "" ? null : Emulator.XboxToml(exe); Func<string, string> set = key => { string f = toml == null ? null : (Emulator.Ini(toml, "sys.files", key) ?? "").Trim('\'', '"'); return !string.IsNullOrEmpty(f) && File.Exists(f) ? f : null; };
                foreach (var p in Xbox) { string f = Path.Combine(to, p.Value); var x = XboxFile.All.FirstOrDefault(a => a.Name == p.Value); string o = (x == null ? null : x.Near) ?? set(p.Key); if (!File.Exists(f) && o != null) { Copy(o, f); Store.Log("Taken along: " + o); } }
                if (NoXbox()) return "Xbox games need two files from your own Xbox. Add them under Settings > Game library and cores > Cores and emulators > Cores > Xbox";
                // Without a hard disk xemu makes an empty one. If the old one, with the saves on it, turns up later, it takes that one's place, and the other is kept beside it.
                string disk = Path.Combine(to, "xbox_hdd.qcow2"), made = disk + ".made", own = XboxFile.All[2].Near ?? set("hdd_path");
                if (own != null && File.Exists(disk) && File.Exists(made)) { string aside = Path.Combine(to, "xbox_hdd.made-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".qcow2"); File.Move(disk, aside); Store.Log("The hard disk made before is kept as " + aside); }
                if (own != null && !File.Exists(disk)) { Copy(own, disk); File.Delete(made); Store.Log("Taken along: " + own); } else if (!File.Exists(disk)) File.WriteAllText(made, "");
            }
            // Only looked for: Lounge knows no other place these could be.
            Func<string, string, string[], string> need = (what, name, any) => any.Any(n => File.Exists(Path.Combine(system, n))) ? null : what + " games need the console's BIOS from you: put " + name + " in " + system; string no = null;
            if (platform == "Sega CD") no = need(platform, "bios_CD_U.bin", new[] { "bios_CD_U.bin", "bios_CD_E.bin", "bios_CD_J.bin" }); if (platform == "Saturn") no = need(platform, "mpr-17933.bin", new[] { "mpr-17933.bin", "sega_101.bin" }); if (platform == "Neo Geo") no = need(platform, "aes.zip", new[] { "aes.zip", "neogeo.zip" }); if (no != null) return no;
            if (platform == "PSP")
            {
                if (home != null) { Tree(Path.Combine(home, "assets"), Path.Combine(system, "PPSSPP")); foreach (string stick in new[] { Path.Combine(home, "memstick"), Docs("PPSSPP") }) Tree(Path.Combine(stick, @"PSP\SAVEDATA"), Path.Combine(saves, @"PSP\SAVEDATA")); }
            }
            if (platform == "GameCube" && home != null)
            {
                Tree(Path.Combine(home, "Sys"), Path.Combine(system, @"dolphin-emu\Sys"));
                foreach (string r in new[] { "USA", "EUR", "JAP" }) { string from = Path.Combine(Emulator.Home(Emulator.Exe(Store.Console(platform))), "GC", r, "Card A"); if (Files(from, "*.gci").Any()) Tree(from, Path.Combine(saves, @"User\GC", r, "Card A")); }
            }
            return null;
        }
        // The first time, a save made with the emulator used before is taken along; its file stays as it is.
        public static byte[] Older(Game g, int size)
        {
            try
            {
                string home = Home(g.Platform), exe = Emulator.Exe(Store.Console(g.Platform)), name = Path.GetFileNameWithoutExtension(g.Rom); if (home == null) return null; string kind = Emulator.Name(exe), took = null; byte[] b = null;
                if (kind == "mednafen") { took = Files(Path.Combine(Emulator.Home(exe), "sav"), "*.sav").Where(f => Path.GetFileName(f).StartsWith(name + ".", StringComparison.OrdinalIgnoreCase) && new FileInfo(f).Length == size).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault(); if (took != null) b = File.ReadAllBytes(took); }
                else if (g.Platform == "PlayStation")
                {
                    Func<string, string> bare = s => Regex.Replace(Regex.Replace(s, @"_1$|[\(\[].*?[\)\]]", ""), "[^A-Za-z0-9]", "").ToLowerInvariant(); var want = new[] { bare(name), bare(g.Title) };
                    took = Files(Docs(@"DuckStation\memcards"), "*_1.mcd").Concat(Files(Path.Combine(home, "memcards"), "*_1.mcd")).Where(f => new FileInfo(f).Length == size && want.Contains(bare(Path.GetFileNameWithoutExtension(f)))).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault(); if (took != null) b = File.ReadAllBytes(took);
                }
                else if (g.Platform == "Nintendo 64" && size >= 0x48800)
                {
                    // Named after the game's MD5. The core keeps all four kinds of save in one: EEPROM, four Controller Paks, SRAM, FlashRAM.
                    string mark; using (var h = MD5.Create()) using (var s = File.OpenRead(g.Rom)) mark = BitConverter.ToString(h.ComputeHash(s), 0, 4).Replace("-", ""); var l = Files(Path.Combine(home, @"Save\Game"), "*-" + mark + ".*").ToList(); if (l.Count == 0) return null;
                    b = new byte[size]; for (int i = 0x20800 + 0x8000; i < 0x48800; i++) b[i] = 0xFF; foreach (string f in l) { string e = Path.GetExtension(f).ToLowerInvariant(); int at = e == ".eep" ? 0 : e == ".mpk" ? 0x800 : e == ".sra" ? 0x20800 : e == ".fla" ? 0x28800 : -1, most = e == ".eep" ? 0x800 : e == ".mpk" || e == ".fla" ? 0x20000 : 0x8000; if (at < 0) continue; var d = File.ReadAllBytes(f); Array.Copy(d, 0, b, at, Math.Min(most, d.Length)); took = f; } if (took == null) return null;
                }
                if (b != null) Store.Log("Save taken along: " + took); return b;
            }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is ArgumentException)) throw; Store.Log("Save: " + e.Message); return null; }
        }
        // A game on several discs is started as a list of them, so that they can be changed. Discs lie side by side, or each in a folder of its own.
        public static List<string> Discs(string rom)
        {
            const string No = @"(?i)(dis[ck]\s?)(\d)"; string name = Path.GetFileName(rom), dir = Path.GetDirectoryName(rom), folder = Path.GetFileName(dir); if (!Regex.IsMatch(name, No)) return new List<string> { rom }; var l = new List<string>();
            for (int i = 1; i < 10; i++) { string n = Regex.Replace(name, No, "${1}" + i), one = Path.Combine(dir, n), two = Regex.IsMatch(folder, No) ? Path.Combine(Path.GetDirectoryName(dir), Regex.Replace(folder, No, "${1}" + i), n) : one; string f = File.Exists(two) ? two : File.Exists(one) ? one : null; if (f == null) { if (i > 1) break; } else if (!l.Contains(f, StringComparer.OrdinalIgnoreCase)) l.Add(f); }
            return l.Contains(rom, StringComparer.OrdinalIgnoreCase) ? l : new List<string> { rom };
        }
        public static string List(string rom, string saves)
        {
            var l = Discs(rom); if (l.Count < 2) return rom; int at = l.FindIndex(f => f.Equals(rom, StringComparison.OrdinalIgnoreCase)); Directory.CreateDirectory(saves); string to = Path.Combine(saves, Path.GetFileNameWithoutExtension(rom) + ".m3u"); File.WriteAllLines(to, l.Skip(at).Concat(l.Take(at)), new System.Text.UTF8Encoding(false)); return to;
        }
    }
}
