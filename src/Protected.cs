using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Lounge
{
    // European PlayStation discs with LibCrypt, a copy protection that hides a key where an ordinary image does not look. The core wants it as a small .sbi file beside the image, made from the player's own disc.
    static class Protected
    {
        // The discs SwanStation knows to be protected.
        static readonly Dictionary<string, string> discs = new Dictionary<string, string> {
            { "SCED", "01979" },
            { "SCES", "00311 01431 01444 01492 01493 01494 01495 01516 01517 01518 01519 01564 01695 01700 01701 01702 01703 01704 01763 01882 01909 01979 02004 02005 02006 02007 02028 02029 02030 02031 02080 02104 02105 02181 02182 02184 02185 02222 02264 02290 02365 02366 02367 02368 02369 02430 02431 02432 02433 02487 02488 02489 02490 02491 02544 02545 02546 02834 02835 12080 22080 32080" },
            { "SLES", "00017 00995 01041 01226 01241 01301 01362 01545 01715 01733 01906 01907 01943 02024 02025 02026 02027 02061 02071 02080 02081 02082 02083 02084 02086 02112 02113 02118 02207 02208 02209 02210 02211 02292 02293 02328 02329 02330 02354 02355 02395 02396 02402 02529 02530 02531 02532 02533 02538 02558 02559 02560 02561 02562 02563 02572 02573 02681 02688 02689 02698 02700 02704 02705 02706 02707 02708 02722 02723 02724 02733 02754 02755 02756 02763 02766 02767 02768 02769 02824 02830 02831 02839 02857 02858 02859 02860 02861 02862 02965 02966 02967 02968 02969 02975 02976 02977 02978 02979 03061 03062 03189 03190 03191 03241 03242 03243 03244 03245 03324 03489 03519 03520 03521 03522 03523 03530 03603 03604 03605 03606 03607 03626 03648 12080 12081 12082 12083 12084 12328 12329 12330 12558 12559 12560 12561 12562 12965 12966 12967 12968 12969 22080 22081 22082 22083 22084 22328 22329 22330 22965 22966 22967 22968 22969 32080 32081 32082 32083 32084 32965 32966 32967 32968 32969" } };
        static readonly HashSet<string> all = new HashSet<string>(discs.SelectMany(d => d.Value.Split(' ').Select(n => d.Key + "-" + n)));
        static readonly string[] plain = { ".cue", ".bin", ".img", ".iso" };        // other kinds of image can hold the key themselves
        // The discs of a game that need such a file, whether it is there or not.
        public static List<string> Discs(Game g)
        {
            if (g == null || g.Rom == null || g.Platform != "PlayStation" || !Player.Can(g)) return new List<string>();
            return Bring.Discs(g.Rom).Where(d => plain.Contains(Path.GetExtension(d).ToLowerInvariant()) && File.Exists(d) && all.Contains(Disc.Read(d).Serial ?? "")).ToList();
        }
        public static string Key(string disc) { return Path.ChangeExtension(disc, ".sbi"); }
        public static bool Has(string disc) { return File.Exists(Key(disc)); }
        public static bool Missing(Game g) { return Discs(g).Any(d => !Has(d)); }
        // Copies the file beside the disc under the disc's name. Returns what is wrong with it, or null.
        public static string Add(string disc, string from)
        {
            var f = new FileInfo(from); if (f.Length < 18 || f.Length > 65536) return "That is not a protection file"; var b = File.ReadAllBytes(from); if (b[0] != 'S' || b[1] != 'B' || b[2] != 'I' || b[3] != 0) return "That is not a protection file";
            string to = Key(disc); if (!Path.GetFullPath(from).Equals(Path.GetFullPath(to), StringComparison.OrdinalIgnoreCase)) File.WriteAllBytes(to, b); return null;
        }
    }

    partial class MainWindow
    {
        void ProtectMenu(Game g)
        {
            menu.Show("Protection file", "This European disc is copy protected, and its image lacks a small part the game checks. Choose the .sbi file made from your own disc; Lounge puts a copy beside the image.", () =>
            {
                var l = Protected.Discs(g); return l.Select((d, i) => I(l.Count == 1 ? Protected.Has(d) ? "Choose another file" : "Choose the file" : "Disc " + (i + 1), () => Browse("Pick the .sbi file", null, f => f.EndsWith(".sbi", StringComparison.OrdinalIgnoreCase), f => ProtectWith(g, d, f)), Protected.Has(d) ? "In place" : "Missing", true)).ToList();
            });
        }
        void ProtectWith(Game g, string disc, string from)
        {
            string e; try { e = Protected.Add(disc, from); } catch (Exception x) { if (!(x is IOException || x is UnauthorizedAccessException)) throw; Store.Log("Protection file: " + x.Message); e = "It could not be copied: " + x.Message; }
            if (e != null) { Toast(e); return; } menu.CloseAll(); if (Protected.Missing(g)) ProtectMenu(g); else Toast(g.Title + " can start now");
        }
    }
}
