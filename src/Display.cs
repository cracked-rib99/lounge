using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Lounge
{
    // The picture of a game Lounge plays itself, drawn with Direct3D straight from the game's thread and in step with the screen. WPF draws at its own pace, which leaves
    // some frames up too long and drops others. This is a window inside Lounge's window, so nothing of Lounge can be drawn over it.
    class Display : HwndHost
    {
        [StructLayout(LayoutKind.Sequential)] struct SwapDesc { public int Wide, High, Num, Den, Format, Order, Scaling, Count, Quality, Usage, Buffers; public IntPtr Window; public int Windowed, Effect, Flags; }
        [StructLayout(LayoutKind.Sequential)] internal struct TexDesc { public int Wide, High, Mips, Array, Format, Count, Quality, Usage, Bind, Cpu, Misc; }
        [StructLayout(LayoutKind.Sequential)] internal struct BufDesc { public int Size, Usage, Bind, Cpu, Misc, Stride; }
        [StructLayout(LayoutKind.Sequential)] struct SampDesc { public int Filter, U, V, W; public float Bias; public int Aniso, Compare; public float B0, B1, B2, B3, Min, Max; }
        [StructLayout(LayoutKind.Sequential)] struct View { public float X, Y, W, H, Near, Far; }
        [StructLayout(LayoutKind.Sequential)] struct Mapped { public IntPtr Data; public int Row, Depth; }
        [StructLayout(LayoutKind.Sequential)] struct Box { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Monitor { public int Size; public Box A, W; public int Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; }
        [DllImport("d3d11.dll")] static extern int D3D11CreateDeviceAndSwapChain(IntPtr adapter, int type, IntPtr sw, int flags, IntPtr levels, int n, int sdk, ref SwapDesc d, out IntPtr chain, out IntPtr device, out int level, out IntPtr context);
        [DllImport("d3dcompiler_47.dll", CharSet = CharSet.Ansi)] internal static extern int D3DCompile(byte[] text, UIntPtr size, string name, IntPtr defines, IntPtr include, string entry, string target, int f1, int f2, out IntPtr code, out IntPtr errors);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateWindowExW(int ex, string cls, string name, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr p);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out Box r);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, int f);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfoW(IntPtr m, ref Monitor i);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsW(string name, int mode, byte[] dev);
        delegate int Make4(IntPtr o, ref TexDesc d, IntPtr data, out IntPtr r); delegate int MakeB(IntPtr o, ref BufDesc d, IntPtr data, out IntPtr r); delegate int MakeS(IntPtr o, ref SampDesc d, out IntPtr r);
        delegate int MakeV(IntPtr o, IntPtr res, IntPtr desc, out IntPtr r); delegate int MakeP(IntPtr o, IntPtr code, IntPtr size, IntPtr link, out IntPtr r); delegate IntPtr Ptr(IntPtr o); delegate int Rel(IntPtr o); delegate int Int1(IntPtr o, int a); delegate int Int2(IntPtr o, int a, int b);
        delegate int GetA(IntPtr o, out IntPtr r); delegate int MakeC(IntPtr o, IntPtr device, ref SwapDesc d, out IntPtr r); delegate int Query(IntPtr o, ref Guid id, out IntPtr r); delegate int GetB(IntPtr o, int i, ref Guid id, out IntPtr r); delegate int Resize(IntPtr o, int n, int w, int h, int f, int flags); delegate int Assoc(IntPtr o, IntPtr w, int f);
        delegate void SetN(IntPtr o, int at, int n, ref IntPtr v); delegate void SetP(IntPtr o, IntPtr s, IntPtr a, int n); delegate void SetT(IntPtr o, int n, ref IntPtr v, IntPtr depth); delegate void SetV(IntPtr o, int n, ref View v); delegate void Void1(IntPtr o, int a); delegate void VoidP(IntPtr o, IntPtr a); delegate void Void2(IntPtr o, int a, int b);
        delegate void Update(IntPtr o, IntPtr res, int sub, IntPtr box, IntPtr data, int row, int depth); delegate void Copy(IntPtr o, IntPtr to, IntPtr from); delegate int Map(IntPtr o, IntPtr r, int sub, int type, int flags, out Mapped m); delegate void Unmap(IntPtr o, IntPtr r, int sub); delegate void Plain(IntPtr o); delegate int MakeQ(IntPtr o, int[] d, out IntPtr r); delegate int Data(IntPtr o, IntPtr q, out int v, int size, int flags);

        static readonly System.Collections.Concurrent.ConcurrentDictionary<Tuple<IntPtr, Type>, Delegate> calls = new System.Collections.Concurrent.ConcurrentDictionary<Tuple<IntPtr, Type>, Delegate>();       // a method of a COM object by its place in the table
        internal static T V<T>(IntPtr o, int slot) where T : class { var p = Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), slot * IntPtr.Size); var key = Tuple.Create(p, typeof(T)); Delegate d; if (!calls.TryGetValue(key, out d)) calls[key] = d = Marshal.GetDelegateForFunctionPointer(p, typeof(T)); return d as T; }
        internal static void Free(ref IntPtr p) { if (p != IntPtr.Zero) V<Rel>(p, 2)(p); p = IntPtr.Zero; }
        static void Ok(int r, string what) { if (r < 0) throw new COMException(what, r); }

        // Every pixel of the game gets the same width, whatever the size: only the edge between two is blended. Smooth blends all of it.
        const string Shader = @"Texture2D t : register(t0); SamplerState s : register(s0); cbuffer c : register(b0) { float2 src; float2 scale; float smooth; float level; float2 part; float lines; float dark; float bright; float rim; };
