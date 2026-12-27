using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Lounge
{
    // One settings file of an emulator. Every byte stays as it was, but for the value that is changed.
    class Conf
    {
        static readonly Encoding raw = Encoding.GetEncoding(28591); readonly string file, nl; List<string> lines; readonly bool spaced; public bool Adds;       // Adds: new entries may be written there too.   spaced: Mednafen's "key value", without sections
        public Conf(string file, bool spaced) { this.file = file; this.spaced = spaced; string t = File.Exists(file) ? File.ReadAllText(file, raw) : ""; nl = t.Contains("\r\n") || t == "" ? "\r\n" : "\n"; lines = t.Replace("\r\n", "\n").Split('\n').ToList(); }
        static string Utf(string s) { return Encoding.UTF8.GetString(raw.GetBytes(s)); }
        static string Latin(string s) { return raw.GetString(Encoding.UTF8.GetBytes(s)); }
        static string Clean(string line) { return line.TrimStart('\u00EF', '\u00BB', '\u00BF', ' ', '\t').TrimEnd(); }
        static bool Head(string s) { return s.StartsWith("[") && s.EndsWith("]") && !s.StartsWith("[["); }
        class Spot { public int Line; public string Section, Key, Value; }
        IEnumerable<Spot> Spots()
        {
            string sec = ""; int deep = 0; for (int i = 0; i < lines.Count; i++)
            {
                string s = Clean(lines[i]); if (s == "" || s[0] == '#' || s[0] == ';') continue; if (deep > 0) { deep += s.Count(c => c == '[') - s.Count(c => c == ']'); continue; }     // inside a list that runs over several lines
                if (spaced) { int at = s.IndexOf(' '); if (at > 0) yield return new Spot { Line = i, Section = "", Key = s.Substring(0, at), Value = s.Substring(at + 1) }; continue; }
                if (Head(s)) { sec = s.Substring(1, s.Length - 2); continue; } int e = s.IndexOf('='); if (e <= 0) continue; string v = s.Substring(e + 1).Trim(); if (v == "[") { deep = 1; continue; } yield return new Spot { Line = i, Section = sec, Key = s.Substring(0, e).Trim(), Value = v };
            }
        }
        // Null when it is not in the file. Quotes are taken off.
        public string Get(string section, string key) { var s = Spots().FirstOrDefault(x => x.Section == section && x.Key == key); return s == null ? null : Bare(Utf(s.Value)); }
        public static string Bare(string v) { return v.Length > 1 && (v[0] == '"' || v[0] == '\'') && v[v.Length - 1] == v[0] ? v.Substring(1, v.Length - 2) : v; }
        static string Part(string key) { var p = key.Split('.'); return p.Length > 2 && p[1] == "input" ? p[0] + ".input" : p[0]; }
        public IEnumerable<string> Sections() { return spaced ? Spots().Select(s => Part(s.Key)).Distinct() : Spots().Select(s => s.Section).Distinct(); }
        public IEnumerable<KeyValuePair<string, string>> Of(string section) { return Spots().Where(s => spaced ? Part(s.Key) == section : s.Section == section).Select(s => new KeyValuePair<string, string>(s.Key, Bare(Utf(s.Value)))); }
        public bool Set(string section, string key, string value)
        {
            var s = Spots().FirstOrDefault(x => x.Section == section && x.Key == key); value = Latin(value);
            if (s != null)
            {
                string old = s.Value; if (old.Length > 1 && (old[0] == '"' || old[0] == '\'') && Bare(value) == value) value = old[0] + value + old[0];       // stays in the quotes it had
                string l = lines[s.Line]; int at = spaced ? l.IndexOf(' ') : l.IndexOf('='); int from = at + 1; while (!spaced && from < l.Length && l[from] == ' ') from++; if (old == "" && !spaced) from = Math.Min(l.Length, at + 1); lines[s.Line] = l.Substring(0, from) + (old == "" && !spaced && lines.Any(x => x.Contains(" = ")) ? " " : "") + value; return true;
            }
            if (spaced) { int empty = lines.FindIndex(x => x.TrimEnd() == key); if (empty >= 0) { lines[empty] = key + " " + value; return true; } if (!Adds) return false; while (lines.Count > 0 && lines[lines.Count - 1].Trim() == "") lines.RemoveAt(lines.Count - 1); lines.Add(key + " " + value); lines.Add(""); return true; } string eq = lines.Count(x => x.Contains(" = ")) * 2 >= lines.Count(x => x.Contains("=")) ? " = " : "="; int head = lines.FindIndex(x => Clean(x) == "[" + section + "]");
            if (head < 0) { while (lines.Count > 0 && lines[lines.Count - 1].Trim() == "") lines.RemoveAt(lines.Count - 1); if (lines.Count > 0) lines.Add(""); lines.Add("[" + section + "]"); lines.Add(key + eq + value); lines.Add(""); return true; }
            int end = lines.FindIndex(head + 1, x => Head(Clean(x))); if (end < 0) end = lines.Count; while (end > head + 1 && lines[end - 1].Trim() == "") end--; lines.Insert(end, key + eq + value); return true;
        }
        public bool Has(string section) { return Spots().Any(s => s.Section == section); }
        // With its quotes.
        public string Raw(string section, string key) { var s = Spots().FirstOrDefault(x => x.Section == section && x.Key == key); return s == null ? null : Utf(s.Value); }
        public List<string> All(string section, string key) { return Spots().Where(x => x.Section == section && x.Key == key).Select(x => Utf(x.Value)).ToList(); }
        public void Remove(string section, string key) { foreach (var i in Spots().Where(x => x.Section == section && x.Key == key).Select(x => x.Line).OrderByDescending(x => x).ToList()) lines.RemoveAt(i); }
        public void Drop(string section) { int from = lines.FindIndex(x => Clean(x) == "[" + section + "]"); if (from < 0) return; int to = lines.FindIndex(from + 1, x => Head(Clean(x))); lines.RemoveRange(from, (to < 0 ? lines.Count : to) - from); }
        // An entry that is there once for each value.
        public void SetAll(string section, string key, List<string> values) { if (All(section, key).SequenceEqual(values)) return; Remove(section, key); foreach (var v in Enumerable.Reverse(values)) { Set(section, key + "\u0001", v); int i = lines.FindIndex(l => l.StartsWith(key + "\u0001")); lines[i] = lines[i].Replace("\u0001", ""); int head = lines.FindIndex(x => Clean(x) == "[" + section + "]"); string s = lines[i]; lines.RemoveAt(i); lines.Insert(head + 1, s); } }
        // All of it, for what is no plain list of settings.
        public string Text { get { return string.Join("\n", lines); } set { lines = value.Split('\n').ToList(); } }
        public static string Kept(string file) { return file + ".before-settings"; }
        public void Write() { File.WriteAllText(file, string.Join(nl, lines), raw); }
        public void Save()
        {
            if (File.Exists(file)) { if (!File.Exists(Kept(file))) File.Copy(file, Kept(file)); } else Directory.CreateDirectory(Path.GetDirectoryName(file));
            string tmp = file + ".lounge"; File.WriteAllText(tmp, string.Join(nl, lines), raw); if (File.Exists(file)) File.Replace(tmp, file, null); else File.Move(tmp, file);
        }
    }

    // One setting as Lounge shows it. Choices: value and label.
    class Option { public string Group, File, Section, Key, Default, Text; public List<KeyValuePair<string, string>> Choices; public bool Switch; }

    // The settings of every emulator Lounge knows, in plain words. All others can be reached by their own names.
    static class EmuSettings
    {
        public static readonly string[] Known = { "pcsx2", "duckstation", "ppsspp", "dolphin", "rmg", "xemu", "mednafen" };
        public static string Title(string name) { switch (name) { case "pcsx2": return "PCSX2"; case "duckstation": return "DuckStation"; case "ppsspp": return "PPSSPP"; case "dolphin": return "Dolphin"; case "rmg": return "RMG"; case "mednafen": return "Mednafen"; default: return name; } }
        // The emulators in use: the program, and the consoles it plays.
        public static List<KeyValuePair<string, List<string>>> Present()
        {
            return Store.Config().Consoles.Where(c => { string e = Emulator.Exe(c); return e != "" && File.Exists(e) && Known.Contains(Emulator.Name(e)); }).GroupBy(c => Emulator.Exe(c).ToLowerInvariant()).Select(g => new KeyValuePair<string, List<string>>(Emulator.Exe(g.First()), g.Select(c => c.Name).ToList())).ToList();
        }
        // Its settings files; the first is the main one.
        public static string[] Files(string exe)
        {
            string h = Emulator.Home(exe), n = Emulator.Name(exe); Func<string, string> f = p => Path.Combine(h, p); switch (n)
            {
                case "pcsx2": return new[] { f(@"inis\PCSX2.ini") }; case "duckstation": return new[] { f("settings.ini") }; case "ppsspp": return new[] { f(@"PSP\SYSTEM\ppsspp.ini") }; case "dolphin": return new[] { f(@"Config\Dolphin.ini"), f(@"Config\GFX.ini"), f(@"Config\RetroAchievements.ini") };
                case "rmg": return new[] { f(@"Config\mupen64plus.cfg"), f(@"Config\GLideN64.ini") }; case "xemu": return new[] { Emulator.XboxToml(exe) }; case "mednafen": return new[] { f("mednafen.cfg") }; default: return new string[0];
            }
        }
        public static Conf Open(string exe, string file) { return new Conf(file, Emulator.Name(exe) == "mednafen"); }
        // Emulators write their settings anew as they close, so nothing may be changed while one runs.
        public static bool Running(string exe) { return System.Diagnostics.Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)).Any(p => { string at = Native.PathOf(p.Id); return at == "" || at.Equals(exe, StringComparison.OrdinalIgnoreCase); }); }
        // Null when all went well.
        public static string Change(string exe, string file, string section, string key, string value)
        {
            string title = Title(Emulator.Name(exe)); if (Running(exe)) return "Close " + title + " first"; if (!File.Exists(Files(exe)[0])) return title + " has no settings yet. Start it once first.";
            try { var c = Open(exe, file); if (!c.Set(section, key, value)) return title + " does not know that setting"; c.Save(); return Same(Open(exe, file).Get(section, key), Conf.Bare(value)) ? null : "It did not take"; }
            catch (IOException e) { Store.Log(title + " settings: " + e.Message); return "Its settings file could not be written"; } catch (UnauthorizedAccessException e) { Store.Log(title + " settings: " + e.Message); return "Its settings file could not be written"; }
        }
        public static bool Same(string a, string b)
        {
            if (a == null || b == null) return a == b; if (a.Equals(b, StringComparison.OrdinalIgnoreCase)) return true; double x, y; return Number(a, out x) && Number(b, out y) && Math.Abs(x - y) < 1e-6;
        }
        public static bool Number(string s, out double v) { int h; if (s.StartsWith("0x") && int.TryParse(s.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out h)) { v = h; return true; } return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v); }
        // Logins, addresses and the like are never shown.
        public static bool Private(string key) { return Regex.IsMatch(key, @"token|passw|secret|user_?name|nickname|wirelessmac|bba_mac|macaddress|logintime|serial$|fuseid|^id$|geometry|windowstate|nand_?key|lastupdate|hwid|authcode", RegexOptions.IgnoreCase); }
        // "Signed in", without looking at the login itself. Null: this one has no achievements.
        public static bool? SignedIn(string exe)
        {
            string h = Emulator.Home(exe); Func<string, string, bool> any = (f, k) => File.Exists(f) && File.ReadLines(f).Any(l => Regex.IsMatch(l, "^\\s*" + k + "\\s*=\\s*\\S"));
            switch (Emulator.Name(exe)) { case "pcsx2": return any(Path.Combine(h, @"inis\secrets.ini"), "Token") || any(Path.Combine(h, @"inis\PCSX2.ini"), "Token"); case "duckstation": return any(Path.Combine(h, "settings.ini"), "Token"); case "dolphin": return any(Path.Combine(h, @"Config\RetroAchievements.ini"), "ApiToken"); case "ppsspp": { string d = Path.Combine(h, @"PSP\SYSTEM\ppsspp_retroachievements.dat"); return File.Exists(d) && new FileInfo(d).Length > 0; } default: return null; }
        }

        // ---- the tables: = group, then  file|section|key|when missing|words|choices.   b: true/false, B: True/False, 01: 1/0, r: from-to-step
        public static List<Option> Options(string exe)
        {
            string name = Emulator.Name(exe); var files = Files(exe); var l = new List<Option>(); string group = "";
            foreach (var line in Table(name).Split('\n').Select(x => x.Trim()).Where(x => x != ""))
            {
                if (line[0] == '=') { group = line.Substring(1).Trim(); continue; } var p = line.Split('|'); var o = new Option { Group = group, File = files[int.Parse(p[0])], Section = p[1], Key = p[2], Default = p[3], Text = p[4] }; string c = p[5];
                if (c == "b" || c == "B" || c == "01") { o.Switch = true; o.Choices = c == "b" ? Two("true", "false") : c == "B" ? Two("True", "False") : Two("1", "0"); }
                else if (c[0] == 'r') { var n = c.Substring(1).Split('-').Select(int.Parse).ToArray(); o.Choices = new List<KeyValuePair<string, string>>(); for (int i = n[0]; i <= n[1]; i += n[2]) o.Choices.Add(new KeyValuePair<string, string>(i.ToString(), i + "%")); }
                else o.Choices = c.Split(';').Select(x => { int e = x.LastIndexOf('='); return e < 0 ? new KeyValuePair<string, string>(x, x) : new KeyValuePair<string, string>(x.Substring(0, e), x.Substring(e + 1)); }).ToList();
                l.Add(o);
            }
            return l;
        }
        static List<KeyValuePair<string, string>> Two(string on, string off) { return new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>(on, "On"), new KeyValuePair<string, string>(off, "Off") }; }
        static string Table(string name)
        {
            switch (name)
            {
                case "pcsx2": return @"
= Picture
0|EmuCore/GS|upscale_multiplier|1|Resolution|1=PS2's own;2=2x, about 720p;3=3x, about 1080p;4=4x, about 1440p;5=5x;6=6x, about 4K;8=8x, about 5K
0|EmuCore/GS|AspectRatio|Auto 4:3/3:2|Picture shape|Auto 4:3/3:2=Automatic;4:3;16:9;10:7;Stretch
0|EmuCore/GS|FMVAspectRatioSwitch|Off|Shape during videos|Off=Same as the game;Auto 4:3/3:2=Automatic;4:3;16:9;10:7
0|EmuCore|EnableWideScreenPatches|false|Widescreen patches|b
0|EmuCore|EnableNoInterlacingPatches|false|No-interlacing patches|b
0|EmuCore/GS|Renderer|-1|Graphics system|-1=Automatic;14=Vulkan;15=Direct3D 12;3=Direct3D 11;12=OpenGL;13=Software
0|EmuCore/GS|VsyncEnable|false|Vertical sync|b
0|EmuCore/GS|filter|2|Texture filtering|2=As the PS2;1=Smooth everything;3=Smooth, not sprites;0=Sharp pixels
0|EmuCore/GS|MaxAnisotropy|0|Anisotropic filtering|0=Off;2=2x;4=4x;8=8x;16=16x
0|EmuCore/GS|accurate_blending_unit|1|Blending accuracy|0=Lowest;1=Basic;2=Medium;3=High;4=Full;5=Highest
0|EmuCore/GS|deinterlace_mode|0|Deinterlacing|0=Automatic;1=Off;2=Weave, top first;3=Weave, bottom first;4=Bob, top first;5=Bob, bottom first;6=Blend, top first;7=Blend, bottom first;8=Adaptive, top first;9=Adaptive, bottom first
0|EmuCore/GS|linear_present_mode|1|Smooth when enlarged|0=Off;1=Smooth;2=Sharp
0|EmuCore/GS|CASMode|0|Sharpening|0=Off;1=Sharpen;2=Sharpen and resize
0|EmuCore/GS|fxaa|false|Smooth edges (FXAA)|b
0|EmuCore/GS|TVShader|0|TV look|0=Off;1=Scan lines;2=Diagonal;3=Triangular;4=Wave;5=Lottes CRT;6=4xRGSS;7=NxAGSS
0|EmuCore/GS|IntegerScaling|false|Whole-number scaling|b
0|EmuCore/GS|LoadTextureReplacements|false|Texture packs|b
= Speed
0|Framerate|NominalScalar|1|Normal speed|0.5=50%;0.75=75%;0.9=90%;1=100%;1.1=110%;1.25=125%;1.5=150%
0|Framerate|TurboScalar|2|Fast forward speed|1.5=150%;2=200%;3=300%;4=400%;5=500%;0=No limit
0|EmuCore/Speedhacks|EECycleRate|0|PS2 processor speed|-3=50%;-2=60%;-1=75%;0=100%;1=130%;2=180%;3=300%
0|EmuCore/Speedhacks|EECycleSkip|0|Skip processor work|0=Off;1=A little;2=Medium;3=A lot
0|EmuCore/Speedhacks|vuThread|true|Extra thread for graphics (MTVU)|b
0|EmuCore/Speedhacks|vu1Instant|true|Instant VU1|b
0|EmuCore/Speedhacks|fastCDVD|false|Faster disc|b
0|EmuCore|EnableFastBoot|true|Skip the PS2 start-up|b
= Sound
0|SPU2/Output|StandardVolume|100|Volume|r0-200-10
0|SPU2/Output|FastForwardVolume|100|Volume in fast forward|r0-200-10
0|SPU2/Output|OutputMuted|false|Mute|b
0|SPU2/Output|SyncMode|TimeStretch|When the game is slow|TimeStretch=Stretch the sound;Disabled=Leave it
0|SPU2/Output|BufferMS|50|Sound buffer|20=20 ms;30=30 ms;50=50 ms;75=75 ms;100=100 ms;150=150 ms
= Features
0|EmuCore|EnableCheats|false|Cheats|b
0|EmuCore|EnablePatches|true|Game patches|b
0|EmuCore|EnableGameFixes|true|Automatic game fixes|b
0|EmuCore|SaveStateOnShutdown|false|Save a state on closing|b
0|Pad1|Type|DualShock2|Controller 1|DualShock2=DualShock 2;Guitar;Jogcon;Negcon;Popn=Pop'n;None=None
0|MemoryCards|Slot1_Enable|true|Memory card 1|b
0|MemoryCards|Slot2_Enable|true|Memory card 2|b
0|EmuCore/GS|OsdShowFPS|false|Show frames per second|b
0|EmuCore/GS|OsdShowSpeed|false|Show speed|b
0|EmuCore/GS|OsdShowResolution|false|Show resolution|b
0|EmuCore/GS|OsdMessagesPos|1|Messages on screen|0=Off;1=Top left;2=Top middle;3=Top right;7=Bottom left;9=Bottom right
0|EmuCore|EnableDiscordPresence|false|Show the game on Discord|b
= Achievements
0|Achievements|Enabled|false|RetroAchievements|b
0|Achievements|ChallengeMode|false|Hardcore: no states or cheats|b
0|Achievements|Leaderboards|true|Leaderboards|b
0|Achievements|Notifications|true|Its own notifications|b
0|Achievements|SoundEffects|true|Its own sounds|b";
                case "duckstation": return @"
= Picture
0|GPU|ResolutionScale|1|Resolution|1=PlayStation's own;2=2x;3=3x, about 720p;4=4x;5=5x, about 1080p;6=6x, about 1440p;8=8x;9=9x, about 4K;12=12x;16=16x
0|Display|AspectRatio|Auto (Game Native)|Picture shape|Auto (Game Native)=Automatic;4:3;16:9;Stretch To Fill=Stretch
0|GPU|WidescreenHack|false|Widescreen 3D|b
0|GPU|Renderer|D3D11|Graphics system|D3D11=Direct3D 11;D3D12=Direct3D 12;Vulkan;OpenGL;Software
0|GPU|TextureFilter|Nearest|Texture filtering|Nearest=Sharp pixels;Bilinear;BilinearBinAlpha=Bilinear, hard edges;JINC2;JINC2BinAlpha=JINC2, hard edges;xBR;xBRBinAlpha=xBR, hard edges
0|GPU|PGXPEnable|false|Steady 3D shapes (PGXP)|b
0|GPU|PGXPTextureCorrection|true|Straight textures (PGXP)|b
0|GPU|PGXPDepthBuffer|false|Depth buffer (PGXP)|b
0|GPU|TrueColor|false|True colour|b
0|GPU|ScaledDithering|true|Fine dithering|b
0|GPU|Multisamples|1|Smooth edges|1=Off;2=2x;4=4x;8=8x
0|GPU|DownsampleMode|Disabled|Downsampling|Disabled=Off;Box;Adaptive
0|GPU|DisableInterlacing|true|No interlacing|b
0|GPU|ChromaSmoothing24Bit|false|Smoother videos|b
0|Display|CropMode|Overscan|Cut the edges|None=Nothing;Overscan=As a TV did;Borders=All borders
0|Display|LinearFiltering|true|Smooth when enlarged|b
0|Display|IntegerScaling|false|Whole-number scaling|b
0|Display|VSync|false|Vertical sync|b
= Speed
0|Main|EmulationSpeed|1.000000|Normal speed|0.5=50%;0.75=75%;0.9=90%;1=100%;1.1=110%;1.25=125%;1.5=150%;2=200%
0|Main|FastForwardSpeed|0.000000|Fast forward speed|1.5=150%;2=200%;3=300%;4=400%;5=500%;0=No limit
0|CDROM|ReadSpeedup|1|Disc reading|1=As it was;2=2x;3=3x;4=4x;6=6x;8=8x;10=10x
0|CDROM|SeekSpeedup|1|Disc seeking|1=As it was;2=2x;3=3x;4=4x;6=6x;8=8x;10=10x
0|BIOS|PatchFastBoot|false|Skip the PlayStation start-up|b
0|Main|RewindEnable|false|Rewinding|b
0|Main|RunaheadFrameCount|0|Less button delay|0=Off;1=1 frame;2=2 frames;3=3 frames
= Sound
0|Audio|OutputVolume|100|Volume|r0-100-10
0|Audio|FastForwardVolume|100|Volume in fast forward|r0-100-10
0|Audio|BufferSize|2048|Sound buffer|512=Shortest;1024=Short;2048=Normal;4096=Long
0|CDROM|MuteCDAudio|false|Mute music from the disc|b
= Features
0|Console|Region|Auto|Region|Auto=As the game;NTSC-U=America;NTSC-J=Japan;PAL=Europe
0|Console|Enable8MBRAM|false|8 MB of memory|b
0|Main|AutoLoadCheats|false|Cheats|b
0|Main|SaveStateOnExit|true|Save a state on closing|b
0|Main|ApplyGameSettings|true|Settings made for one game|b
0|Controller1|Type|DigitalController|Controller 1|AnalogController=DualShock;DigitalController=Without sticks;AnalogJoystick=Analog joystick;NeGcon;None=None
0|MemoryCards|Card1Type|PerGameTitle|Memory card 1|Shared=One for all;PerGame=One a disc;PerGameTitle=One a game;PerGameFileTitle=One a file;NonPersistent=Forget on closing;None=None
0|MemoryCards|Card2Type|None|Memory card 2|Shared=One for all;PerGame=One a disc;PerGameTitle=One a game;PerGameFileTitle=One a file;NonPersistent=Forget on closing;None=None
0|Display|ShowFPS|false|Show frames per second|b
0|Display|ShowSpeed|false|Show speed|b
0|Display|ShowResolution|false|Show resolution|b
0|Display|ShowOSDMessages|true|Messages on screen|b
0|Main|EnableDiscordPresence|false|Show the game on Discord|b
= Achievements
0|Cheevos|Enabled|false|RetroAchievements|b
0|Cheevos|ChallengeMode|false|Hardcore: no states or cheats|b
0|Cheevos|Leaderboards|true|Leaderboards|b";
                case "ppsspp": return @"
= Picture
0|Graphics|InternalResolution|0|Resolution|0=As the screen;1=PSP's own;2=2x;3=3x;4=4x, about 1080p;5=5x;6=6x;8=8x, about 4K;10=10x
0|DisplayLayout.Landscape|DisplayStretch|False|Stretch to the screen|B
0|DisplayLayout.Landscape|DisplayIntegerScale|False|Whole-number scaling|B
0|Graphics|GraphicsBackend|3 (VULKAN)|Graphics system|3 (VULKAN)=Vulkan;2 (DIRECT3D11)=Direct3D 11;0 (OPENGL)=OpenGL
0|Graphics|TextureFiltering|1|Texture filtering|1=Automatic;4=Automatic, best;2=Sharp pixels;3=Smooth
0|Graphics|AnisotropyLevel|4|Anisotropic filtering|0=Off;1=2x;2=4x;3=8x;4=16x
0|Graphics|MultiSampleLevel|0|Smooth edges|0=Off;1=2x;2=4x;3=8x
0|Graphics|TexScalingLevel|1|Texture upscaling|1=Off;2=2x;3=3x;4=4x;5=5x
0|Graphics|TexScalingType|0|Kind of upscaling|0=xBRZ;1=Hybrid;2=Bicubic;3=Hybrid and bicubic
0|Graphics|TexDeposterize|False|Smoother upscaled colours|B
0|Graphics|ReplaceTextures|True|Texture packs|B
0|Graphics|VerticalSync|True|Vertical sync|B
= Speed
0|Graphics|FrameSkip|0|Skip frames|0=Off;1;2;3;4
0|Graphics|AutoFrameSkip|False|Skip only when slow|B
0|Graphics|RenderDuplicateFrames|False|Show 30 frames as 60|B
0|Graphics|SkipBufferEffects|False|Skip buffer effects|B
0|CPU|CPUSpeed|0|PSP processor|0=As the game asks;222=222 MHz;266=266 MHz;333=333 MHz;444=444 MHz
0|CPU|IOTimingMethod|0|Disc speed|0=Fast;1=As this PC;2=As a real disc
= Sound
0|Sound|Enable|True|Sound|B
0|Sound|GameVolume|100|Volume|r0-100-10
0|Sound|ExtraAudioBuffering|False|Extra buffering|B
= Features
0|General|EnableCheats|False|Cheats|B
0|General|AutoLoadSaveState|0|Load a state on starting|0=Off;1=The oldest;2=The newest
0|General|RewindSnapshotInterval|0|Rewinding|0=Off;1=Every second;5=Every 5 seconds;10=Every 10 seconds
0|SystemParam|GameLanguage|-1|Language of games|-1=Automatic;1=English;0=Japanese;2=French;3=Spanish;4=German;5=Italian;6=Dutch;7=Portuguese;8=Russian
0|SystemParam|ButtonPreference|1|Button that confirms|1=Cross;0=Circle
0|SystemParam|PSPModel|1|PSP model|0=PSP-1000;1=PSP-2000 and 3000
0|Graphics|iShowStatusFlags|0|Show on screen|0=Nothing;2=Frames per second;4=Speed;6=Both
0|General|DiscordRichPresence|False|Show the game on Discord|B
= Achievements
0|Achievements|AchievementsEnable|False|RetroAchievements|B
0|Achievements|AchievementsChallengeMode|True|Hardcore: no states or cheats|B
0|Achievements|AchievementsSoundEffects|True|Its own sounds|B";
                case "dolphin": return @"
= Picture
1|Settings|InternalResolution|1|Resolution|1=GameCube's own;2=2x, about 720p;3=3x, about 1080p;4=4x, about 1440p;5=5x;6=6x, about 4K;8=8x, about 5K
1|Settings|AspectRatio|0|Picture shape|0=Automatic;1=16:9;2=4:3;3=Stretch
1|Settings|wideScreenHack|False|Widescreen 3D|B
0|Core|GFXBackend|Vulkan|Graphics system|Vulkan;D3D12=Direct3D 12;D3D=Direct3D 11;OGL=OpenGL;Software Renderer=Software
1|Settings|MSAA|0x00000001|Smooth edges|0x00000001=Off;0x00000002=2x;0x00000004=4x;0x00000008=8x
1|Settings|SSAA|False|Finer smoothing (SSAA)|B
1|Enhancements|MaxAnisotropy|-1|Anisotropic filtering|-1=As the game;0=1x;1=2x;2=4x;3=8x;4=16x
1|Enhancements|ForceTextureFiltering|0|Texture filtering|0=As the game;1=Sharp pixels;2=Smooth
1|Settings|HiresTextures|False|Texture packs|B
1|Settings|DisableFog|False|No fog|B
1|Settings|ShaderCompilationMode|0|Preparing effects|0=Wait for them;1=Slower, no stutter;2=Mixed, no stutter;3=Leave out until ready
1|Hardware|VSync|False|Vertical sync|B
= Speed
0|Core|EmulationSpeed|1.0|Normal speed|0.5=50%;0.75=75%;1.0=100%;1.25=125%;1.5=150%;2.0=200%;0.0=No limit
0|Core|CPUThread|True|Two processor cores|B
0|Core|FastDiscSpeed|False|Faster disc|B
0|Core|SkipIPL|True|Skip the GameCube start-up|B
0|Core|OverclockEnable|False|Change the processor speed|B
0|Core|Overclock|1.0|Processor speed|0.5=50%;0.75=75%;1.0=100%;1.25=125%;1.5=150%;2.0=200%
= Sound
0|DSP|Volume|100|Volume|r0-100-10
0|Core|DSPHLE|True|Fast sound|B
= Features
0|Core|EnableCheats|False|Cheats|B
0|Core|SelectedLanguage|0|GameCube language|0=English;1=German;2=French;3=Spanish;4=Italian;5=Dutch
0|Core|WiimoteEnableSpeaker|False|Wii Remote speaker|B
0|Core|WiiSDCard|True|Wii SD card|B
1|Settings|ShowFPS|False|Show frames per second|B
1|Settings|ShowSpeed|False|Show speed|B
= Achievements
2|Achievements|Enabled|False|RetroAchievements|B
2|Achievements|HardcoreEnabled|False|Hardcore: no states or cheats|B
2|Achievements|ProgressEnabled|False|Show progress|B";
                case "rmg": return @"
= Picture
1|User|frameBufferEmulation\nativeResFactor|0|Resolution|0=As the screen;1=N64's own;2=2x;3=3x, about 720p;4=4x;5=5x, about 1080p;6=6x, about 1440p;8=8x
1|User|frameBufferEmulation\aspect|1|Picture shape|1=4:3;2=16:9;3=16:9 in 3D;0=Stretch
1|User|video\multisampling|0|Smooth edges|0=Off;2=2x;4=4x;8=8x;16=16x
1|User|video\fxaa|0|Smooth edges (FXAA)|01
1|User|texture\bilinearMode|1|Texture filtering|0=As the N64;1=Smooth
1|User|texture\anisotropy|0|Anisotropic filtering|0=Off;2=2x;4=4x;8=8x;16=16x
1|User|textureFilter\txEnhancementMode|0|Texture upscaling|0=Off;2=x2;3=2xSaI;4=HQ2x;6=LQ2x;8=HQ4x
1|User|textureFilter\txHiresEnable|0|Texture packs|01
1|User|frameBufferEmulation\enableOverscan|0|Cut the edges|01
1|User|video\verticalSync|0|Vertical sync|01
= Sound
0|Rosalie's Mupen GUI - Audio Plugin|Volume|100|Volume|r0-100-10
0|Rosalie's Mupen GUI - Audio Plugin|Muted|False|Mute|B
0|Rosalie's Mupen GUI - Audio Plugin|Synchronize|False|Keep time with the sound|B
= Features
0|Rosalie's Mupen GUI Core Overlay|DisableExtraMem|False|Without the Expansion Pak|B
0|Rosalie's Mupen GUI|OnScreenDisplayEnabled|True|Messages on screen|B
1|User|onScreenDisplay\showFPS|0|Show frames per second|01
0|Rosalie's Mupen GUI|HideCursorInFullscreenEmulation|True|Hide the pointer|B
0|Rosalie's Mupen GUI|CheckForUpdates|True|Look for updates|B";
                case "xemu": return @"
= Picture
0|display.quality|surface_scale|1|Resolution|1=Xbox's own;2=2x, about 1080p;3=3x, about 1440p;4=4x, about 4K;5=5x;6=6x
0|display.ui|aspect_ratio|'auto'|Picture shape|'auto'=Automatic;'4x3'=4:3;'16x9'=16:9;'native'=As it comes
0|display.ui|fit|'scale'|Fill the screen|'scale'=Enlarge;'stretch'=Stretch;'center'=Leave the size
0|display|renderer|'OPENGL'|Graphics system|'VULKAN'=Vulkan;'OPENGL'=OpenGL
0|display|filtering|'linear'|When enlarged|'linear'=Smooth;'nearest'=Sharp pixels
0|display.window|vsync|true|Vertical sync|b
= Speed
0|general|skip_boot_anim|false|Skip the Xbox start-up|b
0|perf|hard_fpu|true|Fast maths|b
0|perf|cache_shaders|true|Remember effects|b
= Sound
0|audio|volume_limit|1|Volume|0=0%;0.2=20%;0.4=40%;0.6=60%;0.8=80%;1=100%
0|audio|use_dsp|false|Exact sound (slower)|b
0|audio|hrtf|true|Sound around the head|b
= Features
0|sys|mem_limit|'64'|Memory|'64'=64 MB, as sold;'128'=128 MB
0|sys|avpack|'hdtv'|Video cable|'hdtv'=HD;'vga'=VGA;'scart'=SCART;'svideo'=S-Video;'composite'=Composite;'rfu'=Aerial
0|display.ui|show_notifications|true|Messages on screen|b
0|general.updates|check|true|Look for updates|b";
                case "mednafen":
                    string shape = "aspect_mult2=Kept, clean steps;aspect=Kept, largest;aspect_int=Kept, whole steps;full=Stretch;0=Off", scale = "none=Off;hq2x=HQ2x;hq3x=HQ3x;hq4x=HQ4x;scale2x=Scale2x;scale3x=Scale3x;scale4x=Scale4x;2xsai=2xSaI;super2xsai=Super 2xSaI;supereagle=Super Eagle", look = "none=Off;autoip=Smooth;autoipsharper=Smooth, sharper;sabr=SABR;goat=TV tube;scale2x=Scale2x", s = "";
                    foreach (var c in new[] { "nes=NES", "snes=Super Nintendo", "md=Genesis" }) { string k = c.Split('=')[0]; s += "\n= " + c.Split('=')[1] + "\n0||" + k + ".stretch|aspect_mult2|Picture shape|" + shape + "\n0||" + k + ".correct_aspect|0|Pixels as on a TV|01\n0||" + k + ".shader|none|Look|" + look + "\n0||" + k + ".special|none|Upscaling|" + scale + "\n0||" + k + ".scanlines|0|Scan lines|r0-100-10\n0||" + k + ".videoip|0|Smooth when enlarged|01\n0||" + k + ".tblur|0|Blur moving things|01" + (k == "nes" ? "\n0||nes.no8lim|0|No flickering sprites|01\n0||nes.ntscblitter|0|Colours of a real NES|01\n0||nes.clipsides|0|Cut the sides|01\n0||nes.pal|0|European NES|01" : k == "snes" ? "\n0||snes.h_blend|0|Blend see-through dots|01\n0||snes.forcemono|0|Mono sound|01" : "\n0||md.region|game|Region|game=As the game;overseas_ntsc=America;overseas_pal=Europe;domestic_ntsc=Japan\n0||md.forcemono|0|Mono sound|01"); }
                    return s + "\n= Everything\n0||sound|1|Sound|01\n0||sound.volume|100|Volume|r0-150-10\n0||video.glvsync|1|Vertical sync|01\n0||fps.autoenable|0|Show frames per second|01";
                default: return "";
            }
        }
    }
}
