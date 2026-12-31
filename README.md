<p align="center"><img src="docs/art/banner.png" alt="Slate Companion"></p>

<p align="center"><a href="https://ko-fi.com/devall96"><img src="https://img.shields.io/badge/Ko--fi-Support%20my%20work-FF5E5B?logo=ko-fi&logoColor=white" alt="Support me on Ko-fi"></a></p>

**Slate Companion** is a companion app for *The Legend of Zelda: Breath of the Wild*, *Tears of the Kingdom* and *Ocarina of Time* on Windows and Linux, styled after the Sheikah Slate and the Purah Pad. It reads your save while you play and ticks off shrines, Korok seeds, towers, memories and quests by itself, shows the in-game map with Link's live position from [Savage Wind Recomp](https://github.com/Revivedx/SavageWindRecomp), and puts a walkthrough, every quest, a cooking simulator, the Hyrule Compendium, armor upgrades and your stats in one place, and manages your save files. It can also start Savage Wind for you, with [Clear Skies](https://github.com/devall96/ClearSkies) if you use it. Everything it shows from the game comes from **your own copy**, built once from your Savage Wind folder.

> [!TIP]
> **1.2.3: more Simplified Chinese (简体中文).** Simplified Chinese now covers the map layers, settings and save windows added in 1.2, and names in Tears of the Kingdom and Ocarina of Time come from your own game's Chinese text. Thanks to [@FelixirDesign](https://github.com/FelixirDesign). Nothing changes if you use the app in English. [What changed](https://github.com/devall96/SlateCompanion/releases/tag/v1.2.3)
>
> **1.2.2: an important fix for Ocarina of Time saves.** With Longshot 4.2.0 or newer from Recomp Launcher, Play used the wrong Longshot profile, and Restore could replace a save while the game was running. **If you started Longshot from Slate Companion, newer saves may be in its older profile: [how to find them](https://github.com/devall96/SlateCompanion/releases/tag/v1.2.2).** Nothing was deleted, and nothing is moved for you. In Tears of the Kingdom, saves can be restored, copied and deleted again after you've played.
>
> **1.2.1: fixes.** Tears of the Kingdom's map now builds with game update 1.2.1 as well as 1.4.3, Ocarina of Time works with the official **Longshot Launcher** as well as Recomp Launcher, and its maps no longer fail for some game file locations. [What changed](https://github.com/devall96/SlateCompanion/releases/tag/v1.2.1)
>
> **1.2: quest and field-boss pins, Simplified Chinese, portable mode and smooth map follow.** The Breath of the Wild map shows where every quest is given and every Lynel, Hinox, Talus and Molduga stands, with the game's own icons. The app speaks 简体中文 ([中文说明](README.zh-CN.md)), a [portable zip](https://github.com/devall96/SlateCompanion/releases/latest/download/SlateCompanion-win-Portable.zip) keeps everything in its own folder, and Link's marker glides instead of jumping. Checked with Savage Wind 0.7.1-beta.1, the TOTK PC recomp 0.5.3 and Longshot 4.2.0. [What changed](https://github.com/devall96/SlateCompanion/releases/tag/v1.2.0)
>
> **🎉 1.1: *Ocarina of Time*, played with Longshot**, as a third game in its own Timeworn look: the game's own maps of every area and dungeon floor, made from your copy, with everything the game places on them, and checklists of everything in the Remake. **And the game's own map icons are back** on the Breath of the Wild and TOTK maps. [What works for Ocarina of Time](#ocarina-of-time-longshot)
>
> **1.0: full *Tears of the Kingdom* support.** Slate Companion now works with the **TOTK PC recomp** as well as Savage Wind, in its own Purah Pad look: a switch at the top of the window moves between the two games, and each has its own map, checklists, cooking pot, Play screen, saves and settings. **Live Link for TOTK is coming soon.** [What works for TOTK](#tears-of-the-kingdom) · [Clear Skies 0.3: full HDR and TOTK](#clear-skies-full-hdr-and-totk)

**[⬇ Download Slate Companion](https://devall96.github.io/SlateCompanion/)** · [All releases](https://github.com/devall96/SlateCompanion/releases) · [Install it](#how-to-install) · [What it does](#what-it-does) · [Play](#play-savage-wind-optional) · [TOTK](#tears-of-the-kingdom) · [Ocarina of Time](#ocarina-of-time-longshot) · [Clear Skies](#clear-skies-full-hdr-and-totk) · [Live position](#links-position-live-from-savage-wind)

> [!CAUTION]
> **No game files are included, and none ever will be**: not in the code, the releases, the issues or the wiki. Slate Companion is made to be used with your own, legally obtained copy of Breath of the Wild: the game files in your Savage Wind folder, dumped from your own Switch. On first start it asks for that folder and builds the map, icons, pictures and in-game text from it, on your PC. Please don't post game files, dumps, keys or the built files here. The same goes for Tears of the Kingdom (its map and text are built from the romfs in your own TOTK PC install) and Ocarina of Time (its maps and icons are built from your own Longshot install).

> [!IMPORTANT]
> **Made with AI.** Every line of code in Slate Companion, every test, the art and this page were written or made by Claude, Anthropic's AI, through Claude Code. A human, [devall96](https://github.com/devall96), came up with the idea, directs it and tests every build, but no human reviews the code line by line. [Who did what](#who-did-what) has the details. If you don't want to run code written that way, don't run this. As with anything on the internet, you run it at your own risk.

> [!WARNING]
> **Early, and tested on two PCs.** Slate Companion 0.3 has been run on Windows against real Savage Wind saves and a real Savage Wind install, and earlier versions on Ubuntu. Updating an existing Savage Wind to a newer release hasn't been tried yet (there hasn't been a newer release to update to). Your progress is only ever **read** from your saves; the Save files screen changes saves only when you ask, and back them all up first. It's still worth keeping a copy of any you care about.

> [!NOTE]
> **Not official.** Slate Companion is a fan-made app. It isn't made by, affiliated with or endorsed by Nintendo or the Savage Wind Recomp team. Please don't report Slate Companion problems to Savage Wind: [open an issue here](https://github.com/devall96/SlateCompanion/issues) instead.

## Screenshots

<p align="center"><img src="docs/images/welcome.png" alt="The first start: a welcome with quick tips, asking for your Savage Wind folder" width="900"></p>
<p align="center"><sub>The first start: Slate Companion asks for your Savage Wind folder and builds everything from your own game files.</sub></p>

| | |
| --- | --- |
| ![Adventure log: completion, play time and the closest unfinished shrines and Korok seeds](docs/images/home.png) | ![The in-game map with the game's own icons and a captured-memory photo](docs/images/map.png) |
| ![Cooking: the pot simulator with item icons and the game's description](docs/images/cooking.png) | ![The Hyrule Compendium with its photo and entry](docs/images/compendium.png) |
| ![Quests with the game's own quest log](docs/images/quests.png) | ![Shrines with short solutions](docs/images/shrines.png) |
| ![Korok seeds by map square and puzzle type](docs/images/koroks.png) | ![Armor and Great Fairy upgrades with a shopping list](docs/images/armor.png) |
| ![Guides and tips](docs/images/guides.png) | ![Play: start Savage Wind, with Clear Skies if you use it](docs/images/launch.png) |
| ![Save files: slots, backups, import and export](docs/images/saves.png) | ![Tears of the Kingdom: the Adventure log in the Purah Pad look](docs/images/totk-home.png) |
| ![Tears of the Kingdom: the map with Sky, Surface and Depths](docs/images/totk-map.png) | ![Tears of the Kingdom: the game's own cooking pot](docs/images/totk-cooking.png) |
| ![Tears of the Kingdom: Play, your copies and Clear Skies](docs/images/totk-launch.png) | ![Ocarina of Time: the Adventure log in the Timeworn look](docs/images/oot-home.png) |
| ![Ocarina of Time: the game's world map, with how much of each place is ticked](docs/images/oot-map.png) | ![Ocarina of Time: the Forest Temple floor by floor, with the game's icons](docs/images/oot-dungeon.png) |
| ![Ocarina of Time: dungeons, stones, medallions and songs](docs/images/oot-dungeons-songs.png) | ![Ocarina of Time: Play, your copies of Longshot and its graphics settings](docs/images/oot-launch.png) |

The map, icons, item pictures, compendium photos, memory photos and in-game text in these screenshots were built from a legally obtained copy of the game, as they are on your PC. They're © Nintendo and aren't part of Slate Companion.

## What it does

**Your progress, from your save**
- Reads your save and **ticks things off by itself as you play**: all 136 shrines, 900 Korok seeds, 15 towers, the Divine Beasts, memories, and the main, side and shrine quests. Blue means done in your save; anything else you can tick by hand (green).
- Finds your **Savage Wind** saves by itself, across every save profile. You can also pick a folder or a save file, or drop one on the window.
- **Tracking only ever reads.** A save is opened read-only, read in one go and closed, after the game has finished writing it. Only the Save files screen changes saves, and only when you ask (see below).

**The map**
- **The in-game map**, built from your own game files at 3 pixels per game unit: sharp at full zoom.
- **The game's own map icons** for shrines, towers, Korok seeds, stables, villages, the castle and Tech Labs. Done things turn blue, or hide.
- **Quest and field-boss pins** (new in 1.2, thanks to [@Ninjune](https://github.com/Ninjune)): where each of 120 main, side and shrine quests is given, and 109 Lynels, Hinoxes, Stalnoxes, Taluses and Molduga, red while alive and grey once beaten (until the Blood Moon), with the game's own quest marker and map stamps.
- **Link's live position** from Savage Wind (*needs [Savage Wind Beta 1 (0.7.0-beta.1)](https://github.com/Revivedx/SavageWindRecomp/releases) or newer, with [Companion apps turned on](#links-position-live-from-savage-wind)*), with **Follow Link** (the marker glides between updates; Settings can turn that off), a **cone showing where the camera looks**, and the map **darkening at night and warming at dawn and dusk** with the game's clock. Your save spot, your own pins (right-click), and the **photo from your album** at each captured-memory spot.

**Everything else**
- **Quests & walkthrough**: the story chapter by chapter with both DLC packs, all 15 main, 76 side and 42 shrine quests, with the **game's own quest log** next to step-by-step notes. **The walkthrough follows your save**: its steps and chapters tick themselves (shrines, towers, towns reached, quests started or finished, Divine Beasts entered or freed), and turning on *Tick from my save* ticks everything you've already done.
- **Shrines**: all 136 with a short solution, chest count and the shrine quest behind the hidden ones.
- **Zelda Dungeon tab**: [Zelda Dungeon](https://www.zeldadungeon.net/)'s own guide, shown as it is inside the app, with a **Read on Zelda Dungeon** button on every chapter, quest and shrine that opens its page. Nothing of theirs is copied into the app. Pages are shown by Chromium, which comes built into Slate Companion on Windows and Linux, so there's nothing to install (it's most of the download's size). The first visit may show the site's "Verify you are human" box: tick it once and it's remembered. It goes quiet when you don't use it: the page is closed 30 seconds after you leave the tab or the window, and at once when you minimize or Savage Wind is running.
- **Korok seeds**: by map square and puzzle type, or the closest to your save first.
- **Cooking**: the game's own cooking pot (drawn from your game files): drag ingredients in or click them. It uses the game's own rules (checked against 617 real in-game results), every recipe and ingredient, with **item icons** and the **game's descriptions**.
- **Hyrule Compendium**: all 389 entries with the **compendium photo** and the game's own entry text.
- **Armor & upgrades**: every piece with its icon, the Great Fairy materials per level, and a **shopping list** for the levels you want.
- **Stats** on the Adventure log: rupees, hearts, stamina, spirit orbs, Mon, days, Great Fairies, bosses, progress over time and play sessions.
- **Guides**: Blood Moon, weather, horses, Hestu, the Master Sword, shops and boss tips.
- **Search everything** with Ctrl+K.

<a id="play-savage-wind-optional"></a>**Play Savage Wind (optional)**

The Play screen starts Savage Wind for you. You choose on the first start, and can turn it off any time in Settings. Slate Companion never installs, updates or changes Savage Wind.
- **Play** starts Savage Wind the normal way, as if you opened it yourself: it shows its Configuration screen or an update first when it wants to.
- **Your copies**: every copy of Savage Wind on your PC, with a name of your own: pick which one Play starts, open its folder, or remove it from the list (nothing is deleted).
- **[Clear Skies](https://github.com/devall96/ClearSkies)**: play with Cemu's Clarity look and pick one of its 20 presets, open its mod manager and GameBanana browser, and update it with one button when it has a new version.

**Save files**
- Every slot of every Savage Wind copy and save profile, with its picture, date and play time.
- **Back up**, **restore** a backup, **import** a save (from another Savage Wind copy or a .zip), import one slot into another, **export** as a .zip, **copy** a slot to another slot, profile or copy, and **delete** one.
- Every change backs the whole save folder up first, into Savage Wind's own backup folder (its Saves tab can restore them too), takes Savage Wind's save lock, and never runs while the game is open.

**Light enough to leave open while you play**
- A native app (no browser engine inside), drawn on the graphics card (or in software, in Settings) at below-normal priority.
- It does nothing until something changes: a save written, Link moving, you clicking. **Minimize it, or click over to the game, and it goes fully to sleep**: no timers, no drawing, until you come back. (The map's live position can keep moving in the background for a second screen: Settings.)
- The game files are read once, when it builds; while you play it only shows what was built.

## Tears of the Kingdom

On first start, pick **Breath of the Wild**, **Tears of the Kingdom** or both; you can add the other later in Settings. For TOTK it looks for the TOTK PC port by itself (the setup's own record, your Games, Desktop, Downloads and Documents folders, other drives, and games installed with Recomp Launcher or Quiver Launcher); if it isn't found, choose its folder (the one with `totk-install.json` and `romfs`) and builds, in about a minute:

- **The map** in three layers, **Sky, Surface and Depths**, with every shrine, lightroot, Skyview tower, Korok, cave and well, your own pins, and the spot of your last save.
- **Checklists ticked from your save**: 152 shrines, 120 lightroots, 15 towers, 1000 Korok seeds (800 found, 100 reunited), caves, wells, main quests, side adventures, side and shrine quests, and the Hyrule Compendium. Quests show the step your save is on.
- **Armor & upgrades** with the Great Fairy costs against what you own, the **Cooking pot** (drop ingredients in and see the dish, from your game's own cooking values) and recipes, the **Compendium** with pictures, the game's **Tips**, search (Ctrl K), and the Zelda Dungeon TOTK guide.
- **Play**, the same as Savage Wind's: starts TOTK (with Clear Skies if you use it), lists **your copies of TOTK** (pick which one Play starts, rename, open its folder or log, remove from the list, add one), and has Clear Skies' look, mod manager, GameBanana and one-button update. **Save files**: your slots with their pictures and places, back up, import, export (.zip), copy, delete, and restore (from the app's backups or the game's own `save-backup`; the slot as it was is backed up first, and nothing is written while the game runs).

**Not there for TOTK (yet):**
- **Link's live position: coming soon.** It needs a small read-only companion connection in the TOTK PC recomp, like Savage Wind's, which we're writing now. Until then the map shows where you last saved.
- **Save conversion** is Breath of the Wild only. The TOTK cooking pot hasn't been checked against meals cooked in the game yet.
- **Play time** is shown only for saves inside the install's own profile folder.
- Bubbul gems, schematics and Autobuild aren't tracked, and about 19 quests have no state the save shows (tick those by hand).

## Ocarina of Time (Longshot)

New in 1.1. On first start, or in **Settings → Games**, tick **Ocarina of Time**. Slate Companion finds **Longshot** (the PC port of the Switch 2 Remake) by itself, whether it was installed with Recomp Launcher or the official Longshot Launcher (also a portable one); if it isn't found, choose its folder (the one with the Longshot program) or the Longshot Launcher's. It has its own look, **Timeworn**: deep indigo and clock gold.

- **The game's own maps, made from your copy** in about 20 seconds: the world map with every place (and how much of each you've ticked), every area for young and adult Link, and every dungeon floor by floor, on the game's paper with the game's icons, including the Water Temple's water levels and places that change later in the story.
- **Everything the game places, where the game places it**: Gold Skulltulas, Pieces of Heart, Heart Containers, Big Poes, Fairy Thoughts, bean soil, Great Fairies, Deku Scrubs, chests (with what's in them), gossip stones, cows, silver rupees, scarecrow spots, people, shops, minigames, grottos and doors. Click a door or exit to go to the map it leads to.
- **Checklists of everything in the Remake**: 368 things in four groups (Skulltulas & hearts, Dungeons & songs, Items & equipment, Side quests), each with where, as which Link, and a Zelda Dungeon button. Songs, stones and medallions show the pause menu's own icons.
- **Play**: starts Longshot with the profile its own launcher uses: the one Recomp Launcher's files for your version name (Longshot 4.2 and newer keeps it in its own folder), or the Longshot Launcher's. Pick another in Settings and Play says so. Also your copies of Longshot, and its **Graphics & HDR** settings, changed through Longshot's own settings tool while the game is closed.
- **Save files**: back up, restore and copy slots, whole and unchanged. What a restore replaces is backed up first, and it's refused while Longshot plays the profile the save is in. If another profile has saves too, it shows which, with their dates. (Up to 1.2.1, Play and this check used the wrong profile with Longshot 4.2.0 and newer from Recomp Launcher.)

**Not there for Ocarina of Time (yet):** your progress is **ticked by hand** (Longshot's saves are the Remake's own format, which isn't known yet), and there's no live position. **Clear Skies isn't needed for Longshot:** it has the twenty Clarity looks and HDR built in, in its own graphics menu.

## Clear Skies: full HDR and TOTK

[**Clear Skies**](https://devall96.github.io/ClearSkies/) brings Cemu's Clarity look (20 presets) to Savage Wind and, since 0.3, to the TOTK PC recomp. Both Play screens start the game through it with the look you pick, open its mod manager and GameBanana browser, and update it with one button.

What's new in Clear Skies 0.3:
- **Full HDR with every preset.** Clarity replaces each game's HDR tone mapping with a real HDR version: the midtones keep the preset's look, highlights go past white the way the game's own HDR takes them (sunlit walls, sky, fire, lamps), and intense light keeps its detail and colour instead of clipping.
- **Tears of the Kingdom.** All 20 presets work in TOTK, in SDR and HDR, and its launcher has a Savage Wind / TOTK switch.
- **A brightness setting** for presets that darken shade, night and caves more than the game does.
- **[Clear Skies Lab](https://devall96.github.io/ClearSkies/lab/)**: every preset in Savage Wind and TOTK next to each game's own look, captured in SDR and HDR at four places. Wipe between any two and see what HDR adds.

[Clear Skies' page](https://devall96.github.io/ClearSkies/) · [Clear Skies Lab](https://devall96.github.io/ClearSkies/lab/) · [Clear Skies on GitHub](https://github.com/devall96/ClearSkies)

## How to install

**Windows:** download **[SlateCompanion-win-Setup.exe](https://github.com/devall96/SlateCompanion/releases/latest/download/SlateCompanion-win-Setup.exe)** and run it. The download isn't signed, so Windows may warn that it "protected your PC" (SmartScreen): choose **More info**, then **Run anyway**. It installs for your user only (no admin), adds a Start menu entry, and checks for its own updates when it opens (one small request; you can turn that off in **Saves & settings → Updates**).

**Windows, portable:** download **[SlateCompanion-win-Portable.zip](https://github.com/devall96/SlateCompanion/releases/latest/download/SlateCompanion-win-Portable.zip)**, unzip it anywhere (a USB stick works) and run `SlateCompanion.exe`. Everything it keeps (settings, ticks, pins, the map built from your game, logs) goes in the `data` folder beside it, and nothing in AppData, so you can move, copy or back up the whole folder. Updates keep your data. Any copy can be made portable with an empty `portable.txt` beside the program; on Linux, a `portable.txt` beside the AppImage keeps the data in `SlateCompanion-data` there.

**Linux:** download **[SlateCompanion.AppImage](https://github.com/devall96/SlateCompanion/releases/latest/download/SlateCompanion.AppImage)**, make it executable (`chmod +x SlateCompanion.AppImage`, or Properties → Allow executing) and run it. On the first start, pick your Savage Wind AppImage (its saves and game files are found from it), and turn on **Add to applications** to have Slate Companion and Savage Wind in your app menu.

**First start:** Slate Companion looks for Savage Wind on your PC and lists its game files; press **Use these**, or **Choose your Savage Wind folder…** (the folder with `savagewind.exe`, or `~/.local/share/savagewind` on Linux). It builds the map, icons, pictures and text once, in under a minute, and opens. Then it finds your saves by itself. The welcome screen also asks whether you want the Play screen.

You need Savage Wind set up with your own game files, the same as for playing it. An extracted `romfs` folder from your own dump works too.

## Link's position, live from Savage Wind

> [!IMPORTANT]
> Live position needs **[Savage Wind Beta 1 (0.7.0-beta.1)](https://github.com/Revivedx/SavageWindRecomp/releases) or newer**, and its **Companion apps** switch has to be **turned on**. While it's off, **Follow Link** does nothing and **Test** says "not connected". The switch is on Savage Wind's **start screen**, *not* in the in-game overlay (F1 / Esc): see the steps below.

The map can show where Link is while you play, by asking Savage Wind over a **read-only** connection on your own PC (`127.0.0.1:7777`). It only reads Link's position, which way the camera looks and the time of day: it can't change, move or close the game. The map then shows a cone where the camera looks, and darkens at night and warms at dawn and dusk (both can be turned off on the map).

**Turning it on in Savage Wind (once only):**
1. Get to Savage Wind's **start screen** (**Savage Wind Configuration**), the window it shows before the game. If you're already playing, save, open the overlay (**F1**, **Esc**, or **Minus+Plus** on a controller) and choose **Quit → Quit to Start Screen**.
2. On the start screen, turn on **Companion apps**, then press **Play**. It's saved in `savagewind.ini` as `companion_apps = 1`, so you only do this once. (You can also set that line yourself while Savage Wind is closed.)
3. In Slate Companion, open **Saves & settings → Live position (Savage Wind)**, leave the port at **7777** and press **Test** once you've loaded a save.
4. Open the map. Link shows up within a second, and **Follow Link** keeps him in view.

**Still "not connected"?** Check `savagewind.ini` (in `~/.local/share/savagewind` on Linux) says `companion_apps = 1`, and that Savage Wind's log (`savagewind.log` next to it) has a line like `[control] companion socket (read only) on 127.0.0.1:7777`. If that line is missing, the switch is off or your Savage Wind is older than Beta 1. Turning the switch off takes effect the next time Savage Wind starts.

Using another port: start Savage Wind with the launch option `SAVAGEWIND_COMPANION=<port>` (for example `SAVAGEWIND_COMPANION=7788`) and set the same port in Slate Companion. You don't need to run either as administrator. If Savage Wind was started with its developer socket (`SAVAGEWIND_CONTROL`), use that port instead.

## Your data

- **Nothing is sent anywhere.** No accounts, no telemetry, no ads. It goes online only to ask GitHub for new versions: of Slate Companion when it opens (can be turned off), and of Clear Skies when you open the Play screen. The Zelda Dungeon tab loads zeldadungeon.net (with its ads) only while you use it, and up to 30 seconds after; its cookies are kept in the `web/chromium` folder next to your ticks.
- **Logs**: `logs/slatecompanion.log` and crash reports (`logs/crash-*.txt`) in the same folder, with your user name taken out of paths. When something goes wrong, an error window shows the details with **Copy details**, **Open logs folder** and **Report a problem**.
- Your ticks, pins and history are kept in `%APPDATA%\SlateCompanion` (Windows) or `~/.config/slatecompanion` (Linux), next to what it built from your game files. Delete that folder to start over.

## Building it

.NET 10 SDK, then:

```
dotnet run --project src/SlateCompanion
```

`build-release.ps1` makes the Windows installer with [Velopack](https://velopack.io); the Linux AppImage is built by `.github/workflows/linux.yml`. `--screenshots <folder>` saves a picture of every screen, and `--build-map <romfs>` builds from game files without the window; `--convert-save <save> <out> <Bootup.pack> switch|wiiu` converts a save, and `--sw-list` lists the copies of Savage Wind it finds. `--find-games` lists what the automatic search finds (it also looks in Recomp Launcher's and Quiver Launcher's folders). For Ocarina of Time, `--longshot` starts in it, `--longshot-maps <install> <out folder>` builds its maps without the window and `--longshot-selftest` checks it without game files. `--saves-selftest` tries every way Slate Companion changes a save, in all three games, on made-up saves. For TOTK, `--totk-build <install> <out folder>` builds without the window and `--totk-selftest [<built folder> <profile folder>]` checks the save reader (without arguments it needs no game files); `--totk` / `--botw` start in that game.

## Who did what

- **[devall96](https://github.com/devall96)**: the idea, the direction, every decision, and testing every build with real saves and Savage Wind.
- **Claude** (Anthropic), through Claude Code: the code, the save and game-file readers, the data gathering, the art and the documentation.

## Credits

Slate Companion stands on other people's work. The facts it ships with (names, coordinates, flag names, numbers) come from:

- [objmap](https://github.com/zeldamods/objmap) and the zeldamods project: shrine, tower, Korok and place positions (facts only; no map images are used)
- [marcrobledo/savegame-editors](https://github.com/marcrobledo/savegame-editors) (MIT): save flag names, checked against real saves
- [Pistonite/botw-recipe](https://github.com/Pistonite/botw-recipe) (MIT) and [savage13/cooking.rs](https://github.com/savage13/cooking.rs) (BSD-2-Clause): cooking data, rules and the 617 test results
- [Clear Skies](https://github.com/devall96/ClearSkies) (MIT): its icon and preset names
- The [Hyrule Compendium API](https://github.com/gadhagod/Hyrule-Compendium-API) (MIT): compendium entries, locations and drops
- The zeldamods wiki (CC BY-SA 4.0): save format facts
- [Savage Wind Recomp](https://github.com/Revivedx/SavageWindRecomp) (MIT): the list of its settings with their descriptions, the save converter (ported from its `tools/botw_save_convert.py`)

- Ocarina of Time: the checklists were written for Slate Companion, with the facts checked against public walkthroughs of the Remake; the maps, markers and icons come from your own copy of Longshot.

All guide text was written for Slate Companion. Full details and licences: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) and the `SOURCES` files in `src/SlateCompanion/Data`. Built with [Avalonia](https://avaloniaui.net), [SkiaSharp](https://github.com/mono/SkiaSharp) and [Velopack](https://velopack.io).

*The Legend of Zelda: Breath of the Wild*, *Tears of the Kingdom* and *Ocarina of Time* are © Nintendo. Slate Companion is not affiliated with Nintendo, or with the Savage Wind, TOTK PC recomp or Longshot teams.

## License

[MIT](LICENSE).

---

<p align="center"><a href="https://ko-fi.com/devall96"><img src="https://img.shields.io/badge/Support_me_on-Ko--fi-FF5E5B?logo=ko-fi&logoColor=white&style=for-the-badge" alt="Support me on Ko-fi"></a></p>
