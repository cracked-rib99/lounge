using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace Lounge
{
    // The menus of the extras: collections, pictures, save copies, ready to play.
    partial class MainWindow
    {
        static readonly Random dice = new Random();
        public void ExtrasMenu()
        {
            menu.CloseAll(); menu.Show("Extras", "", () => new List<MenuItemDef> {
                I("Surprise me", () => Surprise(null)), I("Collections", ShelvesMenu, Shelves.All.Count == 0 ? "" : Shelves.All.Count.ToString(), true), I("Achievements", () => Go(6)), I("Recent notifications", NoticeList, Notices.Unseen > 0 ? Notices.Unseen + " new" : "", true), I("Pictures", () => Go(4)), I("Play history", () => Go(5)), I("Save data", () => OpenSaves(null)) });
        }

        // ---- a game picked by chance. Ones never played come up more often.
        void Surprise(Game not)
        {
            var stuck = new HashSet<string>(Platforms().Where(p => Emulator.Needs(p) != null)); var pool = Visible.Where(g => g.Target != null && !stuck.Contains(g.Platform) && g != not).ToList(); if (pool.Count == 0) { Toast("There is nothing to pick from"); return; }
            Func<Game, int> weight = g => g.LastPlayed == 0 ? 3 : g.State.Fav ? 2 : 1; int n = dice.Next(pool.Sum(weight)); var hit = pool.First(g => (n -= weight(g)) < 0); menu.CloseAll(); Orb.Kick(true);
            menu.Show(hit.Title, hit.Platform + (hit.Minutes > 0 ? ", " + Ui.Hours(hit) + " played" : ", never played"), () => new List<MenuItemDef> { I("Play it", () => Play(hit)), I("Show it", () => { ((ListPage)page[1]).Reveal(hit); ((ListPage)page[1]).From = 0; Go(1); }), I("Something else", () => Surprise(hit)) });
        }

        // ---- collections
        static bool Taken(string name) { return new[] { ListPage.All, ListPage.Recent, ListPage.Favs, "PC", "Steam", "GOG", "Epic", "EA", "Ubisoft", "Xbox app" }.Concat(Consoles.All.Select(k => k.Name)).Concat(Shelves.All.Select(s => s.Name)).Contains(name, StringComparer.CurrentCultureIgnoreCase); }
        void NewShelf(Game g) { naming.Ask("Name the collection", "", s => { if (Taken(s)) { Toast("There is already something called " + s); return; } var x = new Shelf { Name = s }; if (g != null) x.Games.Add(g.Id); Shelves.All.Add(x); Shelves.Save(); Changed(); menu.Refresh(); Toast(g == null ? s + " made. Add games from a game's options." : g.Title + " is in " + s); }); }
        void GameShelves(Game g)
        {
            menu.Show("Collections", g.Title, () => Shelves.All.Select(s => I(s.Name, () => { if (!s.Games.Remove(g.Id)) s.Games.Add(g.Id); Shelves.Save(); Changed(); }, s.Games.Contains(g.Id) ? "In it" : "", true)).Concat(new[] { I("New collection", () => NewShelf(g), null, true) }).ToList());
        }
        void ShelvesMenu()
        {
            menu.Show("Collections", Shelves.All.Count == 0 ? "Your own shelves of games. Add games from a game's options." : "", () => Shelves.All.Select(s => I(s.Name, () => ShelfMenu(s), All.Count(g => s.Games.Contains(g.Id)).ToString(), true)).Concat(new[] { I("New collection", () => NewShelf(null), null, true) }).ToList());
        }
        void ShelfMenu(Shelf s)
        {
            menu.Show(s.Name, "", () => new List<MenuItemDef> { I("Open", () => OpenList(s.Name)), I("Rename", () => naming.Ask("Name", s.Name, n => { if (n == s.Name) return; if (!n.Equals(s.Name, StringComparison.CurrentCultureIgnoreCase) && Taken(n)) { Toast("There is already something called " + n); return; } s.Name = n; Shelves.Save(); Changed(); Toast("Renamed"); })),
                I("Delete collection", () => Confirm("Delete " + s.Name + "?", "Only the collection goes. Its games stay in Lounge.", "Delete", () => { Shelves.All.Remove(s); Shelves.Save(); Changed(); Toast(s.Name + " deleted"); }), null, true) });
        }

        // ---- pictures
        public void PictureMenu(Shot s, Action changed)
        {
            var g = All.FirstOrDefault(x => Shots.Folder(x.Title) == s.Folder); Sound.Ok();
            menu.Show("Picture", s.Folder + ", " + s.When.ToString("g"), () =>
            {
                var m = new List<MenuItemDef>(); if (g != null) { m.Add(I("Use as the front cover", () => UseArt(g, false, () => MyArt.Open(s.File)))); m.Add(I("Use as the back of the box", () => UseArt(g, true, () => MyArt.Open(s.File)))); m.Add(I("Play " + g.Title, () => Play(g))); }
                m.Add(I("Show in folder", () => { if (!test) Process.Start("explorer.exe", "/select,\"" + s.File + "\""); })); m.Add(I("Delete", () => Confirm("Delete this picture?", "It goes to the Recycle Bin.", "Delete", () => { bool ok = Shots.Recycle(s.File); changed(); Toast(ok ? "Moved to the Recycle Bin" : "It could not be deleted"); }), null, true)); return m;
            });
        }

        // ---- copies of saved games
        void SavesMenu(Game g)
        {
            menu.Show("Saved games", g.Title, () =>
            {
                bool pc = Consoles.Of(g.Platform) == null; var m = new List<MenuItemDef>();
                if (Backups.Known(g)) m.Add(I("Copy them now", () => { if (runner.Current == g) { Toast("Quit the game first"); return; } Task.Run(() => Backups.Make(g, DateTime.MinValue)).ContinueWith(t => Post(() => Toast(t.Result ?? "Copied"))); }));
                foreach (var c in Backups.Of(g)) m.Add(I(c.When.ToString("d MMMM") + ", " + c.When.ToString("t"), () => Confirm("Put this copy back?", c.When.ToString("f") + (Backups.Shared(g) ? "\nThis is the whole memory card, so it also takes other games back to that day." : "") + "\nThe saves there now are copied first.", "Put it back", () => { if (runner.Current != null) { Toast("Quit the game first"); return; } Task.Run(() => Backups.Restore(g, c)).ContinueWith(t => Post(() => Toast(t.Result ?? "The copy is back in place"))); }), Size(c.Size), true));
                if (pc) { m.Add(I("Where it saves", () => Browse("Where does " + g.Title + " save?", null, null, d => { g.State.SaveDir = d; Store.SaveStates(); menu.CloseAll(); Toast("Saves will be copied after you play"); }), string.IsNullOrEmpty(g.State.SaveDir) ? "Not chosen" : System.IO.Path.GetFileName(g.State.SaveDir.TrimEnd('\\')), true)); if (!string.IsNullOrEmpty(g.State.SaveDir)) m.Add(I("Stop copying", () => { g.State.SaveDir = null; Store.SaveStates(); Toast("Its saves are no longer copied. Copies already made stay."); })); }
                if (m.Count == 0) m.Add(I("Lounge cannot copy the saves of this emulator", () => menu.Back(), null, true)); return m;
            });
        }
        void KeepSaves(Game g, long started)
        {
            if (!Store.Settings.Backups || test || !Backups.Known(g)) return;
            Task.Run(() => { System.Threading.Thread.Sleep(1500); string e = Backups.Make(g, DateTimeOffset.FromUnixTimeSeconds(started).UtcDateTime); if (e != null && !e.StartsWith("Nothing") && !e.StartsWith("No saved")) Post(() => Toast(e)); });
        }

        // ---- what each console still needs
        int Unready() { return Platforms().Where(p => Emulator.Needs(p) != null).Sum(p => Visible.Count(g => g.Platform == p)); }
        void ReadyMenu()
        {
            menu.Show("Ready to play", "What each console needs before its games can start.", () => Platforms().Where(p => Consoles.Of(p) != null).Select(p => new { p, need = Emulator.Needs(p), n = Visible.Count(g => g.Platform == p) }).OrderBy(x => x.need == null ? 1 : 0).ThenByDescending(x => x.n).Select(x => I(x.p, () => { if (x.need == "Needs a BIOS") BiosMenu(); else if (x.need == "Needs Xbox files") XboxMenu(); else if (x.need == "Core missing") CoreOne(Player.Of(x.p)); else ConsoleMenu(Consoles.Of(x.p)); }, (x.need ?? "Ready") + ", " + x.n + (x.n == 1 ? " game" : " games"), true)).ToList());
        }
        void XboxMenu()
        {
            if (Player.On("Xbox")) XboxCoreMenu(); else FirmMenu(new List<string> { "Xbox" });
        }
        void BiosMenu()
        {
            var spare = Emulator.SpareBios(); menu.Show("PlayStation BIOS", spare.Count == 0 ? "DuckStation needs a BIOS file from your own console, in its bios folder." : "DuckStation can use a PlayStation 2 BIOS. PCSX2 has these; pick one and it is copied across. Match your games' region: 39001 is American, 70004 is European, 10000 is Japanese.", () => {
                var m = spare.Select(f => I(System.IO.Path.GetFileNameWithoutExtension(f), () => { try { Emulator.UseBios(f); Toast("PlayStation games can start now"); } catch (Exception e) { Store.Log("BIOS: " + e.Message); Toast("It could not be copied: " + e.Message); } })).ToList();
                m.Add(I("Choose a file", () => Browse("Pick the BIOS file", null, f => { string e = System.IO.Path.GetExtension(f).ToLowerInvariant(); return e == ".bin" || e == ".rom"; }, f => { long n = new FileInfo(f).Length; if (n != 0x80000 && n != 0x400000 && n != 0x3E66F0) { Toast("That is not a BIOS DuckStation can use"); return; } try { Emulator.UseBios(f); menu.CloseAll(); Toast("PlayStation games can start now"); } catch (Exception e) { Toast("It could not be copied: " + e.Message); } }), null, true)); return m; });
        }
        // The save state line in a console's menu.
        MenuItemDef StatesItem(Kind k)
        {
            var s = Emulator.KitOf(k.Name); if (s == null) return null; bool fix = Emulator.CanSetUp(k.Name); string what = s.Name == "Mednafen" ? "Lounge makes its fast forward key switch on and off, instead of working only while held." : s.Name == "PPSSPP" ? "Lounge stops the Home button from opening PPSSPP's menu, as it opens the overlay. The menu is in the overlay." : "Lounge adds the keys F13 to F22 to " + s.Name + "'s settings, for save states, fast forward and more, and takes the Home button out of them.";
            return I("Emulator options in the overlay", () => { if (!fix) return; Confirm("Set up " + s.Name + "?", what + " The old settings are kept beside the new ones.", "Set up", () => { string e; try { e = Emulator.SetUp(k.Name); } catch (Exception x) { e = s.Name + "'s settings could not be changed: " + x.Message; } Toast(e ?? s.Name + " is set up"); }); }, fix ? "Set up" : s.Why ?? "On", true);
        }

        void LibraryMenu()
        {
            menu.Show("Game library and cores", Visible.Count + " games", () => { int bare = All.Count(g => g.Cover == null && Consoles.Of(g.Platform) == null); var m = new List<MenuItemDef> {
                I("Add games", AddMenu, null, true), I("Cores and emulators", PlayersMenu, Cores.Busy ? "Working" : null, true), I("Ready to play", ReadyMenu, Unready() == 0 ? "All ready" : Unready() + " games cannot start", true),
                I("Rescan library", () => { Toast("Looking for games"); Rescan(true); }), I("Sort by", () => ((ListPage)page[1]).NextSort(), Store.Settings.Sort, true), I("Hidden games", () => { Store.Settings.ShowHidden = !Store.Settings.ShowHidden; Store.SaveSettings(); Changed(); }, Store.Settings.ShowHidden ? "Shown" : "Not shown", true),
                I("Save when quitting", () => { Player.TurnKeep(); if (Store.Settings.KeepPlace) Toast(KeepNote); }, Store.Settings.KeepPlace ? "On" : "Off", true), I("Copy saves after playing", () => { Store.Settings.Backups = !Store.Settings.Backups; Store.SaveSettings(); }, Store.Settings.Backups ? "On" : "Off", true) };
                if (bare > 0) m.Insert(4, I("Find missing covers", () => Confirm("Find " + bare + " missing covers?", "This looks them up online: GOG games by their ID on GOG, the rest by title in the Steam store search.", "Search online", FindCovers), bare.ToString(), true)); return m; });
        }
        void StartMenu()
        {
            menu.Show("Start-up and screensaver", "", () => new List<MenuItemDef> {
                I("Start with Windows", ToggleStartup, File.Exists(StartupLink) ? "On" : "Off", true), I("Start-up animation", () => { Store.Settings.Intro = !Store.Settings.Intro; Store.SaveSettings(); }, Store.Settings.Intro ? "On" : "Off", true), I("Console intros", () => { Store.Settings.Stings = !Store.Settings.Stings; Store.SaveSettings(); }, Store.Settings.Stings ? "On" : "Off", true),
                I("Screensaver", () => { var all = new[] { 0, 3, 5, 10, 20 }; Store.Settings.Saver = all[(Array.IndexOf(all, Store.Settings.Saver) + 1) % all.Length]; Store.SaveSettings(); }, Store.Settings.Saver == 0 ? "Off" : "After " + Store.Settings.Saver + " min", true), I("Show the screensaver", () => saver.Start()) });
        }
        void MusicMenu(Game g)
        {
            menu.Show("Game music", "Plays quietly while " + g.Title + " is picked in a list.", () => { var m = new List<MenuItemDef> { I("Choose a file", () => Browse("Pick the music for " + g.Title, null, Tunes.Takes, f => { Tunes.Set(g, f); menu.CloseAll(); Toast("Music saved"); Hear(); }), Tunes.Of(g) == null ? "" : System.IO.Path.GetFileName(Tunes.Of(g)), true) }; if (Tunes.Of(g) != null) m.Add(I("Remove", () => { Tunes.Set(g, null); Hear(); Toast("Music removed"); })); return m; });
        }
    }
}
