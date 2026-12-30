using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Lounge
{
    // Achievements in a game Lounge plays itself. RetroAchievements' own library (native\rcheevos) recognises the game, looks at its memory after every frame and says when something was earned; here is what it needs from Lounge.
    // All of it happens on the game's thread. Only talking to the site is done beside it, and the answers wait until the next frame.
    class Goals
    {
        const string N = "inside.dll"; const CallingConvention C = CallingConvention.Cdecl;
        [UnmanagedFunctionPointer(C)] delegate void Web(IntPtr url, IntPtr post, IntPtr type, IntPtr ticket);
        [UnmanagedFunctionPointer(C)] delegate void Tell(int kind, uint id, IntPtr a, IntPtr b, IntPtr badge, int n, int m);
        [UnmanagedFunctionPointer(C)] delegate void Row(uint id, IntPtr title, IntPtr text, IntPtr badge, int points, int got, long when, IntPtr progress, float percent, int no);
        [UnmanagedFunctionPointer(C)] delegate void Log(IntPtr s);
        [UnmanagedFunctionPointer(C)] delegate IntPtr OpenF(IntPtr path); [UnmanagedFunctionPointer(C)] delegate void SeekF(IntPtr f, long at, int from); [UnmanagedFunctionPointer(C)] delegate long TellF(IntPtr f); [UnmanagedFunctionPointer(C)] delegate UIntPtr ReadF(IntPtr f, IntPtr to, UIntPtr n); [UnmanagedFunctionPointer(C)] delegate void CloseF(IntPtr f);
        [StructLayout(LayoutKind.Sequential)] struct Reader { public OpenF Open; public SeekF Seek; public TellF Tell; public ReadF Read; public CloseF Close; }
        [DllImport(N, CallingConvention = C)] static extern int ch_open(Web w, Tell t, Log l, byte[] host, ref Reader files);
        [DllImport(N, CallingConvention = C)] static extern void ch_close();
        [DllImport(N, CallingConvention = C)] static extern int ch_agent(byte[] to, int n);
        [DllImport(N, CallingConvention = C)] static extern void ch_token(byte[] user, byte[] token);
        [DllImport(N, CallingConvention = C)] static extern void ch_answer(IntPtr ticket, byte[] body, UIntPtr n, int status);
        [DllImport(N, CallingConvention = C)] static extern void ch_game(uint console, byte[] path, byte[] data, UIntPtr n);
        [DllImport(N, CallingConvention = C)] static extern int ch_memory(IntPtr map, IntPtr data, IntPtr size, uint console);
        [DllImport(N, CallingConvention = C)] static extern void ch_frame();
        [DllImport(N, CallingConvention = C)] static extern void ch_idle();
        [DllImport(N, CallingConvention = C)] static extern void ch_reset();
        [DllImport(N, CallingConvention = C)] static extern int ch_state_size();
        [DllImport(N, CallingConvention = C)] static extern int ch_state_get(byte[] b, UIntPtr n);
        [DllImport(N, CallingConvention = C)] static extern int ch_state_set(byte[] b, UIntPtr n);
        [DllImport(N, CallingConvention = C)] static extern void ch_list(Row row);
        [DllImport(N, CallingConvention = C)] static extern int ch_hash(byte[] hash, uint console, byte[] path, ref Reader files);

        // ---- the sign-in: a token from the site, encrypted for this Windows account and never logged. The password is sent once and not kept.
        class Login { public string User, Token; }
        static readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 60000000 }; static string LoginFile { get { return Path.Combine(Store.DataDir, "retro.login"); } }
        static Login Kept() { try { return File.Exists(LoginFile) ? json.Deserialize<Login>(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(LoginFile), null, DataProtectionScope.CurrentUser))) : null; } catch (Exception e) { Store.Log("RetroAchievements: the sign-in cannot be read, " + e.GetType().Name); return null; } }
        public static bool Ready { get { return File.Exists(LoginFile); } }
        public static string User { get { var l = Kept(); return l == null ? "" : l.User; } }
        public static void Forget() { File.Delete(LoginFile); }
        // What was earned while the site could not be reached. Denied: it wants a new sign-in, so it is left alone until there is one.
        public static volatile bool Denied;
        public static List<Unsent.Item> SendUnsent()
        {
            var l = Kept(); if (l == null || Denied) return new List<Unsent.Item>(); bool no;
            var sent = Unsent.Send(l.User, l.Token, p => { int code; var b = Send(Retro.Server + "/dorequest.php", p, null, out code); return Tuple.Create(code, b); }, out no); if (no) Denied = true; return sent;
        }
        static string agent; static string Agent { get { if (agent == null) { var b = new byte[64]; Inside.Load(); agent = "Lounge/1.0 (Windows)" + (ch_agent(b, 64) > 0 ? " " + Encoding.ASCII.GetString(b).TrimEnd('\0') : " rcheevos/12.5"); } return agent; } }
        public static void SignIn(string user, string word)
        {
            int code; var b = Send(Retro.Server + "/dorequest.php", "r=login2&u=" + Uri.EscapeDataString(user) + "&p=" + Uri.EscapeDataString(word), null, out code); Dictionary<string, object> d = null; try { d = b == null ? null : json.DeserializeObject(Encoding.UTF8.GetString(b)) as Dictionary<string, object>; } catch (ArgumentException) { }
            object t, u; if (d == null) throw new Retro.Failure(code == 0 ? "Could not reach RetroAchievements." : "RetroAchievements sent an answer that makes no sense."); if (!d.TryGetValue("Token", out t) || !(t is string) || (string)t == "") throw new Retro.Failure(code == 401 || code == 403 || code == 200 ? "RetroAchievements did not accept the name and password." : "RetroAchievements cannot sign you in now (" + code + ").");
            if (!d.TryGetValue("User", out u) || !(u is string)) u = user; File.WriteAllBytes(LoginFile, ProtectedData.Protect(Encoding.UTF8.GetBytes(json.Serialize(new Login { User = (string)u, Token = (string)t })), null, DataProtectionScope.CurrentUser)); Denied = false;
        }
        // The answer, also one that says no; null when there was none.
        static byte[] Send(string url, string post, string type, out int code)
        {
            code = 0; try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; var r = (HttpWebRequest)WebRequest.Create(url); r.UserAgent = Agent; r.AllowAutoRedirect = false; r.Timeout = r.ReadWriteTimeout = 20000; r.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                if (!string.IsNullOrEmpty(post)) { var b = Encoding.UTF8.GetBytes(post); r.Method = "POST"; r.ContentType = string.IsNullOrEmpty(type) ? "application/x-www-form-urlencoded" : type; r.ServicePoint.Expect100Continue = false; r.ContentLength = b.Length; using (var s = r.GetRequestStream()) s.Write(b, 0, b.Length); }
                HttpWebResponse a; try { a = (HttpWebResponse)r.GetResponse(); } catch (WebException e) { a = e.Response as HttpWebResponse; if (a == null) return null; }
                using (a) using (var s = a.GetResponseStream()) using (var m = new MemoryStream()) { code = (int)a.StatusCode; s.CopyTo(m); return m.ToArray(); }
            }
            catch (Exception e) { if (!(e is WebException || e is IOException || e is ProtocolViolationException || e is ObjectDisposedException)) throw; code = 0; return null; }
        }

        // ---- the files as the library wants to read them: also a disc that was packed, for GameCube (.ciso) and PSP (.cso)
        internal class Disc
        {
            readonly Stream s; long at; readonly long size; readonly int block, shift; readonly long[] where; readonly bool packed; byte[] one; int had = -1;
            public Disc(string path)
            {
                s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); size = s.Length; var h = new byte[24]; if (s.Read(h, 0, 24) < 24 || h[0] != 'C' || h[1] != 'I' || h[2] != 'S' || h[3] != 'O') return;
                string e = Path.GetExtension(path).ToLowerInvariant();
                if (e == ".ciso") { block = BitConverter.ToInt32(h, 4); if (block < 512 || block > 1 << 26) { block = 0; return; } var map = new byte[0x8000 - 8]; s.Position = 8; Fill(map, map.Length); where = new long[map.Length]; long p = 0x8000; int last = 0; for (int i = 0; i < map.Length; i++) { where[i] = map[i] != 0 ? p : -1; if (map[i] != 0) { p += block; last = i + 1; } } size = (long)last * block; }
                else if (e == ".cso") { size = BitConverter.ToInt64(h, 8); block = BitConverter.ToInt32(h, 16); shift = h[21]; if (h[20] > 1 || block < 512 || block > 1 << 20 || size <= 0 || size > 1L << 33) { block = 0; size = s.Length; return; } packed = true; var x = new byte[(size / block + (size % block == 0 ? 1 : 2)) * 4]; s.Position = 24; Fill(x, x.Length); where = new long[x.Length / 4]; for (int i = 0; i < where.Length; i++) where[i] = BitConverter.ToUInt32(x, i * 4); one = new byte[block]; }
            }
            int Fill(byte[] b, int n) { int o = 0, k; while (o < n && (k = s.Read(b, o, n - o)) > 0) o += k; return o; }
            public void Seek(long to, int from) { at = from == 0 ? to : from == 1 ? at + to : size + to; } public long Tell() { return at; } public void Close() { s.Dispose(); }
            public int Read(byte[] b, int n)
            {
                if (at < 0 || at >= size) return 0; n = (int)Math.Min(n, size - at); if (block == 0) { s.Position = at; n = Fill(b, n); at += n; return n; } int o = 0;
                while (o < n)
                {
                    int i = (int)(at / block), off = (int)(at % block), k = Math.Min(n - o, block - off); if (packed) { if (had != i) Unpack(i); Buffer.BlockCopy(one, off, b, o, k); } else if (where[i] < 0) Array.Clear(b, o, k); else { s.Position = where[i] + off; var part = new byte[k]; Fill(part, k); Buffer.BlockCopy(part, 0, b, o, k); }
                    o += k; at += k;
                }
                return n;
            }
            void Unpack(int i)
            {
                had = -1; long a = (where[i] & 0x7FFFFFFF) << shift, b = (where[i + 1] & 0x7FFFFFFF) << shift; int n = (int)Math.Min(b - a, block * 2); s.Position = a; if ((where[i] & 0x80000000) != 0) { Fill(one, block); had = i; return; }
                var raw = new byte[Math.Max(0, n)]; Fill(raw, raw.Length); using (var d = new DeflateStream(new MemoryStream(raw), CompressionMode.Decompress)) { int o = 0, k; while (o < block && (k = d.Read(one, o, block - o)) > 0) o += k; } had = i;
            }
        }
        static readonly ConcurrentDictionary<long, Disc> open = new ConcurrentDictionary<long, Disc>(); static long count;
        static Reader reader = new Reader
        {
            Open = p => { try { var d = new Disc(Inside.Read(p)); long n = Interlocked.Increment(ref count); open[n] = d; return new IntPtr(n); } catch (Exception) { return IntPtr.Zero; } },
            Seek = (f, to, from) => { Disc d; if (open.TryGetValue(f.ToInt64(), out d)) d.Seek(to, from); }, Tell = f => { Disc d; return open.TryGetValue(f.ToInt64(), out d) ? d.Tell() : 0; },
            Read = (f, to, n) => { try { Disc d; if (!open.TryGetValue(f.ToInt64(), out d)) return UIntPtr.Zero; var b = new byte[(int)Math.Min((ulong)n, 1 << 26)]; int k = d.Read(b, b.Length); Marshal.Copy(b, 0, to, k); return (UIntPtr)(uint)k; } catch (Exception) { return UIntPtr.Zero; } },
            Close = f => { Disc d; if (open.TryRemove(f.ToInt64(), out d)) d.Close(); }
        };
        internal static string Hash(string platform, string path) { Inside.Load(); var h = new byte[40]; return ch_hash(h, (uint)Retro.Console(platform), Inside.Text(path), ref reader) != 0 ? Encoding.ASCII.GetString(h, 0, 32) : null; }     // tests

        // ---- a game
        public class News { public int Kind, Points, Got, Most; public uint Id, Game; public string Title = "", Text = "", Badge = ""; public List<Unsent.Item> Late; }     // Kind: 1 earned, 15 all earned, 17 the site is gone, 18 it is back, 19 it was not there at the start, 20 what was left from before is sent, 100 a wrong sign-in, 102 the game is known
        public Action<News> Told; public volatile bool Live; public uint GameId; public string Title = ""; volatile List<Medal> list = new List<Medal>(); public List<Medal> List { get { return list; } }
        readonly Core core; readonly string platform, rom; readonly uint console; Web web; Tell tell; Log log; readonly ConcurrentQueue<Action> back = new ConcurrentQueue<Action>(); int waiting; bool going, asked, shut; long next, listed, since; bool resting; Login login;
        bool known, broken, told; volatile bool held; int tries; long again; static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();       // known: signed in. broken: the site was not reached. again: when to try once more. held: older ones go first
        public Goals(Core core, string platform, string rom) { this.core = core; this.platform = platform; this.rom = rom; console = (uint)Retro.Console(platform); }
        // On the game's thread, as all below.
        public void Begin()
        {
            login = Kept(); if (login == null || console == 0) return; web = Ask; tell = Hear; log = p => Store.Log("RetroAchievements: " + Hide(Inside.Read(p))); if (ch_open(web, tell, log, Inside.Text(Retro.Server == "https://retroachievements.org" ? "" : Retro.Server), ref reader) == 0) return;
            going = true; if (Unsent.Any && !Denied) { held = true; Task.Run(() => { try { var l = SendUnsent(); if (l.Count > 0 || Denied) Say(new News { Kind = 20, Late = l }); } catch (Exception e) { Store.Log("RetroAchievements: " + e.GetType().Name + " while sending"); } held = false; }); }
            ch_token(Inside.Text(login.User), Inside.Text(login.Token));
        }
        // No connection as the game started: tried again after 15 seconds, then less and less often, down to every two minutes.
        void Later() { if (again > 0) return; again = clock.ElapsedMilliseconds + Math.Min(120, 15 * ++tries) * 1000L; if (told) return; told = true; Say(new News { Kind = 19 }); }
        void Retry() { if (again == 0 || clock.ElapsedMilliseconds < again) return; again = 0; broken = false; asked = false; since = core.Frames; next = 0; if (!known) ch_token(Inside.Text(login.User), Inside.Text(login.Token)); }
        static string Part(string post, string key) { foreach (var x in (post ?? "").Split('&')) if (x.StartsWith(key + "=")) return Uri.UnescapeDataString(x.Substring(key.Length + 1).Replace('+', ' ')); return ""; }
        string Hide(string s) { return login != null && !string.IsNullOrEmpty(login.Token) ? (s ?? "").Replace(login.Token, "(token)") : s; }
        void Ask(IntPtr url, IntPtr post, IntPtr type, IntPtr ticket)
        {
            string u = Inside.Read(url), p = Inside.Read(post), t = Inside.Read(type); Interlocked.Increment(ref waiting);
            string what = Part(p, "r"), user = Part(p, "u"), hard = Part(p, "h"); uint id = 0; bool award = what == "awardachievement" && uint.TryParse(Part(p, "a"), out id); if (award) { var m = list.FirstOrDefault(x => x.Id == "ra:" + id); Unsent.Add(id, GameId, user, Part(p, "m"), hard, m == null ? "An achievement" : m.Name); }
            Task.Run(() => { int code = 0; byte[] b = null; try { b = Send(u, p, t, out code); } catch (Exception e) { Store.Log("RetroAchievements: " + e.GetType().Name); } if (award) Unsent.Heard(id, user, hard, code, b); bool none = !Unsent.Reached(code, b); if (none && code > 0 && code < 500 && code != 408 && code != 429) { b = null; code = 0; } back.Enqueue(() => { if (none && !award && what != "ping") broken = true; if (b == null) b = new byte[0]; ch_answer(ticket, b, (UIntPtr)(uint)b.Length, code == 0 ? -2 : code); }); });       // -2: no answer, to be tried again
        }
        void Answers() { Action a; while (back.TryDequeue(out a)) { Interlocked.Decrement(ref waiting); a(); } }
        void Hear(int kind, uint id, IntPtr a, IntPtr b, IntPtr badge, int n, int m)
        {
            if (shut) return; string s = Inside.Read(a) ?? "", t = Inside.Read(b) ?? "";
            if (kind == 100) { known = true; return; } if (kind == 101 && broken) { Store.Log("RetroAchievements: no connection, trying again later"); Later(); return; } if (kind == 101) { Store.Log("RetroAchievements: not signed in, " + Hide(s)); if (id != 0 && !s.StartsWith("http", StringComparison.OrdinalIgnoreCase)) Say(new News { Kind = 100, Text = s }); return; }
            if (kind == 103 && broken) { Later(); return; } if (kind == 103) { Store.Log("RetroAchievements: no achievements for " + Path.GetFileName(rom) + (s == "" ? "" : ", " + Hide(s))); return; }
            if (kind == 102) { GameId = id; Title = s; Live = true; Look(); Store.Log("RetroAchievements: this is " + s + ", " + n + " of " + m + " unlocked"); if (m > 0) Say(new News { Kind = 102, Id = id, Game = id, Title = s, Badge = Inside.Read(badge), Got = n, Most = m }); return; }
            if (kind == 1) { Look(); if (id >= 101000000) return; var l = list; Say(new News { Kind = 1, Id = id, Game = GameId, Title = s, Text = t, Badge = Inside.Read(badge), Points = n, Got = l.Count(x => x.Got), Most = l.Count }); }
            else if (kind == 15 || kind == 17 || kind == 18) Say(new News { Kind = kind, Game = GameId, Title = Title, Most = list.Count }); else if (kind == 16) Store.Log("RetroAchievements: " + t + ": " + Hide(s));
        }
        void Say(News n) { if (Told != null) Told(n); }
        // The site's notes to the player, with numbers from 101000000, are no achievements.
        void Look()
        {
            var l = new List<Medal>(); Row row = (id, title, text, badge, points, got, when, progress, percent, no) => { if (id >= 101000000) return; string p = Inside.Read(progress) ?? ""; l.Add(new Medal { Id = "ra:" + id, Name = Inside.Read(title), Text = Inside.Read(text), Icon = "\uE7C1", Badge = Inside.Read(badge), Got = got != 0, When = when, Extra = no != 0 ? "Not with this core" : p != "" ? p : points + (points == 1 ? " point" : " points"), Have = (long)percent, Need = 100 }); };
            ch_list(row); GC.KeepAlive(row); list = l; listed = core.Frames;
        }
        public void Frame()
        {
            if (!going) return; resting = false; Answers(); if (Live) { ch_frame(); if (core.Frames - listed > 600) Look(); return; } Retry(); if (held || again > 0 || tries > 0 && !known || asked || core.Frames < next || core.Frames - since > 3600) return; next = core.Frames + 30;
            // Some consoles have no memory to look at before they have started; asked too early, every achievement would be given up.
            if (core.Frames < 5 || ch_memory(Inside.co_map(), core.MemoryData, core.MemorySize, console) <= 0) { if (core.Frames - since > 3500) { next = long.MaxValue; Store.Log("RetroAchievements: the core shows no memory"); } return; }
            asked = true; byte[] data = Bring.Discs(rom).Count > 1 || console == 12 || console == 16 || console == 21 || console == 41 ? null : core.Rom; ch_game(console, Inside.Text(data == null ? rom : core.Loadable), data, (UIntPtr)(uint)(data == null ? 0 : data.Length));
        }
        public void Idle() { if (!going) return; Answers(); ch_idle(); if (!Live) Retry(); if (Live && !resting) { resting = true; Look(); } }
        public void Reset() { if (Live) ch_reset(); }
        public byte[] Aside() { if (!Live) return null; int n = ch_state_size(); if (n <= 0) return null; var b = new byte[n]; return ch_state_get(b, (UIntPtr)(uint)n) != 0 ? b : null; }
        public void Astate(byte[] b) { if (Live) ch_state_set(b, (UIntPtr)(uint)(b == null ? 0 : b.Length)); }
        // An unlock that is on its way still gets there; if not, it is written down and sent later.
        public void End()
        {
            if (!going) return; Live = false; shut = true; var end = DateTime.UtcNow.AddSeconds(2); while (waiting > 0 && DateTime.UtcNow < end) { Answers(); Thread.Sleep(10); } going = false; if (waiting > 0) Store.Log("RetroAchievements: " + waiting + " messages were not answered"); ch_close(); Kill(); Unsent.Left();
        }
        void Kill() { Action a; while (back.TryDequeue(out a)) { } }
    }
}
