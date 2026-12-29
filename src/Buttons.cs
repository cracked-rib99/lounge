using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Threading;

namespace Lounge
{
    // One button of a console, as an emulator knows it. Kind: a button; a whole stick; or the directions of an old controller, which a stick can take over too.
    class Ctl { public string Text, Kind, Usual; public string[] Keys; }

    // Which button of the controller does what in an emulator. Lounge has one name for each: A B X Y LB RB LT RT Back Start LS RS Up Down Left Right, and L-up ... R-right for the sticks.
    class PadMap
    {
        public static readonly string[] Inputs = "A B X Y Back Start LS RS LB RB Up Down Left Right LT RT L-up L-down L-left L-right R-up R-down R-left R-right".Split(' ');
        static readonly string[] Labels = { "A", "B", "X", "Y", "View", "Menu", "Left stick press", "Right stick press", "Left bumper", "Right bumper", "D-pad up", "D-pad down", "D-pad left", "D-pad right", "Left trigger", "Right trigger", "Left stick up", "Left stick down", "Left stick left", "Left stick right", "Right stick up", "Right stick down", "Right stick left", "Right stick right" };
        public static string Label(string input) { int i = Array.IndexOf(Inputs, input); return i >= 0 ? Labels[i] : input == "L" ? "Left stick" : input == "R" ? "Right stick" : input; }
        static readonly string[] Ways = { "-up", "-down", "-left", "-right" };

