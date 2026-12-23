## Slate Companion 1.2.1: fixes for TOTK's older game updates and the Longshot Launcher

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

**Two fixes for problems players reported.**

### 🛠️ Fixed
- **Tears of the Kingdom with an older game update** ([#11](https://github.com/devall96/SlateCompanion/issues/11)): with game update 1.2.1, building the map stopped with "Not in the game files: Mals/USen.Product.142.sarc.zs". The game numbers some of its files differently in each update, and Slate Companion only knew the numbers of 1.4.3. It now uses the numbers your copy has.
- **Ocarina of Time with the official Longshot Launcher** ([#10](https://github.com/devall96/SlateCompanion/issues/10)): Slate Companion only recognised a Longshot installed with Recomp Launcher. It now also works with the Longshot Launcher, portable or installed. If it isn't found by itself, choose the launcher's folder, the version folder with `Longshot.exe`, or the built game's folder. It uses the profile you last played with in the launcher, or its start-up profile if you set one; pick another in Settings.

Nothing changes for TOTK 1.4.3 or for a Longshot from Recomp Launcher.

### ✅ Works with
| Game | Version checked |
|---|---|
| Breath of the Wild: **Savage Wind** | 0.7.1-beta.1 (nightly of Dec 17) |
| Tears of the Kingdom: **TOTK PC recomp** | 0.5.3, with game update 1.4.3 |
| Ocarina of Time: **Longshot** | 4.2.0 |

> [!NOTE]
> Tested on Linux with a real TOTK 1.4.3 and a real Longshot 4.2.0 from Recomp Launcher: both build exactly the same maps, lists and pictures as in 1.2.0. **Not tested with real game files of TOTK 1.1.0 or 1.2.1, or with a real Longshot Launcher install on Windows:** those were checked with made-up stand-ins that follow the TOTK PC recomp's and the launcher's own source code and documentation. If yours still has a problem, please say so in #10 or #11. Written by Claude through Claude Code and directed by devall96. [Report a problem](https://github.com/devall96/SlateCompanion/issues).
