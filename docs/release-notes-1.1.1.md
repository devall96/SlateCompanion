## Slate Companion 1.1.1: checked with the newest Longshot, TOTK PC recomp and Savage Wind

> [!TIP]
> ### ⬇️ Downloads: these are the only files you need
> Easiest: **[devall96.github.io/SlateCompanion](https://devall96.github.io/SlateCompanion/)** picks the right one for your PC.
>
> - **Windows:** [**SlateCompanion-win-Setup.exe**](https://github.com/devall96/SlateCompanion/releases/download/v1.1.1/SlateCompanion-win-Setup.exe) (installer, no admin needed)
> - **Linux:** [**SlateCompanion.AppImage**](https://github.com/devall96/SlateCompanion/releases/download/v1.1.1/SlateCompanion.AppImage) (make it executable, then run it)
>
> Already on 1.1.0 or older? Slate Companion offers this update when it opens.
>
> Everything else under *Assets* (`.nupkg`, `.json`, `RELEASES`) is read by the built-in updater: you can ignore it.

**A small update so you can rely on Slate Companion with the games' newest versions. Each of the three games was updated and checked, and Slate Companion's own checks got stricter.**

### ✅ Works with the newest versions
Checked with real game files and saves on the newest version of each game:

| Game | Version checked |
|---|---|
| Breath of the Wild: **Savage Wind** | 0.7.1-beta.1 (nightly of Dec 17) |
| Tears of the Kingdom: **TOTK PC recomp** | 0.5.3 |
| Ocarina of Time: **Longshot** | 4.2.0 |

- **Breath of the Wild:** the map built from Savage Wind's files (52 s) and every screen, with real saves.
- **Tears of the Kingdom:** the map built from the 0.5.3 install (sky, surface and depths, about 3 minutes), and all six save slots read.
- **Ocarina of Time:** all 115 maps and 1319 markers built from Longshot 4.2.0, and the Longshot checks passed against a real profile.

### 🛠️ Changed
- **Ocarina of Time, Play:** the note about Clear Skies now says what's true. Longshot doesn't need Clear Skies: it has the twenty Clarity looks and HDR built in, so you pick a look in Longshot's own graphics menu. (It used to say Clear Skies support was coming.)
- **Tears of the Kingdom textures:** the decoder for the game's compressed textures reuses its working memory instead of taking more for each block. It's safer with very large images.
- **Reporting a problem** on GitHub now opens a short form: which game and its version, your system, and Slate Companion's log (Settings › Open logs folder).

### 🧪 For dependability
- Slate Companion's built-in checks now report a failure in a way scripts and GitHub can see, and a mistyped option is refused instead of being read as a folder.
- Tears of the Kingdom's Play screen is now checked on GitHub's test machines with a stand-in install, like Ocarina of Time's.
- Every change to Slate Companion is now built and tested on Windows and Linux automatically.

> [!NOTE]
> Tested on Linux (KDE Plasma 6) with the three games' newest versions and real saves: the self-tests (TOTK 44 checks with the real game, Ocarina of Time 91 with a real profile, cooking 24) and every Play screen worked through its own buttons. GitHub's Windows machine builds it, runs the self-tests and the Play screens, and installs and updates the release. Written by Claude through Claude Code and directed by devall96. [Report a problem](https://github.com/devall96/SlateCompanion/issues).