struct P { float4 at : SV_Position; float2 uv : TEXCOORD0; };
P vs(uint i : SV_VertexID) { P p; p.uv = float2((i << 1) & 2, i & 2); p.at = float4(p.uv * float2(2, -2) + float2(-1, 1), 0, 1); return p; }
float4 ps(P p) : SV_Target { float2 x = p.uv * src; float2 f = frac(x) - .5; float2 flat = .5 - .5 / scale; float2 e = (f - clamp(f, -flat, flat)) * scale + .5; float2 at = min(smooth > 0 ? p.uv : (floor(x) + e) / src, 1 - .5 / src); if (part.y < 0) at.y = 1 - at.y; at *= abs(part); float3 c = t.Sample(s, at).rgb;
if (lines > 0) { float gap = pow(.5 + .5 * cos(6.2831853 * (p.at.y - (lines == 3 ? .5 : 0)) / lines), 1.5); c = saturate(c * bright * (1 - dark * gap * (1 - .45 * dot(c, float3(.299, .587, .114))))); }     // what is bright glows into the gap, as on a tube
float2 edge = min(p.uv, 1 - p.uv) / fwidth(p.uv); edge = smoothstep(rim * .2, rim, edge); c *= edge.x * edge.y;      // cores leave seams along the edge of an enlarged picture: its last pixels fade into black
return float4(c * level, 1); }";

        IntPtr window, chain, device, context, target, texture, view, sampler, constants, vs, ps; int wide, high, texWide, texHigh, tries; byte[] pixels = new byte[0]; readonly float[] numbers = new float[12]; double hertz; long asked; readonly Stopwatch clock = Stopwatch.StartNew(); long shown = -1; bool smoothed, hard; volatile bool failed;
        public bool Failed { get { return failed; } }                 // then WPF draws
        const float Rim = .0095f;                                     // how far the dark edge reaches in, of the height: 20 pixels in 4K, of which 4 are black
        public const int Rise = 3000;                                 // a game comes out of the dark, in ms from its first picture; it runs as usual meanwhile
        public const int Fall = 420; long fell = -1; public void Sink() { System.Threading.Interlocked.Exchange(ref fell, clock.ElapsedMilliseconds); }      // and goes back into it when the player leaves
        float Sunk { get { long f = System.Threading.Interlocked.Read(ref fell); float t = f < 0 ? 0 : Math.Min(1, (clock.ElapsedMilliseconds - f) / (float)Fall); return t * t * (3 - 2 * t); } }
        public bool Used { get { return shown >= 0; } }
        public Display() { IsHitTestVisible = false; Focusable = false; }
        protected override HandleRef BuildWindowCore(HandleRef parent) { window = CreateWindowExW(0, "static", "", 0x40000000 | 0x10000000 | 0x04000000 | 4, 0, 0, 8, 8, parent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); return new HandleRef(this, window); }        // lets the mouse through
        [StructLayout(LayoutKind.Sequential)] struct Paint { public IntPtr Dc; public int Erase; public Box R; public int A, B, C0, C1, C2, C3, C4, C5, C6, C7; }
        [DllImport("user32.dll")] static extern IntPtr BeginPaint(IntPtr h, out Paint p); [DllImport("user32.dll")] static extern bool EndPaint(IntPtr h, ref Paint p); [DllImport("user32.dll")] static extern int FillRect(IntPtr dc, ref Box r, IntPtr brush); [DllImport("gdi32.dll")] static extern IntPtr GetStockObject(int n);
        // Black until the first picture; the frame colour Windows would use is grey.
        protected override IntPtr WndProc(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool done)
        {
            if (msg == 0x14) { done = true; return new IntPtr(1); }
            if (msg == 0x0F) { Paint p; Box r; var dc = BeginPaint(h, out p); GetClientRect(h, out r); FillRect(dc, ref r, GetStockObject(4)); EndPaint(h, ref p); done = true; return IntPtr.Zero; }
            return base.WndProc(h, msg, w, l, ref done);
        }
        protected override void DestroyWindowCore(HandleRef h) { window = IntPtr.Zero; DestroyWindow(h.Handle); }

        // ---- on the game's thread from here
        // How often the screen shows a picture in a second; Windows rounds 59.94 down.
        public double Hertz()
        {
            if (hertz > 0 && clock.ElapsedMilliseconds - asked < 3000) return hertz; asked = clock.ElapsedMilliseconds; var m = new Monitor { Size = Marshal.SizeOf(typeof(Monitor)) }; var b = new byte[220]; b[68] = 220; double old = hertz; hertz = 0; if (GetMonitorInfoW(MonitorFromWindow(window, 2), ref m) && EnumDisplaySettingsW(m.Name, -1, b)) hertz = BitConverter.ToInt32(b, 184);
            if ((hertz + 1) % 60 == 0 || hertz == 143) hertz = (hertz + 1) * 1000 / 1001; return hertz;
        }
        // The core's own device when it draws with one: its picture cannot leave the card it is on.
        void Open(Core core)
        {
            Box r; GetClientRect(window, out r); wide = Math.Max(8, r.R); high = Math.Max(8, r.B); var d = new SwapDesc { Wide = wide, High = high, Format = 87, Count = 1, Usage = 0x20, Buffers = 3, Window = window, Windowed = 1, Effect = 4 }; int level;
            var id = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c"); IntPtr p; if (core.Hard) Inside.co_card(out device, out context);
            if (device != IntPtr.Zero)
            {
                V<Rel>(device, 1)(device); V<Rel>(context, 1)(context); IntPtr card = IntPtr.Zero, maker = IntPtr.Zero; Ok(V<Query>(device, 0)(device, ref id, out p), "device");
                try { Ok(V<GetA>(p, 7)(p, out card), "adapter"); id = new Guid("7b7166ec-21c7-44ae-b21a-c9ae321ae369"); Ok(V<Query>(card, 6)(card, ref id, out maker), "factory"); Ok(V<MakeC>(maker, 10)(maker, device, ref d, out chain), "swap chain"); } finally { Free(ref maker); Free(ref card); Free(ref p); }
            }
            else Ok(D3D11CreateDeviceAndSwapChain(IntPtr.Zero, 1, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7, ref d, out chain, out device, out level, out context), "Direct3D");
            id = new Guid("77db970f-6276-48ba-ba28-070143b4392c"); if (V<Query>(device, 0)(device, ref id, out p) >= 0) { V<Int1>(p, 12)(p, 1); Free(ref p); }                  // one picture waiting at most, so a press shows soon
            id = new Guid("7b7166ec-21c7-44ae-b21a-c9ae321ae369"); if (V<Query>(chain, 6)(chain, ref id, out p) >= 0) { V<Assoc>(p, 8)(p, window, 3); Free(ref p); }                       // Alt + Enter is not for DXGI
            vs = Compile("vs", "vs_4_0", 12); ps = Compile("ps", "ps_4_0", 15); var s = new SampDesc { Filter = 0x14, U = 3, V = 3, W = 3, Compare = 1, Aniso = 1, Max = float.MaxValue }; Ok(V<MakeS>(device, 23)(device, ref s, out sampler), "sampler"); var c = new BufDesc { Size = 48, Bind = 4 }; Ok(V<MakeB>(device, 3)(device, ref c, IntPtr.Zero, out constants), "constants"); Target();
        }
        // Keeps a screen with a variable refresh rate (FreeSync) at full speed while the menus are open. Such a screen waits for Lounge and WPF waits for the screen, and together
        // they sink to some 20 pictures a second. A single black pixel, shown anew again and again, sets the pace. It has to be inside Lounge's window: in one of its own it makes things worse.
        // Three pictures may wait in line, and it rests after a quick one. All measured on such a screen: with one in line, without the rest, or at 40 a second the screen stood still at times.
        // At rest 60 a second are best: at 114 Lounge missed a few refreshes every second. But after a late picture the screen can stay at those 60 for a while, so it is 80 whenever something happens or that begins.
        internal class Pacer
        {
            [DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")] static extern int Finer(int ms); [DllImport("winmm.dll", EntryPoint = "timeEndPeriod")] static extern int Coarser(int ms);
            readonly IntPtr owner; IntPtr window; readonly System.Threading.ManualResetEventSlim go = new System.Threading.ManualResetEventSlim(); System.Threading.Thread thread; public volatile int Shown;
            static volatile int hurried = Environment.TickCount - 60000; public static void Hurry() { hurried = Environment.TickCount; }      // something moves, or several pictures in a row came late
            public Pacer(IntPtr owner) { this.owner = owner; }
            // On the window's thread.
            public void Run(bool on)
            {
                if (!on) { go.Reset(); return; } if (thread == null) { window = CreateWindowExW(0, "static", "", 0x40000000 | 0x10000000 | 0x08000000, 0, 0, 1, 1, owner, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); if (window == IntPtr.Zero) return; thread = new System.Threading.Thread(Loop) { IsBackground = true, Name = "pace" }; thread.Start(); } go.Set();
            }
            void Loop() { for (int i = 0; i < 4; i++) { try { Show(); } catch (Exception e) { Store.Log("Pacer: " + e.Message + " 0x" + e.HResult.ToString("X8")); if (!(e is COMException)) return; } System.Threading.Thread.Sleep(2000); } }       // the graphics driver may have been restarted
            void Show()
            {
                go.Wait(); IntPtr chain = IntPtr.Zero, device = IntPtr.Zero, context = IntPtr.Zero, target = IntPtr.Zero, p = IntPtr.Zero; int level; bool odd = false;
                try
                {
                    var d = new SwapDesc { Wide = 1, High = 1, Format = 87, Count = 1, Usage = 0x20, Buffers = 4, Window = window, Windowed = 1, Effect = 4 }; Ok(D3D11CreateDeviceAndSwapChain(IntPtr.Zero, 1, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7, ref d, out chain, out device, out level, out context), "Direct3D");
                    var id = new Guid("77db970f-6276-48ba-ba28-070143b4392c"); if (V<Query>(device, 0)(device, ref id, out p) >= 0) { V<Int1>(p, 12)(p, 3); Free(ref p); } id = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); Ok(V<GetB>(chain, 9)(chain, 0, ref id, out p), "buffer"); try { Ok(V<MakeV>(device, 9)(device, p, IntPtr.Zero, out target), "target"); } finally { Free(ref p); }
                    var ink = new[] { new float[] { 0, 0, 0, 1 }, new float[] { 0, .01f, 0, 1 } }; var clock = Stopwatch.StartNew(); double was = 0; Finer(1);
                    while (true)
                    {
                        if (!go.IsSet) { Coarser(1); go.Wait(); Finer(1); was = clock.Elapsed.TotalMilliseconds; } odd = !odd; V<ClearC>(context, 50)(context, target, ink[odd ? 1 : 0]); int r = V<Int2>(chain, 8)(chain, 1, 0); Ok(r, "present"); Shown++;
                        double now = clock.Elapsed.TotalMilliseconds; if (r != 0 || now - was < 1) System.Threading.Thread.Sleep(unchecked(Environment.TickCount - hurried) < 1000 ? 12 : 16); was = clock.Elapsed.TotalMilliseconds;      // covered by something else: then nothing holds this back
                    }
                }
                finally { Coarser(1); Free(ref target); Free(ref chain); Free(ref context); Free(ref device); }
            }
        }
        delegate void ClearC(IntPtr o, IntPtr view, float[] colour);
        IntPtr Compile(string entry, string kind, int slot)
        {
            var b = Encoding.ASCII.GetBytes(Shader); IntPtr code, bad, r; int e = D3DCompile(b, (UIntPtr)b.Length, null, IntPtr.Zero, IntPtr.Zero, entry, kind, 0, 0, out code, out bad); if (e < 0 && bad != IntPtr.Zero) Store.Log("Shader: " + Marshal.PtrToStringAnsi(V<Ptr>(bad, 3)(bad))); Free(ref bad); Ok(e, "shader");
            try { Ok(V<MakeP>(device, slot)(device, V<Ptr>(code, 3)(code), V<Ptr>(code, 4)(code), IntPtr.Zero, out r), "shader"); return r; } finally { Free(ref code); }
        }
        void Target() { var id = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); IntPtr b; Ok(V<GetB>(chain, 9)(chain, 0, ref id, out b), "buffer"); try { Ok(V<MakeV>(device, 9)(device, b, IntPtr.Zero, out target), "target"); } finally { Free(ref b); } }
        public void Close() { if (hard) Inside.co_ours(1); try { Drop(); } finally { if (hard) Inside.co_ours(0); } }
        // For the cores that are watched (native\hud.c): the flat things in front of a game, larger, and the finished picture, sharper. A fault here must not cost the picture, so then it goes without.
        Sharpen sharp; Neural art; ulong doing; bool sharpened, noSharp, noArt;
        void Enlarge(Core c)
        {
            if (!c.Hard || device == IntPtr.Zero) return; Inside.co_far(c.FarPlain ? 1 : 0); bool on = c.BetterHud && !noArt; Inside.co_hud(on ? 1 : 0); if (!on) { if (art != null) art.Stop(); return; }
            try
            {
                if (!Neural.Ready) return; if (art == null) art = new Neural(); if (!art.Working) { int w, h; var from = Inside.co_hud_next(out w, out h, out doing); if (from == IntPtr.Zero) return; art.Take(device, context, from, w, h); }
                var r = art.Go1(4); if (r != IntPtr.Zero) { Inside.co_hud_done(doing, r); Free(ref r); }      // 4 ms of the card for each picture
            }
            catch (Exception e) { if (!(e is COMException || e is InvalidDataException)) throw; Store.Log("AI HUD: " + e.Message + " 0x" + e.HResult.ToString("X8")); noArt = true; Inside.co_hud(0); if (art != null) art.Dispose(); art = null; }
        }
        // For the exact renderer: see Clean. Gives the picture as it was when there is nothing to do, or not yet.
        Clean clean; bool noClean;
        IntPtr Cleaner(Core c, IntPtr show)
        {
            if (!c.Cleaner || noClean || !hard || c.Flip || c.TexWide != c.Wide || c.TexHigh != c.High) return show;
            try { if (clean == null) clean = new Clean(); var r = clean.Run(device, context, show, c.Wide, c.High); return r == IntPtr.Zero ? show : r; }
            catch (Exception e) { if (!(e is COMException || e is InvalidDataException)) throw; Store.Log("AI picture: " + e.Message + " 0x" + e.HResult.ToString("X8")); noClean = true; if (clean != null) clean.Dispose(); clean = null; return show; }
        }
        IntPtr Sharper(Core c, IntPtr show)
        {
            sharpened = c.Sharper; if (!sharpened || noSharp) return IntPtr.Zero;
            try { if (sharp == null) sharp = new Sharpen(); return sharp.Run(device, context, show, c.Wide, c.High, hard ? c.TexWide : c.Wide, hard ? c.TexHigh : c.High, hard && c.Flip); }
            catch (COMException e) { Store.Log("Sharpening: " + e.Message + " 0x" + e.HResult.ToString("X8")); noSharp = true; if (sharp != null) sharp.Dispose(); sharp = null; return IntPtr.Zero; }
        }
        void Drop() { Free(ref done); pending = false; if (clean != null) clean.Dispose(); clean = null; if (sharp != null) sharp.Dispose(); sharp = null; if (art != null) { int n = Inside.co_hud_count(); var w = new int[8]; Inside.co_hud_why(w); Store.Log("AI HUD: " + n + " textures enlarged of " + w[0] + " flat ones; not read " + w[1] + " of " + w[7] + " flat draws, " + w[6] + " draws; other format " + w[2] + ", drawn into " + w[3] + ", with smaller copies " + w[4] + ", size " + w[5]); Inside.co_hud(0); art.Dispose(); art = null; } if (context != IntPtr.Zero) { V<Plain>(context, 110)(context); } Free(ref view); Free(ref texture); Free(ref target); Free(ref sampler); Free(ref constants); Free(ref vs); Free(ref ps); Free(ref chain); if (context != IntPtr.Zero) V<Plain>(context, 111)(context); Free(ref context); Free(ref device); texWide = 0; }

        // Whether the picture must be drawn again although the game rests.
        public bool Stale(Core c) { if (failed || window == IntPtr.Zero || chain == IntPtr.Zero) return false; Box r; GetClientRect(window, out r); return Math.Max(8, r.R) != wide || Math.Max(8, r.B) != high || smoothed != Store.Settings.SmoothCore || numbers[8] != Scanlines.For(c.High, high) || numbers[9] != Scanlines.Dark || sharpened != c.Sharper || Wanted != null || clock.ElapsedMilliseconds - shown < Rise + 200 || System.Threading.Interlocked.Read(ref fell) >= 0; }
        // Shows the latest picture. every: for how many pictures of the screen it stays, which this waits for; 0 shows it at once. False when nothing was shown.
        public bool Show(Core c, int every)
        {
            if (failed || window == IntPtr.Zero || c.Wide == 0) return false;
            if (c.Hard) Inside.co_ours(1); try { Enlarge(c); return Draw(c, every); } finally { if (c.Hard) Inside.co_ours(0); }
        }
        // Whether the card still works on the last picture. Waiting for it would hold up the game and its sound, so when those are behind (Hurry) such a picture is left out, never more than three in a row.
        IntPtr done; bool pending; int left; public int Left; public bool Hurry;
        bool Busy() { if (!pending || done == IntPtr.Zero) return false; int yes; if (V<Data>(context, 29)(context, done, out yes, 4, 0) != 1) { pending = false; left = 0; return false; } if (++left > 3) { left = 0; return false; } Left++; return true; }
        bool Draw(Core c, int every)
        {
            try
            {
                if (chain != IntPtr.Zero && c.Hard && !hard) Close(); hard = c.Hard; if (chain == IntPtr.Zero) { Open(c); if (shown < 0) shown = clock.ElapsedMilliseconds; } Box r; GetClientRect(window, out r); int w = Math.Max(8, r.R), h = Math.Max(8, r.B);
                if (w != wide || h != high) { IntPtr none = IntPtr.Zero; V<SetT>(context, 33)(context, 0, ref none, IntPtr.Zero); Free(ref target); Ok(V<Resize>(chain, 13)(chain, 0, w, h, 0, 0), "size"); wide = w; high = h; Target(); }
                if (every == 0 && Hurry && Wanted == null && Busy()) return true;
                IntPtr show = c.View; if (!hard) { Fill(c); show = view; } show = Cleaner(c, show); var better = Sharper(c, show); bool plain = better != IntPtr.Zero; if (plain) show = better;      // plain: only the part that is used, and the right way up
                smoothed = Store.Settings.SmoothCore; numbers[0] = c.Wide; numbers[1] = c.High; numbers[2] = Math.Max(1, wide / (float)c.Wide); numbers[3] = Math.Max(1, high / (float)c.High); numbers[6] = hard && !plain ? c.Wide / (float)c.TexWide : 1; numbers[7] = hard && !plain ? (c.Flip ? -1 : 1) * c.High / (float)c.TexHigh : 1; numbers[4] = smoothed ? 1 : 0; numbers[8] = Scanlines.For(c.High, high); numbers[9] = Scanlines.Dark; numbers[10] = Scanlines.Bright; numbers[11] = Rim * high; float t = Math.Min(1, (clock.ElapsedMilliseconds - shown) / (float)Rise); numbers[5] = t * t * (3 - 2 * t) * (1 - Sunk);
                var pin = GCHandle.Alloc(numbers, GCHandleType.Pinned); try { V<Update>(context, 48)(context, constants, 0, IntPtr.Zero, pin.AddrOfPinnedObject(), 0, 0); } finally { pin.Free(); }
                var v = new View { W = wide, H = high, Far = 1 }; V<SetT>(context, 33)(context, 1, ref target, IntPtr.Zero); V<SetV>(context, 44)(context, 1, ref v); V<Void1>(context, 24)(context, 4); V<VoidP>(context, 17)(context, IntPtr.Zero); V<SetP>(context, 11)(context, vs, IntPtr.Zero, 0); V<SetP>(context, 9)(context, ps, IntPtr.Zero, 0);
                V<SetN>(context, 8)(context, 0, 1, ref show); V<SetN>(context, 10)(context, 0, 1, ref sampler); V<SetN>(context, 16)(context, 0, 1, ref constants); V<Void2>(context, 13)(context, 3, 0); var want = Wanted; if (want != null) { Wanted = null; want(Grab()); }
                Ok(V<Int2>(chain, 8)(chain, every, 0), "present"); if (every == 0) { if (done == IntPtr.Zero) { var q = new int[2]; if (V<MakeQ>(device, 24)(device, q, out done) != 0) done = IntPtr.Zero; } if (done != IntPtr.Zero) { V<VoidP>(context, 28)(context, done); pending = true; } } if (Beat) for (int i = 0; i < every; i++) DwmFlush(); tries = 0; return true;
            }
            catch (Exception e) { if (!(e is COMException || e is DllNotFoundException || e is EntryPointNotFoundException)) throw; Store.Log("Display: " + e.Message + " 0x" + e.HResult.ToString("X8")); Close(); if (++tries > 3) failed = true; return false; }        // the graphics driver may have been restarted
        }
        void Fill(Core c)
        {
            int w, h; lock (c.Gate)
            {
                w = c.Wide; h = c.High; if (pixels.Length < w * h * 4) pixels = new byte[w * h * 4]; var p = c.Picture; int o = 0;
                if (c.Format == PixelFormats.Bgr32) for (int y = 0; y < h; y++) Buffer.BlockCopy(p, y * c.Pitch, pixels, y * w * 4, w * 4);
                else
                {
                    bool six = c.Format == PixelFormats.Bgr565; for (int y = 0; y < h; y++) for (int x = 0, i = y * c.Pitch; x < w; x++, i += 2, o += 4) { int v = p[i] | p[i + 1] << 8, b = v & 31, g = six ? v >> 5 & 63 : v >> 5 & 31, r = six ? v >> 11 : v >> 10 & 31; pixels[o] = (byte)(b << 3 | b >> 2); pixels[o + 1] = (byte)(six ? g << 2 | g >> 4 : g << 3 | g >> 2); pixels[o + 2] = (byte)(r << 3 | r >> 2); }
                }
            }
            if (w != texWide || h != texHigh) { Free(ref view); Free(ref texture); var d = new TexDesc { Wide = w, High = h, Mips = 1, Array = 1, Format = 88, Count = 1, Bind = 8 }; Ok(V<Make4>(device, 5)(device, ref d, IntPtr.Zero, out texture), "texture"); Ok(V<MakeV>(device, 7)(device, texture, IntPtr.Zero, out view), "view"); texWide = w; texHigh = h; }
            var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned); try { V<Update>(context, 48)(context, texture, 0, IntPtr.Zero, pin.AddrOfPinnedObject(), w * 4, 0); } finally { pin.Free(); }
        }
        // Tests: what was just drawn.
        public volatile Action<BitmapSource> Wanted; public static bool Beat; [DllImport("dwmapi.dll")] static extern int DwmFlush();      // Beat: a window off the screen is not held back by it, so wait for the screen here
        BitmapSource Grab()
        {
            var id = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); IntPtr b, t; Ok(V<GetB>(chain, 9)(chain, 0, ref id, out b), "buffer"); var d = new TexDesc { Wide = wide, High = high, Mips = 1, Array = 1, Format = 87, Count = 1, Usage = 3, Cpu = 0x20000 }; Ok(V<Make4>(device, 5)(device, ref d, IntPtr.Zero, out t), "copy");
            try { V<Copy>(context, 47)(context, t, b); Mapped m; Ok(V<Map>(context, 14)(context, t, 0, 1, 0, out m), "map"); var s = BitmapSource.Create(wide, high, 96, 96, PixelFormats.Bgr32, null, m.Data, m.Row * high, m.Row); s.Freeze(); V<Unmap>(context, 15)(context, t, 0); return s; } finally { Free(ref t); Free(ref b); }
        }
    }
}
