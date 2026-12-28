using Avalonia;
using Avalonia.Media;
using SlateCompanion.Totk;
using SlateCompanion.UI.Views;

namespace SlateCompanion.UI;

/// <summary>
/// One game of the switch at the top of the window: its names, the runes of its rail, its look (a map of the
/// Sheikah palette and a background), its checklist, its screens and where its own settings keep what was last open.
/// Everything that differs between the games is here, so the window, search and setup treat them all alike.
/// </summary>
public sealed class GameDef
{
    public required string Id { get; init; }
    /// <summary>"Breath of the Wild".</summary>
    public required string Name { get; init; }
    /// <summary>"BOTW", on the switch.</summary>
    public required string Short { get; init; }
    /// <summary>What the game is played with: "Savage Wind", "TOTK PC", "Longshot".</summary>
    public required string Port { get; init; }
    /// <summary>The top bar's title.</summary>
    public required Func<string> Brand { get; init; }
    /// <summary>The first start's line about it (what it needs).</summary>
    public required string SetupBlurb { get; init; }
    public required (string id, string label)[] Nav { get; init; }
    /// <summary>A colour of the Sheikah palette in this game's look.</summary>
    public required Func<Color, Color> Map { get; init; }
    public required Func<IChecks> Checks { get; init; }
    public required Func<string, ViewBase> Make { get; init; }
    public required Func<Dictionary<string, object?>> Samples { get; init; }
    public required Func<List<SearchHit>> Search { get; init; }
    public required Func<string> LastView { get; init; }
    public required Action<string> SetLastView { get; init; }
    /// <summary>Its files are set up (the setup screen isn't needed).</summary>
    public required Func<bool> Ready { get; init; }
    public required Func<Task> Refresh { get; init; }
    /// <summary>Raised (on the UI thread) when its progress or save changed.</summary>
    public required Action<Action> Subscribe { get; init; }
    public required Action<Action> Unsubscribe { get; init; }
    /// <summary>The status pill: its text, the dot's colour (a resource key) and the save's time (a change shows a toast).</summary>
    public required Func<(string text, string dot, DateTime? stamp)> Status { get; init; }
    /// <summary>The Play rune shows (Breath of the Wild: only when the launcher is turned on).</summary>
    public Func<bool> LauncherOn { get; init; } = () => true;
    /// <summary>The map keeps its live position while the window is in the background (Settings, Breath of the Wild).</summary>
    public Func<bool> LiveInBackground { get; init; } = () => false;
    /// <summary>The window's background; null: the Sheikah slate's hex lattice.</summary>
    public Action<DrawingContext, Rect>? Background { get; init; }
    /// <summary>What --play-check needs of its Play screen.</summary>
    public required PlayHooks Play { get; init; }
    /// <summary>The title bar's emblem; null: the Sheikah eye.</summary>
    public Func<double, Avalonia.Controls.Control>? Emblem { get; init; }
}

/// <summary>
/// --play-check's view of a Play screen: its title and copies list, the settings it changes (Clear Skies, its look and
/// the copy Play starts: read before, put back after) and, for a game checked its own way, that check.
/// </summary>
public sealed record PlayHooks(string Title, string Copies, Func<(bool cs, string? preset, string? chosen)> Get, Action<bool, string?> SetCs, Action<string?> Restore)
{
    /// <summary>A Play screen checked its own way (the general check is skipped).</summary>
    public Func<PlayCheckKit, Task>? Own { get; init; }
}

/// <summary>What a Play screen's own check gets from --play-check: reports, a look at the screen, its buttons and pictures.</summary>
public sealed record PlayCheckKit(Action<string, bool> Report, Func<string, bool> Shows, Func<string, Avalonia.Controls.Button?> Btn,
    Action<string> Press, Func<Task> Reopen, Action<string> Shot, Func<IEnumerable<Avalonia.Controls.Control>> All);

