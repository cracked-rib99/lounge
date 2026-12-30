using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Lounge
{
    // How the screen looks while a platform is open: colours, corners, lettering, sounds, a backdrop and a badge, all drawn here.
    class Look
    {
        public string Name; public Color Bright, Body, Dim, Ink, Glass1, Glass2, Lit1, Lit2, Edge1, Edge2, Glow, Rim, Cap, Hair, Shade, Sheet1, Sheet2;
        public Color[] Back; public Color Accent, Shell, Print; public double Round = 1; public string Font = "Bahnschrift"; public bool Pixel, Slant, Chip, Light; public Action<Brushwork> Far, Near; public Action<Brushwork> Badge;

        static Color C(int v, int a = 255) { return Color.FromArgb((byte)a, (byte)(v >> 16), (byte)(v >> 8), (byte)v); }
        public static Color Mix(Color a, Color b, double t, int alpha = -1) { Func<byte, byte, byte> m = (x, y) => (byte)(x + (y - x) * t); return Color.FromArgb(alpha < 0 ? m(a.A, b.A) : (byte)alpha, m(a.R, b.R), m(a.G, b.G), m(a.B, b.B)); }

        // The original Xbox look, used wherever no single platform is open.
        public static readonly Look Xbox = new Look
        {
            Name = "Xbox", Bright = C(0xE9FFBA), Body = C(0xBEE870), Dim = C(0x7AA83E), Ink = C(0x0A1800), Glass1 = C(0x113202, 225), Glass2 = C(0x040F00, 225), Lit1 = C(0xF0F680), Lit2 = C(0xA4B814), Edge1 = C(0xB0EE3A), Edge2 = C(0x2E5C06),
            Glow = C(0xA0E220), Rim = C(0x3A680C), Cap = C(0x224208), Hair = C(0xA0E220, 70), Shade = C(0x000600, 180), Sheet1 = C(0x143603), Sheet2 = C(0x040F00), Back = new[] { C(0x32700E), C(0x163E06), C(0x041100) }, Accent = C(0xA0E220), Shell = C(0x6CB414), Print = C(0x16380A)
        };

        static Look Dark(string name, int accent, int glass, int glass2, int b0, int b1, int b2, double round, int shell, int print, Action<Brushwork> far, Action<Brushwork> near, Action<Brushwork> badge, string font = null)
        {
            Color a = C(accent), g = C(glass), w = Colors.White, k = Colors.Black; double light = (.3 * a.R + .59 * a.G + .11 * a.B) / 255; var body = Mix(a, w, light > .5 ? .6 : .74);
            return new Look { Name = name, Accent = a, Bright = Mix(a, w, .88), Body = body, Dim = Mix(body, g, .36), Ink = light > .42 ? Mix(a, k, .88) : w, Glass1 = C(glass, 214), Glass2 = C(glass2, 222), Lit1 = Mix(a, w, light > .42 ? .42 : .16), Lit2 = a, Edge1 = Mix(a, w, .22), Edge2 = Mix(a, k, .6),
                Glow = a, Rim = Mix(a, g, .62), Cap = Mix(g, a, .16), Hair = C(accent, 70), Shade = Mix(C(b2), k, .4, 180), Sheet1 = Mix(g, w, .05), Sheet2 = C(glass2), Back = new[] { C(b0), C(b1), C(b2) }, Round = round, Shell = C(shell), Print = C(print), Far = far, Near = near, Badge = badge, Font = font ?? "Bahnschrift" };
        }
        // White consoles: dark lettering on pale panels.
        static Look Pale(string name, int accent, int b0, int b1, int b2, double round, int shell, int print, Action<Brushwork> far, Action<Brushwork> near, Action<Brushwork> badge, string font)
        {
            Color a = C(accent), k = Colors.Black, w = Colors.White; double light = (.3 * a.R + .59 * a.G + .11 * a.B) / 255;
            return new Look { Name = name, Light = true, Accent = a, Bright = C(0x23282E), Body = C(0x3E464E), Dim = C(0x6C767F), Ink = light > .62 ? C(0x10222A) : w, Glass1 = C(0xFFFFFF, 226), Glass2 = C(0xE9EDF0, 226), Lit1 = Mix(a, w, .22), Lit2 = a, Edge1 = Mix(a, w, .3), Edge2 = Mix(a, C(0xB8C0C6), .55),
                Glow = a, Rim = C(0xB4BDC4), Cap = C(0xDDE3E7), Hair = C(accent, 60), Shade = C(0xE6EAED, 214), Sheet1 = C(0xFFFFFF), Sheet2 = C(0xEDF0F2), Back = new[] { C(b0), C(b1), C(b2) }, Round = round, Shell = C(shell), Print = C(print), Far = far, Near = near, Badge = badge, Font = font };
        }

        // The save data screen: the grey mist of the PlayStation 2's browser.
        public static readonly Look Browser = Dark("Browser", 0xC4D2EC, 0x3A435A, 0x1A2031, 0x98A3BA, 0x4E5970, 0x141926, .3, 0x2A3144, 0x141926,
            p => { p.Fog(960, 420, 900, C(0xD8E2F4, 70)); p.Fog(250, 900, 620, C(0xAFC0DE, 60)); p.Fog(1700, 860, 560, C(0x93A6CC, 60)); p.Fog(1560, 120, 420, C(0xE6EDFA, 50)); },
            p => { p.Fog(420, 300, 300, C(0xF2F6FF, 34)); p.Fog(1180, 780, 360, C(0xE6EEFF, 30)); p.Fog(1640, 420, 240, C(0xFFFFFF, 28)); p.Fog(700, 960, 260, C(0xDDE8FF, 30)); },
            p => { p.Plate(104, 132, 10, C(0x232A3A)); p.Plate(80, 62, 5, C(0x9FB2D8), 0, -22); for (int i = 0; i < 4; i++) p.Plate(62, 4, 1, C(0x0C101A), 0, 28 + i * 9); }, "Segoe UI Variable Display, Segoe UI Light, Segoe UI");

        static Dictionary<string, Look> all;
        public static Look For(string platform)
        {
            if (all == null)
            {
                const string Thin = "Segoe UI Variable Display, Segoe UI Light, Segoe UI", Heavy = "Arial Black, Segoe UI Black", Tall = "Impact, Arial Black", Plain = "Franklin Gothic Medium, Arial"; const int Red = 0xE23A2E, Blue = 0x2F6BE0, Green = 0x2FA84C, Gold = 0xF2C230;
                var l = new List<Look> {
                    Dark("NES", 0xE0301E, 0x2C2C2E, 0x141416, 0x55555A, 0x303034, 0x121214, .12, 0x1A1A1C, 0x101012, p => { p.Ribs(0, 0, 1920, 190, 15, 26); p.Ribs(0, 1004, 1920, 76, 15, 26); p.Bar(0, 192, 1920, 5, C(0xD02818)); p.Bar(0, 1000, 1920, 5, C(0xD02818)); }, p => p.Pixels(150, 9, C(0xFFFFFF, 60), C(0xE0301E, 110)), p => { p.Plate(118, 58, 10, C(0xC9C7C0)); p.Plate(108, 40, 4, C(0x1B1B1D)); p.Cross(-32, 0, 13, C(0x3A3A3E)); p.Jewel(18, 2, 9, C(0xC81E14)); p.Jewel(40, 2, 9, C(0xC81E14)); }),
                    Dark("Super Nintendo", 0xA79BE8, 0x322B58, 0x17132E, 0x6D63A8, 0x37305F, 0x130F26, .55, 0x3A3560, 0x1D1838, p => { p.Floor(700, 60, C(0xB9AEF4, 90), 170); p.Sky(700, C(0x8F84D6, 90)); }, p => { p.Disc(1560, 150, 74, C(0x3C6BD8, 150)); p.Disc(1700, 250, 74, C(0xD8342E, 150)); p.Disc(1420, 250, 74, C(0x2E9E52, 150)); p.Disc(1560, 350, 74, C(0xE9BE2C, 150)); }, p => { p.Round(0, 0, 58, C(0xD4D0DE)); p.Round(0, 0, 50, C(0x8E88A6)); p.Jewel(0, -28, 15, C(0x3C6BD8)); p.Jewel(28, 0, 15, C(0xD8342E)); p.Jewel(-28, 0, 15, C(0x2E9E52)); p.Jewel(0, 28, 15, C(0xE9BE2C)); }, Heavy),
                    Dark("Nintendo 64", Gold, 0x1C2146, 0x0B0D22, 0x3B3F78, 0x1A1D44, 0x070816, .3, 0x2A2C34, 0x14162C, p => { p.Fog(1500, 200, 700, C(0x4A66D8, 90)); p.Fog(300, 980, 700, C(0xC63A34, 70)); p.Cubes(9, new[] { C(Red, 120), C(Blue, 120), C(Green, 120), C(Gold, 120) }, 42, 90, 64); }, p => p.Cubes(6, new[] { C(Red, 215), C(Blue, 215), C(Green, 215), C(Gold, 215) }, 70, 150, 7), p => { p.Cube(0, 0, 47, .62, .5, C(Red), C(Blue), C(Gold), C(Green)); }, Heavy),
                    Dark("GameCube", 0x9A8CF0, 0x2A2260, 0x110C2E, 0x5A4CB4, 0x2C2470, 0x0E0A28, .7, 0x1A1A20, 0x15112E, p => { p.Fog(480, 300, 900, C(0x8A7CF0, 100)); p.Tiles(150, C(0xB8AEFF, 26)); }, p => p.Cubes(7, new[] { C(0x7A6CE0, 90), C(0x9A8CF0, 90) }, 60, 170, 21, true), p => { p.Cube(0, 2, 50, .78, .5, C(0x6A5CD8), C(0x4C3EB0), C(0x8F82F0), C(0x3E3298)); p.Jewel(0, -31, 9, C(0xC9C2FF)); }, Thin),
                    Pale("Wii", 0x34BEED, 0xFFFFFF, 0xF1F4F6, 0xD3DADF, 1, 0xF2F4F5, 0xE9EDEF, p => { p.Wave(990, 40, 1.1, 0, 200, C(0xC9D1D6, 200), C(0xE4E9EC, 255)); p.Tiles(120, C(0x9FB0BA, 22)); }, p => p.Ribbon(990, 40, 1.1, 0, C(0x34BEED, 220), 5), p => { p.Plate(46, 118, 14, C(0xFDFDFD)); p.Ring(0, -34, 10, 4, C(0x34BEED)); p.Round(0, -34, 7, C(0xDDE5E9)); p.Cross(0, -4, 9, C(0xB9C4CB)); p.Ring(0, 32, 8, 2, C(0xB9C4CB)); }, Thin),
                    Pale("Wii U", 0x0FA3D8, 0xFFFFFF, 0xEEF5F8, 0xC8DAE2, 1, 0x1E9ACB, 0x0E7FAE, p => { p.Wave(980, 50, .8, 1, 220, C(0x9FD8EE, 170), C(0xD8EEF6, 255)); p.Tiles(120, C(0x5FB6D6, 22)); }, p => p.Ribbon(980, 50, .8, 1, C(0x0FA3D8, 200), 5), p => { p.Plate(124, 72, 14, C(0xFDFDFD)); p.Plate(64, 44, 3, C(0x25485A)); p.Round(-47, -14, 8, C(0xC2CDD3)); p.Round(47, -14, 8, C(0xC2CDD3)); p.Cross(-47, 12, 7, C(0xB0BDC4)); p.Jewel(47, 12, 5, C(0x0FA3D8)); }, Thin),
                    Dark("Switch", 0xFF4B3E, 0x2A2A2D, 0x18181A, 0x3E3E42, 0x2B2B2E, 0x1B1B1D, .16, 0xC8CED2, 0xD8262A, p => { p.Bar(0, 0, 46, 1080, C(0x00B8D8)); p.Bar(1874, 0, 46, 1080, C(0xFF4B3E)); p.Tiles(180, C(0xFFFFFF, 9)); }, p => { p.Round(23, 200, 15, C(0x18181A, 160)); p.Cross(23, 300, 11, C(0x18181A, 160)); p.Round(1897, 330, 15, C(0x18181A, 160)); foreach (var o in new[] { new Point(0, -15), new Point(15, 0), new Point(0, 15), new Point(-15, 0) }) p.Round(1897 + o.X, 215 + o.Y, 6, C(0x18181A, 160)); }, p => { p.Plate(124, 74, 14, C(0x121214)); p.Half(-62, -37, 30, 74, C(0x00B8D8), true); p.Half(32, -37, 30, 74, C(0xFF4B3E), false); p.Round(-47, -14, 7, C(0x222226)); p.Round(47, 14, 7, C(0x222226)); foreach (var o in new[] { new Point(0, -7), new Point(7, 0), new Point(0, 7), new Point(-7, 0) }) { p.Round(-47 + o.X, 13 + o.Y, 3, C(0x222226)); p.Round(47 + o.X, -14 + o.Y, 3, C(0x222226)); } }, Thin),
                    Dark("Game Boy", 0x9BBC0F, 0x1F4A1F, 0x0F380F, 0x306230, 0x1F4A1F, 0x0C2C0C, 0, 0x8C8C84, 0x24382A, p => p.Dots(10, C(0x9BBC0F, 26)), p => p.Pixels(120, 12, C(0x9BBC0F, 70), C(0x8BAC0F, 70)), p => { p.Plate(78, 120, 9, C(0xC4C2B8)); p.Plate(62, 50, 4, C(0x5C5F6E), 0, -26); p.Plate(40, 34, 1, C(0x8BAC0F), 0, -26); p.Cross(-20, 22, 9, C(0x26262A)); p.Jewel(14, 26, 7, C(0x9A2257)); p.Jewel(29, 18, 7, C(0x9A2257)); }),
                    Dark("Game Boy Color", 0x2FD0C0, 0x3B1D66, 0x1C0B38, 0x6A3AAE, 0x3A1C6C, 0x160830, .2, 0x5A2E9C, 0x2A1250, p => p.Dots(12, C(0xB890FF, 24)), p => { p.Pixels(60, 14, C(0xE0405E, 130), C(0xF2C230, 130)); p.Pixels(60, 14, C(0x2FD0C0, 130), C(0x5AA0F0, 130), 5); }, p => { p.Plate(76, 120, 12, C(0x7A46C8)); p.Plate(62, 52, 6, C(0x1A1A22), 0, -26); p.Plate(42, 36, 1, C(0x7FD8CC), 0, -26); p.Cross(-20, 24, 9, C(0x26262A)); p.Jewel(14, 28, 7, C(0x3A3A40)); p.Jewel(29, 20, 7, C(0x3A3A40)); }),
                    Dark("Game Boy Advance", 0x8E9CFF, 0x252A6A, 0x0F1236, 0x4A52B0, 0x262B70, 0x0B0E2C, .8, 0x3A3F8C, 0x1A1E50, p => { p.Fog(1400, 200, 800, C(0x8E9CFF, 90)); p.Dots(14, C(0xFFFFFF, 12)); }, p => { p.Arc(960, 1650, 900, 34, C(0xB7A6FF, 60)); p.Arc(960, 1650, 800, 20, C(0x7FE0FF, 60)); }, p => { p.Plate(130, 72, 26, C(0x5A5FC0)); p.Plate(68, 50, 5, C(0x15172A)); p.Plate(56, 38, 1, C(0x9FC8E8)); p.Cross(-49, 0, 8, C(0xD8DAE6)); p.Jewel(43, 5, 6, C(0xD8DAE6)); p.Jewel(55, -5, 6, C(0xD8DAE6)); }, Heavy),
                    Pale("Nintendo DS", 0x3E7FC4, 0xFBFCFD, 0xE3E8EC, 0xB5BFC7, .3, 0xB9C0C6, 0x8C969E, p => { p.Tiles(60, C(0x6A7F90, 34)); p.Bar(0, 534, 1920, 12, C(0x9AA7B1, 120)); }, p => p.Bar(0, 538, 1920, 4, C(0xFFFFFF, 160)), p => { p.Plate(104, 60, 8, C(0xC9D0D6), 0, -32); p.Plate(104, 60, 8, C(0xDDE2E6), 0, 32); p.Plate(58, 42, 2, C(0x2F3E4C), 0, -32); p.Plate(58, 42, 2, C(0x5FA0DC), 0, 32); p.Cross(-41, 30, 6, C(0x6A747C)); p.Jewel(41, 30, 5, C(0x6A747C)); }, Plain),
                    Pale("Nintendo 3DS", 0xD8262E, 0xFDFDFD, 0xEDEFF1, 0xC6CCD1, .5, 0xF0F1F2, 0xD8262E, p => { p.Tiles(90, C(0xD8262E, 18)); p.Wave(1000, 30, 1.3, .6, 200, C(0xD8262E, 60), C(0xD8262E, 20)); }, p => p.Cubes(5, new[] { C(0xD8262E, 50), C(0x5C6670, 50) }, 60, 120, 12, true), p => { p.Plate(112, 56, 8, C(0xC81E28), 0, -30); p.Plate(104, 60, 8, C(0xD8262E), 0, 30); p.Plate(76, 44, 2, C(0x20262C), 0, -30); p.Plate(56, 42, 2, C(0x20262C), 0, 30); p.Round(-40, 22, 8, C(0xF0F0F0)); p.Jewel(40, 30, 5, C(0xF0F0F0)); }, Plain),
                    Dark("Sega Genesis", 0x3FA0FF, 0x10141E, 0x05070C, 0x101E3A, 0x0A101E, 0x020306, .08, 0x141416, 0x0A0A0C, p => { p.Floor(640, 90, C(0x2F7CF0, 150), 120); p.Glow(640, C(0x4FA8FF, 170)); }, p => { p.Bar(0, 191, 1920, 3, C(0xD8242E)); p.Bar(0, 197, 1920, 3, C(0xC9A63A)); }, p => { p.Round(0, 0, 58, C(0x17171A)); p.Ring(0, 0, 54, 2, C(0xD8242E)); p.Round(0, 0, 45, C(0x222226)); p.Jewel(-26, 9, 12, C(0x3A3A42)); p.Jewel(0, 0, 12, C(0x3A3A42)); p.Jewel(26, -9, 12, C(0x3A3A42)); p.Ring(-26, 9, 13, 2, C(0xD8242E)); p.Ring(0, 0, 13, 2, C(0xD8242E)); p.Ring(26, -9, 13, 2, C(0xD8242E)); }, Tall),
                    Dark("Sega CD", 0xF0A030, 0x14182A, 0x070910, 0x1C2C5C, 0x0E152C, 0x030408, .08, 0x141416, 0x10162C, p => { p.Floor(640, 90, C(0xF0A030, 110), 120); p.Rings(1500, 260, new[] { 90.0, 180, 210, 300 }, C(0xBFD0FF, 60)); }, p => p.Glow(640, C(0xF0A030, 130)), p => p.Cd(C(0xF0A030)), Tall),
                    Dark("Master System", 0xF03A3A, 0x1C1C22, 0x0C0C10, 0x3A1418, 0x1C0C10, 0x080406, .06, 0x1A1A1C, 0xB8161C, p => p.Tiles(64, C(0xF03A3A, 70)), p => { p.Bar(0, 192, 1920, 4, C(0xF03A3A)); p.Bar(0, 1002, 1920, 4, C(0xF03A3A)); }, p => { p.Plate(122, 60, 6, C(0x17171A)); p.Plate(24, 24, 3, C(0x34343A), -36, 0); p.Round(-36, 0, 6, C(0x555560)); p.Jewel(14, 6, 11, C(0x3A3A42)); p.Jewel(42, 6, 11, C(0x3A3A42)); p.Bar(-60, -24, 120, 4, C(0xF03A3A)); }, Heavy),
                    Dark("Game Gear", 0x40B8E8, 0x20242C, 0x0C0E12, 0x34404E, 0x1C232C, 0x080A0D, .4, 0x1A1C20, 0x14181E, p => { p.Dots(12, C(0xFFFFFF, 14)); p.Fog(1500, 240, 700, C(0x40B8E8, 80)); }, p => { p.Arc(960, 1500, 760, 16, C(Red, 130)); p.Arc(960, 1500, 738, 16, C(Green, 130)); p.Arc(960, 1500, 716, 16, C(Blue, 130)); }, p => { p.Plate(130, 76, 26, C(0x26282E)); p.Plate(62, 50, 5, C(0x0E0F12)); p.Plate(50, 38, 1, C(0x58C0E8)); p.Round(-48, 2, 11, C(0x4A4E58)); p.Jewel(42, 8, 6, C(0x6A6E78)); p.Jewel(54, -4, 6, C(0x6A6E78)); }, Heavy),
                    Dark("Saturn", 0x7FA8F0, 0x1A2036, 0x090B16, 0x26325E, 0x10162E, 0x03040A, .3, 0x16181E, 0x101526, p => { p.Stars(260, 3); p.Planet(1530, 260, 150); }, p => p.Stars(50, 5, 9), p => { p.Round(0, 0, 58, C(0x14182A)); p.Planet(0, 0, 27); }, Thin),
                    Pale("Dreamcast", 0xF07818, 0xFFFFFF, 0xF2F1EE, 0xD5D3CE, .6, 0xF2F2F0, 0xF07818, p => p.Swirl(1560, 260, 420, C(0xF07818, 60), 26), p => p.Fog(300, 1000, 600, C(0xF0A860, 70)), p => { p.Round(0, 0, 58, C(0xFFFFFF)); p.Swirl(0, 0, 42, C(0xF07818), 9); }, Thin),
                    Dark("PlayStation", 0xC9CCD6, 0x3A3C46, 0x1C1D24, 0x7B7E8A, 0x44464F, 0x17181D, .2, 0x1A1B1F, 0x101114, p => { p.Fog(480, 200, 900, C(0xD8DAE4, 60)); p.Sides(26, 26, C(0xFFFFFF, 20), true); }, p => p.Sides(8, 120, C(0xFFFFFF, 130), false), p => { p.Round(0, 0, 60, C(0xB9BBC4)); p.Four(C(0x2EB89A), C(0xE0564A), C(0x6F8FE0), C(0xE08ABC), C(0x2A2B31)); }, Plain),
                    Dark("PlayStation 2", 0x4C8CFF, 0x0A1440, 0x03061A, 0x122A7A, 0x081238, 0x010208, .1, 0x1B1C20, 0x08090B, p => { p.Fog(1350, 380, 800, C(0x2F62F0, 110)); p.Towers(74, C(0x5FA0FF, 130)); }, p => { p.Fog(1450, 160, 130, C(0x9FD0FF, 210)); p.Fog(1640, 300, 90, C(0x8FE0FF, 200)); p.Fog(330, 1010, 100, C(0x7FB0FF, 200)); p.Cubes(5, new[] { C(0x9CC4FF, 60) }, 40, 80, 31, true); }, p => { p.Round(0, 0, 60, C(0x060A20)); p.Ring(0, 0, 57, 3, C(0x3A6CF0)); p.Four(C(0x3FB8A0), C(0xE0605A), C(0x7F9CF0), C(0xD88AC0), C(0x101A48)); }, Thin),
                    Dark("PlayStation 3", 0xC8D4E8, 0x20283A, 0x0B0E16, 0x4A5874, 0x1E2638, 0x06080E, .3, 0x8C949E, 0x15181F, p => { p.Wave(600, 130, .9, .4, 300, C(0xBFD0F0, 46), C(0xBFD0F0, 0)); p.Wave(660, 100, 1.3, 1.5, 260, C(0xFFFFFF, 34), C(0xFFFFFF, 0)); }, p => { p.Ribbon(600, 130, .9, .4, C(0xFFFFFF, 130), 2.5); p.Ribbon(660, 100, 1.3, 1.5, C(0xFFFFFF, 80), 1.5); p.Stars(60, 3, 4); }, p => { p.Round(0, 0, 60, C(0x14181F)); p.Ring(0, 0, 57, 2, C(0xC8D4E8)); p.Four(C(0x4FC8AC), C(0xE8706A), C(0x8FA8F0), C(0xE09CCB), C(0x262C38)); }, Thin),
                    Dark("PSP", 0x7FD8E8, 0x123848, 0x06161E, 0x2F8CA4, 0x124A5E, 0x04141C, .8, 0xDDE2E6, 0x0E1A20, p => { p.Wave(620, 150, .7, 2.2, 420, C(0xCFF6FF, 60), C(0xCFF6FF, 0)); p.Wave(720, 110, 1.1, .2, 320, C(0xFFFFFF, 44), C(0xFFFFFF, 0)); }, p => { p.Ribbon(620, 150, .7, 2.2, C(0xFFFFFF, 150), 3); p.Ribbon(720, 110, 1.1, .2, C(0xFFFFFF, 90), 2); }, p => { p.Plate(134, 60, 30, C(0x1A1C20)); p.Plate(74, 44, 2, C(0x6FD0E4)); p.Cross(-51, -4, 8, C(0x3E424A)); foreach (var o in new[] { new Point(0, -8), new Point(8, 0), new Point(0, 8), new Point(-8, 0) }) p.Round(51 + o.X, -4 + o.Y, 3.6, C(0x5A606A)); }, Thin),
                    Dark("PS Vita", 0x5AB0FF, 0x142446, 0x070C1A, 0x2E5AA8, 0x14284E, 0x050912, .9, 0x2E6AD0, 0x122448, p => { p.Rings(1500, 250, new[] { 120.0, 230, 360, 500 }, C(0x9FCBFF, 60)); p.Fog(400, 900, 700, C(0x5AB0FF, 70)); }, p => { p.Disc(1300, 160, 60, C(0x5AB0FF, 90)); p.Disc(1690, 300, 84, C(0xF0A0D0, 80)); p.Disc(320, 1000, 70, C(0x7FE0C0, 80)); }, p => { p.Plate(136, 62, 28, C(0x121418)); p.Plate(78, 46, 2, C(0x4A9CF0)); p.Cross(-51, -8, 7, C(0x4A4E58)); p.Round(-51, 13, 6, C(0x4A4E58)); p.Round(51, 13, 6, C(0x4A4E58)); p.Round(51, -8, 7, C(0x4A4E58)); }, Thin),
                    Pale("Xbox 360", 0x7CBB22, 0xFFFFFF, 0xE9ECEA, 0xBBC3BD, .5, 0x86C232, 0xE4E8E2, p => p.Rings(1500, 260, new[] { 130.0, 250, 380, 530, 700 }, C(0x7F8C82, 60)), p => p.Arc(1500, 260, 250, 12, C(0x7CBB22, 170), 180, 90), p => { p.Round(0, 0, 58, C(0xF7F8F7)); p.Ring(0, 0, 36, 5, C(0xC4CCC5)); p.Arc(0, 0, 47, 8, C(0x7CBB22), 180, 90); p.Round(0, 0, 25, C(0xCDD4CE)); }, Plain),
                    Dark("Arcade", 0xFF3FC0, 0x260A40, 0x0E0220, 0x5A1470, 0x2A0A48, 0x06010E, .1, 0x141018, 0x26083C, p => { p.Sun(1500, 620, 260, C(0xFFB030), C(0xFF3FA0)); p.Floor(640, 80, C(0x30E0FF, 160), 120); p.Glow(640, C(0xFF3FC0, 190)); }, p => p.Stars(70, 4, 2), p => { p.Plate(116, 56, 8, C(0x2A2A34), 0, 28); p.Bar(-34, -24, 8, 40, C(0xB8BCC8)); p.Jewel(-30, -34, 19, C(0xE8283C)); p.Jewel(16, 24, 11, C(0x30C8F0)); p.Jewel(42, 24, 11, C(0xFFC030)); }),
                    Dark("Neo Geo", 0xE8C040, 0x22201C, 0x0C0B09, 0x5C1A1A, 0x2A0E0E, 0x080303, .1, 0x1A1A1A, 0x101010, p => { p.Fog(1500, 200, 700, C(0xE8C040, 60)); p.Ribs(0, 0, 1920, 180, 9, 14); }, p => p.Bar(0, 192, 1920, 4, C(0xE8C040)), p => { p.Plate(126, 72, 10, C(0x1A1A1C)); p.Jewel(-34, 0, 18, C(0x2E2E32)); p.Jewel(4, 12, 8, C(0xD8282E)); p.Jewel(20, 0, 8, C(0xE8C040)); p.Jewel(36, -8, 8, C(0x2FA84C)); p.Jewel(53, -10, 8, C(0x2F6BE0)); }, Heavy),
                    Dark("Atari 2600", 0xF08A2E, 0x3A2212, 0x1A0E06, 0x6E431F, 0x3E2410, 0x140A04, .1, 0x3A2212, 0x2A180C, p => p.Wood(), p => { p.Bar(0, 192, 1920, 4, C(0xF08A2E)); p.Ribs(0, 1004, 1920, 76, 12, 60); }, p => { p.Plate(92, 92, 12, C(0x17171A)); p.Plate(76, 76, 38, C(0x26262A)); p.Bar(-7, -46, 14, 60, C(0x0E0E10)); p.Jewel(-33, -33, 9, C(0xE8482E)); }, Heavy),
                    Dark("Steam", 0x66C0F4, 0x1B2838, 0x0E1620, 0x2A475E, 0x1B2838, 0x0B1118, .12, 0x1A2430, 0x1B2838, p => { p.Fog(1500, 200, 900, C(0x66C0F4, 70)); p.Wave(760, 90, .8, .9, 400, C(0x66C0F4, 26), C(0x66C0F4, 0)); }, p => { p.Disc(1380, 170, 120, C(0xFFFFFF, 14)); p.Disc(1560, 120, 170, C(0xFFFFFF, 12)); p.Disc(1740, 190, 110, C(0xFFFFFF, 14)); }, Keys(0x66C0F4)),
                    Dark("GOG", 0xC07CF0, 0x2E1A44, 0x140A20, 0x5A2E86, 0x2C1646, 0x0B0514, .5, 0x2A1A3A, 0x331152, p => { p.Fog(1500, 200, 800, C(0xC07CF0, 80)); p.Stars(220, 3); }, p => p.Stars(40, 5, 3), Keys(0xC07CF0), Thin),
                    Dark("Epic", 0xE8E8EA, 0x2A2A2D, 0x121214, 0x3A3A3E, 0x202023, 0x0C0C0D, .14, 0x26282C, 0x121214, p => p.Stripes(C(0xFFFFFF, 9), 150), p => p.Fog(1500, 200, 700, C(0xFFFFFF, 26)), Keys(0xE8E8EA), Tall),
                    Dark("EA", 0xFF5A50, 0x1C2036, 0x0B0D18, 0x3A3F78, 0x1A1E3C, 0x07080F, .4, 0x18203E, 0x15215A, p => { p.Fog(300, 200, 800, C(0xFF5A50, 60)); p.Stripes(C(0xFFFFFF, 8), 220); }, p => p.Rings(1500, 250, new[] { 150.0, 260 }, C(0xFF5A50, 60)), Keys(0xFF5A50)),
                    Dark("Ubisoft", 0x5AA0FF, 0x141E3C, 0x080C1C, 0x2A4CA0, 0x142450, 0x050816, .8, 0x18203E, 0x15215A, p => p.Swirl(1520, 260, 460, C(0x7FB4FF, 40), 24), p => p.Fog(300, 1000, 600, C(0x9A5AFF, 80)), Keys(0x5AA0FF), Thin),
                    Dark("Xbox app", 0x54C24A, 0x16281A, 0x08100A, 0x1E5A26, 0x122E16, 0x040A05, .16, 0x6CB414, 0x16380A, p => { p.Fog(1500, 250, 800, C(0x54C24A, 80)); p.Tiles(210, C(0xFFFFFF, 10)); }, p => p.Rings(1500, 250, new[] { 160.0, 300 }, C(0x9FF08A, 40)), Keys(0x54C24A), Thin),
                    Dark("PC", 0xF0A83C, 0x1C2836, 0x0B1118, 0x35506E, 0x1B2A3C, 0x080D13, .14, 0x26282C, 0x2B3440, p => { p.Tiles(40, C(0x8FB8E0, 16)); p.Tiles(200, C(0x8FB8E0, 34)); }, p => { p.Rings(1500, 260, new[] { 120.0, 240 }, C(0x9FC8F0, 60)); p.Bar(1200, 259, 600, 2, C(0x9FC8F0, 60)); p.Bar(1499, 0, 2, 540, C(0x9FC8F0, 60)); }, Keys(0xF0A83C)),
                };
                foreach (var x in l) if (new[] { "NES", "Game Boy", "Game Boy Color", "Arcade", "Atari 2600" }.Contains(x.Name)) x.Pixel = x.Chip = true;
                foreach (var x in l) { if (new[] { "Sega Genesis", "Sega CD", "Neo Geo", "EA" }.Contains(x.Name)) x.Slant = true; if (new[] { "Sega Genesis", "Master System", "Game Gear" }.Contains(x.Name)) x.Chip = true; }
                all = l.ToDictionary(x => x.Name); all["Xbox"] = Xbox;
            }
            Look hit; return platform != null && all.TryGetValue(platform, out hit) ? hit : Xbox;
        }
        // PC shops share a badge: the four keys every PC player's left hand rests on.
        static Action<Brushwork> Keys(int accent) { return p => { foreach (var k in new[] { new Point(0, -24), new Point(-37, 14), new Point(0, 14), new Point(37, 14) }) { p.Plate(33, 33, 6, C(0x0E1116), k.X, k.Y + 3); p.Plate(33, 33, 6, k.Y < 0 ? C(accent) : C(0x3A414B), k.X, k.Y); p.Plate(23, 21, 4, Mix(k.Y < 0 ? C(accent) : C(0x3A414B), Colors.White, .2), k.X, k.Y - 2); } }; }

        // ---- applying: the shared brushes change colour, and everything drawn with them follows
        public static Look Now = Xbox; public static event Action<Look> Changed;
        public static void Wear(Look l)
        {
            if (l == Now) return; Now = l; Ui.Lime = l.Glow; Sound.Chip = l.Chip;
            Paint(Ui.Bright, l.Bright); Paint(Ui.Body, l.Body); Paint(Ui.Dim, l.Dim); Paint(Ui.Ink, l.Ink); Paint(Ui.Glow, Mix(l.Glow, l.Glow, 0, 150)); Paint(Ui.Hair, l.Hair); Paint(Ui.Rim, l.Rim); Paint(Ui.Cap, l.Cap); Paint(Ui.Shade, l.Shade);
            Paint(Ui.Glass, l.Glass1, l.Glass2); Paint(Ui.Lit, l.Lit1, l.Lit2); Paint(Ui.Edge, l.Edge1, l.Edge2); Paint(Ui.Sheet, l.Sheet1, l.Sheet2); if (Changed != null) Changed(l);
        }
        static void Paint(Brush b, params Color[] to)
        {
            var s = b as SolidColorBrush; if (s != null) { Turn(s, SolidColorBrush.ColorProperty, to[0]); return; } var g = ((LinearGradientBrush)b).GradientStops; for (int i = 0; i < 2; i++) Turn(g[i], GradientStop.ColorProperty, to[i]);
        }
        static void Turn(Animatable o, DependencyProperty p, Color c) { if (Ui.NoAnim) { o.BeginAnimation(p, null); o.SetValue(p, c); } else o.BeginAnimation(p, new ColorAnimation(c, TimeSpan.FromMilliseconds(260))); }

        // ---- pictures of it
        static readonly Dictionary<string, BitmapSource> small = new Dictionary<string, BitmapSource>(), faces = new Dictionary<string, BitmapSource>(); static readonly LinkedList<KeyValuePair<string, BitmapSource[]>> big = new LinkedList<KeyValuePair<string, BitmapSource[]>>();
        void Base(DrawingContext d) { var g = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, Center = new Point(480, 420), GradientOrigin = new Point(480, 420), RadiusX = 1600, RadiusY = 1150 }; for (int i = 0; i < 3; i++) g.GradientStops.Add(new GradientStop(Back[i], new[] { 0, .45, 1 }[i])); d.DrawRectangle(g, null, new Rect(0, 0, 1920, 1080)); }
        static BitmapSource Render(int w, int h, Action<DrawingContext> draw) { var v = new DrawingVisual(); using (var d = v.RenderOpen()) draw(d); var b = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); b.Render(v); b.Freeze(); return b; }
        // The backdrop, and a second layer that drifts in front of it.
        public BitmapSource[] Layers()
        {
            lock (big) { var hit = big.FirstOrDefault(x => x.Key == Name); if (hit.Value != null) { big.Remove(hit); big.AddFirst(hit); return hit.Value; } } const double k = 1600 / 1920.0;
            var two = new[] { Render(1600, 900, d => { d.PushTransform(new ScaleTransform(k, k)); Base(d); if (Far != null) Far(new Brushwork(d)); }), Near == null ? null : Render(1600, 900, d => { d.PushTransform(new ScaleTransform(k, k)); Near(new Brushwork(d)); }) };
            lock (big) { big.AddFirst(new KeyValuePair<string, BitmapSource[]>(Name, two)); if (big.Count > 4) big.RemoveLast(); } return two;
        }
        // While a game runs, only what is worn is kept.
        public static void Trim() { lock (big) while (big.Count > 1) big.RemoveLast(); }
        public BitmapSource Tile()
        {
            BitmapSource b; lock (small) if (small.TryGetValue(Name, out b)) return b;          // the right-hand part, where most of the drawing is
            b = Render(560, 316, d => { d.PushTransform(new ScaleTransform(.4, .4)); d.PushTransform(new TranslateTransform(-520, 0)); Base(d); if (this == Xbox) d.DrawImage(Backdrop.Cells, new Rect(0, 0, 1920, 1080)); else { Far(new Brushwork(d)); Near(new Brushwork(d)); } }); lock (small) return small[Name] = b;
        }
        public BitmapSource Face()
        {
            BitmapSource b; lock (faces) if (faces.TryGetValue(Name, out b)) return b;
            b = Render(420, 420, d => { d.PushTransform(new TranslateTransform(210, 210)); d.PushTransform(new ScaleTransform(2.9, 2.9)); var p = new Brushwork(d); if (Badge != null) Badge(p); else { p.Round(0, 0, 56, C(0x123A08)); p.Ring(0, 0, 54, 3, C(0xA0E220)); foreach (var a in new[] { 40, 140, 220, 320 }) p.Blade(a, 46, C(0xC8F060)); p.Jewel(0, 0, 13, C(0xD8F078)); } }); lock (faces) return faces[Name] = b;
        }
    }

    // Shapes the looks are drawn with.
    class Brushwork
    {
        readonly DrawingContext d; public Brushwork(DrawingContext d) { this.d = d; }
        static Brush S(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        static Color Fade(Color c, double a) { return Color.FromArgb((byte)(c.A * a), c.R, c.G, c.B); }
        static Pen P(Color c, double w) { var p = new Pen(S(c), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }; p.Freeze(); return p; }
        public void Bar(double x, double y, double w, double h, Color c) { d.DrawRectangle(S(c), null, new Rect(x, y, w, h)); }
        public void Round(double x, double y, double r, Color c) { d.DrawEllipse(S(c), null, new Point(x, y), r, r); }
        public void Ring(double x, double y, double r, double w, Color c) { d.DrawEllipse(null, P(c, w), new Point(x, y), r, r); }
        public void Rings(double x, double y, double[] r, Color c) { foreach (var q in r) Ring(x, y, q, 2 + q / 90, c); }
        public void Arc(double x, double y, double r, double w, Color c, double from = 200, double sweep = 140)
        {
            Func<double, Point> at = a => new Point(x + r * Math.Cos(a * Math.PI / 180), y + r * Math.Sin(a * Math.PI / 180)); var g = new StreamGeometry(); using (var s = g.Open()) { s.BeginFigure(at(from), false, false); s.ArcTo(at(from + sweep), new Size(r, r), 0, sweep > 180, SweepDirection.Clockwise, true, false); } d.DrawGeometry(null, P(c, w), g);
        }
        public void Fog(double x, double y, double r, Color c) { var g = new RadialGradientBrush(c, Fade(c, 0)); g.GradientStops.Insert(1, new GradientStop(Fade(c, .38), .45)); g.Freeze(); d.DrawEllipse(g, null, new Point(x, y), r, r); }
        // A glossy button
        public void Jewel(double x, double y, double r, Color c)
        {
            Round(x, y + r * .14, r * 1.08, Color.FromArgb(120, 0, 0, 0)); var g = new RadialGradientBrush { GradientOrigin = new Point(.36, .26) }; g.GradientStops.Add(new GradientStop(Look.Mix(c, Colors.White, .55), 0)); g.GradientStops.Add(new GradientStop(c, .5)); g.GradientStops.Add(new GradientStop(Look.Mix(c, Colors.Black, .42), 1)); g.Freeze(); d.DrawEllipse(g, null, new Point(x, y), r, r);
        }
        public void Disc(double x, double y, double r, Color c) { Round(x, y, r, Fade(c, .5)); Ring(x, y, r, 5, c); d.DrawEllipse(S(Color.FromArgb(34, 255, 255, 255)), null, new Point(x - r * .2, y - r * .36), r * .56, r * .34); }
        public void Plate(double w, double h, double round, Color c, double x = 0, double y = 0) { var g = new LinearGradientBrush(Look.Mix(c, Colors.White, .16), Look.Mix(c, Colors.Black, .16), 90); g.Freeze(); d.DrawRoundedRectangle(g, null, new Rect(x - w / 2, y - h / 2, w, h), round, round); }
        // One end of a rounded body
        public void Half(double x, double y, double w, double h, Color c, bool left) { d.PushClip(new RectangleGeometry(new Rect(x, y, w, h))); d.DrawRoundedRectangle(S(c), null, new Rect(left ? x : x - 20, y, w + 20, h), 14, 14); d.Pop(); }
        public void Cross(double x, double y, double r, Color c) { double t = r * .36; d.DrawRoundedRectangle(S(c), null, new Rect(x - r, y - t, 2 * r, 2 * t), 1.5, 1.5); d.DrawRoundedRectangle(S(c), null, new Rect(x - t, y - r, 2 * t, 2 * r), 1.5, 1.5); }
        public void Blade(double angle, double length, Color c) { d.PushTransform(new RotateTransform(angle)); var g = new StreamGeometry(); using (var s = g.Open()) { s.BeginFigure(new Point(6, -7), true, true); s.LineTo(new Point(length, 0), true, false); s.LineTo(new Point(6, 7), true, false); } d.DrawGeometry(S(c), null, g); d.Pop(); }
        public void Shape(int kind, double x, double y, double r, Color c, double w) { Shape(kind, x, y, r, P(c, w)); }
        void Shape(int kind, double x, double y, double r, Pen p)
        {
            if (kind == 1) { d.DrawEllipse(null, p, new Point(x, y), r, r); return; } if (kind == 2) { double q = r * .8; d.DrawLine(p, new Point(x - q, y - q), new Point(x + q, y + q)); d.DrawLine(p, new Point(x + q, y - q), new Point(x - q, y + q)); return; } if (kind == 3) { d.DrawRectangle(null, p, new Rect(x - r * .84, y - r * .84, r * 1.68, r * 1.68)); return; }
            var g = new StreamGeometry(); using (var s = g.Open()) { s.BeginFigure(new Point(x, y - r), false, true); s.LineTo(new Point(x + r * .95, y + r * .68), true, false); s.LineTo(new Point(x - r * .95, y + r * .68), true, false); } d.DrawGeometry(null, p, g);
        }
        // Triangle, circle, cross and square, as on the pad
        public void Four(Color t, Color o, Color x, Color s, Color cap)
        {
            var at = new[] { new Point(0, -30), new Point(30, 0), new Point(0, 30), new Point(-30, 0) }; var c = new[] { t, o, x, s }; for (int i = 0; i < 4; i++) { Jewel(at[i].X, at[i].Y, 16.5, cap); Shape(i, at[i].X, at[i].Y, 8, P(c[i], 2.8)); }
        }
        public void Sides(int n, double r, Color c, bool scatter)
        {
            if (!scatter) { var pads = new[] { new Point(1330, 150), new Point(1500, 60), new Point(1670, 165), new Point(1500, 262) }; var tint = new[] { Color.FromRgb(232, 146, 196), Color.FromRgb(58, 196, 166), Color.FromRgb(232, 98, 86), Color.FromRgb(128, 156, 236) }; var kind = new[] { 3, 0, 1, 2 }; for (int i = 0; i < 4; i++) Shape(kind[i], pads[i].X, pads[i].Y, 44, P(Color.FromArgb(c.A, tint[i].R, tint[i].G, tint[i].B), 8)); return; }
            var rnd = new Random(11); for (int i = 0; i < n * 5; i++) Shape(rnd.Next(4), rnd.Next(1920), rnd.Next(1080), r * (.5 + rnd.NextDouble()), P(c, 3));
        }
        public void Ribs(double x, double y, double w, double h, double pitch, int strength) { for (double i = 0; i < h; i += pitch) { Bar(x, y + i, w, pitch * .45, Color.FromArgb((byte)(strength * 3), 0, 0, 0)); Bar(x, y + i + pitch * .45, w, 1.5, Color.FromArgb((byte)strength, 255, 255, 255)); } }
        public void Pixels(int n, double size, Color a, Color b, int seed = 3) { var r = new Random(seed); for (int i = 0; i < n; i++) { double s = r.Next(3) == 0 ? size : size / 2; Bar(r.Next((int)(1920 / size)) * size, r.Next((int)(1080 / size)) * size, s, s, r.Next(4) == 0 ? b : a); } }
        public void Dots(double pitch, Color c) { var g = new GeometryGroup(); g.Children.Add(new RectangleGeometry(new Rect(0, 0, pitch - 2, pitch - 2))); var b = new DrawingBrush(new GeometryDrawing(S(c), null, g)) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, pitch, pitch), ViewportUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, pitch, pitch), ViewboxUnits = BrushMappingMode.Absolute }; d.DrawRectangle(b, null, new Rect(0, 0, 1920, 1080)); }
        public void Tiles(double pitch, Color c) { for (double x = pitch / 2; x < 1920; x += pitch) Bar(x, 0, 2, 1080, c); for (double y = pitch / 2; y < 1080; y += pitch) Bar(0, y, 1920, 2, c); }
        // A floor running to the horizon
        // Thins the lines out around the button hints, bottom right.
        static ImageBrush quiet;
        static Brush Quiet()
        {
            if (quiet != null) return quiet; const int w = 192, h = 108; var p = new byte[w * h * 4]; Func<double, double> soft = t => { t = Math.Max(0, Math.Min(1, t)); return t * t * (3 - 2 * t); };
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) p[(y * w + x) * 4 + 3] = (byte)(255 * (1 - soft((x * 10 - 640) / 260.0) * soft(1 - (Math.Abs(y * 10 - 960) - 34) / 46.0)));
            quiet = new ImageBrush(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, p, w * 4)) { ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 1920, 1080), Stretch = Stretch.Fill }; quiet.Freeze(); return quiet;
        }
        public void Floor(double horizon, double gap, Color c, double spread)
        {
            d.PushOpacityMask(Quiet());
            for (int i = -26; i <= 26; i++) d.DrawLine(P(Fade(c, .8), 2), new Point(960 + i * spread * .32, horizon), new Point(960 + i * spread * 3.4, 1080)); for (int k = 0; k < 16; k++) { double t = k / 15.0, y = horizon + (1080 - horizon) * t * t; d.DrawLine(P(Fade(c, .35 + .65 * t), 1.5 + 2 * t), new Point(0, y), new Point(1920, y)); } d.Pop();
        }
        public void Glow(double y, Color c) { var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) }; g.GradientStops.Add(new GradientStop(Fade(c, 0), 0)); g.GradientStops.Add(new GradientStop(c, .5)); g.GradientStops.Add(new GradientStop(Fade(c, 0), 1)); g.Freeze(); d.DrawRectangle(g, null, new Rect(0, y - 46, 1920, 92)); }
        public void Sky(double y, Color c) { d.DrawRectangle(new LinearGradientBrush(Fade(c, 0), c, 90), null, new Rect(0, y - 300, 1920, 300)); }
        public void Sun(double x, double y, double r, Color a, Color b) { d.PushClip(new RectangleGeometry(new Rect(x - r, y - r, r * 2, r + 20))); d.DrawEllipse(new LinearGradientBrush(a, b, 90), null, new Point(x, y), r, r); for (int i = 0; i < 7; i++) Bar(x - r, y - r * .62 + i * r * .13, r * 2, 3 + i * 2.4, Color.FromArgb(255, 42, 10, 72)); d.Pop(); }
        static Point At(double y, double high, double waves, double phase, double x) { double u = x / 1920 * Math.PI * 2 * waves + phase; return new Point(x, y + Math.Sin(u) * high * .7 + Math.Sin(u * .47 + 1) * high * .6); }
        public void Wave(double y, double high, double waves, double phase, double deep, Color top, Color bottom)
        {
            var g = new StreamGeometry(); using (var s = g.Open()) { s.BeginFigure(At(y, high, waves, phase, -20), true, true); for (int x = 0; x <= 1940; x += 20) s.LineTo(At(y, high, waves, phase, x), true, true); s.LineTo(new Point(1940, y + deep + high), true, false); s.LineTo(new Point(-20, y + deep + high), true, false); } d.DrawGeometry(new LinearGradientBrush(top, bottom, 90), null, g);
        }
        public void Ribbon(double y, double high, double waves, double phase, Color c, double w) { var g = new StreamGeometry(); using (var s = g.Open()) { s.BeginFigure(At(y, high, waves, phase, -20), false, false); for (int x = 0; x <= 1940; x += 20) s.LineTo(At(y, high, waves, phase, x), true, true); } d.DrawGeometry(null, P(Fade(c, .25), w * 5), g); d.DrawGeometry(null, P(c, w), g); }
        public void Stars(int n, double size, int seed = 1) { var r = new Random(seed); for (int i = 0; i < n; i++) { double q = r.NextDouble(); Round(r.Next(1920), r.Next(1080), size * (.25 + q * q * .6), Color.FromArgb((byte)(60 + 180 * r.NextDouble()), 226, 236, 255)); } }
        public void Stripes(Color c, double pitch) { for (double x = -1100; x < 1920; x += pitch) { var g = new StreamGeometry(); using (var s = g.Open()) { s.BeginFigure(new Point(x, 1080), true, true); s.LineTo(new Point(x + 1080, 0), true, false); s.LineTo(new Point(x + 1080 + pitch / 2, 0), true, false); s.LineTo(new Point(x + pitch / 2, 1080), true, false); } d.DrawGeometry(S(c), null, g); } }
        public void Towers(int n, Color c) { d.PushOpacityMask(Quiet()); var r = new Random(5); for (int i = 0; i < n; i++) { double x = i * 1960.0 / n - 20 + r.Next(12), w = 9 + r.Next(15), h = 120 + r.NextDouble() * r.NextDouble() * 900; d.DrawRectangle(new LinearGradientBrush(c, Fade(c, .05), 90), null, new Rect(x, 1080 - h, w, h)); Bar(x, 1080 - h, w, 2.5, Color.FromArgb(200, 200, 224, 255)); } d.Pop(); }
        public void Wood() { var r = new Random(8); for (int i = 0; i < 150; i++) { double y = r.Next(1080), h = 5 + r.Next(26); var g = new StreamGeometry(); using (var s = g.Open()) { s.BeginFigure(new Point(0, y), false, false); for (int x = 0; x <= 1920; x += 60) s.LineTo(new Point(x, y + Math.Sin(x / 310.0 + y / 90) * h), true, true); } d.DrawGeometry(null, P(Color.FromArgb((byte)(20 + r.Next(46)), 20, 8, 0), 1 + r.Next(5)), g); } }
        public void Swirl(double x, double y, double r, Color c, double w) { var g = new StreamGeometry(); using (var s = g.Open()) { s.BeginFigure(new Point(x, y), false, false); for (double a = 0; a < Math.PI * 5.4; a += .08) { double q = r * a / (Math.PI * 5.4); s.LineTo(new Point(x + q * Math.Cos(a), y + q * Math.Sin(a)), true, true); } } d.DrawGeometry(null, P(c, w), g); }
        public void Planet(double x, double y, double r)
        {
            var body = new RadialGradientBrush { GradientOrigin = new Point(.34, .28) }; body.GradientStops.Add(new GradientStop(Color.FromRgb(214, 226, 255), 0)); body.GradientStops.Add(new GradientStop(Color.FromRgb(86, 116, 200), .55)); body.GradientStops.Add(new GradientStop(Color.FromRgb(18, 26, 62), 1)); d.PushTransform(new RotateTransform(-20, x, y));
            Action<bool> ring = front => { d.PushClip(new RectangleGeometry(new Rect(x - r * 3, front ? y : y - r * 3, r * 6, r * 3))); d.DrawEllipse(null, P(Color.FromArgb(200, 176, 196, 246), r * .2), new Point(x, y), r * 1.86, r * .44); d.DrawEllipse(null, P(Color.FromArgb(130, 230, 214, 170), r * .07), new Point(x, y), r * 1.56, r * .36); d.Pop(); }; ring(false); d.DrawEllipse(body, null, new Point(x, y), r, r); ring(true); d.Pop();
        }
        public void Cd(Color c) { Round(0, 0, 58, Color.FromRgb(196, 204, 220)); foreach (var a in new[] { 20, 200 }) for (int i = 0; i < 24; i++) Blade(a + i, 56, Color.FromArgb(20, (byte)(i * 10), 160, 255)); Ring(0, 0, 40, 5, c); Ring(0, 0, 18, 3, Color.FromRgb(120, 128, 146)); Round(0, 0, 9, Color.FromRgb(16, 18, 26)); }
        public void Cubes(int n, Color[] c, double min, double max, int seed, bool lines = false)
        {
            var r = new Random(seed); for (int i = 0; i < n; i++) { double s = min + r.NextDouble() * (max - min), x = i % 3 == 0 ? r.Next(330, 720) : r.Next(1250, 1880), y = i % 3 == 0 ? r.Next(1000, 1080) : i % 3 == 1 ? r.Next(0, 210) : r.Next(420, 900); Color k = c[i % c.Length]; if (lines) Cube(x, y, s, r.NextDouble() * 1.4, .3 + r.NextDouble() * .5, k, k, k, k, true); else Cube(x, y, s, .2 + r.NextDouble() * 1.1, .3 + r.NextDouble() * .5, k, Look.Mix(k, Colors.Black, .35), Look.Mix(k, Colors.White, .25), k); }
        }
        // A cube turned by a and tipped by b: two sides, the top, and a patch on the front.
        public void Cube(double x, double y, double s, double a, double b, Color left, Color right, Color top, Color patch, bool lines = false)
        {
            Func<double, double, double, Point> at = (u, v, w) => { double X = u * Math.Cos(a) - w * Math.Sin(a), Z = u * Math.Sin(a) + w * Math.Cos(a), Y = v * Math.Cos(b) - Z * Math.Sin(b); return new Point(x + X * s * .72, y + Y * s * .72); };
            Action<Color, Point, Point, Point, Point> face = (c, p, q, r, t) => { var g = new StreamGeometry(); using (var o = g.Open()) { o.BeginFigure(p, true, true); o.LineTo(q, true, true); o.LineTo(r, true, true); o.LineTo(t, true, true); } d.DrawGeometry(S(lines ? Fade(c, .35) : c), P(lines ? c : Fade(Look.Mix(c, Colors.White, .4), .7), lines ? 2.5 : 1.2), g); };
            // screen y grows downwards and the viewer looks along +z from the -z side
            face(top, at(-1, -1, -1), at(1, -1, -1), at(1, -1, 1), at(-1, -1, 1)); face(left, at(-1, -1, -1), at(1, -1, -1), at(1, 1, -1), at(-1, 1, -1)); face(right, at(-1, -1, 1), at(-1, -1, -1), at(-1, 1, -1), at(-1, 1, 1));
            if (patch != left) face(patch, at(-.5, -.5, -1), at(.5, -.5, -1), at(.5, .5, -1), at(-.5, .5, -1));
        }
    }

    // The logos of the consoles and PC shops, as outlines 100 high, for the title over a list. From Wikimedia Commons, where they are in the public domain; the marks are their makers'.
    static class Logos
    {
        static Dictionary<string, string> lines; static readonly Dictionary<string, Geometry> made = new Dictionary<string, Geometry>(); static readonly Dictionary<string, BitmapSource> shades = new Dictionary<string, BitmapSource>();
        public const double Soft = 16;       // room around a logo for its shadow
        public static Geometry Of(string name)
        {
            Geometry g; if (made.TryGetValue(name, out g)) return g;
            try
            {
                if (lines == null) using (var r = new System.IO.StreamReader(System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("logos.txt"))) lines = r.ReadToEnd().Split('\n').Where(l => l.Contains("|")).ToDictionary(l => l.Substring(0, l.IndexOf('|')), l => l.Substring(l.IndexOf('|') + 1).Trim());
                string d; if (lines.TryGetValue(name, out d)) { g = Geometry.Parse(d); g.Freeze(); }
            }
            catch (Exception e) { Store.Log("Logo of " + name + ": " + e.Message); }
            return made[name] = g;
        }
        // A mark in its own colours, to stand before the lettering: "name+|colour of the lettering|drawing", 67 by 56 with some air around the mark.
        static readonly Dictionary<string, Tuple<Brush, ImageSource>> marks = new Dictionary<string, Tuple<Brush, ImageSource>>();
        public static Tuple<Brush, ImageSource> Mark(string name)
        {
            Tuple<Brush, ImageSource> t; if (marks.TryGetValue(name, out t)) return t;
            try { string d; if (Of(name) != null && lines.TryGetValue(name + "+", out d)) { int i = d.IndexOf('|'); var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(d.Substring(0, i))); b.Freeze(); var p = new DrawingImage((Drawing)System.Windows.Markup.XamlReader.Parse(d.Substring(i + 1))); p.Freeze(); t = Tuple.Create((Brush)b, (ImageSource)p); } }
            catch (Exception e) { Store.Log("Mark of " + name + ": " + e.Message); }
            return marks[name] = t;
        }
        // Wide logos are lower and square ones taller, so that all of them carry the same weight.
        public static Size Fit(Geometry g) { double a = g.Bounds.Width / g.Bounds.Height, h = Math.Min(86, Math.Sqrt(25000 / a)); if (h * a > 760) h = 760 / a; return new Size(h * a, h); }
        // The whole logo as one picture for a tile, at most so large, with its shadow; drawn finely enough for a 4K screen.
        public static BitmapSource Small(string name, Look l, double most, double tall)
        {
            BitmapSource b0; string key = name + "/" + tall; if (shades.TryGetValue(key, out b0)) return b0; var g = Of(name); if (g == null) return null; var m = Mark(name); var z = Fit(g); double left = 0; if (m != null) { left = 128; z = new Size(z.Width * .8, z.Height * .8); }
            double w = left + z.Width, h = m != null ? 86 : z.Height, k = Math.Min(Math.Min(most / w, tall / h), Math.Sqrt(17000 / (w * h))); const double fine = 2.2; var ink = m != null ? m.Item1 : new SolidColorBrush(l.Bright);
            Action<DrawingContext, Brush> draw = (c, b) => { c.PushTransform(new MatrixTransform(k, 0, 0, k, Soft, Soft)); double s = z.Height / g.Bounds.Height; c.PushTransform(new MatrixTransform(s, 0, 0, s, left, m != null ? 60 - 8 - z.Height / 2 - 4 : 0)); c.DrawGeometry(b, null, g); c.Pop(); if (m != null && b == ink) c.DrawImage(m.Item2, new Rect(-5, -9, 119, 99.5)); c.Pop(); };
            var under = new DrawingVisual { Opacity = l.Light ? .7 : .5, Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 8 } }; using (var c = under.RenderOpen()) draw(c, l.Light ? Brushes.White : Brushes.Black); var over = new DrawingVisual(); using (var c = over.RenderOpen()) draw(c, ink);
            var r = new RenderTargetBitmap((int)Math.Ceiling((w * k + 2 * Soft) * fine), (int)Math.Ceiling((h * k + 2 * Soft) * fine), 96 * fine, 96 * fine, PixelFormats.Pbgra32); r.Render(under); r.Render(over); r.Freeze(); return shades[key] = r;
        }
        // A faint shadow, drawn once and kept. On the pale screens it is a light glow.
        public static BitmapSource Shade(string name, Geometry g, Size s, bool light)
        {
            BitmapSource b; string key = name + light; if (shades.TryGetValue(key, out b)) return b;
            var v = new DrawingVisual { Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 9, RenderingBias = System.Windows.Media.Effects.RenderingBias.Quality } }; double k = s.Height / g.Bounds.Height;
            using (var c = v.RenderOpen()) { c.PushTransform(new MatrixTransform(k, 0, 0, k, Soft, Soft)); c.DrawGeometry(light ? Brushes.White : Brushes.Black, null, g); c.Pop(); }
            var r = new RenderTargetBitmap((int)Math.Ceiling(s.Width + 2 * Soft), (int)Math.Ceiling(s.Height + 2 * Soft), 96, 96, PixelFormats.Pbgra32); r.Render(v); r.Freeze(); return shades[key] = r;
        }
    }

    // The title over a list: the logo of the console or shop, or its name lettered for the platform. Old consoles get square pixels.
    class Wordmark : Grid
    {
        public const string Keys = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ", Bits = "3E5149453E 00427F4000 4261514946 2141454B31 1814127F10 2745454539 3C4A494930 0171090503 3649494936 064949291E 7E1111117E 7F49494936 3E41414122 7F4141221C 7F49494941 7F09090901 3E4149497A 7F0808087F 00417F4100 2040413F01 7F08142241 7F40404040 7F020C027F 7F0408107F 3E4141413E 7F09090906 3E4151215E 7F09192946 4649494931 01017F0101 3F4040403F 1F2040201F 3F4038403F 6314081463 0708700807 6151494543";
        readonly TextBlock text = Ui.Head("", 50); readonly Path dots = new Path { Fill = Ui.Bright, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed };
        readonly Path logo = new Path { Fill = Ui.Bright, Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center }; readonly Image emblem = new Image { Width = 119, Height = 99.5, Stretch = Stretch.Fill, IsHitTestVisible = false }, shade = new Image { Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false }; readonly Canvas mark = new Canvas { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        public Wordmark() { Height = 64; mark.Children.Add(shade); mark.Children.Add(logo); mark.Children.Add(emblem); Children.Add(mark); text.VerticalAlignment = VerticalAlignment.Center; Children.Add(text); Children.Add(dots); }
        public void Set(string s, Look l)
        {
            var own = Logos.Of(s); mark.Visibility = own == null ? Visibility.Collapsed : Visibility.Visible;
            if (own != null)
            {
                text.Visibility = dots.Visibility = Visibility.Collapsed; var z = Logos.Fit(own); var own2 = Logos.Mark(s); double left = 0; emblem.Visibility = own2 == null ? Visibility.Collapsed : Visibility.Visible; if (own2 != null) { emblem.Source = own2.Item2; Canvas.SetLeft(emblem, -5); Canvas.SetTop(emblem, -60); left = 128; z = new Size(z.Width * .8, z.Height * .8); logo.Fill = own2.Item1; } else logo.Fill = Ui.Bright; Canvas.SetLeft(logo, left); logo.Data = own; logo.Width = z.Width; logo.Height = z.Height; double top = Math.Min(-z.Height / 2, 35 - z.Height); Canvas.SetTop(logo, top);       // tall ones stay clear of the bar below
                shade.Source = Logos.Shade(s, own, z, l.Light); shade.Width = shade.Source.Width; shade.Height = shade.Source.Height; shade.Opacity = l.Light ? .7 : .5; Canvas.SetLeft(shade, left - Logos.Soft); Canvas.SetTop(shade, top - Logos.Soft + 2); return;
            }
            s = s.ToUpperInvariant(); text.Text = s; text.Visibility = l.Pixel ? Visibility.Collapsed : Visibility.Visible; dots.Visibility = l.Pixel ? Visibility.Visible : Visibility.Collapsed;
            if (!l.Pixel) { text.FontFamily = new FontFamily(l.Font); bool wide = l.Font == "Bahnschrift", heavy = l.Font.StartsWith("Arial Black") || l.Font.StartsWith("Impact"); text.FontWeight = wide ? FontWeights.Bold : l.Font.StartsWith("Segoe UI Var") ? FontWeights.Light : FontWeights.Normal; text.FontSize = heavy ? 46 : wide ? 50 : 52; var t = new TransformGroup(); t.Children.Add(new ScaleTransform(wide ? 1.2 : 1.06, 1)); if (l.Slant) t.Children.Add(new SkewTransform(-12, 0)); text.LayoutTransform = t; return; }
            const double p = 5.4; var g = new StreamGeometry(); var bits = Bits.Split(' '); double x = 0;
            using (var o = g.Open()) foreach (char c in s)
                {
                    int k = Keys.IndexOf(c); if (k < 0) { x += p * 4; continue; }
                    for (int col = 0; col < 5; col++) { int b = Convert.ToInt32(bits[k].Substring(col * 2, 2), 16); for (int row = 0; row < 7; row++) if ((b >> row & 1) != 0) { double X = x + col * p, Y = row * p; o.BeginFigure(new Point(X, Y), true, true); o.LineTo(new Point(X + p, Y), false, false); o.LineTo(new Point(X + p, Y + p), false, false); o.LineTo(new Point(X, Y + p), false, false); } }
                    x += p * 6;
                }
            g.Freeze(); dots.Data = g;
        }
    }

    // The platform's badge. It takes the orb's place while a platform is open.
    class Badge : Canvas
    {
        const double Size = 200; readonly Image face = new Image { Width = Size, Height = Size }; readonly TranslateTransform move = new TranslateTransform(); readonly ScaleTransform zoom = new ScaleTransform(1, 1);
        public Badge() { IsHitTestVisible = false; Opacity = 0; RenderOptions.SetBitmapScalingMode(face, BitmapScalingMode.HighQuality); Children.Add(Ui.At(face, -Size / 2, -Size / 2)); var g = new TransformGroup(); g.Children.Add(zoom); g.Children.Add(move); RenderTransform = g; }
        public void Show(Look l) { bool on = l != Look.Xbox; if (on) { face.Source = l.Face(); Ui.From(face, OpacityProperty, 0, 1, 240); } Ui.To(this, OpacityProperty, on ? 1 : 0, 220); }
        public void Pop() { if (Ui.NoAnim) return; var z = new ScaleTransform(1, 1); face.RenderTransform = z; face.RenderTransformOrigin = new Point(.5, .5); var a = new DoubleAnimation(.2, 1, TimeSpan.FromMilliseconds(620)) { EasingFunction = new BackEase { Amplitude = .6, EasingMode = EasingMode.EaseOut } }; z.BeginAnimation(ScaleTransform.ScaleXProperty, a); z.BeginAnimation(ScaleTransform.ScaleYProperty, a); }
        public void MoveTo(double x, double y, double size, int ms) { Ui.To(move, TranslateTransform.XProperty, x, ms); Ui.To(move, TranslateTransform.YProperty, y, ms); Ui.To(zoom, ScaleTransform.ScaleXProperty, size / Size, ms); Ui.To(zoom, ScaleTransform.ScaleYProperty, size / Size, ms); }
    }

    // The platform's backdrop over the green one: two pictures that drift against each other.
    class Scenery : Grid
    {
        class Layer : Grid { public readonly Image Far = new Image { Stretch = Stretch.UniformToFill }, Near = new Image { Stretch = Stretch.UniformToFill }; public Layer() { IsHitTestVisible = false; Opacity = 0; Children.Add(Far); Children.Add(Near); } }
        readonly Layer[] two = { new Layer(), new Layer() }; int top; Look want = Look.Xbox, shown = Look.Xbox; readonly DispatcherTimer wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(110) }; readonly TranslateTransform far = new TranslateTransform(), near = new TranslateTransform(); readonly List<AnimationClock> clocks = new List<AnimationClock>();
        public Scenery()
        {
            IsHitTestVisible = false; ClipToBounds = true; foreach (var l in two) { Children.Add(l); foreach (var i in new[] { l.Far, l.Near }) { var g = new TransformGroup(); g.Children.Add(new ScaleTransform(1.045, 1.045)); g.Children.Add(i == l.Far ? far : near); i.RenderTransform = g; i.RenderTransformOrigin = new Point(.5, .5); } }
            wait.Tick += (s, e) => { wait.Stop(); Put(); };
        }
        // Waits a moment, so flicking through platforms does not draw every one on the way.
        public void Show(Look l) { if (l == want) return; want = l; wait.Stop(); if (Ui.NoAnim) Put(); else wait.Start(); }
        async void Put()
        {
            var l = want; BitmapSource[] p = null; if (l != Look.Xbox) { p = await Press.Run(l.Layers, () => want == l); if (want != l || p == null) return; } if (l == shown) return; shown = l;
            var old = two[top]; top = 1 - top; var now = two[top]; if (want != Look.Xbox) { now.Far.Source = p[0]; now.Near.Source = p[1]; } SetZIndex(now, 1); SetZIndex(old, 0);
            if (want == Look.Xbox) { now.Far.Source = now.Near.Source = null; Ui.To(old, OpacityProperty, 0, 320); now.BeginAnimation(OpacityProperty, null); now.Opacity = 0; } else { Ui.From(now, OpacityProperty, 0, 1, 320); Ui.From(old, OpacityProperty, old.Opacity, 0, 10, 330); }
        }
        public void Run(bool on)
        {
            if (Ui.NoAnim) return; if (clocks.Count == 0)
            {
                Action<TranslateTransform, DependencyProperty, double, double> go = (t, p, d, secs) => { var k = new DoubleAnimation(-d, d, TimeSpan.FromSeconds(secs)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } }; Timeline.SetDesiredFrameRate(k, 30); var c = k.CreateClock(); t.ApplyAnimationClock(p, c); clocks.Add(c); };
                go(far, TranslateTransform.XProperty, 9, 13); go(near, TranslateTransform.XProperty, -26, 13); go(near, TranslateTransform.YProperty, 12, 9);
            }
            foreach (var c in clocks) if (on) c.Controller.Resume(); else c.Controller.Pause();
        }
    }
}
