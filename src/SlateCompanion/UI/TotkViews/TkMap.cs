using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SlateCompanion.Totk;
using SlateCompanion.UI.Views;

namespace SlateCompanion.UI.TotkViews;

public sealed record TkPin(string Layer, double X, double Z, string Note);

/// <summary>
/// The Tears of the Kingdom map: the game's own map (from the player's files) in three layers, sky, surface and
/// depths, with shrines, lightroots, towers, Koroks, caves, wells and places, ticked off from the save. Only the last save
/// spot shows: live Link is hidden on this side until the TOTK PC port has a connection for companion apps.
/// </summary>
public sealed class TkMap : ViewBase
{
    readonly MapCanvas canvas = new();
    readonly ContentControl detail = new();
    readonly TextBlock savedInfo = Ui.Text("", "small muted");
    readonly Dictionary<string, List<MapItem>> byLayer = [];
    List<TkPin> pins = [];
    StackPanel layerChips = null!;
    string layer = "surface";
    MapItem? selected;

    static readonly (string id, string label, string color, string glyph)[] Kinds =
    [
        ("shrine", "Shrines", "#FF9A3C", Ui.Glyphs["shrines"]),
        ("lightroot", "Lightroots", "#FFD45E", "M16 4v24 M16 10l-7-5M16 10l7-5 M16 17l-9-3M16 17l9-3 M10 28h12"),
        ("tower", "Skyview towers", "#39C6FF", "M12 28l2-20h4l2 20z M10 8h12 M16 4v4 M9 28h14"),
        ("korok", "Koroks", "#6FF2C1", Ui.Glyphs["koroks"]),
        ("cave", "Caves", "#C9A27A", "M4 26C6 12 11 7 16 7s10 5 12 19z M12 26c0-5 2-8 4-8s4 3 4 8"),
        ("well", "Wells", "#7FA8C9", "M7 12h18v16H7z M5 12h22 M10 12V6h12v6 M16 6v-2"),
        ("place", "Towns, stables & places", "#E8F4F8", "M16 4l10 7v17H6V11z M13 28v-8h6v8"),
        ("pins", "Your pins", "#FF5D5D", "M16 29s-9-9-9-16a9 9 0 1 1 18 0c0 7-9 16-9 16z M13 13a3 3 0 1 0 6 0a3 3 0 1 0-6 0"),
    ];

    /// <summary>The game's own map icon for each layer (from the player's files; the drawn one above if it's missing).</summary>
    static readonly Dictionary<string, string> GameIcon = new()
    {
        ["shrine"] = "MapIconDungeon_L_FrameIcon", ["lightroot"] = "MapIconArrivalPoint_L_FrameIcon", ["tower"] = "MapIconTowerL_03",
        ["korok"] = "MapIconKorok", ["cave"] = "MapIconCaveM_72x72", ["well"] = "MapIconCaveS_72x72", ["place"] = "MapIconBuildingVillage_58x58",
        ["pins"] = "Nt_MapPinNewFL_00",
    };

    /// <summary>A place's own icon: a town's, stable's or shop's tile (drawn as the game stores it), a temple's sage, a
    /// Dragon Tear. Null for the rest (landmarks and sky archipelagos are names on the game's map, not icons).</summary>
    static (string name, bool plain)? PlaceIcon(TotkPlace p) => p.Kind switch
    {
        "town" => ("MapIconBuildingVillage_58x58", true),
        "stable" => ("MapIconBuildingStableInn_58x58", true),
        "shop" => (p.Id.Split('_')[0] switch
        {
            "ShopArmor" => "MapIconShopArmor_58x58", "ShopInn" => "MapIconShopInn_58x58", "ShopJewelry" => "MapIconShopJewelery_58x58",
            "ShopDye" => "MapIconShopDyeing_58x58", _ => "MapIconShopGeneral_58x58",
        }, true),
        "temple" => (p.Id switch
        {
            "LargeDungeonFire" => "MapIconDungeonLarge_L_Golon", "LargeDungeonWater" => "MapIconDungeonLarge_L_Zola", "LargeDungeonWind" => "MapIconDungeonLarge_L_Rito",
            "LargeDungeonThunder" => "MapIconDungeonLarge_L_Geldo", "LargeDungeonSoul" => "MapIconDungeonLarge_L_Laumi", _ => "MapIconDungeonLargeCastle",
        }, false),
        "tear" => ("MapIconDragonTears_00", false),
        _ => null,
    };

    static string IconFolder => Tk.P.Builder.MapIconFolder;
    static bool HasGameIcons => !Program.Demo && File.Exists(Path.Combine(IconFolder, "done"));

