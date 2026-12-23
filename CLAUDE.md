# Notes for AI coding assistants

## Keep the games' own icons and art

Slate Companion's maps (Breath of the Wild / Savage Wind, Tears of the Kingdom, Ocarina of Time / Longshot)
show **each game's own icons and art**, read from the player's own game files when the app builds its data.
The app ships no game files. The icons the app draws itself (`UI/Icons.cs`) are only a fallback for when the
game's files aren't there (demo mode, CI).

- Never replace a game's original icons, pictures or UI art with drawn ones. If something is hard to read
  (too small, turns into a dot when zoomed out, wrong colour), fix the size, zoom behaviour or tint of the
  original art.
- A request to make icons "look nicer" or "work like the other map" is about size and behaviour. It is not
  permission to swap out the art. If a request could mean either, ask.
- If a game has no icon for something, use the closest icon the game does have. Drawing a new one needs the
  owner's yes.
- Show before/after screenshots of any visible change to the look before it ships, and name it in the
  release notes.

Why: 1.0.0 swapped the map icons for drawn ones. Players found that confusing, and 1.1.0 put the games' own
icons back (`Core/Totk/TotkBuilder.cs`, `UI/TotkViews/TkMap.cs`, `UI/Views/MapScreen.cs`,
`Core/Longshot/LongshotGameMaps.cs`, `UI/LongshotViews/LsMap.cs`).

## Every release updates the pages too
With every release, update in the same push: the version in the csproj, docs/release-notes-<version>.md, the top
banner in README.md, the callouts in docs/index.html (the GitHub Pages site), and any line naming the game versions
it works with. Search README.md and docs/index.html for the old version number before tagging.
Run `scripts/check.sh` on the exact commit first: it runs every automatic check and lists what it can't check.
