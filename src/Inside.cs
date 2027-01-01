using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Lounge
{
    // The part of Lounge that is written in C (see native\): what the cores talk to, and the library of RetroAchievements. It travels inside Lounge.exe; Windows can only load it from a file,
    // so it is unpacked beside Lounge's data, and again whenever that file is not exactly the one in here.
    static class Inside
    {
        const string N = "inside.dll"; const CallingConvention C = CallingConvention.Cdecl;
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryExW(string f, IntPtr no, uint flags);
        static bool there; static readonly object gate = new object();
        // Before the first call to anything below. Windows then finds the loaded library by its name.
        public static void Load()
        {
            lock (gate)
            {
                if (there) return; byte[] b; using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(N)) using (var m = new MemoryStream()) { s.CopyTo(m); b = m.ToArray(); }
                string mark; using (var h = SHA256.Create()) mark = BitConverter.ToString(h.ComputeHash(b), 0, 6).Replace("-", "").ToLowerInvariant(); string root = Path.Combine(Path.GetFullPath(Store.DataDir), "inside"), dir = Path.Combine(root, mark), f = Path.Combine(dir, N);
                if (!File.Exists(f) || !File.ReadAllBytes(f).SequenceEqual(b)) { Directory.CreateDirectory(dir); File.WriteAllBytes(f, b); }
                foreach (string d in Directory.GetDirectories(root)) if (d != dir && Path.GetFileName(d) != "again" && File.Exists(Path.Combine(d, N))) try { File.Delete(Path.Combine(d, N)); Directory.Delete(d); } catch (IOException) { } catch (UnauthorizedAccessException) { }       // of an earlier Lounge
                if (LoadLibraryExW(f, IntPtr.Zero, 0x1100) == IntPtr.Zero) throw new InvalidDataException("A part of Lounge could not be loaded (" + Marshal.GetLastWin32Error() + ")"); there = true;
            }
        }
        [StructLayout(LayoutKind.Sequential)] public struct Picture { public IntPtr Data; public int Wide, High, Pitch, Format, Fresh, Hard; public IntPtr View; public int TexWide, TexHigh, Flip; }
        [UnmanagedFunctionPointer(C)] public delegate void Say(int level, IntPtr text);
        [UnmanagedFunctionPointer(C)] public delegate int Ask(uint what, IntPtr data);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void Fell(IntPtr text);
        [DllImport(N, CallingConvention = C)] public static extern int co_guard(IntPtr dll, Fell fell, int xbox);
        [DllImport(N, CallingConvention = C)] public static extern void co_open(byte[] system, byte[] saves, byte[] file, Say s, Ask a);
        [DllImport(N, CallingConvention = C)] public static extern IntPtr co_call(int which);
        [DllImport(N, CallingConvention = C)] public static extern void co_set(byte[] key, byte[] value);
        [DllImport(N, CallingConvention = C)] public static extern int co_begin(ref Core.AvInfo a);
        [DllImport(N, CallingConvention = C)] public static extern void co_run(IntPtr run, int quick);
        [DllImport(N, CallingConvention = C)] public static extern int co_av(ref Core.AvInfo a);
        [DllImport(N, CallingConvention = C)] public static extern void co_picture(out Picture p);
        [DllImport(N, CallingConvention = C)] public static extern int co_sound(out IntPtr p);
        [DllImport(N, CallingConvention = C)] public static extern void co_input(int port, int keys, int lx, int ly, int rx, int ry, int l2, int r2);
        [DllImport(N, CallingConvention = C)] public static extern int co_buzz(int port);
        [DllImport(N, CallingConvention = C)] public static extern void co_card(out IntPtr device, out IntPtr context);
        [DllImport(N, CallingConvention = C)] public static extern void co_ours(int on);
        [DllImport(N, CallingConvention = C)] public static extern void co_watch(int on, int rims);      // rims: whether flat things in square pictures are to reach further, which only some cores need
        [DllImport(N, CallingConvention = C)] public static extern void co_hud(int on);
        [DllImport(N, CallingConvention = C)] public static extern void co_far(int plain); [DllImport(N, CallingConvention = C)] public static extern int co_sent(); [DllImport(N, CallingConvention = C)] public static extern int co_drew();
        [DllImport(N, CallingConvention = C)] public static extern IntPtr co_hud_next(out int w, out int h, out ulong sum);
        [DllImport(N, CallingConvention = C)] public static extern void co_hud_done(ulong sum, IntPtr made);
        [DllImport(N, CallingConvention = C)] public static extern int co_hud_count(); [DllImport(N, CallingConvention = C)] public static extern void co_hud_why([Out] int[] to);
        [DllImport(N, CallingConvention = C)] public static extern int co_lost();
        [DllImport(N, CallingConvention = C)] public static extern int co_exact();
        [DllImport(N, CallingConvention = C)] public static extern IntPtr co_map();
        [DllImport(N, CallingConvention = C)] public static extern int co_discs(out int now);
        [DllImport(N, CallingConvention = C)] public static extern int co_disc(int i);
        [DllImport(N, CallingConvention = C)] public static extern int co_read(byte[] to);
        [DllImport(N, CallingConvention = C)] public static extern void co_end();
        [DllImport(N, CallingConvention = C, CharSet = CharSet.Unicode)] public static extern int co_warm(string shaders);
        [DllImport(N, CallingConvention = C)] public static extern void co_close();
        public static byte[] Text(string s) { return System.Text.Encoding.UTF8.GetBytes((s ?? "") + "\0"); }
        public static string Read(IntPtr p) { if (p == IntPtr.Zero) return null; int n = 0; while (Marshal.ReadByte(p, n) != 0) n++; var b = new byte[n]; Marshal.Copy(p, b, 0, n); return System.Text.Encoding.UTF8.GetString(b); }
    }
}