        public string Exe, Name, Platform; public readonly int Player; string file; Conf conf; public List<Ctl> Controls = new List<Ctl>(); string section = "", prefix = "";
        public static bool Can(string platform, int player = 1) { if (player == 2 && platform == "PSP") return false; string exe = Emulator.Exe(Store.Console(platform)); return exe != "" && File.Exists(exe) && EmuSettings.Known.Contains(Emulator.Name(exe)) && platform != "Wii"; }
        public PadMap(string platform, int player = 1)
        {
            Platform = platform; Player = player; Exe = Emulator.Exe(Store.Console(platform)); Name = Emulator.Name(Exe); string h = Emulator.Home(Exe), list = ""; switch (Name)
            {
                case "pcsx2": section = "Pad" + player; list = "Cross=Cross=A,Circle=Circle=B,Square=Square=X,Triangle=Triangle=Y,L1=L1=LB,R1=R1=RB,L2=L2=LT,R2=R2=RT,L3=L3=LS,R3=R3=RS,Select=Select=Back,Start=Start=Start,Up=Up=Up,Down=Down=Down,Left=Left=Left,Right=Right=Right,*Left stick=LUp LDown LLeft LRight=L,*Right stick=RUp RDown RLeft RRight=R"; break;
                case "duckstation": section = "Controller" + player; list = "Cross=ButtonCross=A,Circle=ButtonCircle=B,Square=ButtonSquare=X,Triangle=ButtonTriangle=Y,L1=ButtonL1=LB,R1=ButtonR1=RB,L2=ButtonL2=LT,R2=ButtonR2=RT,L3=ButtonL3=LS,R3=ButtonR3=RS,Select=ButtonSelect=Back,Start=ButtonStart=Start,Up=ButtonUp=Up,Down=ButtonDown=Down,Left=ButtonLeft=Left,Right=ButtonRight=Right,*Left stick=AxisLeftX AxisLeftY=L,*Right stick=AxisRightX AxisRightY=R"; break;
                case "ppsspp": file = Path.Combine(h, @"PSP\SYSTEM\controls.ini"); section = "ControlMapping"; list = "Cross=Cross=A,Circle=Circle=B,Square=Square=X,Triangle=Triangle=Y,L=L=LB,R=R=RB,Select=Select=Back,Start=Start=Start,Up=Up=Up,Down=Down=Down,Left=Left=Left,Right=Right=Right,*Stick=An.Up An.Down An.Left An.Right=L,Hold to go faster=Fast-forward=RT,Hold to rewind=Rewind=,Change the speed=SpeedToggle=RS,PPSSPP menu=Pause=LT"; break;
                case "dolphin": file = Path.Combine(h, @"Config\GCPadNew.ini"); section = "GCPad" + player; list = "A=Buttons/A=A,B=Buttons/B=X,X=Buttons/X=B,Y=Buttons/Y=Y,Z=Buttons/Z=RB,L=Triggers/L=LT,R=Triggers/R=RT,Start=Buttons/Start=Start,Up=D-Pad/Up=Up,Down=D-Pad/Down=Down,Left=D-Pad/Left=Left,Right=D-Pad/Right=Right,*Stick=Main_Stick/Up Main_Stick/Down Main_Stick/Left Main_Stick/Right=L,*C-Stick=C-Stick/Up C-Stick/Down C-Stick/Left C-Stick/Right=R"; break;
                case "rmg": section = "Rosalie's Mupen GUI - Input Plugin Profile " + (player - 1); list = "A=A=A,B=B=X,Z=ZTrigger=LT,L=LeftTrigger=LB,R=RightTrigger=RB,Start=Start=Start,C up=CButtonUp=R-up,C down=CButtonDown=R-down,C left=CButtonLeft=R-left,C right=CButtonRight=R-right,Up=DpadUp=Up,Down=DpadDown=Down,Left=DpadLeft=Left,Right=DpadRight=Right,*Stick=AnalogStickUp AnalogStickDown AnalogStickLeft AnalogStickRight=L"; break;
                case "xemu": list = "A=a=A,B=b=B,X=x=X,Y=y=Y,White=lshoulder=LB,Black=rshoulder=RB,Left trigger=axis_trigger_left=LT,Right trigger=axis_trigger_right=RT,Left stick press=lstick_btn=LS,Right stick press=rstick_btn=RS,Back=back=Back,Start=start=Start,Up=dpad_up=Up,Down=dpad_down=Down,Left=dpad_left=Left,Right=dpad_right=Right,*Left stick=axis_left_x axis_left_y=L,*Right stick=axis_right_x axis_right_y=R"; break;
                case "mednafen":
                    string sys = platform == "NES" ? "nes" : platform == "Super Nintendo" ? "snes" : "md"; bool six = false; if (sys == "md") six = EmuSettings.Open(Exe, EmuSettings.Files(Exe)[0]).Get("", "md.input.port" + player) == "gamepad6"; prefix = sys + ".input.port" + player + "." + (six ? "gamepad6." : "gamepad.");
                    list = sys == "nes" ? "A=a=A,B=b=X,Select=select=Back,Start=start=Start" : sys == "snes" ? "A=a=B,B=b=A,X=x=Y,Y=y=X,L=l=LB,R=r=RB,Select=select=Back,Start=start=Start" : six ? "A=a=X,B=b=A,C=c=B,X=x=LB,Y=y=Y,Z=z=RB,Mode=mode=Back,Start=start=Start" : "A=a=X,B=b=A,C=c=B,Start=start=Start"; list += ",+Directions=up down left right=Pad+L"; break;
            }
            if (file == null) file = EmuSettings.Files(Exe)[0]; foreach (var x in list.Split(',')) { var p = x.Split('='); char c = p[0][0]; Controls.Add(new Ctl { Text = p[0].TrimStart('*', '+'), Kind = c == '*' ? "stick" : c == '+' ? "ways" : "button", Keys = p[1].Split(' ').Select(k => prefix + k.Replace('_', Name == "dolphin" ? ' ' : '_')).ToArray(), Usual = p[2] }); }
            Load();
        }
        void Load() { conf = EmuSettings.Open(Exe, file); conf.Adds = true; }
        // Why buttons cannot be set here. Null: they can.
        public string Why()
        {
            string t = EmuSettings.Title(Name); if (!File.Exists(EmuSettings.Files(Exe)[0]) || Name == "ppsspp" && !File.Exists(file)) return t + " has no settings yet. Start it once first."; if (Name == "duckstation" && (conf.Get("Main", "ControllerBackend") ?? "SDL") != "SDL") return "DuckStation is set to another way of reading controllers. Choose SDL in its controller settings first.";
            if (Name == "xemu" && Block() == null) return Player == 1 ? "Start xemu once with the controller connected, then its buttons can be set here." : "Start xemu once with both controllers connected, then this one's buttons can be set here."; return null;
        }

        // ---- how each emulator writes an input
        static readonly string[] sdl = "FaceSouth FaceEast FaceWest FaceNorth Back Start LeftStick RightStick LeftShoulder RightShoulder DPadUp DPadDown DPadLeft DPadRight +LeftTrigger +RightTrigger -LeftY +LeftY -LeftX +LeftX -RightY +RightY -RightX +RightX".Split(' ');
        static readonly string[] number = "Button0 Button1 Button2 Button3 Button4 Button6 Button7 Button8 Button9 Button10 Button11 Button12 Button13 Button14 +Axis4 +Axis5 -Axis1 +Axis1 -Axis0 +Axis0 -Axis3 +Axis3 -Axis2 +Axis2".Split(' ');
        static readonly string[] psp = "96 97 99 100 109 108 106 107 102 103 19 20 21 22 4034 4036 4002 4003 4001 4000 4028 4029 4023 4022".Split(' ');
        static readonly string[] cube = "Button A|Button B|Button X|Button Y|Back|Start|Thumb L|Thumb R|Shoulder L|Shoulder R|Pad N|Pad S|Pad W|Pad E|Trigger L|Trigger R|Left Y+|Left Y-|Left X-|Left X+|Right Y+|Right Y-|Right X-|Right X+".Split('|');
        static readonly string[] mupen = "a:0 b:1 x:2 y:3 back:4 start:6 leftstick:7 rightstick:8 leftshoulder:9 rightshoulder:10 dpup:11 dpdown:12 dpleft:13 dpright:14 lefttrigger+:4 righttrigger+:5 lefty-:1 lefty+:1 leftx-:0 leftx+:0 righty-:3 righty+:3 rightx-:2 rightx+:2".Split(' ');
        static readonly string[] med = "button_12 button_13 button_14 button_15 button_5 button_4 button_6 button_7 button_8 button_9 button_0 button_1 button_2 button_3 abs_4+ abs_5+ abs_1+ abs_1- abs_0- abs_0+ abs_3+ abs_3- abs_2- abs_2+".Split(' ');
        static string Of(string[] table, string value) { int i = Array.IndexOf(table, value); return i < 0 ? null : Inputs[i]; }
        static string To(string[] table, string input) { return table[Array.IndexOf(Inputs, input)]; }

