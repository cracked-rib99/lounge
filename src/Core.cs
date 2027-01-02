using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Media;

namespace Lounge
{
    // Runs a game inside Lounge with a libretro core, the kind of emulator RetroArch uses. The core is a library that draws a frame, makes its sound and asks for the buttons, each time it is told to.
    class Core
    {
        const CallingConvention C = CallingConvention.Cdecl;
        [StructLayout(LayoutKind.Sequential)] struct SysInfo { public IntPtr Name, Version, Types; [MarshalAs(UnmanagedType.I1)] public bool Path, Block; }
        [StructLayout(LayoutKind.Sequential)] struct GameInfo { public IntPtr Path, Data; public UIntPtr Size; public IntPtr Meta; }
        [StructLayout(LayoutKind.Sequential)] public struct Shape { public uint Wide, High, MostWide, MostHigh; public float Aspect; }
        [StructLayout(LayoutKind.Sequential)] public struct AvInfo { public Shape Shape; public double Fps, Rate; }
        [StructLayout(LayoutKind.Sequential)] struct Variable { public IntPtr Key, Value; }
        [StructLayout(LayoutKind.Sequential)] struct Hint { public uint Port, Device, Index, Id; public IntPtr Text; }
        [UnmanagedFunctionPointer(C)] delegate void SetCall(IntPtr f);
        [UnmanagedFunctionPointer(C)] delegate void Plain();
        [UnmanagedFunctionPointer(C)] delegate void PortCall(uint port, uint device);
        [UnmanagedFunctionPointer(C)] delegate void SysCall(out SysInfo i);
        [UnmanagedFunctionPointer(C)] delegate void AvCall(out AvInfo i);
        [UnmanagedFunctionPointer(C)] [return: MarshalAs(UnmanagedType.I1)] delegate bool LoadCall(ref GameInfo g);
        [UnmanagedFunctionPointer(C)] delegate UIntPtr SizeCall();
        [UnmanagedFunctionPointer(C)] [return: MarshalAs(UnmanagedType.I1)] delegate bool KeepCall(IntPtr data, UIntPtr size);
        [UnmanagedFunctionPointer(C)] delegate IntPtr MemCall(uint id);
        [UnmanagedFunctionPointer(C)] delegate UIntPtr MemSizeCall(uint id);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryExW(string f, IntPtr no, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true)] static extern IntPtr GetProcAddress(IntPtr m, string name);
        [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr m);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandleW(string f);
        [DllImport("winmm.dll")] static extern int timeBeginPeriod(int ms);
        [DllImport("winmm.dll")] static extern int timeEndPeriod(int ms);

        public class Choice { public string Key, Text; public string[] Values; }
        public static volatile bool Broken;                           // one stopped working and is still in memory: some then hold up the end of the whole program for ever
        public static bool Silent;                                   // tests make no sound
        static readonly object one = new object();                    // cores keep their things in one place, so only one may be open

        public string Name; public readonly List<Choice> Choices = new List<Choice>(); public readonly List<string> Hints = new List<string>();      // Hints: what each button does, as the core says
        public Func<string, string> Want;                             // the chosen value of an option, or null
        public Action Poll; public Func<bool> Go; public Action<string> Ended;      // Ended: null, or what went wrong. On the core's thread
        public Action Loaded, Each, Rested, Leaving, Restarted; public Func<byte[]> Aside; public Func<byte[], bool> Ready, Quiet; public Action<byte[]> Astate; public int Port; public bool Stays, Ear;       // for the achievements: a game is there, after each frame, while it rests, before it goes; and what is kept beside a state. Port: the kind of controller. Stays: the core cannot be unloaded, it would wait for itself forever
        public string Wipe; public bool Patient, Eased; public Action<string> Tell; public volatile bool Fast, Changed, BetterHud, Sharper, FarPlain, Cleaner; public int Watched; public double Aspect = 4 / 3.0; public double Fps; public long Frames; public double Rate, Fill;
        // The latest picture: in Picture, or on the graphics card when Hard. Then it is TexWide by TexHigh there, and Wide by High of it are used.
        public readonly object Gate = new object(); public byte[] Picture = new byte[0]; public int Wide, High, Pitch, Fresh; public PixelFormat Format = PixelFormats.Bgr555; public volatile bool Hard; public IntPtr View; public int TexWide, TexHigh; public bool Flip;

        IntPtr dll, run; Inside.Say say; Inside.Ask ask; Shape shape; int seen; bool heavy;
        readonly Dictionary<string, IntPtr> known = new Dictionary<string, IntPtr>(); static string Read(IntPtr p) { return Inside.Read(p); }
        short[] sound = new short[8192]; int sounds; volatile bool stop; Thread thread; readonly ConcurrentQueue<Action> todo = new ConcurrentQueue<Action>();
        string file, rom, saves; byte[] kept; Speaker speaker; public string Saves { get { return saves; } }
        IntPtr At_(string name) { var p = GetProcAddress(dll, name); if (p == IntPtr.Zero) throw new InvalidDataException(Path.GetFileName(file) + " has no " + name); return p; }
        T F<T>(string name) where T : class { return Marshal.GetDelegateForFunctionPointer(At_(name), typeof(T)) as T; }
        IntPtr Text(string s) { IntPtr p; if (known.TryGetValue(s, out p)) return p; var b = Inside.Text(s); p = Marshal.AllocHGlobal(b.Length); Marshal.Copy(b, 0, p, b.Length); return known[s] = p; }

