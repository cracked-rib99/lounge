using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Xml.Linq;
using Microsoft.Win32;

namespace Lounge
{
    public class Game
    {
        public string Id, Title, Platform, Target, Args = "", WorkDir = "";
        public string SteamId, RomFile, Rom; public bool Mine;   // Rom: the whole path; Mine: added by hand
        public List<string> Dirs = new List<string>();   // a process running from one of these means "the game is running"
        public string Cover;
        public string Back; public DbInfo Info;             // from TheGamesDB: a scan of the box back, and details
        public string Serial; public bool Boxed;         // disc serial such as SLUS-20751; Boxed: Cover is a scan of the real box front
        public long BaseMinutes, BaseLast;               // imported from Steam or Playnite
        public GameState State = new GameState();

        public long Minutes { get { return BaseMinutes + (SteamId != null ? 0 : State.Seconds / 60); } } // Steam counts its own time
        public long LastPlayed { get { return Math.Max(BaseLast, State.Last); } }
    }

    public class GameState { public bool Fav, Hidden, NoPause, NoAuto, Tuned; public Dictionary<string, string> Core; public List<string> Off; public string SaveDir; public long Last, Seconds; public int Slot; public Dictionary<string, long> Saved = new Dictionary<string, long>(); }      // Saved: when the overlay last saved to each slot

    public class ConsoleConfig
    {
        public string Name = "", Exe = "", Args = "";
        public List<string> Folders = new List<string>(), Extensions = new List<string>();
    }

    public class Config
    {
        public List<string> ShortcutFolders = new List<string>();
        public List<ConsoleConfig> Consoles = new List<ConsoleConfig>();
        public List<string> IgnoreTitles = new List<string>();
        public Dictionary<string, string> Rename = new Dictionary<string, string>();
        public bool UsePlayniteArt = true;
    }

    public class Settings { public bool AutoGames = true, Sounds = true, ShowHidden = false, DbFronts = false, Discord = true, Intro = true, Stings = true, Music = true, Backups = true, Home = true, Notices = true, NoticeSound = true, MedalNews = true, PadNews = true, AppNews = false, NewsText = false; public int Recommended, Ambience = 2, Saver = 5, DiscordNews = 2, Remind = 0; public bool RetroCards = true; public List<string> Framed = new List<string>(), Outside = new List<string>(), Wide = new List<string>(); public bool SmoothCore, SideArt = true, Scanlines, KeepPlace, Updates = true; public string UpdateTold = "", UpdateMade = ""; public long UpdateAsked; public int ScanStrength = 1, GameVolume = 100, StickSlack = Slack.Usual; public Dictionary<string, string> CoreOptions = new Dictionary<string, string>(), CoreButtons = new Dictionary<string, string>(); public Dictionary<string, string> Kept = new Dictionary<string, string>(); public string Sort = "Name", DiscordId = null; }

