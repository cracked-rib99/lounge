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
        [StructLayout(LayoutKind.Sequential)] struct Shape { public uint Wide, High, MostWide, MostHigh; public float Aspect; }
        [StructLayout(LayoutKind.Sequential)] struct AvInfo { public Shape Shape; public double Fps, Rate; }
        [StructLayout(LayoutKind.Sequential)] struct Variable { public IntPtr Key, Value; }
        [UnmanagedFunctionPointer(C)] [return: MarshalAs(UnmanagedType.I1)] delegate bool EnvCall(uint what, IntPtr data);
        [UnmanagedFunctionPointer(C)] delegate void VideoCall(IntPtr data, uint wide, uint high, UIntPtr pitch);
        [UnmanagedFunctionPointer(C)] delegate void SampleCall(short left, short right);
        [UnmanagedFunctionPointer(C)] delegate UIntPtr BatchCall(IntPtr data, UIntPtr frames);
        [UnmanagedFunctionPointer(C)] delegate void PollCall();
        [UnmanagedFunctionPointer(C)] delegate short StateCall(uint port, uint device, uint index, uint id);
        [UnmanagedFunctionPointer(C)] delegate void SetCall(IntPtr f);
        [UnmanagedFunctionPointer(C)] delegate void Plain();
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
        [DllImport("winmm.dll")] static extern int timeBeginPeriod(int ms);
        [DllImport("winmm.dll")] static extern int timeEndPeriod(int ms);

        public class Choice { public string Key, Text; public string[] Values; }
        public static bool Silent;                                   // tests make no sound
        static readonly object one = new object();                    // cores keep their things in one place, so only one may be open

        public string Name; public readonly List<Choice> Choices = new List<Choice>();
        public Func<string, string> Want;                             // the chosen value of an option, or null
        public Func<int, int, short> Button;                          // port and button; 1 when held
        public Action Poll; public Func<bool> Go; public Action<string> Ended;      // Ended: null, or what went wrong. On the core's thread
        public volatile bool Fast, Changed; public double Aspect = 4 / 3.0; public double Fps; public long Frames; public double Rate, Fill;
        // The latest picture.
        public readonly object Gate = new object(); public byte[] Picture = new byte[0]; public int Wide, High, Pitch, Fresh; public PixelFormat Format = PixelFormats.Bgr555;

        IntPtr dll; EnvCall env; VideoCall video; SampleCall sample; BatchCall batch; PollCall poll; StateCall state; Shape shape;
        readonly List<IntPtr> texts = new List<IntPtr>(); readonly Dictionary<string, IntPtr> known = new Dictionary<string, IntPtr>();
        short[] sound = new short[8192]; int sounds; volatile bool stop; Thread thread; readonly ConcurrentQueue<Action> todo = new ConcurrentQueue<Action>();
        string file, rom, saves, system; byte[] kept; Speaker speaker;
        T F<T>(string name) where T : class { var p = GetProcAddress(dll, name); if (p == IntPtr.Zero) throw new InvalidDataException(Path.GetFileName(file) + " has no " + name); return Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T; }
        IntPtr Text(string s) { IntPtr p; if (known.TryGetValue(s, out p)) return p; var b = Encoding.UTF8.GetBytes(s + "\0"); p = Marshal.AllocHGlobal(b.Length); Marshal.Copy(b, 0, p, b.Length); texts.Add(p); return known[s] = p; }
        static string Read(IntPtr p) { if (p == IntPtr.Zero) return null; int n = 0; while (Marshal.ReadByte(p, n) != 0) n++; var b = new byte[n]; Marshal.Copy(p, b, 0, n); return Encoding.UTF8.GetString(b); }

        public Core(string file) { this.file = file; }
        void Open(string system, string saves)
        {
            this.system = system; this.saves = saves; Directory.CreateDirectory(system); Directory.CreateDirectory(saves);
            dll = LoadLibraryExW(file, IntPtr.Zero, 0x1100); if (dll == IntPtr.Zero) throw new InvalidDataException(Path.GetFileName(file) + " could not be loaded (" + Marshal.GetLastWin32Error() + ")");      // looks for what it needs beside itself and in Windows only
            env = Env; video = Video; sample = Sample; batch = Batch; poll = () => { }; state = State; F<SetCall>("retro_set_environment")(Marshal.GetFunctionPointerForDelegate(env));
        }
        void Shut() { if (dll != IntPtr.Zero) FreeLibrary(dll); dll = IntPtr.Zero; foreach (var p in texts) Marshal.FreeHGlobal(p); texts.Clear(); known.Clear(); }

        // What can be set, without a game. Null while a game has the core.
        public static List<Choice> Ask(string file, string system, string saves)
        {
            if (!Monitor.TryEnter(one)) return null; var c = new Core(file); try { c.Open(system, saves); c.F<Plain>("retro_init")(); c.F<Plain>("retro_deinit")(); return c.Choices; } finally { c.Shut(); Monitor.Exit(one); }
        }

        // Starts on a thread of its own. ready is called there: null, or what went wrong.
        public void Start(string rom, string system, string saves, Action<string> ready)
        {
            this.rom = rom; thread = new Thread(() => { string e = null; lock (one) { try { e = Life(system, saves, ready); } finally { timeEndPeriod(1); if (speaker != null) speaker.Close(); } } if (Ended != null) Ended(e); }) { IsBackground = true, Name = "core", Priority = ThreadPriority.AboveNormal }; timeBeginPeriod(1); thread.Start();
        }
        public bool Stop(int wait) { stop = true; return thread == null || thread.Join(wait); }
        // Does something between two frames, and waits for it.
        public bool Do(Action a) { if (thread == null || !thread.IsAlive) return false; var done = new ManualResetEventSlim(); Exception bad = null; todo.Enqueue(() => { try { a(); } catch (Exception e) { bad = e; } finally { done.Set(); } }); if (!done.Wait(4000)) return false; if (bad != null) { Store.Log("Core: " + bad.Message); return false; } return true; }

        [HandleProcessCorruptedStateExceptions]                       // a fault inside the core ends the game, not Lounge
        string Life(string system, string saves, Action<string> ready)
        {
            bool open = false, told = false; string temp = null; var pins = new List<GCHandle>();
            try
            {
                if (!File.Exists(rom)) throw new FileNotFoundException(Path.GetFileName(rom) + " is not there any more");
                Open(system, saves); F<Plain>("retro_init")(); F<SetCall>("retro_set_video_refresh")(Marshal.GetFunctionPointerForDelegate(video)); F<SetCall>("retro_set_audio_sample")(Marshal.GetFunctionPointerForDelegate(sample)); F<SetCall>("retro_set_audio_sample_batch")(Marshal.GetFunctionPointerForDelegate(batch)); F<SetCall>("retro_set_input_poll")(Marshal.GetFunctionPointerForDelegate(poll)); F<SetCall>("retro_set_input_state")(Marshal.GetFunctionPointerForDelegate(state));
                SysInfo si; F<SysCall>("retro_get_system_info")(out si); Name = Read(si.Name); string path = rom; byte[] data = null;
                if (rom.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    var types = (Read(si.Types) ?? "").Split('|'); using (var z = ZipFile.OpenRead(rom)) { var x = z.Entries.FirstOrDefault(n => types.Contains(Path.GetExtension(n.Name).TrimStart('.').ToLowerInvariant())); if (x == null || x.Length > 1 << 28) throw new InvalidDataException("There is no game in " + Path.GetFileName(rom)); using (var s = x.Open()) { var m = new MemoryStream(); s.CopyTo(m); data = m.ToArray(); } path = temp = Path.Combine(saves, "unpacked" + Path.GetExtension(x.Name)); if (si.Path) File.WriteAllBytes(temp, data); }
                }
                else if (!si.Path) data = File.ReadAllBytes(rom);
                var g = new GameInfo { Path = Text(path) }; if (!si.Path) { var pin = GCHandle.Alloc(data, GCHandleType.Pinned); pins.Add(pin); g.Data = pin.AddrOfPinnedObject(); g.Size = (UIntPtr)data.Length; }
                if (!F<LoadCall>("retro_load_game")(ref g)) throw new InvalidDataException(Name + " cannot play this file"); open = true;
                AvInfo av; F<AvCall>("retro_get_system_av_info")(out av); shape = av.Shape; Aspect = Ratio(); Fps = av.Fps > 10 && av.Fps < 300 ? av.Fps : 60; Rate = av.Rate; LoadSave();
                speaker = new Speaker((int)Math.Round(av.Rate), Silent); told = true; ready(null); Loop(); Flush(); Store.Log("Played " + Pace); return null;
            }
            catch (Exception e)
            {
                Store.Log("Core " + Path.GetFileName(file) + ": " + e.GetType().Name + ": " + e.Message); string say = e is InvalidDataException || e is IOException ? e.Message : (Name ?? "The player") + " stopped working"; if (!(e is InvalidDataException || e is IOException)) dll = IntPtr.Zero;      // what is left of it cannot be trusted, so it stays where it is
                if (!told) { ready(say); return say; } return say;
            }
            finally
            {
                try { if (Screen != null) Screen.Close(); } catch (Exception e) { Store.Log("Display: " + e.Message); }
                try { if (dll != IntPtr.Zero) { if (open) F<Plain>("retro_unload_game")(); F<Plain>("retro_deinit")(); } } catch (Exception e) { Store.Log("Core: " + e.Message); dll = IntPtr.Zero; }
                foreach (var p in pins) p.Free(); if (dll != IntPtr.Zero) Shut(); if (temp != null) try { File.Delete(temp); } catch (IOException) { }
            }
        }
        double Ratio() { return shape.Aspect > 0 ? shape.Aspect : shape.High == 0 ? 4 / 3.0 : shape.Wide / (double)shape.High; }

        public Display Screen;                                        // draws in step with the screen; without it, whoever shows Picture keeps the time
        public string Pace = "";                                      // how it went, for the log
        void Loop()
        {
            var run = F<Plain>("retro_run"); var clock = Stopwatch.StartNew(); double next = 0, tick = Stopwatch.Frequency, last = 0, apart = -1; long saved = 0, step = 0, late = 0, free = 0; bool ran = false; var gaps = new List<double>(); double hz = 0; bool never = false;
            while (!stop)
            {
                Action a; while (todo.TryDequeue(out a)) { a(); next = last = 0; }
                if (Go != null && !Go()) { if (ran) { ran = false; speaker.Rest(); Flush(); } if (Screen != null && Screen.Stale()) Screen.Show(this, 0); Thread.Sleep(8); next = last = 0; gaps.Clear(); continue; }
                double now = clock.ElapsedTicks / tick; hz = Screen == null || Screen.Failed ? 0 : Screen.Hertz(); int every = (int)Math.Round(hz / Fps);
                // A screen that shows 60, 120, 180 or 240 pictures a second sets the pace, so each frame stays equally long. Any other gets each frame when it is due.
                bool along = every >= 1 && every <= 4 && Math.Abs(hz / every / Fps - 1) < .012 && !Fast && !never && now > apart; double due = along ? last + .6 / Fps : next;
                if (!along) { if (next == 0 || now - next > .1) due = next = now; }
                while ((now = clock.ElapsedTicks / tick) < due) if (due - now > .002) Thread.Sleep(1); else Thread.SpinWait(40);
                if (along && last > 0) { gaps.Add(now - last); if (now - last > (every + .5) / hz) late++; if (gaps.Count == 45) { gaps.Sort(); double mid = gaps[22] * hz / every; gaps.Clear(); if (Math.Abs(mid - 1) > .08) { never = mid < 1; apart = now + 20; next = 0; if (free == 0) Store.Log("Display: the screen does not set the pace (" + mid.ToString("0.00") + ")"); } } }
                // Too quick means nothing holds the pictures back, as on a screen with a variable refresh rate: every new try would make the game race for a moment, so there is none.
                last = now; if (along) step++; else free++;
                ran = true; if (Poll != null) Poll(); int times = Fast ? 4 : 1; for (int i = 0; i < times; i++) { sounds = 0; run(); Frames++; }
                // The sound card has a clock of its own. Along with the screen, the sound is stretched by a hair to fit; else the game follows it.
                double fill = Fill = speaker.Write(sound, sounds, along ? Fps * every / hz : 1, along);
                if (Screen != null && !Screen.Show(this, along ? every : 0) && along) { apart = now + .2; gaps.Clear(); } if (along) next = 0; else next += 1 / Fps * (1 + Math.Max(-.005, Math.Min(.005, (fill - .045) * .12)));
                if (clock.ElapsedMilliseconds - saved > 5000) { saved = clock.ElapsedMilliseconds; Flush(); }
                if (speaker.Fresh) { speaker.Fresh = false; next = last = 0; }      // opening the sound took a moment that need not be caught up
            }
            Pace = Fps.ToString("0.00") + " frames a second on " + hz.ToString("0.##") + " Hz: " + step + " in step, " + late + " of them late, " + free + " by the clock, sound ran dry " + speaker.Dry + " times";
        }

        // ---- what the core asks for
        [HandleProcessCorruptedStateExceptions]
        bool Env(uint what, IntPtr data)
        {
            try
            {
                switch (what & 0xFFFF)
                {
                    case 3: Marshal.WriteByte(data, 1); return true;                                                                      // the same picture may be sent twice as "no change"
                    case 6: Store.Log("Core: " + Read(Marshal.ReadIntPtr(data))); return true;
                    case 9: Marshal.WriteIntPtr(data, Text(system)); return true;
                    case 31: Marshal.WriteIntPtr(data, Text(saves)); return true;
                    case 10: int f = Marshal.ReadInt32(data); if (f < 0 || f > 2) return false; Format = f == 0 ? PixelFormats.Bgr555 : f == 1 ? PixelFormats.Bgr32 : PixelFormats.Bgr565; return true;
                    case 15: var v = (Variable)Marshal.PtrToStructure(data, typeof(Variable)); string key = Read(v.Key); var c = Choices.FirstOrDefault(x => x.Key == key); if (c == null) return false; string want = Want == null ? null : Want(key); v.Value = Text(want != null && c.Values.Contains(want) ? want : c.Values[0]); Marshal.StructureToPtr(v, data, false); return true;
                    case 16:
                        Choices.Clear(); for (int size = Marshal.SizeOf(typeof(Variable)), i = 0; ; i++) { var o = (Variable)Marshal.PtrToStructure(data + i * size, typeof(Variable)); if (o.Key == IntPtr.Zero) break; string t = Read(o.Value) ?? ""; int at = t.IndexOf(';'); if (at > 0) Choices.Add(new Choice { Key = Read(o.Key), Text = t.Substring(0, at).Trim(), Values = t.Substring(at + 1).TrimStart().Split('|') }); } return true;
                    case 17: Marshal.WriteByte(data, (byte)(Changed ? 1 : 0)); Changed = false; return true;
                    case 32: var av = (AvInfo)Marshal.PtrToStructure(data, typeof(AvInfo)); shape = av.Shape; Aspect = Ratio(); if (av.Fps > 10 && av.Fps < 300) Fps = av.Fps; if (speaker != null && Math.Abs(av.Rate - Rate) > 1) { speaker.Close(); speaker = new Speaker((int)Math.Round(av.Rate), Silent); } Rate = av.Rate; return true;
                    case 37: shape = (Shape)Marshal.PtrToStructure(data, typeof(Shape)); Aspect = Ratio(); return true;
                    case 39: Marshal.WriteInt32(data, 0); return true;                                                                    // English
                    case 52: Marshal.WriteInt32(data, 0); return true;                                                                    // options in the plain form of case 16
                    case 8: case 11: case 18: case 34: case 35: case 36: return (what & 0xFFFF) != 36;
                    default: return false;
                }
            }
            catch (Exception e) { Store.Log("Core: " + e.Message); return false; }
        }
        void Video(IntPtr data, uint wide, uint high, UIntPtr pitch)
        {
            if (data == IntPtr.Zero || data == new IntPtr(-1) || wide == 0 || high == 0) return; int n = (int)pitch * (int)high;
            lock (Gate) { if (Picture.Length < n) Picture = new byte[n]; Marshal.Copy(data, Picture, 0, n - (int)pitch + (int)wide * Format.BitsPerPixel / 8); Wide = (int)wide; High = (int)high; Pitch = (int)pitch; Fresh++; }
        }
        void Sample(short l, short r) { if (sounds + 2 > sound.Length) return; sound[sounds++] = l; sound[sounds++] = r; }
        UIntPtr Batch(IntPtr data, UIntPtr frames) { int n = (int)frames * 2; if (sounds + n > sound.Length) Array.Resize(ref sound, (sounds + n) * 2); Marshal.Copy(data, sound, sounds, n); sounds += n; return frames; }
        short State(uint port, uint device, uint index, uint id) { return (device & 0xFF) == 1 && port < 2 && id < 16 && Button != null ? Button((int)port, (int)id) : (short)0; }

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
        public bool Keep(int slot)
        {
            bool ok = false; return Do(() => { int n = (int)F<SizeCall>("retro_serialize_size")(); if (n == 0) return; var b = new byte[n]; var pin = GCHandle.Alloc(b, GCHandleType.Pinned); try { ok = F<KeepCall>("retro_serialize")(pin.AddrOfPinnedObject(), (UIntPtr)n); } finally { pin.Free(); } if (ok) Write(StateFile(slot), b); }) && ok;
        }
        public bool Fetch(int slot)
        {
            bool ok = false; string f = StateFile(slot); return File.Exists(f) && Do(() => { var b = File.ReadAllBytes(f); var pin = GCHandle.Alloc(b, GCHandleType.Pinned); try { ok = F<KeepCall>("retro_unserialize")(pin.AddrOfPinnedObject(), (UIntPtr)b.Length); } finally { pin.Free(); } }) && ok;
        }
        public bool Reset() { return Do(() => F<Plain>("retro_reset")()); }
        internal void Break() { Do(() => { throw new InvalidOperationException("test"); }); todo.Enqueue(() => Marshal.ReadInt32(new IntPtr(64))); }       // tests: a fault like one inside a core
    }

    // Sound for a game, with little delay. Follows Windows when another device is chosen, and does without one.
    class Speaker
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Finder { }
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
        const double Aim = .045;                                      // seconds of sound waiting
        public Speaker(int rate, bool silent) { this.rate = rate; this.silent = silent; }
        static string Default(out IDevice d) { d = null; string id = null; var f = new Finder(); try { if (((IFinder)f).Default(0, 0, out d) != 0 || d == null) return null; d.GetId(out id); return id; } finally { Marshal.ReleaseComObject(f); } }
        void Look()
        {
            if (clock.ElapsedMilliseconds - looked < 2000) return; looked = clock.ElapsedMilliseconds; IDevice d = null;
            try
            {
                string id = Default(out d); if (id == null) { Close(); return; } if (client != null && id == device) return; Close(); object o; var iid = typeof(IClient).GUID; if (d.Activate(ref iid, 23, IntPtr.Zero, out o) != 0) return; var c = (IClient)o;
                var w = new Wave { Tag = 1, Channels = 2, Rate = rate, Bits = 16, Block = 4, Bytes = rate * 4 }; int e = c.Initialize(0, 0x88000000, 1200000, 0, ref w, IntPtr.Zero);           // Windows changes the rate where needed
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
            if (stretch) { level += (wait / (double)rate - level) * .05; data = Stretch(data, ref count, fit * (1 + Math.Max(-.005, Math.Min(.005, (Aim - .012 - level) * .15)))); } int n = count / 2;
            if (!going || wait == 0) { int gap = Math.Max(0, (int)(rate * Aim) - n); if (going) Dry++; Put(null, gap); wait += gap; level = Aim - .012; }
            n = Math.Min(n, room - wait); if (n > 0) Put(data, n); if (!going) { client.Start(); going = Fresh = true; } return (wait + n) / (double)rate;
        }
        public int Dry; double level = Aim - .012, phase; readonly double[] past = new double[6]; short[] longer = new short[8192];      // past: the last three samples, left and right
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
        void Put(short[] data, int n) { IntPtr p; if (n <= 0 || render.GetBuffer(n, out p) != 0) return; if (data != null && !silent) Marshal.Copy(data, 0, p, n * 2); render.ReleaseBuffer(n, data == null || silent ? 2 : 0); }
        public void Rest() { if (client == null || !going) return; client.Stop(); client.Reset(); going = false; }
        public void Close() { if (client != null) { client.Stop(); Marshal.ReleaseComObject(render); Marshal.ReleaseComObject(client); } client = null; render = null; going = false; }
    }
}