        public Action<IntPtr> Before;       // called right before a game is loaded
        public Core(string file) { this.file = file; }
        void Open(string system, string saves)
        {
            this.saves = saves; Directory.CreateDirectory(system); Directory.CreateDirectory(saves); Inside.Load(); say = Said; ask = Asked; Inside.co_watch(Watched, file == XboxCore.Dll ? 0 : 1); Inside.co_open(Inside.Text(system), Inside.Text(saves), Inside.Text(file), say, ask);
            string f = OwnFile(); dll = LoadLibraryExW(f, IntPtr.Zero, 0x1100); if (dll == IntPtr.Zero) throw new InvalidDataException(Path.GetFileName(file) + " could not be loaded (" + Marshal.GetLastWin32Error() + ")");      // looks for what it needs beside itself and in Windows only
            int parts; if (!int.TryParse(Environment.GetEnvironmentVariable("LOUNGE_CHECKS"), out parts)) parts = 7; bool own = file == XboxCore.Dll, xbox = own || Path.GetFileName(file).StartsWith("xemu"); int n = Inside.co_guard(dll, fell, xbox ? parts : Path.GetFileName(file).StartsWith("pcsx2") || file == Ps2Core.Dll ? 8 : 0); if (xbox && parts == 7 && ((n & 255) == 0 && !own || n >> 8 == 0)) Store.Log("Core: the checks to skip are not where they were (" + n + ")");
            F<SetCall>("retro_set_environment")(Inside.co_call(0));
        }
        // A core found something wrong and ends the whole program. Nothing of it can be trusted any more, so Lounge starts anew and says what happened.
        public static Action<string> GaveUp; static readonly Inside.Fell fell = p => { try { string t = Read(p); Store.Log("The core gave up: " + t); if (GaveUp != null) GaveUp(t); } finally { Process.GetCurrentProcess().Kill(); } };
        // A core that stayed in memory still remembers the last game and would not start another. Then the next game gets a copy of the core.
        string OwnFile()
        {
            string root = Path.Combine(Path.GetFullPath(Store.DataDir), "inside", "again"); if (Directory.Exists(root)) foreach (string d in Directory.GetDirectories(root)) try { Directory.Delete(d, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }        // those in use stay
            if (GetModuleHandleW(file) == IntPtr.Zero) return file; string to = Path.Combine(root, Guid.NewGuid().ToString("N").Substring(0, 8)); Directory.CreateDirectory(to); to = Path.Combine(to, Path.GetFileName(file)); File.Copy(file, to); return to;
        }
        void Shut() { if (dll != IntPtr.Zero && !Stays) FreeLibrary(dll); dll = IntPtr.Zero; Inside.co_close(); foreach (var p in known.Values) Marshal.FreeHGlobal(p); known.Clear(); }

        // What can be set, without a game. Null while a game has the core.
        public static List<Choice> Ask(string file, string system, string saves, bool stays = false)
        {
            if (!Monitor.TryEnter(one)) return null; var c = new Core(file) { Stays = stays }; try { c.Open(system, saves); c.F<Plain>("retro_init")(); c.F<Plain>("retro_deinit")(); return c.Choices; } finally { c.Shut(); Monitor.Exit(one); }
        }

        // Starts on a thread of its own. ready is called there: null, or what went wrong.
        public void Start(string rom, string system, string saves, Action<string> ready, Func<string> file = null)
        {
            this.rom = rom; thread = new Thread(() => { string e = null; lock (one) { try { e = Life(system, saves, ready, file); } finally { timeEndPeriod(1); if (speaker != null) speaker.Close(); } } if (Ended != null) Ended(e); }, 16 << 20) { IsBackground = true, Name = "core", Priority = ThreadPriority.AboveNormal }; timeBeginPeriod(1); thread.Start();
        }
        public bool Stop(int wait) { stop = true; return thread == null || thread.Join(wait); }
        // Does something between two frames, and waits for it.
        public bool Do(Action a) { if (thread == null || !thread.IsAlive) return false; if (Thread.CurrentThread == thread) { a(); return true; } var done = new ManualResetEventSlim(); Exception bad = null; todo.Enqueue(() => { try { a(); } catch (Exception e) { bad = e; } finally { done.Set(); } }); if (!done.Wait(15000)) return false; if (bad != null) { Store.Log("Core: " + bad.Message); return false; } return true; }

        [HandleProcessCorruptedStateExceptions]                       // a fault inside the core ends the game, not Lounge
        string Life(string system, string saves, Action<string> ready, Func<string> start)
        {
            bool open = false, told = false; string temp = null; var ahead = new Ahead(); var pins = new List<GCHandle>();
            try
            {
                if (!File.Exists(rom)) throw new FileNotFoundException(Path.GetFileName(rom) + " is not there any more"); string path = start == null ? rom : start();
                Open(system, saves); F<Plain>("retro_init")(); F<SetCall>("retro_set_video_refresh")(Inside.co_call(1)); F<SetCall>("retro_set_audio_sample")(Inside.co_call(2)); F<SetCall>("retro_set_audio_sample_batch")(Inside.co_call(3)); F<SetCall>("retro_set_input_poll")(Inside.co_call(4)); F<SetCall>("retro_set_input_state")(Inside.co_call(5));
                SysInfo si; F<SysCall>("retro_get_system_info")(out si); Name = Read(si.Name); byte[] data = null; if (Changed) { Changed = false; Values(); }
                if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && !(Read(si.Types) ?? "").Split('|').Contains("zip"))      // some take it as it is
                {
                    var types = (Read(si.Types) ?? "").Split('|'); using (var z = ZipFile.OpenRead(path)) { var x = z.Entries.FirstOrDefault(n => types.Contains(Path.GetExtension(n.Name).TrimStart('.').ToLowerInvariant())); if (x == null || x.Length > 1 << 28) throw new InvalidDataException("There is no game in " + Path.GetFileName(path)); using (var s = x.Open()) { var m = new MemoryStream(); s.CopyTo(m); data = m.ToArray(); } path = temp = Path.Combine(saves, "unpacked" + Path.GetExtension(x.Name)); if (si.Path) File.WriteAllBytes(temp, data); }
                }
                else if (!si.Path) data = File.ReadAllBytes(path); Rom = data; Loadable = path;
                var g = new GameInfo { Path = Text(path) }; if (!si.Path) { var pin = GCHandle.Alloc(data, GCHandleType.Pinned); pins.Add(pin); g.Data = pin.AddrOfPinnedObject(); g.Size = (UIntPtr)data.Length; }
                if (Before != null) Before(dll); if (!F<LoadCall>("retro_load_game")(ref g)) throw new InvalidDataException(bare ? "Protected disc: " + Path.GetFileNameWithoutExtension(path) + ".sbi is missing" : Name + " cannot play this file"); open = true;
                var port = F<PortCall>("retro_set_controller_port_device"); if (Port != 0) { port(0, (uint)Port); port(1, (uint)Port); }
                AvInfo av; F<AvCall>("retro_get_system_av_info")(out av); int drawn = Inside.co_begin(ref av); if (drawn < 0) throw new InvalidDataException("The graphics card did not take this game. Please start it once more"); heavy = drawn != 0; New(av, true); if (Rate <= 0) Rate = 44100; run = At_("retro_run"); LoadSave();
                Speaker.Mute = false; speaker = new Speaker((int)Math.Round(Rate), Silent, Patient); told = true; if (Loaded != null) Loaded(); ahead.Start(path); ready(null); Loop(); Flush(); Store.Log("Played " + Pace); if (Tell != null) Tell("Whole session: " + Pace); return null;
            }
            catch (Exception e)
            {
                bool fine = e is InvalidDataException || e is IOException; Store.Log("Core " + Path.GetFileName(file) + ": " + e.GetType().Name + ": " + e.Message); string say = fine ? e.Message : (Name ?? "The player") + " stopped working"; if (Tell != null) Tell("Stopped: " + e.GetType().Name + ": " + e.Message); if (!fine) { dll = IntPtr.Zero; Broken = true; }      // what is left of it cannot be trusted, so it stays where it is
                if (!told) { ready(say); return say; } return say;
            }
            finally
            {
                ahead.Stop(); try { if (Leaving != null) Leaving(); } catch (Exception e) { Store.Log("Core: " + e.Message); }
                try { if (Screen != null) Screen.Close(); } catch (Exception e) { Store.Log("Display: " + e.Message); }
                try { if (dll != IntPtr.Zero) { Inside.co_end(); if (open) F<Plain>("retro_unload_game")(); F<Plain>("retro_deinit")(); } } catch (Exception e) { Store.Log("Core: " + e.Message); dll = IntPtr.Zero; Broken = true; }
                Rom = null; Hard = false; View = IntPtr.Zero; foreach (var p in pins) p.Free(); if (dll != IntPtr.Zero) Shut(); if (temp != null) try { File.Delete(temp); } catch (IOException) { }
            }
        }
        public byte[] Rom; public string Loadable;                    // the game in memory where the core wants it so, and the file it was started with
        double Ratio() { return shape.Aspect > 0 ? shape.Aspect : shape.High == 0 ? 4 / 3.0 : shape.Wide / (double)shape.High; }
        void New(AvInfo av, bool all)
        {
            shape = av.Shape; Aspect = Ratio(); if (!all) return; if (av.Fps > 10 && av.Fps < 300) Fps = av.Fps; else if (Fps == 0) Fps = 60;
            if (av.Rate > 0 && speaker != null && Math.Abs(av.Rate - Rate) > 1) { speaker.Close(); speaker = new Speaker((int)Math.Round(av.Rate), Silent, Patient) { Age = speaker.Age }; } if (av.Rate > 0) Rate = av.Rate;
        }
        // One frame of the game: its picture and its sound.
        void Frame()
        {
            if (Changed) { Changed = false; Values(); } Inside.co_run(run, Fast ? 1 : 0); Frames++; if (Wipe != null) Film(); if (Parts != IntPtr.Zero) Sift(); var av = new AvInfo(); int n = Inside.co_av(ref av); if (n != 0) New(av, n == 1);
            Inside.Picture p; Inside.co_picture(out p); if (p.Fresh != seen) { seen = p.Fresh; Take(p); } if (Each != null) Each();
        }
        // Where the PlayStation 2 core keeps how much of a texture it sends: 2 all of it, 1 what is drawn. Some films (184 games, such as Ace Combat 4 and 5) send their picture in small blocks, and with every
        // block all of the texture went to the graphics card, 160 MB for a picture. With 1 they are quick, but then the core now and then draws parts of a game's world with an empty texture, for one picture.
        // So it is 1 only during such a film: few draws, up to 45 for a picture, where play has a thousand.
        public IntPtr Parts; bool partly; int calm;
        void Sift()
        {
            int k = Inside.co_sent(), n = Inside.co_drew(); if (n < 200 && k > (partly ? 5000 : 40000)) { calm = 0; if (!partly && Marshal.ReadInt32(Parts) == 2) { partly = true; Marshal.WriteInt32(Parts, 1); } }
            else if (partly && (n >= 200 || ++calm > 120)) { partly = false; Marshal.WriteInt32(Parts, 2); }
        }
        // In the films of Harry Potter and the Order of the Phoenix the core kept showing leftovers of the menu before them as black bars. It lets go of all it keeps on the graphics card when a certain setting
        // changes, so that setting goes back and forth once a second while a film plays: it sends 450 KB and more to the graphics card for a picture, a menu under 70. A film draws its picture anew each time, so nothing is missed.
        int sent, sinceWipe, wiped; bool wipeOff;
        void Film()
        {
            sent += Inside.co_sent(); if (++sinceWipe < 30) return; bool film = sent > 30 * 250; sent = sinceWipe = 0; if (!film) { wiped = 0; if (wipeOff) Turn(); return; } if (wiped++ % 2 == 0) Turn();
        }
        void Turn()
        {
            var c = Choices.FirstOrDefault(x => x.Key == Wipe); if (c == null || c.Values.Length < 2) { Wipe = null; return; } string want = Want == null ? null : Want(c.Key); if (want == null || !c.Values.Contains(want)) want = c.Values[0];
            wipeOff = !wipeOff; Inside.co_set(Inside.Text(c.Key), Inside.Text(wipeOff ? c.Values.First(x => x != want) : want));
        }
        // A patient game that a heavy scene keeps behind (Call of Duty 3 in a battle) skips a little of the console's work for as long as that lasts: it draws fewer new pictures then, but its sound and its speed hold.
        // Always on, the same makes it uneven in every quiet place. Each change holds the game up for a tenth of a second, so it needs a good reason, and ends only when the scene is clearly a light one. Not in the first seconds, which are always slow. busy: how long the last hundred or so pictures took.
        const string Skip = "pcsx2_ee_cycle_skip", Little = "Mild Underclock"; double busy; int tired, rested, easing; bool mayEase;
        void Ease(double took, double late)
        {
            if (Frames < 240) { mayEase = Patient && Choices.Any(c => c.Key == Skip && c.Values.Contains(Little) && (Want == null ? null : Want(Skip)) != Little && (Want == null || Want(Skip) == null || Want(Skip) == c.Values[0])); return; } if (!mayEase) return; busy += (took - busy) * .01;
            if (!Eased) { tired = Fill < .06 && late > .02 ? tired + 9 : late > .05 ? tired + 1 : Math.Max(0, tired - 1); if (tired > 45) { Eased = true; rested = 0; tired = 0; easing++; Inside.co_set(Inside.Text(Skip), Inside.Text(Little)); } }
            else { rested = busy * Fps < .6 ? rested + 1 : 0; tired++; if (tired > 600 << Math.Min(easing, 4) && rested > 240) { Eased = false; tired = 0; Inside.co_set(Inside.Text(Skip), Inside.Text("disabled")); } }
        }
        void Take(Inside.Picture p)
        {
            bool read = p.Hard != 0 && (Screen == null || Screen.Failed);
            lock (Gate)
            {
                if (p.Hard != 0 && !read) { View = p.View; TexWide = p.TexWide; TexHigh = p.TexHigh; Flip = p.Flip != 0; Hard = true; }
                else
                {
                    int pitch = read ? p.Wide * 4 : p.Pitch, n = pitch * p.High; if (n <= 0 || !read && p.Data == IntPtr.Zero) return; if (Picture.Length < n) Picture = new byte[n]; if (read) { if (Inside.co_read(Picture) == 0) return; } else Marshal.Copy(p.Data, Picture, 0, n);
                    Pitch = pitch; Format = read || p.Format == 1 ? PixelFormats.Bgr32 : p.Format == 0 ? PixelFormats.Bgr555 : PixelFormats.Bgr565; Hard = false;
                }
                Wide = p.Wide; High = p.High; Fresh++;
            }
        }
        void Hear() { IntPtr p; int n = Inside.co_sound(out p); if (n == 0) { if (Frames > 200) silent++; return; } if (sounds + n > sound.Length) Array.Resize(ref sound, (sounds + n) * 2); Marshal.Copy(p, sound, sounds, n); sounds += n; given += n / 2; if (n / 2 > most) most = n / 2; } long given; int most, silent;