    public static class Store
    {
        public static string AppDir = AppDomain.CurrentDomain.BaseDirectory;
        public static string DataDir = Path.Combine(AppDir, "data");
        public static Dictionary<string, GameState> States = new Dictionary<string, GameState>();
        public static Settings Settings = new Settings();
        static readonly object gate = new object();
        static readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public static void Load()
        {
            Directory.CreateDirectory(Path.Combine(DataDir, "art"));
            States = Read<Dictionary<string, GameState>>("state.json") ?? States;
            Settings = Read<Settings>("settings.json") ?? Settings; Recommended.Start();
        }
        // ---- config.json: written by hand or from Lounge's menus
        public static string ConfigFile = Path.Combine(AppDir, "config.json");
        public static Config Config() { return ReadFile<Config>(ConfigFile) ?? new Config(); }
        public static ConsoleConfig Console(string name) { return Config().Consoles.FirstOrDefault(c => c.Name == name) ?? new ConsoleConfig { Name = name }; }
        public static void SetConsole(ConsoleConfig c)
        {
            var all = Config(); if (File.Exists(ConfigFile)) File.Copy(ConfigFile, ConfigFile + ".bak", true); int at = all.Consoles.FindIndex(x => x.Name == c.Name); if (at >= 0) all.Consoles[at] = c; else all.Consoles.Add(c);
            Func<object, string> q = o => json.Serialize(o).Replace("\\u0027", "'").Replace("\\u0026", "&"); var s = new StringBuilder("{\r\n  \"ShortcutFolders\": " + q(all.ShortcutFolders) + ",\r\n  \"Consoles\": [\r\n");
            s.Append(string.Join(",\r\n", all.Consoles.Select(x => "    {\r\n      \"Name\": " + q(x.Name) + ",\r\n      \"Exe\": " + q(x.Exe ?? "") + ",\r\n      \"Args\": " + q(x.Args ?? "") + ",\r\n      \"Folders\": " + q(x.Folders) + ",\r\n      \"Extensions\": " + q(x.Extensions) + "\r\n    }")));
            s.Append("\r\n  ],\r\n  \"IgnoreTitles\": " + q(all.IgnoreTitles) + ",\r\n  \"Rename\": {" + (all.Rename.Count == 0 ? "" : "\r\n    " + string.Join(",\r\n    ", all.Rename.Select(r => q(r.Key) + ": " + q(r.Value))) + "\r\n  ") + "},\r\n  \"UsePlayniteArt\": " + q(all.UsePlayniteArt) + "\r\n}\r\n"); File.WriteAllText(ConfigFile, s.ToString());
        }
        public static T Read<T>(string name) where T : class { return ReadFile<T>(Path.Combine(DataDir, name)); }
        public static T ReadFile<T>(string path) where T : class
        {
            try { return File.Exists(path) ? json.Deserialize<T>(File.ReadAllText(path)) : null; }
            catch (Exception e)
            {
                Log("Could not read " + path + ": " + e.Message);
                try { File.Copy(path, path + ".broken", true); } catch { }   // keep the bad file; the next save replaces it
                return null;
            }
        }
        public static void Write(string name, object value)
        {
            lock (gate)
            {
                try
                {
                    string p = Path.Combine(DataDir, name), tmp = p + ".tmp";
                    File.WriteAllText(tmp, json.Serialize(value));
                    if (File.Exists(p)) File.Replace(tmp, p, null); else File.Move(tmp, p);
                }
                catch (Exception e) { Log("Could not save " + name + ": " + e.Message); }
            }
        }
        public static void SaveStates() { lock (States) Write("state.json", States); }
        public static void SaveSettings() { Write("settings.json", Settings); }
        public static void Log(string s)
        {
            try { File.AppendAllText(Path.Combine(DataDir, "log.txt"), DateTime.Now.ToString("s") + " " + s + "\r\n"); } catch { }
        }
    }

    public static class Library
    {
        static string steamRoot;

