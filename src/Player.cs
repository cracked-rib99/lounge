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
        public class Unit { public string Platform, File, Name; public Press[] Buttons; public string[] Main; public bool Stick, Stays, Late, Point, Alone; public string Yours; public int Port; public string[] Shape = new string[0]; public Dictionary<string, string> Start = new Dictionary<string, string>(); }
        static Press P(string text, int id, string usual, int key) { return new Press { Text = text, Id = id, Usual = usual, Key = key }; }
        const int Z = 0x5A, X = 0x58, A = 0x41, S = 0x53, Q = 0x51, W = 0x57, Enter = 0x0D, Shift = 0xA1, C = 0x43, E = 0x45, R = 0x52, D = 0x44, F = 0x46;
        static Press[] Sony(bool two) { var l = new List<Press> { P("Cross", 0, "A", Z), P("Circle", 8, "B", X), P("Square", 1, "X", A), P("Triangle", 9, "Y", S), P(two ? "L1" : "L", 10, "LB", Q), P(two ? "R1" : "R", 11, "RB", W) }; if (two) l.AddRange(new[] { P("L2", 12, "LT", E), P("R2", 13, "RT", R), P("L3", 14, "LS", D), P("R3", 15, "RS", F) }); l.Add(P("Start", 3, "Start", Enter)); l.Add(P("Select", 2, "Back", Shift)); return l.ToArray(); }
        static Press[] Boy(bool more) { var l = new List<Press> { P("A", 8, "B", X), P("B", 0, "A", Z) }; if (more) l.AddRange(new[] { P("L", 10, "LB", Q), P("R", 11, "RB", W) }); l.Add(P("Start", 3, "Start", Enter)); l.Add(P("Select", 2, "Back", Shift)); return l.ToArray(); }
        static Press[] Two(string start) { return new[] { P("1", 0, "A", Z), P("2", 8, "B", X), P(start, 3, "Start", Enter) }; }
        public static readonly Unit[] Units = {
            new Unit { Platform = "NES", File = "mesen", Name = "Mesen", Buttons = new[] { P("A", 8, "A", X), P("B", 0, "X", Z), P("Start", 3, "Start", Enter), P("Select", 2, "Back", Shift) }, Shape = new[] { "mesen_aspect_ratio", "4:3", "16:9" }, Main = new[] { "mesen_palette", "mesen_ntsc_filter", "mesen_nospritelimit", "mesen_overclock" }, Start = { { "mesen_overscan_up", "8px" }, { "mesen_overscan_down", "8px" } } },
            new Unit { Platform = "Super Nintendo", File = "snes9x", Name = "Snes9x", Buttons = new[] { P("A", 8, "B", X), P("B", 0, "A", Z), P("X", 9, "Y", S), P("Y", 1, "X", A), P("L", 10, "LB", Q), P("R", 11, "RB", W), P("Start", 3, "Start", Enter), P("Select", 2, "Back", Shift) }, Shape = new[] { "snes9x_aspect", "4:3", "4:3" }, Main = new[] { "snes9x_blargg", "snes9x_mode7_hires", "snes9x_reduce_sprite_flicker", "snes9x_overclock_superfx" } },
            new Unit { Platform = "Sega Genesis", File = "genesis_plus_gx", Name = "Genesis Plus GX", Buttons = new[] { P("A", 1, "X", Z), P("B", 0, "A", X), P("C", 8, "B", C), P("X", 10, "LB", A), P("Y", 9, "Y", S), P("Z", 11, "RB", W), P("Start", 3, "Start", Enter), P("Mode", 2, "Back", Shift) }, Shape = new[] { "genesis_plus_gx_aspect_ratio", "4:3", "4:3" }, Main = new[] { "genesis_plus_gx_blargg_ntsc_filter", "genesis_plus_gx_no_sprite_limit", "genesis_plus_gx_overclock", "genesis_plus_gx_region_detect" } },
            // These draw with the graphics card, several times sharper than the console did.
            new Unit { Platform = "PlayStation", File = "swanstation", Name = "SwanStation", Stick = true, Port = 261, Shape = new[] { "swanstation_Display_AspectRatio", "4:3", "16:9", "swanstation_GPU_WidescreenHack", "false", "true" }, Buttons = Sony(true), Main = new[] { "swanstation_GPU_ResolutionScale", "swanstation_GPU_TextureFilter", "swanstation_GPU_PGXPEnable", "swanstation_Controller1_ForceAnalog" }, Start = { { "swanstation_GPU_Renderer", "D3D11" }, { "swanstation_GPU_ResolutionScale", "9" }, { "swanstation_GPU_PGXPEnable", "true" } } },
            new Unit { Platform = "Nintendo 64", File = "mupen64plus_next", Name = "Mupen64Plus-Next", Stick = true, Late = true, Shape = new[] { "mupen64plus-aspect", "4:3", "16:9 adjusted" }, Buttons = new[] { P("A", 0, "A", X), P("B", 1, "X", Z), P("Z", 12, "LT", A), P("L", 10, "LB", Q), P("R", 11, "RB", W), P("C buttons on A, B, X, Y", 13, "RT", C), P("Start", 3, "Start", Enter) }, Main = new[] { "mupen64plus-43screensize", "mupen64plus-BilinearMode", "mupen64plus-pak1", "mupen64plus-rdp-plugin" }, Start = { { "mupen64plus-43screensize", "2880x2160" }, { "mupen64plus-astick-deadzone", "0" }, { "mupen64plus-169screensize", "3840x2160" } } },
            new Unit { Platform = "PSP", File = "ppsspp", Name = "PPSSPP", Stick = true, Alone = true, Buttons = Sony(false), Main = new[] { "ppsspp_internal_resolution", Hud, Edges, "ppsspp_texture_scaling_level", "ppsspp_texture_filtering", "ppsspp_skip_buffer_effects", "ppsspp_frameskip" }, Start = { { "ppsspp_backend", "d3d11" }, { "ppsspp_internal_resolution", "3840x2176" } } },
            // Something new is left out for a moment instead of waited for (3): waiting stopped Twilight Princess for more than a second when a scene began.
            new Unit { Platform = "GameCube", File = "dolphin", Name = "Dolphin", Stick = true, Port = 1, Stays = true, Shape = new[] { "dolphin_widescreen_hack", "disabled", "enabled" }, Buttons = new[] { P("A", 8, "A", X), P("B", 0, "X", Z), P("X", 9, "B", S), P("Y", 1, "Y", A), P("L", 12, "LT", Q), P("R", 13, "RT", W), P("Z", 11, "RB", C), P("Start", 3, "Start", Enter) }, Main = new[] { "dolphin_efb_scale", Hud, Edges, "dolphin_max_anisotropy", "dolphin_shader_compilation_mode", "dolphin_efb_access_enable" }, Start = { { "dolphin_efb_scale", "4" }, { "dolphin_shader_compilation_mode", "3" }, { "dolphin_wait_for_shaders", "enabled" }, { "dolphin_osd_enabled", "disabled" } } },
            new Unit { Platform = "PlayStation 2", File = "pcsx2", Name = "PCSX2", Stick = true, Late = true, Shape = new[] { "pcsx2_widescreen_hint", "disabled", "enabled (16:9)" }, Buttons = Sony(true), Main = new[] { "pcsx2_bios", "pcsx2_upscale_multiplier", Hud, Edges, "pcsx2_blending_accuracy", "pcsx2_deinterlace_mode", "pcsx2_renderer", "pcsx2_fastcdvd" }, Start = { { "pcsx2_renderer", "D3D11" }, { "pcsx2_upscale_multiplier", "4x" }, { AutoGames.Blend, "Medium" }, { "pcsx2_mtvu", "enabled" }, { "pcsx2_axis_deadzone1", "0%" }, { "pcsx2_axis_deadzone2", "0%" }, { NewerFixes.Option, "enabled" }, { "pcsx2_vu_accurate_addsub", "enabled" } } },      // mtvu: the second vector unit gets a thread of its own, which halves the slowest frames of Burnout Revenge
            // With OpenGL, as its Vulkan does not go together with Direct3D here.
            new Unit { Platform = "Xbox", File = "xemu", Name = "xemu", Stick = true, Late = true, Shape = new[] { "xemu_video_aspect", "4:3", "16:9" }, Buttons = new[] { P("A", 0, "A", Z), P("B", 8, "B", X), P("X", 1, "X", A), P("Y", 9, "Y", S), P("White", 10, "LB", Q), P("Black", 11, "RB", W), P("Left trigger", 12, "LT", E), P("Right trigger", 13, "RT", R), P("Left stick press", 14, "LS", D), P("Right stick press", 15, "RS", F), P("Start", 3, "Start", Enter), P("Back", 2, "Back", Shift) }, Main = new[] { "xemu_surface_scale", Hud, Edges, "xemu_anisotropic_filtering", "xemu_force_quality_filtering", "xemu_skip_boot_anim", "xemu_use_dsp", "xemu_cpu_core" }, Start = { { "xemu_renderer", "opengl" }, { "xemu_surface_scale", "4" }, { "xemu_clock", "host" } } },
            // Consoles added because someone may want them. Two of the cores above play four of these as well.
            new Unit { Platform = "Atari 2600", File = "stella", Name = "Stella", Buttons = new[] { P("Fire", 0, "A", Z), P("Select", 2, "Back", Shift), P("Reset", 3, "Start", Enter), P("Left difficulty A", 10, "LB", Q), P("Left difficulty B", 12, "LT", E), P("Right difficulty A", 11, "RB", W), P("Right difficulty B", 13, "RT", R) }, Main = new[] { "stella_filter", "stella_phosphor", "stella_palette", "stella_console" } },
            new Unit { Platform = "Master System", File = "genesis_plus_gx", Name = "Genesis Plus GX", Buttons = Two("Pause"), Shape = new[] { "genesis_plus_gx_aspect_ratio", "4:3", "4:3" }, Main = new[] { "genesis_plus_gx_blargg_ntsc_filter", "genesis_plus_gx_no_sprite_limit", "genesis_plus_gx_ym2413", "genesis_plus_gx_region_detect" } },
            new Unit { Platform = "Arcade", File = "fbneo", Name = "FinalBurn Neo", Yours = "Some machines need the BIOS set of their maker beside the game, for example neogeo.zip.", Buttons = new[] { P("Button 1", 0, "A", Z), P("Button 2", 8, "B", X), P("Button 3", 1, "X", A), P("Button 4", 9, "Y", S), P("Button 5", 10, "LB", Q), P("Button 6", 11, "RB", W), P("Start", 3, "Start", Enter), P("Coin", 2, "Back", Shift) }, Main = new[] { "fbneo-vertical-mode", "fbneo-cpu-speed-adjust", "fbneo-hiscores", "fbneo-force-60hz" } },
            new Unit { Platform = "Game Boy", File = "gambatte", Name = "Gambatte", Alone = true, Buttons = Boy(false), Main = new[] { "gambatte_gb_colorization", "gambatte_gb_internal_palette", "gambatte_mix_frames" } },
            new Unit { Platform = "Neo Geo", File = "geolith", Name = "Geolith", Yours = "It needs the console's BIOS from you: aes.zip.", Buttons = new[] { P("A", 0, "A", Z), P("B", 8, "B", X), P("C", 1, "X", A), P("D", 9, "Y", S), P("Start", 3, "Start", Enter), P("Select", 2, "Back", Shift) }, Main = new[] { "geolith_system_type", "geolith_region", "geolith_aspect" } },
            new Unit { Platform = "Game Gear", File = "genesis_plus_gx", Name = "Genesis Plus GX", Alone = true, Buttons = Two("Start"), Main = new[] { "genesis_plus_gx_gg_extra", "genesis_plus_gx_no_sprite_limit" } },
            new Unit { Platform = "Sega CD", File = "genesis_plus_gx", Name = "Genesis Plus GX", Yours = "It needs the console's BIOS from you: bios_CD_U.bin, bios_CD_E.bin or bios_CD_J.bin.", Buttons = new[] { P("A", 1, "X", Z), P("B", 0, "A", X), P("C", 8, "B", C), P("X", 10, "LB", A), P("Y", 9, "Y", S), P("Z", 11, "RB", W), P("Start", 3, "Start", Enter), P("Mode", 2, "Back", Shift) }, Shape = new[] { "genesis_plus_gx_aspect_ratio", "4:3", "4:3" }, Main = new[] { "genesis_plus_gx_blargg_ntsc_filter", "genesis_plus_gx_no_sprite_limit", "genesis_plus_gx_region_detect" } },
            new Unit { Platform = "Saturn", File = "mednafen_saturn", Name = "Beetle Saturn", Yours = "It needs the console's BIOS from you: mpr-17933.bin for America and Europe, sega_101.bin for Japan.", Buttons = new[] { P("A", 1, "X", Z), P("B", 0, "A", X), P("C", 8, "B", C), P("X", 9, "Y", A), P("Y", 10, "LB", S), P("Z", 11, "RB", D), P("L", 12, "LT", Q), P("R", 13, "RT", W), P("Start", 3, "Start", Enter) }, Main = new[] { "beetle_saturn_region", "beetle_saturn_cart", "beetle_saturn_horizontal_blend" } },
            new Unit { Platform = "Game Boy Color", File = "gambatte", Name = "Gambatte", Alone = true, Buttons = Boy(false), Main = new[] { "gambatte_gbc_color_correction", "gambatte_mix_frames", "gambatte_dark_filter_level" } },
            new Unit { Platform = "Dreamcast", File = "flycast", Name = "Flycast", Stick = true, Shape = new[] { "reicast_widescreen_hack", "disabled", "enabled" }, Buttons = new[] { P("A", 0, "A", Z), P("B", 8, "B", X), P("X", 1, "X", A), P("Y", 9, "Y", S), P("Left trigger", 12, "LT", Q), P("Right trigger", 13, "RT", W), P("Start", 3, "Start", Enter) }, Main = new[] { "reicast_internal_resolution", Hud, Edges, "reicast_alpha_sorting", "reicast_anisotropic_filtering", "reicast_region" }, Start = { { "reicast_internal_resolution", "2880x2160" }, { "reicast_threaded_rendering", "disabled" } } },
            new Unit { Platform = "Game Boy Advance", File = "mgba", Name = "mGBA", Alone = true, Buttons = Boy(true), Main = new[] { "mgba_color_correction", "mgba_interframe_blending", "mgba_audio_low_pass_filter", "mgba_solar_sensor_level" } },
            // Point: the right stick is the pen on the lower screen, and the left one steers like the D-pad.
            new Unit { Platform = "Nintendo DS", File = "melonds", Name = "melonDS", Alone = true, Point = true, Buttons = Boy(true).Concat(new[] { P("X", 9, "Y", S), P("Y", 1, "X", A), P("Touch, aim with right stick", 15, "RS", F), P("Next screen layout", 13, "RT", R), P("Blow into microphone", 12, "LT", E), P("Close the lid", 14, "LS", D) }).ToArray(), Main = new[] { "melonds_screen_layout", "melonds_screen_gap", "melonds_opengl_renderer", "melonds_opengl_resolution", "melonds_console_mode" }, Start = { { "melonds_touch_mode", "Joystick" } } },
            // The remote with the Nunchuk (769): the right stick points at the screen.
            new Unit { Platform = "Wii", File = "dolphin", Name = "Dolphin", Stick = true, Stays = true, Port = 769, Buttons = new[] { P("A", 8, "A", X), P("B", 0, "B", Z), P("C on the Nunchuk", 9, "X", A), P("Z on the Nunchuk", 1, "Y", S), P("Minus", 10, "LB", Q), P("Plus", 11, "RB", W), P("Shake the Nunchuk", 12, "LT", E), P("Shake the remote", 13, "RT", R), P("1", 3, "Start", Enter), P("2", 2, "Back", Shift), P("Home", 15, "RS", F) }, Main = new[] { "dolphin_wiimote_default_device", "dolphin_efb_scale", Hud, Edges, "dolphin_widescreen", "dolphin_max_anisotropy", "dolphin_shader_compilation_mode" } },
            new Unit { Platform = "Nintendo 3DS", File = "azahar", Name = "Azahar", Stick = true, Alone = true, Yours = "It plays decrypted copies of your games.", Buttons = new[] { P("A", 8, "B", X), P("B", 0, "A", Z), P("X", 9, "Y", S), P("Y", 1, "X", A), P("L", 10, "LB", Q), P("R", 11, "RB", W), P("ZL", 12, "LT", E), P("ZR", 13, "RT", R), P("Touch, aim with right stick", 15, "RS", F), P("Swap the screens", 14, "LS", D), P("Start", 3, "Start", Enter), P("Select", 2, "Back", Shift) }, Main = new[] { "citra_resolution_factor", "citra_layout_option", "citra_swap_screen", "citra_texture_filter", "citra_is_new_3ds", "citra_region_value" }, Start = { { "citra_graphics_api", "OpenGL" }, { "citra_resolution_factor", "4" } } } };
        // Every core once, though some play several consoles.
        public static readonly Unit[] Kinds = Units.GroupBy(u => u.File).Select(g => g.First()).ToArray();
        public static string[] Plays(Unit u) { return Units.Where(x => x.File == u.File).Select(x => x.Platform).ToArray(); }
        public static Unit Of(string platform) { return Units.FirstOrDefault(u => u.Platform == platform); }
        static readonly string Cores = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cores");
        public static string Dll(Unit u) { return u.File == "xemu" && XboxCore.Own ? XboxCore.Dll : u.File == "pcsx2" && Ps2Core.Own ? Ps2Core.Dll : Path.Combine(Cores, u.File + "_libretro.dll"); }
        static string Files(Unit u) { return Path.Combine(Path.GetFullPath(Store.DataDir), "cores"); }
        public static string SystemDir { get { return Path.Combine(Cores, "system"); } }
        static string Root(Unit u) { return u.File == "pcsx2" ? Ps2Core.System : SystemDir; }
        public static string Folder(string platform) { return Path.Combine(Path.GetFullPath(Store.DataDir), "cores", platform == "Xbox" && XboxCore.Own ? XboxCore.States : platform == "PlayStation 2" && Ps2Core.Own ? Ps2Core.States : platform); }
        public static bool Has(string platform) { var u = Of(platform); return u != null && File.Exists(Dll(u)); }
        // On: Lounge plays this console itself, instead of an emulator beside it.
        public static bool On(string platform) { return Has(platform) && !Store.Settings.Outside.Contains(platform); }
        public static bool Can(Game g) { return g != null && g.Rom != null && On(g.Platform); }
        public static void Use(string platform, bool on) { Store.Settings.Outside.Remove(platform); if (!on) Store.Settings.Outside.Add(platform); Store.SaveSettings(); }

        // ---- the core's own settings
        // What a core starts with, unless Lounge begins elsewhere: a television hid the outer lines of the NES, and games leave rubbish there.
        // The PlayStation 2 adds in its own way, which the core only copies when asked to. Without that, shadows and roads in the GTA games have gaps, Killzone and Baldur's Gate turn white.
        static string First(string key, Game g) { string v; if (key == "xemu_force_quality_filtering") return Value("xemu_anisotropic_filtering", g) == "16" ? "enabled" : null;      // what the usual core calls 16x
             if (key == "pcsx2_bios") return Bring.Ps2Bios; if (key == "pcsx2_pgs_ss_tex") return "enabled"; if (key == "pcsx2_pgs_ssaa" || key == "pcsx2_pgs_high_res_scanout") return Fine(key, g); if (key == "xemu_cpu_core") return XboxCore.Own ? "direct" : null; if (key == "geolith_system_type") return File.Exists(Path.Combine(SystemDir, "aes.zip")) ? null : "mvs"; foreach (var u in Units) if (u.Start.TryGetValue(key, out v)) return v; return null; }
        public static string Value(string key) { var n = Now; return Value(key, n == null ? null : n.Game); }
        public static string Value(string key, Game g) { string v; return OwnOf(key, g, out v) || AutoOf(key, g, out v) ? v : Usual(key, g); }
        static bool Fits(string key, string v) { string[] fit; return !Fitted(key, out fit) || Array.IndexOf(fit, v) >= 0; }
        static bool OwnOf(string key, Game g, out string v) { v = null; var own = g == null ? null : g.State.Core; return own != null && own.TryGetValue(key, out v) && Fits(key, v); }
        // What the list says about a game, where that differs from what it would have anyway. More exact blending than advised is fine, too.
        static bool AutoOf(string key, Game g, out string v)
        {
            if (key == "pcsx2_bios") return (v = g == null || g.Platform != "PlayStation 2" ? null : Ps2Region.For(g.Serial, Usual(key, g))) != null;
            if (!Profiles.Option(g, key, out v) && !AutoGames.Of(g).TryGetValue(key, out v) || !Fits(key, v)) { v = null; return false; } string was = Usual(key, g); if (v == was) return false;
            return key != AutoGames.Blend || Array.IndexOf(AutoGames.Blends, v) > (was == null ? 1 : Array.IndexOf(AutoGames.Blends, was));
        }
        // What the player set for the console, or what Lounge starts with.
        static string Usual(string key, Game g) { string v; string[] fit; return Store.Settings.CoreOptions.TryGetValue(key, out v) && !(Fitted(key, out fit) && Array.IndexOf(fit, v) < 0) ? v : First(key, g); }
        // Lounge shows what a core draws with Direct3D 11, OpenGL or by itself. With the other choices a game does not start, or the core quietly draws without the graphics card.
        static readonly Dictionary<string, string[]> Fit = new Dictionary<string, string[]> { { "pcsx2_renderer", new[] { "D3D11", "paraLLEl-GS", "Software (HW)", "Software (SW)" } }, { "swanstation_GPU_Renderer", new[] { "D3D11", "OpenGL", "Software" } }, { "mupen64plus-rdp-plugin", new[] { "gliden64", "angrylion" } }, { "ppsspp_backend", new[] { "d3d11", "opengl" } }, { "xemu_renderer", new[] { "opengl" } }, { "citra_graphics_api", new[] { "OpenGL", "Software" } } };
        // The PlayStation 2 core's other renderer works everything out as the console did. It is right where the usual one is not, but slower in some games. Not every card can do it.
        const string Renderer = "pcsx2_renderer", Exact = "paraLLEl-GS"; static readonly string[] usual = { "D3D11", "Software (HW)", "Software (SW)" }; static readonly Lazy<bool> exact = new Lazy<bool>(() => { try { Inside.Load(); bool yes = Inside.co_exact() != 0; if (!yes) Store.Log("The exact renderer is not for this graphics card"); return yes; } catch (Exception e) { Store.Log("The exact renderer: " + e.Message); return false; } });
        public static void Look12() { if (Has("PlayStation 2")) System.Threading.Tasks.Task.Run(() => exact.Value); }      // asking takes a moment: done before anyone waits for it
        // The PS2 core makes a shader when a game first draws with it, which can hold a frame up. What it kept from earlier is made before the game starts. The exact renderer and the Xbox core do that by themselves, Dolphin when asked to (see Start).
        static void Warm()
        {
            try { var w = System.Diagnostics.Stopwatch.StartNew(); int n = Inside.co_warm(Path.Combine(SystemDir, "pcsx2", "cache", "d3d_shaders_sm50")); if (n > 0) Store.Log("Shaders made ahead: " + n + " in " + w.ElapsedMilliseconds + " ms"); }
            catch (Exception e) { Store.Log("Shaders made ahead: " + e.Message); }
        }
        static bool Exactly(Game g) { return g != null && g.Platform == "PlayStation 2" && Value(Renderer, g) == Exact; }
        static bool Fitted(string key, out string[] fit) { if (!Fit.TryGetValue(key, out fit)) return false; if (key == Renderer && !exact.Value) fit = usual; return true; }
        // It has settings of its own for how finely it draws. They follow the one for the resolution.
        static string Fine(string key, Game g)
        {
            string r = Value("pcsx2_upscale_multiplier", g) ?? ""; bool two = r.StartsWith("2"), more = r.StartsWith("4") || r.StartsWith("8"); if (more && Profiles.Does(g, "finest")) return key == "pcsx2_pgs_ssaa" ? "32x SSAA (ordered, can high-res 4x full)" : "enabled (4x, anti-aliased, full field height)";
            return key == "pcsx2_pgs_ssaa" ? more ? "16x SSAA (ordered, can high-res 4x)" : two ? "4x SSAA (ordered, can high-res)" : null : more ? "enabled (4x, anti-aliased)" : two ? "enabled" : null;
        }
        // Lounge's own, kept and shown like those of the core. The first value is the usual one.
        const string Hud = "lounge_hud", Edges = "lounge_sharpen";
        static readonly Core.Choice[] none = { }, ours = { new Core.Choice { Key = Hud, Text = "AI HUD", Values = new[] { "enabled", "disabled" } }, new Core.Choice { Key = Edges, Text = "Sharpening", Values = new[] { "enabled", "disabled" } } };
        // Scarface blurs what is far away with a copy of the picture at half the console's size. Beside the finer picture of today that looks like blocks, so it is left out.
        const string Far = "lounge_scarface_blur"; static readonly Core.Choice[] ours2 = ours.Concat(new[] { new Core.Choice { Key = Far, Text = "Scarface distance blur", Values = new[] { "disabled", "enabled" } } }).ToArray();
        static bool Blurs(Game g) { return Profiles.Does(g, "blur"); }
        static Core.Choice[] Ours(Unit u) { return u.File == "pcsx2" ? ours2 : u.File == "dolphin" || u.File == "xemu" || u.File == "ppsspp" || u.File == "flycast" ? ours : none; }
        static bool Knows(Player n, Core.Choice c) { return n.core.Choices.Any(x => x.Key == c.Key) || Ours(n.unit).Any(x => x.Key == c.Key); }
        // Tells the game's thread, which asks for every picture.
        volatile int slack = Slack.Usual, extra; internal void Look() { slack = Slack.All; extra = Slack.Extra(unit, Game); if (Ours(unit).Length == 0) return; core.Cleaner = Exactly(Game) && Value(Hud, Game) != "disabled"; core.BetterHud = !core.Cleaner && Value(Hud, Game) != "disabled"; core.Sharper = Value(Edges, Game) != "disabled"; core.FarPlain = Blurs(Game) && Value(Far, Game) != "enabled"; }
        static List<Core.Choice> Fitting(List<Core.Choice> l) { if (l != null) foreach (var c in l) { string[] fit; if (Fitted(c.Key, out fit)) { var v = fit.Where(x => c.Values.Contains(x)).ToArray(); if (v.Length > 0) c.Values = v; } } return l; }
        // Some options are only read when a game starts. until: what those had then, once they are changed.
        readonly Dictionary<string, string> until = new Dictionary<string, string>(); const string Later = "This takes effect when the game starts again";
        static bool Waits(Core.Choice c) { return c.Text.IndexOf("(Restart", StringComparison.OrdinalIgnoreCase) >= 0 || c.Key == "pcsx2_bios" || c.Key == NewerFixes.Option || c.Key == "pcsx2_system_memory" || c.Key == "pcsx2_renderer" || c.Key == "mupen64plus-43screensize" || c.Key == "mupen64plus-rdp-plugin"; }
        static string Wait(Core.Choice c) { var n = Now; string was; return n != null && n.until.TryGetValue(c.Key, out was) && was != (Value(c.Key) ?? c.Values[0]) ? "  (next restart)" : ""; }
        static void Note(Core.Choice c) { var n = Now; if (n != null && Waits(c) && n.core.Choices.Any(x => x.Key == c.Key) && !n.until.ContainsKey(c.Key)) n.until[c.Key] = Value(c.Key) ?? c.Values[0]; }
        // What belongs to the console or the hands that hold the controller, not to a game.
        public static bool Shared(string key) { return key == "pcsx2_bios" || key == "xemu_cpu_core" || key == "geolith_system_type" || key.Contains("deadzone") || key.StartsWith("lounge_slack_"); }
        // The lists have changed, or what was put aside is back.
        public static void Reread() { var n = Now; if (n != null) { n.core.Changed = true; n.Look(); } }
        public static void PutBack(Unit u, List<Core.Choice> l) { var here = Now; if (here != null && here.unit == u) { Drop(here.Game, l); return; } foreach (var c in l) { Note(c); Store.Settings.CoreOptions.Remove(c.Key); } Store.SaveSettings(); }
        // What still waits for the game to start again, as one text; empty when nothing does. Refused: what the player already said "not now" to.
        // Quitting without a question: the place in the game is kept, as when Lounge closes, and the next start goes on from there. Not when a changed setting would make that state useless.
        public static bool KeepsPlace { get { var n = Now; return Store.Settings.KeepPlace && n != null && (n.unit.Platform == "Xbox" ? Waiting == "" : CanGoOn); } }
        public static Game Left;                                      // quit just now, with its place kept
        public static bool KeepPlace() { var n = Now; if (n == null || !n.core.Keep(-1)) return false; Left = n.Game; return true; }
        public static void TurnKeep() { Store.Settings.KeepPlace = !Store.Settings.KeepPlace; Store.SaveSettings(); }
        static string PlaceFile(Game g) { return g.Rom == null ? null : Path.Combine(Folder(g.Platform), Path.GetFileNameWithoutExtension(g.Rom) + ".auto"); }
        public static bool HasPlace(Game g) { string f = Can(g) ? PlaceFile(g) : null; return f != null && File.Exists(f); }
        static void Aside(string f) { string old = f + ".unread"; if (File.Exists(old)) File.Delete(old); File.Move(f, old); }
        // The place is put aside, not deleted, until the next one.
        public static bool DropPlace(Game g) { try { if (HasPlace(g)) Aside(PlaceFile(g)); return true; } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Store.Log("State: " + e.Message); return false; } }
        public static string Waiting { get { var n = Now; if (n == null) return ""; var l = n.core.Choices.Where(c => Wait(c) != "").Select(c => c.Key + "=" + Value(c.Key)).ToList(); if (Late(n)) l.Add("shape"); return string.Join("|", l); } }
        public static string Refused = ""; public static bool AskAgain { get { string w = Waiting; if (w == "") Refused = ""; return w != "" && w != Refused; } }
        // A state brings the console's memory along, so what a game or the console only looks at while starting would stay as it was.
        public static bool CanGoOn { get { var n = Now; return n != null && n.unit.Platform != "Xbox" && !(Late(n) && n.told != null && !(WideFor(n.Game) && Widescreen.AtOnce(n.Game))) && !new[] { "pcsx2_bios", "pcsx2_system_memory", "pcsx2_fastboot" }.Any(k => ("|" + Waiting).Contains("|" + k + "=")); } }
        // Whether the shape changes only with the next start.
        bool Slow { get { return unit.Late || Widescreen.Coded(Game); } }
        static bool Late(Player n) { return n.Slow && n.wide != WideFor(n.Game); }
        // What a single game needs. GTA III lays its picture out 720 wide when the Xbox says the television is wide, but shows 640 of it: the right edge is missing.
        static bool Narrow(Game g) { return Profiles.Does(g, "4:3"); }
        // A saved place brings its own program along. Most games look at the shape only while they start, so a place saved in 4:3 goes on in 4:3, and a wide one stays wide.
        void Seen()
        {
            if (told == null) return; var ram = core.Ram(); bool was = ram != IntPtr.Zero && Widescreen.Inside(ram, told); Hold((was || wide && Widescreen.AtOnce(Game)) != wide);
            if (held && wide && !Game.State.ShapeTold) { Game.State.ShapeTold = true; System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(() => { Store.SaveStates(); if (Told != null) Told("This place was saved in 4:3. Start the game from the beginning for 16:9"); })); }
        }
        void Hold(bool h) { if (told == null || h == held) return; held = h; patched = wide && !h; core.Changed = true; }
        // The shape of the picture: 4:3 like the televisions of the time, or 16:9. The PSP is wide by itself. Late: the console asks only when it starts.
        public static bool Shapes(string platform) { return On(platform) && Of(platform).Shape.Length > 0; }
        // Every game has its own. It starts with 16:9 where the game can really draw that, otherwise with 4:3. Gives what there is to say about a change, or null.
        public static string Turn(Game g)
        {
            if (Narrow(g)) return g.Title + " always stays 4:3"; bool to = !WideFor(g); Fresh(g, () => Set(g, Form, to == Suits(g) ? null : to ? "16:9" : "4:3")); var n = Now; if (Widescreen.Patched(g) && !(to && Widescreen.AtOnce(g))) return "Saved places keep their shape. Start the game from the beginning for " + (to ? "16:9" : "4:3"); return n != null && n.Game == g && Late(n) ? Later : null;
        }
        volatile bool wide, patched, held; Widescreen.Mark[] told;      // held: the saved place that was loaded has the other shape
        string Shaped(string key) { if (patched && (key == Widescreen.Cheats || key == "dolphin_cheats_enabled")) return "enabled"; if (patched && key == "dolphin_widescreen_hack") return "disabled"; if (told != null && key == "pcsx2_widescreen_hint") return "disabled"; for (int i = 0; i < unit.Shape.Length; i += 3) if (unit.Shape[i] == key) return unit.Shape[i + (wide ? 2 : 1)]; return null; }
        // The Xbox core knows which games really draw a wide picture.
        public double Aspect { get { return unit.Shape.Length == 0 || wide && unit.Platform == "Xbox" ? core.Aspect : wide != held || Widescreen.Coded(Game) && core.Aspect > 1.6 ? 16 / 9.0 : 4 / 3.0; } }      // Dolphin sees by itself that a place saved with the code is wide
        public static List<Core.Choice> Choices(Unit u) { var n = Now; if (n != null && n.unit == u) return Fitting(n.core.Choices); if (u.File == "pcsx2") Ps2Core.Take(Bring.Copy); return Fitting(Core.Ask(Dll(u), Root(u), Folder(u.Platform), u.Stays)); }
        public static List<Core.Choice> Listed(Unit u) { var l = Choices(u); return l == null ? null : l.Where(c => Array.IndexOf(u.Shape, c.Key) < 0 && c.Key != "dolphin_aspect_ratio" && c.Key != "xemu_aspect_ratio").Concat(Ours(u)).ToList(); }
        public static string Say(Core.Choice c) { var n = Now; return Say(c, n != null && Knows(n, c) ? n.Game : null); }
        public static string Say(Core.Choice c, Game g) { int from = From(c, g); var n = Now; return Show(Valid(c, Value(c.Key, g))) + (from == 1 ? "  (this game)" : from == 2 ? "  (recommended)" : "") + (n != null && n.Game == g ? Wait(c) : ""); }
        // 0: as for every game, 1: set for this one, 2: from the list.
        public static int From(Core.Choice c, Game g) { string v; return OwnOf(c.Key, g, out v) ? 1 : Automatic(c, g) ? 2 : 0; }
        public static bool Automatic(Core.Choice c, Game g) { string v; return AutoOf(c.Key, g, out v) && c.Values.Contains(v) && v != Valid(c, Usual(c.Key, g)); }
        public static string Without(Core.Choice c, Game g) { string v; return Automatic(c, g) && AutoOf(c.Key, g, out v) ? v : Valid(c, Usual(c.Key, g)); }
        static string Valid(Core.Choice c, string v) { return v != null && c.Values.Contains(v) ? v : c.Values[0]; }
        // Sets an option for one game; null takes it back. The game's thread may be reading, so the list is replaced as a whole.
        public static void Own(Game g, Core.Choice c, string v)
        {
            var n = Now; bool here = n != null && n.Game == g; if (here) Note(c); Set(g, c.Key, v); if (here) { n.core.Changed = true; if (Wait(c) != "" && Told != null) Told(Later); }
        }
        static void Set(Game g, string key, string v) { var d = g.State.Core == null ? new Dictionary<string, string>() : new Dictionary<string, string>(g.State.Core); if (v == null) d.Remove(key); else d[key] = v; g.State.Core = d.Count == 0 ? null : d; Store.SaveStates(); }
        static void Fresh(Game g, Action change) { var n = Now; bool here = n != null && n.Game == g; if (here) foreach (var c in n.core.Choices) Note(c); change(); Store.SaveStates(); if (here) { if (!n.Slow) n.wide = WideFor(g); n.core.Changed = true; } }
        public static void Auto(Game g) { Fresh(g, () => g.State.NoAuto = !g.State.NoAuto); }
        public static void TurnFix(Game g, Fix f) { Fresh(g, () => { if (Profiles.Whole(g)) Profiles.Turn(g, f); else if (g.State.NoAuto) g.State.NoAuto = false; }); var n = Now; if (n != null && n.Game == g && (f.Listed.Length > 0 || n.Slow && f.What == "own 4:3") && Told != null) Told(Later); if (n != null && n.Game == g) n.Look(); }
        // Whether the player chose something else for what a fix sets.
        public static bool Instead(Game g, Fix f) { string v; return Profiles.Used(g, f) && (f.Option != null && OwnOf(f.Option, g, out v) && v != f.Value || f.What == "own blur" && Value(Far, g) == "enabled"); }
        public static void Drop(Game g, List<Core.Choice> l) { Fresh(g, () => g.State.Core = null); }
        // The picture's shape for one game: as for the console, 4:3, 16:9.
        const string Form = "shape"; static string Formed(Game g) { string v; return g != null && g.State.Core != null && g.State.Core.TryGetValue(Form, out v) ? v : null; }
        static bool Flat(Game g) { return AutoGames.Of(g).ContainsKey(AutoGames.Flat); }
        static bool Suits(Game g) { return Profiles.Whole(g) && !Narrow(g) && !Flat(g) && Widescreen.Knows(g); }
        static bool WideFor(Game g) { string v = Formed(g); return !Narrow(g) && (v != null ? v == "16:9" : Suits(g)); }
        public static string TurnSay(Game g) { var n = Now; string v = Formed(g); return (WideFor(g) ? "16:9" : "4:3") + (v != null ? "  (this game)" : Suits(g) && g.Platform == "Xbox" ? "  (if the game can)" : Suits(g) || Narrow(g) ? "  (recommended)" : "") + (n != null && n.Game == g && Late(n) ? "  (next restart)" : n != null && n.Game == g && n.held ? n.wide ? "  (this place is 4:3)" : "  (this place is 16:9)" : ""); }
        public static string Show(string v) { v = v.Replace(" (Default)", "").Replace(" (Recommended)", ""); string l = v.ToLowerInvariant(); return l == "disabled" || l == "none" ? "Off" : l == "enabled" ? "On" : v == "" ? v : char.ToUpperInvariant(v[0]) + v.Substring(1); }
        public static string Title(Core.Choice c) { string t = c.Text.Replace("Core-Provided ", "").Replace("Preferred ", ""); foreach (var group in new[] { "System > ", "Video > ", "Emulation > ", "HW Hacks > " }) if (t.StartsWith(group)) t = t.Substring(group.Length); int at = t.IndexOf(" ("); return at > 3 ? t.Substring(0, at) : t; }
        public static void Next(Core.Choice c) { Put(c, c.Values[(Math.Max(0, Array.IndexOf(c.Values, Value(c.Key))) + 1) % c.Values.Length]); }
        // Whether the running game has a value of its own for it.
        public static bool Special(Core.Choice c) { var n = Now; return n != null && Knows(n, c) && From(c, n.Game) == 1; }
        public static void Relook() { var n = Now; if (n != null) n.Look(); }
        public static void Put(Core.Choice c, string v)
        {
            var now = Now; bool mine = now != null && Waits(c) && Knows(now, c); Note(c);
            int at = Math.Max(0, Array.IndexOf(c.Values, v)); if (now != null && Knows(now, c) && !Shared(c.Key)) { Own(now.Game, c, c.Values[at] == Without(c, now.Game) ? null : c.Values[at]); return; }      // during a game it is that game's own
            if (c.Values[at] == (First(c.Key, Now == null ? null : Now.Game) ?? c.Values[0])) Store.Settings.CoreOptions.Remove(c.Key); else Store.Settings.CoreOptions[c.Key] = c.Values[at]; Store.SaveSettings(); var n = Now; if (n != null) n.core.Changed = true; if (mine && Wait(c) != "" && Told != null) Told(Later);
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
        volatile Tuple<Press, string>[][] map; readonly int[] pad = { -1, -1 }; long looked = -9999; readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew(); readonly int[] buzz = new int[2]; volatile bool calm; int pretend = -1;
        public Player(Game g) { Game = g; unit = Of(g.Platform); wide = WideFor(g); core = new Core(Dll(unit)) { Want = key => Shaped(key) ?? Value(key, g), Older = size => Bring.Older(Game, size), Port = unit.Port, Stays = unit.Stays, Ear = unit.File == "flycast", Watched = unit.File == "xemu" ? 3 : unit.File == "dolphin" ? 2 : unit.File == "ppsspp" ? 4 : unit.File == "flycast" ? 5 : Ours(unit).Length > 0 ? 1 : 0 }; Look(); if (unit.File == "pcsx2") core.Before = dll => { patched = Widescreen.Ready(g, wide, out told); if (From(core.Choices.FirstOrDefault(c => c.Key == "pcsx2_bios") ?? new Core.Choice { Key = "", Values = new[] { "" } }, g) == 2) Store.Log("Region: played with " + Value("pcsx2_bios", g)); NewerFixes.Build(Dll(unit), g); if (!Exactly(g)) Warm(); if (!Ps2Core.Own) { NewerFixes.Room(dll); NewerFixes.Table(dll); core.Parts = NewerFixes.Parts(dll); } if (Profiles.Does(g, "films")) core.Wipe = "pcsx2_trilinear_filtering"; NewerFixes.Choose(dll, g, Value(NewerFixes.Option, g) == "enabled"); }; if (unit.File == "dolphin") core.Before = dll => { patched = Widescreen.Cube(g, wide); }; if (unit.File == "xemu") core.Before = dll => { string own = Path.Combine(XboxCore.Dir, "xbox_eeprom.bin"), f = XboxRegion.For(g.Rom) ?? (File.Exists(own) ? own : ""); Inside.co_set(Inside.Text("xemu_eeprom_path"), Inside.Text(f)); if (XboxCore.Own) Inside.co_set(Inside.Text("xemu_hdd_path"), Inside.Text(XboxCore.Disk)); }; if (unit.File == "xemu") { core.Ready = b => XboxState.Ready(b, XboxCore.Disk); core.Quiet = XboxState.Quiet; } core.Poll = Poll; core.Each = Shake; core.Rested = Still; Goals = new Goals(core, g.Platform, g.Rom); core.Loaded = Goals.Begin; core.Leaving = Goals.End; core.Aside = Goals.Aside; core.Astate = Goals.Astate; core.Restarted = () => { Goals.Reset(); Hold(false); }; core.Back = Seen; Learn(); }
        void Learn() { map = new[] { 1, 2 }.Select(n => unit.Buttons.Select(p => Tuple.Create(p, Button(unit, n, p))).ToArray()).ToArray(); }
        // ready: null, or what went wrong. ended comes only after a start that went well.
        public void Start(Func<bool> go, Action<string> ready, Action<string> ended)
        {
            core.Go = go; core.Ended = e => { if (Now == this) Now = null; if (!failed) ended(e); }; Now = this; core.Start(Game.Rom, Root(unit), Folder(unit.Platform), e => { failed = e != null; if (failed && Now == this) Now = null; ready(e); }, () => { string dir = Folder(unit.Platform), no = Bring.Ready(unit.Platform, Path.Combine(Cores, "system"), dir); if (no != null) throw new InvalidDataException(no); return Bring.List(Game.Rom, dir); });
        }
        // What was held when the game comes to the front was meant for the menu.
        public void Calm() { calm = true; }
        void Poll()
        {
            Native.Pad p; if (clock.ElapsedMilliseconds - looked > 2000) { looked = clock.ElapsedMilliseconds; int n = 0; pad[0] = pad[1] = -1; for (int i = 0; i < 4 && n < 2; i++) if (Native.XInputGetState(i, out p) == 0) pad[n++] = i; }
            bool any = false, keys = Typing();
            for (int n = 0; n < 2; n++)
            {
                int h = 0, lx = 0, ly = 0, rx = 0, ry = 0, l2 = 0, r2 = 0; if (pad[n] >= 0)
                {
                    if (Native.XInputGetState(pad[n], out p) == 0)
                    {
                        if (unit.Point) Slack.Round(p.RX, p.RY, slack, 0, out rx, out ry); if (unit.Stick) { Slack.Round(p.LX, p.LY, slack, extra, out lx, out ly); Slack.Round(p.RX, p.RY, slack, extra, out rx, out ry); foreach (var m in map[n]) if (m.Item1.Id == 12) l2 = Pull(p, m.Item2); else if (m.Item1.Id == 13) r2 = Pull(p, m.Item2); }
                        foreach (var m in map[n]) if (Held(p, m.Item2)) h |= 1 << m.Item1.Id; 
                        bool s = !unit.Stick; if (Held(p, "Up") || s && Held(p, "L-up")) h |= 16; if (Held(p, "Down") || s && Held(p, "L-down")) h |= 32; if (Held(p, "Left") || s && Held(p, "L-left")) h |= 64; if (Held(p, "Right") || s && Held(p, "L-right")) h |= 128;
                    }
                    else looked = -9999;
                }
                if (n == 0 && keys) { foreach (var b in unit.Buttons) if (GetAsyncKeyState(b.Key) < 0) { h |= 1 << b.Id; if (b.Id == 12) l2 = 32767; if (b.Id == 13) r2 = 32767; } for (int i = 0; i < 4; i++) if (GetAsyncKeyState(new[] { 0x26, 0x28, 0x25, 0x27 }[i]) < 0) h |= 16 << i; }
                if (n == 0 && pretend >= 0) { h = pretend; calm = false; lx = 0; if ((h & 1 << 20) != 0) lx = 32767; if ((h & 1 << 21) != 0) ly = -32767; }
                any |= h != 0; if (calm) Inside.co_input(n, 0, 0, 0, 0, 0, 0, 0); else Inside.co_input(n, h & 0xFFFF, lx, ly, rx, ry, l2, r2);
            }
            if (!any) calm = false;
        }
        static int Pull(Native.Pad p, string n) { return n == "LT" ? p.LT * 32767 / 255 : n == "RT" ? p.RT * 32767 / 255 : Held(p, n) ? 32767 : 0; }
        void Shake() { for (int n = 0; n < 2; n++) { int b = Inside.co_buzz(n); if (b == buzz[n]) continue; buzz[n] = b; if (pad[n] >= 0) Pause.Shake(pad[n], b & 0xFFFF, b >> 16 & 0xFFFF); } Goals.Frame(); }
        void Still() { for (int n = 0; n < 2; n++) if (buzz[n] != 0) { buzz[n] = 0; if (pad[n] >= 0) Pause.Shake(pad[n], 0, 0); } Goals.Idle(); }
        public Goals Goals; public static Action<string> Told;
        internal void Press2(int buttons) { pretend = buttons; }
        internal void Hold(int buttons, int ms) { pretend = buttons; Thread.Sleep(ms); pretend = -1; }       // tests

        // Lounge closes in the middle of a game: where it was is kept for the next time.
        public void Close() { core.Keep(-1); core.Ended = null; core.Stop(3000); if (Now == this) Now = null; }
        // True when the game went on from there.
        public bool Missed;                                           // there was a place, but the core did not take it
        public bool GoOn() { string f = core.StateFile(-1); if (!File.Exists(f)) return false; bool ok = false; if (unit.File == "xemu") for (int n = 0; n < 10 && !ok && Now == this; n++) { core.RunFor(n == 0 ? 3500 : 700); ok = core.Fetch(-1); if (ok) core.RunFor(1); } else ok = core.Fetch(-1); Missed = !ok;      // the Xbox first has to be on for a while: in its first second the core crashes on a state, then it refuses one for a moment
            try { if (ok) File.Delete(f); else Aside(f); } catch (IOException e) { Store.Log("State: " + e.Message); } return ok; }

        // What the overlay offers.
        public static Emulator.Kit KitFor(string platform)
        {
            var u = Of(platform); var k = new Emulator.Kit { Name = u.Name, Slots = 3 }; Func<Player> n = () => Now;
            k.Keep = s => { var p = n(); return p != null && p.core.Keep(s); }; k.Fetch = s => { var p = n(); return p != null && p.core.Fetch(s); }; k.When = s => { var p = n(); if (p == null) return null; string f = p.core.StateFile(s); return File.Exists(f) ? File.GetLastWriteTime(f) : (DateTime?)null; };
            k.Tools.Add(new Emulator.Tool { Text = "Fast forward", Show = () => n() != null && n().core.Fast ? "On" : "Off", Run = () => { if (n() != null) n().core.Fast = !n().core.Fast; } });
            k.Tools.Add(new Emulator.Tool { Text = "Smooth picture", Show = () => Store.Settings.SmoothCore ? "On" : "Off", Run = () => { Store.Settings.SmoothCore = !Store.Settings.SmoothCore; Store.SaveSettings(); } });
            if (Scanlines.Fits) k.Tools.Add(new Emulator.Tool { Text = "Scanlines", Show = () => Scanlines.Say, Run = Scanlines.Turn });
            if (Shapes(platform)) { if (Now != null) k.Tools.Add(new Emulator.Tool { Text = "Picture shape", Show = () => n() == null ? "" : TurnSay(n().Game), Run = () => { string t = n() == null ? null : Turn(n().Game); if (t != null && Told != null) Told(t); } }); k.Tools.Add(new Emulator.Tool { Text = "Side art", Show = () => Store.Settings.SideArt ? "On" : "Off", Run = () => { Store.Settings.SideArt = !Store.Settings.SideArt; Store.SaveSettings(); } }); }
            var now = Now; if (now != null && now.unit == u) foreach (var c in (Blurs(now.Game) ? u.Main.Concat(new[] { Far }) : u.Main).Select(m => Fitting(now.core.Choices).Concat(Ours(u)).FirstOrDefault(x => x.Key == m)).Where(x => x != null)) { var o = c; k.Tools.Add(new Emulator.Tool { Text = Title(o), Show = () => Say(o), Run = () => Next(o) }); }
            int disc = 0, discs = now != null && now.unit == u ? now.core.Discs(out disc) : 0; if (discs > 1) k.Tools.Add(new Emulator.Tool { Text = "Disc", Show = () => { var p = n(); int at = 0; if (p != null) p.core.Discs(out at); return (at + 1) + " of " + discs; }, Run = () => { var p = n(); int at; if (p != null) { p.core.Discs(out at); p.core.Disc((at + 1) % discs); } } });
            k.Tools.Add(new Emulator.Tool { Text = "Reset the console", Ask = true, Run = () => { if (n() != null) n().core.Reset(); } }); return k;
        }
    }

    partial class MainWindow
    {
        readonly Grid game = new Grid { Background = Brushes.Black, Visibility = Visibility.Collapsed, ClipToBounds = true }; readonly Frame frame = new Frame(); readonly Image screen = new Image { Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        Display display = Blank(); static Display Blank() { return new Display { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed }; } bool direct; readonly DispatcherTimer look = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        WriteableBitmap bitmap; int seen; double shape; Rect place; bool drawing, smooth, art; DateTime began; readonly Image[] sides = { new Image { Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Left }, new Image { Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Right } };
        bool InGame { get { return game.Visibility == Visibility.Visible; } }

        // Windows keeps the last picture of a window until the next one comes, so each game gets a window of its own: else the game before stays in view while this one loads.
        void NewDisplay()
        {
            if (!display.Used) return; int at = game.Children.IndexOf(display); if (at >= 0) game.Children.RemoveAt(at); display.Dispose(); display = Blank(); if (at >= 0) game.Children.Insert(at, display);
        }
        void ShowGame(bool on)
        {
            var p = Player.Now; if (p == null) on = false; if (on) { EndStarting(); Arrange(p); }
            game.Visibility = on ? Visibility.Visible : Visibility.Collapsed; if (p != null) { if (on) p.Calm(); p.Shown = on; } frame.Run(on && Stage.Framed(p.Game.Platform));
            if (on != drawing) { drawing = on; if (on) look.Start(); else { look.Stop(); CompositionTarget.Rendering -= Draw; } } if (!on) { bitmap = null; screen.Source = null; }
            bool alive = !on && front; Orb.Run(alive && Look.Now == Look.Xbox); scenery.Run(alive); clock.Run(alive); Pace(alive); Hear(); if (on) { stirred = DateTime.UtcNow; Cursor = Cursors.None; }
        }
        void Arrange(Player p)
        {
            shape = p.Aspect; smooth = Store.Settings.SmoothCore; art = Store.Settings.SideArt; bool framed = Stage.Framed(p.Game.Platform); double s = Scale, wide = ActualWidth / s, high = ActualHeight / s, a = shape;
            if (framed) place = Surround.Hole(wide, a); else { double w = Math.Min(wide, high * a); place = new Rect((wide - w) / 2, (high - w / a) / 2, w, w / a); }
            foreach (var i in sides) { game.Children.Remove(i); i.Source = null; } if (!framed && art && place.X >= 40)
            {
                var from = PresentationSource.FromVisual(this); double k = s * (from == null ? 1 : from.CompositionTarget.TransformToDevice.M11); var two = Sides.For(p.Game.Platform, place.X, high, k); for (int i = 0; i < 2; i++) { sides[i].Source = two[i]; sides[i].Width = place.X; sides[i].Height = high; game.Children.Insert(0, sides[i]); }
            }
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
            if (starting.Visibility == Visibility.Visible) { Fade(0, 1, 220); await Task.Delay(Ui.NoAnim ? 1 : 240); if (Player.Now != p) { Fade(1, 0, 1); return; } if (starting.Visibility == Visibility.Visible) ShowGame(true); Fade(1, 0, 320); Ui.From(screen, OpacityProperty, 0, 1, Display.Rise); } if (!InGame) Pause.Freeze(p.Game); if (!p.Game.State.Tuned) { p.Game.State.Tuned = true; Store.SaveStates(); Toast("Recommended settings loaded", p.Game); } if (on) Toast(p.Game.Title + " resumed", p.Game); else if (same || p.Missed) Toast("The game could not go on from there and started from the beginning"); same = false;
        }
        Rect GamePicture() { if (!InGame || !Stage.Framed(runner.Current.Platform)) return Rect.Empty; double k = Scale * PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11; return new Rect(Math.Round(place.X * k), Math.Round(place.Y * k), Math.Floor(place.Width * k), Math.Floor(place.Height * k)); }
        void SetUpPlayer()
        {
            look.Tick += (s, e) => { var p = Player.Now; if (p != null) p.Look(); if (p != null && InGame && (Math.Abs(p.Aspect - shape) > .001 || art != Store.Settings.SideArt || smooth != Store.Settings.SmoothCore || display.Failed && display.IsVisible)) Arrange(p); }; direct = !test; Player.Told = t => Post(() => { if (over.Open) over.Tell(t); else Toast(t); }); runner.Prepare = p => { p.Goals.Told = n => Post(() => Earned(n)); if (direct) { NewDisplay(); p.core.Screen = display; } };
            runner.ToInner = () => { Pause.Wake(); ShowGame(true); if (!test) Native.Focus(handle); Status(); }; runner.Failed = e => Post(() => { EndStarting(); Status(); Toast(e); });
            Core.GaveUp = t => { string more = Environment.GetEnvironmentVariable("LOUNGE_FELL"); if (test && more == null) return; var g = runner.Lost(); global::System.Diagnostics.Process.Start(global::System.Reflection.Assembly.GetExecutingAssembly().Location, "--fell " + global::System.Diagnostics.Process.GetCurrentProcess().Id + " \"" + (g == null ? "The game" : g.Title.Replace("\"", "")) + "\" " + (test ? more : "")); };
            runner.Go = g => { var p = Player.Now; return p != null && p.Shown && !parting && !Pause.On && (front || test || over.Open) && (!over.Open || g.State.NoPause); }; runner.Typing = () => front && !over.Open; Pause.Inside = () => Player.Now != null;
        }

        // ---- menus
        void CoreMenu(Player.Unit u, bool all = false)
        {
            var list = Player.Listed(u); if (list == null) { Toast("Quit the game first"); return; }
            menu.Show(all ? "All " + u.Platform + " settings" : u.Platform + " settings", (Player.Now != null && Player.Of(Player.Now.Game.Platform) == u ? "For " + Player.Now.Game.Title + " only. Other games keep theirs." : "Played with " + u.Name + ". For games that have nothing of their own; each game's profile counts first."), () =>
            {
                var m = (all ? list : u.Main.Select(k => list.FirstOrDefault(c => c.Key == k)).Where(c => c != null)).Select(c => I(Player.Title(c), () => Player.Next(c), Player.Say(c), true)).ToList();
                if (!all) { if (u.Platform == "Xbox") m.Insert(0, I("Boot ROM, BIOS and hard disk", XboxCoreMenu, XboxSay, true)); m.Insert(u.Platform == "Xbox" ? 1 : 0, I("Smooth picture", () => { Store.Settings.SmoothCore = !Store.Settings.SmoothCore; Store.SaveSettings(); }, Store.Settings.SmoothCore ? "On" : "Off", true)); if (Scanlines.Fits) m.Insert(u.Platform == "Xbox" ? 2 : 1, I("Scanlines", Scanlines.Turn, Scanlines.Say, true)); if (Player.Shapes(u.Platform)) { int at = u.Platform == "Xbox" ? 1 : 0; m.Insert(at, I("Side art", () => { Store.Settings.SideArt = !Store.Settings.SideArt; Store.SaveSettings(); }, Store.Settings.SideArt ? "On" : "Off", true)); } if (list.Count > 0) m.Add(I("All settings", () => CoreMenu(u, true), list.Count.ToString(), true)); m.Add(I("Back to recommended", () => { Player.PutBack(u, list); Toast("The recommended settings are back"); }, null, true)); } return m;
            }, all ? null : (Action)AskRestart);
        }
        // Left the settings while something waits for the game to start again.
        void AskRestart()
        {
            if (!Player.AskAgain) return; string w = Player.Waiting; bool on = Player.CanGoOn; var p = Player.Now;
            menu.Show("Restart the game?", "Your changes to the settings take effect when " + p.Game.Title + " starts again." + (on ? "" : " Anything not saved in the game will be lost."), () =>
            {
                var m = new List<MenuItemDef>(); if (on) m.Add(I("Restart and go on from here", () => Again(true))); m.Add(I(on ? "Restart from the beginning" : "Restart the game", () => Again(false))); m.Add(I("Not now", () => { Player.Refused = w; menu.Back(); }, null, true)); if (!on) m.Reverse(); return m;      // nothing is lost by a press too many
            }, () => Player.Refused = w);
        }
        // Ends the game and starts it again, from the same place if wanted. False when its place could not be kept; then it goes on running.
        Game afresh; bool same;
        bool Again(bool here)
        {
            var p = Player.Now; if (p == null) return false; if (here && !p.core.Keep(-1)) { Toast("The place in the game could not be kept, so it was not restarted"); return false; } Player.Refused = ""; afresh = p.Game; same = here; if (!runner.Quit(false)) { afresh = null; return false; } return true;
        }
        // For the photo beside a list of buttons: the button is the one named in the line that is lit.
        static Action<PadCard, MenuItemDef> Beside(string platform) { var u = Player.Of(platform); if (u == null || !PadArt.Has(platform)) return null; return (card, line) => { var b = u.Buttons.FirstOrDefault(x => x.Text == line.Text); card.Show(u, b, b == null ? "" : line.Value ?? "", Player.On(platform) ? null : "Choose a button to change it"); }; }
        static Action<PadCard, MenuItemDef> Waiting(string platform, string button) { var u = Player.Of(platform); if (u == null || !PadArt.Has(platform)) return null; return (card, line) => card.Show(u, u.Buttons.FirstOrDefault(x => x.Text == button), null, "Press the button for " + button); }
        internal static string PadName(string s) { return s == "" ? "None" : s == "Back" ? "View" : s == "Start" ? "Menu" : s == "LS" || s == "RS" ? s[0] + " stick, pressed" : s.Contains("-") ? s[0] + " stick " + s.Substring(2) : s.Length > 2 ? "D-pad " + s.ToLowerInvariant() : s; }
        void CorePads(Player.Unit u, int player = 1)
        {
            menu.Show(u.Platform + (player == 2 ? " player 2" : " buttons"), "Choose one, then press the button that should do it. The D-pad" + (u.Point ? " and the left stick always steer; the right stick moves the pen." : u.Stick ? " and the sticks stay as they are." : " and the left stick always steer."), () =>
            {
                var m = u.Buttons.Select(b => I(b.Text, () => CoreAsk(u, player, b), PadName(Player.Button(u, player, b)), true)).ToList();
                m.Insert(0, I("Usual layout", () => { Player.Usual(u, player); Toast("The usual layout is set"); }, null, true)); if (player == 1 && !u.Alone) m.Insert(1, I("Player 2", () => CorePads(u, 2), null, true)); return m;
            }, null, Beside(u.Platform), player == 1 && !u.Alone ? 2 : 1);
        }
        void CoreAsk(Player.Unit u, int player, Player.Press b)
        {
            object level = null; var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) }; var end = DateTime.UtcNow.AddSeconds(8); Action stop = () => { t.Stop(); pads.Catch = null; }; Action done = () => { stop(); if (menu.Token == level) menu.Back(); }; Action<string> set = v => { string lost = Player.Button(u, player, b, v); if (lost != null) Toast(lost + " has no button now"); };
            menu.Show("Press the button for " + b.Text, u.Platform + (player == 2 ? ", player 2" : "") + ". It is " + PadName(Player.Button(u, player, b)) + " now. Without a press, nothing changes after 8 seconds.", () => new List<MenuItemDef> { I("Leave it", done, null, true), I("No button", () => { set(""); done(); }, null, true) }, null, Waiting(u.Platform, b.Text)); level = menu.Token;
            t.Tick += (s, e) => { if (menu.Token != level) stop(); else if (DateTime.UtcNow > end) done(); }; t.Start(); pads.Catch = got => Post(() => { if (menu.Token != level || !t.IsEnabled) return; Sound.Ok(); set(got); done(); });
        }
    }
}
