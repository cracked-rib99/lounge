using System; using System.Collections.Generic; using System.Linq;

namespace Lounge
{
    // The dead zone of the sticks: how far a stick may stray from its middle before a game hears of it, in percent.
    // Lounge has one for every console. On top of it comes that of the core: its own option, or, where it has none, one Lounge applies for it.
    static class Slack
    {
        public const int Usual = 15; static readonly int[] steps = { 0, 5, 10, 15, 20, 25, 30 };
        class Way { public string[] Keys; public Func<int, string> Form; }
        static readonly Dictionary<string, Way> own = new Dictionary<string, Way> {
            { "pcsx2", new Way { Keys = new[] { "pcsx2_axis_deadzone1", "pcsx2_axis_deadzone2" }, Form = n => n + "%" } },
            { "xemu", new Way { Keys = new[] { "xemu_deadzone_p1", "xemu_deadzone_p2" }, Form = n => n.ToString() } },
            { "mupen64plus_next", new Way { Keys = new[] { "mupen64plus-astick-deadzone" }, Form = n => n.ToString() } },
            { "ppsspp", new Way { Keys = new[] { "ppsspp_analog_deadzone" }, Form = n => n == 0 ? "0.0" : "0." + n.ToString("00") } } };

        static int Next(int now, int by) { int at = by > 0 ? Array.FindIndex(steps, s => s > now) : Array.FindLastIndex(steps, s => s < now); return at >= 0 ? steps[at] : by > 0 ? steps[0] : steps[steps.Length - 1]; }
        static int Within(int n) { return Math.Max(0, Math.Min(50, n)); }

        public static int All { get { return Within(Store.Settings.StickSlack); } }
        public static string Say() { return All + "%"; }
        public static void Turn(int by = 1) { Store.Settings.StickSlack = Next(All, by); Store.SaveSettings(); Player.Relook(); }

        public static IEnumerable<Player.Unit> Units { get { return Player.Kinds.Select(k => Player.Units.FirstOrDefault(u => u.File == k.File && u.Stick)).Where(u => u != null && Cores.Here(u)); } }
        public static string Title(Player.Unit u) { return string.Join(", ", Player.Units.Where(x => x.File == u.File && x.Stick).Select(x => x.Platform)) + " (" + u.Name + ")"; }
        static Core.Choice Made(string key, Way w) { return new Core.Choice { Key = key, Text = "Stick dead zone", Values = w == null ? steps.Select(n => n.ToString()).ToArray() : Enumerable.Range(0, 51).Select(w.Form).ToArray() }; }
        static Core.Choice[] Choices(Player.Unit u) { Way w; return own.TryGetValue(u.File, out w) ? w.Keys.Select(k => Made(k, w)).ToArray() : new[] { Made("lounge_slack_" + u.File, null) }; }
        // PPSSPP counts in hundredths, the others in percent. A core that was never told otherwise starts with none.
        static int Read(string v) { double d; if (v == null || !double.TryParse(v.TrimEnd('%'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d)) return 0; return Within((int)Math.Round(v.Contains(".") ? d * 100 : d)); }
        public static string Say(Player.Unit u)
        {
            var l = Choices(u).Select(c => Read(Player.Value(c.Key))).Distinct().ToArray(); return string.Join(" and ", l.Select(n => n + "%")) + (Choices(u).Any(c => Player.Special(c)) ? "  (this game)" : "");      // the two players may differ, set in the core's own list
        }
        public static void Turn(Player.Unit u, int by = 1)
        {
            var all = Choices(u); int n = Next(Read(Player.Value(all[0].Key)), by); Way w; own.TryGetValue(u.File, out w); foreach (var c in all) Player.Put(c, w == null ? n.ToString() : w.Form(n)); Player.Relook();
        }
        // What Lounge itself takes away for a core without an option.
        public static int Extra(Player.Unit u, Game g) { return own.ContainsKey(u.File) ? 0 : Read(Player.Value("lounge_slack_" + u.File, g)); }
        public static void Reset() { Store.Settings.StickSlack = Usual; foreach (var u in Player.Units.Where(x => x.Stick)) foreach (var c in Choices(u)) Store.Settings.CoreOptions.Remove(c.Key); Store.SaveSettings(); Player.Relook(); }

        // A stick with the slack of Lounge and then that of the core taken out of its middle; what is left runs smoothly from nothing to all the way. Up is negative for a core.
        public static void Round(int x, int y, int first, int then, out int a, out int b)
        {
            double far = Math.Sqrt((double)x * x + (double)y * y), f = Math.Min(1, Cut(Cut(far / 32767, first), then)); if (far == 0 || f <= 0) { a = b = 0; return; }
            double k = f * 32767 / far; a = (int)Math.Max(-32767, Math.Min(32767, x * k)); b = (int)Math.Max(-32767, Math.Min(32767, -y * k));
        }
        static double Cut(double f, int percent) { double r = percent / 100.0; return Math.Max(0, (f - r) / (1 - r)); }
    }
}
