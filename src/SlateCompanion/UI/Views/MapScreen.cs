using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace SlateCompanion.UI.Views;

public sealed record Pin(double X, double Z, string Label);

/// <summary>
/// The map: the in-game map and icons, built from the player's own game files. Done things turn blue (or hide) as the save says; Link's live position comes from Savage Wind while this
/// screen is open and the window isn't minimized.
/// </summary>
public sealed class MapScreen : ViewBase
{
    static readonly (string id, string label, string color, string[] types)[] Layers =
    [
        ("shrine", "Shrines", "#FF9A3C", ["shrine"]), ("shrine_dlc", "DLC shrines", "#FFB36B", ["shrine_dlc"]),
        ("korok", "Korok seeds", "#FFD45E", []), ("tower", "Towers", "#39C6FF", ["tower"]),
        ("divine_beast", "Divine Beasts", "#FF6BB0", ["divine_beast"]), ("memory", "Memory spots", "#F7D77A", ["memory"]),
        ("great_fairy", "Great Fairies", "#F59CFF", ["great_fairy"]),
        ("quests", "Quests", "#8CE99A", []), ("bosses", "Field bosses", "#FF7A7A", []),
        ("places", "Towns, stables & landmarks", "#C9D8DE", ["village", "stable", "castle", "lab", "landmark", "hestu"]),
        ("pins", "My pins", "#FFFFFF", []),
    ];
    static readonly Dictionary<string, string> GameIcon = new()
    {
        ["shrine"] = "Nt_MapDungeonNewL_03", ["shrine_dlc"] = "Sd_MapDungeonNewLDLC_03", ["tower"] = "Nt_MapTowerNewL_03",
        ["korok"] = "Nt_MapIconKologL", ["castle"] = "Nt_MapCastleL_00", ["stable"] = "Nt_MapHatagoL_00", ["village"] = "Nt_MapCityIcon_00",
        ["lab"] = "Nt_MapReserchCenterL_00", ["hestu"] = "Nt_StampIconLeafL_00", ["pin"] = "Nt_MapPinNewFL_00", ["player"] = "Nt_MapPlayerIconNew_00",
    };
    static readonly HashSet<string> Boxed = ["castle", "stable", "village", "lab"];
    // Each Divine Beast's own icon (Nt_IconSinJuNewMapL_00..03: Rudania, Ruta, Medoh, Naboris).
    static readonly Dictionary<string, string> BeastIcon = new()
    {
        ["RemainsFire"] = "Nt_IconSinJuNewMapL_00", ["RemainsWater"] = "Nt_IconSinJuNewMapL_01",
        ["RemainsWind"] = "Nt_IconSinJuNewMapL_02", ["RemainsElectric"] = "Nt_IconSinJuNewMapL_03",
    };
    // The game has no verified map icon for these, so they get one of the app's line glyphs: a Sheikah Slate camera
    // for the memory photos, a sparkle for the Great Fairy fountains, a scroll for quests and a horned skull for
    // field bosses. Drawn glyphs also render under --demo, unlike the game textures below.
    static readonly Dictionary<string, string> DrawnIcon = new()
    {
        ["memory"] = Ui.Glyphs["compendium"],
        ["great_fairy"] = "M16 4Q17.6 14.4 28 16Q17.6 17.6 16 28Q14.4 17.6 4 16Q14.4 14.4 16 4z M25 4v5M22.5 6.5h5M7 23v4M5 25h4",
        ["quests"] = Ui.Glyphs["quests"],
        ["bosses"] = "M8 7 4 2M24 7l4-5M16 6c-7 0-9 5-9 10 0 4 3 6 3 9h12c0-3 3-5 3-9 0-5-2-10-9-10z M11 15h3M18 15h3 M13 21v4M19 21v4",
        ["boss_lynel"] = "M12 3C24 9 24 23 12 29 M12 3L12 29 M4 16H26 M21 12l5 4-5 4",  // bow and arrow
        ["boss_hinox"] = "M16 4c-7 0-11 5-11 11 0 4 2 6 5 8v4h12v-4c3-2 5-4 5-8 0-6-4-11-11-11z M10 15h4v3h-4z M18 15h4v3h-4z M13 23v3M16 23v3M19 23v3",  // skull
        ["boss_talus"] = "M6 24 4 16 9 8 19 6 27 12 28 22 22 27 10 27z M9 8l6 8 4-10 M15 16l-3 11 M15 16l13-4",  // rock
    };
    // Names verified against the game's __Combined.bntx dump; try each variant in order and use the first the player's build has.
    // The game has no bow stamp (only Nt_PauseIconBow_* / Nt_BowPointer_*), so Lynel uses its pause-menu bow icon;
    // if that texture is missing the drawn bow below remains the fallback.
    static readonly Dictionary<string, string[]> BossStamp = new()
    {
        ["Lynel"] = ["Nt_PauseIconBow_00", "Nt_PauseIconBow3_00", "Nt_PauseIconBow5_00"],
        ["Hinox"] = ["Nt_StampIconDokuroL_00", "Nt_StampIconDokuro_00", "Nt_StampIconDokuroShL_00", "Nt_StampIconDokuroSh_00"],
        ["Talus"] = ["Nt_StampIconStoneL_00", "Nt_StampIconStone_00", "Nt_StampIconStoneShL_00", "Nt_StampIconStoneSh_00"],
    };
    static readonly Color Beast = Color.Parse("#FF6BB0"), Memory = Color.Parse("#F7D77A"), Fairy = Color.Parse("#F59CFF");
    static readonly Color Todo = Color.Parse("#FF9A3C"), DoneC = Color.Parse("#4FD2FF"), Gold = Color.Parse("#FFD45E"), Grey = Color.Parse("#7C8A7A");
    static readonly Color Quest = Color.Parse("#8CE99A"), Boss = Color.Parse("#FF7A7A");
    const double KorokIconZoom = 6, QuestIconZoom = 5, BossIconZoom = 4.5;
    // The app's line glyphs fill their 64-pixel canvas while the game's stamp textures have a lot of transparent
    // padding: at the same Size a drawn quest pin looks much bigger and bolder than the stamps around it. Shrink the
    // drawn pins and give them a thinner stroke/edge so they sit on the map like the game's own icons.
    const double PinIconSize = 16;
    const double BossIconSize = 22;  // the Hinox/Talus stamp tier; the Lynel texture and its drawn fallback match it
    const float PinStroke = 2.6f, PinOutline = 4.0f;

