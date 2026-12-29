using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Lounge
{
    // A drawing of a console's controller, 1000 wide and 600 high, with one of its buttons lit. The numbers are those of the core's buttons.
    class PadArt : FrameworkElement
    {
        string platform = ""; int lit = -1; public PadArt() { Width = 1000; Height = 600; IsHitTestVisible = false; }
        public void Show(string platform, int lit) { if (this.platform == platform && this.lit == lit) return; this.platform = platform; this.lit = lit; InvalidateVisual(); }
        const int B = 0, Y = 1, Select = 2, Start = 3, Up = 4, A = 8, X = 9, L = 10, R = 11, L2 = 12, R2 = 13, L3 = 14, R3 = 15;
        static Color C(int v, int a = 255) { return Color.FromArgb((byte)a, (byte)(v >> 16), (byte)(v >> 8), (byte)v); }
        static Brush S(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        static readonly Typeface face = new Typeface(Ui.Text, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

        DrawingContext d; Brushwork p; readonly List<Action> glow = new List<Action>();
        void Word(string s, double x, double y, double size, Color c) { var t = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, S(c), 1); d.DrawText(t, new Point(x - t.Width / 2, y - t.Height / 2)); }
        void Body(string path, int c, int edge) { var g = Geometry.Parse(path); d.PushTransform(new TranslateTransform(0, 12)); d.DrawGeometry(S(C(0, 110)), null, g); d.Pop(); var f = new LinearGradientBrush(Look.Mix(C(c), Colors.White, .2), Look.Mix(C(c), Colors.Black, .22), 90); f.Freeze(); d.DrawGeometry(f, new Pen(S(C(edge)), 3), g); }
        static string Box(double x, double y, double w, double h, double r) { return FormattableString.Invariant($"M {x + r},{y} H {x + w - r} A {r},{r} 0 0 1 {x + w},{y + r} V {y + h - r} A {r},{r} 0 0 1 {x + w - r},{y + h} H {x + r} A {r},{r} 0 0 1 {x},{y + h - r} V {y + r} A {r},{r} 0 0 1 {x + r},{y} Z"); }
        // What is lit is drawn last, over everything.
        void Ball(int id, double x, double y, double r, int c, string s = "", int ink = 0xFFFFFF, int kind = -1)
        {
            Action<bool> draw = on => { p.Jewel(x, y, r, C(c)); if (on) d.DrawEllipse(S(Color.FromArgb(46, 255, 255, 255)), null, new Point(x, y), r, r); if (kind >= 0) p.Shape(kind, x, kind == 0 ? y + 1 : y, r * .48, C(ink), 4); else if (s != "") Word(s, x, y, r * .95, C(ink)); };
            draw(false); if (id == lit) glow.Add(() => { p.Fog(x, y, r * 2.6, Halo); draw(true); p.Ring(x, y, r + 7, 5, Hot); });
        }
        void Pill(int id, double x, double y, double w, double h, int c, string s = "", int ink = 0xFFFFFF, double angle = 0, double round = -1)
        {
            if (round < 0) round = h / 2; Action<bool> draw = on => { d.PushTransform(new RotateTransform(angle, x, y)); p.Plate(w, h, round, C(c), x, y); if (on) { d.DrawRoundedRectangle(S(Color.FromArgb(46, 255, 255, 255)), new Pen(S(Hot), 5), new Rect(x - w / 2 - 5, y - h / 2 - 5, w + 10, h + 10), round + 5, round + 5); } d.Pop(); if (s != "") Word(s, x, y, Math.Min(22, h * .72), C(ink)); };
            draw(false); if (id == lit) glow.Add(() => { p.Fog(x, y, Math.Max(w, h) * .95, Halo); draw(true); });
        }
        void Stick(int id, double x, double y, double r, int ring, int cap)
        {
            Action draw = () => { p.Round(x, y, r * 1.22, C(ring)); p.Jewel(x, y, r, C(cap)); p.Ring(x, y, r * .7, 3, C(0, 90)); };
            draw(); if (id >= 0 && id == lit) glow.Add(() => { p.Fog(x, y, r * 2.4, Halo); draw(); p.Ring(x, y, r + 8, 6, Hot); });
        }
        void Dpad(double x, double y, double r, int c) { p.Cross(x, y + 4, r * 1.04, C(0, 120)); p.Cross(x, y, r, C(c)); p.Round(x, y, r * .2, C(0, 70)); }
        static Color Halo { get { var c = Look.Now.Glow; return Color.FromArgb(230, c.R, c.G, c.B); } }
        static Color Hot { get { return Colors.White; } }

        const string Shock = "M 250,165 C 330,150 350,188 400,188 L 600,188 C 650,188 670,150 750,165 C 850,180 895,260 925,400 C 945,500 920,565 868,565 C 812,565 780,485 735,428 C 705,392 685,386 640,386 L 360,386 C 315,386 295,392 265,428 C 220,485 188,565 132,565 C 80,565 55,500 75,400 C 105,260 150,180 250,165 Z";
        protected override void OnRender(DrawingContext c)
        {
            d = c; p = new Brushwork(c); glow.Clear(); int k;
            switch (platform)
            {
                case "NES":
                    Body(Box(110, 170, 780, 320, 16), 0xC4C2BD, 0xE8E6E0); p.Plate(740, 220, 10, C(0x1C1C1F), 500, 350); foreach (var y in new[] { 262, 306, 446 }) p.Plate(230, 26, 6, C(0x8D8C90), 495, y);
                    Dpad(230, 350, 66, 0x39393F); p.Plate(230, 74, 10, C(0xC4C2BD), 495, 380); Pill(Select, 440, 384, 78, 26, 0x2A2A2E); Pill(Start, 550, 384, 78, 26, 0x2A2A2E); Word("SELECT", 440, 335, 18, C(0xE0301E)); Word("START", 550, 335, 18, C(0xE0301E));
                    foreach (var x in new[] { 682, 794 }) p.Plate(98, 98, 10, C(0xC4C2BD), x, 372); Ball(B, 682, 372, 40, 0xC81E14, "B"); Ball(A, 794, 372, 40, 0xC81E14, "A"); break;
                case "Super Nintendo":
                    Pill(L, 245, 144, 230, 48, 0x77738A, "L"); Pill(R, 755, 144, 230, 48, 0x77738A, "R");
                    Body("M 245,165 H 755 A 172,172 0 1 1 700,500 C 660,480 640,470 610,470 H 390 C 360,470 340,480 300,500 A 172,172 0 1 1 245,165 Z", 0xBDB9C6, 0xE6E3EC); p.Round(755, 335, 132, C(0x8E8A9C)); Dpad(245, 335, 72, 0x3A3844);
                    Pill(Select, 430, 360, 74, 24, 0x55515F, "", 0, -40); Pill(Start, 530, 360, 74, 24, 0x55515F, "", 0, -40); Ball(X, 755, 265, 36, 0x3C6BD8, "X"); Ball(A, 825, 335, 36, 0xD8342E, "A"); Ball(Y, 685, 335, 36, 0x2E9E52, "Y"); Ball(B, 755, 405, 36, 0xD9A81C, "B"); break;
                case "Sega Genesis":
                    Pill(Select, 800, 158, 120, 44, 0x3A3A40, "MODE");
                    Body("M 210,175 C 350,150 650,150 790,175 C 915,205 950,330 925,430 C 905,520 820,530 755,480 C 715,445 680,440 620,440 H 380 C 320,440 285,445 245,480 C 180,530 95,520 75,430 C 50,330 85,205 210,175 Z", 0x202024, 0x5A5A62); p.Round(235, 315, 104, C(0x111114)); Dpad(235, 315, 74, 0x4A4A52);
                    Pill(Start, 500, 232, 92, 32, 0x55555E, "START"); Word("MEGA  DRIVE", 500, 330, 24, C(0xD8242E)); k = 0; foreach (var o in new[] { Tuple.Create(Y, "A"), Tuple.Create(B, "B"), Tuple.Create(A, "C") }) { Ball(o.Item1, 655 + k * 90, 385 - k * 26, 36, 0x44444C, o.Item2); k++; }
                    k = 0; foreach (var o in new[] { Tuple.Create(L, "X"), Tuple.Create(X, "Y"), Tuple.Create(R, "Z") }) { Ball(o.Item1, 640 + k * 82, 292 - k * 24, 27, 0x3A3A62, o.Item2); k++; } break;
                case "Nintendo 64":
                    Pill(L, 215, 136, 190, 46, 0x77777C, "L"); Pill(R, 785, 136, 190, 46, 0x77777C, "R");
                    Body("M 175,180 C 300,140 700,140 825,180 C 935,220 945,350 920,470 C 905,555 830,555 812,475 C 795,410 760,385 700,382 C 630,380 600,400 590,450 L 568,545 C 555,592 445,592 432,545 L 410,450 C 400,400 370,380 300,382 C 240,385 205,410 188,475 C 170,555 95,555 80,470 C 55,350 65,220 175,180 Z", 0x9C9CA2, 0xD0D0D6);
                    Dpad(215, 275, 66, 0x45454B); Ball(Start, 500, 235, 25, 0xC8241C); Stick(-1, 500, 385, 40, 0x5A5A60, 0xB8B8BE); Pill(L2, 500, 510, 80, 46, 0x45454B, "Z"); Ball(Y, 625, 262, 31, 0x2FA84C, "B"); Ball(B, 688, 326, 31, 0x2F6BE0, "A");
                    foreach (var o in new[] { new Point(0, -44), new Point(44, 0), new Point(0, 44), new Point(-44, 0) }) Ball(-2, 805 + o.X, 262 + o.Y, 22, 0xE2B41C, "C", 0x4A3A00); if (lit == R2) glow.Add(() => { p.Fog(805, 262, 150, Halo); foreach (var o in new[] { new Point(0, -44), new Point(44, 0), new Point(0, 44), new Point(-44, 0) }) Ball(-2, 805 + o.X, 262 + o.Y, 22, 0xFFD640, "C", 0x4A3A00); p.Ring(805, 262, 82, 5, Hot); }); break;
                case "GameCube":
                    Pill(L2, 235, 140, 200, 56, 0x9A9AA4, "L"); Pill(R2, 765, 140, 200, 56, 0x9A9AA4, "R");
                    Body("M 235,170 C 330,160 380,190 420,195 H 580 C 620,190 670,160 765,170 C 880,185 925,290 930,400 C 935,500 905,560 860,558 C 810,555 800,490 770,445 C 745,415 715,420 690,450 C 665,485 600,490 575,450 C 555,418 445,418 425,450 C 400,490 335,485 310,450 C 285,420 255,415 230,445 C 200,490 190,555 140,558 C 95,560 65,500 70,400 C 75,290 120,185 235,170 Z", 0x5A4DB8, 0xA79CF0);
                    Pill(R, 790, 184, 130, 30, 0x3B3190, "Z"); Stick(-1, 235, 290, 50, 0x3B3190, 0xB9B9C2); Dpad(370, 402, 46, 0x9A9AA4); Stick(-1, 630, 402, 38, 0x3B3190, 0xE2B41C); Ball(Start, 500, 290, 19, 0xB9B9C2); Ball(A, 765, 295, 49, 0x1FA05A, "A"); Ball(B, 688, 345, 29, 0xC8241C, "B"); Pill(Y, 738, 226, 84, 34, 0xB9B9C2, "Y", 0x3A3A44, -14); Pill(X, 848, 280, 92, 38, 0xB9B9C2, "X", 0x3A3A44, 72); break;
                case "PSP":
                    Pill(L, 195, 130, 200, 42, 0x3A3A42, "L"); Pill(R, 805, 130, 200, 42, 0x3A3A42, "R"); Body(Box(45, 150, 910, 340, 165), 0x1B1B20, 0x6A6A76); p.Plate(500, 284, 8, C(0x07070A), 500, 304); p.Plate(480, 264, 4, C(0x16243A), 500, 304);
                    Dpad(150, 280, 56, 0x4A4A54); Stick(-1, 172, 402, 26, 0x101014, 0x55555F); Four(850, 285, 52, 26); Pill(Select, 640, 468, 60, 18, 0x55555F); Pill(Start, 720, 468, 60, 18, 0x55555F); break;
                case "PlayStation": case "PlayStation 2":
                    bool two = platform == "PlayStation 2"; int body = two ? 0x1C1C22 : 0xA9A9AE, rim = two ? 0x6A6A78 : 0xDADADF, key = two ? 0x3A3A42 : 0x77777D; Pill(L2, 235, 98, 150, 46, key, "L2"); Pill(R2, 765, 98, 150, 46, key, "R2"); Pill(L, 235, 146, 176, 40, key, "L1"); Pill(R, 765, 146, 176, 40, key, "R1"); Body(Shock, body, rim);
                    p.Round(235, 285, 96, C(0, two ? 90 : 40)); p.Round(765, 285, 96, C(0, two ? 90 : 40)); Dpad(235, 285, 64, two ? 0x4A4A54 : 0x3E3E44); Four(765, 285, 60, 30); Pill(Select, 440, 275, 58, 24, two ? 0x55555F : 0x3E3E44, "", 0, 0, 4); Pill(Start, 560, 275, 58, 24, two ? 0x55555F : 0x3E3E44, "", 0, 0, 4); Word("SELECT", 440, 244, 15, C(two ? 0xB0B0BC : 0x3E3E44)); Word("START", 560, 244, 15, C(two ? 0xB0B0BC : 0x3E3E44));
                    Stick(L3, 380, 392, 50, two ? 0x0C0C10 : 0x77777D, two ? 0x3A3A42 : 0x55555B); Stick(R3, 620, 392, 50, two ? 0x0C0C10 : 0x77777D, two ? 0x3A3A42 : 0x55555B); break;
                case "Xbox":
                    Pill(L2, 235, 130, 170, 54, 0x3A3A40, "L"); Pill(R2, 765, 130, 170, 54, 0x3A3A40, "R");
                    Body("M 240,155 C 340,140 370,180 420,182 H 580 C 630,180 660,140 760,155 C 870,175 915,280 935,410 C 950,510 915,565 862,560 C 805,555 780,490 740,460 C 700,435 660,470 600,470 H 400 C 340,470 300,435 260,460 C 220,490 195,555 138,560 C 85,565 50,510 65,410 C 85,280 130,175 240,155 Z", 0x202024, 0x5F6A58);
                    p.Jewel(500, 270, 62, C(0x6CB01A)); p.Shape(2, 500, 270, 34, C(0x16240A), 13); Stick(L3, 230, 270, 50, 0x0C0C0F, 0x44444C); Dpad(375, 385, 52, 0x4A4A52); Stick(R3, 625, 385, 48, 0x0C0C0F, 0x44444C); Pill(Select, 128, 372, 46, 22, 0x66666F, "", 0, -50); Pill(Start, 168, 412, 46, 22, 0x66666F, "", 0, -50);
                    Ball(X, 765, 212, 32, 0xD9A81C, "Y"); Ball(A, 825, 270, 32, 0xC8241C, "B"); Ball(Y, 705, 270, 32, 0x2F6BE0, "X"); Ball(B, 765, 328, 32, 0x2FA84C, "A"); Ball(R, 872, 352, 18, 0x101013); Ball(L, 838, 398, 18, 0xE4E4E8); break;
            }
            foreach (var g in glow.ToArray()) g(); d = null; p = null;
        }
        void Four(double x, double y, double far, double r) { Ball(X, x, y - far, r, 0x2A2A32, "", 0x46C8A8, 0); Ball(A, x + far, y, r, 0x2A2A32, "", 0xF0705E, 1); Ball(B, x, y + far, r, 0x2A2A32, "", 0x8FB0FF, 2); Ball(Y, x - far, y, r, 0x2A2A32, "", 0xE88CC4, 3); }
    }
}
