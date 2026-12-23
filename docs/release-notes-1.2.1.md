## Slate Companion 1.2.1: fixes for TOTK 1.2.1, the Longshot Launcher and Ocarina of Time's maps

> [!TIP]
> ### ⬇️ Downloads: these are the only files you need
> Easiest: **[devall96.github.io/SlateCompanion](https://devall96.github.io/SlateCompanion/)** picks the right one for your PC.
>
> - **Windows:** [**SlateCompanion-win-Setup.exe**](https://github.com/devall96/SlateCompanion/releases/download/v1.2.1/SlateCompanion-win-Setup.exe) (installer, no admin needed)
> - **Windows, portable:** [**SlateCompanion-win-Portable.zip**](https://github.com/devall96/SlateCompanion/releases/download/v1.2.1/SlateCompanion-win-Portable.zip) (unzip anywhere and run; everything stays in that folder)
> - **Linux:** [**SlateCompanion.AppImage**](https://github.com/devall96/SlateCompanion/releases/download/v1.2.1/SlateCompanion.AppImage) (make it executable, then run it)
>
> Already on 1.2.0 or older? Slate Companion offers this update when it opens.
>
> Everything else under *Assets* (`.nupkg`, `.json`, `RELEASES`) is read by the built-in updater: you can ignore it.

**Fixes for problems players reported, and two more found while checking them.**

### 🛠️ Fixed
- **Tears of the Kingdom with game update 1.2.1** ([#11](https://github.com/devall96/SlateCompanion/issues/11)): building the map stopped with "Not in the game files: Mals/USen.Product.142.sarc.zs". The game numbers some of its files differently in each update, and Slate Companion only knew the numbers of 1.4.3. It now uses the numbers your copy has.
- **Ocarina of Time with the official Longshot Launcher** ([#10](https://github.com/devall96/SlateCompanion/issues/10)): Slate Companion only recognised a Longshot installed with Recomp Launcher. It now also works with the Longshot Launcher, portable or installed. If it isn't found by itself, choose the launcher's folder, the version folder with Longshot's program, or the built game's folder. It uses the launcher's start-up profile if you set one, else the one you last played with; pick another in Settings.
- **Ocarina of Time maps** that failed with "Not in the game files": whether they could be made depended on how long the path of your game file was. Any path works now, with either launcher.
- **Tears of the Kingdom in Russian:** 313 items were missing, and many Compendium entries, caves and other places had no name. If you use Russian, build the game files again in Settings to get them.

### ✅ Works with
| Game | Version checked |
|---|---|
| Breath of the Wild: **Savage Wind** | 0.7.1-beta.1 (nightly of Dec 17) |
| Tears of the Kingdom: **TOTK PC recomp** | 0.5.3, with game updates 1.2.1 and 1.4.3 |
| Ocarina of Time: **Longshot** | 4.2.0 (Recomp Launcher) and 4.3.1 (Longshot Launcher 2.3.0, portable, Linux) |

> [!NOTE]
> Tested on Linux with real game files. TOTK 1.2.1 and 1.4.3: the whole build, the text in all 14 languages, and cooking; for 1.2.1 also every screen. Longshot 4.3.1, installed and built by the official launcher in portable mode: found by search and from all three folders, its maps, its profile, and Play up to the game's own window. The Longshot 4.2.0 maps are the same as before. On a Windows 11 PC: every self-test, starting it for each game, and finding the Longshot Launcher's folders (portable and installed) with stand-in files. **Not tested:** TOTK game update 1.1.0 with real files, and a real Longshot built by the Longshot Launcher on Windows. If yours still has a problem, please say so in #10 or #11. Written by Claude through Claude Code and directed by devall96. [Report a problem](https://github.com/devall96/SlateCompanion/issues).