        // The inputs of one key; what is no controller (a keyboard, a mouse) starts with "?".
        List<string> Read(string key)
        {
            switch (Name)
            {
                case "pcsx2": return conf.All(section, key).Select(v => Of(sdl, Regex.Replace(v, @"^SDL-\d+/", "")) ?? "?" + v).ToList();
                case "duckstation": return conf.All(section, key).Select(v => Of(number, Regex.Replace(v, @"^Controller\d+/", "")) ?? "?" + v).ToList();
                case "ppsspp": return Split(conf.Get(section, key)).Where(v => !v.StartsWith("10-")).Select(v => (v.StartsWith("20-") ? Of(psp, v.Substring(3)) : null) ?? "?" + v).ToList();
                case "dolphin": { string v = conf.Get(section, key); return string.IsNullOrEmpty(v) ? new List<string>() : v.Split('|').Select(x => { string n = x.Trim().Trim('`').Trim(); return (Pad ? Of(cube, n.Replace("Bumper", "Shoulder")) : null) ?? "?" + n; }).ToList(); }
                case "rmg":
                    {
                        Func<string, string[]> part = p => (conf.Get(section, key + "_" + p) ?? "").Split(';'); var type = part("InputType"); var data = part("Data"); var way = part("ExtraData"); var l = new List<string>(); for (int i = 0; i < type.Length && i < data.Length && i < way.Length; i++) { if (type[i] == "") continue; int t = type[i] == "0" ? 0 : type[i] == "1" ? 1 : -1; string v = t < 0 ? null : Inputs.Select((x, n) => new { x, n, m = mupen[n].Split(':') }).Where(o => o.m[1] == data[i] && (o.n >= 14) == (t == 1) && (t == 0 || o.m[0].EndsWith("+") == (way[i] == "1"))).Select(o => o.x).FirstOrDefault(); l.Add(v ?? "?" + (type[i] == "-1" ? "Keyboard" : "Other")); } return l;
                    }
                case "mednafen": return Regex.Split(conf.Get("", key) ?? "", @"\s*\|\|\s*").Where(v => v.Trim() != "").Select(v => { var m = Regex.Match(v, @"^joystick 0x[0-9a-f]+ (\S+)$"); return (m.Success ? Of(med, m.Groups[1].Value) : null) ?? "?" + v; }).ToList();
                default: return new List<string>();
            }
        }
        static IEnumerable<string> Split(string v) { return (v ?? "").Split(',').Select(x => x.Trim()).Where(x => x != ""); }
        void Write(string key, List<string> inputs)
        {
            switch (Name)
            {
                case "pcsx2": conf.SetAll(section, key, conf.All(section, key).Where(Typed).Concat(inputs.Select(i => "SDL-" + (Player - 1) + "/" + To(sdl, i))).ToList()); break;
                case "duckstation": conf.SetAll(section, key, conf.All(section, key).Where(Typed).Concat(inputs.Select(i => "Controller" + (Player - 1) + "/" + To(number, i))).ToList()); break;
                case "ppsspp": conf.Set(section, key, string.Join(",", Split(conf.Get(section, key)).Where(v => !v.StartsWith("20-")).Concat(inputs.Select(i => "20-" + To(psp, i))).ToArray())); break;
                case "dolphin": bool wgi = (conf.Get(section, "Device") ?? "").StartsWith("WGInput/"); conf.Set(section, key, string.Join(" | ", inputs.Select(i => "`" + (wgi ? To(cube, i).Replace("Shoulder", "Bumper") : To(cube, i)) + "`").ToArray())); if (key.StartsWith("Triggers/")) { conf.Remove(section, key + "-Analog"); string t = inputs.FirstOrDefault(i => i == "LT" || i == "RT"); if (t != null) conf.Set(section, key + "-Analog", "`" + To(cube, t) + "`"); } break;       // a trigger also tells how far it is pressed
                case "rmg": { var m = inputs.Select(i => new { n = Array.IndexOf(Inputs, i), v = To(mupen, i).Split(':') }).ToList(); Action<string, IEnumerable<string>> put = (p, v) => conf.Set(section, key + "_" + p, "\"" + string.Join(";", v.ToArray()) + "\""); put("InputType", m.Select(x => x.n >= 14 ? "1" : "0")); put("Name", m.Select(x => x.v[0])); put("Data", m.Select(x => x.v[1])); put("ExtraData", m.Select(x => x.v[0].EndsWith("+") ? "1" : "0")); } break;
                case "mednafen": string id = Id(); conf.Set("", key, string.Join(" || ", Regex.Split(conf.Get("", key) ?? "", @"\s*\|\|\s*").Where(v => v.Trim() != "" && !v.StartsWith("joystick ")).Concat(inputs.Select(i => "joystick " + id + " " + To(med, i))).ToArray())); break;
            }
        }
        static bool Typed(string v) { return v.StartsWith("Keyboard") || v.StartsWith("Pointer") || v.StartsWith("Mouse"); }
        bool Pad { get { return Regex.IsMatch(conf.Get(section, "Device") ?? "", "^(XInput|WGInput)/"); } }