        public static List<Game> Scan()
        {
            var cfg = Store.Config();
            var games = new List<Game>();
            Run("Steam", () => Steam(games));
            Run("GOG", () => Gog(games));
            Run("Epic", () => Epic(games));
            Run("Xbox app", () => XboxApp(games));
            Run("Ubisoft", () => Ubisoft(games));
            Run("Shortcuts", () => Shortcuts(games, cfg));
            Run("EA", () => Ea(games));
            foreach (var c in cfg.Consoles) { var con = c; Run(con.Name, () => Roms(games, con)); }
            Run("Added games", () => Added(games, cfg)); Disc.Keep();

            var ignore = new HashSet<string>(cfg.IgnoreTitles.Select(Norm));
            games = games.Where(g => g.Mine || !ignore.Contains(Norm(g.Title))).GroupBy(g => g.Id).Select(g => g.First()).ToList();
            foreach (var g in games)
            {
                string n;
                if (!g.Mine && cfg.Rename.TryGetValue(g.Title, out n)) g.Title = n;
            }
            if (cfg.UsePlayniteArt) Run("Playnite", () => Playnite.Apply(games));
            Run("Artwork", () => { foreach (var g in games) FindArt(g); });
            Run("Box scans", () => Boxes(games));
            Run("TheGamesDB", () => { foreach (var g in games) GamesDb.Apply(g); });
            Run("Your covers", () => { foreach (var g in games) MyArt.Apply(g); });
            lock (Store.States)
                foreach (var g in games)
                {
                    GameState s;
                    if (!Store.States.TryGetValue(g.Id, out s)) Store.States[g.Id] = s = new GameState();
                    g.State = s;
                }
            return games.OrderBy(g => SortKey(g.Title), StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        static void Run(string what, Action a)
        {
            var sw = Stopwatch.StartNew();
            try { a(); } catch (Exception e) { Store.Log(what + " scan failed: " + e); }
            if (sw.ElapsedMilliseconds > 1500) Store.Log(what + " scan took " + sw.ElapsedMilliseconds + " ms");
        }

        public static string SortKey(string t) { return Regex.Replace(t, @"^(The|A|An)\s+", "", RegexOptions.IgnoreCase); }
        public static string Norm(string t)
        {
            return new string((t ?? "").Replace("&", "and").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        }
        static string Clean(string t) { return Regex.Replace(Regex.Replace(t, "[®™©]", ""), @"\s+", " ").Trim(); }
        static string Str(RegistryKey k, string name) { return (k.GetValue(name) as string ?? "").Trim().Trim('"'); }

        static void Steam(List<Game> games)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")) steamRoot = k == null ? null : Str(k, "SteamPath").Replace('/', '\\');
            if (string.IsNullOrEmpty(steamRoot)) return;
            var libs = Vdf.Parse(File.ReadAllText(Path.Combine(steamRoot, @"steamapps\libraryfolders.vdf")));
            var roots = new List<string>();
            foreach (var v in (Vdf.Get(libs, "libraryfolders") ?? libs).Values.OfType<Dictionary<string, object>>())
                if (v.ContainsKey("path")) roots.Add((string)v["path"]);

            var played = new Dictionary<string, long[]>();
            foreach (var f in Directory.Exists(steamRoot + @"\userdata") ? Directory.GetDirectories(steamRoot + @"\userdata") : new string[0])
            {
                string lc = f + @"\config\localconfig.vdf";
                if (!File.Exists(lc)) continue;
                var apps = Vdf.Get(Vdf.Parse(File.ReadAllText(lc)), "UserLocalConfigStore", "Software", "Valve", "Steam", "apps");
                if (apps == null) continue;
                foreach (var a in apps)
                {
                    var d = a.Value as Dictionary<string, object>;
                    if (d == null) continue;
                    long mins = Vdf.Num(d, "Playtime"), last = Vdf.Num(d, "LastPlayed");
                    long[] old;
                    if (!played.TryGetValue(a.Key, out old)) old = new long[2];
                    played[a.Key] = new[] { Math.Max(old[0], mins), Math.Max(old[1], last) };
                }
            }

            foreach (var root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string sa = Path.Combine(root, "steamapps");
                if (!Directory.Exists(sa)) continue;
                foreach (var f in Directory.GetFiles(sa, "appmanifest_*.acf"))
                {
                    var app = Vdf.Get(Vdf.Parse(File.ReadAllText(f)), "AppState");
                    if (app == null || !app.ContainsKey("name") || (Vdf.Num(app, "StateFlags") & 4) == 0) continue;
                    string name = Clean((string)app["name"]), id = (string)app["appid"];
                    if (name == "" || id == "228980" || Regex.IsMatch(name, @"Soundtrack|Redistributable|Dedicated Server|\bSDK\b|^Proton |^Steam Linux Runtime", RegexOptions.IgnoreCase)) continue;
                    long[] p;
                    if (!played.TryGetValue(id, out p)) p = new long[2];
                    games.Add(new Game
                    {
                        Id = "steam-" + id, SteamId = id, Title = name, Platform = "Steam", Target = "steam://rungameid/" + id,
                        Dirs = { Path.Combine(sa, "common", (string)app["installdir"]) },
                        BaseMinutes = p[0], BaseLast = Math.Max(p[1], Vdf.Num(app, "LastPlayed"))
                    });
                }
            }
        }

        static void Gog(List<Game> games)
        {
            using (var root = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games"))
            {
                if (root == null) return;
                foreach (var id in root.GetSubKeyNames())
                    using (var k = root.OpenSubKey(id))
                    {
                        string exe = Str(k, "exe"), dir = Str(k, "path");
                        if (Str(k, "dependsOn") != "" || exe == "" || !File.Exists(exe)) continue;
                        games.Add(new Game
                        {
                            Id = "gog-" + id, Title = Clean(Str(k, "gameName")), Platform = "GOG", Target = exe,
                            Args = (k.GetValue("launchParam") as string ?? "").Trim(), WorkDir = Str(k, "workingDir"), Dirs = { dir }
                        });
                    }
            }
        }

        static void Epic(List<Game> games)
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");
            if (!Directory.Exists(dir)) return;
            foreach (var f in Directory.GetFiles(dir, "*.item"))
            {
                var m = Store.ReadFile<Dictionary<string, object>>(f);
                if (m == null) continue;
                Func<string, string> s = n => m.ContainsKey(n) ? m[n] as string ?? "" : "";
                var cats = m.ContainsKey("AppCategories") ? ((System.Collections.IEnumerable)m["AppCategories"]).Cast<object>().Select(o => o.ToString()).ToList() : new List<string>();
                if (!cats.Contains("games") || !Directory.Exists(s("InstallLocation"))) continue;
                games.Add(new Game
                {
                    Id = "epic-" + s("AppName"), Title = Clean(s("DisplayName")), Platform = "Epic", Dirs = { s("InstallLocation") },
                    Target = "com.epicgames.launcher://apps/" + s("CatalogNamespace") + "%3A" + s("CatalogItemId") + "%3A" + s("AppName") + "?action=launch&silent=true"
                });
            }
        }

        static void XboxApp(List<Game> games)
        {
            foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
            {
                string root = Path.Combine(drive.Name, "XboxGames");
                if (!Directory.Exists(root)) continue;
                foreach (var dir in Directory.GetDirectories(root))
                {
                    string cfg = Path.Combine(dir, @"Content\MicrosoftGame.config");
                    if (!File.Exists(cfg)) continue;
                    var x = XDocument.Load(cfg).Root;
                    var ident = x.Element("Identity");
                    var exe = x.Descendants("Executable").FirstOrDefault();
                    if (ident == null || exe == null) continue;
                    string name = (string)x.Element("ShellVisuals").Attribute("DefaultDisplayName"), pkg = (string)ident.Attribute("Name");
                    if (name == null || name.StartsWith("ms-resource")) name = Path.GetFileName(dir);
                    string family = pkg + "_" + PublisherHash((string)ident.Attribute("Publisher"));
                    games.Add(new Game
                    {
                        Id = "xbox-" + pkg, Title = Clean(name), Platform = "Xbox app", Target = "shell:AppsFolder\\" + family + "!" + ((string)exe.Attribute("Id") ?? "Game"),
                        Dirs = { dir, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps", pkg + "_") }
                    });
                }
            }
        }

        // The suffix Windows gives a package family: first 8 bytes of SHA-256(publisher), in base 32.
        public static string PublisherHash(string publisher)
        {
            byte[] h = SHA256.Create().ComputeHash(Encoding.Unicode.GetBytes(publisher));
            string bits = string.Concat(h.Take(8).Select(b => Convert.ToString(b, 2).PadLeft(8, '0'))) + "0";
            return string.Concat(Enumerable.Range(0, 13).Select(i => "0123456789abcdefghjkmnpqrstvwxyz"[Convert.ToInt32(bits.Substring(i * 5, 5), 2)]));
        }

        static void Ubisoft(List<Game> games)
        {
            using (var root = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs"))
            {
                if (root == null) return;
                foreach (var id in root.GetSubKeyNames())
                    using (var k = root.OpenSubKey(id))
                    {
                        string dir = Str(k, "InstallDir").Replace('/', '\\').TrimEnd('\\');
                        if (!Directory.Exists(dir) || dir.IndexOf(@"\steamapps\", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        games.Add(new Game { Id = "ubi-" + id, Title = Path.GetFileName(dir), Platform = "Ubisoft", Target = "uplay://launch/" + id + "/0", Dirs = { dir } });
                    }
            }
        }

        static void Shortcuts(List<Game> games, Config cfg)
        {
            var known = new HashSet<string>(games.Select(g => Norm(g.Title)));
            var exes = new HashSet<string>(games.Select(g => g.Target), StringComparer.OrdinalIgnoreCase);
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            foreach (var raw in cfg.ShortcutFolders)
            {
                string folder = Environment.ExpandEnvironmentVariables(raw);
                if (!Directory.Exists(folder)) continue;
                foreach (var f in Directory.GetFiles(folder))
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext != ".lnk" && ext != ".url" && ext != ".exe") continue;
                    string title = Regex.Replace(Clean(Path.GetFileNameWithoutExtension(f)), @"^Play\s+|\.exe$", "");
                    if (Regex.IsMatch(title, @"^Uninstall|Launcher$|\(Resolution Tool\)|\bSettings$|\bConfig", RegexOptions.IgnoreCase) || known.Contains(Norm(title))) continue;
                    var g = new Game { Id = "pc-" + Norm(title), Title = title, Platform = "PC", Target = f };
                    if (ext == ".url")
                    {
                        // Steam and Epic links are found by their own scans; one that is left here is not installed.
                        string url = File.ReadAllLines(f).FirstOrDefault(l => l.StartsWith("URL=", StringComparison.OrdinalIgnoreCase)) ?? "";
                        if (url.IndexOf("steam://", StringComparison.OrdinalIgnoreCase) >= 0 || url.IndexOf("com.epicgames", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    }
                    // Same for Xbox app links; and an .exe here may be an installer rather than a game.
                    if (ext == ".lnk" && Encoding.Unicode.GetString(File.ReadAllBytes(f)).Contains("msgamelaunch")) continue;
                    if (ext == ".lnk" && Encoding.Unicode.GetString(File.ReadAllBytes(f).Skip(1).ToArray()).Contains("msgamelaunch")) continue;
                    if (ext == ".exe") { var v = FileVersionInfo.GetVersionInfo(f); if (Regex.IsMatch(v.FileDescription + " " + v.ProductName, @"\b(Setup|Installer|InstallShield)\b", RegexOptions.IgnoreCase)) continue; }
                    string target = f;
                    if (ext == ".lnk") { try { target = (string)shell.CreateShortcut(f).TargetPath; } catch { target = ""; } }
                    if (!string.IsNullOrEmpty(target) && ext != ".url")
                    {
                        if (!File.Exists(target) || exes.Contains(target)) continue;
                        string dir = Home(target);
                        // Loose in the shortcut folder or in Windows: the folder says nothing, so watch only the program itself
                        bool shared = ext == ".exe" || Runner.Under(target, Environment.GetFolderPath(Environment.SpecialFolder.Windows));
                        g.Dirs.Add(shared ? target : dir);
                    }
                    known.Add(Norm(title));
                    games.Add(g);
                }
            }
        }

        static void Ea(List<Game> games)
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                using (var root = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"))
                    foreach (var name in root.GetSubKeyNames())
                        using (var k = root.OpenSubKey(name))
                        {
                            string dir = Str(k, "InstallLocation").TrimEnd('\\'), title = Clean(Str(k, "DisplayName"));
                            if (Str(k, "Publisher") != "Electronic Arts" || dir.Length < 4 || !Directory.Exists(dir)) continue;
                            if (games.Any(g => g.Dirs.Any(d => string.Equals(d.TrimEnd('\\'), dir, StringComparison.OrdinalIgnoreCase)) || Norm(g.Title) == Norm(title))) continue;
                            var exe = new DirectoryInfo(dir).GetFiles("*.exe").Where(f => !Regex.IsMatch(f.Name, "unin|setup|crash|redist|anticheat", RegexOptions.IgnoreCase)).OrderByDescending(f => f.Length).FirstOrDefault();
                            if (exe != null) games.Add(new Game { Id = "ea-" + Norm(title), Title = title, Platform = "EA", Target = exe.FullName, WorkDir = dir, Dirs = { dir } });
                        }
        }

        static void Roms(List<Game> games, ConsoleConfig c)
        {
            var kind = Consoles.Of(c.Name); string exe = Emulator(c); var types = c.Extensions.Count > 0 || kind == null ? c.Extensions.ToArray() : kind.Ext;
            foreach (var raw in c.Folders)
            {
                string folder = Environment.ExpandEnvironmentVariables(raw); if (!Directory.Exists(folder)) { Store.Log(c.Name + ": no folder " + folder); continue; }
                var files = Files(folder, 3).Where(f => types.Contains(Path.GetExtension(f).ToLowerInvariant())).OrderBy(f => Array.IndexOf(types, Path.GetExtension(f).ToLowerInvariant()));
                foreach (var f in files.GroupBy(f => Path.Combine(Path.GetDirectoryName(f), Path.GetFileNameWithoutExtension(f)), StringComparer.OrdinalIgnoreCase).Select(x => x.First()))      // the same game kept twice, as .iso and .cso
                {
                    var disc = Regex.Match(Path.GetFileNameWithoutExtension(f), @"\b(?:Disc|Disk|CD) ?([2-9])", RegexOptions.IgnoreCase); bool alone = Regex.IsMatch(f, "Gran ?Turismo", RegexOptions.IgnoreCase);     // its second disc is a game of its own
                    if (disc.Success && !alone) continue; var g = Rom(c.Name, f, exe, c.Args); g.Id = Norm(c.Name) + "-" + Norm(Path.GetFileNameWithoutExtension(f)); if (disc.Success && !g.Title.Contains("Disc")) g.Title += " (disc " + disc.Groups[1].Value + ")"; games.Add(g);
                }
            }
        }
        static IEnumerable<string> Files(string dir, int deep)
        {
            string[] f, d; try { f = Directory.GetFiles(dir); d = deep > 0 ? Directory.GetDirectories(dir) : new string[0]; } catch (UnauthorizedAccessException) { return new string[0]; } return f.Concat(d.SelectMany(x => Files(x, deep - 1)));
        }
        static string Emulator(ConsoleConfig c)
        {
            string exe = Environment.ExpandEnvironmentVariables(c.Exe ?? ""); if (exe == "" || File.Exists(exe)) return exe; Store.Log(c.Name + ": no emulator at \"" + exe + "\""); return "";
        }
        // One game for a console. Without an emulator it is still listed, and starting it asks for one.
        static Game Rom(string console, string f, string exe, string args)
        {
            string file = Path.GetFileName(f); var kind = Consoles.Of(console); var g = new Game { Title = RomTitle(file), Platform = console, RomFile = file, Rom = f };
            if (exe != "") { g.Target = exe; g.Args = (string.IsNullOrEmpty(args) ? Consoles.ArgsFor(exe, kind) : args).Replace("{rom}", f); g.WorkDir = Path.GetDirectoryName(exe); g.Dirs.Add(exe); }
            if (console != "PlayStation" && console != "PSP") return g;
            var d = Disc.Read(f); var no = Regex.Match(file, @"\b(S[CL][A-Z]{2})[-_ ](\d{3})\.?(\d{2})\b"); g.Serial = d.Serial ?? (no.Success ? no.Groups[1].Value + "-" + no.Groups[2].Value + no.Groups[3].Value : null); string bare = Regex.Replace(Path.GetFileNameWithoutExtension(f), @"\s*[\(\[][^\)\]]*[\)\]]", "").Trim();
            if (!bare.Contains(" ") || bare.StartsWith("SLUS") || bare.StartsWith("Disc")) { string name = (console == "PlayStation" ? Disc.NameOf(g.Serial, exe) : null) ?? d.Title; if (name != null) g.Title = RomTitle(name); }    // the file is not named after the game
            return g;
        }
        static void Added(List<Game> games, Config cfg)
        {
            foreach (var m in Mine.Games)
            {
                if (!File.Exists(m.File)) { Store.Log("Added game is gone: " + m.File); continue; } Game g; var c = cfg.Consoles.FirstOrDefault(x => x.Name == m.Platform);
                if (Consoles.Of(m.Platform) != null) g = Rom(m.Platform, m.File, c == null ? "" : Emulator(c), c == null ? null : c.Args);
                else { g = new Game { Platform = m.Platform, Target = m.File, WorkDir = Path.GetDirectoryName(m.File) }; string target = m.File; if (target.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) { dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); target = (string)sh.CreateShortcut(m.File).TargetPath; g.WorkDir = ""; } if (target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(target)) g.Dirs.Add(Runner.Under(target, Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ? target : Home(target)); }
                g.Id = m.Id; g.Title = m.Title; g.Mine = true; games.RemoveAll(x => x.Rom != null && string.Equals(x.Rom, m.File, StringComparison.OrdinalIgnoreCase)); games.Add(g);
            }
        }
        // The folder a program belongs to: "Game\System\game.exe" belongs to "Game".
        static string Home(string exe)
        {
            string dir = Path.GetDirectoryName(exe); return Regex.IsMatch(Path.GetFileName(dir), "^(system|bin|binaries|win64|win32|x64)$", RegexOptions.IgnoreCase) && Path.GetDirectoryName(dir).Length > 3 ? Path.GetDirectoryName(dir) : dir;
        }

        public static string RomTitle(string file)
        {
            string t = Regex.Replace(file, @"(\.xiso)?\.(iso|chd|cso|zso|ciso|bin|cue|img|gz|pbp|m3u|gdi|cdi|ccd|gcm|gcz|rvz|wbfs|wad|nes|fds|unf|sfc|smc|z64|n64|v64|md|gen|smd|sms|gg|gb|gbc|gba|nds|3ds|cci|cxi|a26|neo|nsp|xci|vpk|wua|wux|wud|rpx|xex|zar|nca|zip|7z)$", "", RegexOptions.IgnoreCase);
            t = Regex.Replace(t, @"^[A-Z]{4}[_ -]\d{3}\.\d{2}\.", "");
            t = Regex.Replace(t, @"^\d{4} - (?=\D)", "");                 // a release number
            t = Regex.Replace(t, @"\s*[\(\[][^\)\]]*[\)\]]", "").Split(new[] { " ~ " }, StringSplitOptions.None)[0].Trim(' ', '-'); if (!t.Contains(" ")) t = t.Replace('_', ' ');
            t = Regex.Replace(t, @"^(.*?), The\b", "The $1");
            if (t.Length > 4 && (t == t.ToUpperInvariant() || t == t.ToLowerInvariant())) t = System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(t.ToLowerInvariant());
            t = Regex.Replace(t, @"\b(Ii|Iii|Iv)\b", m => m.Value.ToUpperInvariant());
            return Clean(t);
        }

        // PCSX2 keeps scans of real box fronts in its covers folder, named by serial or by the name in its game index. Read only.
        public static string BoxSample;                  // any one of them, to borrow the banner from
        static readonly Dictionary<string, string> discNames = new Dictionary<string, string>();
        static void Boxes(List<Game> games)
        {
            foreach (var set in games.Where(g => g.Platform == "PlayStation 2" && g.RomFile != null).GroupBy(g => g.WorkDir))
            {
                string dir = Path.Combine(set.Key, "covers"), index = Path.Combine(set.Key, "resources", "GameIndex.yaml");
                foreach (var g in set) { var m = Regex.Match(g.RomFile, @"^([A-Z]{4})[_ -](\d{3})\.?(\d{2})", RegexOptions.IgnoreCase); g.Serial = m.Success ? m.Groups[1].Value.ToUpperInvariant() + "-" + m.Groups[2].Value + m.Groups[3].Value : null; }
                if (!Directory.Exists(dir)) continue;
                var files = new Dictionary<string, string>();
                foreach (var f in Directory.GetFiles(dir)) { string x = Path.GetExtension(f).ToLowerInvariant(); if (x == ".jpg" || x == ".jpeg" || x == ".png") files[Key(Path.GetFileNameWithoutExtension(f))] = f; }
                if (files.Count == 0) continue; BoxSample = files.OrderBy(f => f.Key).First().Value;
                var need = new HashSet<string>(set.Where(g => g.Serial != null && !files.ContainsKey(Key(g.Serial)) && !discNames.ContainsKey(g.Serial)).Select(g => g.Serial));
                if (need.Count > 0 && File.Exists(index))
                {
                    string at = null;
                    foreach (var line in File.ReadLines(index))
                        if (line.Length > 9 && line[0] != ' ' && line[0] != '#') { string s = line.Split(':')[0]; at = need.Contains(s) ? s : null; }
                        else if (at != null && line.StartsWith("  name:")) { discNames[at] = line.Substring(7).Trim().Trim('"'); at = null; }
                }
                foreach (var g in set)
                {
                    string name, hit = null; if (g.Serial != null) { files.TryGetValue(Key(g.Serial), out hit); if (hit == null && discNames.TryGetValue(g.Serial, out name)) files.TryGetValue(Key(name), out hit); }
                    if (hit == null) files.TryGetValue(Key(g.Title), out hit);
                    string own = First(ArtBase(g) + "-box.jpg", ArtBase(g) + "-box.png"); hit = own ?? hit;
                    if (hit != null) { g.Cover = hit; g.Boxed = true; }
                }
                var missing = set.Where(g => !g.Boxed).Select(g => g.Title).ToList(); if (missing.Count > 0) Store.Log("No PS2 box scan for: " + string.Join(", ", missing));
            }
        }
        // The same name however it is written: "Getaway, The - Black Monday [Demo]" and "The Getaway - Black Monday".
        public static string Key(string t) { return Norm(Regex.Replace(Regex.Replace(t, @"\s*[\(\[][^\)\]]*[\)\]]", ""), @"\b(The|A)\b", "", RegexOptions.IgnoreCase)); }

        public static string ArtBase(Game g) { return Path.Combine(Store.DataDir, "art", Regex.Replace(g.Id, "[^A-Za-z0-9-]", "_")); }

        public static void FindArt(Game g)
        {
            string b = ArtBase(g);
            g.Cover = new[] { b + "-cover.jpg", b + "-cover.png" }.FirstOrDefault(f => File.Exists(f) && new FileInfo(f).Length > 4000);     // a smaller one is a blank stand-in from the store
            if (g.SteamId == null || steamRoot == null) return;
            string dir = Path.Combine(steamRoot, @"appcache\librarycache", g.SteamId);
            if (!Directory.Exists(dir)) return;
            var files = Directory.GetFiles(dir, "*.*", SearchOption.AllDirectories);
            Func<string, string> named = n => files.FirstOrDefault(f => Path.GetFileName(f).Equals(n, StringComparison.OrdinalIgnoreCase));
            g.Cover = g.Cover ?? named("library_600x900.jpg") ?? named("library_capsule.jpg");
        }
        static string First(params string[] paths) { return paths.FirstOrDefault(File.Exists); }
    }

    // Valve's text format: "key" "value" and "key" { ... }
    public static class Vdf
    {
        public static Dictionary<string, object> Parse(string s) { int i = 0; return Block(s, ref i); }
        static Dictionary<string, object> Block(string s, ref int i)
        {
            var d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            string key = null;
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '}') break;
                if (c == '{') { var b = Block(s, ref i); if (key != null) d[key] = b; key = null; }
                else if (c == '/' && i < s.Length && s[i] == '/') { while (i < s.Length && s[i] != '\n') i++; }
                else if (c == '"')
                {
                    var sb = new StringBuilder();
                    while (i < s.Length && s[i] != '"') { if (s[i] == '\\' && i + 1 < s.Length) i++; sb.Append(s[i++]); }
                    i++;
                    if (key == null) key = sb.ToString(); else { d[key] = sb.ToString(); key = null; }
                }
            }
            return d;
        }
        public static Dictionary<string, object> Get(Dictionary<string, object> d, params string[] path)
        {
            foreach (var p in path) { object o; if (d == null || !d.TryGetValue(p, out o)) return null; d = o as Dictionary<string, object>; }
            return d;
        }
        public static long Num(Dictionary<string, object> d, string k) { object o; long n; return d.TryGetValue(k, out o) && long.TryParse(o as string, out n) ? n : 0; }
    }

    // Reads (never writes) an existing Playnite library, to reuse its cover art and play history.
    public static class Playnite
    {
        public class Entry { public string Name, GameId, Rom, Cover; public long Minutes, Last; }

        public static void Apply(List<Game> games)
        {
            string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Playnite\library");
            string src = Path.Combine(data, "games.db"), dll = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Playnite\LiteDB.dll");
            string stamp = File.Exists(src) ? File.GetLastWriteTimeUtc(src).Ticks.ToString() : null;
            var cache = Store.Read<Dictionary<string, List<Entry>>>("playnite.json") ?? new Dictionary<string, List<Entry>>();
            List<Entry> list = stamp != null && cache.ContainsKey(stamp) ? cache[stamp] : null;
            if (list == null && stamp != null && File.Exists(dll))
            {
                list = Read(src, dll);
                Store.Write("playnite.json", new Dictionary<string, List<Entry>> { { stamp, list } });
            }
            if (list == null) list = cache.Values.FirstOrDefault();   // Playnite was removed: what was imported still counts
            if (list == null) return;

            var byRom = list.Where(e => e.Rom != null).GroupBy(e => e.Rom, StringComparer.OrdinalIgnoreCase).ToDictionary(x => x.Key, x => x.First(), StringComparer.OrdinalIgnoreCase);
            var byId = list.Where(e => e.Rom == null && !string.IsNullOrEmpty(e.GameId)).GroupBy(e => e.GameId).ToDictionary(x => x.Key, x => x.First());
            var byName = list.OrderBy(e => e.Rom == null ? 0 : 1).ThenBy(e => e.Cover == null ? 1 : 0).GroupBy(e => Library.Norm(e.Name)).ToDictionary(x => x.Key, x => x.First());
            foreach (var g in games)
            {
                Entry e = null, named;
                if (g.RomFile != null) { if (byRom.TryGetValue(g.RomFile, out e)) g.Title = Library.RomTitle(e.Name); }
                else byId.TryGetValue(g.Id.Substring(g.Id.IndexOf('-') + 1), out e);
                byName.TryGetValue(Library.Norm(g.Title), out named); if (g.RomFile != null && g.Platform != "PlayStation 2" && g.Platform != "Xbox") named = null;   // the same title on another system has another cover
                if (e != null || g.RomFile == null)
                {
                    var hist = e ?? (named != null && named.Rom == null ? named : null);
                    if (hist != null && g.SteamId == null) { g.BaseMinutes = hist.Minutes; g.BaseLast = hist.Last; }
                }
                string b = Library.ArtBase(g);
                foreach (var from in new[] { e, named })
                {
                    if (from == null) continue;
                    Copy(data, from.Cover, b + "-cover", g);
                }
            }
        }

        static void Copy(string data, string rel, string dest, Game g)
        {
            if (string.IsNullOrEmpty(rel) || File.Exists(dest + ".jpg") || File.Exists(dest + ".png")) return;
            string ext = Path.GetExtension(rel).ToLowerInvariant(), src = Path.Combine(data, "files", rel);
            if (ext == ".jpeg") ext = ".jpg";
            if ((ext == ".jpg" || ext == ".png") && File.Exists(src)) File.Copy(src, dest + ext);
        }

        static List<Entry> Read(string src, string dll)
        {
            string tmp = Path.Combine(Store.DataDir, "playnite-copy.db");
            File.Copy(src, tmp, true);
            var list = new List<Entry>();
            var epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            try
            {
                var type = Assembly.LoadFrom(dll).GetType("LiteDB.LiteDatabase");
                var ctor = type.GetConstructors().First(c => c.GetParameters().Length > 0 && c.GetParameters()[0].ParameterType == typeof(string));
                var args = new object[ctor.GetParameters().Length];
                args[0] = "Filename=" + tmp + ";Mode=ReadOnly";
                using ((IDisposable)(args[0] = ctor.Invoke(args)))
                {
                    dynamic db = args[0];
                    foreach (dynamic d in db.GetCollection("Game").FindAll())
                    {
                        var e = new Entry { Name = Text(d["Name"]) ?? "", GameId = Text(d["GameId"]), Cover = Text(d["CoverImage"]) };
                        object pt = d["Playtime"].RawValue, la = d["LastActivity"].RawValue;
                        if (pt != null) e.Minutes = Convert.ToInt64(pt) / 60;
                        if (la is DateTime) e.Last = (long)(((DateTime)la).ToUniversalTime() - epoch).TotalSeconds;
                        if (d["Roms"].IsArray)
                            foreach (dynamic r in d["Roms"].AsArray) { string p = r.AsDocument["Path"].AsString; if (!string.IsNullOrEmpty(p)) { e.Rom = p.Substring(p.LastIndexOf('\\') + 1); break; } }
                        list.Add(e);
                    }
                }
            }
            finally { try { File.Delete(tmp); } catch { } }
            return list;
        }
        static string Text(dynamic v) { object o = v.RawValue; return string.IsNullOrEmpty(o as string) ? null : (string)o; }
    }
}
