using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace Lounge
{
    // Compute shaders on the graphics card that drew the game. All on the game's thread, between co_ours(1) and co_ours(0).
    abstract class OnCard : IDisposable
    {
        delegate int MakeT(IntPtr o, ref Display.TexDesc d, IntPtr data, out IntPtr r); delegate int MakeB(IntPtr o, ref Display.BufDesc d, IntPtr data, out IntPtr r); protected delegate int MakeV(IntPtr o, IntPtr res, IntPtr desc, out IntPtr r); delegate int MakeP(IntPtr o, IntPtr code, IntPtr size, IntPtr link, out IntPtr r);
        delegate void SetN(IntPtr o, int at, int n, IntPtr[] v); delegate void SetU(IntPtr o, int at, int n, IntPtr[] v, IntPtr counts); delegate void SetP(IntPtr o, IntPtr s, IntPtr a, int n); delegate void Go(IntPtr o, int x, int y, int z); delegate void Update(IntPtr o, IntPtr res, int sub, IntPtr box, float[] data, int row, int depth); delegate IntPtr Ptr(IntPtr o); protected delegate int Rel(IntPtr o);
        protected IntPtr device, context; IntPtr constants; protected readonly float[] about = new float[8]; static readonly Dictionary<string, byte[]> done = new Dictionary<string, byte[]>();
        protected const string About = "cbuffer c : register(b0) { float2 size; float2 whole; float2 part; float2 rest; };\n";      // size: what is worked on; whole: the texture that is in; part: alpha instead of colours, or upside down

        protected static T V<T>(IntPtr o, int slot) where T : class { return Display.V<T>(o, slot); } protected static void Free(ref IntPtr p) { Display.Free(ref p); }
        protected static void Ok(int r, string what) { if (r < 0) throw new COMException("shaders: " + what, r); }
        // Translates a shader; that needs no graphics card, and is kept for the next game.
        protected static byte[] Code(string text, params string[] names)
        {
            var top = new StringBuilder(); foreach (var n in names) top.Append("#define ").Append(n).Append('\n'); string all = top + text; byte[] r; lock (done) if (done.TryGetValue(all, out r)) return r;
            var b = Encoding.ASCII.GetBytes(all); IntPtr code, bad; int e = Display.D3DCompile(b, (UIntPtr)b.Length, null, IntPtr.Zero, IntPtr.Zero, "main", "cs_5_0", 1 << 15, 0, out code, out bad); if (e < 0 && bad != IntPtr.Zero) Store.Log("Shaders: " + Marshal.PtrToStringAnsi(V<Ptr>(bad, 3)(bad))); Free(ref bad); Ok(e, "text");
            try { r = new byte[(int)V<Ptr>(code, 4)(code)]; Marshal.Copy(V<Ptr>(code, 3)(code), r, 0, r.Length); } finally { Free(ref code); } lock (done) done[all] = r; return r;
        }
        protected IntPtr Shader(byte[] code) { IntPtr r; var pin = GCHandle.Alloc(code, GCHandleType.Pinned); try { Ok(V<MakeP>(device, 18)(device, pin.AddrOfPinnedObject(), (IntPtr)code.Length, IntPtr.Zero, out r), "program"); return r; } finally { pin.Free(); } }
        protected void Texture(int w, int h, int slices, int format, out IntPtr t, out IntPtr read, out IntPtr write)
        {
            var d = new Display.TexDesc { Wide = w, High = h, Mips = 1, Array = slices, Format = format, Count = 1, Bind = 8 | 0x80 }; read = write = IntPtr.Zero; Ok(V<MakeT>(device, 5)(device, ref d, IntPtr.Zero, out t), "texture"); try { Ok(V<MakeV>(device, 7)(device, t, IntPtr.Zero, out read), "view"); Ok(V<MakeV>(device, 8)(device, t, IntPtr.Zero, out write), "view"); } catch { Free(ref write); Free(ref read); Free(ref t); throw; }
        }
        protected void Numbers(byte[] b, out IntPtr buffer, out IntPtr read) { var pin = GCHandle.Alloc(b, GCHandleType.Pinned); IntPtr from = Marshal.AllocHGlobal(16); try { Marshal.WriteIntPtr(from, pin.AddrOfPinnedObject()); Marshal.WriteInt64(from, 8, 0); var d = new Display.BufDesc { Size = b.Length, Bind = 8, Misc = 0x40, Stride = 16 }; Ok(V<MakeB>(device, 3)(device, ref d, from, out buffer), "numbers"); Ok(V<MakeV>(device, 7)(device, buffer, IntPtr.Zero, out read), "numbers"); } finally { Marshal.FreeHGlobal(from); pin.Free(); } }
        // True when it is a card not used so far.
        protected bool On(IntPtr dev, IntPtr con)
        {
            if (device == dev) return false; Dispose(); device = dev; context = con; V<Rel>(device, 1)(device); V<Rel>(context, 1)(context); var d = new Display.BufDesc { Size = 32, Bind = 4 }; Ok(V<MakeB>(device, 3)(device, ref d, IntPtr.Zero, out constants), "constants"); return true;
        }
        protected void Tell(int w, int h, int texWide, int texHigh, float how) { about[0] = w; about[1] = h; about[2] = texWide; about[3] = texHigh; about[4] = how; V<Update>(context, 48)(context, constants, 0, IntPtr.Zero, about, 0, 0); V<SetN>(context, 71)(context, 0, 1, new[] { constants }); }
        protected void Pass(IntPtr shader, IntPtr to, int w, int h, params IntPtr[] from)
        {
            V<SetN>(context, 67)(context, 0, from.Length, from); V<SetU>(context, 68)(context, 0, 1, new[] { to }, IntPtr.Zero); V<SetP>(context, 69)(context, shader, IntPtr.Zero, 0); V<Go>(context, 41)(context, (w + 7) / 8, (h + 7) / 8, 1); V<SetU>(context, 68)(context, 0, 1, new IntPtr[1], IntPtr.Zero); V<SetN>(context, 67)(context, 0, from.Length, new IntPtr[from.Length]);
        }
        public virtual void Dispose() { Free(ref constants); Free(ref context); Free(ref device); }
    }

    // Brings out edges in the picture of a game: less where they are strong already, and never beyond what is around.
    class Sharpen : OnCard
    {
        const string Sharp = About + @"Texture2D<float4> t : register(t0); RWTexture2D<unorm float4> to : register(u0); float3 g(int2 p) { p = clamp(p, 0, (int2)size - 1); if (part.x > 0) p.y = (int)size.y - 1 - p.y; return t.Load(int3(p, 0)).rgb; }
[numthreads(8,8,1)] void main(uint3 p : SV_DispatchThreadID) { if (any(p.xy >= (uint2)size)) return; int2 q = p.xy; float3 e = g(q), a = g(q - int2(0, 1)), b = g(q - int2(1, 0)), c = g(q + int2(1, 0)), d = g(q + int2(0, 1)); float3 lo = min(e, min(min(a, b), min(c, d))), hi = max(e, max(max(a, b), max(c, d))); float3 k = -sqrt(saturate(min(lo, 1 - hi) / max(hi, 1e-4))) / 5; to[p.xy] = float4(clamp((e + (a + b + c + d) * k) / (1 + 4 * k), lo, hi), 1); }";
        IntPtr shader, made, read, write; int wide, high;
        // The sharper picture, to be read from. w and h: the part of the game's texture that is used, which may be upside down.
        public IntPtr Run(IntPtr dev, IntPtr con, IntPtr game, int w, int h, int texWide, int texHigh, bool flip)
        {
            if (On(dev, con)) shader = Shader(Code(Sharp)); if (w != wide || h != high) { Shrink(); Texture(w, h, 1, 28, out made, out read, out write); wide = w; high = h; } Tell(w, h, texWide, texHigh, flip ? 1 : 0); Pass(shader, write, w, h, game); return read;
        }
        void Shrink() { wide = high = 0; Free(ref write); Free(ref read); Free(ref made); }
        public override void Dispose() { Shrink(); Free(ref shader); base.Dispose(); }
    }

    // Enlarges one texture of a game four times with a small neural network, a few layers at a time so that nobody notices: first its colours, then its alpha as a picture in grey.
    // One compute shader for each layer; four channels share a slice of a texture. The numbers come from model\hud.net: "LNET", channels in, scale, layers; then for each layer in, out,
    // what follows it (1 cuts off below zero, 2 weakens it there), the layer added to it or -1, and its numbers.
    class Neural : OnCard
    {
        internal class Layer { public int In, Out, After, Add; public byte[] Of, Code; }
        internal class Net { public int Scale; public List<Layer> Layers = new List<Layer>(); public byte[] Start, End, Both, Same; }
        internal class Step { public IntPtr Shader, Numbers, NumbersView, Texture, Read, Write; }
        // Reading it and translating the shaders takes a while, so that happens on the side, once.
        static Task<Net> loading; public static bool Ready { get { if (loading == null) loading = Task.Run(() => Load("hud.net", 3)); if (loading.IsFaulted) throw new InvalidDataException("The network cannot be read: " + loading.Exception.InnerException.Message); return loading.IsCompleted; } }
        internal static Net Load(string name, int colours)
        {
            using (var r = new BinaryReader(System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(name)))
            {
                if (r.ReadInt32() != 0x54454e4c || r.ReadInt32() != colours) throw new InvalidDataException("not such a network"); var net = new Net { Scale = r.ReadInt32() }; int n = r.ReadInt32(); if (n < 1 || n > 200 || net.Scale < 1 || net.Scale > 4) throw new InvalidDataException("out of range");
                for (int i = 0; i < n; i++) { var l = new Layer { In = r.ReadInt32(), Out = r.ReadInt32(), After = r.ReadInt32(), Add = r.ReadInt32() }; l.Of = Pack(l, Floats(r, l.In * l.Out * 9), Floats(r, l.Out), l.After == 2 ? Floats(r, l.Out) : null); l.Code = Code(Conv, "IN " + Four(l.In), "OUT " + Four(l.Out), "AFTER " + l.After, "ADD " + (l.Add >= 0 ? 1 : 0)); net.Layers.Add(l); }
                string s = "SCALE " + net.Scale; net.Start = Code(Begin); net.End = Code(Finish, s); net.Both = Code(Joined, s); net.Same = Code(Copied, s); return net;
            }
        }
        static float[] Floats(BinaryReader r, int n) { var b = r.ReadBytes(n * 4); if (b.Length != n * 4) throw new InvalidDataException("cut short"); var f = new float[n]; Buffer.BlockCopy(b, 0, f, 0, b.Length); return f; }
        internal static int Four(int n) { return (n + 3) / 4; }
        // For each place around the pixel, each four channels in, each four out: four times four numbers. Then what is added, then the weakening.
        static byte[] Pack(Layer l, float[] w, float[] b, float[] weak)
        {
            int a = Four(l.In), z = Four(l.Out); var f = new float[9 * a * z * 16 + z * 8]; for (int o = 0; o < l.Out; o++) for (int i = 0; i < l.In; i++) for (int t = 0; t < 9; t++) f[((t * a + i / 4) * z + o / 4) * 16 + i % 4 * 4 + o % 4] = w[(o * l.In + i) * 9 + t];
            int at = 9 * a * z * 16; for (int o = 0; o < l.Out; o++) { f[at + o] = b[o]; f[at + z * 4 + o] = weak == null ? 0 : weak[o]; } var r = new byte[f.Length * 4]; Buffer.BlockCopy(f, 0, r, 0, r.Length); return r;
        }

        const string Begin = About + @"Texture2D<float4> t : register(t0); RWTexture2DArray<float4> to : register(u0);
[numthreads(8,8,1)] void main(uint3 p : SV_DispatchThreadID) { if (any(p.xy >= (uint2)size)) return; float4 v = t.Load(int3(p.xy, 0)); to[uint3(p.xy, 0)] = float4(saturate(part.x > 0 ? v.aaa : v.rgb), 0); }";
        const string Conv = About + @"Texture2DArray<float4> t : register(t0); StructuredBuffer<float4> w : register(t1); Texture2DArray<float4> more : register(t2); RWTexture2DArray<float4> to : register(u0);
[numthreads(8,8,1)] void main(uint3 p : SV_DispatchThreadID)
{
    if (any(p.xy >= (uint2)size)) return; float4 a[OUT]; uint o, k = 0; [unroll] for (o = 0; o < OUT; o++) a[o] = 0;
    [loop] for (int n = 0; n < 9; n++) { int2 at = (int2)p.xy + int2(n % 3 - 1, n / 3 - 1); [loop] for (int i = 0; i < IN; i++) { float4 v = t.Load(int4(at, i, 0)); [unroll] for (o = 0; o < OUT; o++) a[o] += v.x * w[k + o * 4] + v.y * w[k + o * 4 + 1] + v.z * w[k + o * 4 + 2] + v.w * w[k + o * 4 + 3]; k += OUT * 4; } }
    [unroll] for (o = 0; o < OUT; o++) { float4 v = a[o] + w[k + o]; if (AFTER == 1) v = max(v, 0); if (AFTER == 2) v = v >= 0 ? v : v * w[k + OUT + o]; if (ADD) v += more.Load(int4(p.xy, o, 0)); to[uint3(p.xy, o)] = v; }
}";
        const string Finish = About + @"Texture2DArray<float4> t : register(t0); Texture2DArray<float4> was : register(t1); RWTexture2D<unorm float4> to : register(u0);
float part1(int2 p, uint c) { return t.Load(int4(p, c / 4, 0))[c % 4]; }
[numthreads(8,8,1)] void main(uint3 p : SV_DispatchThreadID)
{
    if (any(p.xy >= (uint2)size * SCALE)) return; int2 at = p.xy / SCALE; uint2 sub = p.xy % SCALE; uint c = sub.y * SCALE + sub.x;
    to[p.xy] = float4(saturate(was.Load(int4(at, 0, 0)).rgb + float3(part1(at, c), part1(at, c + SCALE * SCALE), part1(at, c + 2 * SCALE * SCALE))), 1);
}";
        // What a network makes of a texture may be a little lighter or darker than the original, and may glow at its edges. So the difference is taken back, seen from afar, and nothing goes beyond what is around.
        const string Joined = About + @"Texture2D<float4> t : register(t0); Texture2D<float4> a : register(t1); Texture2D<float4> game : register(t2); RWTexture2D<unorm float4> to : register(u0);
float4 made(int2 p) { return float4(t.Load(int3(p, 0)).rgb, dot(a.Load(int3(p, 0)).rgb, 1 / 3.)); } int2 in1(int2 q) { return clamp(q, 0, (int2)size - 1); }
float4 off(int2 q) { q = in1(q); float4 v = 0; [loop] for (int i = 0; i < SCALE * SCALE; i++) v += made(q * SCALE + int2(i % SCALE, i / SCALE)); return game.Load(int3(q, 0)) - v / (SCALE * SCALE); }
[numthreads(8,8,1)] void main(uint3 p : SV_DispatchThreadID)
{
    if (any(p.xy >= (uint2)size * SCALE)) return; float2 x = (p.xy + .5) / SCALE - .5; int2 q = (int2)floor(x); float2 f = x - q; float4 v = made(p.xy) + lerp(lerp(off(q), off(q + int2(1, 0)), f.x), lerp(off(q + int2(0, 1)), off(q + 1), f.x), f.y);
    int2 c = p.xy / SCALE; float4 lo = 1, hi = 0; [loop] for (int i = 0; i < 9; i++) { float4 g = game.Load(int3(in1(c + int2(i % 3 - 1, i / 3 - 1)), 0)); lo = min(lo, g); hi = max(hi, g); } to[p.xy] = clamp(v, lo, hi);
}";
        const string Copied = About + @"Texture2D<float4> t : register(t0); RWTexture2D<unorm float4> to : register(u0); [numthreads(8,8,1)] void main(uint3 p : SV_DispatchThreadID) { if (all(p.xy < (uint2)size * SCALE)) to[p.xy] = t.Load(int3(p.xy, 0)); }";

        readonly Net net = loading.Result; readonly List<Step> steps = new List<Step>(); IntPtr start, end, both, same, first, firstRead, firstWrite, made, madeRead, madeWrite, kept, keptRead, keptWrite, source; int wide, high, at = -1, half;
        public bool Working { get { return at >= 0; } } public void Stop() { at = -1; }

        void Open()
        {
            start = Shader(net.Start); end = Shader(net.End); both = Shader(net.Both); same = Shader(net.Same); var known = new Dictionary<byte[], IntPtr>();
            foreach (var l in net.Layers) { var s = new Step(); steps.Add(s); IntPtr p; if (known.TryGetValue(l.Code, out p)) { V<Rel>(p, 1)(p); s.Shader = p; } else known[l.Code] = s.Shader = Shader(l.Code); Numbers(l.Of, out s.Numbers, out s.NumbersView); }
        }
        void Size(int w, int h)
        {
            if (w == wide && h == high) return; Shrink(); Texture(w, h, 2, 10, out first, out firstRead, out firstWrite); int k = net.Scale;      // an array of one slice would be seen as a plain texture, so it gets a second one
            // Layers take turns with two textures, but what is added later stays.
            for (int i = 0; i < steps.Count; i++)
            {
                Step s = steps[i], old = null; if (!Kept(i)) for (int j = i - 2; j >= 0 && old == null; j -= 2) if (!Kept(j) && net.Layers[j].Out == net.Layers[i].Out) old = steps[j];
                if (old == null) Texture(w, h, Math.Max(2, Four(net.Layers[i].Out)), 10, out s.Texture, out s.Read, out s.Write); else { s.Texture = old.Texture; s.Read = old.Read; s.Write = old.Write; foreach (var p in new[] { s.Texture, s.Read, s.Write }) V<Rel>(p, 1)(p); }
            }
            Texture(w * k, h * k, 1, 28, out made, out madeRead, out madeWrite); Texture(w * k, h * k, 1, 28, out kept, out keptRead, out keptWrite); wide = w; high = h;
        }
        bool Kept(int i) { return net.Layers.Exists(l => l.Add == i); }
        void Shrink() { wide = high = 0; Free(ref firstRead); Free(ref firstWrite); Free(ref first); Free(ref madeRead); Free(ref madeWrite); Free(ref made); Free(ref keptRead); Free(ref keptWrite); Free(ref kept); foreach (var s in steps) { Free(ref s.Read); Free(ref s.Write); Free(ref s.Texture); } }

        public void Take(IntPtr dev, IntPtr con, IntPtr art, int w, int h) { if (On(dev, con)) Open(); Size(w, h); source = art; at = half = 0; }
        // The larger texture to be read from, or nothing while there is more to do. cost: how long this may take, in ms on the card.
        public IntPtr Go1(double cost)
        {
            int k = net.Scale; Tell(wide, high, wide, high, half); if (at == 0) Pass(start, firstWrite, wide, high, source);
            for (; at < steps.Count && cost > 0; at++) { var l = net.Layers[at]; var s = steps[at]; Pass(s.Shader, s.Write, wide, high, at == 0 ? firstRead : steps[at - 1].Read, s.NumbersView, l.Add >= 0 ? steps[l.Add].Read : IntPtr.Zero); cost -= .05 + wide * high * 7.6e-10 * l.In * l.Out; }
            if (at < steps.Count) return IntPtr.Zero; Pass(end, madeWrite, wide * k, high * k, steps[at - 1].Read, firstRead); if (half == 0) { Pass(same, keptWrite, wide * k, high * k, madeRead); half = 1; at = 0; return IntPtr.Zero; }
            IntPtr t, read, write; at = -1; Texture(wide * k, high * k, 1, 28, out t, out read, out write); Pass(both, write, wide * k, high * k, keptRead, madeRead, source); Free(ref write); Free(ref t); return read;
        }
        public override void Dispose() { Shrink(); foreach (var s in steps) { Free(ref s.Shader); Free(ref s.NumbersView); Free(ref s.Numbers); } steps.Clear(); at = -1; Free(ref both); Free(ref same); Free(ref start); Free(ref end); base.Dispose(); }
    }

    // The exact renderer of the PlayStation 2 core (see Player.cs) draws finely, but text, films and what a game copies about are no finer than on the console, and some games let no more than that onto the screen.
    // Lounge cannot reach its textures, so it looks at the finished picture: what has no detail of its own between the console's pixels is drawn anew by a small neural network, all else stays. The dots
    // with which the console hid its few colours go as well, where there are any.
    class Clean : OnCard
    {
        static Task<Neural.Net> loading; static bool Ready { get { if (loading == null) loading = Task.Run(() => Neural.Load("picture.net", 1)); if (loading.IsFaulted) throw new InvalidDataException("The network cannot be read: " + loading.Exception.InnerException.Message); return loading.IsCompleted; } }
        public static void Warm() { bool b = Ready; }
        // size: the console's pixels; whole: the picture that is in; part: how many of its pixels make one of the console's.
        const string Dots = About + @"Texture2D<float4> t : register(t0); RWTexture2D<float> to : register(u0); float l(int2 p) { return dot(t.Load(int3(p * part + part / 2, 0)).rgb, float3(.299, .587, .114)); }
[numthreads(4,4,1)] void main(uint3 p : SV_DispatchThreadID)
{
    if (any(p.xy > 3)) return; float sum = 0, n = 0; int2 room = ((int2)size - 12) / 4; [loop] for (int i = 0; i < 1600; i++) { int2 q = int2((i % 40) * room.x / 40, (i / 40) * room.y / 40) * 4 + 4 + (int2)p.xy; float v = l(q), m = 0, far = 0; [loop] for (int k = 0; k < 16; k++) { float x = l(q + int2(k % 4 - 2, k / 4 - 2)); m += x / 16; far = max(far, abs(x - v)); } if (far < .07 && v > .02) { sum += v - m; n++; } }
    to[p.xy] = n > 60 ? sum / n : 0;
}";
        // The console's pixels without the dots. Anything up to the size of a dot is taken from the 16 pixels after which their pattern starts again.
        const string Calm = @"static float size1; float calm() { float s = 0; [loop] for (int k = 0; k < 16; k++) { float d = dots.Load(int3(k % 4, k / 4, 0)); s += d * d; } size1 = clamp(sqrt(s / 16) * 4, .012, .05); return smoothstep(.0018, .0035, sqrt(s / 16)); }
";
        // Where the light changes, or a game laid dots over dots, they are larger than what Small dares to smooth. But they come again every four pixels: so their pattern is measured around every pixel and taken off, which leaves edges and slopes alone.
        // First the mean around each of the console's pixels, over exactly one length of the pattern.
        const string Mean = About + @"Texture2D<float4> t : register(t0); RWTexture2D<float4> to : register(u0); float3 g(int2 q) { return t.Load(int3(clamp(q, 0, (int2)size - 1) * (int2)part + (int2)part / 2, 0)).rgb; }
[numthreads(8,8,1)] void main(uint3 p : SV_DispatchThreadID)
{
    if (any(p.xy >= (uint2)size)) return; float3 s = 0; [loop] for (int k = 0; k < 25; k++) { int2 o = int2(k % 5 - 2, k / 5 - 2); s += g((int2)p.xy + o) * (abs(o.x) == 2 ? .5 : 1) * (abs(o.y) == 2 ? .5 : 1); } to[p.xy] = float4(s / 16, 1);
}";
        // How far the pixels one, two and no lengths away are from their means. Those at an edge do not count.
        const string Comes = About + @"Texture2D<float4> t : register(t0); Texture2D<float4> mean : register(t1); Texture2D<float> dots : register(t2); RWTexture2D<float4> to : register(u0);
" + Calm + @"[numthreads(8,8,1)] void main(uint3 p : SV_DispatchThreadID)
{
    if (any(p.xy >= (uint2)size)) return; float c = calm(); if (c <= 0) { to[p.xy] = 0; return; } float3 m0 = mean.Load(int3(p.xy, 0)).rgb, s = 0; float n = 0;
    [loop] for (int k = 0; k < 25; k++)
    {
        int2 q = (int2)p.xy + int2(k % 5 - 2, k / 5 - 2) * 4; if (any(q < 0) || any(q >= (int2)size)) continue; float3 m = mean.Load(int3(q, 0)).rgb, d = t.Load(int3(q * (int2)part + (int2)part / 2, 0)).rgb - m, a = abs(d), b = abs(m - m0);
        float w = (1 - smoothstep(.045, .075, max(a.r, max(a.g, a.b)))) * (1 - smoothstep(.06, .2, max(b.r, max(b.g, b.b)))) / (1 + .5 * dot(q - (float2)p.xy, q - (float2)p.xy) / 16); s += d * w; n += w;
    }
    to[p.xy] = float4(clamp(s / max(n, 1.2), -.045, .045) * c, 0);
}";
        const string Off = About + @"Texture2D<float4> t : register(t0); Texture2D<float4> comes : register(t1); RWTexture2D<float4> to : register(u0);
[numthreads(8,8,1)] void main(uint3 p : SV_DispatchThreadID) {
    if (any(p.xy >= (uint2)whole)) return; float3 s = 0; [loop] for (int k = 0; k < 9; k++) { int2 o = part.x > 3 ? int2(k % 3 - 1, k / 3 - 1) : 0; s += comes.Load(int3(clamp((int2)floor(((int2)p.xy + o + .5) / part), 0, (int2)size - 1), 0)).rgb * (o.x ? 1 : 2) * (o.y ? 1 : 2); }      // a picture four times as fine is a little softened
    to[p.xy] = float4(saturate(t.Load(int3(p.xy, 0)).rgb - s / (part.x > 3 ? 16 : 36)), 1);
}";
        const string Small = About + @"Texture2D<float4> t : register(t0); Texture2D<float> dots : register(t1); Texture2D<float4> comes : register(t2); RWTexture2DArray<float4> to : register(u0);
" + Calm + @"float3 g(int2 q) { q = clamp(q, 0, (int2)size - 1); int2 b = (int2)part; float3 v = 0; int n = 0; [loop] for (int y = (b.y - 1) / 2; y <= b.y / 2; y++) [loop] for (int x = (b.x - 1) / 2; x <= b.x / 2; x++) { v += t.Load(int3(min(q * b + int2(x, y), (int2)whole - 1), 0)).rgb; n++; } return v / n; } float3 h(int2 q) { q = clamp(q, 0, (int2)size - 1); return saturate(g(q) - comes.Load(int3(q, 0)).rgb); }
[numthreads(8,8,1)] void main(uint3 p : SV_DispatchThreadID)
{
    if (any(p.xy >= (uint2)size)) return; float3 is = g(p.xy), e = h(p.xy), v = e; float c = calm(); if (c > 0) { float3 s = 0; float n = 0; [loop] for (int k = 0; k < 25; k++) { int2 o = int2(k % 5 - 2, k / 5 - 2); float3 x = h((int2)p.xy + o), d = abs(x - e); float w = (abs(o.x) == 2 ? .5 : 1) * (abs(o.y) == 2 ? .5 : 1) * (1 - smoothstep(size1, size1 * 1.8, max(d.r, max(d.g, d.b)))); s += x * w; n += w; } v = lerp(e, s / n, c); }
    to[uint3(p.xy, 0)] = float4(dot(v, float3(.299, .587, .114)), 0, 0, 0); to[uint3(p.xy, 1)] = float4(v, 1); to[uint3(p.xy, 2)] = float4(is, 1);
}";
        // How far the picture is from what it would be with nothing between the console's pixels: each of them repeated, that a little softened, or blended from one to the next.
        const string Detail = About + @"Texture2D<float4> t : register(t0); Texture2DArray<float4> few : register(t1); RWTexture2D<float> to : register(u0); float3 f(int2 q) { return few.Load(int4(clamp(q, 0, (int2)size - 1), 2, 0)).rgb; } float m(float3 v) { v = abs(v); return max(v.r, max(v.g, v.b)); } float3 near(int2 p) { return f((int2)floor((p + .5) / part)); }
[numthreads(8,8,1)] void main(uint3 p : SV_DispatchThreadID)
{
    if (any(p.xy >= (uint2)size)) return; int2 b = (int2)part, q = p.xy; float3 off = 0; [loop] for (int i = 0; i < b.x * b.y; i++)
    {
        int2 at = q * b + int2(i % b.x, i / b.x); float3 v = t.Load(int3(at, 0)).rgb, a = near(at), s = a / 4 + (near(at + int2(1, 0)) + near(at - int2(1, 0)) + near(at + int2(0, 1)) + near(at - int2(0, 1))) / 8 + (near(at + 1) + near(at - 1) + near(at + int2(1, -1)) + near(at + int2(-1, 1))) / 16;
        float2 x = (at + .5) / part - .5, w = frac(x); int2 o = (int2)floor(x); float3 l = lerp(lerp(f(o), f(o + int2(1, 0)), w.x), lerp(f(o + int2(0, 1)), f(o + 1), w.x), w.y); off += float3(m(v - a), m(v - s), m(v - l));
    }
    off /= b.x * b.y; float few1 = min(off.x, off.y); to[p.xy] = few1 + .03 * (1 - smoothstep(.0015, .004, off.z - few1)) * step(.0008, off.z);      // blended from one to the next is a texture seen from near, not a coarse picture
}";
        const string Put = About + @"Texture2D<float4> t : register(t0); Texture2DArray<float4> few : register(t1); Texture2DArray<float4> net : register(t2); Texture2D<float> detail : register(t3); Texture2D<float> dots : register(t4); RWTexture2D<unorm float4> to : register(u0);
" + Calm + @"int2 in1(int2 q) { return clamp(q, 0, (int2)size - 1); } float3 f(int2 q) { return few.Load(int4(in1(q), 1, 0)).rgb; } float n(int2 q) { q = clamp(q, 0, (int2)size * 2 - 1); return net.Load(int4(q / 2, 0, 0))[(q.y & 1) * 2 + (q.x & 1)]; } float d(int2 q) { float v = 0; [loop] for (int k = 0; k < 25; k++) v += detail.Load(int3(in1(q + int2(k % 5 - 2, k / 5 - 2)), 0)) / 25; return max(v, detail.Load(int3(in1(q), 0)) * .6); }
float4 cubic(float x) { float a = x * x, b = a * x; return float4(-b + 2 * a - x, 3 * b - 5 * a + 2, -3 * b + 4 * a + x, b - a) / 2; }
[numthreads(8,8,1)] void main(uint3 p : SV_DispatchThreadID)
{
    if (any(p.xy >= (uint2)whole)) return; float3 v = t.Load(int3(p.xy, 0)).rgb, e = v; float c = calm(); int i; size1 *= .55;
    if (c > 0) { float3 s = 0; float k = 0; [loop] for (i = 0; i < 25; i++) { int2 o = int2(i % 5 - 2, i / 5 - 2); float3 x = t.Load(int3(clamp((int2)p.xy + o * (int2)part, 0, (int2)whole - 1), 0)).rgb, w3 = abs(x - e); float w = (abs(o.x) == 2 ? .5 : 1) * (abs(o.y) == 2 ? .5 : 1) * (1 - smoothstep(size1, size1 * 1.8, max(w3.r, max(w3.g, w3.b)))); s += x * w; k += w; } v = lerp(e, s / k, c); }
    float2 x = (p.xy + .5) / part - .5, w = frac(x); int2 o = (int2)floor(x); float own = lerp(lerp(d(o), d(o + int2(1, 0)), w.x), lerp(d(o + int2(0, 1)), d(o + 1), w.x), w.y), use = 1 - smoothstep(.006, .018, own);
    if (use > 0)
    {
        float3 lo = 1, hi = 0, r = 0; float4 a = cubic(w.x), b = cubic(w.y); [loop] for (i = 0; i < 16; i++) { float3 z = f(o + int2(i % 4 - 1, i / 4 - 1)); r += z * a[i % 4] * b[i / 4]; if (i % 4 % 3 && i / 4 % 3) { lo = min(lo, z); hi = max(hi, z); } }
        float2 y = (p.xy + .5) * 2 / part - .5, u = frac(y); int2 h = (int2)floor(y); a = cubic(u.x); b = cubic(u.y); float l = 0; [loop] for (i = 0; i < 16; i++) l += n(h + int2(i % 4 - 1, i / 4 - 1)) * a[i % 4] * b[i / 4];
        r += l - dot(r, float3(.299, .587, .114)); float3 more = (hi - lo) * .15; v = lerp(v, clamp(r, lo - more, hi + more), use);
    }
    to[p.xy] = float4(v, 1);
}";
        readonly List<Neural.Step> steps = new List<Neural.Step>(); IntPtr dots, mean, comes, off, small, detail, put; int wide, high, few, low; readonly IntPtr[] things = new IntPtr[21]; const int D = 0, S = 3, E = 6, R = 9, M = 12, C = 15, G = 18;      // each: the texture, to read, to write
        // The cleaned picture to be read from, or nothing while the network is being read.
        public IntPtr Run(IntPtr dev, IntPtr con, IntPtr game, int w, int h)
        {
            if (!Ready) return IntPtr.Zero; int bx = w >= 1700 ? 4 : w >= 900 ? 2 : 1, by = h >= 1300 ? 4 : h >= 620 ? 2 : 1, i; var net = loading.Result;
            if (On(dev, con)) { dots = Shader(Code(Dots)); mean = Shader(Code(Mean)); comes = Shader(Code(Comes)); off = Shader(Code(Off)); small = Shader(Code(Small)); detail = Shader(Code(Detail)); put = Shader(Code(Put)); foreach (var l in net.Layers) { var s = new Neural.Step { Shader = Shader(l.Code) }; steps.Add(s); Numbers(l.Of, out s.Numbers, out s.NumbersView); } }
            if (w != wide || h != high)
            {
                Shrink(); few = w / bx; low = h / by; Texture(4, 4, 1, 54, out things[D], out things[D + 1], out things[D + 2]); Texture(few, low, 1, 10, out things[M], out things[M + 1], out things[M + 2]); Texture(few, low, 1, 10, out things[C], out things[C + 1], out things[C + 2]); Texture(w, h, 1, 10, out things[G], out things[G + 1], out things[G + 2]); Texture(few, low, 3, 10, out things[S], out things[S + 1], out things[S + 2]); Texture(few, low, 1, 54, out things[E], out things[E + 1], out things[E + 2]); Texture(w, h, 1, 28, out things[R], out things[R + 1], out things[R + 2]);
                for (i = 0; i < steps.Count; i++) { var s = steps[i]; Texture(few, low, Math.Max(2, Neural.Four(net.Layers[i].Out)), 10, out s.Texture, out s.Read, out s.Write); } wide = w; high = h;
            }
            about[5] = by; Tell(few, low, w, h, bx); Pass(dots, things[D + 2], 4, 4, game); Pass(mean, things[M + 2], few, low, game); Pass(comes, things[C + 2], few, low, game, things[M + 1], things[D + 1]); Pass(off, things[G + 2], w, h, game, things[C + 1]); Pass(small, things[S + 2], few, low, game, things[D + 1], things[C + 1]); Pass(detail, things[E + 2], few, low, game, things[S + 1]);
            for (i = 0; i < steps.Count; i++) { var l = net.Layers[i]; Pass(steps[i].Shader, steps[i].Write, few, low, i == 0 ? things[S + 1] : steps[i - 1].Read, steps[i].NumbersView, l.Add >= 0 ? steps[l.Add].Read : IntPtr.Zero); }
            Pass(put, things[R + 2], w, h, things[G + 1], things[S + 1], steps[i - 1].Read, things[E + 1], things[D + 1]); return things[R + 1];
        }
        void Shrink() { wide = high = 0; for (int i = things.Length - 1; i >= 0; i--) Free(ref things[i]); foreach (var s in steps) { Free(ref s.Read); Free(ref s.Write); Free(ref s.Texture); } }
        public override void Dispose() { Shrink(); foreach (var s in steps) { Free(ref s.Shader); Free(ref s.NumbersView); Free(ref s.Numbers); } steps.Clear(); Free(ref dots); Free(ref mean); Free(ref comes); Free(ref off); Free(ref small); Free(ref detail); Free(ref put); base.Dispose(); }
    }
}