        // ---- one control: its input, several, or "L", "R", "Pad" for a stick or the d-pad as a whole
        public List<string> Get(Ctl c)
        {
            if (Name == "xemu") { int d = Array.IndexOf(new[] { "axis_left_x", "axis_right_x", "axis_trigger_left", "axis_trigger_right" }, c.Keys[0]), n = Number(c.Keys[0]); if (d >= 0) return new List<string> { n == 0 ? "L" : n == 2 ? "R" : n == 4 ? "LT" : n == 5 ? "RT" : "?Other" }; return new List<string> { Of(number, "Button" + n) ?? "?Other" }; }
            if (Name == "duckstation" && c.Kind == "stick") { var v = conf.All(section, c.Keys[0]); return v.Select(x => x.EndsWith("/Axis0") ? "L" : x.EndsWith("/Axis2") ? "R" : "?" + x).ToList(); }
            var all = c.Keys.Select(Read).ToList(); if (c.Kind == "button") return all[0]; var l = new List<string>(); foreach (var s in new[] { "L", "R" }) if (all.Select((x, i) => x.Contains(s + Ways[i])).All(x => x)) l.Add(s);
            if (c.Kind == "ways" && all[0].Contains("Up") && all[1].Contains("Down") && all[2].Contains("Left") && all[3].Contains("Right")) l.Insert(0, "Pad"); if (l.Count == 0) l.AddRange(all[0].Where(x => x[0] == '?')); return l;
        }
        // In words. Keys of the keyboard are left as they are, so they only show when there is nothing else.
        public string Say(Ctl c) { var l = Get(c); var pad = l.Where(x => x[0] != '?').ToList(); return pad.Count > 0 ? string.Join(" or ", pad.Select(x => x == "Pad" ? "D-pad" : Label(x)).ToArray()) : l.Any(x => Regex.IsMatch(x, @"^\?(1-|keyboard|Keyboard)")) || Name == "dolphin" && !Pad && l.Count > 0 ? "Keyboard" : l.Count > 0 ? "Something else" : "Nothing"; }
        public int Mapped() { return Why() != null ? 0 : Controls.Count(c => Get(c).Any(x => x[0] != '?')); }
        void Put(Ctl c, string value)
        {
            if (Name == "xemu") { if (c.Kind == "stick") { Number(c.Keys[0], value == "L" ? 0 : 2); Number(c.Keys[1], value == "L" ? 1 : 3); } else Number(c.Keys[0], value == "LT" ? 4 : value == "RT" ? 5 : int.Parse(To(number, value).Substring(6))); return; }
            if (Name == "duckstation" && c.Kind == "stick") { for (int i = 0; i < 2; i++) conf.SetAll(section, c.Keys[i], value == "" ? new List<string>() : new List<string> { "Controller" + (Player - 1) + "/Axis" + ((value == "L" ? 0 : 2) + i) }); return; }
            if (c.Kind == "button") { Write(c.Keys[0], value == "" ? new List<string>() : new List<string> { value }); return; } var pad = new[] { "Up", "Down", "Left", "Right" };
            for (int i = 0; i < 4; i++) Write(c.Keys[i], value.Split('+').Where(x => x != "").Select(x => x == "Pad" ? pad[i] : x + Ways[i]).ToList());
        }

