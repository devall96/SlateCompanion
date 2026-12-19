## Slate Companion 1.2: quest and boss pins, Simplified Chinese, portable mode and smooth map follow

> [!TIP]
> ### ⬇️ Downloads: these are the only files you need
> Easiest: **[devall96.github.io/SlateCompanion](https://devall96.github.io/SlateCompanion/)** picks the right one for your PC.
>
> - **Windows:** [**SlateCompanion-win-Setup.exe**](https://github.com/devall96/SlateCompanion/releases/download/v1.2.0/SlateCompanion-win-Setup.exe) (installer, no admin needed)
> - **Windows, portable:** [**SlateCompanion-win-Portable.zip**](https://github.com/devall96/SlateCompanion/releases/download/v1.2.0/SlateCompanion-win-Portable.zip) (unzip anywhere and run; everything stays in that folder)
> - **Linux:** [**SlateCompanion.AppImage**](https://github.com/devall96/SlateCompanion/releases/download/v1.2.0/SlateCompanion.AppImage) (make it executable, then run it)
>
> Already on 1.1.1 or older? Slate Companion offers this update when it opens.
>
> Everything else under *Assets* (`.nupkg`, `.json`, `RELEASES`) is read by the built-in updater: you can ignore it.

**What players asked for: two new map layers for Breath of the Wild, the app in Simplified Chinese, a portable version, and Link's marker gliding across the map instead of jumping.**

### 🗺️ Quest and field-boss pins on the Breath of the Wild map ([#6](https://github.com/devall96/SlateCompanion/pull/6), by [@Ninjune](https://github.com/Ninjune))
- **Quests:** 120 pins where each main, side and shrine quest is given (12 main, 74 side, 34 shrine). Your save ticks them off, and you can tick them by hand. A spot with several quests lists them all.
- **Field bosses:** 109 Lynels, Hinoxes, Stalnoxes, Taluses and Molduga. Each pin is red while the boss is alive and grey once your save says it's beaten, until the Blood Moon brings it back.
- **Shrines** show the shrine quest that opens them, with a **Find quest** button.
- **The game's own icons:** quests use the game's quest marker, and bosses use its map stamps (the bow for Lynels, ore for Taluses and the skull for the rest), read from your Savage Wind files like every other icon on the map. Pins on almost the same spot sit side by side instead of hiding each other.

<p align="center"><img src="https://raw.githubusercontent.com/devall96/SlateCompanion/main/docs/images/map-quests.png" alt="Quest pins around Kakariko Village, with Impa's three quests listed" width="900"></p>
<p align="center"><img src="https://raw.githubusercontent.com/devall96/SlateCompanion/main/docs/images/map-markers-before-after.png" alt="The same map view in 1.1.1 and 1.2" width="900"></p>

### 🇨🇳 Simplified Chinese ([#7](https://github.com/devall96/SlateCompanion/pull/7), by [@202704948-design](https://github.com/202704948-design))
- Settings › **Interface language** › 简体中文, then restart. English stays the default.
- The app's own menus, guides and shrine solutions are translated. Place, quest, item and monster names come from **your own game's Chinese text**, so they match the game; anything without an exact match, and anything new, shows in English. [README in Chinese](https://github.com/devall96/SlateCompanion/blob/main/README.zh-CN.md)

<p align="center"><img src="https://raw.githubusercontent.com/devall96/SlateCompanion/main/docs/images/zh-cn-map.png" alt="The map in Simplified Chinese" width="900"></p>

### 💼 Portable mode ([#8](https://github.com/devall96/SlateCompanion/issues/8))
- The new **portable zip** keeps all of Slate Companion's data (settings, ticks, pins, the map built from your game, logs) in a `data` folder inside it, and nothing in AppData. Move, copy or back up the whole folder. Updates keep your data.
- Any copy becomes portable with an empty `portable.txt` beside the program. On Linux, a `portable.txt` beside the AppImage keeps the data in `SlateCompanion-data` there.

### 🧭 Smooth map follow ([#9](https://github.com/devall96/SlateCompanion/issues/9))
- Link's live marker, and the map when **Follow Link** is on, now glides between Savage Wind's position updates instead of jumping. Warps, shrines and loading screens still jump straight to the new spot.
- On by default. Switch it off in Settings › Saves & settings.

### ✅ Works with
| Game | Version checked |
|---|---|
| Breath of the Wild: **Savage Wind** | 0.7.1-beta.1 (nightly of Dec 17) |
| Tears of the Kingdom: **TOTK PC recomp** | 0.5.3 |
| Ocarina of Time: **Longshot** | 4.2.0 |

> [!NOTE]
> Tested on Linux (KDE Plasma 6) with real Savage Wind game files: the self-tests (TOTK 26, Ocarina of Time 86, cooking 24), every Play screen and the Zelda Dungeon tab through their own buttons, the new map layers in English and Chinese, portable mode in the release's zip layout, and the glide with a stand-in Savage Wind. GitHub's Windows machine builds it, runs the self-tests, and installs, updates and unzips the release. Thanks to Ninjune and 202704948-design for their pull requests. Written by Claude through Claude Code and directed by devall96. [Report a problem](https://github.com/devall96/SlateCompanion/issues).