/// <summary>The games Slate Companion knows, in the order of the switch.</summary>
public static class Games
{
    public static readonly GameDef Botw = new()
    {
        Id = "botw", Name = "Breath of the Wild", Short = "BOTW", Port = "Savage Wind", Brand = () => "SLATE COMPANION",
        SetupBlurb = "Played with Savage Wind. Needs your Savage Wind folder (or an extracted romfs of the game).",
        Nav =
        [
            ("home", "Adventure log"), ("launch", "Play Savage Wind"), ("map", "Map"), ("quests", "Quests & walkthrough"), ("shrines", "Shrines"),
            ("koroks", "Korok seeds"), ("cooking", "Cooking"), ("compendium", "Hyrule Compendium"), ("armor", "Armor & upgrades"),
            ("saves", "Save files"), ("guides", "Guides & tips"), ("zeldadungeon", "Zelda Dungeon"),
        ],
        Map = c => c,
        Checks = () => App.Progress,
        Make = id => id switch
        {
            "map" => new MapScreen(),
            "launch" => new LaunchView(),
            "saves" => new SavesView(),
            "quests" => new QuestsView(),
            "shrines" => new ShrinesView(),
            "koroks" => new KoroksView(),
            "cooking" => new CookingView(),
            "compendium" => new CompendiumView(),
            "armor" => new ArmorView(),
            "guides" => new GuidesView(),
            "zeldadungeon" => new ZeldaDungeonView(),
            "settings" => new SettingsView(),
            _ => new HomeView(),
        },
        Samples = () => new Dictionary<string, object?>
        {
            // T06 is the race Korok with the longest route, so its gold line shows clearly in map.png.
            ["map"] = Program.Demo ? "T06" : "Memory_Demo126_0", ["quests"] = ("walkthrough", "vah-medoh"), ["shrines"] = App.Data.Markers.First(m => m.Type == "shrine").Id,
            ["cooking"] = ("ingredient", "Item_Fruit_A"), ["compendium"] = App.Data.Compendium.FirstOrDefault(c => c.Name.Contains("bear"))?.Id,
            ["armor"] = App.Data.Armor.Armor.FirstOrDefault(a => a.Name.Contains("Hylian Hood"))?.Id,
            ["mapQuest"] = App.Data.QuestPins.FirstOrDefault()?.Id, ["mapBoss"] = App.Data.BossPins.FirstOrDefault()?.Id,
        },
        Search = SearchOverlay.BotwIndex,
        LastView = () => App.Progress.Settings.LastView,
        SetLastView = id => { if (App.Progress.Settings.LastView != id) App.Progress.SaveSettings(s => s.LastView = id); },
        Ready = () => App.MapBuilder.Complete,
        Refresh = () => App.Progress.RefreshAsync(),
        Subscribe = a => App.Progress.Changed += a,
        Unsubscribe = a => App.Progress.Changed -= a,
        Status = () =>
        {
            var p = App.Progress;
            if (p.Error != null) return (L10n.T("Save unreadable: " + p.Error), "Orange", null);
            if (!p.Linked) return (L10n.T("No save linked — add one"), "Faint", null);
            string where = p.Source?.Label.Replace(" (in use)", "") ?? "";
            return (L10n.Chinese ? $"{where} · 存档 {p.Slot} · 保存于 {Ui.Ago(p.Modified)}" : $"{where} · slot {p.Slot} · saved {Ui.Ago(p.Modified)}", "Glow", p.Modified);
        },
        Play = new("SAVAGE WIND", "YOUR COPIES OF SAVAGE WIND",
            () => (App.Progress.Settings.UseClearSkies, App.Progress.Settings.ClearSkiesPreset, App.Progress.Settings.GameProgram),
            (cs, preset) => App.Progress.SaveSettings(x => { x.UseClearSkies = cs; x.ClearSkiesPreset = preset; }),
            chosen => App.Progress.SaveSettings(x => { x.HiddenInstalls.Clear(); x.GameProgram = chosen; })),
        LauncherOn = () => App.Progress.Settings.UseLauncher,
        LiveInBackground = () => App.Progress.Settings.LiveInBackground,
    };