        public Display Screen;                                        // draws in step with the screen; without it, whoever shows Picture keeps the time
        readonly int[] spread = new int[1000];                        // how many frames took how long, in tenths of a millisecond
        string Over(double part) { long all = spread.Sum(x => (long)x), n = 0; int i = spread.Length; while (i > 0 && n <= all * part) n += spread[--i]; return (i / 10.0).ToString("0.0"); }
        int leftThen, dryThen;
        void Half(double[] p, long all, bool end)
        {
            int left = Screen == null ? 0 : Screen.Left, dry = speaker.Dry; if (p[0] > 0 && Tell != null) { var at = TimeSpan.FromSeconds(all / Fps); Tell(((int)at.TotalMinutes + ":" + at.Seconds.ToString("00")).PadLeft(8) + p[0].ToString("0").PadLeft(10) + (p[1] * 1000 / p[0]).ToString("0.0").PadLeft(9) + (p[2] * 1000).ToString("0").PadLeft(9) + p[3].ToString("0").PadLeft(10) + (left - leftThen).ToString().PadLeft(10) + p[4].ToString("0").PadLeft(16) + (dry - dryThen).ToString().PadLeft(12)); }
            leftThen = left; dryThen = dry; double keep = p[6]; Array.Clear(p, 0, p.Length); p[6] = keep;
        }
        public string Pace = "";                                      // how it went, for the log
        // How long after its start a picture is shown: as long as nearly all of the last ones took, so that a quick game answers quickly. It grows to what is needed again and again and sinks slowly.
        // It may reach a little into the next turn, for that one is counted from when it was due and makes up for it.
        internal class Even
        {
            readonly double[] past = new double[120]; int n; double wait;
            public double After(double took, double turn)
            {
                past[n++ % past.Length] = took; int have = Math.Min(n, past.Length); var s = new double[have]; Array.Copy(past, s, have); Array.Sort(s);
                double want = Math.Min(turn * 1.1, s[Math.Max(0, have - 1 - have / 30)] + .0007); wait += want > wait ? Math.Min(.0005, want - wait) : Math.Max(-.00002, want - wait); return wait;
            }
        }
        readonly Even even = new Even();
        void Loop()
        {
            long behind = 0, thin = 0, blocked = 0, eased = 0; double showing = 0, seen = 0; var part = new double[7];      // part, of this half minute: pictures, work, the longest, too slow, late on the screen; and how many were left out before
            var clock = Stopwatch.StartNew(); double next = 0, tick = Stopwatch.Frequency, last = 0, apart = -1; long saved = 0, step = 0, late = 0, free = 0, slow = 0; bool ran = false; var gaps = new List<double>(); double hz = 0, work = 0; bool never = Ear; int ease = 0;
            while (!stop)
            {
                Action a; while (todo.TryDequeue(out a)) { a(); next = last = 0; }
                // Before it rests, the game goes on for ten more frames, in which its sound sinks: cut off in the middle it would click.
                bool go = Go == null || Go(); if (go) ease = 0; speaker.Down = !go; if (!go && (!ran || ease++ >= 10)) { if (ran) { ran = false; speaker.Rest(); Flush(); } if (Rested != null) Rested(); if (Screen != null && Screen.Stale(this)) Screen.Show(this, 0); Thread.Sleep(8); next = last = 0; gaps.Clear(); continue; }
                double now = clock.ElapsedTicks / tick; hz = Screen == null || Screen.Failed ? 0 : Screen.Hertz(); int every = (int)Math.Round(hz / Fps);
                // A screen that shows 60, 120, 180 or 240 pictures a second sets the pace, so each frame stays equally long. Any other gets each frame when it is due.
                bool along = every >= 1 && every <= 4 && Math.Abs(hz / every / Fps - 1) < .012 && !Fast && !never && now > apart; double due = along ? last + .6 / Fps : next;
                if (!along) { if (next == 0 || now - next > (Patient ? .3 : .1)) due = next = now; }
                while ((now = clock.ElapsedTicks / tick) < due) if (due - now > .002) Thread.Sleep(1); else Thread.SpinWait(40);
                if (along && last > 0) { gaps.Add(now - last); if (now - last > (every + .5) / hz) late++; if (gaps.Count == 45)
                {
                    // Only one picture waits in line, so along with the screen the processor and the card work one after the other: a game that needs more than a moment of both misses its turn again and again. By the clock they work side by side.
                    if (gaps.Count(x => x > (every + .5) / hz) >= 6) { never = true; next = 0; Store.Log("Display: the screen holds the game back"); }
                    gaps.Sort(); double mid = gaps[22] * hz / every; gaps.Clear(); if (Math.Abs(mid - 1) > .08) { never |= mid < 1; apart = now + 20; next = 0; if (free == 0) Store.Log("Display: the screen does not set the pace (" + mid.ToString("0.00") + ")"); } } }
                // Too quick means nothing holds the pictures back, as on a screen with a variable refresh rate: every new try would make the game race for a moment, so there is none.
                last = now; if (along) step++; else free++;
                ran = true; if (Poll != null && go) Poll(); int times = Fast ? 4 : 1; sounds = 0; for (int i = 0; i < times; i++) { sounds = 0; Frame(); Hear(); } double took = clock.ElapsedTicks / tick - now; work += took; if (took > times / Fps) slow++; if (Frames > 200) spread[Math.Min(spread.Length - 1, (int)(took * 10000))]++;
                // The sound card has a clock of its own. Along with the screen, the sound is stretched by a hair to fit; else the game follows it.
                double fill = Fill = speaker.Write(sound, sounds, along ? Fps * every / hz : 1, along);
                // By the clock, a picture shown as soon as it is done comes early after little work and late after much: even at full speed that looks like stutter. So each waits until the same moment of its turn.
                // The turn counts from when it was due, not from when it began: a game that needs much for one picture and little for the next makes up for the first with the second, and must not wait then.
                if (Patient && go && !Fast) { Ease(took, now - due); if (Eased) eased++; }
                if (!along && !Fast && !Ear && go) { double at = due + even.After(clock.ElapsedTicks / tick - due, 1 / Fps), t; while ((t = clock.ElapsedTicks / tick) < at && !stop) if (at - t > .002) Thread.Sleep(1); else Thread.SpinWait(40); }
                if (Screen != null) Screen.Hurry = !along && go && Frames > 200 && (now - due > .02 || fill < .012); if (!along && go && Frames > 200) { if (now - due > .02) behind++; if (fill < .012) thin++; } double began = clock.ElapsedTicks / tick;
                if (Screen != null && !Screen.Show(this, along ? every : 0)) { if (Inside.co_lost() != 0) throw new InvalidDataException("The graphics driver was restarted"); if (along) { apart = now + .2; gaps.Clear(); } } if (along) next = 0; else
                {
                    // Ear: a turn of this core lasts until the game has drawn something, one to three pictures of the television. Only the sound that came with it tells how long that was.
                    double turn = Ear && sounds > 0 ? sounds / 2.0 / Rate : 1 / Fps; double over = fill - Math.Max(speaker.Aim, turn + .02); next += turn * (1 + Math.Max(-.02, Math.Min(.005, over * (over < 0 ? .4 : .12))));      // a low store of sound is filled up within seconds, or the next slow moment makes a gap
                }
                double drew = clock.ElapsedTicks / tick - began; showing += drew; if (drew > .004) blocked++; part[0]++; part[1] += took; if (took > part[2]) part[2] = took; if (took > times / Fps) part[3]++; int leftNow = Screen == null ? 0 : Screen.Left; if (leftNow == (int)part[6]) { double t = clock.ElapsedTicks / tick; if (seen > 0 && t - seen > 1.6 / Fps && !Fast) part[4]++; seen = t; }
                part[6] = leftNow; if (part[0] >= Fps * 30) Half(part, step + free, false);
                if (clock.ElapsedMilliseconds - saved > 5000) { saved = clock.ElapsedMilliseconds; Flush(); }
                if (speaker.Fresh) { speaker.Fresh = false; next = last = 0; }      // opening the sound took a moment that need not be caught up
            }
            Half(part, step + free, true);
            Pace = Fps.ToString("0.00") + " frames a second on " + hz.ToString("0.##") + " Hz: " + step + " in step, " + late + " of them late, " + free + " by the clock, " + (work * 1000 / Math.Max(1, step + free)).ToString("0.0") + " ms of work each, one in a hundred over " + Over(.01) + ", " + slow + " took too long, " + (Screen == null ? 0 : Screen.Left) + " not shown (behind " + behind + ", little sound " + thin + "), " + (showing * 1000 / Math.Max(1, step + free)).ToString("0.0") + " ms to show one, " + blocked + " over 4, helped " + easing + " times for " + eased + " pictures, sound ran dry " + speaker.Dry + " times, " + (given * Fps / Math.Max(1, Frames)).ToString("0") + " of " + Rate.ToString("0") + " samples a second, " + most + " at most, none in " + silent + " frames, " + Wide + " x " + High + (Hard ? " on the card" : "");
        }

