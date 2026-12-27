using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Lounge
{
    // The background: a late autumn night. Nothing is a recording of a finished tune. A small bank of samples is made once,
    // then played by a mixer the way the PS2's sound chip did it: many voices, each with its own pitch, envelope, place and
    // share of the echo, picked as it goes. It never repeats, and it stops completely while another program is in use.
    public static class Night
    {
        const int Rate = 48000, Block = 256, Frames = 2048, Buffers = 5;
        public static readonly string[] Levels = { "Off", "Quiet", "Medium", "Loud" };
        static readonly double[] Loudness = { 0, .55, 1.1, 2 };

        static volatile bool wanted; static Thread thread; static readonly AutoResetEvent wake = new AutoResetEvent(false);
        static double Target { get { return wanted ? Loudness[Math.Max(0, Math.Min(3, Store.Settings.Ambience))] : 0; } }
        // Fades in or out. The first call that turns it on makes the samples, away from the UI thread.
        public static void Play(bool on)
        {
            wanted = on && !Sound.Mute; if (Target > 0 && thread == null) { thread = new Thread(Run) { IsBackground = true, Name = "night", Priority = ThreadPriority.AboveNormal }; thread.Start(); }
            wake.Set();
        }

        // ---- the way out: Windows' plain wave device, fed a few short buffers ahead
        [StructLayout(LayoutKind.Sequential, Pack = 2)] struct Format { public short Tag, Channels; public int Rate, Bytes; public short Align, Bits, Extra; }
        [StructLayout(LayoutKind.Sequential)] struct Header { public IntPtr Data; public int Length, Recorded; public IntPtr User; public int Flags, Loops; public IntPtr Next, Reserved; }
        [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr h, IntPtr device, ref Format f, IntPtr callback, IntPtr arg, int flags);
        [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr h, IntPtr header, int size);
        [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr h, IntPtr header, int size);
        [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr h, IntPtr header, int size);
        [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr h);

        public static long Played;                             // buffers handed to the device, for tests
        static void Run()
        {
            Mixer m = null; bool told = false;
            while (true)
            {
                if (Target <= 0) { wake.WaitOne(); continue; }
                try { if (m == null) m = new Mixer(Environment.TickCount); if (!Stream(m) && !told) { told = true; Store.Log("Night sounds: no sound device"); } }
                catch (Exception e) { Store.Log("Night sounds: " + e); return; }
                if (Target > 0) wake.WaitOne(3000);              // the device went away: try again shortly
            }
        }
        // Plays until faded out. False when the device cannot be opened.
        static bool Stream(Mixer m)
        {
            var f = new Format { Tag = 1, Channels = 2, Rate = Rate, Bytes = Rate * 4, Align = 4, Bits = 16 }; IntPtr dev; int size = Marshal.SizeOf(typeof(Header)), at = (int)Marshal.OffsetOf(typeof(Header), "Flags");
            using (var done = new AutoResetEvent(false))
            {
                if (waveOutOpen(out dev, new IntPtr(-1), ref f, done.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, 0x50000) != 0) return false;
                var heads = new IntPtr[Buffers]; var data = new IntPtr[Buffers]; var pcm = new short[Frames * 2];
                try
                {
                    for (int i = 0; i < Buffers; i++)
                    {
                        data[i] = Marshal.AllocHGlobal(Frames * 4); heads[i] = Marshal.AllocHGlobal(size); Marshal.StructureToPtr(new Header { Data = data[i], Length = Frames * 4 }, heads[i], false);
                        waveOutPrepareHeader(dev, heads[i], size); Marshal.WriteInt32(heads[i], at, Marshal.ReadInt32(heads[i], at) | 1);
                    }
                    for (int n = 0, late = 0; ; n = (n + 1) % Buffers)
                    {
                        while ((Marshal.ReadInt32(heads[n], at) & 1) == 0) if (done.WaitOne(500)) late = 0; else if (++late > 4) return true;       // nothing played for two seconds: unplugged
                        if (Target <= 0 && m.Silent) return true;
                        m.Fill(pcm, Frames, Target); Marshal.Copy(pcm, 0, data[n], pcm.Length); if (waveOutWrite(dev, heads[n], size) != 0) return true; Played++;
                    }
                }
                finally
                {
                    waveOutReset(dev); for (int i = 0; i < Buffers; i++) { if (heads[i] != IntPtr.Zero) waveOutUnprepareHeader(dev, heads[i], size); }
                    waveOutClose(dev); for (int i = 0; i < Buffers; i++) { Marshal.FreeHGlobal(heads[i]); Marshal.FreeHGlobal(data[i]); }
                }
            }
        }
        // Tests: the same mix, written to a file instead.
        public static string Save(string file, int seconds, int seed)
        {
            var t = System.Diagnostics.Stopwatch.StartNew(); var m = new Mixer(seed); long made = t.ElapsedMilliseconds; int n = seconds * Rate / Frames; var pcm = new short[Frames * 2];
            using (var w = new BinaryWriter(File.Create(file)))
            {
                int bytes = n * Frames * 4; w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16); w.Write((short)1); w.Write((short)2); w.Write(Rate); w.Write(Rate * 4); w.Write((short)4); w.Write((short)16); w.Write(Encoding.ASCII.GetBytes("data")); w.Write(bytes);
                for (int i = 0; i < n; i++) { m.Fill(pcm, Frames, Loudness[2]); foreach (var s in pcm) w.Write(s); }
            }
            return "night: samples made in " + made + " ms, " + seconds + " s mixed in " + (t.ElapsedMilliseconds - made) + " ms, most voices " + m.Most;
        }

        // ---- the sample bank
        class Sample { public float[] Data; public double Root = 1, Rate = 24000; public bool Loop; }
        static class Bank
        {
            const int R = 24000; const double Tau = 2 * Math.PI;
            public static Dictionary<string, Sample> Make()
            {
                var jobs = new Dictionary<string, Func<Sample>> { { "pad", () => Chord(false) }, { "voices", () => Chord(true) }, { "wind", Wind }, { "howl", Howl }, { "leaves", Leaves }, { "bell", Bell }, { "breath", Breath }, { "owl", Owl }, { "cricket", Cricket } };
                var made = jobs.Values.AsParallel().AsOrdered().WithDegreeOfParallelism(Math.Max(1, Math.Min(4, Environment.ProcessorCount / 2))).Select(j => j()).ToList(); return jobs.Keys.Select((k, i) => new { k, i }).ToDictionary(x => x.k, x => made[x.i]);
            }
            static float[] Even(float[] d, double peak) { float top = 1e-9f; foreach (var v in d) top = Math.Max(top, Math.Abs(v)); float k = (float)(peak / top); for (int i = 0; i < d.Length; i++) d[i] *= k; return d; }
            // Each overtone is smeared over many close pitches that all fit the loop exactly: wide, slowly shifting, and no seam.
            static Sample Chord(bool choir)
            {
                int n = 8 * R; double f0 = 146.832; var d = new float[n]; var rnd = new Random(choir ? 7 : 3);
                for (int h = 1; h <= (choir ? 18 : 12); h++)
                {
                    double f = f0 * h, a = Math.Pow(h, choir ? -.9 : -1.7) * (choir ? .08 + Math.Exp(-Math.Pow((f - 380) / 170, 2)) + .5 * Math.Exp(-Math.Pow((f - 820) / 190, 2)) + .10 * Math.Exp(-Math.Pow((f - 2500) / 300, 2)) : h % 2 == 0 ? .6 : 1), wide = f * (choir ? .0085 : .0055);
                    for (int k = -8; k <= 8; k++)
                    {
                        double x = Math.Round((f + wide * k / 4.0) * n / R) * R / n, amp = a * Math.Exp(-k * k / 14.0) * (.5 + rnd.NextDouble()), w = Tau * x / R, ph = rnd.NextDouble() * Tau, s = amp * Math.Sin(ph), c = amp * Math.Cos(ph), cw = Math.Cos(w), sw = Math.Sin(w);
                        for (int i = 0; i < n; i++) { d[i] += (float)s; double t = s * cw + c * sw; c = c * cw - s * sw; s = t; }
                    }
                }
                return new Sample { Data = Even(d, .9), Root = f0, Loop = true };
            }
            // Makes the end run into the start.
            static float[] Join(float[] d, int over) { int n = d.Length - over; var r = new float[n]; Array.Copy(d, r, n); for (int i = 0; i < over; i++) { double k = (double)i / over; r[i] = (float)(d[i] * Math.Sqrt(k) + d[n + i] * Math.Sqrt(1 - k)); } return r; }
            static Sample Wind()
            {
                int n = 17 * R; var d = new float[n]; var rnd = new Random(11); double a = 0, b = 0, c = 0, low = 0;
                for (int i = 0; i < n; i++) { double cut = .075 + .03 * Math.Sin(i * Tau / (6.1 * R)) + .015 * Math.Sin(i * Tau / (2.7 * R) + 1); a += (rnd.NextDouble() * 2 - 1 - a) * cut; b += (a - b) * cut; c += (b - c) * .2; low += (c - low) * .04; d[i] = (float)(c - low); }
                return new Sample { Data = Even(Join(d, 3 * R), .9), Loop = true };
            }
            // Wind finding a gap: noise through two narrow, wandering filters.
            static Sample Howl()
            {
                int n = 23 * R; var d = new float[n]; var rnd = new Random(12); var lo = new double[2]; var band = new double[2];
                for (int i = 0; i < n; i++)
                {
                    double t = (double)i / R, x = rnd.NextDouble() * 2 - 1, s = 0;
                    for (int k = 0; k < 2; k++)
                    {
                        double f = k == 0 ? 330 + 90 * Math.Sin(t * .9) + 50 * Math.Sin(t * 1.73 + 1) : 610 + 120 * Math.Sin(t * .61 + 2) + 60 * Math.Sin(t * 1.31), g = 2 * Math.Sin(Math.PI * f / R);
                        lo[k] += g * band[k]; band[k] += g * (x - lo[k] - .035 * band[k]); s += band[k] * (k == 0 ? 1 : .35) * (.6 + .4 * Math.Sin(t * (.8 + k * .5) + k));
                    }
                    d[i] = (float)s;
                }
                return new Sample { Data = Even(Join(d, 3 * R), .9), Loop = true };
            }
            // A handful of dry leaves turning over.
            static Sample Leaves()
            {
                int n = 4 * R; var d = new float[n]; var rnd = new Random(13);
                for (int g = 0; g < 210; g++)
                {
                    double at = (rnd.NextDouble() + rnd.NextDouble() + rnd.NextDouble()) / 3, len = R * (.004 + .022 * rnd.NextDouble()), amp = Math.Pow(rnd.NextDouble(), 2.2) * Math.Sin(Math.PI * at), q = 0, p = 0, bright = .25 + .5 * rnd.NextDouble(); int from = (int)(at * (n - R / 10));
                    for (int i = 0; i < len * 3 && from + i < n; i++) { double x = rnd.NextDouble() * 2 - 1; q += (x - q) * bright; p += (q - p) * .16; d[from + i] += (float)((q - p) * amp * Math.Min(1, i / 20.0) * Math.Exp(-i / len)); }
                }
                return new Sample { Data = Even(d, .9) };
            }
            static Sample Bell()
            {
                int n = 6 * R; var d = new float[n]; double f0 = 587.33;
                double[][] parts = { new[] { 1, 1, 1.7 }, new[] { 1.003, .5, 1.5 }, new[] { 2.0, .22, .9 }, new[] { 2.76, .20, .55 }, new[] { 4.07, .07, .30 }, new[] { 5.43, .05, .16 }, new[] { .5, .16, 2.0 } };
                foreach (var p in parts) for (int i = 0; i < n; i++) { double t = (double)i / R; d[i] += (float)(p[1] * Math.Sin(Tau * f0 * p[0] * t) * Math.Exp(-t / p[2])); }
                for (int i = 0; i < n; i++) d[i] *= (float)(Math.Min(1, i / (R * .012)) * Math.Min(1, (n - i) / (R * .5))); return new Sample { Data = Even(d, .9), Root = f0 };
            }
            // Something between a wooden flute and blowing over a bottle.
            static Sample Breath()
            {
                int n = 5 * R; var d = new float[n]; double f0 = 293.66, ph = 0, lo = 0, band = 0, g = 2 * Math.Sin(Math.PI * f0 / R); var rnd = new Random(14);
                for (int i = 0; i < n; i++)
                {
                    double t = (double)i / R, env = Math.Min(1, t / .7) * Math.Min(1, (5 - t) / 2.6); env = env * env * (3 - 2 * env); ph += Tau * f0 * (1 + .0035 * Math.Min(1, t / 2) * Math.Sin(Tau * 4.3 * t) - .012 * Math.Exp(-t * 7)) / R;
                    lo += g * band; band += g * (rnd.NextDouble() * 2 - 1 - lo - .05 * band); d[i] = (float)(env * (Math.Sin(ph) + .10 * Math.Sin(2 * ph) + .07 * Math.Sin(3 * ph) + band * .10));
                }
                return new Sample { Data = Even(d, .9), Root = f0 };
            }
            // Hooo ... hoo, hoo-hoooo.
            static Sample Owl()
            {
                int n = 6 * R; var d = new float[n]; double[][] calls = { new[] { .1, .75, 1, 0 }, new[] { 2.75, .20, .55, 0 }, new[] { 3.15, 1.35, .95, 1 } };
                foreach (var c in calls)
                {
                    double ph = 0; for (int i = 0; i < c[1] * R; i++) { double u = i / (c[1] * R), t = (double)i / R, f = 372 * (1 + .035 * Math.Sin(Math.PI * Math.Min(1, u * 1.3)) - .05 * u * u), e = Math.Pow(Math.Sin(Math.PI * Math.Pow(u, .7)), 1.3) * c[2]; if (c[3] > 0) e *= .72 + .28 * Math.Cos(Tau * 9 * t) * (1 - u); ph += Tau * f / R; d[(int)(c[0] * R) + i] += (float)(e * (Math.Sin(ph) + .09 * Math.Sin(2 * ph) + .05 * Math.Sin(3 * ph))); }
                }
                return new Sample { Data = Even(d, .9) };
            }
            // The last cricket of the year: slow, because it is cold.
            static Sample Cricket()
            {
                int n = (int)(11.4 * R); var d = new float[n]; var rnd = new Random(15); double at = .4;
                while (at < 10.6) { int pulses = 3; for (int k = 0; k < pulses; k++) { int from = (int)((at + k * .062) * R), len = (int)(.040 * R); for (int i = 0; i < len && from + i < n; i++) { double e = Math.Sin(Math.PI * i / len); d[from + i] += (float)(e * e * (.7 + .15 * k) * Math.Sin(Tau * 3650 * i / R)); } } at += 1.05 + .12 * rnd.NextDouble() + (rnd.Next(6) == 0 ? 1.4 : 0); }
                return new Sample { Data = Even(d, .9), Loop = true };
            }
        }

        // ---- the mixer
        class Voice
        {
            public Sample S; public double Pos, Step, Gain, Pan, Send, Attack, Release, Cut = 1, Age, End = double.MaxValue, Env, Now; public Func<double, double> Shape; double low;
            // Adds itself to the dry and echo buses. False once it has finished.
            public bool Mix(float[] l, float[] r, float[] el, float[] er)
            {
                double secs = (double)Block / Rate; Age += secs; Env = Math.Min(1, Age / Attack); if (Age > End) Env *= Math.Max(0, 1 - (Age - End) / Release); Env = Env * Env * (3 - 2 * Env);
                double to = Gain * Env * (Shape == null ? 1 : Shape(Age)), step = (to - Now) / Block, a = (Pan + 1) * Math.PI / 4, pl = Math.Cos(a), pr = Math.Sin(a), dry = 1 - Send * .6; var d = S.Data; int n = d.Length;
                for (int i = 0; i < Block; i++)
                {
                    int p = (int)Pos; if (p >= n - 1 && !S.Loop) return false; double k = Pos - p, v = d[p] + (d[p + 1 < n ? p + 1 : 0] - d[p]) * k; Pos += Step; if (S.Loop && Pos >= n) Pos -= n;
                    low += (v - low) * Cut; Now += step; v = low * Now; l[i] += (float)(v * pl * dry); r[i] += (float)(v * pr * dry); el[i] += (float)(v * pl * Send); er[i] += (float)(v * pr * Send);
                }
                return Age < End + Release;
            }
        }
        // Eight delays feeding each other: a wide, dark, seven second echo, like open ground with trees far off.
        class Echo
        {
            static readonly int[] Sizes = { 2473, 2969, 3557, 4139, 4733, 5381, 6067, 6871 }; readonly float[][] line = Sizes.Select(s => new float[s]).ToArray(); readonly int[] at = new int[8]; readonly double[] damp = new double[8], v = new double[8], keep = Sizes.Select(s => Math.Pow(10, -3.0 * s / Rate / 7)).ToArray(); double hl, hr;
            public void Run(float[] el, float[] er, float[] l, float[] r)
            {
                for (int i = 0; i < Block; i++)
                {
                    double sum = 0; for (int k = 0; k < 8; k++) { damp[k] += (line[k][at[k]] - damp[k]) * .30; v[k] = damp[k] * keep[k]; sum += v[k]; } sum *= .25;
                    hl += (el[i] - hl) * .01; hr += (er[i] - hr) * .01; double inl = el[i] - hl * .6, inr = er[i] - hr * .6;
                    for (int k = 0; k < 8; k++) { line[k][at[k]] = (float)(v[k] - sum + (k % 2 == 0 ? inl : inr) * .5 + 1e-18); if (++at[k] == Sizes[k]) at[k] = 0; }
                    l[i] += (float)((v[0] - v[2] + v[4] - v[6]) * .5); r[i] += (float)((v[1] - v[3] + v[5] - v[7]) * .5);
                }
            }
        }

        class Mixer
        {
            // Slow harmony around D, without a clear way home. The first note is the floor, the last ones the light above it.
            static readonly int[][] Chords = { new[] { 38, 45, 53, 57, 64 }, new[] { 34, 46, 53, 57, 64 }, new[] { 31, 43, 50, 58, 69 }, new[] { 33, 45, 52, 55, 62 }, new[] { 36, 43, 50, 57, 64 }, new[] { 41, 48, 52, 57, 67 } };
            static readonly int[] Scale = { 62, 64, 65, 69, 72, 74, 76, 77, 81 };
            readonly Dictionary<string, Sample> bank = Bank.Make(); readonly List<Voice> voices = new List<Voice>(); readonly Echo echo = new Echo(); readonly Random rnd; readonly List<KeyValuePair<double, Action>> later = new List<KeyValuePair<double, Action>>();
            readonly float[] l = new float[Block], r = new float[Block], el = new float[Block], er = new float[Block]; double time, master, chordAt, bellAt = 7, breathAt = 34, owlAt = 48, leafAt = 6; int chord = -1; readonly double drift; public int Most;
            public bool Silent { get { return master < .002; } }

            public Mixer(int seed)
            {
                rnd = new Random(seed); drift = rnd.NextDouble() * 500; Func<double, double> gust = t => .35 + .65 * Gust(time);
                Add("wind", 1, .24, -.35, .12, 6, 1, gust); Add("wind", .83, .20, .45, .12, 6, 1, t => .35 + .65 * Gust(time + 3.1)).Pos = 150000; Add("howl", .92, .13, .25, .55, 9, 1, t => Math.Pow(Gust(time + 1.4), 2)).Cut = .3;
                Add("cricket", 1, .010, .72, .35, 20, 1, t => Math.Max(0, .55 + .45 * Math.Sin(time * .05 + 1) - .8 * Gust(time)));
            }
            double Next(double a, double b) { return a + (b - a) * rnd.NextDouble(); }
            static double Hz(double note) { return 440 * Math.Pow(2, (note - 69) / 12); }
            // Three slow waves whose lengths never line up: 0 is still, 1 is a gust.
            double Gust(double t) { t += drift; double v = .5 + .24 * Math.Sin(t * .211) + .18 * Math.Sin(t * .0873 + 1.2) + .12 * Math.Sin(t * .463 + 2.7); return Math.Max(0, Math.Min(1, v)); }
            Voice Add(string s, double pitch, double gain, double pan, double send, double attack, double release, Func<double, double> shape = null)
            {
                var b = bank[s]; var v = new Voice { S = b, Step = pitch * b.Rate / Rate, Gain = gain, Pan = pan, Send = send, Attack = attack, Release = release, Shape = shape }; if (voices.Count < 48) voices.Add(v); return v;
            }
            Voice Note(string s, double note, double gain, double pan, double send, double attack, double release) { return Add(s, Hz(note) / bank[s].Root, gain, pan, send, attack, release); }

            // Decides what comes in. Everything here is chance within limits, so it stays sparse.
            void Conduct()
            {
                foreach (var x in later.Where(x => x.Key <= time).ToList()) { later.Remove(x); x.Value(); }
                if (time >= chordAt)
                {
                    int next; do next = chord < 0 ? 0 : rnd.Next(Chords.Length); while (next == chord); chord = next; double stay = Next(17, 27); chordAt = time + stay; var c = Chords[chord];
                    for (int i = 0; i < c.Length; i++)
                    {
                        bool choir = i >= 2 && rnd.Next(3) > 0; var v = Note(choir ? "voices" : "pad", c[i] + Next(-.05, .05), (i == 0 ? .095 : i == 1 ? .075 : .052) * (choir ? .8 : 1), i == 0 ? 0 : Next(.25, .8) * (i % 2 == 0 ? 1 : -1), i == 0 ? .25 : .6, Next(7, 11), Next(10, 14)); v.Pos = rnd.Next(v.S.Data.Length - 1); v.End = stay + Next(-1, 3); v.Cut = i == 0 ? .10 : Next(.10, .22);
                    }
                }
                if (time >= bellAt)
                {
                    int n = rnd.Next(10) < 6 ? 1 : rnd.Next(10) < 7 ? 2 : 3, at = rnd.Next(Scale.Length); double pan = Next(-.7, .7), soft = Next(.045, .095), when = time;
                    for (int i = 0; i < n; i++) { double note = Scale[(at + i * 2) % Scale.Length] + (rnd.Next(4) == 0 ? 12 : 0), g = soft * Math.Pow(.72, i); later.Add(new KeyValuePair<double, Action>(when, () => Note("bell", note, g, pan, .85, .004, 1).Cut = .35)); when += Next(.45, 1.1); }
                    bellAt = time + Next(5, 15);
                }
                if (time >= breathAt)
                {
                    var c = Chords[chord]; double pan = Next(-.6, .6), at = time; int n = rnd.Next(2, 4), from = c[2 + rnd.Next(3)]; while (from < 60) from += 12;
                    for (int i = 0; i < n; i++) { double note = Scale.OrderBy(s => Math.Abs(s - from)).First(); later.Add(new KeyValuePair<double, Action>(at, () => Note("breath", note, .075, pan, .9, .01, 1).Cut = .16)); at += Next(2.4, 3.8); from += new[] { -5, -3, -2, 2, 3 }[rnd.Next(5)]; }
                    breathAt = time + Next(42, 80);
                }
                if (time >= owlAt) { Add("owl", Next(.94, 1.03), Next(.022, .04), Next(.4, .9) * (rnd.Next(2) == 0 ? -1 : 1), .93, .01, 1).Cut = .09; owlAt = time + Next(70, 150); }
                if (time >= leafAt) { if (Gust(time) > .55) Add("leaves", Next(.75, 1.15), Next(.02, .05), Next(-.9, .9), .22, .05, 1).Cut = .55; leafAt = time + Next(2.5, 7); }
            }

            public void Fill(short[] pcm, int frames, double target)
            {
                for (int from = 0; from < frames; from += Block)
                {
                    Array.Clear(l, 0, Block); Array.Clear(r, 0, Block); Array.Clear(el, 0, Block); Array.Clear(er, 0, Block); Conduct(); Most = Math.Max(Most, voices.Count);
                    for (int i = voices.Count - 1; i >= 0; i--) if (!voices[i].Mix(l, r, el, er)) voices.RemoveAt(i);
                    echo.Run(el, er, l, r); time += (double)Block / Rate; double near = target > master ? .000018 : .0001;           // about a second in, a fifth of one out
                    for (int i = 0; i < Block; i++) { master += (target - master) * near; pcm[(from + i) * 2] = Out(l[i] * master); pcm[(from + i) * 2 + 1] = Out(r[i] * master); }
                }
            }
            static short Out(double v) { return (short)(Math.Tanh(v) * 32000); }
        }
    }
}
