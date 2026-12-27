using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Lounge
{
    // One clock for every look, each a thing from that console's world. All drawn here; no maker's logos.
    class ClockModel
    {
        public readonly List<Part> Parts = new List<Part>(); public double Gap = 18, Sway = 1; public Brush Halo;

        // Stands the parts in a row round the middle and returns how wide it is.
        public double Arrange()
        {
            var row = Parts.Where(p => !p.Under).ToList(); double w = row.Sum(p => p.Width) + Gap * (row.Count - 1), x = -w / 2; foreach (var p in row) { p.Place.OffsetX = x + p.Width / 2; x += p.Width + Gap; } foreach (var r in Parts.OfType<Ribbon>()) r.Span = w; return Math.Max(w, Parts.OfType<Device>().Max(p => (double?)p.Width) ?? 0);
        }

        static Color C(int v, int a = 255) { return Color.FromArgb((byte)a, (byte)(v >> 16), (byte)(v >> 8), (byte)v); }
        static Brush B(int v, int a = 255) { return Solid.B(C(v, a)); }
        static Brush Fade(Color a, Color b, double angle = 90) { var g = new LinearGradientBrush(a, b, angle); g.Freeze(); return g; }
        static Brush Bowl(Color mid, Color rim, double from = .35) { var g = new RadialGradientBrush { GradientOrigin = new Point(.5, .4) }; g.GradientStops.Add(new GradientStop(mid, from)); g.GradientStops.Add(new GradientStop(Look.Mix(mid, rim, .3), .74)); g.GradientStops.Add(new GradientStop(rim, 1)); g.Freeze(); return g; }
        const string Own = "Bahnschrift, Segoe UI", Thin = "Segoe UI Variable Display Light, Segoe UI Light, Segoe UI", Heavy = "Arial Black, Segoe UI Black", Tall = "Impact, Arial Black", Plain = "Franklin Gothic Medium, Arial";
        static readonly Color White = Colors.White, Black = Colors.Black;

        public static ClockModel For(Look l)
        {
            var m = new ClockModel(); Color halo = l == Look.Xbox ? C(0x68D618) : l.Glow; var h = new RadialGradientBrush(Color.FromArgb((byte)(l.Light ? 44 : 92), halo.R, halo.G, halo.B), Color.FromArgb(0, halo.R, halo.G, halo.B)); h.GradientStops.Insert(1, new GradientStop(Color.FromArgb((byte)(l.Light ? 32 : 60), halo.R, halo.G, halo.B), .58)); h.Freeze(); m.Halo = h;
            // the look's own colours, for numerals and hands
            var face = l.Light ? new[] { Look.Mix(l.Accent, White, .12), Look.Mix(l.Accent, Black, .12), Look.Mix(l.Accent, Black, .28), Look.Mix(l.Accent, Black, .4) } : new[] { Look.Mix(l.Lit1, White, .72, 255), Look.Mix(l.Lit1, White, .12, 255), Look.Mix(l.Lit1, l.Lit2, .7, 255), l.Lit2 };
            Color side = l.Light ? Look.Mix(l.Accent, Black, .55) : Look.Mix(l.Accent, Black, .24), line = l.Light ? Look.Mix(l.Accent, White, .5) : Look.Mix(l.Lit1, White, .85, 255);
            Func<string, FontWeight, Letters> own = (f, w) => new Letters(f, w, face, side, line); Action<Part> add = m.Parts.Add; Color dark = C(0x17181B); var grey = Solid.Shades(C(0xC8CCD2)); FontWeight bold = FontWeights.Bold, light = FontWeights.Light, plain = FontWeights.Normal;
            Func<Time, string> tail = t => t.Tail == "" ? "" : t.Tail.ToUpperInvariant();

            switch (l.Name)
            {
                case "NES":                                     // a bedside flip clock in the console's grey, black and red
                    {
                        var body = new Device(238, Solid.Rounded(238, 98, 7), 17, C(0xCFCDC6), (p, d) => { p.Bar(-111, -41, 222, 74, C(0x1A1A1C)); p.Bar(-119, 38, 238, 2.4, C(0xC8241A)); for (int i = 0; i < 5; i++) p.Bar(60 + i * 10, 42, 5, 4, C(0x8C8A84)); }) { Under = true }; add(body);
                        Action<DrawingContext, double, string, double, Brush> card = (d, w, s, size, ink) => { d.DrawRoundedRectangle(Fade(C(0x3A3A3E), C(0x202023)), null, new Rect(-w / 2, -32, w, 64), 5, 5); d.DrawRectangle(B(0xFFFFFF, 14), null, new Rect(-w / 2, 0, w, 32)); Draw.Type(d, s, 0, 0, size, Own, FontWeights.Bold, ink); d.DrawRectangle(B(0x08080A), null, new Rect(-w / 2, -1, w, 2)); d.DrawRectangle(B(0x8A8A90), null, new Rect(-w / 2, -5, 3, 10)); d.DrawRectangle(B(0x8A8A90), null, new Rect(w / 2 - 3, -5, 3, 10)); };
                        m.Gap = 5; add(new Flap(84, 64, t => t.Hour, (d, s) => card(d, 84, s, 66, B(0xF4F2EA)))); add(new Flap(84, 64, t => t.Minute, (d, s) => card(d, 84, s, 66, B(0xF4F2EA)))); if (Time.Of(DateTime.Now).Tail != "") add(new Flap(38, 64, tail, (d, s) => card(d, 38, s, 19, B(0xFF5A48)))); foreach (var f in m.Parts.OfType<Flap>()) { f.Place.OffsetZ = 19; f.Place.OffsetY = 4; } m.Sway = .8; break;
                    }
                case "Super Nintendo":                          // four coloured buttons mark the quarters
                    add(new Dial(46).Plate(Bowl(C(0xDAD6E4), C(0xA39DB8))).Rim(C(0x8C86A6), .5).Ticks(Solid.Shades(C(0x6A6388)), C(0x3C3658), 3, 78, i => i % 3 == 0).Buttons(66, 14, C(0x3C6BD8), C(0xD8342E), C(0xE9BE2C), C(0x2E9E52)).Hands(Solid.Shades(C(0x5A4CA8)), C(0x2C2464), C(0xB9B0EE), C(0x2C2464)).Glass(120)); add(new Numerals(own(Heavy, plain), 43, 20)); break;
                case "Nintendo 64":                             // tumbling cubes
                    {
                        var c = new[] { Tuple.Create(C(0xD8322A), C(0x8E1A16)), Tuple.Create(C(0x2F6BE0), C(0x1A3E8C)), Tuple.Create(C(0x2FA84C), C(0x1A6A2E)), Tuple.Create(C(0xEFB820), C(0x9A7410)) };
                        m.Gap = 10; add(new Blocks(44, 12, false, i => i < 0 ? Tuple.Create(C(0x3A3E6A), C(0x20234A)) : c[i % 4], C(0xF2C230), (d, s) => { double w = char.IsDigit(s[0]) ? 45 : 40.5; d.DrawRectangle(null, new Pen(B(0xFFFFFF, 70), 2), new Rect(-w / 2 + 2, -20.5, w - 4, 41)); Draw.Type(d, s, 1.4, 1.6, char.IsDigit(s[0]) ? 38 : 16, Heavy, plain, B(0x000000, 90)); Draw.Type(d, s, 0, 0, char.IsDigit(s[0]) ? 38 : 16, Heavy, plain, Brushes.White); })); m.Sway = .8; break;
                    }
                case "GameCube": add(new CubeDial(C(0x5C4EC4), C(0xF2F0FF))); add(new Numerals(new Letters(Own, FontWeights.SemiBold, face, side, line, 2.6), 50, 24)); break;
                case "Wii":                                     // a white channel tile with the grey digits of its menu
                    m.Sway = .8; add(new Device(226, Solid.Rounded(226, 88, 30), 9, C(0xF6F8F9), (p, d) => d.DrawGeometry(null, new Pen(B(0x34BEED), 5), Solid.Rounded(218, 80, 26)), C(0xFFFFFF)).Screen(0, 0, 196, 62, false, (d, t) => { d.DrawRectangle(B(0xF6F8F9), null, new Rect(-98, -31, 196, 62)); bool ap = t.Tail != ""; Draw.Segments(d, t.Main, ap ? -20 : 0, 0, 44, B(0x7A858D), B(0xE8EDEF)); if (ap) Draw.Type(d, tail(t), 74, 13, 20, Own, bold, B(0x34AEDC)); })); break;
                case "Wii U":                                   // the tablet pad
                    m.Sway = .8; add(new Device(226, Solid.Rounded(226, 104, 26), 9, C(0xF4F6F7), (p, d) => { p.Plate(142, 84, 4, C(0x14181C)); p.Bar(-22, 46, 44, 2, C(0xB9C4CB)); }, White).Screen(0, 0, 132, 74, true, (d, t) => { d.DrawRectangle(Fade(C(0x0F7FAE), C(0x0A4E74)), null, new Rect(-66, -37, 132, 74)); d.DrawEllipse(B(0xFFFFFF, 26), null, new Point(-20, -46), 90, 44); bool ap = t.Tail != ""; Draw.Type(d, t.Main, 0, ap ? -7 : 0, 45, Own, plain, Brushes.White); if (ap) Draw.Type(d, tail(t), 0, 24, 14, Own, bold, B(0xBFEAFB)); }).Button(-92, -28, 9, C(0xD5DCE0)).Button(92, -28, 9, C(0xD5DCE0)).Cross(-92, 6, 9, C(0x9AA6AE)).Button(92, -2, 3.6, C(0x0FA3D8)).Button(100, 6, 3.6, C(0x0FA3D8)).Button(92, 14, 3.6, C(0x0FA3D8)).Button(84, 6, 3.6, C(0x0FA3D8))); break;
                case "Switch":                                  // the console with its two bright grips
                    m.Sway = .8; add(new Device(236, Solid.Rounded(236, 100, 17), 7, C(0x1B1B1E), (p, d) => { p.Bar(-118, -50, 38, 100, C(0x00B2D2)); p.Bar(80, -50, 38, 100, C(0xFF4B3E)); p.Bar(-81, -50, 2, 100, C(0x0A0A0B)); p.Bar(79, -50, 2, 100, C(0x0A0A0B)); }, C(0x5A5A60)).Screen(0, 0, 146, 84, true, (d, t) => { d.DrawRectangle(B(0x2D2D31), null, new Rect(-73, -42, 146, 84)); for (int i = 0; i < 5; i++) d.DrawEllipse(B(i == 1 ? 0xFF4B3E : 0x55555C), null, new Point(-32 + i * 16, 31), 3.4, 3.4); bool ap = t.Tail != ""; Draw.Type(d, t.Main, ap ? -14 : 0, -7, 43, Own, plain, Brushes.White); if (ap) Draw.Type(d, tail(t), 56, 3, 14, Own, plain, B(0xC8C8CE)); }).Button(-99, -22, 8.5, C(0x2A2A2E)).Button(99, 14, 8.5, C(0x2A2A2E)).Button(-99, 7, 3.4, C(0x2A2A2E)).Button(-91, 15, 3.4, C(0x2A2A2E)).Button(-99, 23, 3.4, C(0x2A2A2E)).Button(-107, 15, 3.4, C(0x2A2A2E)).Button(99, -30, 3.4, C(0x2A2A2E)).Button(107, -22, 3.4, C(0x2A2A2E)).Button(99, -14, 3.4, C(0x2A2A2E)).Button(91, -22, 3.4, C(0x2A2A2E))); break;
                case "Game Boy": m.Sway = .8; add(Pocket(C(0xC6C4BA), C(0x595C6C), C(0x8BAC0F), C(0x9BBC0F), new[] { B(0x0F380F) }, B(0x0F380F), true)); break;
                case "Game Boy Color": m.Sway = .8; add(Pocket(C(0x7A46C8), C(0x15151C), C(0xBFE8DC), C(0xDDF6EC), new[] { B(0xC8284A), B(0x5A32B8), B(0x1E8A3C), B(0x2456C8), B(0xD87A14) }, B(0x40306A), false)); break;
                case "Game Boy Advance":
                    m.Sway = .8; add(new Device(232, Geometry.Parse("M -92,-50 C -60,-54 60,-54 92,-50 C 112,-46 118,-24 116,4 C 114,34 104,50 84,50 L -84,50 C -104,50 -114,34 -116,4 C -118,-24 -112,-46 -92,-50 Z"), 10, C(0x5E63C8), (p, d) => p.Plate(150, 88, 8, C(0x14162A)), C(0xAEB2FF)).Screen(0, 0, 130, 72, true, (d, t) => { d.DrawRectangle(Fade(C(0x3E64C8), C(0x7FC0E8)), null, new Rect(-65, -36, 130, 72)); for (int i = 0; i < 9; i++) d.DrawRectangle(B(0xFFFFFF, 14), null, new Rect(-65, -36 + i * 8, 130, 4)); d.DrawRectangle(B(0x2E8A48), null, new Rect(-65, 26, 130, 10)); for (int i = 0; i < 17; i++) d.DrawRectangle(B(0x6FD070), null, new Rect(-65 + i * 8, 24, 5, 4)); bool ap = t.Tail != ""; double p = ap ? 3.3 : 4.2, y = ap ? -9 : -4; Draw.Pixels(d, t.Main, 1.6, y + 1.8, p, B(0x182860)); Draw.Pixels(d, t.Main, 0, y, p, Brushes.White); if (ap) Draw.Pixels(d, tail(t), 0, 14, 1.7, B(0xFFF0A0)); }).Cross(-95, -4, 11, C(0xDADCE8)).Button(90, 4, 7, C(0xDADCE8)).Button(104, -8, 7, C(0xDADCE8))); break;
                case "Nintendo DS": case "Nintendo 3DS":        // both halves open: hands above, digits below
                    {
                        bool ds = l.Name == "Nintendo DS"; Color shell = ds ? C(0xD4DADF) : C(0xD8262E); m.Sway = .85; var fold = new Device(138, Solid.Rounded(138, 53, 6), 5, shell, (p, d) => p.Plate(ds ? 82 : 112, 47, 2, C(0x14181C))) { EverySecond = true, Under = true }; var low = new Device(138, Solid.Rounded(138, 53, 6), 6, shell, (p, d) => p.Plate(ds ? 82 : 82, 47, 2, C(0x14181C)));
                        fold.Screen(0, 0, ds ? 76 : 104, 41, true, (d, t) => { if (ds) { d.DrawRectangle(B(0xF4F7F9), null, new Rect(-38, -21, 76, 42)); for (int i = -3; i < 4; i++) d.DrawRectangle(B(0xC4D4E0), null, new Rect(-38, i * 7, 76, .8)); Draw.Hands(d, t, 19, B(0x2E4C6C), B(0xE0483A)); } else { d.DrawRectangle(Fade(C(0xFFFFFF), C(0xE4E8EC)), null, new Rect(-52, -21, 104, 42)); for (int i = 0; i < 12; i++) d.DrawEllipse(B(0xD8262E, 20), null, new Point(-52 + i * 11, 14 - i % 3 * 8), 9, 9); } });
                        if (ds) low.Screen(0, 0, 76, 41, true, (d, t) => { d.DrawRectangle(B(0xF4F7F9), null, new Rect(-38, -21, 76, 42)); bool ap = t.Tail != ""; Draw.Pixels(d, t.Main, 0, ap ? -5 : 0, 2.3, B(0x2E6CB4)); if (ap) Draw.Pixels(d, tail(t), 0, 12, 1.4, B(0x6A7E90)); });
                        else low.Screen(0, 0, 70, 41, true, (d, t) => { d.DrawRectangle(B(0xFFFFFF), null, new Rect(-35, -21, 70, 42)); Draw.Hands(d, t, 18, B(0x3E464E), B(0xD8262E)); }); if (!ds) { low.EverySecond = true; fold.EverySecond = false; }
                        low.Cross(-56, -4, 8, ds ? C(0x7A848C) : C(0xF0F0F0)); foreach (var o in new[] { new Point(0, -7), new Point(7, 0), new Point(0, 7), new Point(-7, 0) }) low.Button(56 + o.X, -4 + o.Y, 3, ds ? C(0x7A848C) : C(0xF0F0F0)); fold.Place.OffsetY = 27.5; low.Place.OffsetY = -27.5; low.Under = false;
                        if (!ds) { var pop = new Letters(Own, bold, Solid.Shades(C(0xE03038)), C(0x7E1016), White, 3, 12); add(fold); add(low); add(new Numerals(pop, 31, 12, t => t.Full, 26) { Under = true }); m.Parts[2].Place.OffsetY = 27.5; m.Parts[2].Place.OffsetX = 4; } else { add(fold); add(low); } break;
                    }
                case "Sega Genesis":                            // the black disc with its red ring, and chrome lettering
                    add(new Dial(46).Plate(Bowl(C(0x26262B), C(0x0C0C0E))).Paint(d => { d.DrawEllipse(null, new Pen(B(0xD8242E), 4), new Point(), 74, 74); d.DrawEllipse(null, new Pen(B(0x3A3A42), 1.5), new Point(), 50, 50); d.DrawEllipse(null, new Pen(B(0x3A3A42), 1.5), new Point(), 36, 36); }).Rim(C(0x1E1E22), .8).Ticks(grey, C(0x55585E), 3, 68).Hands(Solid.Shades(C(0xE8EAEE)), C(0x6A6E76), White, C(0xFF3A40)).Glass(90)); add(new Numerals(new Letters(Tall, plain, new[] { C(0xFFFFFF), C(0x7FC4FF), C(0x1C5CC8), C(0xD8F0FF) }, C(0x123A7C), White, 3, 15, true), 54, 25)); break;
                case "Sega CD": Disc(m, C(0xC4CCDC), l.Accent); add(new Numerals(new Letters(Tall, plain, face, side, line, 3, 15, true), 54, 25)); break;
                case "Master System":                           // red digits on a grid
                    m.Sway = .8; add(new Device(232, Solid.Rounded(232, 92, 5), 13, C(0x1B1B1E), (p, d) => { p.Bar(-116, 34, 232, 3, C(0xF03A3A)); for (int i = 0; i < 9; i++) p.Bar(-104 + i * 8, 39, 4, 4, C(0x3C3C44)); }, C(0x55555E)).Screen(0, -6, 212, 68, true, (d, t) => { d.DrawRectangle(B(0x140406), null, new Rect(-106, -34, 212, 68)); for (double x = -106; x < 106; x += 8.5) d.DrawRectangle(B(0xF03A3A, 44), null, new Rect(x, -34, .9, 68)); for (double y = -34; y < 34; y += 8.5) d.DrawRectangle(B(0xF03A3A, 44), null, new Rect(-106, y, 212, .9)); bool ap = t.Tail != ""; Draw.Segments(d, t.Main, ap ? -16 : 0, 0, 48, B(0xFF4A40), B(0x4A1014)); if (ap) Draw.Type(d, tail(t), 86, 15, 19, Own, bold, B(0xFF8A80)); }).Button(92, 41, 2.6, C(0xFF4030))); break;
                case "Game Gear":
                    m.Sway = .8; add(new Device(234, Solid.Rounded(234, 106, 42), 13, C(0x2A2C33), (p, d) => { p.Plate(136, 92, 9, C(0x0D0E11)); p.Bar(-22, 40, 12, 2.4, C(0xE23A2E)); p.Bar(-6, 40, 12, 2.4, C(0x2FA84C)); p.Bar(10, 40, 12, 2.4, C(0x2F6BE0)); }, C(0x5A5E68)).Screen(0, -3, 112, 74, true, (d, t) => { d.DrawRectangle(Fade(C(0x1C4C9C), C(0x58C0E8)), null, new Rect(-56, -37, 112, 74)); d.DrawEllipse(B(0xFFE070), null, new Point(36, -20), 10, 10); d.DrawRectangle(B(0x1E7A3A), null, new Rect(-56, 25, 112, 12)); for (int i = 0; i < 8; i++) d.DrawRectangle(B(i % 2 == 0 ? 0xC87A3A : 0x9A5A28), null, new Rect(-56 + i * 14, 29, 14, 8)); bool ap = t.Tail != ""; Draw.Pixels(d, t.Main, 1.5, 3.5, 3.3, B(0x081838)); Draw.Pixels(d, t.Main, 0, 2, 3.3, B(0xFFFFFF)); if (ap) Draw.Pixels(d, tail(t), -38, -26, 1.6, B(0xFFFFFF)); }).Cross(-92, 2, 13, C(0x4A4E58)).Button(82, 10, 7.5, C(0x6A6E78)).Button(99, -5, 7.5, C(0x6A6E78))); break;
                case "Saturn": add(new Planet()); add(new Numerals(new Letters(Own, light, face, side, null), 52, 24)); break;
                case "Dreamcast":                               // the little memory card with its own screen
                    m.Sway = 1; add(new Device(76, Geometry.Parse("M -30,-52 L 30,-52 C 35,-52 37,-49 37,-44 L 37,38 C 37,48 30,53 20,53 L -20,53 C -30,53 -37,48 -37,38 L -37,-44 C -37,-49 -35,-52 -30,-52 Z"), 7, C(0xF4F4F2), (p, d) => { p.Plate(60, 46, 5, C(0xB9BCC0), 0, -16); p.Bar(-30, -46, 60, 1.4, C(0xC9CCCF)); }, White).Screen(0, -16, 52, 37, false, (d, t) => { d.DrawRectangle(B(0xA9C8A0), null, new Rect(-26, -18.5, 52, 37)); Draw.Pixels(d, t.Main, 0, -5, 1.62, B(0x1C2C28)); d.DrawRectangle(B(0x1C2C28), null, new Rect(-22, 6, 44 * t.At.Second / 60.0, 3)); d.DrawRectangle(null, new Pen(B(0x1C2C28), .8), new Rect(-22, 6, 44, 3)); }).Cross(-17, 26, 11, C(0x8C9096)).Button(12, 31, 6, C(0xF07818)).Button(25, 21, 6, C(0xF07818)));
                    m.Parts[0].EverySecond = true; add(new Numerals(own(Own, bold))); break;
                case "PlayStation":                             // the round lid, with the four shapes at the quarters
                    add(new Dial(47).Plate(Bowl(C(0xD2D4DB), C(0x9EA1AC))).Paint(d => { d.DrawEllipse(null, new Pen(B(0x8A8D98), 2), new Point(), 47, 47); Shapes(d, 59, 10.5, 4.4); }).Rim(C(0xB4B7C0), .55).Ticks(Solid.Shades(C(0x6C707C)), C(0x44474F), 3, 77, i => i % 3 == 0).Hands(Solid.Shades(C(0x3A3C46)), C(0x15161A), C(0x8A8D98), C(0xE0564A)).Glass(130)); add(new Numerals(new Letters(Plain, plain, grey, C(0x5C606A), White, 3), 55, 25)); break;
                case "PlayStation 2": add(new Rods()); add(new Numerals(new Letters(Own, light, new[] { White, C(0xCFE4FF), C(0x86B6FF), C(0x4C8CFF) }, C(0x2A56B8), null, 0, 12), 56, 24)); break;
                case "PlayStation 3": add(new Ribbon(C(0xDCE8FF)) ); add(new Dial(40).Plate(B(0x101620, 120)).Rim(C(0xC8D4E8), .9, 90, 100, 7).Ticks(grey, C(0x808894), 3, 82).Hands(Solid.Shades(White), C(0x9098A6), null, C(0x9FC4FF)).Glass(80)); add(new Numerals(new Letters(Own, light, new[] { White, C(0xF0F5FF), C(0xD4E0F4), C(0xB4C4E0) }, C(0x7A889E), null, 0, 9), 54, 23)); break;
                case "PSP":                                     // the little disc in its shell
                    {
                        var shell = Solid.Make(Geometry.Parse("M 0,-104 C 60,-104 100,-62 100,-4 L 100,60 C 100,84 86,100 60,100 L -60,100 C -86,100 -100,84 -100,60 L -100,-4 C -100,-62 -60,-104 0,-104 Z"), 9, 2.4, Solid.Shades(C(0xE4E8EC), .3, .12), C(0x9AA4AE), White, 3); var d = new Dial(48); d.Add(shell, -16);
                        d.Paint(c => { c.DrawEllipse(B(0x59646E), null, new Point(), 84, 84); Sheen(c, 81, C(0xB4C0CC)); c.DrawEllipse(B(0x7FD8E8, 60), null, new Point(), 80, 80); }, -5); add(d.Ticks(Solid.Shades(C(0x123848)), C(0x06161E), 3, 76).Hands(Solid.Shades(C(0x16323E)), C(0x050F14), C(0xCFF6FF), C(0x18B4D0)).Glass(140)); add(new Numerals(new Letters(Own, FontWeights.SemiBold, face, side, line, 2.4), 52, 24)); break;
                    }
                case "PS Vita": m.Sway = .8; add(new Bubbles(new Letters(Own, bold, new[] { White, White, C(0xE6F2FF), C(0xCFE4FF) }, C(0x3A6AB0), null, 0, 10), C(0x5AB0FF), C(0xF09AD0), C(0x7FE0C0), C(0xFFD070), C(0xA08CFF))); break;
                case "Xbox 360":                                // the ring of light: the quarter with the hour in it glows
                    {
                        var d = new Dial(48).Plate(Bowl(White, C(0xD2D8D3))).Rim(C(0xDDE2DE), .6, 88, 102); Func<int, bool, System.Windows.Media.Media3D.Model3D> arc = (q, on) => { var o = Geometry.Combine(new EllipseGeometry(new Point(), 82, 82), new EllipseGeometry(new Point(), 67, 67), GeometryCombineMode.Exclude, null); var box = new RectangleGeometry(new Rect(q == 0 || q == 1 ? 3 : -90, q == 0 || q == 3 ? -90 : 3, 87, 87)); var c = on ? C(0x86D01E) : C(0xBCC5BE); return Solid.Make(Geometry.Combine(o, box, GeometryCombineMode.Intersect, null), 4, 2.4, Solid.Shades(c, on ? .5 : .3), Look.Mix(c, Black, .35), on ? C(0xE4FF9A) : (Color?)null, 2); };
                        var lamp = Enumerable.Range(0, 4).Select(q => new[] { arc(q, false), arc(q, true) }).ToArray(); var seat = lamp.Select(x => d.Add(x[0])).ToArray(); d.OnSet = t => { for (int q = 0; q < 4; q++) seat[q].Content = lamp[q][q == t.At.Hour % 12 / 3 ? 1 : 0]; }; add(d.Hands(Solid.Shades(C(0x5C6660)), C(0x2C342F), null, C(0x7CBB22)).Glass(150)); add(new Numerals(own("Segoe UI Semibold, Segoe UI", plain), 54, 25)); break;
                    }
                case "Arcade":                                  // a lit marquee with lamps running round it
                    m.Sway = .8; add(new Device(238, Solid.Rounded(238, 104, 9), 13, C(0x3A1458), null, C(0xFF7FDC)).Screen(0, 0, 228, 94, true, (d, t) =>
                    {
                        d.DrawRectangle(B(0x12041F), null, new Rect(-114, -47, 228, 94)); int n = 0, s = t.At.Second; Action<double, double> bulb = (x, y) => { bool on = (n++ + s) % 3 != 0; if (on) d.DrawEllipse(B(0xFFD060, 70), null, new Point(x, y), 5.4, 5.4); d.DrawEllipse(B(on ? 0xFFF0B0 : 0x7A4A20), null, new Point(x, y), 2.9, 2.9); };
                        for (int i = 0; i < 18; i++) bulb(-107 + i * 12.6, -40); for (int i = 1; i < 6; i++) bulb(107, -40 + i * 13.33); for (int i = 0; i < 18; i++) bulb(107 - i * 12.6, 40); for (int i = 1; i < 6; i++) bulb(-107, 40 - i * 13.33);
                        bool ap = t.Tail != ""; double at = ap ? -16 : 0; Draw.Pixels(d, "TIME", 0, -25, 1.7, B(0x30E0FF)); Draw.Pixels(d, t.Main, at, 7, 5.7, B(0xFF3FC0, 90)); Draw.Pixels(d, t.Main, at - 1, 6, 5.7, B(0xFF8FE0)); if (ap) Draw.Pixels(d, tail(t), 83, 19, 2, B(0xFFE060));
                    })); m.Parts[0].EverySecond = true; break;
                case "Neo Geo":                                 // gold, with the four stick buttons
                    add(new Dial(46).Plate(Bowl(C(0x1E1E22), C(0x080809))).Rim(C(0xC89A28), 1).Ticks(face, side, 3, 78, i => i % 3 == 0).Buttons(66, 13, C(0xD8282E), C(0xE8C040), C(0x2FA84C), C(0x2F6BE0)).Hands(face, side, line, C(0xFF4038)).Glass(100)); add(new Numerals(new Letters(Own, bold, face, side, line, 3.2, 15, true))); break;
                case "Atari 2600":                              // walnut and red lamps, straight from the seventies
                    m.Sway = .8; add(new Device(236, Solid.Rounded(236, 98, 6), 17, C(0x7A4A22), (p, d) => { var r = new Random(4); for (int i = 0; i < 46; i++) { double y = -49 + r.NextDouble() * 98, w = 2 + r.NextDouble() * 5; var g = new StreamGeometry(); using (var o = g.Open()) { o.BeginFigure(new Point(-118, y), false, false); for (int x = -118; x <= 118; x += 12) o.LineTo(new Point(x, y + Math.Sin(x / 34.0 + y / 9) * w), true, true); } d.DrawGeometry(null, new Pen(Solid.B(Color.FromArgb((byte)(50 + r.Next(80)), 40, 18, 4)), .8 + r.NextDouble() * 1.6), g); } p.Plate(214, 72, 4, C(0x101012)); p.Bar(-107, 39, 214, 2.4, C(0xF08A2E)); }, C(0xB98450)).Screen(0, 0, 204, 62, true, (d, t) =>
                    {
                        d.DrawRectangle(B(0x120202), null, new Rect(-102, -31, 204, 62)); bool ap = t.Tail != ""; double at = ap ? -14 : 0; Draw.Segments(d, t.Main, at, 0, 47, B(0xFF3A1C), B(0x30080A)); if (ap) Draw.Type(d, tail(t), 84, 14, 18, Own, bold, B(0xFF5A34)); d.DrawRectangle(Fade(C(0xFFFFFF, 30), C(0xFFFFFF, 0)), null, new Rect(-102, -31, 204, 26));
                    })); break;
                case "Steam": case "GOG": case "Epic": case "EA": case "Ubisoft": case "Xbox app": case "PC":   // the keyboard under a PC player's hand
                    {
                        Color cap = Look.Mix(C(0x343B45), l.Accent, .08); m.Sway = .8; m.Gap = 8; add(new Blocks(52, 5, true, i => i < 0 ? Tuple.Create(l.Accent, Look.Mix(l.Accent, Black, .4)) : Tuple.Create(cap, Look.Mix(cap, Black, .45)), Look.Mix(l.Accent, White, .3), (d, s) =>
                        {
                            bool digit = char.IsDigit(s[0]); double w = (digit ? 52 : 65) * .8; Color c = digit ? cap : l.Accent; d.DrawRectangle(Fade(Look.Mix(c, White, .24), Look.Mix(c, White, .06)), null, new Rect(-w / 2, -21, w, 42)); d.DrawRoundedRectangle(null, new Pen(Solid.B(Look.Mix(c, White, .42, 120)), 1), new Rect(-w / 2 + 1, -20, w - 2, 40), 4, 4);
                            if (digit) { Draw.Type(d, s, 0, 0, 37, Own, bold, Solid.B(Color.FromArgb(90, l.Accent.R, l.Accent.G, l.Accent.B))); Draw.Type(d, s, 0, 0, 36, Own, FontWeights.SemiBold, Solid.B(Look.Mix(l.Accent, White, .55))); } else Draw.Type(d, s, 0, 0, 20, Own, bold, Solid.B(l.Ink));
                        })); break;
                    }
                default:                                        // the glass dial of the machine itself
                    add(new Dial(43).Plate(l.Light ? Bowl(White, Look.Mix(White, l.Accent, .4)) : Bowl(Look.Mix(l.Glass2, l.Accent, .1, 255), Look.Mix(l.Glass1, l.Accent, .62, 255))).Rim(l.Light ? C(0xD6DCE0) : side).Ticks(face, side).Hands(face, side, line, l == Look.Xbox ? C(0xFFBA28) : Look.Mix(l.Accent, White, .35)).Glass()); add(new Numerals(own(Own, bold))); break;
            }
            return m;
        }

        // The top of a pocket console: a plate, the dark glass, and a screen of square dots.
        static Device Pocket(Color shell, Color glass, Color low, Color high, Brush[] ink, Brush small, bool stripes)
        {
            return new Device(206, Geometry.Parse("M -95,-53 L 95,-53 C 101,-53 103,-51 103,-45 L 103,23 C 103,42 92,53 73,53 L -95,53 C -101,53 -103,51 -103,45 L -103,-45 C -103,-51 -101,-53 -95,-53 Z"), 10, shell, (p, d) => { d.DrawGeometry(Solid.B(glass), null, Geometry.Parse("M -86,-45 L 86,-45 C 91,-45 93,-43 93,-38 L 93,20 C 93,36 84,45 68,45 L -86,45 C -91,45 -93,43 -93,38 L -93,-38 C -93,-43 -91,-45 -86,-45 Z")); if (stripes) { p.Bar(-84, -39.5, 168, 1.5, C(0x9A2257)); p.Bar(-84, -36.5, 168, 1.5, C(0x2E3478)); } p.Round(-79, -4, 2.8, C(0xE8301E)); })
                .Screen(5, 2, 146, 70, !stripes, (d, t) =>
                {
                    d.DrawRectangle(Fade(high, low), null, new Rect(-73, -35, 146, 70)); bool ap = t.Tail != ""; double p = ap ? 4.1 : 4.8, y = ap ? -8 : 0; var haze = Solid.B(Look.Mix(low, Black, .16)); Draw.Pixels(d, t.Main, 2.2, y + 2.2, p, haze); Draw.Pixels(d, t.Main, 0, y, p, ink); if (ap) Draw.Pixels(d, t.Tail, 0, 22, 2, small);
                    var grid = Solid.B(Color.FromArgb(34, high.R, high.G, high.B)); for (double x = -73; x < 73; x += 2.05) d.DrawRectangle(grid, null, new Rect(x, -35, .5, 70)); for (double q = -35; q < 35; q += 2.05) d.DrawRectangle(grid, null, new Rect(-73, q, 146, .5));
                });
        }
        static void Sheen(DrawingContext d, double r, Color c)
        {
            d.DrawEllipse(Solid.B(c), null, new Point(), r, r); d.PushClip(new EllipseGeometry(new Point(), r, r)); var hue = new[] { 0xFF9AC0, 0xFFE09A, 0xA0FFB8, 0x9AD8FF, 0xC8A8FF };
            for (int i = 0; i < 2; i++) for (int k = 0; k < 5; k++) { double a = i * Math.PI + .3 + k * .15, w = .22; Func<double, Point> at = q => new Point(r * 1.5 * Math.Cos(q), r * 1.5 * Math.Sin(q)); var g = new StreamGeometry(); using (var o = g.Open()) { o.BeginFigure(new Point(), true, true); o.LineTo(at(a), true, false); o.LineTo(at(a + w), true, false); } d.DrawGeometry(B(hue[k], 96), null, g); }
            d.Pop();
        }
        static void Disc(ClockModel m, Color silver, Color ring)
        {
            var d = new Dial(48); d.Add(Solid.Make(new EllipseGeometry(new Point(), 99, 99), 3, 2.4, Solid.Shades(silver), C(0x7C8494), White, 2, c => { Sheen(c, 98, silver); c.DrawEllipse(null, new Pen(Solid.B(ring), 7), new Point(), 88, 88); c.DrawEllipse(Solid.B(C(0x10121A)), new Pen(Solid.B(C(0xE8ECF4)), 5), new Point(), 17, 17); }), -5);
            m.Parts.Add(d.Ticks(Solid.Shades(C(0x20263A)), C(0x080A12), 3, 78).Hands(Solid.Shades(C(0x1C2236)), C(0x05060C), C(0xAEB8D0), ring).Glass(110));
        }
        static void Shapes(DrawingContext d, double at, double r, double w)
        {
            Func<int, Pen> pen = c => new Pen(B(c), w) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; foreach (var o in new[] { new Point(0, -at), new Point(at, 0), new Point(0, at), new Point(-at, 0) }) d.DrawEllipse(B(0x2A2B31), null, o, r * 1.75, r * 1.75);
            var tri = new StreamGeometry(); using (var g = tri.Open()) { g.BeginFigure(new Point(0, -at - r), false, true); g.LineTo(new Point(r * .95, -at + r * .68), true, true); g.LineTo(new Point(-r * .95, -at + r * .68), true, true); } d.DrawGeometry(null, pen(0x2EC89A), tri); d.DrawEllipse(null, pen(0xF0665A), new Point(at, 0), r, r);
            double q = r * .8; d.DrawLine(pen(0x7F9FF0), new Point(-q, at - q), new Point(q, at + q)); d.DrawLine(pen(0x7F9FF0), new Point(q, at - q), new Point(-q, at + q)); d.DrawRectangle(null, pen(0xF09ACC), new Rect(-at - q, -q, q * 2, q * 2));
        }
    }
}
