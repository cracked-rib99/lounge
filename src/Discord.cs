using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Lounge
{
    // Shows the running game on the user's Discord profile, through the pipe the Discord app opens on this PC.
    // Needs an application ID (a public number) from Discord's Developer Portal; the application's name is what Discord shows as "Playing ...".
    public static class Discord
    {
        public class Failure : Exception { public Failure(string m) : base(m) { } }
        public const string Portal = "https://discord.com/developers/applications";
        public static string Pipe = "discord-ipc-";      // tests use another name; null means never connect
        static readonly object gate = new object(); static readonly AutoResetEvent wake = new AutoResetEvent(false);
        static Dictionary<string, object> want; static int version; static Thread worker; static string lastTrouble;

        public static bool Ready { get { return LooksLikeId(Store.Settings.DiscordId); } }
        public static bool LooksLikeId(string s) { return s != null && Regex.IsMatch(s.Trim(), "^[0-9]{17,20}$"); }

        // since: when the game started, in Unix seconds. Hidden games are never shown.
        public static void Show(Game g, long since) { Want(g == null || !Ready || !Store.Settings.Discord || g.State.Hidden ? null : Activity(g, since)); }
        public static void Clear() { Want(null); }
        static void Want(Dictionary<string, object> a)
        {
            lock (gate)
            {
                if (Pipe == null || a == null && worker == null) return; want = a; version++;
                if (worker == null) { worker = new Thread(Work) { IsBackground = true, Name = "discord" }; worker.Start(); }
            }
            wake.Set();
        }

        static Dictionary<string, object> Activity(Game g, long since)
        {
            string title = g.Title.Length > 120 ? g.Title.Substring(0, 120) : g.Title.PadRight(2), art = g.Info != null ? g.Info.Art : null;
            var a = new Dictionary<string, object> { { "type", 0 }, { "details", title }, { "state", g.Platform }, { "status_display_type", 2 },      // 2: friends see the title, not the application's name
                { "timestamps", new Dictionary<string, object> { { "start", since } } }, { "instance", false } };
            if (art != null && art.StartsWith("https://") && art.Length < 250) a["assets"] = new Dictionary<string, object> { { "large_image", art }, { "large_text", title } };
            return a;
        }

        // ---- the connection: one thread, open only while there is something to show
        static void Work()
        {
            Link link = null; int sent = -1;
            while (true)
            {
                int wait = 15000;                                     // Discord may be started later
                try
                {
                    Dictionary<string, object> a; int v; lock (gate) { a = want; v = version; }
                    if (link != null && (link.Dead || link.Id != Store.Settings.DiscordId)) { link.Dispose(); link = null; }
                    if (a == null) { wait = -1; if (link != null) { link.Set(null); Thread.Sleep(200); link.Dispose(); link = null; } }
                    else
                    {
                        if (link == null) { link = new Link(Store.Settings.DiscordId); link.Listen(); sent = -1; }
                        if (sent != v) { link.Set(a); sent = v; } lastTrouble = null;
                    }
                }
                catch (Exception e)
                {
                    if (link != null) { link.Dispose(); link = null; }
                    if (e.Message != lastTrouble) { lastTrouble = e.Message; Store.Log("Discord: " + e.Message); }
                }
                wake.WaitOne(wait);
            }
        }
        // Connects once to see that Discord accepts the ID. Returns the name of the signed-in user.
        public static string Check(string id) { using (var l = new Link(id)) return l.User; }

        class Link : IDisposable
        {
            readonly NamedPipeClientStream pipe; readonly JavaScriptSerializer json = new JavaScriptSerializer(); int nonce;
            public readonly string Id; public string User = ""; public volatile bool Dead;

            public Link(string id)
            {
                Id = id;
                for (int i = 0; i < 10 && pipe == null; i++)
                {
                    var p = new NamedPipeClientStream(".", Pipe + i, PipeDirection.InOut, PipeOptions.Asynchronous);
                    try { p.Connect(i == 0 ? 500 : 20); pipe = p; } catch (Exception e) { p.Dispose(); if (!(e is TimeoutException || e is IOException || e is UnauthorizedAccessException)) throw; }
                }
                if (pipe == null) throw new Failure("Discord is not running.");
                try
                {
                    Send(0, new Dictionary<string, object> { { "v", 1 }, { "client_id", id } }); int op; var d = Read(5000, out op);
                    if (op == 2) throw new Failure("Discord did not accept the application ID" + (d.ContainsKey("message") ? " (" + d["message"] + ")." : "."));
                    object o; var u = d.TryGetValue("data", out o) && o is Dictionary<string, object> && ((Dictionary<string, object>)o).TryGetValue("user", out o) ? o as Dictionary<string, object> : null;
                    if (u != null) User = (u.TryGetValue("global_name", out o) ? o as string : null) ?? (u.TryGetValue("username", out o) ? o as string : null) ?? "";
                }
                catch (Exception) { Dispose(); throw; }
            }
            public void Set(Dictionary<string, object> activity)
            {
                var args = new Dictionary<string, object> { { "pid", Process.GetCurrentProcess().Id } }; if (activity != null) args["activity"] = activity;
                Send(1, new Dictionary<string, object> { { "cmd", "SET_ACTIVITY" }, { "args", args }, { "nonce", (++nonce).ToString() } });
            }
            public void Listen()
            {
                Task.Run(() =>
                {
                    try
                    {
                        while (true)
                        {
                            int op; var d = Read(-1, out op); if (op == 2) break; if (op == 3) Send(4, d);
                            object o; if (d.TryGetValue("evt", out o) && o as string == "ERROR" && d.TryGetValue("data", out o)) { var m = o as Dictionary<string, object>; Store.Log("Discord refused: " + (m != null && m.TryGetValue("message", out o) ? o : "?")); }
                        }
                    }
                    catch (Exception) { }       // the pipe closed: Discord quit, or this side is done
                    Dead = true;
                });
            }
            void Send(int op, object what)
            {
                var b = Encoding.UTF8.GetBytes(json.Serialize(what)); var all = BitConverter.GetBytes(op).Concat(BitConverter.GetBytes(b.Length)).Concat(b).ToArray();
                lock (json) { if (!pipe.WriteAsync(all, 0, all.Length).Wait(3000)) throw new Failure("Discord is not answering."); }
            }
            Dictionary<string, object> Read(int ms, out int op)
            {
                var h = Bytes(8, ms); op = BitConverter.ToInt32(h, 0); int n = BitConverter.ToInt32(h, 4); if (n < 0 || n > 1000000) throw new Failure("Discord sent something unreadable.");
                return new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(Bytes(n, ms))) ?? new Dictionary<string, object>();
            }
            byte[] Bytes(int n, int ms)
            {
                var b = new byte[n]; int at = 0;
                while (at < n) { var t = pipe.ReadAsync(b, at, n - at); if (!t.Wait(ms)) throw new Failure("Discord is not answering."); if (t.Result == 0) throw new Failure("Discord closed the connection."); at += t.Result; }
                return b;
            }
            public void Dispose() { Dead = true; if (pipe != null) pipe.Dispose(); }
        }
    }
}