    /// <summary>A layer's icon, not done: the game's, coloured as the layer, else the app's drawn one.</summary>
    static Avalonia.Media.Imaging.Bitmap? RowIcon(string id, string color, string glyph) =>
        HasGameIcons && GameIcon.TryGetValue(id, out var name)
            ? (id == "place" ? Icons.Plain(name, IconFolder) : Icons.Tinted(name, Look.Parse(color), IconFolder)) ?? Icons.Drawn(glyph, Look.Parse(color))
            : Icons.Drawn(glyph, Look.Parse(color));

    protected override Control Build()
    {
        if (Tk.P.Data == null) return Rows.Page(Ui.Header("Map"), Tk.NotReady());
        var mapArea = new Grid();
        mapArea.Children.Add(canvas);
        var zoom = Ui.Stack(6, Ui.Button("+", () => canvas.ZoomBy(1), "small"), Ui.Button("−", () => canvas.ZoomBy(-1), "small"), Ui.Button("Fit", canvas.FitAll, "small"));
        zoom.HorizontalAlignment = HorizontalAlignment.Left; zoom.VerticalAlignment = VerticalAlignment.Top; zoom.Margin = new Thickness(14);
        mapArea.Children.Add(zoom);
        layerChips = Rows.Chips([("sky", "Sky"), ("surface", "Surface"), ("depths", "Depths")], layer, SetLayer);
        var chipsBox = new Border { Child = layerChips, Background = new SolidColorBrush(Look.Parse("#D9071116")), CornerRadius = new CornerRadius(16), Padding = new Thickness(6), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(14) };
        mapArea.Children.Add(chipsBox);

        var list = Ui.Stack(6);
        var off = Tk.P.Settings.MapLayersOff;
        foreach (var (id, label, color, glyph) in Kinds)
        {
            var cb = new CheckBox { IsChecked = !off.Contains(id), Content = Ui.Row(8, new Image { Source = RowIcon(id, color, glyph), Width = HasGameIcons ? 26 : 18, Height = HasGameIcons ? 26 : 18, Margin = new Thickness(HasGameIcons ? -4 : 0) }, Ui.Text(label, "small")) };
            var kind = id;
            cb.IsCheckedChanged += (_, _) => { Tk.P.SaveSettings(s => { s.MapLayersOff.Remove(kind); if (cb.IsChecked != true) s.MapLayersOff.Add(kind); }); Restyle(); };
            list.Children.Add(cb);
        }
        var hideDone = new CheckBox { Content = Ui.Text("Hide what's done", "small"), IsChecked = Tk.P.Settings.HideDone };
        hideDone.IsCheckedChanged += (_, _) => { Tk.P.SaveSettings(s => s.HideDone = hideDone.IsChecked == true); Restyle(); };
        var side = Ui.Stack(14,
            Ui.Stack(8, Ui.Text("SHOW", "h2"), list), hideDone,
            Ui.Panel(detail, "panel glow"),
            Ui.Panel(Ui.Stack(6, Ui.Text("Position", "h3"), savedInfo, Ui.Button("Show save spot", ShowSaveSpot, "small"))),
            new Border { Classes = { "note" }, Child = Ui.Text("Right-click the map to drop your own pin. The map is © Nintendo, read from your own game files.", "small muted") });
        var sideBorder = new Border { Width = 300, Child = new ScrollViewer { Content = new Border { Padding = new Thickness(14), Child = side } }, BorderBrush = Ui.Brush("Line"), BorderThickness = new Thickness(1, 0, 0, 0), Background = new SolidColorBrush(Look.Parse("#EB071116")) };
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,300") };
        g.Children.Add(mapArea);
        Grid.SetColumn(sideBorder, 1); g.Children.Add(sideBorder);

        canvas.ItemClicked += it => { selected = it; ShowDetail(it); canvas.Redraw(); };
        canvas.RightClicked += (x, z) =>
        {
            pins.Add(new TkPin(layer, Math.Round(x), Math.Round(z), ""));
            SavePins();
            Setup();
        };
        pins = Load();
        layer = Tk.P.Settings.MapLayer;
        // files built before the map icons were read: read just them now, then show them
        Tk.P.Builder.MapIconsAdded -= OnIconsAdded;
        Tk.P.Builder.MapIconsAdded += OnIconsAdded;
        if (!Program.Demo) Tk.P.Builder.EnsureMapIcons(Tk.P.Settings.InstallFolder);
        Setup();
        detail.Content = Ui.Text("Pick a marker on the map.", "muted");
        return g;
    }

    void OnIconsAdded() => Avalonia.Threading.Dispatcher.UIThread.Post(Setup);

