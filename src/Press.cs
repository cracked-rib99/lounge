using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Lounge
{
    // Prints pictures (box labels, backdrops) on a thread of its own. Windows draws these without the graphics card, which takes longer than one frame of the screen.
    // What is printed may only use brushes made for it: those of Ui belong to the window.
    static class Press
    {
        public static volatile bool Working; static Dispatcher worker; static readonly object gate = new object();
        static Dispatcher Worker()
        {
            lock (gate)
            {
                if (worker != null) return worker; var up = new ManualResetEventSlim(); var t = new Thread(() => { worker = Dispatcher.CurrentDispatcher; up.Set(); Dispatcher.Run(); }) { IsBackground = true, Name = "press", Priority = ThreadPriority.BelowNormal }; t.SetApartmentState(ApartmentState.STA); t.Start(); up.Wait(); return worker;
            }
        }
        // Null when it is no longer wanted by the time its turn comes, or went wrong.
        public static Task<T> Run<T>(Func<T> make, Func<bool> wanted = null) where T : class
        {
            Made(); if (Ui.NoAnim) return Task.FromResult(make());        // tests wait for everything
            return Worker().InvokeAsync(() => { if (wanted != null && !wanted()) return null; Working = true; try { return make(); } catch (Exception e) { Store.Log("Print: " + e.GetType().Name + ": " + e.Message); return null; } finally { Working = false; } }).Task;
        }

        // The last labels, so going back to a game shows its box at once.
        static readonly Dictionary<string, BitmapSource[]> labels = new Dictionary<string, BitmapSource[]>(); static readonly Queue<string> order = new Queue<string>();
        public static BitmapSource[] Kept(string key) { BitmapSource[] b; return labels.TryGetValue(key, out b) ? b : null; }
        public static void Keep(string key, BitmapSource[] b) { if (!labels.ContainsKey(key)) order.Enqueue(key); labels[key] = b; if (order.Count > 16) labels.Remove(order.Dequeue()); }
        public static void Forget() { labels.Clear(); order.Clear(); }

        // Dropped pictures stay in memory until .NET tidies up, which it hardly ever does here, as it does not see how large they are. So it is asked to, once nothing has been printed for a while.
        static DispatcherTimer tidy; public static void Made() { if (tidy == null) { tidy = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) }; tidy.Tick += (s, e) => { tidy.Stop(); Task.Run(() => Clean()); }; } tidy.Stop(); tidy.Start(); }
        public static void Clean() { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
    }

    // After a frame in which nothing changed, WPF loses step with the screen and misses the next one. So while anything moves, a dot nobody can see moves in every frame.
    static class Pulse
    {
        static readonly TranslateTransform move = new TranslateTransform(); static int needed; static bool odd; static TimeSpan last, late; static int row;
        public static readonly System.Windows.Shapes.Rectangle Dot = new System.Windows.Shapes.Rectangle { Width = 2, Height = 2, Fill = Brushes.Black, Opacity = .01, IsHitTestVisible = false, HorizontalAlignment = System.Windows.HorizontalAlignment.Left, VerticalAlignment = System.Windows.VerticalAlignment.Top, RenderTransform = move };
        public static void Need(int by) { bool was = needed > 0; needed += by; if (needed > 0 == was) return; if (was) CompositionTarget.Rendering -= Tick; else CompositionTarget.Rendering += Tick; }
        static void Tick(object o, EventArgs e) { odd = !odd; move.X = odd ? 1 : 0; var now = ((RenderingEventArgs)e).RenderingTime; if ((now - last).TotalMilliseconds > 12) { row = (now - late).TotalMilliseconds < 40 ? row + 1 : 0; late = now; if (row > 2) Display.Pacer.Hurry(); } last = now; }      // several late ones in a row
    }

    // Moves things evenly: in step with the screen. A timer of Windows only comes every 47 ms or so.
    class Beat
    {
        readonly Action<double> step; bool on; TimeSpan last; public double Gap; public Beat(double rate, Action<double> step) { this.step = step; Gap = .93 / rate; }      // rate: steps a second at most
        public bool Calm; DispatcherTimer slow;      // Calm: beside a running game, where drawing in every frame of the screen would take power from it
        public void Start()
        {
            if (on) return; on = true; last = TimeSpan.Zero;
            if (Calm) { if (slow == null) { slow = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) }; var w = Stopwatch.StartNew(); slow.Tick += (s, e) => { double dt = Math.Min(.1, w.Elapsed.TotalSeconds); w.Restart(); step(dt); }; } slow.Start(); return; }
            Pulse.Need(1); CompositionTarget.Rendering += Tick;
        }
        public void Stop() { if (!on) return; on = false; if (Calm) { slow.Stop(); return; } Pulse.Need(-1); CompositionTarget.Rendering -= Tick; }
        void Tick(object o, EventArgs e) { var now = ((RenderingEventArgs)e).RenderingTime; double dt = (now - last).TotalSeconds; if (last != TimeSpan.Zero && dt < Gap) return; bool first = last == TimeSpan.Zero; last = now; step(first ? 0 : Math.Min(.1, dt)); }
    }
}
