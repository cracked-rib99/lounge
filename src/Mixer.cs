using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

namespace Lounge
{
    // Windows' list of sound devices. Windows hands out the same object every time, so it must neither be given a class of its own in each place that asks
    // (.NET then refuses it to the second one) nor be released while another thread uses it.
    static class Devices { public static object Finder() { return Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))); } }

    // The volume of one program in Windows' own mixer, such as a game's, or Discord's beside it. Windows remembers it; the program itself is not touched.
    static class Mixer
    {
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IFinder { [PreserveSig] int All(int flow, int state, out IDevices d); }
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDevices { [PreserveSig] int Count(out uint n); [PreserveSig] int Item(uint i, out IDevice d); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDevice { [PreserveSig] int Activate(ref Guid id, int context, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IManager { void S1(); void S2(); [PreserveSig] int Sessions(out ISessions s); }
        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface ISessions { [PreserveSig] int Count(out int n); [PreserveSig] int Item(int i, [MarshalAs(UnmanagedType.IUnknown)] out object s); }
        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface ISession { void S1(); void S2(); void S3(); void S4(); void S5(); void S6(); void S7(); void S8(); void S9(); void S10(); void S11(); [PreserveSig] int Process(out uint pid); }
        [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IVolume { [PreserveSig] int SetLevel(float v, IntPtr who); [PreserveSig] int GetLevel(out float v); [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool on, IntPtr who); [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool on); }

        // Every sound this program has open, on whichever device.
        static int[] Pids(string app) { return Process.GetProcessesByName(app).Select(p => { using (p) return p.Id; }).ToArray(); }
        static void Each(int[] mine, Action<IVolume> f)
        {
            if (mine.Length == 0) return; object finder = null; IDevices all = null;
            try
            {
                uint n; finder = Devices.Finder(); if (((IFinder)finder).All(0, 1, out all) != 0 || all.Count(out n) != 0) return; var id = typeof(IManager).GUID;
                for (uint i = 0; i < n; i++)
                {
                    IDevice d = null; object m = null; ISessions s = null; int k;
                    try
                    {
                        if (all.Item(i, out d) != 0 || d.Activate(ref id, 23, IntPtr.Zero, out m) != 0 || ((IManager)m).Sessions(out s) != 0 || s.Count(out k) != 0) continue;
                        for (int j = 0; j < k; j++) { object o = null; uint pid; try { if (s.Item(j, out o) == 0 && ((ISession)o).Process(out pid) >= 0 && mine.Contains((int)pid)) f((IVolume)o); } finally { Free(o); } }
                    }
                    finally { Free(s); Free(m); Free(d); }
                }
            }
            catch (Exception e) { Store.Log("Mixer: " + e.Message); }
            finally { Free(all); }
        }
        static void Free(object o) { if (o != null) Marshal.ReleaseComObject(o); }

        public static bool Pretend; static int level = 80; static bool off;      // tests leave the real mixer alone
        public static bool Runs(string app) { if (Pretend) return true; var p = app == null ? new Process[0] : Process.GetProcessesByName(app); foreach (var x in p) x.Dispose(); return p.Length > 0; }
        // 0 to 100, or -1 while the program has made no sound yet.
        public static int Get(string app, out bool muted) { return Get(Pids(app), out muted); }
        public static int Get(int[] pids, out bool muted)
        {
            if (Pretend) { muted = off; return level; } int best = -1; bool m = false; Each(pids, v => { float x; bool b; if (v.GetLevel(out x) != 0) return; int n = (int)Math.Round(x * 100); if (n > best) { best = n; m = v.GetMute(out b) == 0 && b; } }); muted = m; return best;
        }
        public static void Set(string app, int to, bool muted) { Set(Pids(app), to, muted); }
        public static void Set(int[] pids, int to, bool muted) { if (Pretend) { level = to; off = muted; return; } Each(pids, v => { v.SetLevel(to / 100f, IntPtr.Zero); v.SetMute(muted, IntPtr.Zero); }); }
    }
}
