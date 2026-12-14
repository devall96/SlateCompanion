## Slate Companion 1.1.0: Ocarina of Time (Longshot), and the game's own map icons are back 🎉

> [!TIP]
> ### ⬇️ Downloads: these are the only files you need
> Easiest: **[devall96.github.io/SlateCompanion](https://devall96.github.io/SlateCompanion/)** picks the right one for your PC.
>
> - **Windows:** [**SlateCompanion-win-Setup.exe**](https://github.com/devall96/SlateCompanion/releases/download/v1.1.0/SlateCompanion-win-Setup.exe) (installer, no admin needed)
> - **Linux:** [**SlateCompanion.AppImage**](https://github.com/devall96/SlateCompanion/releases/download/v1.1.0/SlateCompanion.AppImage) (make it executable, then run it)
>
> Already on 1.0 or older? Slate Companion offers this update when it opens.
>
> Everything else under *Assets* (`.nupkg`, `.json`, `RELEASES`) is read by the built-in updater: you can ignore it.

**Slate Companion now has a third game: *Ocarina of Time*, played with **Longshot****, the PC port of the Switch 2 Remake. The switch at the top of the window now reads **BOTW · TOTK · OOT**. And the **game's own map icons are back** on the Breath of the Wild and Tears of the Kingdom maps.

### 🗺️ The game's own map icons, back on both maps
1.0 swapped the map icons for drawn ones, and that was confusing: they no longer looked like the game's. **Thank you to the player on Reddit who reported it** (on the TOTK PC recomp 0.5.3-rc1). They're back, read from your own game files:
- **Tears of the Kingdom**: the game's icons for shrines, lightroots, Skyview towers, Koroks, caves, wells, towns, stables, each kind of shop, each temple (its sage's own icon), Dragon Tears and your pins. If you built TOTK's files with 1.0, Slate Companion reads just the icons in the background the first time you open the map: a few seconds, no full rebuild.
- **Breath of the Wild**: the game's icons for shrines (and DLC shrines), towers, Korok seeds, each Divine Beast, towns, stables, Hyrule Castle, the Tech Labs, Hestu and your pins, at 1.0's sizes. Done things still turn blue.
- The same player also mentioned **problems with map tracking**. We'd love the details: what you expected to tick and what didn't (or what the map showed in the wrong place). Please [open an issue](https://github.com/devall96/SlateCompanion/issues) or reply on Reddit.

### ⏳ Ocarina of Time (Longshot)
- **First start, or Settings → Games**: tick *Ocarina of Time*. Slate Companion finds Longshot by itself (also when installed with Recomp Launcher), or you choose its folder (the one with `recomplauncher.json`).
- **Its own look, Timeworn**: deep indigo and clock gold, with the Ocarina of Time clock-face behind it.
- **The game's own maps, made from your copy** of Longshot in about 20 seconds, on your PC: the Hyrule world map with every place on it (and how much of each you've ticked), every area for young and adult Link, and **every dungeon floor by floor**, on the game's paper with the **game's own icons**. Variants the game has are there too: the Water Temple's water levels, and places that change later in the story.
- **Everything the game places, where the game places it**: Gold Skulltulas, Pieces of Heart, Heart Containers, Big Poes, Fairy Thoughts, magic bean soil, Great Fairy fountains, Deku Scrubs, chests (with the icon of what's in them), gossip stones, cows, silver rupees, scarecrow spots, people, shops and minigames, grottos and doors. Doors and exits take you to the map they lead to.
- **Checklists of everything in the Remake**: 368 things in four groups. *Skulltulas, hearts & more* (100 Gold Skulltulas, 36 Pieces of Heart, 8 Heart Containers, 23 Fairy Thoughts, 10 Big Poes, bean spots and the Skulltula rewards), *Dungeons & songs* (dungeons and bosses, the Spiritual Stones and Medallions, 13 songs), *Items & equipment* (items, equipment, upgrades, bottles) and *Side quests* (the story, minigames and side quests, both trading sequences, Great Fairies, Deku Scrubs). Each says where, and as young or adult Link; each has a **Zelda Dungeon** button, and ticking it on the map ticks it in the list.
- **Songs, Stones and Medallions use the pause menu's own icons**, and each boss's Heart Container the game's boss icon.
- **Play**: starts Longshot with your profile, as Recomp Launcher does, and explains in plain words when it can't (not built yet, failed to start, already running). **Your copies of Longshot** (pick, rename, open, remove from the list, add one), and **Graphics & HDR**: your profile's own settings, changed through Longshot's own settings tool while the game is closed.
- **Save files**: your six slots with their dates; **back up**, **restore**, **copy** a slot to another. Slots are copied whole, never changed, and nothing is written while Longshot runs.
- Search (Ctrl+K) and the **Zelda Dungeon** Ocarina of Time guide.

### ⚠️ Not there for Ocarina of Time (yet)
- **Your progress is ticked by hand.** Longshot's saves are the Remake's own format, which isn't known yet, so Slate Companion can't read them. Everything you tick is kept by Slate Companion.
- **No live position** on the map yet.
- **Clear Skies for Longshot is coming.** Longshot already has its own looks and HDR (Play shows them); until Clear Skies supports it, Play starts Longshot directly.
- A few things the game has no marker for (about ten, like the Poe Collector, Richard, the moat's scrub and the rolling Goron) are placed by hand, drawn as dashed pins.

> [!NOTE]
> Tested on Linux (KDE Plasma 6) with Longshot 4.1.0, the TOTK PC recomp, Savage Wind and real saves: every screen of all three games; Ocarina of Time's maps built from the game (115 maps, 1319 markers); the Longshot self-test (86 checks) and its Play screen worked through its own buttons against a stand-in for the game (49 checks); the TOTK save reader (26 checks); and the Breath of the Wild and TOTK screens drawn the same as 1.0 where nothing was meant to change. GitHub's Windows machine builds it, runs the self-tests and the Play screens, and installs and updates the release. **Longshot hasn't been tried on Windows with the real game yet**: if you try it, please [tell us how it went](https://github.com/devall96/SlateCompanion/issues). Written by Claude through Claude Code and directed by devall96.