    public static readonly GameDef Totk = new()
    {
        Id = "totk", Name = "Tears of the Kingdom", Short = "TOTK", Port = "TOTK PC", Brand = () => "SLATE COMPANION · PURAH PAD",
        SetupBlurb = "Played with the TOTK PC port. Needs its install folder (the one with totk-install.json and romfs).",
        Nav =
        [
            ("home", "Adventure log"), ("launch", "Play Tears of the Kingdom"), ("map", "Map"), ("quests", "Quests & adventure log"), ("shrines", "Shrines & lightroots"),
            ("koroks", "Korok seeds"), ("cooking", "Cooking"), ("compendium", "Hyrule Compendium"), ("armor", "Armor & upgrades"),
            ("saves", "Save files"), ("guides", "Guides & tips"), ("zeldadungeon", "Zelda Dungeon"),
        ],
        Map = Look.Zonai,
        Checks = () => App.Totk,
        Make = TotkViews.TotkScreens.Make,
        Samples = TotkViews.TotkScreens.Samples,
        Search = TotkViews.TotkScreens.SearchIndex,
        LastView = () => App.Totk.Settings.LastView,
        SetLastView = id => { if (App.Totk.Settings.LastView != id) App.Totk.SaveSettings(s => s.LastView = id); },
        Ready = () => App.Totk.Ready && App.Totk.Settings.InstallFolder != null,
        Refresh = () => App.Totk.RefreshAsync(),
        Subscribe = a => App.Totk.Changed += a,
        Unsubscribe = a => App.Totk.Changed -= a,
        Status = () =>
        {
            var t = App.Totk;
            if (t.Error != null) return (L10n.T("Save unreadable: " + t.Error), "Orange", null);
            if (!t.Linked) return (L10n.T(t.Settings.InstallFolder == null ? "No game linked — set it up" : "No save found yet"), "Faint", null);
            return (L10n.Chinese ? $"王国之泪 · {L10n.Slot(t.Slot?.Name)} · 保存于 {Ui.Ago(t.Modified)}" : $"TOTK · {t.Slot?.Name.Replace("slot_", "slot ")} · saved {Ui.Ago(t.Modified)}", "Glow", t.Modified);
        },
        Play = new("TEARS OF THE KINGDOM", "YOUR COPIES OF TEARS OF THE KINGDOM",
            () => (App.Totk.Settings.UseClearSkies, App.Totk.Settings.ClearSkiesPreset, App.Totk.Settings.InstallFolder),
            (cs, preset) => App.Totk.SaveSettings(x => { x.UseClearSkies = cs; x.ClearSkiesPreset = preset; }),
            chosen => App.Totk.SaveSettings(x => { x.HiddenInstalls.Clear(); x.InstallFolder = chosen; })),
        Background = HexBackground.Zonai,
        Emblem = Ui.ZonaiEmblem,
    };

    public static readonly GameDef Longshot = new()
    {
        Id = "longshot", Name = "Ocarina of Time", Short = "OOT", Port = "Longshot",
        Brand = () => "SLATE COMPANION · " + LongshotViews.LongshotLook.Name.ToUpperInvariant(),
        SetupBlurb = "Played with Longshot. Needs the folder Recomp Launcher or the Longshot Launcher keeps it in; your progress is ticked by hand.",
        Nav =
        [
            ("home", "Adventure log"), ("launch", "Play Ocarina of Time"), ("map", "Map"), ("koroks", "Skulltulas, hearts & more"), ("shrines", "Dungeons & songs"),
            ("armor", "Items & equipment"), ("quests", "Side quests"), ("saves", "Save files"), ("zeldadungeon", "Zelda Dungeon"),
        ],
        Map = LongshotViews.LongshotLook.Map,
        Checks = () => App.Longshot,
        Make = LongshotViews.LongshotScreens.Make,
        Samples = LongshotViews.LongshotScreens.Samples,
        Search = LongshotViews.LongshotScreens.SearchIndex,
        LastView = () => App.Longshot.Settings.LastView,
        SetLastView = id => { if (App.Longshot.Settings.LastView != id) App.Longshot.SaveSettings(s => s.LastView = id); },
        Ready = () => App.Longshot.Ready,
        Refresh = () => App.Longshot.RefreshAsync(),
        Subscribe = a => App.Longshot.Changed += a,
        Unsubscribe = a => App.Longshot.Changed -= a,
        Status = () =>
        {
            var l = App.Longshot;
            if (l.Install == null) return (L10n.T("No game linked — set it up"), "Faint", null);
            if (l.Newest is not { } n) return (L10n.T("No save found yet"), "Faint", null);
            return (L10n.Chinese ? $"时之笛 · {L10n.OotSlot(n.Name)} · 保存于 {Ui.Ago(n.Modified)}" : $"OOT · {n.Label} · saved {Ui.Ago(n.Modified)}", "Glow", n.Modified);
        },
        Play = new("OCARINA OF TIME", "YOUR COPIES OF LONGSHOT",
            () => (App.Longshot.Settings.UseClearSkies, App.Longshot.Settings.ClearSkiesPreset, App.Longshot.Settings.InstallFolder),
            (cs, preset) => App.Longshot.SaveSettings(x => { x.UseClearSkies = cs; x.ClearSkiesPreset = preset; }),
            chosen => App.Longshot.SaveSettings(x => { x.HiddenInstalls.Clear(); x.InstallFolder = chosen; }))
        { Own = LongshotViews.LongshotPlayCheck.Run },
        Background = LongshotViews.LongshotLook.Background,
        Emblem = LongshotViews.LongshotLook.Emblem,
    };

    public static readonly GameDef[] All = [Botw, Totk, Longshot];

    public static GameDef? Find(string? id) => All.FirstOrDefault(g => g.Id == id);
    public static GameDef Get(string? id) => Find(id) ?? Botw;
}
