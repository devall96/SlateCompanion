## Slate Companion 1.2.2: an important fix for Ocarina of Time saves

> [!TIP]
> ### ⬇️ Downloads: these are the only files you need
> Easiest: **[devall96.github.io/SlateCompanion](https://devall96.github.io/SlateCompanion/)** picks the right one for your PC.
>
> - **Windows:** [**SlateCompanion-win-Setup.exe**](https://github.com/devall96/SlateCompanion/releases/download/v1.2.2/SlateCompanion-win-Setup.exe) (installer, no admin needed)
> - **Windows, portable:** [**SlateCompanion-win-Portable.zip**](https://github.com/devall96/SlateCompanion/releases/download/v1.2.2/SlateCompanion-win-Portable.zip) (unzip anywhere and run; everything stays in that folder)
> - **Linux:** [**SlateCompanion.AppImage**](https://github.com/devall96/SlateCompanion/releases/download/v1.2.2/SlateCompanion.AppImage) (make it executable, then run it)
>
> **Windows may warn you** ("Windows protected your PC", SmartScreen), because the download isn't signed. Choose **More info**, then **Run anyway**. If Smart App Control is on, Windows can block it without that choice.
>
> Already on 1.2.1 or older? Slate Companion offers this update when it opens.
>
> Everything else under *Assets* (`.nupkg`, `.json`, `RELEASES`) is read by the built-in updater: you can ignore it.

**If you play Ocarina of Time with Longshot 4.2.0 or newer from Recomp Launcher, please update.** The official Longshot Launcher, Breath of the Wild and Tears of the Kingdom didn't have this problem.

### ⚠️ What was wrong
Longshot 4.2.0 from Recomp Launcher moved its profile (settings, mods and saves) from a shared folder into its own folder. Slate Companion 1.2.1 and older didn't notice:
- **Play started Longshot with the old profile.** What you saved that way went there, and Recomp Launcher's own Play button didn't show it. If the old profile had never been set up, Longshot asked for your game file again although the game was already built, and Slate Companion said nothing when you closed that window. Where Longshot couldn't open that window, it only said it "isn't set up yet".
- **Restore and Copy could replace a save while the game was running.** Slate Companion looked at the wrong profile to see whether the game was open. The slot was backed up first, so what was replaced is in the list under **Save files**.

The 1.2.1 notes said Longshot 4.2.0 from Recomp Launcher works. That was wrong, sorry.

### 🔎 Finding saves you made through Slate Companion
1. Open **Ocarina of Time → Save files**. If you have saves in two places, both are listed, with the date of the newest save, the number of slots, and which one is in use now.
2. To go on with the other one, press **Switch to these saves** beside it. Play and Save files use it from then on, and you can switch back the same way.
3. To bring one slot over instead: switch to the place it's in, press **Back up** on the slot, switch back, and press **Restore** on that backup. Every backup says which place it came from. Before anything is replaced, Slate Companion asks, and names both places with their dates.

The older profile is `~/.config/Longshot` on Linux and `%APPDATA%\Longshot` on Windows. **Slate Companion doesn't move, merge or delete any of it.** Longshot itself copies older saves over only once, while its own profile has none.

### 🛠️ Fixed
- **Ocarina of Time: one profile for everything.** Play, Save files, the graphics settings and the "is it running" check all use the profile that Longshot's own launcher starts it with, read from the installed version. The Play screen shows which one it is.
- **Restore and Copy check the profile the save is in**, whichever profile is in use, and are refused while Longshot plays it.
- **A profile you pick stays picked, for that copy of Longshot only.** Settings now has an **Automatic** choice too, which follows your launcher.
- **Backups say which profile they came from**, and Restore asks first. Backups made by 1.2.1 or older didn't note it: those say "Place not recorded".
- **Slots nobody could see:** Save files only listed six slots, but Longshot can have 50, and Master Quest has its own. Every slot that holds a save is listed now, with the number the game gives it, and can be backed up, copied and restored.
- **Safer save changes in all three games.** Before a save is replaced or deleted, there is a complete backup of it, compared with the save byte by byte. If that can't be made (full disk, a folder that can't be written), nothing is changed and Slate Companion says why. If a change fails half way, your slot is put back. While the game runs, or when Slate Companion can't tell, saves aren't changed; on Linux that now includes the Windows versions of the games under Wine or Proton.
- **Nothing left over gets lost.** Something left from an interrupted change is kept with the backups: as "Left from an earlier change" in the list for Tears of the Kingdom and Ocarina of Time, and for Breath of the Wild in the save's backups folder as `leftover-<date>`.
- **Saves that are links to another folder or disk:** backups hold what the link leads to, deleting such a slot removes only the link, and if the folder isn't there (an unplugged disk), Slate Companion says so instead of calling the slot empty. Restoring a whole Breath of the Wild save is refused if a link inside it would be lost.
- **Tears of the Kingdom:** Restore asks first now, and names both profiles. A refused change is explained in a window that stays open.
- **Backups are listed newest first**, by when they were made, and all of them: older ones appear as you scroll down (before, only the newest 40 were listed, 30 for Breath of the Wild).
- **Ocarina of Time: Save files notices when the game starts or closes.** Its buttons are locked while Longshot runs and unlock a few seconds after it closes.
- **"Copy details" and the log leave out your Windows user name in its short form too** (like `LONGNA~1`).
- **Saves in a folder of your own:** Slate Companion now follows `save_dir` in Savage Wind's settings and `profile_dir` in the TOTK PC recomp's.
- **Linux systems where `/home` is a link** (such as Fedora Silverblue and Bazzite): the Longshot Launcher's folders are recognised there too. A versions folder that can't be read no longer hides the others.
- When Longshot can't build or start the game, the message names the log of the right build.
- **A window taller than the screen:** Slate Companion always opened at the same size, so on a small or strongly scaled screen (1080p at 200%, for example) its lower edge was out of reach. It now opens no larger than the screen.

### ✅ Works with
| Game | Version checked |
|---|---|
| Breath of the Wild: **Savage Wind** | 0.7.2-beta.1 |
| Tears of the Kingdom: **TOTK PC recomp** | 0.5.3, with game updates 1.2.1 and 1.4.3 |
| Ocarina of Time: **Longshot** | 4.3.1, from Recomp Launcher and from the Longshot Launcher 2.3.0 (portable, Linux) |

### Known gaps
- Ocarina of Time's maps are built from a `.nup` game file. From an `.nx` file or an extracted folder they can't be built yet; Play and Save files don't depend on that.
- Tears of the Kingdom in Russian: if you built the game files before 1.2.1, build them again in Settings to get the missing names.

> [!NOTE]
> **How this was tested**
>
> With the real game on Linux (Longshot 4.3.1 from Recomp Launcher, on copies of a real install and its saves):
> - The fault was first repeated with 1.2.1: Play started Longshot with the old profile, and Copy replaced a save while the game was running.
> - With 1.2.2, Play starts it with its own profile. A save made in the game's menu shows up in Save files right away, and Copy and Restore are blocked until the game closes. A slot restored by Slate Companion was then loaded and played.
> - A profile picked by hand in 1.2.1 stays picked after the update.
>
> With the real Breath of the Wild (Savage Wind 0.7.2-beta.1) on Linux: started from Slate Companion, saved in the game, and that save copied, restored, loaded and played.
>
> On a Windows 11 laptop: the fault with 1.2.1 and Longshot 4.3.1, and with 1.2.2 the profile, locked and read-only files, and folders that are links.
>
> With made-up saves: every way Slate Companion changes a save in the three games, also with the game open, a full disk and folders that can't be written, and slot lists of 0 to 50 slots plus Master Quest's. The window was checked on seven screen sizes and scalings in a virtual display.
>
> **Not tested:** a Steam Deck, and save changes while the real Tears of the Kingdom runs (only with a stand-in).
>
> Written by Claude through Claude Code and directed by devall96. [Report a problem](https://github.com/devall96/SlateCompanion/issues).