        // ---- what the core says and asks, see native\core.c
        void Said(int level, IntPtr text) { try { string s = Read(text) ?? ""; if (s.IndexOf("libcrypt", StringComparison.OrdinalIgnoreCase) >= 0 && s.Contains("SBI")) bare = true; if (chatter++ < 60) Store.Log("Core: " + s); } catch (Exception) { } } int chatter; bool bare;     // bare: a PlayStation disc with copy protection, without the data an ordinary image leaves out
        int Asked(uint what, IntPtr data)
        {
            try
            {
                if (what == 11) { Hints.Clear(); for (int size = Marshal.SizeOf(typeof(Hint)), i = 0; ; i++) { var h = (Hint)Marshal.PtrToStructure(data + i * size, typeof(Hint)); if (h.Text == IntPtr.Zero) break; if (h.Port == 0) Hints.Add(h.Device + "." + h.Index + "." + h.Id + " " + Read(h.Text)); } return 1; }
                if (what == 16) { Choices.Clear(); for (int size = Marshal.SizeOf(typeof(Variable)), i = 0; data != IntPtr.Zero; i++) { var o = (Variable)Marshal.PtrToStructure(data + i * size, typeof(Variable)); if (o.Key == IntPtr.Zero) break; string t = Read(o.Value) ?? ""; int at = t.IndexOf(';'); if (at > 0) Choices.Add(new Choice { Key = Read(o.Key), Text = t.Substring(0, at).Trim(), Values = t.Substring(at + 1).TrimStart().Split('|') }); } Values(); return 1; }
                return what == 35 ? 1 : 0;
            }
            catch (Exception e) { Store.Log("Core: " + e.Message); return 0; }
        }
        void Values() { foreach (var c in Choices) { string want = Want == null ? null : Want(c.Key); Inside.co_set(Inside.Text(c.Key), Inside.Text(want != null && c.Values.Contains(want) ? want : c.Values[0])); } if (Eased) Inside.co_set(Inside.Text(Skip), Inside.Text(Little)); }