    readonly MapCanvas canvas = new();
    readonly TextBlock coords = Ui.Text("—", "faint mono");
    readonly TextBlock clock = Ui.Text("", "mono");
    Border clockBox = null!;
    readonly StackPanel layerList = new() { Spacing = 2 };
    readonly StackPanel details = new() { Spacing = 6 };
    readonly TextBlock liveInfo = Ui.Text("Live position: waiting for Savage Wind", "muted small");
    readonly TextBlock savedInfo = Ui.Text("No save position yet.", "muted small");
    readonly CheckBox follow = new() { Content = "Follow Link" };
    readonly CheckBox hideDone = new() { Content = "Hide what's done" };
    readonly CheckBox viewCone = new() { Content = "Show where the camera looks" };
    readonly CheckBox dayNight = new() { Content = "Day and night on the map" };
    readonly Dictionary<string, List<MapItem>> byLayer = [];
    Dictionary<string, ShrineGuide> shrineGuides = [];
    Dictionary<string, QuestPin> shrineQuestPins = [];
    // The id is kept here, not on RaceLine, so MapCanvas stays a dumb view. Rebuilt into canvas.RaceLines on each restyle.
    readonly List<(string id, RaceLine line)> raceLines = [];
    List<Pin> pins = [];
    DispatcherTimer? liveTimer;
    bool useGame, initialView, polling, benchStarted;
    MapItem? selected;
    Border detailsPanel = null!;

