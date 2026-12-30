using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Threading;

namespace Lounge
{
    // New versions of Lounge itself, from its releases on GitHub. Looking only reads the version; installing is always chosen by hand.
    // A download must match GitHub's checksum and carry the signature of Lounge's own builds, and must start once, before anything is replaced.
    static class Renew
    {
        public class Failure : Exception { public Failure(string m) : base(m) { } }
        public class Release { public Version Number; public string Name, Url, Sum, News; public long Size; }
        public static string Server = "https://github.com/cracked-rib99/lounge/releases/";
        // Who may sign: the certificate of build.ps1. A release that changes it must come with the new one listed here and still be signed by the old one.
        static readonly string[] signers = { "78B3D80B41A72F5B773FB1B4E8BC9F24122933E2" };
        public static volatile bool Busy, Stop; public static volatile string Step; public static volatile Release Found;
        public static readonly Version Mine = Short(Assembly.GetExecutingAssembly().GetName().Version);
        static Version Short(Version v) { return new Version(v.Major, v.Minor, Math.Max(0, v.Build)); }
        public static string Say(Version v) { return v.Build > 0 ? v.ToString(3) : v.ToString(2); }
        static string Folder { get { return Path.Combine(Store.DataDir, "update"); } }
        static string Exe { get { return Path.Combine(Store.AppDir, "Lounge.exe"); } }

        static HttpWebRequest Ask(string url) { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; var r = (HttpWebRequest)WebRequest.Create(url); r.UserAgent = "Lounge"; r.Timeout = r.ReadWriteTimeout = 20000; return r; }

        // Null when there is nothing newer. Asks the release page itself: GitHub's interface for programs only answers 60 times an hour for everyone behind one connection.
        // The page leads on to the newest release, whose update.json (made by release.ps1) says what to fetch.
        public static Release Look()
        {
            Step = "Looking"; string tag, text;
            try
            {
                var q = Ask(Server + "latest"); q.Method = "HEAD"; q.AllowAutoRedirect = false; using (var a = q.GetResponse()) tag = Regex.Match(a.Headers["Location"] ?? "", @"/releases/tag/v(\d+\.\d+(\.\d+)?)$").Groups[1].Value;
                if (tag == "") throw new Failure("GitHub's answer makes no sense"); var v = Short(new Version(tag)); if (v <= Mine) { Found = null; return null; }
                using (var a = Ask(Server + "download/v" + tag + "/update.json").GetResponse()) using (var s = new StreamReader(a.GetResponseStream(), Encoding.UTF8)) { var b = new char[20000]; text = new string(b, 0, s.ReadBlock(b, 0, b.Length)); }
                Sheet d; try { d = new JavaScriptSerializer().Deserialize<Sheet>(text); } catch (Exception e) { Store.Log("Update: " + e.Message); d = null; }
                if (d == null || d.Version != tag || !Regex.IsMatch(d.File ?? "", @"^[\w.-]+\.zip$") || !Regex.IsMatch(d.Sha256 ?? "", "^[0-9a-f]{64}$") || d.Size < 1000 || d.Size > 300000000) throw new Failure("GitHub's answer makes no sense");
                return Found = new Release { Number = v, Name = Say(v), Url = Server + "download/v" + tag + "/" + d.File, Sum = d.Sha256, Size = d.Size, News = d.New == null || d.New.Length == 0 ? "" : "New: " + string.Join("; ", d.New.Take(6)) + "." };
            }
            catch (WebException e)
            {
                Store.Log("Update: " + e.Message); var h = e.Response as HttpWebResponse; if (h == null) throw new Failure("Could not reach GitHub. Check your internet connection");
                throw new Failure(h.StatusCode == HttpStatusCode.NotFound ? "The newest version has no download yet. Try again later" : "GitHub is busy. Try again later");
            }
        }
        class Sheet { public string Version, File, Sha256; public long Size; public string[] New; }

