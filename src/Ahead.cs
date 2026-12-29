using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace Lounge
{
    // A hard disk rests after a few seconds without work, and then takes more than half a second for the next piece. A game that loads its world bit by bit stands still for that long.
    // So its disc is read once from front to end while it runs, and Windows keeps it in memory that nothing else needs.
    // The way matters: measured on such a disk, reading in one go made some of the game's own reads wait 600 ms. In the background mode of Windows, in small pieces and without its guessing ahead, they take 12 ms instead of 8.
    class Ahead
    {
        [StructLayout(LayoutKind.Sequential)] struct Memory { public int Size, Load; public ulong All, Free, C, D, E, F, G; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Memory m);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string name, uint access, int share, IntPtr sec, int how, int flags, IntPtr like);
        [DllImport("kernel32.dll")] static extern bool DeviceIoControl(SafeFileHandle h, uint code, int[] a, int na, int[] b, int nb, out int got, IntPtr o);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread(); [DllImport("kernel32.dll")] static extern bool SetThreadPriority(IntPtr t, int p); [DllImport("kernel32.dll")] static extern bool SetThreadInformation(IntPtr t, int what, ref int value, int size);
        const int Piece = 1 << 17; const long Least = 64L << 20, Spare = 4L << 30;      // smaller files are read in a moment; this much memory stays free

        volatile bool stop; Thread thread;
        static long Room() { var m = new Memory { Size = Marshal.SizeOf(typeof(Memory)) }; return GlobalMemoryStatusEx(ref m) ? (long)m.Free - Spare : 0; }
        // Whether the drive has to move something to get to another place. False when Windows cannot tell, as for a share.
        static bool Turns(string file)
        {
            string root = Path.GetPathRoot(Path.GetFullPath(file)); if (root == null || root.Length < 2 || root[1] != ':') return false;
            using (var h = CreateFileW(@"\\.\" + root.Substring(0, 2), 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero)) { int got; var r = new int[3]; return !h.IsInvalid && DeviceIoControl(h, 0x2D1400, new[] { 7, 0, 0 }, 12, r, 12, out got, IntPtr.Zero) && got >= 9 && (r[2] & 0xFF) != 0; }
        }
        public void Start(string file)
        {
            thread = new Thread(() => { try { Read(file); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)) throw; Store.Log("Disc: " + e.Message); } }) { IsBackground = true, Name = "ahead" }; thread.Start();
        }
        public void Stop() { stop = true; }
        void Read(string file)
        {
            long size = new FileInfo(file).Length; if (size < Least || !Turns(file)) return; if (Room() < size) { Store.Log("Disc: too little free memory to read ahead"); return; }
            var clock = System.Diagnostics.Stopwatch.StartNew(); var b = new byte[Piece]; long at = 0; int usual = 5;
            SetThreadPriority(GetCurrentThread(), 0x10000); SetThreadInformation(GetCurrentThread(), 0, ref usual, 4);      // background, but what was read is worth as much as anything else in memory
            using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.RandomAccess))
            {
                for (int n; !stop && (n = s.Read(b, 0, b.Length)) > 0;) { at += n; if ((at & (256L << 20) - 1) == 0 && Room() < 0) break; }
            }
            Store.Log("Disc: " + (at >> 20) + " of " + (size >> 20) + " MB in memory after " + (clock.ElapsedMilliseconds / 1000) + " s");
        }
    }
}
