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
    // The game's own map icons (from the player's files), as the game shows them; the drawn icons below only without them.
    static readonly Dictionary<string, string> GameIcon = new()
    {
        ["shrine"] = "Nt_MapDungeonNewL_03", ["shrine_dlc"] = "Sd_MapDungeonNewLDLC_03", ["tower"] = "Nt_MapTowerNewL_03",
        ["korok"] = "Nt_MapIconKologL", ["castle"] = "Nt_MapCastleL_00", ["stable"] = "Nt_MapHatagoL_00", ["village"] = "Nt_MapCityIcon_00",
        ["lab"] = "Nt_MapReserchCenterL_00", ["hestu"] = "Nt_StampIconLeafL_00", ["pin"] = "Nt_MapPinNewFL_00", ["player"] = "Nt_MapPlayerIconNew_00",
        // the game's quest marker (the ring it puts on a tracked quest; drawn large, as the ring is small in its square) and its skull map stamp
        ["quests"] = "Nt_MapChallengeIcon_00", ["bosses"] = "Nt_StampIconDokuroL_00",
    };
    // a field boss's own map stamp: the game's bow stamp for Lynels, its ore stamp for Taluses, the skull for the rest
    static string BossIcon(string kind) => kind switch
    {
        "Lynel" => "Nt_MapStampIconMarge_00#1", "Talus" => "Nt_StampIconStoneL_00", _ => GameIcon["bosses"],
    };
    // tiles with their own light ground and dark symbol: drawn as the game stores them
    static readonly HashSet<string> Boxed = ["castle", "stable", "village", "lab"];
    // each Divine Beast's own icon (Nt_IconSinJuNewMapL_00..03: Rudania, Ruta, Medoh, Naboris)
    static readonly Dictionary<string, string> BeastIcon = new()
    {
        ["RemainsFire"] = "Nt_IconSinJuNewMapL_00", ["RemainsWater"] = "Nt_IconSinJuNewMapL_01",
        ["RemainsWind"] = "Nt_IconSinJuNewMapL_02", ["RemainsElectric"] = "Nt_IconSinJuNewMapL_03",
    };
    const string PinColor = "#FF5D5D";
    // The app's own line icons (32x32 paths), drawn the same way on both games' maps.
    static readonly Dictionary<string, string> Glyph = new()
    {
        ["shrine"] = Ui.Glyphs["shrines"], ["shrine_dlc"] = Ui.Glyphs["shrines"],
        ["tower"] = "M12 28l2-20h4l2 20z M10 8h12 M16 4v4 M9 28h14 M13.5 15h5",
        ["korok"] = Ui.Glyphs["koroks"],
        ["divine_beast"] = "M3 16Q16 3 29 16Q16 29 3 16z M11 16a5 5 0 1 0 10 0a5 5 0 1 0-10 0 M16 3v4 M16 25v4",
        ["memory"] = Ui.Glyphs["compendium"],
        ["great_fairy"] = "M16 4Q17.6 14.4 28 16Q17.6 17.6 16 28Q14.4 17.6 4 16Q14.4 14.4 16 4z M25 4v5M22.5 6.5h5M7 23v4M5 25h4",
        ["village"] = "M16 4l10 7v17H6V11z M13 28v-8h6v8",
        ["stable"] = "M4 27L16 6l12 21z M16 6v21 M11 27l5-8l5 8",
        ["castle"] = "M6 28V11h4v4h4V8h4v7h4v-4h4v17z M14 28v-6h4v6",
        ["lab"] = "M13 4h6 M14 4v9L7 27h18l-7-14V4 M10 21h12",
        ["landmark"] = "M16 5l7 11l-7 11l-7-11z",
        ["hestu"] = "M16 28C6 20 8 8 16 4c8 4 10 16 0 24z M16 28V11",
        ["pin"] = "M16 29s-9-9-9-16a9 9 0 1 1 18 0c0 7-9 16-9 16z M13 13a3 3 0 1 0 6 0a3 3 0 1 0-6 0",
        ["quests"] = Ui.Glyphs["quests"],
        ["bosses"] = "M8 7 4 2M24 7l4-5M16 6c-7 0-9 5-9 10 0 4 3 6 3 9h12c0-3 3-5 3-9 0-5-2-10-9-10z M11 15h3M18 15h3 M13 21v4M19 21v4",
        ["boss_lynel"] = "M12 3C24 9 24 23 12 29 M12 3L12 29 M4 16H26 M21 12l5 4-5 4",  // bow and arrow
        ["boss_hinox"] = "M16 4c-7 0-11 5-11 11 0 4 2 6 5 8v4h12v-4c3-2 5-4 5-8 0-6-4-11-11-11z M10 15h4v3h-4z M18 15h4v3h-4z M13 23v3M16 23v3M19 23v3",  // skull
        ["boss_talus"] = "M6 24 4 16 9 8 19 6 27 12 28 22 22 27 10 27z M9 8l6 8 4-10 M15 16l-3 11 M15 16l13-4",  // rock
    };
    static readonly Color DoneC = Look.Parse("#4FD2FF");
    static readonly Color Grey = Look.Parse("#7C8A7A");  // a killed field boss
    const double KorokMinZoom = 4;

    readonly MapCanvas canvas = new();
    readonly TextBlock coords = Ui.Text("—", "faint mono");
    readonly TextBlock clock = Ui.Text("", "mono");
    Border clockBox = null!;
    readonly StackPanel layerList = new() { Spacing = 2 };
    readonly StackPanel details = new() { Spacing = 6 };
    readonly TextBlock liveInfo = Ui.Text("Live position: waiting for Savage Wind", "muted small");
    readonly TextBlock savedInfo = Ui.Text("No save position yet.", "muted small");
    readonly CheckBox follow = new() { Content = L10n.T("Follow Link") };
    readonly CheckBox hideDone = new() { Content = L10n.T("Hide what's done") };
    readonly CheckBox viewCone = new() { Content = L10n.T("Show where the camera looks") };
    readonly CheckBox dayNight = new() { Content = L10n.T("Day and night on the map") };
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
        var coordBox = new Border { Child = coords, Background = new SolidColorBrush(Look.Parse("#D9071116")), BorderBrush = Ui.Brush("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 4), Margin = new Thickness(12), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom };
        var mapArea = new Grid();
        mapArea.Children.Add(canvas);
        mapArea.Children.Add(zoomBox);
        mapArea.Children.Add(coordBox);
        // the game's time of day, while the live position is on
        clockBox = new Border { Child = clock, Background = new SolidColorBrush(Look.Parse("#D9071116")), BorderBrush = Ui.Brush("Line"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 6), Margin = new Thickness(12), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, IsVisible = false };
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
        var sideBorder = new Border { Width = 300, Child = sideScroll, BorderBrush = Ui.Brush("Line"), BorderThickness = new Thickness(1, 0, 0, 0), Background = new SolidColorBrush(Look.Parse("#EB071116")) };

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
            // the same icon at every zoom; hidden only when zoomed all the way out, where 900 would cover the map
            var icon = new MapItem { X = k.X, Z = k.Z, Id = k.Id, Tag = k, Shape = MarkShape.Icon, Size = 16, MinZoom = KorokMinZoom };
            byLayer["korok"].Add(icon); canvas.Items.Add(icon);
        }
        // Quest givers can share exact coordinates: one pin per spot, tagged with every quest there (a
        // single-quest spot is the normal one-element group). Like koroks: the same icon at every zoom,
        // hidden only when zoomed all the way out, where the layer would cover the map. The pin's id is
        // the first quest's, so focusing a quest id still lands on it.
        foreach (var group in App.Data.QuestPins.GroupBy(q => (q.X, q.Y, q.Z)))
        {
            var q = group.First();
            var it = new MapItem { X = q.X, Z = q.Z, Id = q.Id, Tag = group.ToList(), Shape = MarkShape.Icon, Size = 16, MinZoom = KorokMinZoom };
            byLayer["quests"].Add(it); canvas.Items.Add(it);
        }
        foreach (var b in App.Data.BossPins)
        {
            var it = new MapItem { X = b.X, Z = b.Z, Id = b.Id, Tag = b, Shape = MarkShape.Icon, Size = 16, MinZoom = KorokMinZoom };
            byLayer["bosses"].Add(it); canvas.Items.Add(it);
        }
        Spread([.. byLayer["quests"], .. byLayer["bosses"]]);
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
    }

    void DrawPins()
    {
        canvas.Items.RemoveAll(i => i.Tag is Pin);
        byLayer["pins"].Clear();
        foreach (var p in pins)
        {
            var it = new MapItem { X = p.X, Z = p.Z, Id = "pin", Tag = p, Size = 24, Shape = MarkShape.Icon,
                Icon = Icons.Drawn(Glyph["pin"], Look.Parse(PinColor)), Outline = Icons.DrawnOutline(Glyph["pin"]) };
            if (useGame && Icons.Tinted(GameIcon["pin"], Look.Parse(PinColor)) is { } own) { it.Icon = own; it.Outline = Icons.Outline(GameIcon["pin"]); it.Size = 26; }
            byLayer["pins"].Add(it); canvas.Items.Add(it);
        }
    }

    static string KeyOf(MapItem it) => it.Tag switch
    {
        Marker m when m.Flag != null => $"{GameData.KindOf(m.Type)}:{m.Id}",
        Korok k => $"korok:{k.Id}",
        BossPin b => $"boss:{b.Id}",  // a save-backed revival flag: grey when killed, red when alive
        _ => "",
    };

    /// <summary>
    /// Quest and boss pins that stand (almost) on the same spot, such as Riju's two quests or a quest giver beside
    /// another, would hide each other. Each such cluster is set out on a small ring around its spot, in screen
    /// pixels, so it stays side by side at every zoom.
    /// </summary>
    static void Spread(List<MapItem> items)
    {
        const double Near = 16, Radius = 11;  // world units counted as the same spot; ring radius in pixels
        var placed = new HashSet<MapItem>();
        foreach (var it in items)
        {
            if (placed.Contains(it)) continue;
            var cluster = new List<MapItem> { it };
            for (int i = 0; i < cluster.Count; i++)  // anything near any member joins the cluster
                foreach (var o in items)
                    if (!cluster.Contains(o) && !placed.Contains(o) && Math.Abs(o.X - cluster[i].X) < Near && Math.Abs(o.Z - cluster[i].Z) < Near)
                        cluster.Add(o);
            foreach (var c in cluster) placed.Add(c);
            if (cluster.Count < 2) continue;
            for (int i = 0; i < cluster.Count; i++)
            {
                double a = -Math.PI / 2 + 2 * Math.PI * i / cluster.Count;
                cluster[i].Nudge = new Vector(Math.Cos(a) * Radius, Math.Sin(a) * Radius);
            }
        }
    }

    /// <summary>Whether an item's thing is done. A spot with several stacked quests is done only once every
    /// quest there is, so ticking one of them does not call the whole spot finished.</summary>
    static bool DoneOf(MapItem it) => it.Tag switch
    {
        List<QuestPin> quests => quests.All(q => App.Progress.IsDone($"{q.Group}:{q.Id}")),  // a key Progress already tracks from flags.json
        _ => KeyOf(it) is { Length: > 0 } key && App.Progress.IsDone(key),
    };

    /// <summary>Colours and visibility from the progress; cheap enough to run on every save.</summary>
    void Restyle()
    {
        var off = App.Progress.Settings.MapLayersOff;
        bool hide = App.Progress.Settings.HideDone;
        foreach (var (layer, items) in byLayer)
            foreach (var it in items)
            {
                bool done = DoneOf(it);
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
        savedInfo.Text = App.Progress.Position is { } q ? (L10n.Chinese ? $"存档位置 x {q[0]:0}，z {q[2]:0}" : $"Saved at x {q[0]:0}, z {q[2]:0}") : L10n.T("No save position yet.");
        DrawLayerList();
        canvas.Redraw();
    }

    void Style(MapItem it, bool done)
    {
        string? type = it.Tag switch { Korok => "korok", List<QuestPin> => "quests", BossPin => "bosses", Marker m => m.Type, _ => null };
        if (type == null || !Glyph.TryGetValue(type, out var glyph)) return;
        if (type == "landmark") it.MinZoom = 5;  // small places only once zoomed in, as on the TOTK map
        if (useGame && GameStyle(it, type, done)) return;
        Color color = done ? DoneC : ColorOf(type);
        if (it.Tag is BossPin b)
        {
            // The revival flag is killed=true, alive=false and the game clears it at Blood Moon. Use the save alone,
            // never a manual tick, so the pin follows the current state: grey when killed, red when alive.
            glyph = BossPath(b.Kind);
            color = App.Progress.FromSave(KeyOf(it)) ? Grey : ColorOf(type);
        }
        it.Shape = MarkShape.Icon;
        it.Icon = Icons.Drawn(glyph, color);
        it.Outline = Icons.DrawnOutline(glyph);
        it.Size = SizeOf(type);
    }

    /// <summary>
    /// The game's own icon for a marker: coloured as its layer and blue once done (shrines, towers, Koroks, Divine
    /// Beasts...), or a town's, stable's, castle's or lab's tile as the game draws it. False where the game has none
    /// (memories, Great Fairies, landmarks) or the icons aren't there.
    /// </summary>
    static bool GameStyle(MapItem it, string type, bool done)
    {
        Bitmap? icon = null, outline = null;
        double size;
        if (it.Tag is Marker m && type == "divine_beast" && BeastIcon.TryGetValue(m.Id, out var beast))
        {
            icon = Icons.Tinted(beast, done ? DoneC : ColorOf(type)); outline = Icons.Outline(beast); size = 34;
        }
        else if (it.Tag is BossPin b)
        {
            // grey once the save says it's killed (until the Blood Moon brings it back), red while it's alive
            string name = BossIcon(b.Kind);
            icon = Icons.Tinted(name, App.Progress.FromSave(KeyOf(it)) ? Grey : ColorOf(type)); outline = Icons.Outline(name); size = 22;
        }
        else if (GameIcon.TryGetValue(type, out var name))
        {
            if (Boxed.Contains(type)) icon = Icons.Plain(name);
            else { icon = Icons.Tinted(name, done ? DoneC : type == "hestu" ? Look.Parse("#E8F4F8") : ColorOf(type)); outline = Icons.Outline(name); }
            size = type switch { "quests" => 36, "tower" => 32, "shrine" or "shrine_dlc" or "castle" => 30, "lab" => 26, "korok" => 20, _ => 24 };
        }
        else return false;
        if (icon == null) return false;
        it.Shape = MarkShape.Icon; it.Icon = icon; it.Outline = outline; it.Size = size;
        return true;
    }

    /// <summary>The colour a kind of marker has while not done.</summary>
    static Color ColorOf(string type) => Look.Parse(type switch
    {
        "pin" => PinColor,
        _ => Layers.FirstOrDefault(l => l.id == type || l.types.Contains(type)).color ?? "#E8F4F8",
    });

    static double SizeOf(string type) => type switch
    {
        "divine_beast" => 30, "shrine" or "shrine_dlc" or "tower" or "castle" => 24, "great_fairy" or "memory" => 22,
        "quests" or "bosses" or "korok" => 16, "landmark" => 14, _ => 20,
    };

    /// <summary>The drawn glyph for a boss kind; Stalnox, Molduga and unknown kinds keep the generic skull.</summary>
    static string BossPath(string kind) => kind switch
    {
        "Lynel" => Glyph["boss_lynel"],
        "Hinox" => Glyph["boss_hinox"],
        "Talus" => Glyph["boss_talus"],
        _ => Glyph["bosses"],
    };

    /// <summary>The icon a layer's row shows: the same one the map draws for that layer (not yet done).</summary>
    Bitmap? RowIcon(string layer) => useGame && GameRowIcon(layer) is { } own ? own : layer switch
    {
        "places" => Icons.Drawn(Glyph["village"], ColorOf("village")),
        "pins" => Icons.Drawn(Glyph["pin"], ColorOf("pin")),
        "quests" => Icons.Drawn(Glyph["quests"], ColorOf("quests")),
        "bosses" => Icons.Drawn(Glyph["bosses"], ColorOf("bosses")),  // the row has no pin context: the generic skull, not a kind glyph
        _ => Glyph.TryGetValue(layer, out var g) ? Icons.Drawn(g, ColorOf(layer)) : null,
    };

    static Bitmap? GameRowIcon(string layer) => layer switch
    {
        "divine_beast" => Icons.Tinted(BeastIcon["RemainsWater"], ColorOf(layer)),
        "bosses" => Icons.Tinted(GameIcon["bosses"], ColorOf(layer)),
        "places" => Icons.Plain(GameIcon["village"]),
        "pins" => Icons.Tinted(GameIcon["pin"], ColorOf("pin")),
        _ => GameIcon.TryGetValue(layer, out var n) ? Icons.Tinted(n, ColorOf(layer)) : null,
    };

    void DrawLayerList()
    {
        layerList.Children.Clear();
        var off = App.Progress.Settings.MapLayersOff;
        foreach (var (id, label, color, _) in Layers)
        {
            var items = byLayer[id].Where(i => i.Shape != MarkShape.Icon || i.Tag is not Korok).ToList();
            var tracked = items.Where(i => KeyOf(i) != "").ToList();
            // bosses: the save's revival flag resets at Blood Moon, so the row shows the total only, never done/total.
            // quests: a stacked pin holds several quests, so the row counts every quest in the data, not the pins.
            string count = id switch
            {
                "pins" => $"{pins.Count}",
                "bosses" => $"{items.Count}",
                "quests" => $"{App.Data.QuestPins.Count(q => App.Progress.IsDone($"{q.Group}:{q.Id}"))}/{App.Data.QuestPins.Length}",
                _ => tracked.Count > 0 ? $"{tracked.Count(i => App.Progress.IsDone(KeyOf(i)))}/{tracked.Count}" : $"{items.Count}",
            };
            var cb = new CheckBox { IsChecked = !off.Contains(id) };
            cb.IsCheckedChanged += (_, _) =>
            {
                App.Progress.SaveSettings(s => { s.MapLayersOff.Remove(id); if (cb.IsChecked != true) s.MapLayersOff.Add(id); });
                Restyle();
            };
            // the map's own icon for the layer; a coloured dot only if the icons aren't there
            Control swatch = RowIcon(id) is { } icon
                ? new Image { Source = icon, Width = useGame ? 26 : 20, Height = useGame ? 26 : 20, Stretch = Stretch.Uniform, Margin = new Thickness(useGame ? -3 : 0) }
                : new Border { Width = 11, Height = 11, CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Look.Parse(color)), BoxShadow = BoxShadows.Parse($"0 0 6 0 {color}") };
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
                    if (m.Type == "memory" && m.Id.StartsWith("Memory_Demo") && int.TryParse(m.Id.AsSpan(11, 3), out var demo)
                        && Ui.Picture(Assets.Album(demo - 126, 264), 264) is { } photo) details.Children.Add(photo);
                    details.Children.Add(Ui.Text(Assets.DisplayMarker(m), "h3"));
                    string label = GameData.PlaceLabel(m.Type);
                    QuestPin? questPin = null;
                    if (m.Type is "shrine" or "shrine_dlc")
                    {
                        var guide = shrineGuides.GetValueOrDefault(Ui.Norm(m.Name));
                        if (guide?.Quest is { } quest)
                        {
                            questPin = shrineQuestPins.GetValueOrDefault(Ui.Norm(quest));
                            var qName = questPin != null ? Assets.DisplayQuest(questPin.Id, quest) : L10n.T(quest);
                            label = L10n.Chinese ? $"{L10n.T(label)}（{qName}）" : $"{label} (Quest {quest})";
                        }
                    }
                    details.Children.Add(Ui.Text(label, "muted small"));
                    if (m.Notes != null && m.Type != "memory") details.Children.Add(Ui.Text(m.Notes, "small"));  // (memory notes are internal ids)
                    details.Children.Add(Ui.Text($"x {m.X:0} · y {m.Y:0} · z {m.Z:0}", "faint mono"));
                    if (key != "") details.Children.Add(DoneControl(key));
                    if (m.Type is "shrine" or "shrine_dlc") details.Children.Add(Ui.Button("Open shrine guide", () => App.Main.Go("shrines", m.Id), "small"));
                    if (questPin != null) details.Children.Add(Ui.Button("Find quest", () =>
                    {
                        // the pin has to be visible to be found: turn the Quests layer on, persisted, before focusing
                        App.Progress.SaveSettings(s => s.MapLayersOff.Remove("quests"));
                        Restyle();
                        App.Main.Go("map", questPin.Id);
                    }, "small"));
                    break;
                }
            case Korok k:
                details.Children.Add(Ui.Text($"Korok seed {k.Id}", "h3"));
                details.Children.Add(Ui.Text(k.Kind ?? "Korok seed", "muted small"));
                details.Children.Add(Ui.Text($"x {k.X:0} · y {k.Y:0} · z {k.Z:0}", "faint mono"));
                details.Children.Add(DoneControl($"korok:{k.Id}"));
                break;
            case List<QuestPin> quests:
                {
                    // a single-quest spot keeps the plain layout; a stacked spot lists every quest there —
                    // name, giver and its own control — then the one coords line for the spot
                    if (quests.Count == 1)
                    {
                        var q = quests[0];
                        details.Children.Add(Ui.Text(Assets.DisplayQuest(q.Id, q.Name), "h3"));
                        details.Children.Add(Ui.Text((L10n.Chinese ? "委托人：" : "Giver: ") + Assets.OfficialName(q.Giver), "muted small"));
                        details.Children.Add(Ui.Text($"x {q.X:0} · y {q.Y:0} · z {q.Z:0}", "faint mono"));
                        details.Children.Add(DoneControl($"{q.Group}:{q.Id}"));
                        break;
                    }
                    foreach (var q in quests)
                    {
                        details.Children.Add(Ui.Text(Assets.DisplayQuest(q.Id, q.Name), "h3"));
                        details.Children.Add(Ui.Text((L10n.Chinese ? "委托人：" : "Giver: ") + Assets.OfficialName(q.Giver), "muted small"));
                        details.Children.Add(DoneControl($"{q.Group}:{q.Id}"));
                    }
                    details.Children.Add(Ui.Text($"x {quests[0].X:0} · y {quests[0].Y:0} · z {quests[0].Z:0}", "faint mono"));
                    break;
                }
            case BossPin b:
                details.Children.Add(Ui.Text(Assets.DisplayActor(b.Actor, b.Name), "h3"));
                details.Children.Add(Ui.Text(b.Kind, "muted small"));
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
        var name = new TextBox { Text = L10n.T("My pin"), MaxLength = 60 };
        details.Children.Add(Ui.Text("New pin", "h3"));
        details.Children.Add(Ui.Text($"x {x:0} · z {z:0}", "faint mono"));
        details.Children.Add(name);
        details.Children.Add(Ui.Row(8,
            Ui.Button("Add", () => { pins.Add(new Pin(x, z, string.IsNullOrWhiteSpace(name.Text) ? L10n.T("Pin") : name.Text.Trim())); App.Store.Put("pins", pins); DrawPins(); Restyle(); details.Children.Clear(); }, "small primary"),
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
            // a quest id can name any quest of a stacked pin: fall back to the pin whose group holds it
            var it = canvas.Items.FirstOrDefault(i => i.Id == focus && i.Shape != MarkShape.Circle)
                ?? canvas.Items.FirstOrDefault(i => i.Id == focus)
                ?? canvas.Items.FirstOrDefault(i => i.Tag is List<QuestPin> quests && quests.Any(q => q.Id == focus));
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
        if (!App.Progress.Settings.LiveEnabled) { liveInfo.Text = L10n.T("Live position: off (Saves & settings)"); canvas.Live = null; canvas.Hour = null; clockBox.IsVisible = false; return; }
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
                    canvas.Hour = tint;
                    // slide over the time until the next update (#9); a warp or a loading screen jumps
                    canvas.MoveLive(x, z, yaw, App.Progress.Settings.SmoothFollow, follow.IsChecked == true, liveTimer?.Interval.TotalMilliseconds ?? 1000);
                }
                liveInfo.Text = (L10n.Chinese ? $"● 实时位置  x {x:0} · z {z:0}" : $"● Live  x {x:0} · z {z:0}") + (hour is double h ? $" · {Clock(h)}" : "");
                clockBox.IsVisible = hour != null;
                if (hour is double hh) clock.Text = $"{Clock(hh)}  {L10n.T(PartOfDay(hh))}";
                liveInfo.Foreground = Ui.Brush("Glow");
            }
            else
            {
                canvas.StopGlide();
                if (canvas.Live != null || canvas.Hour != null) { canvas.Live = null; canvas.Hour = null; canvas.Redraw(); }
                clockBox.IsVisible = false;
                liveInfo.Text = (L10n.Chinese ? "实时位置：" : "Live: ") + L10n.T(r["error"]?.GetValue<string>() ?? "waiting for Savage Wind");
                liveInfo.Foreground = Ui.Brush("Muted");
            }
        }
        catch (Exception) { }
        finally { polling = false; }
    }
}
