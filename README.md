# Lounge

A fullscreen, controller-first game launcher for Windows, styled after the original Xbox dashboard. One native `Lounge.exe`, no services, nothing running in the background.

## Where games come from

| Source | How it is found |
|---|---|
| Steam, GOG, Epic, Ubisoft, Xbox app, EA | Installed games are detected automatically |
| Anything else on PC | Put a shortcut in `Desktop\GAMES` |
| PlayStation 2 | Disc images in `D:\Games\PS2\DVD`, played with PCSX2 |
| Xbox | Disc images in `D:\Games\XBOX`, played with xemu, which needs files from an Xbox |
| NES, Super Nintendo, Sega Genesis | `D:\Games\NES`, `D:\Games\SNES`, `D:\Games\Sega Genesis`, played by Lounge itself, or with Mednafen |
| GameCube | `D:\Games\GC`, played with Dolphin |
| PlayStation | `D:\Games\PSX`, played with DuckStation, which needs a BIOS (one from a PlayStation 2 works too) |
| Nintendo 64, PSP | `D:\Games\N64`, `D:\Games\PSP`, played with RMG and PPSSPP |
| Added by hand | **Settings > Game library and cores > Add games**, or the last tile in Systems |

The console folders are examples. Yours can be anywhere: choose them under **Settings > Game library and cores > Add games**.

28 consoles are known, from the Atari 2600 to the Switch. **Add games** takes one file, or a folder for a console; **Settings > Game library and cores > Cores and emulators > Consoles** sets which program plays each. Common emulators are started full screen; any other is given the file. A console without an emulator still lists its games, and asks for one when you start a game. Lounge never moves or deletes game files.

Each platform has its own colours, backdrop, lettering, badge and box shape while it is open. The title, and the tile in Systems, show the logo of the console or PC shop; Arcade, PC and your collections are lettered instead.

Covers come from Steam's local files and your Playnite library (read only, copied to `data\art`).
For the rest, **Settings > Game library and cores > Find missing covers** looks online: GOG games by ID, others by title in the Steam store.
The selected game is shown as a 3D case, styled by platform. PC games get a box with their shop's banner (logos come from the installed shop apps), or a PC DVD-ROM one. PlayStation 2 games use the box scans in PCSX2's own `covers` folder (read only), matched by disc serial; to replace one, save `data\art\<id>-box.jpg`.

The orb holds a sign for the choice that is lit: the last game with its cover, a disc, a gamepad, a clock that tells the time, a star, a spark, a magnifier or a gear.

The clock is a solid object too, and every console has its own: a flip clock for the NES, a ring of glass rods for the PlayStation 2, rolling cubes for the Nintendo 64, a ringed planet for the Saturn, keyboard keys for PC shops, and so on. Moving to another console shrinks one away and grows the next. It follows the 12 or 24 hour setting in Windows.

**Night ambience** is a late autumn night: wind, dry leaves, slow chords, distant bells, a flute, an owl. Lounge makes its own small bank of samples when it starts and mixes them live, so it never repeats. It fades out for games and other programs. Set it in **Settings > Sounds**.

To set your own, open a game's options and choose **Set cover**: pick a recent picture, any file, or one you copied, for the front or the back. Yours win over every other source; **Go back to automatic** undoes it.

## Controls

| | Controller | Keyboard |
|---|---|---|
| Move | D-pad / left stick | Arrows |
| Page through a list | Left / right | Left / right, PgUp / PgDn |
| Play | A | Enter |
| Back | B | Esc |
| Favourite | X | F (F2 in Search) |
| Options | Y | O (F3 in Search) |
| Set up a console (in Systems) | Y | O |
| Search (on the main menu) | Y | S |
| Settings | Menu | F1 |
| Spin the game case | Right stick | |
| Switch category | LT / RT or LB / RB | [ / ] or Tab |
| Discord panel | View | F5 |
| Picture of the game | X in the overlay | P in the overlay, Ctrl+Shift+P in the game |
| **Overlay, in a game** | **Home button**, or hold View + Menu for 1 second | Ctrl+Shift+L |

Controllers must be Xbox-compatible (XInput). PlayStation pads need DS4Windows or similar.

## Overlay

While a game you started from Lounge is running, the overlay opens on top of it dressed as its console, with that console's backdrop, badge, lettering and clock: the time, how long you have played, the game's volume, Discord's own volume, **Save state** and **Load state**, **Achievements** if the game has any (for old games once RetroAchievements is set up), the console's settings, its **Controller**, **Go to Lounge** (the game keeps running) and **Quit game**. Left and right change the lit line, else the game's volume; B or Esc goes back to the game.

