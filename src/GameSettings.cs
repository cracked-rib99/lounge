using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Lounge
{
    // A compressed PSP or PlayStation 2 image (.cso) read as the plain one.
    class CsoStream : Stream
    {
        readonly Stream s; readonly long size; readonly int block, shift; long at, have = -1; byte[] now; readonly byte[] table;
        public CsoStream(Stream s) { this.s = s; var h = new byte[24]; Fill(h, 24); size = BitConverter.ToInt64(h, 8); block = BitConverter.ToInt32(h, 16); shift = h[21]; if (h[0] != 'C' || h[1] != 'I' || h[2] != 'S' || h[3] != 'O' || h[20] > 1 || block < 512 || block > 1 << 20 || size <= 0 || size > 20L << 30) throw new IOException("not a .cso"); table = new byte[(int)((size + block - 1) / block + 1) * 4]; s.Position = 24; Fill(table, table.Length); }
        int Fill(byte[] b, int n) { int got = 0, r; while (got < n && (r = s.Read(b, got, n - got)) > 0) got += r; return got; }
        public override int Read(byte[] b, int o, int n)
        {
            int done = 0; while (n > 0 && at < size)
            {
                long i = at / block; if (i != have)
                {
                    uint a = BitConverter.ToUInt32(table, (int)i * 4), z = BitConverter.ToUInt32(table, (int)i * 4 + 4); long from = (long)(a & 0x7FFFFFFF) << shift, to = (long)(z & 0x7FFFFFFF) << shift; if (to < from || to - from > block * 4L) throw new IOException("damaged .cso");
                    var x = new byte[(int)(to - from)]; s.Position = from; Fill(x, x.Length); now = new byte[block]; if (a >> 31 != 0) Array.Copy(x, now, Math.Min(x.Length, block)); else using (var d = new DeflateStream(new MemoryStream(x), CompressionMode.Decompress)) { int got = 0, r; while (got < block && (r = d.Read(now, got, block - got)) > 0) got += r; } have = i;
                }
                int k = (int)Math.Min(Math.Min(n, block - at % block), size - at); Array.Copy(now, (int)(at % block), b, o, k); at += k; o += k; n -= k; done += k;
            }
            return done;
        }
        public override long Length { get { return size; } } public override long Position { get { return at; } set { at = value; } } public override bool CanRead { get { return true; } } public override bool CanSeek { get { return true; } } public override bool CanWrite { get { return false; } }
        public override long Seek(long o, SeekOrigin w) { return at = w == SeekOrigin.Begin ? o : w == SeekOrigin.Current ? at + o : size + o; } public override void Flush() { } public override void SetLength(long v) { throw new NotSupportedException(); } public override void Write(byte[] b, int o, int n) { throw new NotSupportedException(); }
        protected override void Dispose(bool all) { if (all) s.Dispose(); base.Dispose(all); }
    }

    // The settings of one game. They live in the emulator's own files for single games, so they also count when the game is started without Lounge.
    class GameSettings
    {
        public string Exe, Name, File, Section, Serial, Why; public uint Crc; public Game Game;      // Section: when one file holds all games. Why: what stands in the way
        static readonly Dictionary<string, GameSettings> known = new Dictionary<string, GameSettings>(StringComparer.OrdinalIgnoreCase);

        public static bool Can(Game g) { return g != null && !Player.Can(g) && g.Rom != null && g.Target != null && Consoles.Of(g.Platform) != null && EmuSettings.Known.Contains(Emulator.Name(g.Target)); }
        public static GameSettings Of(Game g)
        {
            GameSettings s; string key = g.Target + "|" + g.Rom; if (known.TryGetValue(key, out s)) return s; s = new GameSettings { Exe = g.Target, Name = Emulator.Name(g.Target), Game = g };
            try { s.Find(g.Rom); } catch (Exception e) { Store.Log("Settings of " + g.Title + ": " + e.Message); s.Why = "Lounge could not read this game's file"; return s; } if (s.Why == null) known[key] = s; return s;
        }
        void Find(string rom)
        {
            string home = Emulator.Home(Exe), bare = Path.GetFileNameWithoutExtension(rom); switch (Name)
            {
                case "pcsx2": if (!Boot(rom)) { Why = "Lounge cannot find this game's number in its file"; return; } File = Path.Combine(home, Emulator.Ini(EmuSettings.Files(Exe)[0], "Folders", "GameSettings") ?? "gamesettings", Serial + "_" + Crc.ToString("X8") + ".ini"); break;
                case "duckstation": Serial = Disc.Read(rom).Serial ?? Game.Serial; if (Serial == null) { Why = "Lounge cannot find this game's number in its file"; return; }
                    if (System.IO.File.Exists(Path.Combine(Path.GetDirectoryName(Exe), "database", "gamesettings.ini"))) { File = Path.Combine(home, "gamesettings.ini"); Section = Serial; } else File = Path.Combine(home, "gamesettings", Serial + ".ini"); break;      // versions before July 2022 have one file with names of its own
                case "ppsspp": Serial = Psp(rom); if (Serial == null) { Why = "Lounge cannot find this game's number in its file"; return; } File = Path.Combine(home, @"PSP\SYSTEM", Serial + "_ppsspp.ini"); break;
                case "dolphin": Serial = Cube(rom); if (Serial == null) { Why = "Lounge cannot find this game's number in its file"; return; } File = Path.Combine(home, "GameSettings", Serial + ".ini"); break;
                case "rmg": Section = Cartridge(rom); if (Section == null) { Why = "Lounge cannot find this game's name in its file"; return; } File = Path.Combine(home, @"Config\GLideN64.custom.ini"); break;
                case "xemu": File = Path.Combine(Store.DataDir, "xemu", bare + ".toml"); break;        // xemu has none; see Start
                case "mednafen": File = Path.Combine(home, EmuSettings.Open(Exe, EmuSettings.Files(Exe)[0]).Get("", "filesys.path_pgconfig") ?? "pgconfig", bare + "." + Prefix() + ".cfg"); break;
            }
        }
        string Prefix() { return Game.Platform == "NES" ? "nes" : Game.Platform == "Super Nintendo" ? "snes" : Game.Platform == "Sega Genesis" ? "md" : "none"; }

        // ---- what a game calls itself
        static Stream Image(string f)
        {
            if (f.EndsWith(".cue", StringComparison.OrdinalIgnoreCase)) { var m = Regex.Match(global::System.IO.File.ReadAllText(f), "FILE\\s+\"?(.+?)\"?\\s+BINARY", RegexOptions.IgnoreCase); if (m.Success) f = Path.Combine(Path.GetDirectoryName(f), m.Groups[1].Value); }
            var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536); return f.EndsWith(".cso", StringComparison.OrdinalIgnoreCase) ? (Stream)new CsoStream(s) : s;
        }
        static byte[] Bytes(Stream s, long at, int n) { if (n <= 0 || at >= s.Length) return new byte[0]; s.Position = at; var b = new byte[n]; int got = 0, r; while (got < n && (r = s.Read(b, got, n - got)) > 0) got += r; Array.Resize(ref b, got); return b; }
        // Files on a disc, as plain sectors or raw ones. Null when it is no such disc.
        static Func<string, byte[]> Files(Stream s, int most)
        {
            foreach (var w in new[] { new[] { 2048, 0 }, new[] { 2352, 24 }, new[] { 2352, 16 } })
            {
                var way = w; var v = Bytes(s, 16L * way[0] + way[1], 2048); if (v.Length < 2048 || Encoding.ASCII.GetString(v, 1, 5) != "CD001") continue;
                Func<int, int, byte[]> sectors = (at, size) => { if (way[0] == 2048) return Bytes(s, (long)at * 2048, size); var m = new MemoryStream(); for (int i = 0; m.Length < size; i++) { var x = Bytes(s, (long)(at + i) * way[0] + way[1], Math.Min(2048, size - (int)m.Length)); if (x.Length == 0) break; m.Write(x, 0, x.Length); } return m.ToArray(); };
                return path => { var at = new[] { BitConverter.ToInt32(v, 158), BitConverter.ToInt32(v, 166) }; foreach (var part in path.Split('\\', '/').Where(p => p != "")) { at = Disc.Find(sectors, at, part); if (at == null) return null; } return at[1] < 0 || at[1] > most ? null : sectors(at[0], at[1]); };
            }
            return null;
        }
        // PCSX2 names a game by its program: the file's name, and all its words taken together with "exclusive or".
        bool Boot(string rom) { uint c; byte[] e; string id; if (!Program(rom, out c, out e, out id)) return false; Serial = id; Crc = c; return true; }
        public static bool Program(string rom, out uint crc, out byte[] elf) { string id; return Program(rom, out crc, out elf, out id); }
        static bool Program(string rom, out uint crc, out byte[] elf, out string serial)
        {
            crc = 0; elf = null; serial = null; using (var s = Image(rom))
            {
                var file = Files(s, 64 << 20); var cnf = file == null ? null : file("SYSTEM.CNF"); if (cnf == null) return false; var m = Regex.Match(Encoding.ASCII.GetString(cnf), @"BOOT2\s*=\s*cdrom0:\\?([^;\s]+)", RegexOptions.IgnoreCase); if (!m.Success) return false;
                var n = Regex.Match(m.Groups[1].Value, @"([A-Z]{4})[_-](\d{3})\.(\d{2})$", RegexOptions.IgnoreCase); elf = file(m.Groups[1].Value); if (!n.Success || elf == null) return false; serial = n.Groups[1].Value.ToUpperInvariant() + "-" + n.Groups[2].Value + n.Groups[3].Value;
                uint c = 0; for (int i = 0; i + 4 <= elf.Length; i += 4) c ^= BitConverter.ToUInt32(elf, i); crc = c; return true;
            }
        }
        public static string Psp(string rom)
        {
            string id = null; if (rom.EndsWith(".pbp", StringComparison.OrdinalIgnoreCase)) id = Disc.Read(rom).Serial; else using (var s = Image(rom)) { var file = Files(s, 1 << 20); var sfo = file == null ? null : file(@"PSP_GAME\PARAM.SFO"); if (sfo != null) { var d = new DiscInfo(); Disc.Sfo(sfo, d); id = d.Serial; } } return id == null ? null : id.Replace("-", "");
        }
        public static string Cube(string rom)
        {
            using (var s = new FileStream(rom, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { string start = Encoding.ASCII.GetString(Bytes(s, 0, 4)), id = Encoding.ASCII.GetString(Bytes(s, start == "CISO" ? 0x8000 : start == "WBFS" ? 0x200 : start.StartsWith("RVZ") || start.StartsWith("WIA") ? 0x58 : 0, 6)); return Regex.IsMatch(id, "^[A-Z0-9]{6}$") ? id : null; }
        }
        // The name inside a Nintendo 64 cartridge, written as the graphics part of RMG writes it.
        static string Cartridge(string rom)
        {
            byte[] h; using (var s = new FileStream(rom, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) h = Bytes(s, 0, 0x40); if (h.Length < 0x40) return null; int swap = h[0] == 0x80 ? 0 : h[0] == 0x37 ? 1 : h[0] == 0x40 ? 3 : -1; if (swap < 0) return null;
            string n = ""; for (int i = 0; i < 20; i++) { byte b = h[(0x20 + i) ^ swap]; if (b == 0) break; if (b > 126) return null; n += (char)b; } n = n.TrimEnd(' ').ToUpperInvariant(); return n == "" ? null : Regex.Replace(n, "[^A-Z0-9_.-]", m => "%" + ((int)m.Value[0]).ToString("X2"));
        }

        // ---- one setting: where it goes in a game's file. Null: this emulator has it for all games only.
        static readonly Dictionary<string, string> duck = "Main.RunaheadFrameCount=RunaheadFrameCount Console.Enable8MBRAM=Enable8MBRAM CDROM.ReadSpeedup=CDROMReadSpeedup CDROM.SeekSpeedup=CDROMSeekSpeedup Display.CropMode=DisplayCropMode Display.AspectRatio=DisplayAspectRatio Display.LinearFiltering=DisplayLinearUpscaling Display.IntegerScaling=DisplayIntegerUpscaling GPU.Renderer=GPURenderer GPU.DownsampleMode=GPUDownsampleMode GPU.ResolutionScale=GPUResolutionScale GPU.Multisamples=GPUMultisamples GPU.TrueColor=GPUTrueColor GPU.ScaledDithering=GPUScaledDithering GPU.TextureFilter=GPUTextureFilter GPU.WidescreenHack=GPUWidescreenHack GPU.PGXPEnable=GPUPGXP GPU.PGXPDepthBuffer=GPUPGXPDepthBuffer Controller1.Type=Controller1Type MemoryCards.Card1Type=MemoryCard1Type MemoryCards.Card2Type=MemoryCard2Type".Split(' ').Select(x => x.Split('=')).ToDictionary(x => x[0], x => x[1]);
        public string[] Place(Option o)
        {
            if (o.Group == "Achievements" || o.Key.Contains("Discord")) return null; string file = Path.GetFileName(o.File), k; switch (Name)
            {
                case "pcsx2": return o.Section == "Pad1" ? null : new[] { o.Section, o.Key };
                case "duckstation": return Section == null ? o.Key == "ApplyGameSettings" ? null : new[] { o.Section, o.Key } : duck.TryGetValue(o.Section + "." + o.Key, out k) ? new[] { Section, k } : null;
                case "ppsspp": return o.Key == "GraphicsBackend" || o.Key == "ExtraAudioBuffering" ? null : new[] { o.Section, o.Key };
                case "dolphin": return o.Key == "WiimoteEnableSpeaker" || o.Key == "WiiSDCard" ? null : new[] { file == "GFX.ini" ? "Video_" + o.Section : o.Section, o.Key };
                case "rmg": return file == "GLideN64.ini" ? new[] { Section, o.Key } : null;
                case "xemu": return o.Section == "general.updates" ? null : new[] { o.Section, o.Key };
                case "mednafen": return o.Key.StartsWith(Prefix() + ".") || o.Group == "Everything" ? new[] { "", o.Key } : null; default: return null;
            }
        }
        public List<Option> Options() { return EmuSettings.Options(Exe).Where(o => Place(o) != null).ToList(); }
        public Conf Open() { return new Conf(File, Name == "mednafen") { Adds = true }; }
        // Null when the game goes with the usual. PPSSPP writes every setting into a game's file, so there only a different one counts.
        public string Get(Conf c, Option o, string usual) { var p = Place(o); string v = c.Get(p[0], p[1]); return v != null && Name == "ppsspp" && EmuSettings.Same(v, usual) ? null : v; }
        public static string Usual(Conf main, Option o) { return main.Get(o.Section, o.Key) ?? Conf.Bare(o.Default); }
        public int Changed() { if (!global::System.IO.File.Exists(File)) return 0; var c = Open(); var main = new Dictionary<string, Conf>(); return Options().Count(o => { Conf m; if (!main.TryGetValue(o.File, out m)) main[o.File] = m = EmuSettings.Open(Exe, o.File); return Get(c, o, Usual(m, o)) != null; }) + (Name == "pcsx2" ? c.All("Patches", "Enable").Count + c.All("Patches", "Disable").Count + c.All("Cheats", "Enable").Count : 0); }

        // Null when all went well. value null: back to the usual.
        public string Set(Option o, string value) { return Edit(c => { var p = Place(o); if (value == null && Name == "rmg") value = Fixes().Get(p[0], p[1]); if (value == null) c.Remove(p[0], p[1]); else c.Set(p[0], p[1], value); }); }
        public string Edit(Action<Conf> change)
        {
            string title = EmuSettings.Title(Name); if (EmuSettings.Running(Exe)) return "Close " + title + " first"; if (!global::System.IO.File.Exists(EmuSettings.Files(Exe)[0])) return title + " has no settings yet. Start it once first.";
            try { var c = Open(); Prepare(c); change(c); c.Save(); return null; } catch (IOException e) { Store.Log(title + " game settings: " + e.Message); return "The game's settings could not be written"; } catch (UnauthorizedAccessException e) { Store.Log(title + " game settings: " + e.Message); return "The game's settings could not be written"; }
        }
        // What must be in a game's file for nothing else to change.
        void Prepare(Conf c)
        {
            if (Name == "ppsspp")       // without them it would play this game with its own buttons, and without the picture effects
            {
                string sys = Path.GetDirectoryName(File); if (!c.Has("ControlMapping")) Copy(new Conf(Path.Combine(sys, "controls.ini"), false), "ControlMapping", c, "ControlMapping"); var main = EmuSettings.Open(Exe, EmuSettings.Files(Exe)[0]); foreach (var s in new[] { "PostShaderList", "PostShaderSetting" }) if (!c.Has(s)) Copy(main, s, c, s);
            }
            if (Name == "rmg")          // RMG comes with fixes for some games, and looks at only one of the two files
            {
                if (!c.Has(Section)) Copy(Fixes(), Section, c, Section);
                string ini = EmuSettings.Files(Exe)[1]; if (EmuSettings.Open(Exe, ini).Get("User", @"generalEmulation\enableCustomSettings") == "0") EmuSettings.Change(Exe, ini, "User", @"generalEmulation\enableCustomSettings", "1");
            }
        }
        Conf Fixes() { return new Conf(Path.Combine(Emulator.Home(Exe), @"Data\GLideN64.custom.ini"), false); }
        static void Copy(Conf from, string section, Conf to, string into) { foreach (var k in from.Of(section).ToList()) to.Set(into, k.Key, k.Value); }
        // Everything back to the usual. What Lounge does not show stays as it is.
        public string Clear()
        {
            if (Name == "ppsspp") { if (EmuSettings.Running(Exe)) return "Close PPSSPP first"; try { string old = File + ".replaced"; if (global::System.IO.File.Exists(old)) global::System.IO.File.Delete(old); global::System.IO.File.Move(File, old); return null; } catch (IOException e) { Store.Log("PPSSPP game settings: " + e.Message); return "The game's settings could not be written"; } }
            return Edit(c => { foreach (var o in Options()) { var p = Place(o); c.Remove(p[0], p[1]); } if (Name == "pcsx2") { c.Remove("Patches", "Enable"); c.Remove("Patches", "Disable"); c.Remove("Cheats", "Enable"); } if (Name == "rmg" && Section != null) { var kept = Fixes().Of(Section).ToList(); if (c.Of(Section).All(k => kept.Any(x => x.Key == k.Key && x.Value == k.Value))) c.Drop(Section); } });     // RMG's own fixes then count again
        }

        // ---- patches and cheats of PCSX2, by the names in its own lists
        const string Wide = "Widescreen 16:9", Still = "No-Interlacing";
        public List<string> Patches(bool cheats)
        {
            var l = new List<string>(); if (Name != "pcsx2") return l; string home = Emulator.Home(Exe), dir = Path.Combine(home, Emulator.Ini(EmuSettings.Files(Exe)[0], "Folders", cheats ? "Cheats" : "Patches") ?? (cheats ? "cheats" : "patches")), crc = Crc.ToString("X8"); bool plain = false; Action<string> read = t => { bool named = false; foreach (var line in t.Split('\n').Select(x => x.Trim())) { if (line.Length > 2 && line[0] == '[' && line.EndsWith("]")) { named = true; string n = line.Substring(1, line.Length - 2); if (!l.Contains(n)) l.Add(n); } else if (!named && line.StartsWith("patch=")) plain = true; } };
            if (Directory.Exists(dir)) foreach (var f in Directory.GetFiles(dir, "*" + crc + "*.pnach").Where(f => { string n = Path.GetFileName(f); return n.StartsWith(crc, StringComparison.OrdinalIgnoreCase) || n.StartsWith(Serial + "_" + crc, StringComparison.OrdinalIgnoreCase); })) read(global::System.IO.File.ReadAllText(f));
            string zip = Path.Combine(Path.GetDirectoryName(Exe), "resources", "patches.zip"); if (!cheats && !plain && global::System.IO.File.Exists(zip)) using (var z = ZipFile.OpenRead(zip)) { var e = z.GetEntry(Serial + "_" + crc + ".pnach") ?? z.GetEntry(crc + ".pnach"); if (e != null) using (var r = new StreamReader(e.Open())) read(r.ReadToEnd()); } return l;
        }
        bool Flag(Conf c, string key) { return (c.Get("EmuCore", key) ?? EmuSettings.Open(Exe, EmuSettings.Files(Exe)[0]).Get("EmuCore", key) ?? (key == "EnablePatches" ? "true" : "false")).Equals("true", StringComparison.OrdinalIgnoreCase); }
        bool Always(Conf c, string patch) { return patch == Wide && Flag(c, "EnableWideScreenPatches") || patch == Still && Flag(c, "EnableNoInterlacingPatches"); }
        public bool Runs(bool cheat, string patch) { var c = Open(); string s = cheat ? "Cheats" : "Patches"; return Flag(c, cheat ? "EnableCheats" : "EnablePatches") && (c.All(s, "Enable").Contains(patch) || !cheat && Always(c, patch)) && (cheat || !c.All(s, "Disable").Contains(patch)); }
        public string Run(bool cheat, string patch, bool on)
        {
            string s = cheat ? "Cheats" : "Patches", master = cheat ? "EnableCheats" : "EnablePatches"; return Edit(c =>
            {
                var yes = c.All(s, "Enable").Where(p => p != patch).ToList(); var no = c.All(s, "Disable").Where(p => p != patch).ToList(); if (on) { if (cheat || !Always(c, patch)) yes.Add(patch); if (!Flag(c, master)) c.Set("EmuCore", master, "true"); } else if (!cheat && Always(c, patch)) no.Add(patch);
                c.SetAll(s, "Enable", yes); if (!cheat) c.SetAll(s, "Disable", no);
            });
        }

        // xemu knows no settings for one game, but can be started with another settings file: the usual one, with this game's put in.
        public static string Args(Game g)
        {
            if (!Can(g) || Emulator.Name(g.Target) != "xemu") return g.Args; var s = Of(g); if (s.Why != null || s.Changed() == 0) return g.Args;
            try { string now = Path.Combine(Store.DataDir, "xemu", "now", "xemu.toml"); Directory.CreateDirectory(Path.GetDirectoryName(now)); global::System.IO.File.Copy(Emulator.XboxToml(g.Target), now, true); var c = new Conf(now, false); var mine = s.Open(); foreach (var o in s.Options()) { string v = mine.Raw(o.Section, o.Key); if (v != null) c.Set(o.Section, o.Key, v); } c.Write(); return "-config_path \"" + now + "\" " + g.Args; }
            catch (Exception e) { Store.Log("xemu game settings: " + e.Message); return g.Args; }
        }
    }

    partial class MainWindow
    {
        void GameSettingsMenu(Game g)
        {
            var s = GameSettings.Of(g); string name = EmuSettings.Title(s.Name); if (s.Why != null) { Toast(s.Why); return; }
            menu.Show("Settings for this game", g.Title + (s.Name == "ppsspp" ? ". PPSSPP keeps a full copy of its settings for a game, so later changes to the usual ones do not reach it." : s.Name == "xemu" ? ". They count when it is started from Lounge." : ". All else goes as set for " + name + "."), () =>
            {
                var m = s.Options().Select(o => o.Group).Distinct().Select(x => I(x, () => GameGroup(s, x), null, true)).ToList(); var patches = s.Patches(false); var cheats = s.Patches(true);
                if (patches.Count > 0) m.Add(I("Patches", () => GamePatches(s, false), patches.Count(p => s.Runs(false, p)) + " of " + patches.Count, true)); if (cheats.Count > 0) m.Add(I("Cheats", () => GamePatches(s, true), cheats.Count(p => s.Runs(true, p)) + " of " + cheats.Count, true));
                m.Add(I("Settings for every game", () => EmuMenu(g.Target), name, true)); int n = s.Changed();
                if (n > 0) m.Add(I("Back to the usual", () => Confirm("Back to the usual?", (n == 1 ? "One setting of its own goes" : n + " settings of its own go") + ", and " + g.Title + " plays like every other game. Saves and states stay.", "Back to the usual", () => Toast(s.Clear() ?? "It plays with the usual settings")), n + (n == 1 ? " change" : " changes"), true)); return m;
            });
        }
        void GameGroup(GameSettings s, string group)
        {
            menu.Show(group, s.Game.Title, () =>
            {
                var own = s.Open(); var files = new Dictionary<string, Conf>(); return s.Options().Where(o => o.Group == group).Select(o =>
                {
                    Conf c; if (!files.TryGetValue(o.File, out c)) files[o.File] = c = EmuSettings.Open(s.Exe, o.File); string usual = GameSettings.Usual(c, o), now = s.Get(own, o, usual); Func<string, int> find = v => v == null ? -1 : o.Choices.FindIndex(x => EmuSettings.Same(Conf.Bare(x.Key), v)); Func<string, string> say = v => { int i = find(v); return i < 0 ? v : o.Choices[i].Value; }; int at = find(now); Func<string, bool> set = v => { string e = s.Set(o, v); if (e != null) Toast(e); return e == null; };
                    if (o.Switch) return I(o.Text, () => set(now == null ? o.Choices[0].Key : at == 0 ? o.Choices[1].Key : null), now == null ? "Usual: " + say(usual) : say(now), true);
                    return I(o.Text, () => menu.Show(o.Text, s.Game.Title, () => new[] { I("As usual: " + say(usual), () => { if (set(null)) menu.Back(); }, now == null ? "Chosen" : null, true) }.Concat(o.Choices.Select((x, i) => I(x.Value, () => { if (set(x.Key)) menu.Back(); }, i == at ? "Chosen" : null, true))).ToList()), now == null ? "Usual: " + say(usual) : say(now), true);
                }).ToList();
            });
        }
        void GamePatches(GameSettings s, bool cheats)
        {
            menu.Show(cheats ? "Cheats" : "Patches", s.Game.Title, () => s.Patches(cheats).Select(p => { bool on = s.Runs(cheats, p); return I(p.Replace("\\", ": "), () => { string e = s.Run(cheats, p, !on); if (e != null) Toast(e); }, on ? "On" : "Off", true); }).ToList());
        }
    }
}