        // Fetches, checks and puts the new version in place. Afterwards only a restart is missing.
        public static void Install(Release r)
        {
            string fresh = Path.Combine(Folder, "new"), before = Path.Combine(Folder, "before"), zip = Path.Combine(Folder, "Lounge.zip");
            try
            {
                Clear(fresh); Directory.CreateDirectory(fresh); string probe = Path.Combine(Store.AppDir, "Lounge.new"); File.WriteAllText(probe, ""); File.Delete(probe);
            }
            catch (UnauthorizedAccessException) { throw new Failure("Lounge may not write to its own folder. Move it to a folder of yours"); }
            try
            {
                Fetch(r, zip); Step = "Checking"; Unpack(zip, fresh); string exe = Path.Combine(fresh, "Lounge.exe"); if (!File.Exists(exe)) throw new Failure("The download has no Lounge in it"); Check(exe, r.Number);
                Step = "Installing"; Swap(fresh, before);
            }
            finally { try { File.Delete(zip); Clear(fresh); } catch (IOException e) { Store.Log("Update: " + e.Message); } catch (UnauthorizedAccessException e) { Store.Log("Update: " + e.Message); } }
        }
        static void Clear(string dir) { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        static void Fetch(Release r, string to)
        {
            Step = "Downloading 0%"; long n = 0;
            try
            {
                using (var a = Ask(r.Url).GetResponse()) using (var s = a.GetResponseStream()) using (var f = File.Create(to)) { if (a.ResponseUri.Scheme != new Uri(Server).Scheme) throw new Failure("The download was sent somewhere unsafe"); var b = new byte[1 << 16]; int k; while (!Stop && n <= r.Size && (k = s.Read(b, 0, b.Length)) > 0) { f.Write(b, 0, k); n += k; Step = "Downloading " + Math.Min(100, n * 100 / r.Size) + "%"; } }
            }
            catch (WebException e) { Store.Log("Update: " + e.Message); throw new Failure("The download broke off. Nothing was changed"); }
            catch (IOException e) { Store.Log("Update: " + e.Message); throw new Failure("The download broke off. Nothing was changed"); }
            if (Stop) throw new Failure("Update cancelled. Nothing was changed"); if (n != r.Size) throw new Failure("The download broke off. Nothing was changed"); string sum; using (var f = File.OpenRead(to)) using (var h = SHA256.Create()) sum = BitConverter.ToString(h.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
            if (sum != r.Sum) throw new Failure("The download is damaged. Nothing was changed");
        }
        // What belongs to the player is never touched, whatever the zip holds.
        static bool Theirs(string name) { string top = name.Split('/')[0].ToLowerInvariant(); return top == "data" || top == "cores" || top.StartsWith("config.") && top != "config.example.json"; }
        static void Unpack(string zip, string to)
        {
            string root = Path.GetFullPath(to) + "\\"; long all = 0;
            try
            {
                using (var z = ZipFile.OpenRead(zip)) foreach (var e in z.Entries)
                {
                    string name = e.FullName.Replace('\\', '/'); if (name.EndsWith("/")) continue; if (!name.StartsWith("Lounge/")) throw new Failure("The download is not laid out as expected. Nothing was changed"); name = name.Substring(7);
                    string path = Path.GetFullPath(Path.Combine(root, name)); if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase) || (all += e.Length) > 600000000) throw new Failure("The download is not laid out as expected. Nothing was changed");
                    if (Theirs(path.Substring(root.Length).Replace('\\', '/'))) continue; Directory.CreateDirectory(Path.GetDirectoryName(path)); e.ExtractToFile(path);
                }
            }
            catch (InvalidDataException) { throw new Failure("The download is damaged. Nothing was changed"); }
        }
        static void Check(string exe, Version v)
        {
            string who = ""; try { who = X509Certificate.CreateFromSignedFile(exe).GetCertHashString(); } catch (CryptographicException) { }
            uint seal = Seal(exe); if (!signers.Contains(who) || seal != 0 && seal != 0x800B0109) { Store.Log("Update: signed by " + who + ", " + seal.ToString("x")); throw new Failure("The download is not signed by Lounge's maker. Nothing was changed"); }     // 0x800B0109: whole, but the certificate is a self-made one
            var i = FileVersionInfo.GetVersionInfo(exe); if (Short(new Version(i.FileMajorPart, i.FileMinorPart, i.FileBuildPart)) != v) throw new Failure("The download holds another version. Nothing was changed");
            int code = -1; try { using (var p = Process.Start(new ProcessStartInfo(exe, "--ready") { UseShellExecute = false })) { if (p.WaitForExit(30000)) code = p.ExitCode; else p.Kill(); } } catch (System.ComponentModel.Win32Exception e) { Store.Log("Update: " + e.Message); }
            if (code != Ready) { Store.Log("Update: trial start gave " + code); throw new Failure("The new version does not start here. A virus scanner may block it. Nothing was changed"); }
        }
        public const int Ready = 42;
        // A running program can be renamed, but not overwritten. So the old files are moved aside, and moved back should anything go wrong.
        static void Swap(string fresh, string before)
        {
            Clear(before); Directory.CreateDirectory(before); var done = new List<string[]>(); bool source = Directory.Exists(Path.Combine(Store.AppDir, ".git"));      // where Lounge is built, only the program is replaced
            Action<string, string> move = (a, b) => { Directory.CreateDirectory(Path.GetDirectoryName(b)); File.Move(a, b); done.Add(new[] { a, b }); };
            try
            {
                foreach (var f in Directory.GetFiles(fresh, "*", SearchOption.AllDirectories).OrderBy(x => x.EndsWith("Lounge.exe") ? 1 : 0))
                {
                    string name = f.Substring(fresh.Length + 1), to = Path.Combine(Store.AppDir, name); if (source && name != "Lounge.exe") continue; if (File.Exists(to)) move(to, Path.Combine(before, name)); move(f, to);
                }
            }
            catch (Exception e)
            {
                Store.Log("Update: " + e.Message); done.Reverse(); foreach (var d in done) try { File.Move(d[1], d[0]); } catch (Exception x) { Store.Log("Update: could not put back " + d[0] + ": " + x.Message); }
                if (e is IOException || e is UnauthorizedAccessException) throw new Failure(File.Exists(Exe) ? "Could not replace the old version. Nothing was changed" : "Something went wrong. The old Lounge is in data\\update\\before"); throw;
            }
        }
        // The same start as this one, once this one is gone.
        public static void Restart()
        {
            var a = Environment.GetCommandLineArgs().Skip(1).ToList(); int i = a.IndexOf("--fell"); if (i >= 0) a.RemoveRange(i, Math.Min(3, a.Count - i)); a.Add("--fell"); a.Add(Process.GetCurrentProcess().Id.ToString());
            Process.Start(new ProcessStartInfo(Exe, string.Join(" ", a.Select(x => "\"" + (x.EndsWith("\\") ? x + "\\" : x) + "\""))) { UseShellExecute = false, WorkingDirectory = Store.AppDir });
        }

