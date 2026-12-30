using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Threading;

namespace Lounge
{
    // Achievements that were earned but that RetroAchievements has not confirmed. Each is written down as it is sent, and struck off when the site says it has it; what is left is sent again later, with the time it was earned.
    static class Unsent
    {
        public class Item { public uint Id, Game; public string User, Hash, Hard, Title; public long When; }
        const string Name = "retro-unsent.json"; static readonly object gate = new object(), sending = new object(); static List<Item> kept; static readonly HashSet<uint> live = new HashSet<uint>();       // live: a running game sees to these itself
        static List<Item> Kept { get { return kept ?? (kept = Store.Read<List<Item>>(Name) ?? new List<Item>()); } }
        static long Now { get { return DateTimeOffset.UtcNow.ToUnixTimeSeconds(); } }
        public static bool Any { get { lock (gate) return Kept.Any(i => !live.Contains(i.Id)); } }
        // When it was earned, or 0 when nothing is waiting under that number.
        public static long Waits(uint id) { lock (gate) { var i = Kept.FirstOrDefault(x => x.Id == id); return i == null ? 0 : i.When; } }

        public static void Add(uint id, uint game, string user, string hash, string hard, string title)
        {
            lock (gate) { live.Add(id); if (Kept.Any(i => i.Id == id && i.User == user && i.Hard == hard)) return; Kept.Add(new Item { Id = id, Game = game, User = user, Hash = hash, Hard = hard, Title = title, When = Now }); Store.Write(Name, Kept); }
        }
        public static void Left() { lock (gate) live.Clear(); }
        static void Drop(uint id, string user, string hard) { lock (gate) if (Kept.RemoveAll(i => i.Id == id && i.User == user && i.Hard == hard) > 0) Store.Write(Name, Kept); }

        public enum Said { Yes, No, Nothing, SignIn }
        // What an answer means. Only the site's own words count: a page of a hotel's network, or an error on the way, is no answer.
        public static Said Read(int code, byte[] body, out string why)
        {
            why = ""; if (code == 0 || code == 408 || code == 429 || code >= 500 || body == null) return Said.Nothing; Dictionary<string, object> d = null;
            try { d = new JavaScriptSerializer().DeserializeObject(Encoding.UTF8.GetString(body)) as Dictionary<string, object>; } catch (Exception e) { if (!(e is ArgumentException || e is InvalidOperationException)) throw; }
            object ok, error; if (d == null) return Said.Nothing; if (code == 401 || code == 403) return Said.SignIn; if (!d.TryGetValue("Success", out ok) || !(ok is bool)) return Said.Nothing; if ((bool)ok) return Said.Yes; why = d.TryGetValue("Error", out error) ? error as string ?? "" : ""; return why.StartsWith("User already has", StringComparison.OrdinalIgnoreCase) ? Said.Yes : Said.No;
        }
        // Whether the site answered at all, whatever it said.
        public static bool Reached(int code, byte[] body) { if (code == 0 || code == 408 || code == 429 || code >= 500 || body == null) return false; string s = Encoding.UTF8.GetString(body).TrimStart('\uFEFF', ' ', '\r', '\n', '\t'); return s.StartsWith("{"); }
        // The answer to one that was just sent.
        public static void Heard(uint id, string user, string hard, int code, byte[] body)
        {
            string why; var s = Read(code, body, out why); if (s == Said.Yes || s == Said.No) Drop(id, user, hard); if (s == Said.No) Store.Log("RetroAchievements: did not take achievement " + id + ", " + why);
        }
        // Sends what is left. Stops at the first that gets no answer. Gives back what arrived; denied: the site wants a new sign-in.
        public static List<Item> Send(string user, string token, Func<string, Tuple<int, byte[]>> post, out bool denied)
        {
            denied = false; var sent = new List<Item>(); lock (sending)
            {
                List<Item> l; lock (gate) l = Kept.Where(i => !live.Contains(i.Id) && string.Equals(i.User, user, StringComparison.OrdinalIgnoreCase)).ToList();
                foreach (var i in l)
                {
                    long ago = Math.Max(1, Now - i.When); string sign; using (var m = MD5.Create()) sign = string.Concat(m.ComputeHash(Encoding.UTF8.GetBytes(i.Id + i.User + i.Hard + i.Id + ago)).Select(b => b.ToString("x2")));       // as in rc_api_runtime.c
                    var a = post("r=awardachievement&u=" + Uri.EscapeDataString(i.User) + "&t=" + Uri.EscapeDataString(token) + "&a=" + i.Id + "&h=" + i.Hard + (string.IsNullOrEmpty(i.Hash) ? "" : "&m=" + Uri.EscapeDataString(i.Hash)) + "&o=" + ago + "&v=" + sign);
                    string why; var s = Read(a.Item1, a.Item2, out why); if (s == Said.Nothing) break; if (s == Said.SignIn) { denied = true; break; }
                    Drop(i.Id, i.User, i.Hard); Store.Log("RetroAchievements: achievement " + i.Id + (s == Said.Yes ? " sent " + ago + " seconds after it was earned" : " was not taken, " + why)); if (s == Said.Yes) sent.Add(i);
                }
            }
            return sent;
        }
    }

    partial class MainWindow
    {
        readonly DispatcherTimer unsentTimer = new DispatcherTimer(); bool unsentBusy;
        // Once a minute, and only while something is waiting.
        void WatchUnsent() { unsentTimer.Interval = TimeSpan.FromSeconds(test ? 3 : 60); unsentTimer.Tick += (s, e) => SendUnsent(); unsentTimer.Start(); var d = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) }; d.Tick += (s, e) => { d.Stop(); if (!test) SendUnsent(); }; d.Start(); }
        void SendUnsent()
        {
            if (unsentBusy || !Goals.Ready || Goals.Denied || !Unsent.Any) return; unsentBusy = true;
            Task.Run(() => Goals.SendUnsent()).ContinueWith(t => Post(() => { unsentBusy = false; if (t.IsFaulted) { Store.Log("RetroAchievements: " + t.Exception.GetBaseException().GetType().Name + " while sending"); return; } Arrived(t.Result); }));
        }
        void Arrived(List<Unsent.Item> sent)
        {
            if (Goals.Denied) { Toast("RetroAchievements wants you to sign in again. What you earned is kept until then"); return; } if (sent.Count == 0) return;
            Toast(sent.Count == 1 ? "\u201C" + sent[0].Title + "\u201D was sent to RetroAchievements" : sent.Count + " achievements were sent to RetroAchievements"); var games = sent.Select(i => (int)i.Game).Where(g => g > 0).Distinct().ToList(); if (Retro.Ready) RetroWork(() => { foreach (int g in games) Retro.Detail(g); }, () => { if (tab == 6) page6(); }, true);
        }
    }
}
