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
        ("places", "Towns, stables & landmarks", "#C9D8DE", ["village", "stable", "castle", "lab", "landmark", "hestu"]),
        ("pins", "My pins", "#FFFFFF", []),
    ];
    // The game's own map icons (from the player's files), as the game shows them; the drawn icons below only without them.
    static readonly Dictionary<string, string> GameIcon = new()
    {
        ["shrine"] = "Nt_MapDungeonNewL_03", ["shrine_dlc"] = "Sd_MapDungeonNewLDLC_03", ["tower"] = "Nt_MapTowerNewL_03",
        ["korok"] = "Nt_MapIconKologL", ["castle"] = "Nt_MapCastleL_00", ["stable"] = "Nt_MapHatagoL_00", ["village"] = "Nt_MapCityIcon_00",
        ["lab"] = "Nt_MapReserchCenterL_00", ["hestu"] = "Nt_StampIconLeafL_00", ["pin"] = "Nt_MapPinNewFL_00", ["player"] = "Nt_MapPlayerIconNew_00",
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
    };
    static readonly Color DoneC = Look.Parse("#4FD2FF");
    const double KorokMinZoom = 4;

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
    // The id is kept here, not on RaceLine, so MapCanvas stays a dumb view. Rebuilt into canvas.RaceLines on each restyle.
    readonly List<(string id, RaceLine line)> raceLines = [];
    List<Pin> pins = [];
    DispatcherTimer? liveTimer;
    bool useGame, initialView, polling, benchStarted;
    MapItem? selected;
    Border detailsPanel = null!;

    protected override Control Build()
    {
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
        string? type = it.Tag switch { Korok => "korok", Marker m => m.Type, _ => null };
        if (type == null || !Glyph.TryGetValue(type, out var glyph)) return;
        if (type == "landmark") it.MinZoom = 5;  // small places only once zoomed in, as on the TOTK map
        if (useGame && GameStyle(it, type, done)) return;
        it.Shape = MarkShape.Icon;
        it.Icon = Icons.Drawn(glyph, done ? DoneC : ColorOf(type));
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
        else if (GameIcon.TryGetValue(type, out var name))
        {
            if (Boxed.Contains(type)) icon = Icons.Plain(name);
            else { icon = Icons.Tinted(name, done ? DoneC : type == "hestu" ? Look.Parse("#E8F4F8") : ColorOf(type)); outline = Icons.Outline(name); }
            size = type switch { "tower" => 32, "shrine" or "shrine_dlc" or "castle" => 30, "lab" => 26, "korok" => 20, _ => 24 };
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
        "korok" => 16, "landmark" => 14, _ => 20,
    };

    /// <summary>The icon a layer's row shows: the same one the map draws for that layer (not yet done).</summary>
    Bitmap? RowIcon(string layer) => useGame && GameRowIcon(layer) is { } own ? own : layer switch
    {
        "places" => Icons.Drawn(Glyph["village"], ColorOf("village")),
        "pins" => Icons.Drawn(Glyph["pin"], ColorOf("pin")),
        _ => Glyph.TryGetValue(layer, out var g) ? Icons.Drawn(g, ColorOf(layer)) : null,
    };

    static Bitmap? GameRowIcon(string layer) => layer switch
    {
        "divine_beast" => Icons.Tinted(BeastIcon["RemainsWater"], ColorOf(layer)),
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
            string count = id == "pins" ? $"{pins.Count}" : tracked.Count > 0 ? $"{tracked.Count(i => App.Progress.IsDone(KeyOf(i)))}/{tracked.Count}" : $"{items.Count}";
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
                    var memory = m.Type == "memory" ? App.Data.Flags.Memories.FirstOrDefault(x => x.Flag == m.Flag) : null;
                    if (m.Type == "memory" && m.Id.StartsWith("Memory_Demo") && int.TryParse(m.Id.AsSpan(11, 3), out var demo)
                        && Ui.Picture(Assets.Album(demo - 126, 264), 264) is { } photo) details.Children.Add(photo);
                    details.Children.Add(Ui.Text(memory?.Name ?? m.Name, "h3"));
                    details.Children.Add(Ui.Text(GameData.PlaceLabel(m.Type), "muted small"));
                    if (m.Notes != null && m.Type != "memory") details.Children.Add(Ui.Text(m.Notes, "small"));  // (memory notes are internal ids)
                    details.Children.Add(Ui.Text($"x {m.X:0} · y {m.Y:0} · z {m.Z:0}", "faint mono"));
                    if (key != "") details.Children.Add(DoneControl(key));
                    if (m.Type is "shrine" or "shrine_dlc") details.Children.Add(Ui.Button("Open shrine guide", () => App.Main.Go("shrines", m.Id), "small"));
                    break;
                }
            case Korok k:
                details.Children.Add(Ui.Text($"Korok seed {k.Id}", "h3"));
                details.Children.Add(Ui.Text(k.Kind ?? "Korok seed", "muted small"));
                details.Children.Add(Ui.Text($"x {k.X:0} · y {k.Y:0} · z {k.Z:0}", "faint mono"));
                details.Children.Add(DoneControl($"korok:{k.Id}"));
                break;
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
