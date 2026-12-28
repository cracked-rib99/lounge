using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Lounge
{
    // Records for a while how evenly the menus reach the screen, and what Lounge was doing whenever a picture came late. For finding the cause of stutter.
    // In the second half it also asks Windows when the screen really changed. Only the times are read, never the picture.
    static class Frames
    {
        class One { public double At, Gap, Busy, Longest, SinceAct; public string Op, Where, Act; public int Gc, Gc2, Images; public bool Print; }
        [StructLayout(LayoutKind.Sequential)] struct Info { public long Present, Mouse; public int Frames, A, B, C, D, E, F, G; }
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        [DllImport("dwmapi.dll")] static extern int DwmGetCompositionTimingInfo(IntPtr w, byte[] info);
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32.dll")] static extern int GetCurrentThreadId();
        [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(IntPtr adapter, int type, IntPtr sw, int flags, IntPtr levels, int n, int sdk, out IntPtr device, out int level, out IntPtr context);
        delegate int Query(IntPtr o, ref Guid id, out IntPtr r); delegate int Get(IntPtr o, out IntPtr r); delegate int GetN(IntPtr o, int i, out IntPtr r); delegate int Dup(IntPtr o, IntPtr device, out IntPtr r); delegate int Next(IntPtr o, int ms, out Info i, out IntPtr picture); delegate int Done(IntPtr o);

        public static bool On { get; private set; }
        static string act = "nothing yet"; static double actAt; static readonly Stopwatch clock = Stopwatch.StartNew();
        public static void Did(Act a) { act = a.ToString(); actAt = clock.Elapsed.TotalMilliseconds; }

        // Returns a short result; the details are in the file.
        public static async Task<string> Record(Window w, int seconds, Func<string> where, bool screen, string file, Func<int> paced)
        {
            if (On) return null; On = true; var d = w.Dispatcher; var all = new List<One>(20000); double last = -1, busy = 0, longest = 0; string op = ""; int depth = 0, gc = GC.CollectionCount(0), gc2 = GC.CollectionCount(2); var running = new Stopwatch();
            var name = typeof(DispatcherOperation).GetProperty("Name", BindingFlags.NonPublic | BindingFlags.Instance); double began = clock.Elapsed.TotalMilliseconds; TimeSpan shown = TimeSpan.Zero;
            DispatcherHookEventHandler start = (s, e) => { if (depth++ == 0) running.Restart(); }, end = (s, e) => { if (depth == 0 || --depth > 0) return; double t = running.Elapsed.TotalMilliseconds; busy += t; if (t > longest) { longest = t; op = name == null ? "?" : (string)name.GetValue(e.Operation, null); } };
            EventHandler frame = (s, e) =>
            {
                var r = ((RenderingEventArgs)e).RenderingTime; if (r == shown) return; double now = clock.Elapsed.TotalMilliseconds, gap = (r - shown).TotalMilliseconds; bool first = shown == TimeSpan.Zero; shown = r; last = now; int g = GC.CollectionCount(0), g2 = GC.CollectionCount(2);
                if (!first) all.Add(new One { At = now - began, Gap = gap, Busy = busy, Longest = longest, Op = op, Where = where(), Act = act, SinceAct = now - actAt, Gc = g - gc, Gc2 = g2 - gc2, Images = Images.Pending, Print = Press.Working }); busy = longest = 0; op = ""; gc = g; gc2 = g2;
            };
            var time = new byte[400]; BitConverter.GetBytes(292).CopyTo(time, 0); int asked = DwmGetCompositionTimingInfo(IntPtr.Zero, time); double hz = asked == 0 && BitConverter.ToInt32(time, 8) > 0 ? BitConverter.ToInt32(time, 4) / (double)BitConverter.ToInt32(time, 8) : 0; if (hz < 20) hz = 60; double one = 1000 / hz;
            bool stop = false; var beats = new List<double>(); var beat = new Thread(() => { double was = clock.Elapsed.TotalMilliseconds; while (!stop) { if (DwmFlush() != 0) { Thread.Sleep(8); continue; } double n = clock.Elapsed.TotalMilliseconds; lock (beats) beats.Add(n - was); was = n; } }) { IsBackground = true }; beat.Start();
            var before = Used(); long i0, k0, u0, i1, k1, u1; GetSystemTimes(out i0, out k0, out u0); var threads = Threads(); int paces = paced(); int me = GetCurrentThreadId(); d.Hooks.OperationStarted += start; d.Hooks.OperationCompleted += end; CompositionTarget.Rendering += frame;
            List<double> real = null; string trouble = null; double half = seconds * 500;
            Func<double, int> lost = g => Math.Max(0, (int)Math.Round(g / one) - 1);
            Func<string> text = () =>
            {
                GetSystemTimes(out i1, out k1, out u1); double span = clock.Elapsed.TotalMilliseconds - began; var after = Used(); var later = Threads();

                var b = new StringBuilder(); Action<string> line = s => b.AppendLine(s); var m = PresentationSource.FromVisual(w).CompositionTarget.TransformToDevice;
                line("Lounge frame recording, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ", " + (span / 1000).ToString("0") + " s");
                line("Screen " + hz.ToString("0.##") + " Hz, scale " + m.M11.ToString("0.##") + ", window " + (w.ActualWidth * m.M11).ToString("0") + " x " + (w.ActualHeight * m.M22).ToString("0") + ", drawing level " + (RenderCapability.Tier >> 16) + (HwndTarget(w) ? "" : ", drawn without the graphics card"));
                line("Processor: whole PC " + (100 - 100.0 * (i1 - i0) / Math.Max(1, k1 - k0 + u1 - u0)).ToString("0") + "% of " + Environment.ProcessorCount + " cores"); line("Busiest programs, in % of one core: " + string.Join(", ", after.Where(x => before.ContainsKey(x.Key)).Select(x => new { x.Value.Item1, P = (x.Value.Item2 - before[x.Key].Item2) / span * 100 }).GroupBy(x => x.Item1).Select(g => new { g.Key, P = g.Sum(x => x.P) }).OrderByDescending(x => x.P).Take(8).Select(x => x.Key + " " + x.P.ToString("0"))));
                line("Lounge's threads, in % of one core: " + string.Join(", ", later.Where(x => threads.ContainsKey(x.Key)).Select(x => new { x.Key, P = (x.Value - threads[x.Key]) / span * 100 }).OrderByDescending(x => x.P).Take(6).Select(x => (x.Key == me ? "menu" : "#" + x.Key) + " " + x.P.ToString("0")))); line("");
                line("Pacing picture shown " + ((paced() - paces) / span * 1000).ToString("0") + " times a second"); line("");
                var parts = new List<Tuple<string, IEnumerable<One>>> { Tuple.Create("All", (IEnumerable<One>)all), Tuple.Create("First half", all.Where(x => x.At < half)), Tuple.Create("Second half", all.Where(x => x.At >= half)), Tuple.Create("Within 0.7 s of a press", all.Where(x => x.SinceAct < 700)), Tuple.Create("At rest", all.Where(x => x.SinceAct >= 700)) }; foreach (var g in all.GroupBy(x => x.Where)) parts.Add(Tuple.Create("On " + g.Key, (IEnumerable<One>)g));
                foreach (var p in parts) { var l = p.Item2.ToList(); if (l.Count == 0) continue; int miss = l.Sum(x => lost(x.Gap)); line(p.Item1.PadRight(26) + (1000 / l.Average(x => x.Gap)).ToString("0").PadLeft(4) + " a second, missed " + miss + " of " + (l.Count + miss) + " refreshes, longest " + l.Max(x => x.Gap).ToString("0") + " ms; menu thread busy " + l.Average(x => x.Busy).ToString("0.0") + " ms a frame"); }
                Action<string, List<double>> pace = (s, l) => { if (l.Count < 2) return; int miss = l.Sum(lost); line(s.PadRight(26) + (1000 / l.Average()).ToString("0").PadLeft(4) + " a second, missed " + miss + ", longest " + l.Max().ToString("0") + " ms; gaps in refreshes: " + string.Join(" ", l.GroupBy(x => lost(x) + 1).OrderBy(g => g.Key).Take(12).Select(g => g.Key + "x" + g.Count()))); };
                lock (beats) pace("Windows drew the desktop", beats.Skip(2).ToList()); if (real != null) pace("The screen changed", real); else line("The screen changed          not measured" + (trouble == null ? "" : ": " + trouble)); pace("Lounge's frames", all.Select(x => x.Gap).ToList());
                var late = all.Where(x => lost(x.Gap) > 0).ToList(); line(""); line("Late frames: " + late.Count + ". Menu thread busy over 7 ms in " + late.Count(x => x.Busy > 7) + ", under 3 ms in " + late.Count(x => x.Busy < 3) + ", memory tidied in " + late.Count(x => x.Gc > 0) + " (fully in " + late.Count(x => x.Gc2 > 0) + "), printing during " + late.Count(x => x.Print) + ", covers loading during " + late.Count(x => x.Images > 0)); line("");
                line("   time s  gap ms  busy  longest  where          after            work"); foreach (var x in late.Take(1500)) line((x.At / 1000).ToString("0.000").PadLeft(9) + x.Gap.ToString("0.0").PadLeft(8) + x.Busy.ToString("0.0").PadLeft(6) + x.Longest.ToString("0.0").PadLeft(9) + "  " + x.Where.PadRight(14) + " " + (x.Act + " " + (x.SinceAct > 9999 ? "long ago" : "+" + x.SinceAct.ToString("0"))).PadRight(16) + " " + (x.Longest < 1 ? "" : x.Op) + (x.Gc2 > 0 ? " [tidy 2]" : x.Gc > 0 ? " [tidy]" : "") + (x.Print ? " [print]" : "") + (x.Images > 0 ? " [covers]" : ""));
                return b.ToString();
            };
            // Closing Lounge early keeps what there is.
            bool cut = false; System.ComponentModel.CancelEventHandler close = (s, e) => { if (e.Cancel || cut || all.Count == 0) return; cut = true; try { File.WriteAllText(file, text()); Store.Log("Recording: Lounge was closed early, saved what there was"); } catch (Exception x) { Store.Log("Recording: " + x.Message); } }; w.Closing += close; Store.Log("Recording: started");
            try { await Task.Delay((int)half); if (screen) { try { real = await Task.Run(() => Watch((int)half)); } catch (Exception e) { trouble = e.Message; } } double left = seconds * 1000 - (clock.Elapsed.TotalMilliseconds - began); if (left > 0) await Task.Delay((int)left); }
            finally { CompositionTarget.Rendering -= frame; d.Hooks.OperationStarted -= start; d.Hooks.OperationCompleted -= end; stop = true; On = false; w.Closing -= close; }
            if (cut) return null;
            string done = text(); await Task.Run(() => File.WriteAllText(file, done)); Store.Log("Recording: saved"); int n0 = all.Sum(x => lost(x.Gap)); return all.Count == 0 ? "Nothing was drawn" : "Saved. " + (100.0 * n0 / (n0 + all.Count)).ToString("0") + "% of frames came late";
        }
        static bool HwndTarget(Window w) { var s = PresentationSource.FromVisual(w) as HwndSource; return s == null || s.CompositionTarget.RenderMode != RenderMode.SoftwareOnly; }
        static Dictionary<int, Tuple<string, double>> Used() { var r = new Dictionary<int, Tuple<string, double>>(); foreach (var p in Process.GetProcesses()) using (p) try { if (p.Id > 4) r[p.Id] = Tuple.Create(p.ProcessName, p.TotalProcessorTime.TotalMilliseconds); } catch (Exception) { } return r; }
        static Dictionary<int, double> Threads() { var r = new Dictionary<int, double>(); using (var p = Process.GetCurrentProcess()) foreach (ProcessThread t in p.Threads) try { r[t.Id] = t.TotalProcessorTime.TotalMilliseconds; } catch (Exception) { } return r; }

        // When the picture on the screen changed, as Windows tells programs that record it.
        static List<double> Watch(int ms)
        {
            IntPtr device = IntPtr.Zero, context = IntPtr.Zero, dxgi = IntPtr.Zero, adapter = IntPtr.Zero, output = IntPtr.Zero, output1 = IntPtr.Zero, copy = IntPtr.Zero; int level; var l = new List<double>(); Action<int, string> ok = (r, s) => { if (r < 0) throw new COMException(s + " 0x" + r.ToString("X"), r); };
            try
            {
                ok(D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7, out device, out level, out context), "device"); var id = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c"); ok(Display.V<Query>(device, 0)(device, ref id, out dxgi), "dxgi"); ok(Display.V<Get>(dxgi, 7)(dxgi, out adapter), "adapter"); ok(Display.V<GetN>(adapter, 7)(adapter, 0, out output), "output");
                id = new Guid("00cddea8-939b-4b83-a340-a685226666cc"); ok(Display.V<Query>(output, 0)(output, ref id, out output1), "output1"); ok(Display.V<Dup>(output1, 22)(output1, device, out copy), "times of the screen");
                var next = Display.V<Next>(copy, 8); var done = Display.V<Done>(copy, 14); long was = 0; var t = Stopwatch.StartNew();
                while (t.ElapsedMilliseconds < ms) { Info i; IntPtr p; int r = next(copy, 200, out i, out p); if (r == unchecked((int)0x887A0027)) continue; ok(r, "next"); Display.Free(ref p); done(copy); if (i.Present == 0) continue; if (was != 0) l.Add((i.Present - was) * 1000.0 / Stopwatch.Frequency); was = i.Present; }
                return l;
            }
            finally { Display.Free(ref copy); Display.Free(ref output1); Display.Free(ref output); Display.Free(ref adapter); Display.Free(ref dxgi); Display.Free(ref context); Display.Free(ref device); }
        }
    }
}