        // ---- changing. Null when all went well; otherwise what to tell. taken: the control that got the old button in return
        string Edit(Action change)
        {
            if (EmuSettings.Running(Exe)) return "Close " + EmuSettings.Title(Name) + " first"; Load(); string why = Why(); if (why != null) return why; if (Name == "mednafen" && Id() == null) return "Connect the controller first";
            try { var games = Name == "ppsspp" ? new Dictionary<string, string>(conf.Of(section).GroupBy(k => k.Key).ToDictionary(k => k.Key, k => k.First().Value)) : null; change(); conf.Save(); if (games != null) Games(games); Load(); return null; } catch (IOException e) { Store.Log("Buttons: " + e.Message); return "The buttons could not be written"; } catch (UnauthorizedAccessException e) { Store.Log("Buttons: " + e.Message); return "The buttons could not be written"; }
        }
        public string Set(Ctl c, string value, out string taken)
        {
            string note = null; if (Name == "xemu" && c.Kind == "button") { bool trigger = c.Keys[0].StartsWith("axis"); if (value == "") { taken = null; return "Xbox buttons cannot be left empty"; } if (trigger != (value == "LT" || value == "RT") || value.Contains("-")) { taken = null; return trigger ? "On the Xbox only a trigger can do that" : "On the Xbox only a button can do that"; } }
            if (Name == "dolphin" && !Pad) { taken = null; return "Start with the usual layout"; }
            string error = Edit(() =>
            {
                if (Player == 2 && value != "" && Plugged() == false) Plug(); string old = Get(c).FirstOrDefault(x => x[0] != '?') ?? ""; if (string.Join("+", Get(c).Where(x => x[0] != '?').ToArray()) == value) return; if (c.Kind == "button" && value != "") foreach (var o in Controls.Where(o => o != c && o.Kind == "button" && Get(o).Contains(value))) { Put(o, old); note = old == "" ? o.Text + " has no button now" : o.Text + " is now on: " + Label(old); }
                Put(c, value);
            }); taken = note; return error;
        }
        public string Standard()
        {
            return Edit(() =>
            {
                if (Player == 2) Plug(); if (Name == "pcsx2") { conf.Set(section, "Type", "DualShock2"); conf.Set("InputSources", "SDL", "true"); } if (Name == "duckstation") conf.Set(section, "Type", "AnalogController"); if (Name == "dolphin" && !Pad) conf.Set(section, "Device", "XInput/" + (Player - 1) + "/Gamepad");
                if (Name == "dolphin") { conf.Remove(section, "Main Stick/Modifier"); conf.Remove(section, "C-Stick/Modifier"); } foreach (var c in Controls) if (Name != "ppsspp" || string.Join("+", Get(c).Where(x => x[0] != '?').ToArray()) != c.Usual) Put(c, c.Usual);
            });
        }
        // Games with settings of their own have the buttons in their own file. Those that were the same change along.
        void Games(Dictionary<string, string> old)
        {
            foreach (var f in Directory.GetFiles(Path.GetDirectoryName(file), "*_ppsspp.ini")) { var c = new Conf(f, false); var mine = c.Of(section).ToList(); bool any = false; foreach (var k in mine) { string was, now = conf.Get(section, k.Key); if (now != null && old.TryGetValue(k.Key, out was) && was == k.Value && now != was) { c.Set(section, k.Key, now); any = true; } } if (any) c.Save(); }
        }

        // ---- the second controller: is it plugged into the console? Null: the emulator sees to that itself
        public bool? Plugged()
        {
            if (Player == 1) return null; switch (Name) { case "pcsx2": case "duckstation": return (conf.Get(section, "Type") ?? "None") != "None"; case "rmg": return (conf.Get(section, "PluggedIn") ?? "False") == "True"; case "dolphin": return (Dolphin().Get("Core", "SIDevice1") ?? "0") != "0"; default: return null; }
        }
        public string Plugged(bool on) { return Edit(() => { if (on) Plug(); else if (Name == "rmg") conf.Set(section, "PluggedIn", "False"); else if (Name == "dolphin") Port("0"); else conf.Set(section, "Type", "None"); }); }
        // What the second controller needs besides its buttons is taken from the first.
        void Plug()
        {
            switch (Name)
            {
                case "pcsx2": conf.Set(section, "Type", "DualShock2"); foreach (var k in "InvertL InvertR Deadzone AxisScale TriggerDeadzone TriggerScale LargeMotorScale SmallMotorScale ButtonDeadzone PressureModifier".Split(' ')) { string v = conf.Get("Pad1", k); if (v != null && conf.Get(section, k) == null) conf.Set(section, k, v); } break;
                case "duckstation": conf.Set(section, "Type", "AnalogController"); break;
                case "dolphin": if (Plugged() == false) Port("6"); break;      // 6: a GameCube controller
                case "rmg": conf.Set(section, "PluggedIn", "True"); foreach (var k in new[] { "DeviceName=\"Automatic\"", "DeviceType=2", "DevicePath=\"\"", "DeviceSerial=\"\"", "DeviceGuid=\"\"", "Deadzone=9", "Sensitivity=100", "Pak=0", "RemoveDuplicateMappings=True", "FilterEventsForButtons=True", "FilterEventsForAxis=True" }) { var x = k.Split('='); if (conf.Get(section, x[0]) == null) conf.Set(section, x[0], x[1]); } break;
            }
        }
        Conf Dolphin() { var c = EmuSettings.Open(Exe, EmuSettings.Files(Exe)[0]); c.Adds = true; return c; }
        void Port(string device) { var c = Dolphin(); c.Set("Core", "SIDevice1", device); c.Save(); }
        // xemu keeps the buttons for a kind of controller, so two of the same kind share them.
        public bool Shared { get { return Name == "xemu" && !string.IsNullOrEmpty(conf.Get("input.bindings", "port1")) && conf.Get("input.bindings", "port1") == conf.Get("input.bindings", "port2"); } }