    string PinsFile => Path.Combine(Tk.P.Folder, "pins.json");
    List<TkPin> Load()
    {
        try { return File.Exists(PinsFile) ? System.Text.Json.JsonSerializer.Deserialize<List<TkPin>>(File.ReadAllText(PinsFile)) ?? [] : []; }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException) { return []; }
    }
    void SavePins() { try { File.WriteAllText(PinsFile, System.Text.Json.JsonSerializer.Serialize(pins)); } catch (IOException e) { Log.Warn("TOTK pins couldn't be saved: " + e.Message); } }

    void SetLayer(string l)
    {
        layer = l;
        Tk.P.SaveSettings(s => s.MapLayer = l);
        var activeLabel = L10n.T(l == "sky" ? "Sky" : l == "depths" ? "Depths" : "Surface");
        foreach (var b in layerChips.Children.OfType<Button>()) b.Classes.Set("on", (string?)b.Content == activeLabel);
        Setup();
    }

    void Setup()
    {
        var folder = Path.Combine(Tk.P.Builder.Folder, "tiles", layer);
        canvas.Source = new TileSource("totk-" + layer, (z, x, y) => Path.Combine(folder, $"{z}", $"{x}", $"{y}.webp"), 3.0 / 256, 8, 1, 10);
        canvas.Items.Clear();
        byLayer.Clear();
        foreach (var k in Kinds) byLayer[k.id] = [];
        var d = Tk.D;
        void Add(string kind, string id, double x, double z, string itemLayer, object tag, double size = 22)
        {
            // lightroots live in the depths, shrines on the surface or in the sky; each shows on its own layer only
            if (itemLayer != layer) return;
            var it = new MapItem { X = x, Z = z, Id = id, Tag = tag, Shape = MarkShape.Icon, Size = size };
            byLayer[kind].Add(it); canvas.Items.Add(it);
        }
        // (the game's icons have room around them: drawn a little larger than the app's own)
        bool g = HasGameIcons;
        foreach (var s in d.Shrines) Add("shrine", s.Id, s.X, s.Z, s.Layer, s, g ? 30 : 24);
        foreach (var s in d.Lightroots) Add("lightroot", s.Id, s.X, s.Z, s.Layer, s, g ? 28 : 22);
        foreach (var s in d.Towers) Add("tower", s.Id, s.X, s.Z, s.Layer, s, g ? 34 : 24);
        foreach (var k in d.Koroks) Add("korok", "korok:" + k.Id, k.X, k.Z, k.Layer, k, g ? 18 : 16);
        foreach (var p in d.Places)
            Add(p.Kind is "cave" ? "cave" : p.Kind is "well" ? "well" : "place", p.Id, p.X, p.Z, p.Layer, p,
                p.Kind is "landmark" or "sky" ? 14 : g && p.Kind == "temple" ? 36 : g && p.Kind is "cave" or "well" ? 22 : 20);
        foreach (var p in pins.Where(p => p.Layer == layer)) Add("pins", "pin", p.X, p.Z, layer, p, g ? 28 : 24);
        Restyle();
    }

    static string KeyOf(MapItem it) => it.Tag switch
    {
        TotkPlace p => p.Kind switch { "shrine" => "shrine:", "lightroot" => "lightroot:", "tower" => "tower:", _ => "place:" } + p.Id,
        TotkKorok k => "korok:" + k.Id,
        _ => "",
    };

    void Restyle()
    {
        var off = Tk.P.Settings.MapLayersOff;
        bool hide = Tk.P.Settings.HideDone;
        foreach (var (kind, items) in byLayer)
        {
            var k = Kinds.First(x => x.id == kind);
            var todo = Icons.Drawn(k.glyph, Look.Parse(k.color));
            var done = Icons.Drawn(k.glyph, Look.Parse("#4FD2FF"));
            var outline = Icons.DrawnOutline(k.glyph);
            bool game = HasGameIcons;
            string? layerIcon = game && GameIcon.TryGetValue(kind, out var gi) && kind != "place" ? gi : null;
            foreach (var it in items)
            {
                var key = KeyOf(it);
                bool isDone = key != "" && Tk.P.IsDone(key);
                it.Icon = isDone ? done : todo;
                it.Outline = outline;
                // the game's own icon: coloured as the layer (blue when done), or a tile as the game draws it
                var own = layerIcon != null ? (layerIcon, false) : game && it.Tag is TotkPlace pl ? PlaceIcon(pl) : null;
                if (own is var (name, plain))
                {
                    var c = Look.Parse(isDone ? "#4FD2FF" : kind == "place" ? "#E8F4F8" : k.color);
                    var ic = plain ? Icons.Plain(name, IconFolder) : Icons.Tinted(name, c, IconFolder);
                    if (ic != null) { it.Icon = ic; it.Outline = plain ? null : Icons.Outline(name, IconFolder); }
                }
                it.Visible = !off.Contains(kind) && !(hide && isDone);
                if (kind == "place" && it.Tag is TotkPlace p && p.Kind == "landmark") it.MinZoom = 5;
                if (kind == "korok") it.MinZoom = 4;
            }
        }
        if (Tk.P.Position is { } pos && LayerOfSave(pos) == layer)
            canvas.Saved = new MapItem { X = pos[0], Z = pos[2], Id = "saved", Shape = MarkShape.Ring, Size = 22, Fill = Ui.Brush("Orange") };
        else canvas.Saved = null;
        savedInfo.Text = Tk.P.Position is { } q
            ? (L10n.Chinese ? $"存档位置 x {q[0]:0}，z {q[2]:0}（{L10n.T(Tk.LayerName(LayerOfSave(q)))}）" : $"Saved at x {q[0]:0}, z {q[2]:0} ({Tk.LayerName(LayerOfSave(q))})")
            : L10n.T("No save position yet.");
        canvas.Redraw();
    }

    static string LayerOfSave(double[] p) => p[1] < -100 ? "depths" : TotkData.LayerOf(p[1]);

    void ShowSaveSpot()
    {
        if (Tk.P.Position is not { } p) return;
        if (LayerOfSave(p) != layer) SetLayer(LayerOfSave(p));
        canvas.SetView(p[0], p[2], Math.Max(canvas.Zoom, 6));
    }

    void ShowDetail(MapItem it)
    {
        var s = Ui.Stack(8);
        switch (it.Tag)
        {
            case TotkPlace p:
                s.Children.Add(Ui.Text(p.Name, "h3"));
                s.Children.Add(Ui.Text($"{L10n.T(Tk.KindName(p.Kind))} · {L10n.T(Tk.LayerName(p.Layer))}", "muted small"));
                s.Children.Add(Ui.Row(8, Ui.Check(KeyOf(it), Restyle), Ui.Text(Tk.P.FromSave(KeyOf(it)) ? (p.Kind is "cave" or "well" or "landmark" or "town" or "stable" ? "Found in your save" : "Done in your save") : "Tick by hand", "small")));
                if (p.Kind is "shrine" or "lightroot" or "tower" or "cave" or "well") s.Children.Add(Ui.Button("Open in the list", () => App.Main.Go("shrines", p.Id), "small"));
                s.Children.Add(Tk.WikiButton(Tk.D.SourceName<TotkPlace>(p.Id, p.Name)));
                break;
            case TotkKorok k:
                s.Children.Add(Ui.Text(k.Kind == "carry" ? "Korok who needs a lift" : "Hidden Korok", "h3"));
                s.Children.Add(Ui.Text(Tk.Near(k.X, k.Z, k.Layer), "muted small"));
                s.Children.Add(Ui.Row(8, Ui.Check("korok:" + k.Id, Restyle), Ui.Text(Tk.P.FromSave("korok:" + k.Id) ? "Done in your save" : "Tick by hand", "small")));
                break;
            case TkPin pin:
                s.Children.Add(Ui.Text("Your pin", "h3"));
                s.Children.Add(Ui.Text($"x {pin.X:0}, z {pin.Z:0} · {L10n.T(Tk.LayerName(pin.Layer))}", "muted small"));
                s.Children.Add(Ui.Button("Remove pin", () => { pins.Remove(pin); SavePins(); Setup(); detail.Content = null; }, "small"));
                break;
        }
        detail.Content = s;
    }

    protected override void OnShown(object? arg)
    {
        if (Tk.P.Data == null) return;
        App.Totk.Changed += Restyle;
        Restyle();
        string? id = arg as string;
        var it = id == null ? null : canvas.Items.FirstOrDefault(i => i.Id == id);
        if (id != null && it == null)
        {
            // on another layer: switch to it first
            var d = Tk.D;
            string? l = d.Shrines.Concat(d.Lightroots).Concat(d.Towers).Concat(d.Places).FirstOrDefault(p => p.Id == id)?.Layer
                ?? d.Koroks.FirstOrDefault(k => "korok:" + k.Id == id)?.Layer;
            if (l != null) { SetLayer(l); it = canvas.Items.FirstOrDefault(i => i.Id == id); }
        }
        if (it != null)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() => canvas.SetView(it.X, it.Z, Math.Max(canvas.Zoom, 6)), Avalonia.Threading.DispatcherPriority.Background);
            ShowDetail(it);
        }
        else if (canvas.Bounds.Width < 10) Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (Tk.P.Position is { } p && LayerOfSave(p) == layer) canvas.SetView(p[0], p[2], 4); else canvas.FitAll(); }, Avalonia.Threading.DispatcherPriority.Background);
    }
    public override void OnHidden() { if (Tk.P.Data != null) App.Totk.Changed -= Restyle; }
    protected override void OnLeft() => canvas.ReleaseTiles();
}
