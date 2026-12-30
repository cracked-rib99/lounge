using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace Lounge
{
    // What Lounge notices and tells about: achievements, Discord, the controller, the time.
    partial class MainWindow
    {
        readonly DispatcherTimer medalTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) }, steamTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) }; bool counting; long reminded; readonly HashSet<string> told = new HashSet<string>();
        bool? padWas; int lowSaid = 9;

        void StartNews()
        {
            Notices.Test = test; Notices.Scale = () => Scale; Notices.Worn = () => runner.Current != null && runner.Seen && (!front || InGame) ? Look.For(runner.Current.Platform) : Look.Now; Notices.Changed += () => { if (Loaded_) page[0].Reload(); }; Notices.Load();
            Toasts.Came = t => Post(() => Heard(t)); over.Trophies = Trophies; if (test) return;
            medalTimer.Tick += (s, e) => { CheckMedals(); Remind(); }; steamTimer.Tick += (s, e) => { if (runner.Seen) { SteamNews(runner.Current); RetroNews(runner.Current); } }; medalTimer.Start(); steamTimer.Start(); Toasts.Start();
        }
        bool GameInFront() { var g = runner.Current; if (g == null || !runner.Seen) return false; if (InGame) return front; string p = Native.PathOf(Native.PidOf(Native.GetForegroundWindow())); return p != "" && g.Dirs.Any(d => Runner.Under(p, d)); }
        // On the desktop Windows shows its own cards, so there they are only added to the list.
        bool Watching { get { return test || front || over.Open || GameInFront(); } }

        // ---- achievements
        internal Sitting Now() { var g = runner.Current; return g == null || !runner.Seen ? null : new Sitting { Id = g.Id, Title = g.Title, Platform = g.Platform, Start = playingSince, Seconds = Math.Max(0, DateTimeOffset.UtcNow.ToUnixTimeSeconds() - playingSince - Pause.Seconds) }; }
        public void CheckMedals()
        {
            if (counting || !Loaded_ || All.Count == 0 || intro.Playing) return; counting = true; var games = All; var now = Now(); bool fresh = Medals.Fresh; var shelves = Shelves.All;
            Task.Run(() => Medals.Check(games, now)).ContinueWith(t => Post(() =>
            {
                counting = false; if (t.IsFaulted) { Store.Log("Achievements: " + t.Exception.GetBaseException()); medalTimer.Stop(); return; } var l = t.Result; if (l.Count == 0) return; if (tab == 6) page[6].Reload();
                if (fresh && l.Count > 1) { foreach (var m in l) { var c = Card(m); c.Seen = true; Notices.Post(c, false); } Notices.Post(new Notice { Kind = Alert.Medal, Icon = "\uE7C1", Tier = 3, Title = l.Count + " achievements unlocked", Text = "For what you have already done. See them under Extras.", To = "medals" }, Store.Settings.MedalNews); return; }
                foreach (var m in l) Notices.Post(Card(m), Store.Settings.MedalNews);
            }));
        }
        Notice Card(Medal m) { return new Notice { Kind = Alert.Medal, Icon = m.Icon, Picture = m.Picture, Tier = m.Tier, Title = m.Name, Text = "Achievement unlocked, " + m.Points + " points", To = "medals" }; }
        // Steam writes an achievement to its files as it is unlocked; only ones from this sitting are news.
        void SteamNews(Game g)
        {
            if (g == null || g.SteamId == null) return; long since = playingSince - 120;
            Task.Run(() => SteamMedals.Of(g)).ContinueWith(t => Post(() => { if (t.IsFaulted || t.Result == null) return; foreach (var m in t.Result.Medals.Where(m => m.Got && m.When >= since && told.Add(m.Id)).OrderBy(m => m.When)) Notices.Post(new Notice { Kind = Alert.Medal, Icon = m.Icon, Title = m.Name, Text = m.Text == "" ? "Steam achievement unlocked" : m.Text, To = "medals:" + g.SteamId }, Store.Settings.MedalNews); }));
        }
        void LastNews(Game g) { if (g.SteamId == null && !Retro.Covers(g)) return; var d = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) }; d.Tick += (s, e) => { d.Stop(); SteamNews(g); RetroNews(g, true); }; d.Start(); }       // some games hand them over as they close
        public void ShowMedals(string app) { ((AchievementsPage)page[6]).Want = app; Go(6); }
        internal static SteamGame InGoals(Game g) { var p = Player.Now; return p != null && p.Game == g && p.Goals != null && p.Goals.Live && p.Goals.List.Count > 0 ? new SteamGame { App = "ra:" + p.Goals.GameId, Name = p.Goals.Title, Medals = p.Goals.List } : null; }
        // For the overlay: the game's own from Steam, else the nearest of Lounge's.
        List<Medal> Trophies(Game g)
        {
            var s = InGoals(g) ?? SteamMedals.Of(g) ?? Retro.Of(g); if (s != null) return s.Medals.Where(m => m.Got).OrderByDescending(m => m.When).Take(3).Concat(s.Medals.Where(m => !m.Got).Take(5)).ToList();
            var l = Medals.All(All, Now()); return l.Where(m => m.Got).OrderByDescending(m => m.When).Take(3).Concat(l.Where(m => !m.Got).OrderByDescending(m => (double)m.Have / m.Need).Take(5)).ToList();
        }

        // ---- the time and the controller
        void Remind()
        {
            var now = Now(); if (now == null) { reminded = 0; return; } int every = Store.Settings.Remind; if (every <= 0) return; long n = now.Seconds / 3600 / every; if (n <= reminded) return; reminded = n;
            Notices.Post(new Notice { Kind = Alert.Time, Icon = "\uE823", Title = "It is " + DateTime.Now.ToString("t"), Text = "You have been playing for " + n * every + (n * every == 1 ? " hour" : " hours") });
        }
        void PadNews(bool on, int level)
        {
            if (padWas == null) { padWas = on; if (!on) return; } bool show = Store.Settings.PadNews && Watching;
            if (padWas != on) { padWas = on; if (show) Notices.Post(new Notice { Kind = Alert.Pad, Icon = "\uE7FC", Title = on ? "Controller connected" : "Controller disconnected", Text = on && level >= 0 ? "Battery " + new[] { "almost empty", "low", "half full", "full" }[Math.Min(3, level)] : "" }); if (on && level >= 0) lowSaid = level; return; }
            if (level >= 2) lowSaid = 9; else if (on && level >= 0 && level < lowSaid) { lowSaid = level; if (show) Notices.Post(new Notice { Kind = Alert.Pad, Icon = level == 0 ? "\uE850" : "\uE851", Title = level == 0 ? "Controller almost empty" : "Controller battery low", Text = "Plug it in soon" }); }
        }

        // ---- Discord and other programs
        void Heard(Toasts.Item t)
        {
            if (t.Discord ? Store.Settings.DiscordNews == 0 : !Store.Settings.AppNews) return;
            if (t.Discord && !test && System.IO.Path.GetFileName(Native.PathOf(Native.PidOf(Native.GetForegroundWindow()))).StartsWith("Discord", StringComparison.OrdinalIgnoreCase)) return;       // it is being read there already
            Notices.Post(new Notice { Kind = t.Discord ? Alert.Message : Alert.App, Icon = t.Discord ? "\uE8BD" : "\uE7E7", Title = t.Title, Text = t.Discord && Store.Settings.DiscordNews == 1 ? "New message on Discord" : t.Discord || t.App == "" ? t.Text : t.Text == "" ? t.App : t.App + ": " + t.Text, To = t.Discord ? "discord" : "", From = t.App }, Watching);
        }

        // ---- menus
        void NewsMenu()
        {
            Action<Action> set = a => { a(); Store.SaveSettings(); if (!test) Toasts.Start(); };
            menu.Show("Notification settings", "Cards at the top of the screen, also over a game. A game in exclusive full screen hides them.", () =>
            {
                var o = Store.Settings; var m = new List<MenuItemDef> {
                    I("Show notifications", () => set(() => o.Notices = !o.Notices), o.Notices ? "On" : "Off", true), I("Achievements", () => set(() => o.MedalNews = !o.MedalNews), o.MedalNews ? "On" : "Off", true),
                    I("Discord messages", () => set(() => o.DiscordNews = (o.DiscordNews + 1) % 3), new[] { "Off", "Sender only", "Sender and message" }[Math.Max(0, Math.Min(2, o.DiscordNews))], true), I("Other programs", () => set(() => o.AppNews = !o.AppNews), o.AppNews ? "On" : "Off", true),
                    I("Controller", () => set(() => o.PadNews = !o.PadNews), o.PadNews ? "On" : "Off", true), I("Play time reminder", () => set(() => { o.Remind = (o.Remind + 1) % 4; reminded = Now() == null || o.Remind == 0 ? 0 : Now().Seconds / 3600 / o.Remind; }), o.Remind == 0 ? "Off" : o.Remind == 1 ? "Every hour" : "Every " + o.Remind + " hours", true),
                    I("Keep message texts", () => set(() => { o.NewsText = !o.NewsText; Notices.Rewrite(); }), o.NewsText ? "On" : "Off, only who wrote", true), I("Notification sounds", () => set(() => o.NoticeSound = !o.NoticeSound), o.NoticeSound ? "On" : "Off", true), I("Show an example", () => Notices.Post(new Notice { Kind = Alert.Medal, Icon = "\uE735", Tier = 3, Title = "This is an example", Text = "Achievements and messages look like this", Brief = true, Seen = true }), null, true) };
                if (Toasts.Wanted && Toasts.State == "Windows does not allow it") m.Add(I("Allow it in Windows", () => { if (!test) Process.Start("ms-settings:privacy-notifications"); }, "Blocked now", true)); return m;
            });
        }
        // ---- the notification center
        readonly NoticePanel center = new NoticePanel(); NoticeBell bell;
        void OpenCenter() { if (!Loaded_ || naming.Open || starting.Visibility == Visibility.Visible) return; panel.Close(); center.Show(); }
        void Follow(Notice n)
        {
            if (n.To == "medals") { Go(6); ((AchievementsPage)page[6]).Want = null; } else if (n.To.StartsWith("medals:")) ShowMedals(n.To.Substring(7)); else if (n.To == "pictures") Go(4); else if (n.To == "discord") OpenDiscord(); else if (n.To == "update") { menu.CloseAll(); UpdateMenu(); }
        }
    }
}