        // ---- vibration. Null: not for this one
        public bool? Shakes() { switch (Name) { case "pcsx2": return conf.All(section, "LargeMotor").Count > 0; case "duckstation": return conf.All(section, "Rumble").Count > 0; case "dolphin": return !string.IsNullOrEmpty(conf.Get(section, "Rumble/Motor")); default: return null; } }
        public string Shake(bool on)
        {
            return Edit(() => { Action<string, string> put = (k, v) => { if (on) conf.Set(section, k, v); else conf.Remove(section, k); }; if (Name == "pcsx2") { put("LargeMotor", "SDL-" + (Player - 1) + "/LargeMotor"); put("SmallMotor", "SDL-" + (Player - 1) + "/SmallMotor"); } if (Name == "duckstation") put("Rumble", "Controller" + (Player - 1)); if (Name == "dolphin") put("Rumble/Motor", "`Motor L` | `Motor R`"); });
        }
        // Other settings of the controller.
        public List<Option> More()
        {
            Func<string, string, string, string, string, Option> o = (sec, key, usual, text, all) => new Option { File = file, Section = sec, Key = key, Default = usual, Text = text, Choices = all.Split(';').Select(x => x.Split('=')).Select(x => new KeyValuePair<string, string>(x[0], x[1])).ToList() }; const string slack = "0=None;0.05=5%;0.09=9%;0.15=15%;0.2=20%;0.25=25%;0.3=30%";
            switch (Name) { case "pcsx2": return new List<Option> { o(section, "Deadzone", "0", "Slack in the sticks", slack), o(section, "AxisScale", "1.33", "Reach of the sticks", "1=100%;1.15=115%;1.33=133%;1.4=140%;1.5=150%") }; case "rmg": return new List<Option> { o(section, "Deadzone", "9", "Slack in the stick", "0=None;5=5%;9=9%;15=15%;20=20%;25=25%;30=30%"), o(section, "Sensitivity", "100", "Reach of the stick", "80=80%;90=90%;100=100%;110=110%;120=120%"), o(section, "Pak", "0", "In the controller", "0=Memory card;1=Rumble Pak;3=Nothing") }; case "mednafen": return prefix.StartsWith("md") ? new List<Option> { o("", "md.input.port" + Player, "gamepad", "Controller", "gamepad=3 buttons;gamepad6=6 buttons") } : new List<Option>(); default: return new List<Option>(); }
        }
        public string Now(Option o) { return conf.Get(o.Section, o.Key) ?? o.Default; }