    protected override Control Build()
    {
        // Shrine guides and shrine-quest pins have no id-level link, so join them by normalized display name once
        // here rather than on every Select (which re-runs on progress changes).
        shrineGuides = App.Data.ShrineGuides.Shrines.GroupBy(g => Ui.Norm(g.Name)).ToDictionary(g => g.Key, g => g.First());
        shrineQuestPins = App.Data.QuestPins.Where(p => p.Group == "shrineQuests").GroupBy(p => Ui.Norm(p.Name)).ToDictionary(g => g.Key, g => g.First());
        canvas.ItemClicked += Select;
        canvas.RightClicked += NewPin;
        canvas.PointerAt += (x, z) => coords.Text = $"x {x:0} · z {z:0}";

        var zoomIn = Ui.Button("+", () => canvas.ZoomBy(0.5), "small");
        var zoomOut = Ui.Button("−", () => canvas.ZoomBy(-0.5), "small");
        var zoomBox = Ui.Stack(4, zoomIn, zoomOut);
        zoomBox.Margin = new Thickness(12); zoomBox.HorizontalAlignment = HorizontalAlignment.Left; zoomBox.VerticalAlignment = VerticalAlignment.Top;
        var coordBox = new Border { Child = coords, Background = new SolidColorBrush(Color.Parse("#D9071116")), BorderBrush = Ui.Brush("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 4), Margin = new Thickness(12), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom };
        var mapArea = new Grid();
        mapArea.Children.Add(canvas);
        mapArea.Children.Add(zoomBox);
        mapArea.Children.Add(coordBox);
        // the game's time of day, while the live position is on
        clockBox = new Border { Child = clock, Background = new SolidColorBrush(Color.Parse("#D9071116")), BorderBrush = Ui.Brush("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 6), Margin = new Thickness(12), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, IsVisible = false };
        mapArea.Children.Add(clockBox);

        detailsPanel = Ui.Panel(details, "panel glow");
        detailsPanel.IsVisible = false;
        details.Children.CollectionChanged += (_, _) => detailsPanel.IsVisible = details.Children.Count > 0;
        hideDone.IsChecked = App.Progress.Settings.HideDone;
        hideDone.IsCheckedChanged += (_, _) => { App.Progress.SaveSettings(s => s.HideDone = hideDone.IsChecked == true); Restyle(); };
        follow.IsCheckedChanged += (_, _) => RestartLive();
        viewCone.IsChecked = canvas.ViewCone = App.Progress.Settings.MapViewCone;
        viewCone.IsCheckedChanged += (_, _) =>
        {
            canvas.ViewCone = viewCone.IsChecked == true;
            App.Progress.SaveSettings(s => s.MapViewCone = canvas.ViewCone);
            canvas.Redraw();
        };
        dayNight.IsChecked = App.Progress.Settings.MapDayNight;
        dayNight.IsCheckedChanged += (_, _) =>
        {
            App.Progress.SaveSettings(s => s.MapDayNight = dayNight.IsChecked == true);
            if (dayNight.IsChecked != true) { canvas.Hour = null; canvas.Redraw(); }  // back on: the next live update brings the hour
        };

        var side = Ui.Stack(14,
            Ui.Stack(8, Ui.Text("LAYERS", "h2"), layerList),
            hideDone,
            detailsPanel,
            Ui.Panel(Ui.Stack(6, Ui.Text("Position", "h3"), savedInfo, Ui.Button("Show save spot", () => { if (App.Progress.Position is { } p) canvas.SetView(p[0], p[2], Math.Max(canvas.Zoom, 6)); }, "small"), liveInfo, follow, viewCone, dayNight)),
            new Border { Classes = { "note" }, Child = Ui.Text("Right-click the map to drop your own pin. The map is © Nintendo.", "small muted") });
        var sideScroll = new ScrollViewer { Content = new Border { Padding = new Thickness(14), Child = side } };
        var sideBorder = new Border { Width = 300, Child = sideScroll, BorderBrush = Ui.Brush("Line"), BorderThickness = new Thickness(1, 0, 0, 0), Background = new SolidColorBrush(Color.Parse("#EB071116")) };

        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,300") };
        g.Children.Add(mapArea);
        Grid.SetColumn(sideBorder, 1);
        g.Children.Add(sideBorder);
        pins = App.Store.Get<List<Pin>>("pins") ?? [];
        Setup();
        return g;
    }

    /// <summary>Tiles, icons and items for the current map style.</summary>
    void Setup()
    {
        // The map always comes from the player's own game files (linked at first start).
        useGame = !Program.Demo;
        canvas.ShowGrid = Program.Demo;  // --demo: no map image, a plain grid of the map squares instead
        canvas.Source = new TileSource("game", (z, x, y) => useGame ? Path.Combine(App.MapBuilder.Folder, $"{z}", $"{x}", $"{y}.webp") : "", 3.0 / 256, 8, 1, 10);
        canvas.LiveArrow = useGame ? Icons.Tinted(GameIcon["player"], Colors.White) : null;

        canvas.Items.Clear();
        byLayer.Clear();
        foreach (var (id, _, _, _) in Layers) byLayer[id] = [];
        foreach (var m in App.Data.Markers)
        {
            var layer = Layers.FirstOrDefault(l => l.types.Contains(m.Type)).id;
            if (layer == null) continue;
            var it = new MapItem { X = m.X, Z = m.Z, Id = m.Id, Tag = m };
            byLayer[layer].Add(it); canvas.Items.Add(it);
        }
        foreach (var k in App.Data.Koroks)
        {
            // a dot when zoomed out, the game's icon when zoomed in
            var dot = new MapItem { X = k.X, Z = k.Z, Id = k.Id, Tag = k, Shape = MarkShape.Circle, Size = 8, MaxZoom = useGame ? KorokIconZoom - 0.01 : double.PositiveInfinity };
            byLayer["korok"].Add(dot); canvas.Items.Add(dot);
            if (useGame)
            {
                var icon = new MapItem { X = k.X, Z = k.Z, Id = k.Id, Tag = k, Shape = MarkShape.Icon, Size = 22, MinZoom = KorokIconZoom };
                byLayer["korok"].Add(icon); canvas.Items.Add(icon);
            }
        }
        // Drawn icons exist even under --demo, so both tiers are made in every mode: a dot below the threshold, the
        // drawn glyph at or above it. KeyOf/Style give the two tiers the same pin identity and colour.
        foreach (var q in App.Data.QuestPins)
        {
            var dot = new MapItem { X = q.X, Z = q.Z, Id = q.Id, Tag = q, Shape = MarkShape.Circle, Size = 8, MaxZoom = QuestIconZoom - 0.01 };
            byLayer["quests"].Add(dot); canvas.Items.Add(dot);
            var icon = new MapItem { X = q.X, Z = q.Z, Id = q.Id, Tag = q, Shape = MarkShape.Icon, Size = PinIconSize, MinZoom = QuestIconZoom };
            byLayer["quests"].Add(icon); canvas.Items.Add(icon);
        }
        foreach (var b in App.Data.BossPins)
        {
            var dot = new MapItem { X = b.X, Z = b.Z, Id = b.Id, Tag = b, Shape = MarkShape.Circle, Size = 8, MaxZoom = BossIconZoom - 0.01 };
            byLayer["bosses"].Add(dot); canvas.Items.Add(dot);
            var icon = new MapItem { X = b.X, Z = b.Z, Id = b.Id, Tag = b, Shape = MarkShape.Icon, Size = 22, MinZoom = BossIconZoom };
            byLayer["bosses"].Add(icon); canvas.Items.Add(icon);
        }
        canvas.RaceLines.Clear();
        raceLines.Clear();
        foreach (var s in App.Data.RaceSegments)
        {
            var line = new RaceLine(s.StartX, s.StartZ, s.EndX, s.EndZ, false);
            raceLines.Add((s.Id, line));
            canvas.RaceLines.Add(line);
        }
        DrawPins();
        Restyle();
        EnsureLynelIcon();
    }

    /// <summary>
    /// A build made before the Lynel pin switched to the game's bow icon has no bow PNG yet. Export just that icon
    /// from the player's game files in the background, then restyle so the pin changes without a full map rebuild.
    /// </summary>
    void EnsureLynelIcon()
    {
        if (Program.Demo || App.MapBuilder.State != "ready") return;
        var name = BossStamp["Lynel"][0];
        if (File.Exists(Path.Combine(Icons.Folder, name + ".png"))) return;
        var romfs = MapBuilder.FindRomfs(App.Progress.Settings.GameFilesFolder, App.Progress.Settings.SavageWindFolders);
        if (romfs == null) return;
        _ = Task.Run(() => MapBuilder.EnsureIcon(romfs, Icons.Folder, name))
            .ContinueWith(_ => Dispatcher.UIThread.Post(() => { Icons.Reset(); Restyle(); }), TaskScheduler.Default);
    }

    void DrawPins()
    {
        canvas.Items.RemoveAll(i => i.Tag is Pin);
        byLayer["pins"].Clear();
        foreach (var p in pins)
        {
            var it = new MapItem { X = p.X, Z = p.Z, Id = "pin", Tag = p, Size = 26 };
            if (useGame && Icons.Tinted(GameIcon["pin"], Color.Parse("#FF5D5D")) is { } b) { it.Shape = MarkShape.Icon; it.Icon = b; it.Outline = Icons.Outline(GameIcon["pin"]); }
            else { it.Shape = MarkShape.Circle; it.Fill = Brushes.White; it.Size = 14; }
            byLayer["pins"].Add(it); canvas.Items.Add(it);
        }
    }

    static string KeyOf(MapItem it) => it.Tag switch
    {
        Marker m when m.Flag != null => $"{GameData.KindOf(m.Type)}:{m.Id}",
        Korok k => $"korok:{k.Id}",
        QuestPin q => $"{q.Group}:{q.Id}",  // a key Progress already tracks from flags.json
        BossPin b => $"boss:{b.Id}",  // a save-backed revival flag: grey when killed, red when alive
        _ => "",
    };

    /// <summary>Colours and visibility from the progress; cheap enough to run on every save.</summary>
    void Restyle()
    {
        var off = App.Progress.Settings.MapLayersOff;
        bool hide = App.Progress.Settings.HideDone;
        foreach (var (layer, items) in byLayer)
            foreach (var it in items)
            {
                string key = KeyOf(it);
                bool done = key != "" && App.Progress.IsDone(key);
                it.Visible = !off.Contains(layer) && !(hide && done);
                Style(it, done);
            }
        // Race lines follow the Korok layer's checkbox and the same done state as their Korok pin.
        bool korokOn = !off.Contains("korok");
        canvas.RaceLines.Clear();
        foreach (var (id, line) in raceLines)
        {
            bool done = App.Progress.IsDone($"korok:{id}");
            if (!korokOn || (hide && done)) continue;
            canvas.RaceLines.Add(line with { Done = done });
        }
        if (App.Progress.Position is { } p)
            canvas.Saved = new MapItem { X = p[0], Z = p[2], Id = "saved", Shape = MarkShape.Ring, Size = 22, Fill = Ui.Brush("Orange") };
        savedInfo.Text = App.Progress.Position is { } q ? $"Saved at x {q[0]:0}, z {q[2]:0}" : "No save position yet.";
        DrawLayerList();
        canvas.Redraw();
    }

    void Style(MapItem it, bool done)
    {
        if (it.Tag is Korok)
        {
            if (it.Shape == MarkShape.Icon) { it.Icon = Icons.Tinted(GameIcon["korok"], done ? Grey : Gold); it.Outline = Icons.Outline(GameIcon["korok"]); }
            else it.Fill = new SolidColorBrush(done ? Grey : Gold, done ? 0.5 : 1);
            return;
        }
        if (it.Tag is QuestPin)
        {
            if (it.Shape == MarkShape.Icon)
            {
                var (icon, outline) = PinGlyph(DrawnIcon["quests"], done ? DoneC : Quest);
                it.Icon = icon; it.Outline = outline;
            }
            else it.Fill = new SolidColorBrush(done ? DoneC : Quest, done ? 0.7 : 1);
            return;
        }
        if (it.Tag is BossPin b)
        {
            // The revival flag is killed=true, alive=false and the game clears it at Blood Moon. Use the save alone,
            // never a manual tick, so the pin follows the current state on every save change. Only the icon tier
            // (no MaxZoom) gets a picture; checking the tier lets a texture exported later take over from a drawn one.
            var color = App.Progress.FromSave(KeyOf(it)) ? Grey : Boss;
            if (it.MaxZoom == double.PositiveInfinity)
            {
                if (BossStampIcon(b.Kind, color, out var outline) is { } texture)
                {
                    it.Icon = texture; it.Outline = outline;
                    // the pause-menu bow fills its texture like no stamp does: give just this one the stamp-tier size
                    // so a Lynel reads like the Hinox/Talus pins instead of towering over them
                    if (b.Kind == "Lynel") it.Size = BossIconSize;
                }
                else
                {
                    var (icon, edge) = PinGlyph(BossPath(b.Kind), color);
                    it.Icon = icon; it.Outline = edge;
                    it.Size = b.Kind == "Lynel" ? BossIconSize : PinIconSize;
                }
            }
            // the dot tier (and a failed icon) still needs a colour so a pin is never blank
            if (it.Icon != null) it.Shape = MarkShape.Icon;
            else { it.Shape = MarkShape.Circle; it.Fill = new SolidColorBrush(color); }
            return;
        }
        if (it.Tag is not Marker m) return;
        if (useGame && LayerIcon(m, done) is { } own)
        {
            it.Shape = MarkShape.Icon;
            it.Icon = own.icon; it.Outline = own.outline;
            it.Size = m.Type == "divine_beast" ? 34 : 24;
            if (it.Icon != null) return;
        }
        if (useGame && GameIcon.TryGetValue(m.Type, out var name))
        {
            it.Shape = MarkShape.Icon;
            it.Size = m.Type switch { "tower" => 32, "shrine" or "shrine_dlc" or "castle" => 30, "lab" => 26, "stable" => 24, _ => 22 };
            if (Boxed.Contains(m.Type)) { it.Icon = Icons.Plain(name); it.Outline = null; }
            else
            {
                var c = m.Type is "shrine" or "shrine_dlc" or "tower" ? (done ? DoneC : Todo) : Color.Parse("#E8F4F8");
                it.Icon = Icons.Tinted(name, c); it.Outline = Icons.Outline(name);
            }
            if (it.Icon != null) return;
        }
        it.Shape = m.Type is "shrine" or "shrine_dlc" ? MarkShape.Diamond : MarkShape.Circle;
        var layerColor = Layers.First(l => l.types.Contains(m.Type)).color;
        it.Fill = new SolidColorBrush(Color.Parse(done ? "#4FD2FF" : layerColor), done ? 0.55 : 1);
        it.Size = m.Type is "divine_beast" ? 20 : m.Type is "shrine" or "shrine_dlc" or "tower" or "great_fairy" ? 16 : 11;
    }

    /// <summary>A Divine Beast's own icon, or the drawn one for a memory spot or Great Fairy (null for the rest).</summary>
    static (Bitmap? icon, Bitmap? outline)? LayerIcon(Marker m, bool done)
    {
        if (m.Type == "divine_beast" && BeastIcon.TryGetValue(m.Id, out var beast))
            return (Icons.Tinted(beast, done ? DoneC : Beast), Icons.Outline(beast));
        if (DrawnIcon.TryGetValue(m.Type, out var path))
            return (Icons.Drawn(path, done ? DoneC : m.Type == "memory" ? Memory : Fairy), Icons.DrawnOutline(path));
        return null;
    }

    /// <summary>A drawn map pin, lighter than the app's UI glyphs so it matches the game's stamp icons.</summary>
    static (Bitmap? icon, Bitmap? outline) PinGlyph(string path, Color color) =>
        (Icons.Drawn(path, color, PinStroke), Icons.DrawnOutline(path, PinOutline));

    /// <summary>The first in-game stamp a boss kind has in the player's build, tinted for that pin; null when none is built.</summary>
    static Bitmap? BossStampIcon(string kind, Color color, out Bitmap? outline)
    {
        outline = null;
        if (!BossStamp.TryGetValue(kind, out var names)) return null;
        foreach (var name in names)
            if (Icons.Tinted(name, color) is { } icon) { outline = Icons.Outline(name); return icon; }
        return null;
    }

    /// <summary>The drawn glyph for a boss kind; Stalnox, Molduga and unknown kinds keep the generic skull.</summary>
    static string BossPath(string kind) => kind switch
    {
        "Lynel" => DrawnIcon["boss_lynel"],
        "Hinox" => DrawnIcon["boss_hinox"],
        "Talus" => DrawnIcon["boss_talus"],
        _ => DrawnIcon["bosses"],
    };

    /// <summary>The icon a layer's row shows: the same one the map draws for that layer (not yet done).</summary>
    Bitmap? RowIcon(string layer) => layer switch
    {
        "shrine" or "shrine_dlc" or "tower" => Icons.Tinted(GameIcon[layer], Todo),
        "korok" => Icons.Tinted(GameIcon["korok"], Gold),
        "divine_beast" => Icons.Tinted(BeastIcon["RemainsWater"], Beast),
        "memory" => Icons.Drawn(DrawnIcon["memory"], Memory),
        "great_fairy" => Icons.Drawn(DrawnIcon["great_fairy"], Fairy),
        "quests" => Icons.Drawn(DrawnIcon["quests"], Quest),
        "bosses" => BossStampIcon("Hinox", Boss, out _) ?? Icons.Drawn(DrawnIcon["boss_hinox"], Boss),  // the layer row has no pin context: show the skull boss
        "places" => Icons.Plain(GameIcon["village"]),
        "pins" => Icons.Tinted(GameIcon["pin"], Color.Parse("#FF5D5D")),
        _ => null,
    };

    void DrawLayerList()
    {
        layerList.Children.Clear();
        var off = App.Progress.Settings.MapLayersOff;
        foreach (var (id, label, color, _) in Layers)
        {
            // two-tier layers (Koroks, quests, bosses) add a dot and an icon for one pin: count the pin once
            var items = byLayer[id].Where(i => i.Shape != MarkShape.Icon || i.Tag is not (Korok or QuestPin or BossPin)).ToList();
            var tracked = items.Where(i => KeyOf(i) != "").ToList();
            string count = id == "pins" ? $"{pins.Count}" : tracked.Count > 0 ? $"{tracked.Count(i => App.Progress.IsDone(KeyOf(i)))}/{tracked.Count}" : $"{items.Count}";
            var cb = new CheckBox { IsChecked = !off.Contains(id) };
            cb.IsCheckedChanged += (_, _) =>
            {
                App.Progress.SaveSettings(s => { s.MapLayersOff.Remove(id); if (cb.IsChecked != true) s.MapLayersOff.Add(id); });
                Restyle();
            };
            // the map's own icon for the layer; a coloured dot only if the icons aren't there
            Control swatch = useGame && RowIcon(id) is { } icon
                ? new Image { Source = icon, Width = 18, Height = 18, Stretch = Stretch.Uniform, Margin = new Thickness(-4) }
                : new Border { Width = 11, Height = 11, CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Color.Parse(color)), BoxShadow = BoxShadows.Parse($"0 0 6 0 {color}") };
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,28,*,Auto") };
            g.Children.Add(cb);
            Grid.SetColumn(swatch, 1); if (swatch is Border) swatch.Margin = new Thickness(0, 0, 8, 0); swatch.VerticalAlignment = VerticalAlignment.Center; swatch.HorizontalAlignment = HorizontalAlignment.Center; g.Children.Add(swatch);
            var t = Ui.Text(label, "small"); t.Margin = new Thickness(6, 0, 0, 0); t.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(t, 2); g.Children.Add(t);
            var n = Ui.Text(count, "faint mono"); n.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(n, 3); g.Children.Add(n);
            layerList.Children.Add(g);
        }
    }

    void Select(MapItem it)
    {
        selected = it;
        details.Children.Clear();
        switch (it.Tag)
        {
            case Marker m:
                {
                    string key = KeyOf(it);
                    // memory spots: the photo from the Sheikah Slate album, and the memory's name
                    var memory = m.Type == "memory" ? App.Data.Flags.Memories.FirstOrDefault(x => x.Flag == m.Flag) : null;
                    if (m.Type == "memory" && m.Id.StartsWith("Memory_Demo") && int.TryParse(m.Id.AsSpan(11, 3), out var demo)
                        && Ui.Picture(Assets.Album(demo - 126, 264), 264) is { } photo) details.Children.Add(photo);
                    details.Children.Add(Ui.Text(memory?.Name ?? m.Name, "h3"));
                    string label = GameData.PlaceLabel(m.Type);
                    QuestPin? questPin = null;
                    if (m.Type is "shrine" or "shrine_dlc")
                    {
                        var guide = shrineGuides.GetValueOrDefault(Ui.Norm(m.Name));
                        if (guide?.Quest is { } quest)
                        {
                            label = $"{label} (Quest {quest})";
                            questPin = shrineQuestPins.GetValueOrDefault(Ui.Norm(quest));
                        }
                    }
                    details.Children.Add(Ui.Text(label, "muted small"));
                    if (m.Notes != null && m.Type != "memory") details.Children.Add(Ui.Text(m.Notes, "small"));  // (memory notes are internal ids)
                    details.Children.Add(Ui.Text($"x {m.X:0} · y {m.Y:0} · z {m.Z:0}", "faint mono"));
                    if (key != "") details.Children.Add(DoneControl(key));
                    if (m.Type is "shrine" or "shrine_dlc") details.Children.Add(Ui.Button("Open shrine guide", () => App.Main.Go("shrines", m.Id), "small"));
                    if (questPin != null) details.Children.Add(Ui.Button("Find quest", () => App.Main.Go("map", questPin.Id), "small"));
                    break;
                }
            case Korok k:
                details.Children.Add(Ui.Text($"Korok seed {k.Id}", "h3"));
                details.Children.Add(Ui.Text(k.Kind ?? "Korok seed", "muted small"));
                details.Children.Add(Ui.Text($"x {k.X:0} · y {k.Y:0} · z {k.Z:0}", "faint mono"));
                details.Children.Add(DoneControl($"korok:{k.Id}"));
                break;
            case QuestPin q:
                details.Children.Add(Ui.Text(q.Name, "h3"));
                details.Children.Add(Ui.Text($"Giver: {q.Giver}", "muted small"));
                details.Children.Add(Ui.Text($"x {q.X:0} · y {q.Y:0} · z {q.Z:0}", "faint mono"));
                details.Children.Add(DoneControl(KeyOf(it)));
                break;
            case BossPin b:
                details.Children.Add(Ui.Text(b.Name, "h3"));
                details.Children.Add(Ui.Text(b.Kind, "muted small"));
                details.Children.Add(Ui.Text($"Actor: {b.Actor}", "muted small"));
                details.Children.Add(Ui.Text($"x {b.X:0} · y {b.Y:0} · z {b.Z:0}", "faint mono"));
                break;  // no manual control: the state comes from the save's revival flag and resets at Blood Moon
            case Pin p:
                details.Children.Add(Ui.Text(p.Label, "h3"));
                details.Children.Add(Ui.Text($"x {p.X:0} · z {p.Z:0}", "faint mono"));
                details.Children.Add(Ui.Button("Remove pin", () => { pins.Remove(p); App.Store.Put("pins", pins); DrawPins(); Restyle(); details.Children.Clear(); }, "small"));
                break;
        }
    }

    Control DoneControl(string key)
    {
        if (App.Progress.FromSave(key)) return Ui.Tag("Done in your save", "blue");
        bool done = App.Progress.IsDone(key);
        return Ui.Button(done ? "Untick" : "Mark done", () => { App.Progress.ToggleManual(key); }, "small");
    }

    void NewPin(double x, double z)
    {
        details.Children.Clear();
        var name = new TextBox { Text = "My pin", MaxLength = 60 };
        details.Children.Add(Ui.Text("New pin", "h3"));
        details.Children.Add(Ui.Text($"x {x:0} · z {z:0}", "faint mono"));
        details.Children.Add(name);
        details.Children.Add(Ui.Row(8,
            Ui.Button("Add", () => { pins.Add(new Pin(x, z, string.IsNullOrWhiteSpace(name.Text) ? "Pin" : name.Text.Trim())); App.Store.Put("pins", pins); DrawPins(); Restyle(); details.Children.Clear(); }, "small primary"),
            Ui.Button("Cancel", () => details.Children.Clear(), "small ghost")));
        name.Focus(); name.SelectAll();
    }

    // ------------------------------------------------------------------ shown / hidden, and the live position

    protected override void OnShown(object? arg)
    {
        if (Environment.GetEnvironmentVariable("SLATE_MAP_BENCH") is { Length: > 0 } bench && !benchStarted)
        {
            benchStarted = true;
            Dispatcher.UIThread.Post(async () =>
            {
                App.Main.WindowState = WindowState.Maximized;
                await Task.Delay(3000);
                var s = await canvas.Bench(bench);
                Console.WriteLine(s);
                App.Main.Close();
            }, DispatcherPriority.Background);
        }
        App.Progress.Changed += OnProgress;
        Restyle();
        if (arg is string focus)
        {
            var it = canvas.Items.FirstOrDefault(i => i.Id == focus && i.Shape != MarkShape.Circle) ?? canvas.Items.FirstOrDefault(i => i.Id == focus);
            if (it != null) { Dispatcher.UIThread.Post(() => { canvas.SetView(it.X, it.Z, 6); Select(it); }, DispatcherPriority.Loaded); initialView = true; }
        }
        if (!initialView)
        {
            initialView = true;
            Dispatcher.UIThread.Post(() =>
            {
                if (App.Progress.Position is { } p) canvas.SetView(p[0], p[2], 4); else canvas.FitAll();
            }, DispatcherPriority.Loaded);
        }
        RestartLive();
    }

    public override void OnHidden()
    {
        App.Progress.Changed -= OnProgress;
        liveTimer?.Stop();
        liveTimer = null;
    }

    // give the tile memory back while the map isn't on screen (kept while the window is only in the background)
    protected override void OnLeft() => canvas.ReleaseTiles();

    void OnProgress()
    {
        Restyle();
        if (selected != null && details.Children.Count > 0 && selected.Tag is not Pin) Select(selected);  // the done state shown may have changed
    }

    void RestartLive()
    {
        liveTimer?.Stop();
        if (!App.Progress.Settings.LiveEnabled) { liveInfo.Text = "Live position: off (Saves & settings)"; canvas.Live = null; canvas.Hour = null; clockBox.IsVisible = false; return; }
        liveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000) };
        liveTimer.Tick += async (_, _) => await PollLive();
        liveTimer.Start();
        _ = PollLive();
    }

    static string Clock(double hour)
    {
        int minutes = (int)(((hour % 24) + 24) % 24 * 60);
        return $"{minutes / 60:00}:{minutes % 60:00}";
    }

    static string PartOfDay(double hour) => (((hour % 24) + 24) % 24) switch
    {
        < 5 => "Night", < 7 => "Dawn", < 12 => "Morning", < 17 => "Afternoon", < 19.5 => "Evening", < 21 => "Dusk", _ => "Night",
    };

    async Task PollLive()
    {
        if (polling) return;
        polling = true;
        try
        {
            var r = await Task.Run(() => LiveLink.QueryAsync(App.Progress.Settings.LivePort, CancellationToken.None));
            bool on = r["connected"]?.GetValue<bool>() == true && r["x"] != null;
            // connected: every second (half a second when following); not: every 5 seconds
            if (liveTimer != null) liveTimer.Interval = TimeSpan.FromMilliseconds(on ? (follow.IsChecked == true ? 500 : 1000) : 5000);
            if (on)
            {
                double x = r["x"]!.GetValue<double>(), z = r["z"]!.GetValue<double>();
                double? yaw = r["yaw"]?.GetValue<double>(), hour = r["hour"]?.GetValue<double>();
                var prev = canvas.Live;
                double? tint = dayNight.IsChecked == true ? hour : null;
                bool hourMoved = (canvas.Hour is null) != (tint is null) || (tint is double t && Math.Abs(t - canvas.Hour!.Value) >= 0.25);
                if (prev == null || Math.Abs(prev.Value.x - x) > 0.05 || Math.Abs(prev.Value.z - z) > 0.05 || prev.Value.yaw != yaw || hourMoved)
                {
                    canvas.Live = (x, z, yaw);
                    canvas.Hour = tint;
                    if (follow.IsChecked == true) canvas.SetView(x, z); else canvas.Redraw();
                }
                liveInfo.Text = $"● Live  x {x:0} · z {z:0}" + (hour is double h ? $" · {Clock(h)}" : "");
                clockBox.IsVisible = hour != null;
                if (hour is double hh) clock.Text = $"{Clock(hh)}  {PartOfDay(hh)}";
                liveInfo.Foreground = Ui.Brush("Glow");
            }
            else
            {
                if (canvas.Live != null || canvas.Hour != null) { canvas.Live = null; canvas.Hour = null; canvas.Redraw(); }
                clockBox.IsVisible = false;
                liveInfo.Text = "Live: " + (r["error"]?.GetValue<string>() ?? "waiting for Savage Wind");
                liveInfo.Foreground = Ui.Brush("Muted");
            }
        }
        catch (Exception) { }
        finally { polling = false; }
    }
}