        // ---- is the file as it was when it was signed?
        [StructLayout(LayoutKind.Sequential)] struct TrustFile { public int Size; public IntPtr Path, File, Known; }
        [StructLayout(LayoutKind.Sequential)] struct TrustData { public int Size; public IntPtr Policy, Sip; public int Ui, Revoked, Choice; public IntPtr File; public int State; public IntPtr Handle, Url; public int Flags, Context; public IntPtr Signature; }
        [DllImport("wintrust.dll")] static extern uint WinVerifyTrust(IntPtr window, ref Guid action, ref TrustData data);
        static uint Seal(string path)
        {
            var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"); var f = new TrustFile { Size = Marshal.SizeOf(typeof(TrustFile)), Path = Marshal.StringToHGlobalUni(path) }; var at = Marshal.AllocHGlobal(f.Size);
            try { Marshal.StructureToPtr(f, at, false); var d = new TrustData { Size = Marshal.SizeOf(typeof(TrustData)), Ui = 2, Choice = 1, File = at, Flags = 0x1000 }; return WinVerifyTrust(new IntPtr(-1), ref action, ref d); }     // no window, nothing fetched
            finally { Marshal.FreeHGlobal(at); Marshal.FreeHGlobal(f.Path); }
        }
    }

    partial class MainWindow
    {
        string Newer { get { var f = Renew.Found; return f == null ? null : f.Name; } }
        void UpdateMenu()
        {
            // The rows stay where they are while it looks: only the word on the right changes.
            string said = null; menu.Show("Update Lounge", "You have version " + Renew.Say(Renew.Mine) + ". New versions come from Lounge's page on GitHub. Your games, saves, covers and settings stay as they are.", () => new List<MenuItemDef> {
                Newer != null ? I("Update to " + Newer, OfferUpdate, Renew.Busy ? Renew.Step : Mb(Renew.Found), true) : I("Look for a new version", () => { said = null; Renewing(() => { var w = Stopwatch.StartNew(); try { return Renew.Look() == null ? said = "You have the newest" : ""; } finally { global::System.Threading.Thread.Sleep((int)Math.Max(0, 700 - w.ElapsedMilliseconds)); } }); }, Renew.Busy ? Renew.Step : said, true),
                I("Look by itself", () => { Store.Settings.Updates = !Store.Settings.Updates; Store.SaveSettings(); }, Store.Settings.Updates ? "Once a day" : "Off", true) });
        }
        static string Mb(Renew.Release r) { return Math.Ceiling(r.Size / 1e6) + " MB"; }
        void OfferUpdate()
        {
            var r = Renew.Found; if (r == null) return;
            menu.Show("Lounge " + r.Name, (r.News + " Lounge downloads " + Mb(r) + ", checks it and restarts.").Trim(), () => new List<MenuItemDef> {
                I("Update and restart", () => { if (Renew.Busy) return; if (Player.Now != null || runner.Current != null) { Toast("Quit the game first"); return; } if (Cores.Busy) { Toast("The cores are being updated. Try again in a moment"); return; } Renewing(() => { Renew.Install(r); return null; }, () => { Store.Settings.UpdateMade = r.Name; Store.SaveSettings(); if (Player.Now != null || runner.Current != null) { Renew.Busy = false; Renew.Found = null; menu.Refresh(); Toast("Lounge " + r.Name + " is in place and comes with the next start"); return; } Renew.Restart(); Leave(); }); }, Renew.Busy ? Renew.Step : null, true),
                Renew.Busy ? I("Cancel", () => { Renew.Stop = true; }, null, true) : I("Not now", () => menu.Back(), null, true) });
        }
        void Renewing(Func<string> run, Action then = null)
        {
            if (Renew.Busy) return; Renew.Busy = true; Renew.Stop = false; Renew.Step = Renew.Found == null ? "Looking" : "Starting"; menu.Refresh();
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; string shown = null; t.Tick += (s, e) => { if (shown != Renew.Step) { shown = Renew.Step; menu.Refresh(); } }; t.Start(); bool good = false;
            Task.Run(() => { try { var m = run(); good = true; return m; } catch (Renew.Failure e) { return e.Message; } catch (Exception e) { Store.Log("Update: " + e); return "That did not work. See data\\log.txt"; } }).ContinueWith(r => Post(() =>
            {
                t.Stop(); if (good && then != null) try { then(); return; } catch (Exception e) { Store.Log("Update: " + e); Toast("The new version is in place. Close Lounge and start it again"); Renew.Busy = false; menu.Refresh(); return; }
                Renew.Busy = false; menu.Refresh(); if (!good) Toast(r.Result);      // what went well can be read in the row
            }));
        }
        // After the start: says that an update worked, and looks for the next one, at most once a day.
        void LookForUpdate()
        {
            var o = Store.Settings; if (o.UpdateMade != "") { bool now = o.UpdateMade == Renew.Say(Renew.Mine); o.UpdateMade = ""; Store.SaveSettings(); if (now) Toast("Lounge is now version " + Renew.Say(Renew.Mine)); }
            long time = DateTimeOffset.UtcNow.ToUnixTimeSeconds(); if (!o.Updates || Renew.Busy || time >= o.UpdateAsked && time - o.UpdateAsked < 86400) return;
            Task.Run(() => { try { return Renew.Look(); } catch (Renew.Failure) { return null; } catch (Exception e) { Store.Log("Update: " + e.Message); return null; } }).ContinueWith(t => Post(() =>
            {
                o.UpdateAsked = time; var r = t.Result; bool fresh = r != null && o.UpdateTold != r.Name; if (fresh) o.UpdateTold = r.Name; Store.SaveSettings();
                if (fresh) Notices.Post(new Notice { Kind = Alert.Lounge, Icon = "\uE896", Title = "Lounge " + r.Name + " is ready", Text = "Settings, then Update Lounge", To = "update", From = r.Name });
            }));
        }
    }
}