        // ---- xemu: a block of its own for every controller, in which only what differs from the usual is written
        static readonly string[] order = "a b x y back guide start lstick_btn rstick_btn lshoulder rshoulder dpad_up dpad_down dpad_left dpad_right".Split(' ');
        int[] Block()       // where the bound controller's block is in the whole text
        {
            string t = conf.Text; string id = conf.Get("input.bindings", "port" + Player); if (string.IsNullOrEmpty(id)) return null; int at = t.IndexOf("gamepad_mappings"); if (at < 0) return null; int open = t.IndexOf('[', at), hit = open < 0 ? -1 : t.IndexOf("'" + id + "'", open); if (hit < 0) return null;
            int from = t.LastIndexOf('{', hit), deep = 0; if (from < open) return null; for (int i = from; i < t.Length; i++) { if (t[i] == '\'') { i = t.IndexOf('\'', i + 1); if (i < 0) return null; } else if (t[i] == '{') deep++; else if (t[i] == '}' && --deep == 0) return new[] { from, i + 1 }; } return null;
        }
        static int Usual(string key) { int i = Array.IndexOf(order, key); return i >= 0 ? i : Array.IndexOf("axis_left_x axis_left_y axis_right_x axis_right_y axis_trigger_left axis_trigger_right".Split(' '), key); }
        int Number(string key) { var b = Block(); if (b == null) return -1; var m = Regex.Match(conf.Text.Substring(b[0], b[1] - b[0]), @"(?<![\w])" + key + @"\s*=\s*(\d+)"); return m.Success ? int.Parse(m.Groups[1].Value) : Usual(key); }
        void Number(string key, int value)
        {
            var b = Block(); string all = conf.Text, t = all.Substring(b[0], b[1] - b[0]); var m = Regex.Match(t, @"(?<![\w])" + key + @"(\s*=\s*)(\d+)"); if (m.Success) t = t.Substring(0, m.Groups[2].Index) + value + t.Substring(m.Groups[2].Index + m.Groups[2].Length);
            else if (value == Usual(key)) return; else { var c = Regex.Match(t, @"controller_mapping\s*=\s*\{"); if (c.Success) { int i = c.Index + c.Length; bool empty = t.Substring(i).TrimStart().StartsWith("}"); t = t.Insert(i, " " + key + " = " + value + (empty ? " " : ",")); } else t = t.Substring(0, t.Length - 1).TrimEnd().TrimEnd(',') + ", controller_mapping = { " + key + " = " + value + " } }"; }
            conf.Text = all.Substring(0, b[0]) + t + all.Substring(b[1]);
        }

        // ---- Mednafen knows a controller by what it can do; Windows says it the same way
        [DllImport("xinput1_3.dll", EntryPoint = "XInputGetCapabilities")] static extern int Caps3(int i, int kind, byte[] b);
        [DllImport("xinput1_4.dll", EntryPoint = "XInputGetCapabilities")] static extern int Caps4(int i, int kind, byte[] b);
        // All that are connected, in Mednafen's order. A second one of the same kind gets the next number.
        static List<string> Connected()
        {
            var l = new List<string>(); for (int i = 0; i < 4; i++) { var b = new byte[20]; int r; try { r = Caps3(i, 1, b); } catch (DllNotFoundException) { r = Caps4(i, 1, b); } if (r != 0) continue; string id = "0x0000000000000000" + b[0].ToString("x2") + b[1].ToString("x2") + b[3].ToString("x2") + b[2].ToString("x2") + b[5].ToString("x2") + b[4].ToString("x2") + "0000"; while (l.Contains(id)) id = Next(id); l.Add(id); } return l;
        }
        internal static string Next(string id) { return id.Substring(0, 18) + (Convert.ToUInt64(id.Substring(18), 16) + 1).ToString("x16"); }
        // This player's: the one connected, else the last one Mednafen saw. A second one not seen yet is taken for the same kind as the first; Ready puts it right.
        string Id()
        {
            var l = Connected(); string said = Path.Combine(Path.GetDirectoryName(Exe), "stdout.txt"); try { if (l.Count == 0 && File.Exists(said)) l = Regex.Matches(File.ReadAllText(said), @"ID: (0x[0-9a-f]{32}) - XInput Gamepad").Cast<Match>().Select(m => m.Groups[1].Value).ToList(); } catch (IOException) { }
            if (l.Count == 0) { var k = Regex.Match(conf.Text, @"\.port1\..*joystick (0x0{16}[0-9a-f]{16}) "); if (k.Success) l.Add(k.Groups[1].Value); } return l.Count == 0 ? null : Player == 1 ? l[0] : l.Count > 1 ? l[1] : Next(l[0]);
        }
        // Before a game starts: another controller, or the same one connected another way, has another number there.
        public static void Ready(Game g)
        {
            if (g.Target == null || g.Rom == null || Emulator.Name(g.Target) != "mednafen") return; try
            {
                var l = Connected(); string f = EmuSettings.Files(g.Target)[0]; if (l.Count == 0 || !File.Exists(f) || EmuSettings.Running(g.Target)) return; var c = EmuSettings.Open(g.Target, f); string t = c.Text, now = Mend(t, l); if (now != t) { c.Text = now; c.Save(); }
            }
            catch (Exception e) { Store.Log("Buttons: " + e.Message); }
        }
        internal static string Mend(string text, List<string> ids)
        {
            return Regex.Replace(text, @"(?m)^(?:nes|snes|md)\.input\.port([12])\..*$", m => Regex.Replace(m.Value, @"joystick 0x0{16}[0-9a-f]{16} ", "joystick " + (m.Groups[1].Value == "1" ? ids[0] : ids.Count > 1 ? ids[1] : Next(ids[0])) + " "));
        }
    }