        // ---- memory, for the achievements
        public IntPtr MemoryData { get { return At_("retro_get_memory_data"); } } public IntPtr MemorySize { get { return At_("retro_get_memory_size"); } }

        // ---- saves. The battery of the cartridge is a file beside the states; both are written whole or not at all.
        string At(string end) { return Path.Combine(saves, Path.GetFileNameWithoutExtension(rom) + end); }
        static void Write(string path, byte[] b) { string t = path + ".new"; File.WriteAllBytes(t, b); if (File.Exists(path)) File.Replace(t, path, null); else File.Move(t, path); }
        byte[] Battery() { int n = (int)F<MemSizeCall>("retro_get_memory_size")(0); var p = n == 0 ? IntPtr.Zero : F<MemCall>("retro_get_memory_data")(0); if (p == IntPtr.Zero) return null; var b = new byte[n]; Marshal.Copy(p, b, 0, n); return b; }
        public Func<int, byte[]> Older;                               // a save from the emulator used before, of this size
        void LoadSave()
        {
            string f = At(".srm"); var now = Battery(); if (now == null) return; byte[] b = File.Exists(f) ? File.ReadAllBytes(f) : Older == null ? null : Older(now.Length);
            if (b != null) { Marshal.Copy(b, 0, F<MemCall>("retro_get_memory_data")(0), Math.Min(b.Length, now.Length)); kept = File.Exists(f) ? Battery() : null; } else kept = now;
        }
        // On the core's thread.
        void Flush() { var b = Battery(); if (b == null || kept != null && b.SequenceEqual(kept)) return; try { Write(At(".srm"), b); kept = b; } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Store.Log("Save: " + e.Message); } }
        public string StateFile(int slot) { return At(slot < 0 ? ".auto" : ".state" + (slot + 1)); }
        // Cores that use the graphics card have nothing to save, and cannot take a state, before they have run for a moment.
        void Warm() { if (heavy) while (Frames < 30 && !stop) Frame(); }
        // Lets the console run for a while before anybody sees it, at about its usual pace. Its sound is thrown away.
        public void RunFor(int ms) { Do(() => { var w = System.Diagnostics.Stopwatch.StartNew(); while (w.ElapsedMilliseconds < ms && !stop) { Frame(); IntPtr p; Inside.co_sound(out p); Thread.Sleep(10); } }); }
        public bool Keep(int slot)
        {
            bool ok = false; return Do(() => { Warm(); int n = (int)F<SizeCall>("retro_serialize_size")(); if (n == 0) return; var b = new byte[n]; var pin = GCHandle.Alloc(b, GCHandleType.Pinned); try { for (int again = 0; again < 6; again++) { ok = F<KeepCall>("retro_serialize")(pin.AddrOfPinnedObject(), (UIntPtr)n); if (!ok || Quiet == null || Quiet(b)) break; for (int i = 0; i < 6 && !stop; i++) Frame(); } } finally { pin.Free(); } if (!ok) return; Write(StateFile(slot), b); var more = Aside == null ? null : Aside(); if (more != null) Write(StateFile(slot) + ".goals", more); else if (File.Exists(StateFile(slot) + ".goals")) File.Delete(StateFile(slot) + ".goals"); }) && ok;
        }
        public bool Fetch(int slot)
        {
            bool ok = false; string f = StateFile(slot); return File.Exists(f) && Do(() => { Warm(); var b = File.ReadAllBytes(f); if (Ready != null && !Ready(b)) return; var pin = GCHandle.Alloc(b, GCHandleType.Pinned); try { ok = F<KeepCall>("retro_unserialize")(pin.AddrOfPinnedObject(), (UIntPtr)b.Length); } finally { pin.Free(); } if (ok && Astate != null) Astate(File.Exists(f + ".goals") ? File.ReadAllBytes(f + ".goals") : null); }) && ok;
        }
        public bool Reset() { return Do(() => { F<Plain>("retro_reset")(); if (Restarted != null) Restarted(); }); }
        public int Discs(out int now) { int n = 0, at = 0; Do(() => n = Inside.co_discs(out at)); now = at; return n; }
        public bool Disc(int i) { bool ok = false; return Do(() => ok = Inside.co_disc(i) != 0) && ok; }
        internal void Break() { Do(() => { throw new InvalidOperationException("test"); }); todo.Enqueue(() => Marshal.ReadInt32(new IntPtr(64))); }       // tests: a fault like one inside a core
    }

    // Sound for a game, with little delay. Follows Windows when another device is chosen, and does without one.
    class Speaker
    {
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IFinder { void Skip(); [PreserveSig] int Default(int flow, int role, out IDevice d); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDevice { [PreserveSig] int Activate(ref Guid id, int context, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); void Skip(); [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id); }
        [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IClient
        {
            [PreserveSig] int Initialize(int mode, uint flags, long length, long period, ref Wave f, IntPtr session); [PreserveSig] int GetBufferSize(out int n); void S3(); [PreserveSig] int GetCurrentPadding(out int n); void S5(); void S6(); void S7();
            [PreserveSig] int Start(); [PreserveSig] int Stop(); [PreserveSig] int Reset(); void S11(); [PreserveSig] int GetService(ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        }
        [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IRender { [PreserveSig] int GetBuffer(int n, out IntPtr p); [PreserveSig] int ReleaseBuffer(int n, int flags); }
        [StructLayout(LayoutKind.Sequential, Pack = 2)] struct Wave { public short Tag, Channels; public int Rate, Bytes; public short Block, Bits, Extra; }

        readonly int rate; readonly bool silent; IClient client; IRender render; string device; int room; bool going; readonly Stopwatch clock = Stopwatch.StartNew(); long looked = -5000; public string Bad; public bool Fresh;
        readonly double Least = .045, Most = .085; public double Aim;      // seconds of sound waiting: more for a game that runs dry again and again, and from the start for one known to be uneven
        public Speaker(int rate, bool silent, bool patient = false) { this.rate = rate; this.silent = silent; if (patient) { Least = .16; Most = .18; } Aim = Least; level = Least - .012; }
        static string Default(out IDevice d) { d = null; string id = null; var f = Devices.Finder(); if (((IFinder)f).Default(0, 0, out d) != 0 || d == null) return null; d.GetId(out id); return id; }
        void Look()
        {
            if (clock.ElapsedMilliseconds - looked < 2000) return; looked = clock.ElapsedMilliseconds; IDevice d = null;
            try
            {
                string id = Default(out d); if (id == null) { Close(); return; } if (client != null && id == device) return; Close(); object o; var iid = typeof(IClient).GUID; if (d.Activate(ref iid, 23, IntPtr.Zero, out o) != 0) return; var c = (IClient)o;
                var w = new Wave { Tag = 1, Channels = 2, Rate = rate, Bits = 16, Block = 4, Bytes = rate * 4 }; int e = c.Initialize(0, 0x88000000, Least > .1 ? 2500000 : 1200000, 0, ref w, IntPtr.Zero);           // Windows changes the rate where needed
                if (e != 0) { if (Bad == null) Store.Log("Sound: 0x" + e.ToString("X8") + " at " + rate); Bad = "0x" + e.ToString("X8"); Marshal.ReleaseComObject(c); return; }
                var r = typeof(IRender).GUID; c.GetBufferSize(out room); if (c.GetService(ref r, out o) != 0) return; client = c; render = (IRender)o; device = id; going = false;
            }
            catch (Exception e) { if (!(e is COMException || e is InvalidCastException)) throw; Store.Log("Sound: " + e.Message); Close(); }
            finally { if (d != null) Marshal.ReleaseComObject(d); }
        }
        // Gives the seconds of sound that wait to be played; the aim itself when there is no device. fit: how much longer the sound must be made, and then a little more or less to keep to the aim.
        public double Write(short[] data, int count, double fit = 1, bool stretch = false)
        {
            Look(); if (client == null) return Aim; int wait; if (client.GetCurrentPadding(out wait) != 0) { Close(); return Aim; }
            if (stretch) { level += (wait / (double)rate - level) * .05; data = Stretch(data, ref count, fit * (1 + Math.Max(-.005, Math.Min(.005, (Aim - .012 - level) * .15)))); }
            else if (going)
            {
                // By the clock: almost dry, because the game cannot keep up. Then it is played a little slower for a moment, which the ear forgives more easily than a hole. Once begun, all sound goes this way, for the change must not click.
                double low = .018 + Math.Max(0, Aim - Least) * .9, to = Math.Max(0, Math.Min(.15, (low - wait / (double)rate) / low * .3)); slower += (to - slower) * .5; if (slower < .0005) slower = 0; if (slower > 0 || bent) { bent = true; data = Stretch(data, ref count, 1 + slower); }
            }
            int n = count / 2;
            if (still++ > 600) { still = 0; if (ran > 0) ran--; else if (Aim > Least) Aim = Math.Max(Least, Aim - .004); } if (!going || wait == 0) { still = 0; int gap = Math.Max(0, (int)(rate * Aim) - n); if (going) { Dry++; ran = Math.Min(ran + 1, 8); if (ran > 2 && !stretch) Aim = Math.Min(Most, Aim + .008); } Put(null, gap); wait += gap; level = Aim - .012; }
            n = Math.Min(n, room - wait); if (n > 0) Put(data, n); if (!going) { client.Start(); going = Fresh = true; } return (wait + n) / (double)rate;
        }
        double slower; bool bent; int still; public int Dry; double level, phase; int ran; readonly double[] past = new double[6]; short[] longer = new short[8192];      // past: the last three samples, left and right
        internal short[] Stretch(short[] d, ref int count, double by)
        {
            int n = count / 2, o = 0; double step = 1 / by; if (longer.Length < (int)(count * by) + 16) longer = new short[(int)(count * by) + 1024]; if (n == 0) return d;
            for (int ch = 0; ch < 2; ch++)
            {
                double at = phase; o = 0; Func<int, double> s = i => i < 3 ? past[i * 2 + ch] : d[(i - 3) * 2 + ch];
                for (; at < n; at += step, o++) { int i = (int)at; double t = at - i, a = s(i), b = s(i + 1), c = s(i + 2), e = s(i + 3), v = b + .5 * t * (c - a + t * (2 * a - 5 * b + 4 * c - e + t * (3 * (b - c) + e - a))); longer[o * 2 + ch] = (short)Math.Max(-32768, Math.Min(32767, v)); }
                double x = s(n), y = s(n + 1), z = s(n + 2); past[ch] = x; past[2 + ch] = y; past[4 + ch] = z; if (ch == 1) phase = at - n;
            }
            count = o * 2; return longer;
        }
        // The player's own volume for games. The ear hears steps evenly when they are squared, and a change glides so that it does not click.
        public static volatile bool Mute; public volatile bool Down; double gain = -1, sunk;      // Down: the game is about to rest
        // A game's sound rises together with its picture. The first moment stays silent, as a console being switched on, or put back to a kept place, can crackle. Age: seconds of sound so far.
        public double Age; const double Rise = Display.Rise / 1000.0, Hush = .4;
        void Loud(short[] d, int n)
        {
            double to = Mute ? 0 : Math.Max(0, Math.Min(100, Store.Settings.GameVolume)) / 100.0; to *= to; if (Age < Rise) { Age += n / (double)rate; double up = Math.Max(0, Math.Min(1, (Age - Hush) / (Rise - Hush))); to *= up * up; } sunk = Math.Max(0, Math.Min(1, sunk + (Down ? 1 : -1) * n / (double)rate / .12)); to *= (1 - sunk) * (1 - sunk); if (gain < 0) gain = to; if (gain == 1 && to == 1) return;
            double step = (to - gain) / n; for (int i = 0; i < n; i++) { gain += step; d[i * 2] = (short)(d[i * 2] * gain); d[i * 2 + 1] = (short)(d[i * 2 + 1] * gain); } gain = to;
        }
        void Put(short[] data, int n) { if (data != null && n > 0) Loud(data, n); IntPtr p; if (n <= 0 || render.GetBuffer(n, out p) != 0) return; if (data != null && !silent) Marshal.Copy(data, 0, p, n * 2); render.ReleaseBuffer(n, data == null || silent ? 2 : 0); }
        public void Rest() { if (client == null || !going) return; client.Stop(); client.Reset(); going = false; }
        public void Close() { if (client != null) { client.Stop(); Marshal.ReleaseComObject(render); Marshal.ReleaseComObject(client); } client = null; render = null; going = false; }
    }
}
