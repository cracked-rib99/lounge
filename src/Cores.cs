using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Lounge
{
    // The cores Lounge plays old consoles with, from the libretro project's own download server. It builds them every night, so there is no version number: the date of the build is what tells two apart.
    static class Cores
    {
        public class Mark { public string Now, Before; }        // the server's date and size of the build that is here, and of the one kept from before
        public class Failure : Exception { public Failure(string why) : base(why) { } }
        public static string Server = "https://buildbot.libretro.com"; static readonly object gate = new object(); static Dictionary<string, Mark> marks; static readonly Dictionary<string, string> there = new Dictionary<string, string>();
        public static volatile bool Busy; public static string Step = ""; public static bool Checked { get { lock (gate) return there.Count > 0; } }
        static string Dir { get { return Path.GetDirectoryName(Player.Dll(Player.Units[0])); } }
        static string Old(Player.Unit u) { return Path.Combine(Dir, "previous", Path.GetFileName(Player.Dll(u))); }
        static Dictionary<string, Mark> Marks { get { return marks ?? (marks = Store.ReadFile<Dictionary<string, Mark>>(Path.Combine(Dir, "builds.json")) ?? new Dictionary<string, Mark>()); } }
        static Mark Of(Player.Unit u) { Mark m; if (!Marks.TryGetValue(u.File, out m)) Marks[u.File] = m = new Mark(); return m; }
        static void Save() { File.WriteAllText(Path.Combine(Dir, "builds.json"), new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(Marks)); }

        // Built for Lounge: the server has no newer one, and what it has under this name is another.
        public static bool Ours(Player.Unit u) { return u.File == "xemu" && XboxCore.Own || u.File == "pcsx2" && Ps2Core.Own; }
        public static bool Here(Player.Unit u) { return File.Exists(Player.Dll(u)); }
        public static bool HasOld(Player.Unit u) { return File.Exists(Old(u)); }
        // A newer build is there, or it is not known which one is here.
        public static bool Newer(Player.Unit u) { lock (gate) { string t; return !Ours(u) && Here(u) && there.TryGetValue(u.File, out t) && Of(u).Now != t; } }
        public static string Day(string mark) { DateTime d; return mark != null && DateTime.TryParse(mark.Split('|')[0], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out d) ? d.ToString("d MMM yyyy") : "unknown"; }
        public static string Built(Player.Unit u) { lock (gate) return Day(Of(u).Now); }
        public static string Say(Player.Unit u) { lock (gate) return !Here(u) ? "Not installed" : Ours(u) ? "Built for Lounge" : Lacks(u) ? "Files missing" : !there.ContainsKey(u.File) ? "" : Newer(u) ? "New build" : "Up to date"; }

        // What two of the cores need beside them, from the same server: fonts, shaders and tables. The file named last is there once all of it is.
        static readonly Dictionary<string, string[]> packs = new Dictionary<string, string[]> { { "ppsspp", new[] { "PPSSPP", "PPSSPP/", "PPSSPP/compat.ini" } }, { "dolphin", new[] { "Dolphin", "dolphin-emu/", "dolphin-emu/Sys/codehandler.bin" } } };
        static bool Lacks(Player.Unit u) { string[] p; return packs.TryGetValue(u.File, out p) && !File.Exists(Path.Combine(Player.SystemDir, p[2])); }
        public static bool Missing(Player.Unit u) { return !Here(u) || Lacks(u); }
        // About how much there is to download, in MB.
        static readonly Dictionary<string, double> sizes = new Dictionary<string, double> { { "mesen", 1.3 }, { "snes9x", 1.4 }, { "genesis_plus_gx", .9 }, { "swanstation", 3.1 }, { "mupen64plus_next", 3.1 }, { "ppsspp", 6.9 }, { "dolphin", 7.5 }, { "pcsx2", 6 }, { "xemu", 14.2 }, { "stella", 2.1 }, { "fbneo", 21.7 }, { "gambatte", .5 }, { "geolith", .4 }, { "mednafen_saturn", 1.9 }, { "flycast", 8 }, { "mgba", .6 }, { "melonds", 1.3 }, { "azahar", 12.5 }, { "+ppsspp", 10 }, { "+dolphin", 3.4 } };
        public static string Size(IEnumerable<Player.Unit> l) { return Math.Ceiling(l.Sum(u => (Here(u) ? 0 : sizes[u.File]) + (Lacks(u) ? sizes["+" + u.File] : 0))) + " MB"; }

        static HttpWebRequest Ask(Player.Unit u, string how) { return Ask("/nightly/windows/x86_64/latest/" + u.File + "_libretro.dll.zip", how); }
        static HttpWebRequest Ask(string what, string how) { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; var r = (HttpWebRequest)WebRequest.Create(Server + what); r.Method = how; r.UserAgent = "Lounge"; r.AllowAutoRedirect = false; r.Timeout = r.ReadWriteTimeout = 20000; r.ServicePoint.ConnectionLimit = 6; return r; }
        static string Read(HttpWebResponse a) { if (a.StatusCode != HttpStatusCode.OK || a.ContentLength < 1000 || a.ContentLength > 200000000) throw new Failure("The server's answer makes no sense."); return (a.Headers["Last-Modified"] ?? "") + "|" + a.ContentLength; }
        // Only asks for dates; nothing is downloaded.
        public static void Check()
        {
            var got = new Dictionary<string, string>(); Parallel.ForEach(Player.Kinds, new ParallelOptions { MaxDegreeOfParallelism = 5 }, u => { try { using (var a = (HttpWebResponse)Ask(u, "HEAD").GetResponse()) { string m = Read(a); lock (got) got[u.File] = m; } } catch (WebException e) { Store.Log("Cores: " + u.File + ": " + e.Message); } catch (Failure e) { Store.Log("Cores: " + u.File + ": " + e.Message); } });
            if (got.Count == 0) throw new Failure("Could not reach the libretro server."); lock (gate) foreach (var p in got) there[p.Key] = p.Value;
        }
        static string Fetch(HttpWebRequest r, string to, string name)
        {
            using (var a = (HttpWebResponse)r.GetResponse())
            {
                string mark = Read(a); long all = a.ContentLength, n = 0; using (var s = a.GetResponseStream()) using (var f = File.Create(to)) { var b = new byte[1 << 16]; int k; while ((k = s.Read(b, 0, b.Length)) > 0) { f.Write(b, 0, k); n += k; if (n > all) break; Step = name + " " + n * 100 / all + "%"; } }
                if (n != all) throw new Failure("The download of " + name + " broke off."); return mark;
            }
        }
        // Puts the support files in place. A file that is there already stays as it is.
        static void Bring(Player.Unit u, string fresh)
        {
            var p = packs[u.File]; string zip = Path.Combine(fresh, p[0] + ".files.zip"), root = Path.GetFullPath(Player.SystemDir) + "\\";
            try
            {
                Fetch(Ask("/assets/system/" + p[0] + ".zip", "GET"), zip, u.Name + "'s files"); Step = "Unpacking " + u.Name;
                using (var z = ZipFile.OpenRead(zip))
                {
                    var l = z.Entries.Where(x => x.Name != "").ToList(); Func<ZipArchiveEntry, string> to = x => Path.GetFullPath(Path.Combine(root, x.FullName));
                    if (!l.Any(x => x.FullName == p[2]) || l.Count > 20000 || l.Sum(x => x.Length) > 200000000 || l.Any(x => !x.FullName.StartsWith(p[1]) || !to(x).StartsWith(root + p[1].TrimEnd('/') + "\\", StringComparison.OrdinalIgnoreCase))) throw new Failure("The files for " + u.Name + " are not what they should be.");
                    foreach (var x in l.OrderBy(x => x.FullName == p[2])) { string f = to(x), t = f + ".new"; if (File.Exists(f)) continue; Directory.CreateDirectory(Path.GetDirectoryName(f)); x.ExtractToFile(t, true); File.Move(t, f); }
                }
                Store.Log("Cores: the files for " + u.Name + " are there");
            }
            finally { try { File.Delete(zip); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
        // Fetches a core, looks whether it is one, and only then puts it in the place of the old one, which is kept. True when it was a different build.
        public static bool Get(Player.Unit u)
        {
            if (Ours(u)) return false;
            string fresh = Path.Combine(Dir, "new"), zip = Path.Combine(fresh, u.File + ".zip"), dll = Path.Combine(fresh, Path.GetFileName(Player.Dll(u))), mark; Directory.CreateDirectory(fresh);
            try
            {
                bool files = Lacks(u); if (files) Bring(u, fresh); mark = Fetch(Ask(u, "GET"), zip, u.Name);
                Step = "Checking " + u.Name;
                using (var z = ZipFile.OpenRead(zip))
                {
                    if (z.Entries.Count != 1 || z.Entries[0].FullName != Path.GetFileName(dll) || z.Entries[0].Length > 400000000) throw new Failure("The download of " + u.Name + " does not hold what it should."); z.Entries[0].ExtractToFile(dll, true);
                }
                var d = File.ReadAllBytes(dll); if (!Core64(d)) throw new Failure("The download of " + u.Name + " is not a core for this PC.");
                lock (gate)
                {
                    string to = Player.Dll(u), old = Old(u); var m = Of(u); if (File.Exists(to) && new FileInfo(to).Length == d.Length && File.ReadAllBytes(to).SequenceEqual(d)) { m.Now = there[u.File] = mark; Save(); return files; }
                    // A core still in memory can be renamed, though not deleted.
                    if (File.Exists(to)) { Directory.CreateDirectory(Path.GetDirectoryName(old)); Away(old); File.Move(to, old); m.Before = m.Now; }
                    try { File.Move(dll, to); } catch { if (!File.Exists(to) && File.Exists(old)) File.Move(old, to); throw; } m.Now = there[u.File] = mark; Save(); Store.Log("Cores: " + u.Name + " is now the build of " + Day(mark)); return true;
                }
            }
            catch (WebException e) { Store.Log("Cores: " + u.File + ": " + e.Message); throw new Failure("Could not download " + u.Name + "."); }
            catch (InvalidDataException) { throw new Failure("The download of " + u.Name + " is damaged."); }
            catch (IOException e) { Store.Log("Cores: " + u.File + ": " + e.Message); throw new Failure(u.Name + " could not be replaced. See data\\log.txt"); }
            catch (UnauthorizedAccessException e) { Store.Log("Cores: " + u.File + ": " + e.Message); throw new Failure(u.Name + " could not be replaced. See data\\log.txt"); }
            finally { foreach (string f in new[] { zip, dll }) try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
        static void Away(string f) { if (!File.Exists(f)) return; try { File.Delete(f); } catch (UnauthorizedAccessException) { string t = f + ".old"; File.Delete(t); File.Move(f, t); } }
        // Changes places with the build from before.
        public static void Back(Player.Unit u)
        {
            lock (gate)
            {
                string to = Player.Dll(u), old = Old(u), t = old + ".swap"; try { File.Move(to, t); try { File.Move(old, to); } catch { File.Move(t, to); throw; } File.Move(t, old); } catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; Store.Log("Cores: " + e.Message); throw new Failure(u.Name + " could not be changed back. See data\\log.txt"); }
                var m = Of(u); string s = m.Now; m.Now = m.Before; m.Before = s; Save(); Store.Log("Cores: " + u.Name + " went back to the build of " + Day(m.Now));
            }
        }
        // A 64-bit library with the entry every core has. Nothing in it is run for this.
        static bool Core64(byte[] d)
        {
            if (d.Length < 4096 || d[0] != 'M' || d[1] != 'Z') return false; int p = BitConverter.ToInt32(d, 60); if (p < 64 || p > d.Length - 64 || BitConverter.ToUInt32(d, p) != 0x4550 || BitConverter.ToUInt16(d, p + 4) != 0x8664 || (BitConverter.ToUInt16(d, p + 22) & 0x2000) == 0) return false;
            var want = Encoding.ASCII.GetBytes("\0retro_run\0"); for (int i = 0; (i = Array.IndexOf(d, (byte)0, i)) >= 0 && i <= d.Length - want.Length; i++) { int k = 1; while (k < want.Length && d[i + k] == want[k]) k++; if (k == want.Length) return true; } return false;
        }
    }

    partial class MainWindow
    {
        void CoresMenu()
        {
            menu.Show("Cores", "Lounge plays old consoles with these, from the libretro project. A new build can bring fixes, and now and then a fault, so the one before is kept. Your saved games stay; save states may not work in another build.", () =>
            {
                if (Cores.Busy) return new List<MenuItemDef> { I("Working", () => { }, Cores.Step, true) }; var gone = Player.Kinds.Where(Cores.Missing).ToList(); var fresh = Player.Kinds.Where(Cores.Newer).ToList();
                var m = new List<MenuItemDef> { fresh.Count > 0 ? I("Update all", () => GetCores(fresh), fresh.Count + (fresh.Count == 1 ? " new build" : " new builds"), true) : I("Look for new builds", () => CoreWork(() => { Cores.Check(); return Player.Kinds.Any(Cores.Newer) ? "There are new builds" : "Every core is up to date"; }), Cores.Checked ? "All up to date" : null, true) };
                if (gone.Count > 0) m.Insert(0, I("Download all", () => GetCores(gone), gone.Count + " missing, " + Cores.Size(gone), true)); foreach (var one in Player.Kinds) { var u = one; int more = Player.Plays(u).Length; m.Add(I(more == 1 ? u.Platform : more == 2 ? string.Join(", ", Player.Plays(u)) : u.Platform + " and " + (more - 1) + " more", () => CoreOne(u), Cores.Say(u) == "" ? u.Name : Cores.Say(u), true)); } return m;
            });
        }
        // What only the player can add: a console's own software belongs to its maker.
        static string Yours(params string[] platforms) { var l = platforms.Select(Player.Of).Where(u => u.Platform.StartsWith("PlayStation") || u.Platform == "Xbox" || u.Yours != null).ToList(); return string.Concat(l.Select(u => " " + (platforms.Length > 1 ? u.Platform + ": " : "") + (u.Yours ?? "It needs the console's BIOS from you.")).ToArray()); }
        void CoreOne(Player.Unit u)
        {
            var l = Player.Plays(u); string plays = "Plays " + (l.Length == 1 ? l[0] : string.Join(", ", l.Take(l.Length - 1)) + " and " + l.Last()) + " games"; menu.Show(u.Name, (Cores.Here(u) ? plays + "." : plays + " inside Lounge.") + Yours(l), () =>
            {
                var m = new List<MenuItemDef>(); if (Cores.Busy) { m.Add(I("Working", () => { }, Cores.Step, true)); return m; }
                if (Cores.Ours(u)) m.Add(I("Version", () => Toast("This one is not from the server"), Cores.Say(u))); else m.Add(I(Cores.Missing(u) ? "Download" : "Update", () => GetCores(new List<Player.Unit> { u }), Cores.Missing(u) ? (Cores.Here(u) ? "Files missing, " : "") + Cores.Size(new[] { u }) : Cores.Built(u) == "unknown" ? Cores.Say(u) : Cores.Say(u) == "Up to date" ? "Up to date, " + Cores.Built(u) : "Here: " + Cores.Built(u), true));
                if (u.Platform == "Xbox") m.Add(I("Boot ROM, BIOS and hard disk", XboxCoreMenu, XboxSay, true));
                if (Cores.Here(u) && Cores.HasOld(u)) m.Add(I("Use the build from before", () => CoreWork(() => { Cores.Back(u); return u.Name + " is the build from before again"; }), null, true)); return m;
            });
        }
        void GetCores(List<Player.Unit> l, Action then = null)
        {
            var had = l.Where(Cores.Here).ToList();
            CoreWork(() =>
            {
                int done = 0; string bad = null; foreach (var u in l) try { if (Cores.Get(u)) done++; } catch (Cores.Failure e) { bad = e.Message; }
                return bad != null ? bad + (done > 0 ? " Ready: " + done + "." : " Nothing was changed.") : done == 0 ? (l.Count == 1 ? l[0].Name + " was" : "They were") + " up to date already" : l.Count == 1 ? l[0].Name + " is ready" : done + (done == 1 ? " core" : " cores") + (had.Count < l.Count ? " ready" : " updated");
            }, had.Count < l.Count, () => { foreach (var u in l.Except(had).Where(Cores.Here)) if (Store.Settings.Outside.Contains(u.Platform)) Player.Use(u.Platform, true); }, then);
        }
        void CoreWork(Func<string> run, bool rescan = false, Action first = null, Action then = null)
        {
            if (Player.Now != null || runner.Current != null) { Toast("Quit the game first"); return; } if (Cores.Busy) return; Cores.Busy = true; Cores.Step = "Asking the server"; menu.Refresh();
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; string shown = null; t.Tick += (s, e) => { if (shown != Cores.Step) { shown = Cores.Step; menu.Refresh(); } }; t.Start();
            Task.Run(() => { try { return run(); } catch (Cores.Failure e) { return e.Message; } catch (Exception e) { Store.Log("Cores: " + e); return "That did not work. See data\\log.txt"; } }).ContinueWith(r => Post(() => { t.Stop(); Cores.Busy = false; if (first != null) first(); menu.Refresh(); Toast(r.Result); if (rescan) Rescan(false, then); }));
        }
        // A game of a console that Lounge could play, had it the core.
        static bool NoCore(Game g) { return g != null && g.Rom != null && NoCore(g.Platform) && (g.Target == null || !Store.Settings.Outside.Contains(g.Platform)); }
        public static bool NoCore(string platform) { var u = Player.Of(platform); return u != null && !Cores.Here(u); }
        void OfferCore(Game g)
        {
            var u = Player.Of(g.Platform); object level = null; Sound.Ok(); Action play = () => { if (menu.Token != level || !Player.Can(g)) return; menu.CloseAll(true); Play(All.FirstOrDefault(x => x.Id == g.Id) ?? g); };
            menu.Show(u.Platform + " core is missing", "To play " + u.Platform + " games itself, Lounge needs " + u.Name + ". It comes from the libretro project." + Yours(u.Platform), () =>
            {
                if (Cores.Busy) return new List<MenuItemDef> { I("Working", () => { }, Cores.Step, true) }; var gone = Player.Kinds.Where(x => Cores.Missing(x) && Player.Plays(x).Any(p => Visible.Any(v => v.Platform == p))).ToList(); if (!gone.Any(x => x.File == u.File)) gone.Add(u); var m = new List<MenuItemDef> { I("Download and play", () => GetCores(new List<Player.Unit> { u }, play), Cores.Size(new[] { u }), true) };
                if (gone.Count > 1) m.Add(I("Download all and play", () => GetCores(gone, play), gone.Count + " cores, " + Cores.Size(gone), true));
                m.Add(g.Target != null ? I("Always play in " + EmuSettings.Title(Emulator.Name(g.Target)), () => { Player.Use(u.Platform, false); Changed(); Play(g); }) : I("Choose an emulator", () => ConsoleMenu(Consoles.Of(u.Platform)))); m.Add(I("Not now", () => { })); return m;
            }); level = menu.Token;
        }
    }
}