    partial class MainWindow
    {
        void PadsMenu()
        {
            menu.Show("Controller buttons", "Which button does what, for each console. Player 2 is inside each one.", () => Store.Config().Consoles.Where(c => Player.On(c.Name) || PadMap.Can(c.Name)).Select(c => { if (Player.On(c.Name)) return I(c.Name, () => PadMenu(c.Name), "Set", true); var p = new PadMap(c.Name); int n = p.Mapped(); return I(c.Name, () => PadMenu(c.Name), p.Why() != null ? "Not yet" : n == 0 ? "Keyboard only" : n < p.Controls.Count(x => x.Usual != "") ? n + " of " + p.Controls.Count(x => x.Usual != "") : "Set", true); }).ToList());
        }
        void PadMenu(string platform, int player = 1)
        {
            if (Player.On(platform)) { CorePads(Player.Of(platform), player); return; }
            var first = new PadMap(platform, player); string why = first.Why(); if (why != null) { Toast(why); return; } string name = EmuSettings.Title(first.Name);
            menu.Show(platform + (player == 2 ? " player 2" : " buttons"), first.Shared ? "Both controllers are of the same kind, so they share their buttons." : "Choose one, then press the button that should do it." + (player == 2 ? " Either controller will do." : ""), () =>
            {
                var p = new PadMap(platform, player); var m = new List<MenuItemDef>(); foreach (var x in p.Controls) { var c = x; m.Add(I(c.Text, () => { if (c.Kind == "button") Ask(p, c); else { string now = string.Join("+", p.Get(c).ToArray()); var all = c.Kind == "stick" ? new[] { "L", "R" } : new[] { "Pad+L", "Pad", "L" }; PadSet(p, c, all[(Array.IndexOf(all, now) + 1) % all.Length]); } }, p.Say(c), true)); }
                foreach (var x in p.More()) { var o = x; int at = o.Choices.FindIndex(v => EmuSettings.Same(v.Key, p.Now(o))); m.Add(I(o.Text, () => { string e = EmuSettings.Change(p.Exe, o.File, o.Section, o.Key, o.Choices[(at + 1) % o.Choices.Count].Key); if (e != null) Toast(e); }, at < 0 ? p.Now(o) : o.Choices[at].Value, true)); }
                bool? shakes = p.Shakes(); if (shakes != null) m.Add(I("Vibration", () => { string e = p.Shake(shakes != true); if (e != null) Toast(e); }, shakes == true ? "On" : "Off", true));
                m.Insert(0, I("Usual layout", () => Confirm("Set the usual layout?", "Every button of the " + platform + " goes where it is on most controllers. What is set now is replaced" + (p.Mapped() == 0 ? player == 2 ? ", and a second controller is plugged in." : "; the keyboard keeps working." : "."), "Set it", () => { string e = p.Standard(); if (player == 2) PadMenu(platform); PadMenu(platform, player); Toast(e ?? "The usual layout is set"); }), null, true));
                if (player == 1 && PadMap.Can(platform, 2)) { var two = new PadMap(platform, 2); m.Insert(1, I("Player 2", () => PadMenu(platform, 2), two.Why() != null ? "Not yet" : two.Plugged() == false || two.Mapped() == 0 ? "Not set" : "Set", true)); }
                bool? plugged = p.Plugged(); if (plugged != null) m.Insert(1, I("Second controller", () => { string e = p.Plugged(plugged != true); if (e != null) Toast(e); }, plugged == true ? "Plugged in" : "Not plugged in", true)); return m;
            }, null, Beside(platform));
        }
        void PadSet(PadMap p, Ctl c, string value) { string taken, e = p.Set(c, value, out taken); if (e != null) Toast(e); else if (taken != null) Toast(taken); }
        // Waits for a button. The controller does nothing else meanwhile.
        void Ask(PadMap p, Ctl c)
        {
            object level = null; DispatcherTimer t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) }; var end = DateTime.UtcNow.AddSeconds(8); Action stop = () => { t.Stop(); pads.Catch = null; }; Action done = () => { stop(); if (menu.Token == level) menu.Back(); };
            menu.Show("Press the button for " + c.Text, p.Platform + (p.Player == 2 ? ", player 2" : "") + ". It is " + p.Say(c) + " now. Without a press, nothing changes after 8 seconds.", () => new List<MenuItemDef> { I("Leave it", done, null, true), I("No button", () => { stop(); PadSet(p, c, ""); if (menu.Token == level) menu.Back(); }, null, true) }, null, Waiting(p.Platform, c.Text)); level = menu.Token;
            t.Tick += (s, e) => { if (menu.Token != level) stop(); else if (DateTime.UtcNow > end) done(); }; t.Start(); pads.Catch = got => Post(() => { if (menu.Token != level || !t.IsEnabled) return; stop(); Sound.Ok(); PadSet(p, c, got); menu.Back(); });
        }
    }
}
