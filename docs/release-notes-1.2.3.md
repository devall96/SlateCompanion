## Slate Companion 1.2.3: more Simplified Chinese

> [!TIP]
> ### ⬇️ Downloads: these are the only files you need
> Easiest: **[devall96.github.io/SlateCompanion](https://devall96.github.io/SlateCompanion/)** picks the right one for your PC.
>
> - **Windows:** [**SlateCompanion-win-Setup.exe**](https://github.com/devall96/SlateCompanion/releases/download/v1.2.3/SlateCompanion-win-Setup.exe) (installer, no admin needed)
> - **Windows, portable:** [**SlateCompanion-win-Portable.zip**](https://github.com/devall96/SlateCompanion/releases/download/v1.2.3/SlateCompanion-win-Portable.zip) (unzip anywhere and run; everything stays in that folder)
> - **Linux:** [**SlateCompanion.AppImage**](https://github.com/devall96/SlateCompanion/releases/download/v1.2.3/SlateCompanion.AppImage) (make it executable, then run it)
>
> **Windows may warn you** ("Windows protected your PC", SmartScreen), because the download isn't signed. Choose **More info**, then **Run anyway**. If Smart App Control is on, Windows can block it without that choice.
>
> Already on 1.2.2 or older? Slate Companion offers this update when it opens.
>
> Everything else under *Assets* (`.nupkg`, `.json`, `RELEASES`) is read by the built-in updater: you can ignore it.

**This update is for players who use Slate Companion in Simplified Chinese (简体中文).** Nothing changes if you use it in English. Thanks to [@FelixirDesign](https://github.com/FelixirDesign), who translated it and wrote the part that reads the Chinese names.

To switch: **Settings → Interface language → 简体中文**, then start Slate Companion again. [中文说明](https://github.com/devall96/SlateCompanion/blob/main/README.zh-CN.md)

### ✨ New in Simplified Chinese
- **538 more texts of the app itself**, in all three games: the map layers, Play, Settings, and everything under Save files, with its questions and warnings.
- **Tears of the Kingdom:** names, quest steps, descriptions and loading tips come from the Chinese text in your own game files. If you picked a text language other than English in its settings, that one stays.
- **Ocarina of Time:** many names of places, people and items do too.
- Search finds things by their Chinese and their English name.

The names are read on your PC, from your own copy. If your game has no Chinese text, the English stays.

### Known gaps in Chinese
- Ocarina of Time: the place names on the overview map, and a good part of the checklists, are still in English. A name that could mean two things in the game stays in English too.
- Breath of the Wild: descriptions of armor, dishes and Compendium entries are still in English.
- With Chinese on and Tears of the Kingdom set up, the window opens a little later (about 0.4 seconds on our test PC), because the game's text is read first.
- The new Chinese texts haven't been checked by a second Chinese speaker yet. If something reads wrong, please [tell us](https://github.com/devall96/SlateCompanion/issues).

### ✅ Works with
The same versions as [1.2.2](https://github.com/devall96/SlateCompanion/releases/tag/v1.2.2).

> [!NOTE]
> **How this was tested**
>
> On Linux (Ubuntu 26.04), with the real game files of all three games and copies of real saves:
> - Every screen of the app in Chinese, also in a small window.
> - In English, every screen looks exactly as in 1.2.2, compared pixel by pixel.
> - With Chinese on, saves were backed up, copied, deleted and restored through the app's own buttons. Afterwards every file was the same as before.
>
> **Not tested:** Windows with this version; a Steam Deck; the games themselves, which this update doesn't touch.
>
> Written by Claude through Claude Code and directed by devall96. [Report a problem](https://github.com/devall96/SlateCompanion/issues).