- **Controller** (games Lounge plays itself) shows a photo of the console's own controller and which of your buttons does what. The photos (`pads`) are by Evan-Amos, given to the public domain on Wikimedia Commons. Arcade shows a six-button stick made for the Dreamcast, the Sega CD the pad of the Genesis; buttons a photo cannot show, such as the switches on the Atari itself, are drawn as small signs. The same photo stands beside **Controller buttons** under Systems. Pick one and press the button you want; it counts at once. Player 2 has a layout of its own.
- **Game volume** is that of the game alone; Windows' own volume, Discord and Lounge's menus stay as they are. For games Lounge plays itself it is one setting for all of them and is kept. Any other game has its slider in Windows' volume mixer, which remembers it; it shows once the game has made a sound. Accept mutes and unmutes.
- **Discord volume** is Discord's slider in Windows' volume mixer; games stay as loud as they were. It shows once Discord has made a sound.
- **Pictures**: X or P in the overlay, or Ctrl+Shift+P during the game.
- **[Console] settings** also holds where the game is shown (**Picture**) and whether it pauses while the overlay is open.
- It is a window over the game; nothing is put into the game. Use borderless or windowed mode: a game in exclusive full screen may be minimised while the overlay is open.
- The game is paused while the overlay is open, and stays paused if you go on to Lounge. It wakes when you return to it or switch to any other program, and by itself if Lounge crashes. Needs Windows 11.
- Turn **Pause game** off for games played online, as a paused game stops answering its server and is soon disconnected. It is remembered for each game. Games with anti-cheat are never paused, not even offline.
- Which games have anti-cheat comes from the public [AreWeAntiCheatYet](https://github.com/AreWeAntiCheatYet/AreWeAntiCheatYet) list (MIT licence), matched by Steam ID or title, and from anti-cheat files beside the game. A copy is built in, and Lounge fetches a newer one once a week, or whenever you choose **Settings > Advanced > Update anti-cheat list**. It fetches the whole list, so nothing about your games is sent.
- Ctrl+Shift+L is only taken while a game is running. It cannot open over a game that runs as administrator.

- **Home button**: Steam answers this button too, by coming to the front. For a few seconds after a press Lounge minimises Steam again and gives the focus back; nothing of Steam is changed or closed. While a game runs, Steam's windows go without the animation Windows shows for that, and Lounge stays on top of them. In games from Steam the button stays Steam's, so hold View + Menu there. **Settings > Controllers > Home button** turns it off.
- **Save state** and **Load state** work with Mednafen, Dolphin, DuckStation, PPSSPP, RMG and PCSX2. Lounge goes back to the game and presses the emulator's own keys. There are three slots, changed with left and right: they are the emulator's 9, 8 and 7 (8, 7 and 6 in Dolphin), so your own low slots are left alone. PPSSPP uses whichever slot is chosen in it. If you changed an emulator's keys, the choice is not offered.
- **The emulator's options** (DuckStation, PCSX2, PPSSPP, RMG, Mednafen) hold fast forward, a reset, the emulator's own menu and, for PlayStation, the switch for the sticks, as far as each has them.
- DuckStation, PCSX2, PPSSPP and Mednafen are set up once: Systems, pick the console, options, **Emulator options in the overlay**. This adds the keys F13 to F22 to the first two and takes the Home button out of the first three; Mednafen's fast forward key becomes on and off. The old settings are kept beside the new ones as `.before-lounge`.

## Played by Lounge itself

NES, Super Nintendo, Sega Genesis, PlayStation, Nintendo 64, PSP, GameCube, PlayStation 2 and Xbox games run inside Lounge's own window, with the same libretro cores RetroArch uses: Mesen, Snes9x, Genesis Plus GX, SwanStation, Mupen64Plus-Next, PPSSPP, Dolphin, PCSX2 and xemu. **Settings > Game library and cores > Cores and emulators > Consoles**, pick the console, **Played by** switches between Lounge and the emulator set for it.

- The cores are not part of this repository. **Settings > Game library and cores > Cores and emulators > Cores** downloads them, one by one, from [buildbot.libretro.com](https://buildbot.libretro.com/nightly/windows/x86_64/latest/) into the folder `cores` beside `Lounge.exe`. **Download all** there fetches every one that is missing, about 110 MB for all 18. A game whose core is missing offers the download when it is started, and so does its console under **Systems**; **Always play in** its emulator stops the question. PPSSPP and Dolphin also need [support files](https://buildbot.libretro.com/assets/system/) in `cores\system`, which come with them. Each core has its own licence; that of Snes9x and Genesis Plus GX forbids commercial use.
- **Settings > Game library and cores > Cores and emulators > Cores** also looks for new builds and updates them. Nothing is fetched until you ask. A download is checked before it takes the old core's place, and the build from before stays in `cores\previous`, so you can go back. A state saved with one build may not load in another; the games' own saves are not affected.
- **More consoles**, once their core is downloaded: Atari 2600 (Stella), Master System, Game Gear and Sega CD (Genesis Plus GX), Arcade (FinalBurn Neo), Neo Geo (Geolith), Game Boy and Game Boy Color (Gambatte), Game Boy Advance (mGBA), Saturn (Beetle Saturn), Dreamcast (Flycast), Nintendo DS (melonDS), Wii (Dolphin) and Nintendo 3DS (Azahar). The download is also in the console's own menu under **Settings > Game library and cores > Cores and emulators > Consoles**, with or without games. They were tried with small test programs only, and those that need a BIOS (Sega CD, Saturn, Neo Geo) and Arcade not even that; no real game has been played with any of them yet.
- From you: `bios_CD_U.bin`, `bios_CD_E.bin` or `bios_CD_J.bin` for the Sega CD, `mpr-17933.bin` or `sega_101.bin` for the Saturn, `aes.zip` or `neogeo.zip` for the Neo Geo, all in `cores\system`. Nintendo 3DS games have to be decrypted. On the DS and 3DS the right stick moves the pen, and pressing it touches the screen.
- Xbox 360, PlayStation 3, PS Vita, Wii U and Switch games open in an emulator of their own. For the first four the console's menu opens the emulator's site.
- Some European PlayStation games are copy protected (LibCrypt) in a way an ordinary disc image does not hold. They only start with a small `.sbi` file from your own disc beside the image, with the same name. Lounge knows these games, asks for the file when you start one, and copies it to the right place; it is also under **Protection file** in the game's menu.
- **PlayStation** and **PlayStation 2** need the console's BIOS from you. If DuckStation or PCSX2 is set up, Lounge copies theirs the first time; otherwise put it in `cores\system` (`scph5501.bin`) or `cores\system\pcsx2\bios`.
- **Picture shape** is a setting of each game: in its settings, and in the overlay while it runs. A game that can really draw 16:9 starts with that, every other one with 4:3, and your own choice stays. PlayStation 2 games are widened by the core, or with the widescreen patch of an installed [PCSX2](https://github.com/PCSX2/pcsx2) (`resources\patches.zip`; only read, never in this repository). GameCube games use the widescreen code from Dolphin's own files. Every Xbox game is told that the television is wide, and gets wide if it knows how. Games without any of that can still be set to 16:9: the PlayStation, Nintendo 64 and GameCube cores then show more to the sides, the others stretch the picture. Nintendo 64, PlayStation 2 and Xbox change with the next start. Many PlayStation 2 games look at the shape only while they start, so a place saved in 4:3 goes on in 4:3 until the game is started from the beginning. The PSP is always wide. Beside a 4:3 picture stands dark art for the console (`src/Sides.cs`); **Side art** switches it off.
- Settings that a core only reads at the start of a game say so when they are changed during one, and show **(next restart)** until then. Leaving the settings, Lounge offers to restart the game, from the same place where that works (not on the Xbox, or after a change of the PlayStation 2 BIOS). Renderers that cannot work inside Lounge (Vulkan, Direct3D 12) are not offered. PlayStation 2 games run with **MTVU** on, which gives part of the graphics work a processor core of its own: in Burnout Revenge the slowest frames take half as long. Should one game misbehave, switch it off under **All settings**. The GTA games also run with **VU Accurate Add/Sub**, which Vice City needs for whole shadows and evenly lit ground.
- **Automatic settings for each game**: Lounge fetches the game lists of [PCSX2](https://github.com/PCSX2/pcsx2) and [DuckStation](https://github.com/stenzek/duckstation) and uses what they advise for a PlayStation or PlayStation 2 game, such as more exact blending, analog sticks, 4:3 where 16:9 breaks the picture, or no higher resolution where that causes faults. It looks for newer lists once a week; **Update game settings** in the settings does so at once, and **Automatic game settings** turns it all off. What is used is kept in `data\gamesettings.txt` and `data\GameIndex.yaml`, never in this repository. The Nintendo 64, GameCube, PSP and PlayStation 2 cores also bring fixes of their own. For the PlayStation 2, Lounge brings the core's list of fixes up to date with PCSX2's, where the core understands the newer entry, and gives it the result as `cores\system\pcsx2\resources\GameIndex.yaml`. **Use External GameIndex Database** in the core's settings turns that off, and a list of your own in that place is left alone.
- **Scanlines** (off to begin with) puts the dark lines of a tube television over every console game played inside Lounge, light, medium or strong. The switch is in a core's settings and options in the overlay, and only there on a 1920x1080, 2560x1440 or 3840x2160 screen: the lines are 3, 4 or 6 pixels apart, 360 on each, so they stay even. NES, Super Nintendo and other games with a small picture get two lines for each of their own rows, or one at 1920x1080.
- **AI HUD** and **Sharpening** (PlayStation 2, GameCube, Wii, Xbox, Dreamcast and PSP, both on to begin with) are in the settings of each of these consoles, in **Game profile** for a single game, and in the overlay, where they change at once. **AI HUD** finds what a game draws flat in front of its world (menus, meters, text, maps) and enlarges those textures four times with a small neural network on the graphics card, each one once and a few milliseconds at a time, so for a moment the original shows. Films are left alone. Should a game draw such things in an unusual way, they stay as they are, or a flat texture of the world is enlarged too. **Sharpening** brings out the edges of the finished picture. Nothing is sent anywhere. On the PlayStation 2 it does that with the D3D11 renderer; with paraLLEl-GS it looks at the finished picture instead: what is no finer there than on the console is drawn anew by a second, smaller network on every frame, and the dots with which the console hid its few colours go. After a game, `data\log.txt` says how many flat textures there were and how many were enlarged.
- **Game profile** in the menu of a console game shows what Lounge knows about that game: each fix found in testing, with what it cures and a switch of its own, faults that have no fix yet, and what the lists of PCSX2 and DuckStation add. **Use this profile** turns all of it off for that game. **Game profiles** under **Cores and emulators** lists every game with a fix or a known fault. The fixes are in `src/profiles.txt`, one line each. A fix changed during a game counts from its next start.
- **Game profile** also holds the game's automatic settings, picture shape and every option of its core. Every game begins with the recommended ones; **(this game)** and **(recommended)** show where a value comes from, and **Back to recommended** undoes your own. What you change during a game, in the overlay too, counts for that game only; the BIOS and the sticks' dead zones belong to the console. Settings you had before this was so are put aside once for PlayStation and PlayStation 2; **Cores and emulators > Bring back my old settings** restores them.
- A game on a hard disk is read into free memory while it runs, so it does not stand still when the disk has to wake up or search. At least 4 GB stay free; games on an SSD are left alone.
- **GameCube** does not stop when something new comes into the picture: it can appear a moment later the first time instead. If something stays missing in a game, choose another **Shader Compilation** in **GameCube settings**, for all or that game.
- **Xbox** needs the boot ROM (`mcpx_1.0.bin`) and a BIOS (`Complex_4627v1.03.bin`) from your own Xbox. Choose them under **Settings > Game library and cores > Cores and emulators > Cores > Xbox** (or **Xbox settings**), where a hard disk image can be added too; they are copied to `cores\system\xemu`, and a file that is replaced is kept beside the new one. The folders of an xemu (`mcpx`, `bios`, `hdd`) can also be copied there as they are. With several PlayStation 2 BIOS files in `cores\system\pcsx2\bios`, **PlayStation 2 settings** has the choice. Two checks that make this core end games such as GTA III for no good reason are switched off while it runs (the file itself is not changed). GTA III is always shown in 4:3, as its widescreen picture is cut off on the right. If xemu is set up and has them, Lounge copies them, together with its hard disk image, which holds the saves. Without a hard disk the core makes an empty one; if the old one turns up later it is used instead, and the other is kept beside it. The Xbox core is young: it earns no achievements, and its hard disk is not part of the save copies. It draws with OpenGL here, whatever **Graphics API** says. When a disc is for another region than your console, Lounge starts it with a copy of the console's settings file that has a region the disc accepts (`xbox_eeprom_europe.bin` and so on); your own file stays as it is. The European disc of The Warriors calls itself damaged without this. PlayStation 2 games get a BIOS from the region of their disc in the same way, if there is one in `cores\system\pcsx2\bios`; a BIOS chosen for a single game stays.
- Earlier saves are copied the first time, and the emulator's own files stay as they are: PCSX2's two memory cards, PPSSPP's saved games, Dolphin's memory card folder, and cards and cartridges of DuckStation, RMG and Mednafen with the game's name. From then on the two are separate.
- **Scarface on the PlayStation 2** blurs what is far away with a copy of the picture at half the console's size, which shows as blocks beside the finer picture. Lounge leaves that step out, so the distance is as sharp as the rest. **Scarface distance blur** in the PlayStation 2 settings brings it back.
- **Manhunt on the Xbox** turned the ground around the player black when drawn larger than on the console ([a known fault of xemu](https://github.com/xemu-project/xemu/issues/2174) with the shadows of several games). Lounge draws the pictures those shadows are made of right to the edge, so the ground stays whole.
- PlayStation, Nintendo 64, PSP, GameCube, PlayStation 2 and Xbox are drawn by the graphics card at up to about 4K. On the Nintendo 64 the right stick is the C buttons. Games on several discs have **Disc** in the core's options in the overlay.
- The overlay saves and loads three states directly, and has fast forward, reset, a smooth picture and the core's main settings. All of the core's settings are under **Settings of** the core, beside **Controller buttons** for two players.
- On the keyboard: arrows, Z, X, A, S (C on the Genesis), Q and W, Enter for Start, right Shift for Select. Esc opens the overlay.
- Saves and states are in `data\cores\<console>`, the PlayStation 2's memory cards in `cores\system\pcsx2\memcards`. Cartridge saves are written every few seconds when they change. States are not interchangeable with Mednafen's.
- The picture is drawn with Direct3D in step with the screen: at 60, 120, 180 or 240 Hz every frame of the game stays equally long, and the sound is stretched by a hair (under 1%) to match. At other rates, such as 144 Hz, frames follow the clock and some stay a little longer. `data\log.txt` notes after each game how even it was.
- For the NES the outermost 8 lines at the top and bottom are left out, as a television did. **NES settings > All settings** brings them back (Top and Bottom Overscan).
- A game played inside Lounge fades in over three seconds, picture and sound, while it already runs as usual. **Quit game** in the overlay lets it sink back into the dark before the dashboard comes up.
- While a game runs, **Continue** on the home page shows that game and leads back to it.
- Closing Lounge in the middle of a game keeps the place, and the next start goes on from there; a message with the game's box says so. With **Save when quitting** (off to begin with; in **Settings > Game library and cores** and in a console's settings in the overlay) **Quit game** does the same and no longer asks. **Start from the beginning** in the game's menu drops that place; saves made in the game and save states stay. It still asks when a changed setting would make the kept place useless. Starting another game then also keeps the place in the running one and closes it by itself. **Force quit** keeps nothing, and games in a separate emulator are not covered. An Xbox game takes about four seconds longer to go on, as the console has to be running first.
- They earn RetroAchievements once you sign in; see below.

## Emulators

**Settings > Game library and cores > Cores and emulators > Emulators** holds the settings of PCSX2, DuckStation, PPSSPP, Dolphin, RMG, xemu and Mednafen, so their own windows are rarely needed. They stay programs of their own; Lounge edits their settings files.

- The usual settings are in plain words: picture, sound, speed, features and achievements. **Every setting** lists the rest of the file by the emulator's own names. Logins and the like are left out.
- Changes count from the next game. Nothing is changed while the emulator runs, as it would write over it on closing.
- Before the first change the file is kept as `*.before-settings`; **Put the old settings back** returns to it.
- **Controller buttons** (in **Settings > Controllers**) shows which button does what on each console, for two players. Choose one, then press the button that should do it; a button that was already in use trades places. **Usual layout** sets all of them at once. NES, Super Nintendo and Genesis start out on the keyboard, so set the usual layout there first. The Home button stays with Lounge. **Player 2** is inside each console: its usual layout also plugs the second controller in, and it can be unplugged again. The PSP has one player; on the Xbox two controllers of the same kind share their buttons, and the second one shows up once xemu has seen both. The Wii Remote and players 3 and 4 are set in the emulator.
- **Stick dead zones** (in **Settings > Controllers**, and under **Controller** in the overlay while a game runs) set how far a stick may move before a game notices. **Lounge, for every console** starts at 15%. Below it each core has one of its own, which comes on top and starts at 0%: PCSX2, xemu, PPSSPP and Mupen64Plus-Next use the option they have, and for the others Lounge does it. If a stick drifts, go up; if small movements get lost, go down. PC games and separate emulators are not affected.
- The RetroAchievements sign-in is still done in the emulator, which Lounge can open.

**Settings for this game**, in a game's own menu, holds what that game should have different: resolution, speed, sound and so on, and for PlayStation 2 its patches and cheats. Everything else goes as set for the emulator, and **Back to the usual** undoes it all.

- They are kept in the emulator's own files for single games, so they also count without Lounge. xemu has none: its are in `data\xemu`, and count when the game is started from Lounge. What is changed inside xemu during such a game is not kept.
- PPSSPP keeps a full copy of its settings, buttons included, for such a game. Later changes to the usual ones do not reach it.
- RMG has only the picture settings for single games, and DuckStation only some.

**BIOS and system files** shows what each console needs and what is there. Lounge does not include or download any: you add files from your own consoles, and it checks each is of the right kind.

## Notifications

Lounge tells you things with a card at the top of the screen, over a game too, in the colours of the console you are playing. Clicks go through it and it never takes the focus. A game in exclusive full screen hides it. More than three of a kind become one card. Set them in **Settings > Notification settings**.

**The notification center** opens by clicking the left stick, or with N, on any screen of Lounge and in the overlay over a game; it is also under **Extras > Notifications**. It wears the console's colours, lettering and badge. A bell beside the clock says how many are new. Choosing an entry goes to what it is about: the achievement, the picture, Discord, the update. X (F) removes one, Y (O) twice clears the list.

- The list stays after Lounge closes, in `data\notices.json`: the last 100, for 30 days. What only matters at that moment, such as a controller that was connected or a game that was resumed, is only shown as a card and never listed.
- What others wrote is not kept there, only who it came from. **Keep message texts** in the notification settings changes that.


- **Achievements**: those a Steam game unlocks while you play it, and RetroAchievements if you use them.
- **Discord messages**: with the message, the sender only, or off. Lounge reads them from the notifications Discord gives to Windows, through Windows' own permission for that (Windows Settings > Privacy & security > Notifications). So Discord's desktop notifications must be on, and it follows your muted channels. What they say is not saved to disk unless **Keep message texts** is on, and never sent anywhere or dismissed. On the desktop no card is shown, as Windows shows its own.
- **Other programs**: the same for everything else that notifies Windows. Off at first.
- **Controller**: battery low, connected, disconnected.
- **Play time reminder**: every 1, 2 or 3 hours. Off at first.

## Achievements

**Extras > Achievements** shows those of every Steam game you have played under **PC games**, and those of old games, through RetroAchievements, under **Console games**: every game in your library that has some, played or not. The first time, Lounge looks at each disc once to recognise it, which takes about a minute and stops while a game runs. Y (or O) shows the games of one console only. LT and RT (or [ and ]) switch between them, LB and RB (or Tab) turn the pages.

- Steam's are read from the files Steam keeps on this PC (`appcache\stats`), for the account that is signed in. Nothing is asked of Steam or the internet, and only games Steam has stored here are listed.
- RetroAchievements can be added; see below.

### RetroAchievements

For old games, from [retroachievements.org](https://retroachievements.org). Off until you add your own web key:

1. Sign in on the site, open **Settings**, and under **API Access** press the button with the Web API Key on it. That copies the whole key; the text on the button is shortened.
2. In Lounge: **Settings > Accounts > RetroAchievements > Paste key**, then check your user name there. If PCSX2 or DuckStation is already signed in, its name is filled in for you.

Your games then appear on the achievements page, in a game's own menu, and in the overlay, with the site's badges. While you play, Lounge asks once a minute whether something was unlocked and shows a card; as most emulators show their own at once, **Cards during a game** can be turned off.

- **In games Lounge plays itself**, Lounge does the unlocking: **Settings > Accounts > RetroAchievements > Sign in**, with your name and password there. The password goes to the site once, encrypted on the way, and is not kept; the pass the site gives back is stored encrypted for your Windows account in `data\retro.login`. Lounge then says at the start how many you have, shows each one as you earn it, and lists them in the overlay. No web key is needed for this. The site is told which game you play and what you earn. It counts your play time from that: Lounge reports the start of a game and then every few minutes that it is still being played, not while it is paused. Lounge always keeps its own count on this PC, signed in or not.
- They count as softcore, since saved states and fast forward are allowed. What you earn while the site is away is sent as soon as it is back, as long as the game runs.
- In other emulators the unlocking is done by the emulator, which needs its own sign-in in its settings. Lounge only reads.
- **Without a connection**, what you earn in a game Lounge plays itself is written to `data\retro-unsent.json` and sent once the site answers again, also after a restart, with the time you earned it. A game that is started offline has to reach the site once before its achievements count; Lounge keeps trying while you play.
- Games are recognised by their disc or cartridge, as the site does it, whatever the file is called. Where the site does not know your copy, or its fingerprint cannot be made (.pbp), the name decides. A copy the site does not know shows its achievements but cannot earn them: it is marked ⊘ on the achievements page, and its menu and the overlay say so. The same goes for .pbp files. If nothing is found, open **Achievements** in the game's menu and pick the right one. Lounge also learns it from the first unlock.
- Sent to the site: your key, your user name, and the numbers of consoles and games asked about. The key is encrypted for your Windows account in `data\retro.key`; answers are kept in `data\retro.json` and badges in `data\badges`.

## Extras

- **Surprise me** picks a game that can start, more often one you never played.
- **Collections** are your own shelves, shown beside the platforms. Add a game from its options.
- **Picture** (emulators only) switches between **Whole screen** and **Inside Lounge**, where the game stands in a frame with the console's look, the title and the clock around it. The choice is kept for each console, and can also be made in the console's own menu. The emulator keeps its own window, without its borders: Lounge only places it, so pausing and quitting work as before. Mednafen writes what it was started with into its settings; Lounge puts your own values back once the game has closed.
- **Pictures** taken from the overlay are kept in `Pictures\Lounge\<game>`. Any of them can become a cover.
- **Play history**: the last 7 days, this month, this year with a short review, and all time. Counted since version 2.0; all time also includes what Steam and Playnite counted.
- **Ready to play** (in **Settings > Game library and cores**) lists what each console still needs before its games can start.
- **Save data** (in **Extras**, and in each console under **Systems**) is for consoles only and looks like the PlayStation 2's browser: a memory card for each console, its saves in rows, and the chosen one large. PlayStation 2 saves turn as the 3D icons their games drew; the others show their own picture or the game's cover. L and R switch between saves, save states and kept copies.
  - **Keep a copy** puts one save aside in `data\saves\single`; **Delete** always does that first, and **Put it back** keeps what is there now before replacing it. PlayStation 2 saves can also be copied to the other memory card. Save states and kept copies go to the Recycle Bin.
  - A PlayStation or PlayStation 2 card is changed in memory, checked, written beside the old one and only then swapped in. Nothing can be changed while a game runs. A PlayStation 2 save state from before a change still remembers the old card, so the game can refuse the first load from its own menu after it; the second one works. Xbox saves are inside its hard disk image: a change is made on a copy of the whole image (about 1 GB, so it needs that much free space and takes a few seconds), checked, and swapped in. Their kept copies are ordinary zip files laid out as on the console. Damage already on that disk is left as it is, and its space is not used. An Xbox save state remembers a few pages of the disk as they were when it was made, and loading an old one could make the next save overwrite those of other games. Lounge takes these pages out before it loads a state, so the console reads the disk as it is now; your saves stay the present ones. Only consoles played inside Lounge are shown, not the saves of separate emulators.
- **Saved games** (in a game's options) opens the same screen for that game alone: its saves, save states and kept copies. For PC games and separate emulators it lists the copies Lounge made. Saves are copied after you play, to `data\saves`, keeping the last five versions. Putting one back first copies what is there now. For PlayStation 2 a copy is the whole memory card, so putting it back affects every game on it. For PC games, choose the folder first. For Xbox games played in Lounge, the copies hold only that game's own saves, taken from the hard disk image. Not for the separate xemu.
- **Game music** (in a game's options) plays a file of yours while the game is picked.
- The start-up animation, console intros and screensaver are set in **Settings > Start-up and screensaver**. Any button skips the animation.

## Updating Lounge

- **Settings > Update Lounge** shows the version you have, looks for a newer release on this page, and installs it: Lounge downloads it, checks it and restarts. Quit your game first.
- Lounge also looks by itself when it starts, at most once a day, and tells you once about each new version. It only asks GitHub for the newest version number and never installs anything unasked. **Look by itself** turns this off.
- A download is only used if it matches the checksum published with the release, is signed with the certificate of Lounge's own releases, and starts on your PC. Otherwise nothing is changed.
- `config.json`, `data` and `cores` are left alone. The version from before is kept in `data\update\before`; to go back, close Lounge and copy those files over the new ones.
- A copy you built yourself is replaced by the release if you choose to update. In a folder with a `.git` in it, only `Lounge.exe` is replaced.
- Versions up to 2.1 cannot do this yet: replace their `Lounge.exe` by hand once.

## Files

- `config.example.json`: copy it to `config.json` on a new PC, or start without one and use **Add games**. `config.json` and `data\` are personal and not kept in git.
- `config.json`: shortcut folders, emulators, ignored titles, renames. Rescan after editing.
- `data\mine.json`: games added by hand. `config.json.bak`: the settings before the last change made from the menus.
- `data\`: favourites, play time, history, collections, save copies, art, `log.txt`. Delete it to start over (this also deletes the save copies).
- **Settings > Accounts > TheGamesDB** (optional): real box backs, missing fronts and details from thegamesdb.net, using your own free API key. The key is stored encrypted in `data\gamesdb.key`; answers are kept in `data\gamesdb.json`. Nothing is sent unless you start a lookup.
- **Settings > Accounts > Discord** (optional): shows the game you started from Lounge on your Discord profile, with its platform, cover and time. Needs an application ID from discord.com/developers. Hidden games are never shown. **Open Discord** (or View / F5) shows your own Discord app in a panel inside Lounge: left stick moves the pointer, A clicks, X right-clicks, right stick scrolls, LB / RB change channel, LT / RT change server, Y opens a keyboard, B closes. Its window goes back to where it was afterwards.
- `native\`: the part between Lounge and the cores, in C, with RetroAchievements' [rcheevos](https://github.com/RetroAchievements/rcheevos) 12.5.0 (MIT licence, `native\rcheevos\LICENSE`). Built by `native\build.ps1` into `native\inside.dll`, which `build.ps1` puts inside `Lounge.exe`.
- `model\`: the network for **AI HUD**, realesr-general-x4v3 from [Real-ESRGAN](https://github.com/xinntao/Real-ESRGAN) (BSD 3-Clause licence, `model\LICENSE.txt`), in a simple format of Lounge's own; `build.ps1` puts it inside `Lounge.exe`. `picture.net` is ArtCNN C4F32 DS from [ArtCNN](https://github.com/Artoriuz/ArtCNN) (MIT licence, `model\ArtCNN.LICENSE.txt`), for the finished picture. `src\Neural.cs` runs both, and `native\hud.c` tells what is flat.
- `src\logos.txt`: the logos of the consoles and PC shops as outlines, one a line, and the Xbox's X in its own colours, made from files on Wikimedia Commons that are listed there as public domain. The names and logos are trademarks of their makers, who have nothing to do with Lounge.
- `release.ps1`: packs a build for a release, as `Lounge-vX.zip` and the `update.json` that running copies read. Both files go on the release, under the tag `vX`.
- `build.ps1`: rebuilds `Lounge.exe` from `src\` using Visual Studio Build Tools, then signs it with a self-made certificate kept in your Windows account (`CN=Lounge (personal build)`). Windows does not trust that certificate, so the signature shows the file is unaltered but does not stop Defender from flagging a build. A bought certificate can be set with `$thumb` in the script.

`Lounge.exe --test "pad,Right,shot:home" --out <folder>` drives the interface off screen and saves pictures. No game is started unless the script includes `real`.

## Credits

Lounge stands on the work of others. Thank you to:

**Playing games**
- [libretro and RetroArch](https://www.libretro.com), for the interface the cores share and the server they come from.
- The people behind the cores: Azahar, Beetle Saturn (from Mednafen), Dolphin, FinalBurn Neo, Flycast, Gambatte, Genesis Plus GX, Geolith, melonDS, Mesen, mGBA, Mupen64Plus-Next, PCSX2, PPSSPP, Snes9x, Stella, SwanStation (from DuckStation) and xemu. Lounge does not contain them; each has its own licence.
- [PCSX2](https://github.com/PCSX2/pcsx2) and [DuckStation](https://github.com/stenzek/duckstation), for their lists of the best settings for each game. Lounge fetches them from their projects and does not contain them.

**Built into Lounge**
- [rcheevos](https://github.com/RetroAchievements/rcheevos) by RetroAchievements (MIT licence, `native\rcheevos\LICENSE`).
- [Real-ESRGAN](https://github.com/xinntao/Real-ESRGAN) by Xintao Wang, the network behind AI HUD (BSD 3-Clause licence, `model\LICENSE.txt`).
- [ArtCNN](https://github.com/Artoriuz/ArtCNN) by João Chrisóstomo, the network that cleans the exact picture of PlayStation 2 games (MIT licence, `model\ArtCNN.LICENSE.txt`).
- [AreWeAntiCheatYet](https://github.com/AreWeAntiCheatYet/AreWeAntiCheatYet) by Starz0r and Curve, the list of games with anti-cheat (MIT licence, `src\anticheat.LICENSE.txt`).
- Evan-Amos, for the controller photos, given to the public domain on [Wikimedia Commons](https://commons.wikimedia.org/wiki/User:Evan-Amos).
- The contributors of Wikimedia Commons who drew the console and shop logos.

**Services**
- [RetroAchievements](https://retroachievements.org), [TheGamesDB](https://thegamesdb.net), Steam, GOG and Discord.

Lounge's own code is under the MIT licence (`LICENSE`). The parts named above keep their own licences, and the logos are not covered by it.

Lounge is a fan project. It is not made, approved or supported by Microsoft, Sony, Nintendo, Sega, Atari, SNK, Valve, GOG, Electronic Arts, Epic Games, Ubisoft, Discord or anyone else named here. All names, logos and box art belong to their owners. Lounge comes without games, BIOS files or keys.
