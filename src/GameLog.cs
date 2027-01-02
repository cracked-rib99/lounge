using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Lounge
{
    // What a game's sessions were like, in a file of its own: data\logs\console\game.txt. One line for every half minute, so that a stutter can be found by when it happened.
    // Each line is written as it comes, for a game that crashes is the one whose log is wanted most.
    class GameLog
    {
        const long Most = 512 << 10; static readonly object gate = new object(); static Task last = Task.FromResult(0); readonly string file;
        public static string Root { get { return Path.Combine(Path.GetFullPath(Store.DataDir), "logs"); } }
        public static string FileFor(Game g) { return Path.Combine(Root, Shots.Folder(g.Platform), Shots.Folder(g.Title) + ".txt"); }
        public GameLog(Game g, string settings)
        {
            file = FileFor(g); string t = "\r\n==== " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "  " + g.Title + (g.Serial == null ? "" : " (" + g.Serial + ")") + " ====\r\nSettings: " + settings + "\r\n";
            string now = string.Join("; ", Profiles.Of(g).Where(f => Profiles.Used(g, f)).Select(f => f.Name + " (" + f.What + ")")); t += "Profile: " + (now == "" ? "nothing special" : now) + "\r\n"; var own = g.State.Core;
            if (own != null && own.Count > 0) t += "Set by you: " + string.Join("; ", own.Select(p => p.Key + " = " + p.Value)) + "\r\n";
            Add(t + "  played  pictures  ms each  longest  too slow  left out  late on screen  sound gaps");
        }
        // The game's own thread must not wait for a disk.
        public void Add(string s) { lock (gate) last = last.ContinueWith(x => Write(s + "\r\n")); }
        public static void Finish() { Task t; lock (gate) t = last; t.Wait(2000); }
        void Write(string s)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)); var i = new FileInfo(file);
                if (i.Exists && i.Length > Most) { string old = File.ReadAllText(file); int at = old.IndexOf("\r\n==== ", old.Length / 2, StringComparison.Ordinal); File.WriteAllText(file, at < 0 ? "" : old.Substring(at), Encoding.UTF8); }
                File.AppendAllText(file, s, Encoding.UTF8);
            }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; }
        }
    }
}
