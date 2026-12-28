using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using SlateCompanion.Longshot;
using SlateCompanion.UI.Views;

namespace SlateCompanion.UI.LongshotViews;

/// <summary>
/// The Ocarina of Time map: the game's own maps, made from the player's copy of Longshot (the world map, each area for
/// young and adult Link, each dungeon floor), with the checklists' entries pinned where the game places them; without
/// the game's files, Slate Companion's own drawings. Ticks are the same as the checklists'. Filters: categories, age,
/// night only, not ticked yet, and search.
/// </summary>
public sealed class LsMap : ViewBase
{
    readonly OotMapCanvas canvas = new();
    readonly ContentControl detail = new();
    readonly StackPanel here = new() { Spacing = 2 };
    readonly TextBlock title = Ui.Text("", "h2");
    readonly TextBlock counts = Ui.Text("", "muted small");
    readonly StackPanel floors = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
    readonly StackPanel ages = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
    readonly StackPanel variants = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
    readonly TextBlock gameCounts = Ui.Text("", "muted small");
    readonly ComboBox go = new() { MinWidth = 230 };
    Button back = null!;
    string? sheet, floorId, q;
    bool nightOnly;
    OotPin? pick;
    TextBlock noteText = null!;
    OotMaps.Floor? artFloor;                                  // the game's picture's floor (null: Slate Companion's drawing)
    readonly Dictionary<string, (double x, double y, bool rough)> placed = [];
    /// <summary>The game's marker each entry was put on (for the icon of what's in a chest).</summary>
    readonly Dictionary<string, LongshotGameMaps.Marker> placedOn = [];
    bool hooked;

    static OotMaps M => OotMaps.Default;
    static LongshotProgress P => Ls.P;

    /// <summary>Categories: each checklist list with entries on the map, in a colour of its own.</summary>
    public static readonly Dictionary<string, (string color, string glyph)> Kinds = new()
    {
        ["gs"] = ("#F2C94C", "M16 6c5 0 8 4 8 9s-3 9-8 9-8-4-8-9 3-9 8-9z M8 12l-5-3M8 17H3M8 21l-5 3M24 12l5-3M24 17h5M24 21l5 3"),
        ["poh"] = ("#FF7A90", "M16 27C6 20 4 14 4 10a6 6 0 0 1 12-2 6 6 0 0 1 12 2c0 4-2 10-12 17z M16 8v19"),
        ["hc"] = ("#FF4D6D", "M16 27C6 20 4 14 4 10a6 6 0 0 1 12-2 6 6 0 0 1 12 2c0 4-2 10-12 17z"),
        ["ft"] = ("#B7A6FF", "M16 4Q17.6 14.4 28 16Q17.6 17.6 16 28Q14.4 17.6 4 16Q14.4 14.4 16 4z"),
        ["poe"] = ("#7FE0D0", "M9 28V14a7 7 0 0 1 14 0v14l-3.5-3-3.5 3-3.5-3z M13 14h1M18 14h1"),
        ["bean"] = ("#9BE07F", "M10 22c0-6 4-12 12-12 0 8-6 12-12 12z M8 26l6-6"),
        ["gf"] = ("#F59CFF", "M16 4Q17.6 14.4 28 16Q17.6 17.6 16 28Q14.4 17.6 4 16Q14.4 14.4 16 4z M25 4v5M22.5 6.5h5"),
        ["song"] = ("#8FD3FF", "M12 24a3 3 0 1 1-3-3 M12 24V7l12-3v17 M24 21a3 3 0 1 1-3-3"),
        ["key"] = ("#E8D28A", "M9 16a5 5 0 1 0 10 0a5 5 0 1 0-10 0 M19 16h10 M25 16v4M28 16v3"),
        ["dg"] = ("#FFB36B", "M6 28V11h4v4h4V8h4v7h4v-4h4v17z"),
        ["sc"] = ("#C9A27A", "M8 20a8 6 0 0 1 16 0z M12 14l-2-5M20 14l2-5"),
        ["bt"] = ("#A8E6FF", "M13 4h6v4l3 4v14a2 2 0 0 1-2 2h-8a2 2 0 0 1-2-2V12l3-4z"),
        ["sq"] = ("#E9DCB8", "M9 4h14a2 2 0 0 1 2 2v20a2 2 0 0 1-2 2H9a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2z M11 10h10M11 15h10"),
        ["it"] = ("#F4D58D", "M10 12h12l2 15H8z M12 12a4 4 0 0 1 8 0"),
        ["eq"] = ("#9EC5FF", "M16 4l10 4v7c0 7-5 11-10 13C11 26 6 22 6 15V8z"),
        ["up"] = ("#A6E3A1", "M16 5l9 10h-6v12h-6V15H7z"),
        ["st"] = ("#7FD6FF", "M16 4l9 9-9 15-9-15z M7 13h18"),
        ["rw"] = ("#F2C94C", "M16 4l3.5 7.5 8 1-6 5.5 1.5 8-7-4-7 4 1.5-8-6-5.5 8-1z"),
        ["trade"] = ("#F7A8B8", "M6 11h17l-4-4 M26 21H9l4 4"),
        ["story"] = ("#E9DCB8", "M8 5h16v22l-8-5-8 5z"),
    };
    static (string color, string glyph) KindOf(string list) => Kinds.TryGetValue(list, out var k) ? k : ("#E9DCB8", "M16 6a10 10 0 1 0 0.01 0z");

    protected override Control Build()
    {
        var mapArea = new Grid();
        mapArea.Children.Add(canvas);
        var zoom = Ui.Stack(6, Ui.Button("+", () => canvas.ZoomBy(1.4), "small"), Ui.Button("−", () => canvas.ZoomBy(1 / 1.4), "small"), Ui.Button("Fit", canvas.Fit, "small"));
        zoom.HorizontalAlignment = HorizontalAlignment.Left; zoom.VerticalAlignment = VerticalAlignment.Top; zoom.Margin = new Thickness(14, 70, 14, 14);
        mapArea.Children.Add(zoom);

        back = Ui.Button("‹ Hyrule", () => Open(null), "small ghost");
        var top = Ui.Row(10, back, title, floors, ages, variants);
        var topBox = new Border { Child = top, Background = new SolidColorBrush(Color.Parse("#D90A0C1C")), CornerRadius = new CornerRadius(16), Padding = new Thickness(10, 6), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(14) };
        mapArea.Children.Add(topBox);
        noteText = Ui.Text("", "faint small");
        var note = new Border { Child = noteText, Background = new SolidColorBrush(Color.Parse("#B30A0C1C")), CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 4), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(14) };
        mapArea.Children.Add(note);

        // where to go: every map by name
        var all = M.Sheets.OrderBy(s => s.Kind == "dungeon").ThenBy(s => s.Name).ToList();
        go.ItemsSource = new[] { L10n.T("Hyrule (overview)") }.Concat(all.Select(s => L10n.T(s.Kind == "dungeon" ? "Dungeon: " + s.Name : s.Name))).ToList();
        go.SelectionChanged += (_, _) => { if (go.SelectedIndex == 0 && sheet != null) Open(null); else if (go.SelectedIndex > 0 && all[go.SelectedIndex - 1].Id != sheet) Open(all[go.SelectedIndex - 1].Id); };

        var list = Ui.Stack(4);
        var off = P.Settings.MapOff;
        foreach (var (lid, ltitle) in Lists())
        {
            var (color, glyph) = KindOf(lid);
            var cb = new CheckBox { IsChecked = !off.Contains(lid), Content = Ui.Row(8, new Image { Source = Icons.Drawn(glyph, Color.Parse(color)), Width = 18, Height = 18 }, Ui.Text(ltitle, "small")) };
            var id = lid;
            cb.IsCheckedChanged += (_, _) => { P.SaveSettings(s => { s.MapOff.Remove(id); if (cb.IsChecked != true) s.MapOff.Add(id); }); Redraw(); };
            list.Children.Add(cb);
        }
        var layers = Ui.Stack(4);
        foreach (var (lid, ltitle, color, glyph) in GameLayers)
        {
            var cb = new CheckBox { IsChecked = !off.Contains(lid), Content = Ui.Row(8, new Image { Source = Icons.Drawn(glyph, Color.Parse(color)), Width = 18, Height = 18 }, Ui.Text(ltitle, "small")) };
            var id = lid;
            cb.IsCheckedChanged += (_, _) => { P.SaveSettings(s => { s.MapOff.Remove(id); if (cb.IsChecked != true) s.MapOff.Add(id); }); Redraw(); };
            layers.Children.Add(cb);
        }
        var todo = new CheckBox { Content = Ui.Text("Only what's not ticked", "small"), IsChecked = P.Settings.MapTodoOnly };
        todo.IsCheckedChanged += (_, _) => { P.SaveSettings(s => s.MapTodoOnly = todo.IsChecked == true); Redraw(); };
        var night = new CheckBox { Content = Ui.Text("Only night ones", "small") };
        night.IsCheckedChanged += (_, _) => { nightOnly = night.IsChecked == true; Redraw(); };
        var search = Rows.SearchBox("Search the map…", s => { q = s.Length == 0 ? null : s; Redraw(); }, 260);

        var side = Ui.Stack(14,
            Ui.Stack(6, Ui.Text("GO TO", "h2"), go),
            Ui.Stack(6, Ui.Text("SHOW", "h2"), list, todo, night, search),
            Ui.Stack(6, Ui.Text("FROM YOUR GAME", "h2"), Ui.Text("Read from your copy of Longshot: everything the game places, tickable.", "faint small"), layers),
            Ui.Panel(detail, "panel glow"),
            Ui.Stack(6, Ui.Text("ON THIS MAP", "h2"), counts, gameCounts, here));
        var sideBorder = new Border { Width = 320, Child = new ScrollViewer { Content = new Border { Padding = new Thickness(14), Child = side } }, BorderBrush = Ui.Brush("Line"), BorderThickness = new Thickness(1, 0, 0, 0), Background = new SolidColorBrush(Color.Parse("#EB0A0C1C")) };
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,320") };
        g.Children.Add(mapArea);
        Grid.SetColumn(sideBorder, 1); g.Children.Add(sideBorder);

        canvas.PinClicked += p => { pick = p; ShowDetail(); };
        canvas.LinkClicked += l => Open(l.To, l.Floor);
        canvas.RegionClicked += r => Open(r.Id);
        detail.Content = Ui.Text("Pick a marker, or a place on Hyrule's map.", "muted");
        return g;
    }

    static IEnumerable<(string id, string title)> Lists() =>
        Ls.C.Groups.SelectMany(g => g.Lists).Where(l => l.Items.Any(e => e.OnMap || Spots().ContainsKey(l.Key(e)))).Select(l => (l.Id, l.Title));

    /// <summary>Where an entry is on the maps: its own, else (an item or a stone with no map of its own) where the game's files put it.</summary>
    static (string? map, string? floor) WhereOf(OotChecklists.List l, OotChecklists.Entry e)
    {
        if (e.OnMap) return (e.Map, e.Floor);
        return Spots().TryGetValue(l.Key(e), out var at) ? (at.sheet, at.floor) : (null, null);
    }

    static bool OnAMap(OotChecklists.List l, OotChecklists.Entry e) => WhereOf(l, e).map != null;

    protected override void OnShown(object? arg)
    {
        App.Longshot.Changed += Redraw;
        var gm = P.GameMaps;
        if (!hooked) { hooked = true; gm.Finished += () => Dispatcher.UIThread.Post(() => { Art.Clear(); if (IsVisible) Open(sheet, floorId); }); }
        P.PrepareGameMaps();
        if (arg is string key && Ls.C.All().FirstOrDefault(t => t.list.Key(t.entry) == key) is { list: not null } hit && OnAMap(hit.list, hit.entry))
        {
            var (hm, hf) = WhereOf(hit.list, hit.entry);
            Open(hm, hf);
            pick = canvas.Pins.FirstOrDefault(p => p.Key == key);
            canvas.Selected = pick;
            if (pick != null) canvas.CenterOn(pick.X, pick.Y);
            ShowDetail();
        }
        else if (arg is string sheetId && M.Get(sheetId) != null) Open(sheetId);
        else Open(P.Settings.MapSheet);
    }
    public override void OnHidden() => App.Longshot.Changed -= Redraw;

    /// <summary>Opens a sheet (null: the overview) at a floor.</summary>
    public void Open(string? id, string? floor = null)
    {
        var s = M.Get(id);
        sheet = s?.Id; floorId = s?.FloorFor(floor)?.Id;
        pick = null; canvas.Selected = null;
        if (P.Settings.MapSheet != sheet) P.SaveSettings(x => x.MapSheet = sheet);
        back.IsVisible = s != null;
        title.Text = L10n.T(s?.Name ?? "Hyrule");
        floors.Children.Clear();
        if (s != null && s.Floors.Length > 1)
            foreach (var f in s.Floors)
            {
                var fid = f.Id;
                floors.Children.Add(Ui.Button(f.Name.Length > 0 ? f.Name : f.Id, () => Open(sheet, fid), fid == floorId ? "small primary" : "small ghost"));
            }
        ages.Children.Clear();
        if (s?.Ages == true)
            foreach (var (a, label) in new[] { ((string?)null, "Both"), ("child", "Young"), ("adult", "Adult") })
            {
                var aa = a;
                ages.Children.Add(Ui.Button(label, () => { P.SaveSettings(x => x.MapAge = aa); Open(sheet, floorId); }, P.Settings.MapAge == a ? "small primary" : "small ghost"));
            }
        variants.Children.Clear();
        var all = M.Sheets.OrderBy(x => x.Kind == "dungeon").ThenBy(x => x.Name).ToList();
        var idx = s == null ? 0 : all.IndexOf(s) + 1;
        if (go.SelectedIndex != idx) go.SelectedIndex = idx;
        var fl = s?.FloorFor(floorId) ?? M.Overview;
        var regions = s == null ? M.Regions : null;
        artFloor = null; placed.Clear();
        canvas.Art = null; canvas.Paper = null; canvas.LinkIcon = null; canvas.Decor.Clear();
        var gm = P.GameMaps.Loaded;
        if (gm != null && s == null && gm.World != null && Bmp(gm.World.File) is { } world)
        {
            artFloor = new OotMaps.Floor("overview", "Hyrule", 1000, 1000.0 * gm.World.H / gm.World.W, [], [], []);
            regions = M.Regions.Where(r => WorldSpots.ContainsKey(r.Id)).Select(r => r with { Pts = [], Lx = WorldSpots[r.Id].x * 10, Ly = WorldSpots[r.Id].y * 10 * gm.World.H / gm.World.W * 1000.0 / 1000 }).ToArray();
            canvas.Art = world;
        }
        else if (gm != null && s != null && ImageFor(gm, s, fl.Id) is { } img && Bmp(img.shown.File) is { } pic)
        {
            artFloor = new OotMaps.Floor(fl.Id, fl.Name, 1000, 1000.0 * img.image.H / img.image.W, [], [], []);
            canvas.Art = pic;
            canvas.Paper = gm.Paper != null ? Bmp(gm.Paper) : null;
            canvas.LinkIcon = gm.Icons.TryGetValue("MapIconDoor_01", out var door) ? Bmp(door) : null;
            artFloor = artFloor with { Links = PlaceAll(gm, s, fl, img.image, img.age) };
            canvas.Decor.AddRange(decor);
            // the map's other pictures: the water levels, and how it looks later on
            if (gm.Variants.TryGetValue(img.baseKey, out var vs))
            {
                var opts = (s.Kind == "dungeon" ? vs : new[] { "" }.Concat(vs).ToList()).ToList();
                var cur = Chosen.GetValueOrDefault(img.baseKey) ?? opts[0];
                variants.Children.Add(Ui.Text(s.Id == "water-temple" ? "Water" : "Map", "faint small"));
                foreach (var v in opts)
                {
                    var vv = v; var bk = img.baseKey;
                    variants.Children.Add(Ui.Button(VariantName(v, s.Id), () => { Chosen[bk] = vv; Open(sheet, floorId); }, v == cur ? "small primary" : "small ghost"));
                }
            }
        }
        noteText.Text = artFloor != null
            ? L10n.T("The game's own map, made from your copy of Longshot.") + (placed.Values.Any(v => v.rough) ? (L10n.Chinese ? " 虚线标记为大致位置。" : " Dashed pins are placed roughly.") : "") + (s != null && s.Floors.Length > 1 ? (L10n.Chinese ? " 可使用上方按钮切换楼层。" : " Change floors with the buttons above, as in the game.") : "")
            : P.GameMaps.State == "building" ? (L10n.Chinese ? $"正在从你的 Longshot 副本提取游戏地图… {P.GameMaps.Progress:P0}" : $"Making the game's maps from your copy of Longshot… {P.GameMaps.Progress:P0}")
            : P.Install == null ? L10n.T("Slate Companion's own drawing. Choose your copy of Longshot in Play to see the game's own maps.")
            : P.GameMaps.State == "error" ? (L10n.Chinese ? $"当前为助手自带简图（无法提取游戏地图：{P.GameMaps.Message}）。" : "Slate Companion's own drawing (the game's maps couldn't be made: " + P.GameMaps.Message + ").")
            : L10n.T("Slate Companion's own drawing: not to scale, places are approximate.");
        if (P.GameMaps.State == "building") _ = WatchBuild();
        canvas.Show(artFloor ?? fl, regions, s?.Ages == true ? P.Settings.MapAge : null);
        detail.Content = Ui.Text(s == null ? "Pick a place on Hyrule's map." : "Pick a marker.", "muted");
        Redraw();
    }

    bool Shown(OotChecklists.List l, OotChecklists.Entry e)
    {
        if (P.Settings.MapOff.Contains(l.Id)) return false;
        if (P.Settings.MapTodoOnly && P.IsDone(l.Key(e))) return false;
        if (nightOnly && !e.Night) return false;
        var age = M.Get(sheet)?.Ages == true ? P.Settings.MapAge : null;
        if (age != null && e.Age != null && e.Age != age && e.Age != "either" && e.Age != "both") return false;
        if (q != null && !Ui.Norm(e.Name + " " + e.Where + " " + e.Note + " " + string.Join(' ', e.Needs)).Contains(Ui.Norm(q))) return false;
        return true;
    }

    void Redraw()
    {
        canvas.Pins.Clear();
        canvas.RegionCounts.Clear();
        here.Children.Clear();
        var entries = Ls.C.Groups.SelectMany(g => g.Lists).SelectMany(l => l.Items.Where(e => OnAMap(l, e)).Select(e => (l, e))).ToList();
        if (sheet == null)
        {
            foreach (var r in M.Regions)
            {
                var mine = entries.Where(t => M.RegionOf(WhereOf(t.l, t.e).map) == r.Id && !P.Settings.MapOff.Contains(t.l.Id)).ToList();
                canvas.RegionCounts[r.Id] = (mine.Count(t => P.IsDone(t.l.Key(t.e))), mine.Count);
            }
            var ov = entries.Where(t => !P.Settings.MapOff.Contains(t.l.Id)).ToList();
            counts.Text = L10n.Chinese ? $"海拉鲁全境已勾选 {ov.Count(t => P.IsDone(t.l.Key(t.e)))}/{ov.Count}" : $"{ov.Count(t => P.IsDone(t.l.Key(t.e)))} of {ov.Count} ticked across Hyrule";
            foreach (var r in M.Regions.OrderBy(r => r.Name))
            {
                var (d, t) = canvas.RegionCounts[r.Id];
                var id = r.Id;
                var b = Ui.Button(r.Name, () => Open(id), "small ghost"); b.HorizontalAlignment = HorizontalAlignment.Stretch;
                here.Children.Add(new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { b, Placed(Ui.Text($"{d}/{t}", d >= t && t > 0 ? "small mono" : "faint small mono"), 1) } });
            }
            canvas.InvalidateVisual();
            return;
        }
        var onSheet = entries.Where(t => WhereOf(t.l, t.e) is var w && w.map == sheet && (w.floor ?? M.Get(sheet)?.Floors.FirstOrDefault()?.Id) == floorId).ToList();
        var shown = onSheet.Where(t => Shown(t.l, t.e)).ToList();
        foreach (var (l, e) in shown)
        {
            var (color, glyph) = KindOf(l.Id);
            var key = l.Key(e);
            double x = e.X, y = e.Y; bool rough = false;
            if (artFloor != null) { if (!placed.TryGetValue(key, out var at)) continue; (x, y, rough) = at; }
            var done = P.IsDone(key);
            canvas.Pins.Add(new OotPin { Key = key, X = x, Y = y, Rough = rough, Color = Color.Parse(color), Icon = Icons.Drawn(glyph, Color.Parse("#14172E"), 3.2f), Done = done, Night = e.Night, Tag = (l, e), Art = artFloor != null ? GameIcon(l.Id, done) ?? EntryIcon(e.Id) ?? (placedOn.TryGetValue(key, out var on) && on.Ic != null ? Icon("item:" + on.Ic) : null) : null });
        }
        // what the game places here (chests, gossip stones, cows...), tickable on their own
        gameCounts.Text = "";
        if (artFloor != null)
        {
            var byLayer = new Dictionary<string, (int done, int total)>();
            foreach (var (layer, m, x, y) in gamePins)
            {
                if (P.Settings.MapOff.Contains(layer)) continue;
                var key = GameKey(m);
                var done = P.IsDone(key);
                if (P.Settings.MapTodoOnly && done) continue;
                if (q != null && !Ui.Norm((m.T ?? "") + " " + LayerTitle(layer)).Contains(Ui.Norm(q))) continue;
                if (nightOnly) continue;
                var (color, glyph) = GameLayerLook(layer);
                canvas.Pins.Add(new OotPin { Key = key, X = x, Y = y, Rough = false, Color = Color.Parse(color), Icon = Icons.Drawn(glyph, Color.Parse("#14172E"), 3.2f), Done = done, Tag = m, Art = GameArt(layer, m, done), Small = layer is "g-npc" or "g-silver" });
                var c = byLayer.GetValueOrDefault(layer);
                byLayer[layer] = (c.done + (done ? 1 : 0), c.total + 1);
            }
            gameCounts.Text = string.Join(" · ", GameLayers.Where(g => byLayer.ContainsKey(g.id)).Select(g => $"{L10n.T(LayerTitle(g.id))} {byLayer[g.id].done}/{byLayer[g.id].total}"));
        }
        if (pick != null) { pick = canvas.Pins.FirstOrDefault(p => p.Key == pick.Key); canvas.Selected = pick; }
        var whole = entries.Where(t => WhereOf(t.l, t.e).map == sheet).ToList();
        counts.Text = (L10n.Chinese ? $"此区域已勾选 {whole.Count(t => P.IsDone(t.l.Key(t.e)))}/{whole.Count}" : $"{whole.Count(t => P.IsDone(t.l.Key(t.e)))} of {whole.Count} ticked here")
            + (M.Get(sheet)!.Floors.Length > 1 ? (L10n.Chinese ? $" · 当前楼层 {onSheet.Count(t => P.IsDone(t.l.Key(t.e)))}/{onSheet.Count}" : $" · this floor {onSheet.Count(t => P.IsDone(t.l.Key(t.e)))}/{onSheet.Count}") : "");
        foreach (var (l, e) in shown.OrderBy(t => t.l.Title).ThenBy(t => t.e.Name))
        {
            var key = l.Key(e);
            var name = new Button { Content = Ls.Wrap(e.Name, "small"), Classes = { "ghost" }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(6, 3) };
            name.Click += (_, _) => { pick = canvas.Pins.FirstOrDefault(p => p.Key == key); canvas.Selected = pick; if (pick != null) canvas.CenterOn(pick.X, pick.Y); ShowDetail(); };
            var dot = new Image { Source = Icons.Drawn(KindOf(l.Id).glyph, Color.Parse(KindOf(l.Id).color)), Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
            here.Children.Add(new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*"), Children = { Ui.Check(key, Redraw), Placed(dot, 1), Placed(name, 2) } });
        }
        if (shown.Count == 0) here.Children.Add(Ui.Text(onSheet.Count == 0 ? "Nothing pinned here." : "Nothing here with these filters.", "muted small"));
        canvas.InvalidateVisual();
        if (pick != null) ShowDetail();
    }

    static Control Placed(Control c, int col) { Grid.SetColumn(c, col); return c; }

    // ------------------------------------------------------------------ the game's own maps

    /// <summary>Where the places are on the game's world map (percent across and down), read off the picture.</summary>
    internal static readonly Dictionary<string, (double x, double y)> WorldSpots = new()
    {
        ["desert-colossus"] = (16, 21), ["haunted-wasteland"] = (12, 33), ["gerudos-fortress"] = (19, 41), ["gerudo-valley"] = (23, 52),
        ["lake-hylia"] = (40, 84), ["lon-lon-ranch"] = (37, 54), ["hyrule-field"] = (48, 63), ["market"] = (40, 38),
        ["temple-of-time"] = (47, 31), ["hyrule-castle"] = (40, 25), ["death-mountain-trail"] = (57, 25), ["death-mountain-crater"] = (62, 10),
        ["goron-city"] = (63, 20), ["kakariko-village"] = (61, 43), ["graveyard"] = (76, 36), ["zoras-river"] = (61, 51),
        ["zoras-domain"] = (70, 46), ["zoras-fountain"] = (84, 44), ["kokiri-forest"] = (65, 69), ["lost-woods"] = (73, 58),
        ["sacred-forest-meadow"] = (83, 62),
    };

    /// <summary>The checklists' lists as the game's kinds of marker (a list not here is placed roughly).</summary>
    static readonly Dictionary<string, string> GameKinds = new()
    {
        ["gs"] = "gs", ["poh"] = "poh", ["hc"] = "hc", ["poe"] = "poe", ["sc"] = "scrub", ["gf"] = "gf", ["bean"] = "bean", ["ft"] = "ft",
    };

    /// <summary>What else the game places, shown from the player's own copy: each a layer of its own, tickable.</summary>
    internal static readonly (string id, string title, string color, string glyph)[] GameLayers =
    [
        ("g-chest", "Chests", "#D9B36A", "M5 13h22v13H5z M5 13l3-6h16l3 6 M14 16h4v4h-4z"),
        ("g-gossip", "Gossip Stones", "#B9C2CF", "M11 27V11a5 5 0 0 1 10 0v16z M13 16h6"),
        ("g-cow", "Cows", "#F0E6D2", "M8 12h16v10H8z M8 12l-4-4M24 12l4-4 M12 22v5M20 22v5"),
        ("g-silver", "Silver Rupees", "#D8DEE9", "M16 4l7 7v10l-7 7-7-7V11z"),
        ("g-scarecrow", "Scarecrow spots", "#C9A27A", "M16 5v22 M8 11h16 M12 5h8v5h-8z"),
        ("g-npc", "People", "#9FD3C7", "M16 5a5 5 0 1 0 0.01 0z M7 28c0-6 4-10 9-10s9 4 9 10z"),
    ];
    static string? LayerOf(string kind) => kind switch
    {
        "chest" => "g-chest", "gossip" => "g-gossip", "cow" => "g-cow", "silver" => "g-silver", "scarecrow" => "g-scarecrow", "npc" => "g-npc", _ => null,
    };
    static string LayerTitle(string layer) => GameLayers.FirstOrDefault(g => g.id == layer).title ?? layer;
    static (string color, string glyph) GameLayerLook(string layer) { var g = GameLayers.FirstOrDefault(x => x.id == layer); return (g.color ?? "#E9DCB8", g.glyph ?? ""); }
    /// <summary>A placement's tick: by the stage's own id for it, so it stays the same when the maps are made again.</summary>
    internal static string GameKey(LongshotGameMaps.Marker m) => "lsg:" + m.K + ":" + (m.H ?? $"{m.A}@{m.X:0.0000},{m.Y:0.0000}");

    Bitmap? GameArt(string layer, LongshotGameMaps.Marker m, bool done) => layer switch
    {
        "g-chest" => m.Ic != null && Icon("item:" + m.Ic) is { } ic ? ic : m.It is "Obj_Heart_Piece" ? Icon(done ? "MapIconCollectHeartPieceCheck_00" : "MapIconCollectHeartPiece_00") : Icon("MapIconTreasure_00"),
        _ => null,
    };

    /// <summary>The game's markers placed for checklist entries on this map (not shown again in the layers).</summary>
    readonly HashSet<LongshotGameMaps.Marker> claimed = new(ReferenceEqualityComparer.Instance);
    /// <summary>This map's game layers: each marker, where it's drawn.</summary>
    readonly List<(string layer, LongshotGameMaps.Marker m, double x, double y)> gamePins = [];

    /// <summary>
    /// Entries the game's files say who or what they're about, beyond the words in their names: (words in the entry,
    /// the game's actor or chest contents they mean).
    /// </summary>
    static readonly (System.Text.RegularExpressions.Regex words, System.Text.RegularExpressions.Regex actor)[] Aliases =
    [
        (new(@"\bsheik\b"), new(@"^Npc_Hylia_Sheik")), (new(@"\bsaria\b"), new(@"Saria")), (new(@"\bmalon\b|epona'?s song"), new(@"Malon")),
        (new(@"\bimpa\b|zelda'?s lullaby"), new(@"Impa|Zelda")), (new(@"windmill|song of storms"), new(@"^Npc_Hylia_009")),
        (new(@"ruto'?s letter|lakebed bottle"), new(@"^Obj_Bottle_Letter")), (new(@"ocarina of time|song of time"), new(@"^Obj_Ocarina_Time")),
        (new(@"skull kid"), new(@"^Npc_SkullKid")), (new(@"house of skulltula|tokens?\b"), new(@"^Npc_Hylia_02[4-9]|^Npc_SkullDad")),
        (new(@"rolling goron|bigger bomb bag|goron tunic"), new(@"DaruniaJr")), (new(@"king zora|prescription|zora tunic"), new(@"KingZora")),
        (new(@"\bfrogs?\b"), new(@"^Animal_Frog")), (new(@"damp[eé]"), new(@"Dampe")), (new(@"\btalon\b|super cucco|cucco.?findin"), new(@"Talon")),
        (new(@"\bingo\b"), new(@"Ingo")), (new(@"\bfado\b|odd poultice"), new(@"Fado")), (new(@"\bmido\b"), new(@"Mido")),
        (new(@"running man|marathon|bunny hood"), new(@"RunningMan")), (new(@"bonooru|scarecrow"), new(@"Bonooru|^Npc_Pierre$")),
        (new(@"biggoron|eye drops|receipt|broken goron sword"), new(@"Biggoron")), (new(@"medigoron|giant'?s knife"), new(@"Medigoron")),
        (new(@"cucco lady|pocket egg|pocket cucco"), new(@"^Npc_Hylia_049")), (new(@"granny|odd mushroom|potion shop"), new(@"^Npc_Hylia_053|^Npc_Hylia_020")),
        (new(@"lake scientist|lakeside lab|eyeball frog|golden scale|fishing"), new(@"^Npc_Hylia_045|Fishman")),
        (new(@"poe collector|ghost shop|big poe"), new(@"^Npc_Hylia_048")), (new(@"happy mask|mask shop|keaton|mask of truth"), new(@"^Npc_Hylia_023")),
        (new(@"bean seller|magic beans? from"), new(@"^Npc_Hylia_047")), (new(@"master craftsman|poacher'?s saw|carpenter"), new(@"^Npc_Hylia_012")),
        (new(@"carpet"), new(@"^Npc_Hylia_044")), (new(@"nabooru"), new(@"Nabooru")), (new(@"darunia|goron'?s bracelet"), new(@"Darunia_")),
        (new(@"richard|dog lady"), new(@"Richard")), (new(@"cojiro|odd mushroom man"), new(@"Cojiro|Grog")),
        (new(@"silver scale|diving game"), new(@"^Npc_Zora_KingZora|^Npc_Zora_00")),
    ];

    /// <summary>Items with no map of their own that the game's files place: (entry id, the chest contents or actor that is it, the sheet).</summary>
    internal static readonly (string id, string actor, string? sheet)[] ItemSpots =
    [
        ("it-fairy-slingshot", "chest:Item_Range_SlingShot", null), ("it-boomerang", "chest:Item_Boomerang", null), ("it-lens-of-truth", "chest:Item_GlassTruth", null),
        ("it-hookshot", "chest:Item_Hookshot", null), ("it-longshot", "chest:Item_Longshot", null), ("it-fairy-bow", "chest:Item_Range_Bow", null),
        ("it-megaton-hammer", "chest:Item_Hammer", null), ("it-ice-arrows", "chest:Item_Arrow_Ice", null), ("it-bombs", "chest:Item_BombBag_Small", null),
        ("eq-kokiri-sword", "chest:Item_Sword_Kokiri", "kokiri-forest"), ("eq-mirror-shield", "chest:Item_Shield_Mirror", null), ("eq-iron-boots", "chest:Item_HeavyBoot", null),
        ("eq-hover-boots", "chest:Item_HoverBoot", null), ("eq-deku-shield", "npc:^Npc_Kokiri_001_Shop", "kokiri-forest"),
        ("eq-hylian-shield", "chest:TBox_Shield_Hylian", "graveyard"), ("it-fairy-ocarina", "npc:Saria", "kokiri-forest"), ("it-ocarina-of-time", "item:^Obj_Ocarina_Time", null),
        ("it-magic-beans", "npc:^Npc_Hylia_047", null), ("it-bombchus", "npc:^Npc_Hylia_021", null), ("it-echo-gem", "npc:^Npc_Hylia_024", null),
        ("it-dins-fire", "gf", "death-mountain-trail"), ("it-farores-wind", "gf", "zoras-fountain"), ("it-nayrus-love", "gf", "desert-colossus"),
        ("eq-giants-knife-or-biggorons-sword", "npc:Biggoron", null), ("eq-goron-tunic", "npc:DaruniaJr", null), ("eq-zora-tunic", "npc:KingZora_adult", null),
        ("st-kokiri-emerald", "door:inside-the-deku-tree", null), ("st-goron-ruby", "door:dodongos-cavern", null), ("st-zora-sapphire", "door:inside-jabu-jabus-belly", null),
        ("st-forest-medallion", "door:forest-temple", null), ("st-fire-medallion", "door:fire-temple", null), ("st-water-medallion", "door:water-temple", null),
        ("st-shadow-medallion", "door:shadow-temple", null), ("st-spirit-medallion", "door:spirit-temple", null),
    ];

    static Dictionary<string, (string sheet, string floor, LongshotGameMaps.Marker m)>? spots;
    static LongshotGameMaps.Data? spotsFor;

    /// <summary>Entries with no map of their own, where the game's files place them (worked out once per build of the maps).</summary>
    static Dictionary<string, (string sheet, string floor, LongshotGameMaps.Marker m)> Spots()
    {
        var gm = P.GameMaps.Loaded;
        if (gm == null) return [];
        if (spots != null && ReferenceEquals(spotsFor, gm)) return spots;
        var r = new Dictionary<string, (string, string, LongshotGameMaps.Marker)>();
        var all = Ls.C.All().ToDictionary(t => t.entry.Id, t => t, StringComparer.Ordinal);
        foreach (var (id, actor, sheetId) in ItemSpots)
        {
            if (!all.TryGetValue(id, out var t) || t.entry.OnMap) continue;
            var (kind, pat) = actor.Contains(':') ? (actor[..actor.IndexOf(':')], actor[(actor.IndexOf(':') + 1)..]) : (actor, "");
            foreach (var (key, list) in gm.Markers.OrderBy(kv => kv.Key.EndsWith("/child", StringComparison.Ordinal) ? 0 : 1))
            {
                var parts = key.Split('/');
                if (sheetId != null && parts[0] != sheetId) continue;
                var m = list.FirstOrDefault(m => kind switch
                {
                    "chest" => m.K == "chest" && m.It == pat,
                    "npc" => m.K == "npc" && System.Text.RegularExpressions.Regex.IsMatch(m.A, pat),
                    "item" => m.K == "item" && System.Text.RegularExpressions.Regex.IsMatch(m.A, pat),
                    "gf" => m.K == "gf" || m.K == "facility" && m.Icon == 11,
                    "door" => m.K == "entrance" && m.To == pat && parts[1] == "main",
                    _ => false,
                });
                if (m == null) continue;
                r[t.list.Key(t.entry)] = (parts[0], parts[1], m);
                break;
            }
        }
        spotsFor = gm;
        return spots = r;
    }

    static readonly Dictionary<string, Bitmap?> Art = [];

    /// <summary>A picture from the game's maps (kept while the app runs).</summary>
    static Bitmap? Bmp(string file)
    {
        if (Art.TryGetValue(file, out var b)) return b;
        try { b = new Bitmap(P.GameMaps.PathOf(file)); }
        catch (Exception e) { Log.Warn($"longshot/game/{file} couldn't be read: {e.Message}"); b = null; }
        return Art[file] = b;
    }

    /// <summary>The order of the pause menu's song icons (OcarinaMelodyIcon_NN) and stone and medallion icons (DataFileImportantIcon_NN).</summary>
    static readonly string[] SongOrder = ["zeldas-lullaby", "eponas-song", "sarias-song", "suns-song", "song-of-time", "song-of-storms", "scarecrows-song",
        "minuet-of-forest", "bolero-of-fire", "serenade-of-water", "nocturne-of-shadow", "requiem-of-spirit", "prelude-of-light"];
    static readonly string[] StoneOrder = ["kokiri-emerald", "goron-ruby", "zora-sapphire", "light-medallion", "forest-medallion", "fire-medallion",
        "water-medallion", "shadow-medallion", "spirit-medallion"];

    /// <summary>An entry's own icon from the game: a song's, a stone's or medallion's, a boss's for its heart.</summary>
    internal static string? EntryIconName(string id) =>
        id.StartsWith("song-", StringComparison.Ordinal) && Array.IndexOf(SongOrder, id[5..]) is >= 0 and var si ? $"OcarinaMelodyIcon_{si:00}"
        : id.StartsWith("st-", StringComparison.Ordinal) && Array.IndexOf(StoneOrder, id[3..]) is >= 0 and var ti ? $"DataFileImportantIcon_{ti:00}"
        : id.StartsWith("hc-", StringComparison.Ordinal) && id.EndsWith("-boss-container", StringComparison.Ordinal) ? "MapIconBoss_01"
        : null;
    static Bitmap? EntryIcon(string id) => EntryIconName(id) is { } n ? Icon(n) : null;

    Bitmap? GameIcon(string list, bool done) => list switch
    {
        "gs" => Icon(done ? "MapIconCollectSkullSignCheck_00" : "MapIconCollectSkullSign_00"),
        "poh" => Icon(done ? "MapIconCollectHeartPieceCheck_00" : "MapIconCollectHeartPiece_00"),
        "gf" => Icon("MapIconGreatFairy_00"),
        "bean" => Icon("MapIconMagicBean_00"),
        _ => null,
    };
    static Bitmap? Icon(string name) => P.GameMaps.Loaded?.Icons.TryGetValue(name, out var f) == true ? Bmp(f) : null;

    /// <summary>The game's picture for a sheet's floor, for the age shown (a field without one for that age: the other).</summary>
    static (LongshotGameMaps.Image image, string age, LongshotGameMaps.Image shown, string baseKey)? ImageFor(LongshotGameMaps.Data gm, OotMaps.Sheet s, string floor)
    {
        (LongshotGameMaps.Image, string, LongshotGameMaps.Image, string) With(string key, LongshotGameMaps.Image img, string age)
        {
            // the picture chosen among its variants (the markers are the same on each)
            var v = Chosen.GetValueOrDefault(key);
            if (s.Kind == "dungeon" && gm.Variants.TryGetValue(key, out var vs) && v == vs[0]) v = null;
            return (img, age, v is { Length: > 0 } && gm.Images.TryGetValue(key + "~" + v, out var alt) ? alt : img, key);
        }
        if (s.Kind == "dungeon") return gm.Images.TryGetValue($"{s.Id}/{floor}/all", out var d) ? With($"{s.Id}/{floor}/all", d, "all") : null;
        var want = P.Settings.MapAge ?? "child";
        foreach (var age in new[] { want, want == "child" ? "adult" : "child" })
            if (gm.Images.TryGetValue($"{s.Id}/main/{age}", out var i)) return With($"{s.Id}/main/{age}", i, age);
        return null;
    }

    /// <summary>The picture chosen for a map with variants (by its key; null: the first).</summary>
    static readonly Dictionary<string, string> Chosen = [];

    /// <summary>A variant's name on its button: the Water Temple's levels, and how a place or room looks later.</summary>
    internal static string VariantName(string v, string sheetId)
    {
        if (v.Length == 0) return "As it starts";
        if (v == "01" || v == "02" || v == "03") return v == "01" ? "Later on" : "Later on " + int.Parse(v);
        var parts = v.Split('_');
        var lv = parts.FirstOrDefault(x => x.StartsWith("Lv", StringComparison.Ordinal)) switch { "Lv1" => "Low", "Lv2" => "Middle", "Lv3" => "High", _ => null };
        var st = parts.FirstOrDefault(x => x.StartsWith("State", StringComparison.Ordinal)) is { } sx && int.TryParse(sx[5..], out var n) ? n : 0;
        var stName = st == 0 ? null : st == 1 ? "changed" : "changed " + st;
        return lv != null ? (stName == null ? lv : lv + ", " + stName) : stName == null ? "As it starts" : char.ToUpper(stName[0]) + stName[1..];
    }

    /// <summary>Facilities (the game's map icons for shops, minigames, fountains) an entry's words point at.</summary>
    static readonly (System.Text.RegularExpressions.Regex words, int[] types)[] FacilityWords =
    [
        (new(@"shooting gallery"), [20, 21]), (new(@"bombchu bowling"), [22]), (new(@"treasure chest (shop|game)|chest game"), [23]),
        (new(@"house of skulltula|skulltula house|skulltula reward|tokens?\b"), [24]), (new(@"damp[eé] (s )?(race|heart)|race (with )?damp"), [5]),
        (new(@"grave.?dig|digging|damp[eé]"), [26]), (new(@"diving"), [27]), (new(@"fishing"), [28]), (new(@"granny|potion shop|potion"), [29, 16, 17]),
        (new(@"skull kid"), [31]), (new(@"running man|marathon"), [32]), (new(@"bean (seller|salesman)|magic beans? from"), [34]),
        (new(@"carpenter"), [35, 36, 37, 38]), (new(@"\bfrogs?\b"), [6]), (new(@"horseback archery"), [7]), (new(@"cucco|anju"), [8]),
        (new(@"horse race|\bingo\b"), [9]), (new(@"happy mask|mask shop"), [1]), (new(@"bazaar"), [18, 19]), (new(@"gerudo training|proving grounds|training (area|ground)"), [3]),
        (new(@"bombchu shop"), [4]), (new(@"kokiri shop"), [13]), (new(@"goron shop"), [14]), (new(@"zora shop"), [15]),
        (new(@"great fairy|fairy fountain"), [11]), (new(@"deku theater|forest stage"), [33]),
    ];

    /// <summary>The game's facility icons on this map (drawn under the pins, as the game shows them).</summary>
    readonly List<(double x, double y, Bitmap icon)> decor = [];

    /// <summary>
    /// Where this floor's entries go on the game's picture: each on the nearest of the game's own markers of its kind
    /// (from where Slate Companion's drawing has it, stretched over the picture's land); a dungeon on its entrance; a
    /// shop, minigame or fountain on the game's icon for it; a grotto's on the nearest grotto; else roughly, on the land.
    /// Returns the floor's exits on the game's entrances to where they lead.
    /// </summary>
    OotMaps.Link[] PlaceAll(LongshotGameMaps.Data gm, OotMaps.Sheet s, OotMaps.Floor ours, LongshotGameMaps.Image img, string age)
    {
        double W = 1000, H = 1000.0 * img.H / img.W;
        var pts = ours.Shapes.SelectMany(x => x.Pts).Where(p => p.Length >= 2).ToList();
        double ol = pts.Count > 0 ? pts.Min(p => p[0]) : 0, or = pts.Count > 0 ? pts.Max(p => p[0]) : ours.W;
        double ot = pts.Count > 0 ? pts.Min(p => p[1]) : 0, ob = pts.Count > 0 ? pts.Max(p => p[1]) : ours.H;
        if (or - ol < 1) { ol = 0; or = ours.W; }
        if (ob - ot < 1) { ot = 0; ob = ours.H; }
        var L = img.Land;
        (double x, double y) To(double x, double y)
        {
            var (nx, ny) = img.Nearest(L[0] + (x - ol) / (or - ol) * (L[2] - L[0]), L[1] + (y - ot) / (ob - ot) * (L[3] - L[1]));
            return (nx * W, ny * H);
        }
        double Dist(LongshotGameMaps.Marker m, double x, double y) => Math.Sqrt((m.X * W - x) * (m.X * W - x) + (m.Y * H - y) * (m.Y * H - y));

        List<LongshotGameMaps.Marker> Pool(string? entryAge)
        {
            if (s.Kind == "dungeon") return gm.Markers.GetValueOrDefault($"{s.Id}/{ours.Id}/all") ?? [];
            var a = entryAge == "adult" ? "adult" : entryAge == "child" ? "child" : age;
            return gm.Markers.GetValueOrDefault($"{s.Id}/main/{a}") ?? gm.Markers.GetValueOrDefault($"{s.Id}/main/{(a == "child" ? "adult" : "child")}") ?? [];
        }
        var shown = Pool(null);

        var first = s.Floors.FirstOrDefault()?.Id;
        claimed.Clear(); gamePins.Clear(); placedOn.Clear();
        var spotted = Spots();
        var here = Ls.C.Groups.SelectMany(g => g.Lists).SelectMany(l => l.Items.Where(e => WhereOf(l, e) is var w && w.map == s.Id && (w.floor ?? first) == ours.Id).Select(e => (l, e))).ToList();
        var used = new HashSet<LongshotGameMaps.Marker>(ReferenceEqualityComparer.Instance);
        var pairs = new List<(double d, string key, LongshotGameMaps.Marker m)>();
        var rough = new List<(OotChecklists.List l, OotChecklists.Entry e, double x, double y)>();
        foreach (var (l, e) in here)
        {
            if (!e.OnMap && spotted.TryGetValue(l.Key(e), out var sp))
            {
                // placed by the game's files (an item in its chest, a stone at its dungeon's door): the marker on this
                // picture with the same id, or the same thing
                var mm = shown.FirstOrDefault(m => m.H != null && m.H == sp.m.H) ?? Pool(null).Concat(Pool("adult")).FirstOrDefault(m => m.K == sp.m.K && m.A == sp.m.A && m.It == sp.m.It);
                if (mm != null) { placed[l.Key(e)] = (mm.X * W, mm.Y * H, false); claimed.Add(mm); placedOn[l.Key(e)] = mm; continue; }
            }
            if (!e.OnMap) continue;
            var (fx, fy) = To(e.X, e.Y);
            placed[l.Key(e)] = (fx, fy, true);
            rough.Add((l, e, fx, fy));
            if (!GameKinds.TryGetValue(l.Id, out var kind)) continue;
            foreach (var m in Pool(e.Age).Where(m => m.K == kind)) pairs.Add((Dist(m, fx, fy), l.Key(e), m));
        }
        foreach (var (d, key, m) in pairs.OrderBy(p => p.d))
        {
            if (d > W * 0.45 && m.K != "hc" || !placed[key].rough || used.Contains(m)) continue;   // (a boss's heart: one per dungeon, wherever)
            used.Add(m); claimed.Add(m); placedOn[key] = m;
            placed[key] = (m.X * W, m.Y * H, false);
        }

        foreach (var (l, e, fx, fy) in rough)
        {
            var key = l.Key(e);
            if (!placed[key].rough) continue;
            // (no age given: this age's placements, then the other's, the same place)
            var pool = e.Age is "child" or "adult" ? Pool(e.Age) : Pool(age).Concat(Pool(age == "child" ? "adult" : "child")).ToList();
            var text = Ui.Norm(e.Name + " " + e.Where + " " + e.Note);
            var low = (e.Name + " " + e.Note).ToLowerInvariant();
            LongshotGameMaps.Marker? at = null;
            // an item in a chest here: the chest with it (by the game's name for what's inside)
            if (l.Id is "up" or "it" or "eq" or "bt")
                at = pool.Where(m => m.K == "chest" && m.T is { Length: > 3 } t && !Common(m.It) && Ui.Norm(e.Name).Contains(Ui.Norm(t))).OrderBy(m => Dist(m, fx, fy)).FirstOrDefault();
            // who it's about: a person (or thing) the game names, by the words for them
            if (at == null)
                foreach (var (words, actor) in Aliases)
                    if (words.IsMatch(low) && pool.Where(m => m.K is "npc" or "item" or "frog" && actor.IsMatch(m.A)).OrderBy(m => Dist(m, fx, fy)).FirstOrDefault() is { } who) { at = who; break; }
            if (at == null)
                at = pool.Where(m => m.K == "npc" && m.T is { Length: > 3 } t && t != "Shop Owner" && text.Contains(Ui.Norm(t))).OrderBy(m => Dist(m, fx, fy)).FirstOrDefault();
            // Sheik's songs: where he teaches them, at the warp pad the song leads to (Nocturne: by the well)
            if (at == null && l.Id == "song" && low.Contains("sheik"))
                at = low.Contains("nocturne") ? pool.FirstOrDefault(m => m.K == "entrance" && m.To == "bottom-of-the-well") : pool.Where(m => m.K == "warp").OrderBy(m => Dist(m, fx, fy)).FirstOrDefault();
            // won in a dungeon (its reward, a chest inside): at its door here
            if (at == null && l.Id is "up" or "it" or "eq" or "bt" && DungeonIn(e.Note) is { } dgId)
                at = pool.Where(m => m.K == "entrance" && m.To == dgId).OrderBy(m => Dist(m, fx, fy)).FirstOrDefault();
            // soft soil (a bean's spot): the game's soil here; a business scrub: the nearest scrub
            if (at == null && low.Contains("soft soil"))
                at = pool.Where(m => m.K == "bean").OrderBy(m => Dist(m, fx, fy)).FirstOrDefault();
            if (at == null && low.Contains("business scrub"))
                at = pool.Where(m => m.K == "scrub" && !used.Contains(m)).OrderBy(m => Dist(m, fx, fy)).FirstOrDefault();
            // a dungeon: its entrance here
            if (l.Id == "dg")
                at = pool.Where(m => m.K == "entrance" && m.To != null && M.Get(m.To) is { } to && text.Contains(Ui.Norm(to.Name))).OrderBy(m => Dist(m, fx, fy)).FirstOrDefault()
                    // (a door the game doesn't say leads where, with the dungeon icon: the nearest)
                    ?? pool.Where(m => m.K == "entrance" && m.To == null && m.Icon == 1 && !used.Contains(m)).OrderBy(m => Dist(m, fx, fy)).FirstOrDefault();
            if (at?.K == "entrance" && l.Id == "dg") used.Add(at);
            // a shop, minigame, fountain...: the game's icon for it
            if (at == null)
                foreach (var (words, types) in FacilityWords)
                    if (words.IsMatch(text) && pool.Where(m => m.K == "facility" && types.Contains(m.Icon)).OrderBy(m => Dist(m, fx, fy)).FirstOrDefault() is { } fac) { at = fac; break; }
            // in a grotto: the nearest grotto not taken
            if (at == null && text.Contains("grotto"))
                at = pool.Where(m => m.K == "grotto" && !used.Contains(m)).OrderBy(m => Dist(m, fx, fy)).FirstOrDefault();
            if (at != null) { if (at.K == "grotto") used.Add(at); claimed.Add(at); placedOn[key] = at; placed[key] = (at.X * W, at.Y * H, false); }
        }

        // in a dungeon, what's left of a kind the game places on another floor than Slate Companion's drawing: on a
        // marker of that kind on a floor with more of them than entries for it (all floors share the dungeon's frame)
        if (s.Kind == "dungeon")
            foreach (var (l, e, fx, fy) in rough)
            {
                var key = l.Key(e);
                if (!placed[key].rough || !GameKinds.TryGetValue(l.Id, out var kind)) continue;
                var spare = s.Floors.Where(f => f.Id != ours.Id).SelectMany(f =>
                {
                    var ms = (gm.Markers.GetValueOrDefault($"{s.Id}/{f.Id}/all") ?? []).Where(m => m.K == kind).ToList();
                    int n = Ls.C.Groups.SelectMany(g => g.Lists).Where(x => x.Id == l.Id).SelectMany(x => x.Items).Count(x => x.Map == s.Id && (x.Floor ?? s.Floors[0].Id) == f.Id);
                    return ms.Count > n ? ms : [];
                });
                if (spare.Where(m => !used.Contains(m)).OrderBy(m => Dist(m, fx, fy)).FirstOrDefault() is { } sm)
                { used.Add(sm); placedOn[key] = sm; placed[key] = (sm.X * W, sm.Y * H, false); }
            }

        // the game's own layers: what it places here that no entry took
        foreach (var m in shown)
            if (LayerOf(m.K) is { } layer && !claimed.Contains(m) && (m.K != "npc" || m.T != null))
                gamePins.Add((layer, m, m.X * W, m.Y * H));

        // pins on one spot: fanned out around it
        foreach (var g in placed.GroupBy(kv => (Math.Round(kv.Value.x / 6), Math.Round(kv.Value.y / 6))).Where(g => g.Count() > 1).ToList())
        {
            var list = g.OrderBy(kv => kv.Key, StringComparer.Ordinal).ToList();
            for (int i = 0; i < list.Count; i++)
            {
                double a = 2 * Math.PI * i / list.Count - Math.PI / 2, r = 9 + 2.2 * list.Count;
                var v = list[i].Value;
                placed[list[i].Key] = (v.x + r * Math.Cos(a), v.y + r * Math.Sin(a), v.rough);
            }
        }

        decor.Clear();
        foreach (var m in shown.Where(m => m.K == "facility"))
            if (LongshotGameMaps.FacilityIcon(m.Icon) is { } name && Icon(name) is { } bmp) decor.Add((m.X * W, m.Y * H, bmp));

        // exits: on the game's entrance to where each leads
        var links = new List<OotMaps.Link>();
        var taken = new HashSet<LongshotGameMaps.Marker>(ReferenceEqualityComparer.Instance);
        foreach (var lk in ours.Links.Where(x => x.To != s.Id))   // (between floors: the floor buttons; the game marks no stairs)
        {
            var (fx, fy) = To(lk.X, lk.Y);
            var door = Pool(lk.Age).Where(m => m.K == "entrance" && m.To == lk.To && !taken.Contains(m)).OrderBy(m => Dist(m, fx, fy)).FirstOrDefault();
            if (door != null) { taken.Add(door); (fx, fy) = (door.X * W, door.Y * H); }
            // no door to it, but a place in the same stage (the ranch and the lake are in the field's): where the
            // placements both maps show are
            else if (gm.Markers.Where(kv => kv.Key.StartsWith(lk.To + "/main/", StringComparison.Ordinal)).SelectMany(kv => kv.Value).Select(m => m.H).OfType<string>().ToHashSet() is { Count: > 0 } theirs
                && Pool(lk.Age).Where(m => m.H != null && theirs.Contains(m.H) && !m.In).ToList() is { Count: >= 3 } both)
            {
                var (nx, ny) = img.Nearest(both.Average(m => m.X), both.Average(m => m.Y));
                (fx, fy) = (nx * W, ny * H);
            }
            links.Add(lk with { X = fx, Y = fy });
        }
        return links.ToArray();
    }

    /// <summary>The dungeon a note names (its words as players say them), as its sheet.</summary>
    static string? DungeonIn(string? note)
    {
        if (note == null) return null;
        var n = note.ToLowerInvariant();
        foreach (var (w, id) in new[] { ("deku tree", "inside-the-deku-tree"), ("dodongo", "dodongos-cavern"), ("jabu", "inside-jabu-jabus-belly"), ("forest temple", "forest-temple"),
            ("fire temple", "fire-temple"), ("water temple", "water-temple"), ("shadow temple", "shadow-temple"), ("spirit temple", "spirit-temple"),
            ("bottom of the well", "bottom-of-the-well"), ("ice cavern", "ice-cavern"), ("ganon's castle", "ganons-castle"), ("ganons castle", "ganons-castle"),
            ("training ground", "gerudo-training-ground") })
            if (n.Contains(w)) return id;
        return null;
    }

    /// <summary>Contents too common to stand for an entry (rupees, keys, maps, ammunition).</summary>
    static bool Common(string? it) => it == null || System.Text.RegularExpressions.Regex.IsMatch(it, "Rupee|Dungeon_|ScrubBusinessSeed|DekuNut|DekuStick|Bomb(chu)?(Bundle)?(_Small)?$|^Item_Bomb$|Arrow(Bundle)|MagicJar|Heart_Piece");

    bool watching;
    async Task WatchBuild()
    {
        if (watching) return;
        watching = true;
        while (P.GameMaps.State == "building")
        {
            await Task.Delay(500);
            if (artFloor == null && noteText != null) noteText.Text = L10n.Chinese ? $"正在从你的 Longshot 副本提取游戏地图… {P.GameMaps.Progress:P0}" : $"Making the game's maps from your copy of Longshot… {P.GameMaps.Progress:P0}";
        }
        watching = false;
    }

    void ShowDetail()
    {
        if (pick?.Tag is LongshotGameMaps.Marker gmk)
        {
            var layer = LayerOf(gmk.K) ?? "";
            var title = gmk.K switch
            {
                "chest" => gmk.T != null ? "Chest: " + gmk.T : "Chest",
                "npc" => gmk.T ?? "Someone",
                "gossip" => "Gossip Stone",
                "cow" => "Cow",
                "silver" => "Silver Rupee",
                "scarecrow" => "Scarecrow spot",
                _ => LayerTitle(layer),
            };
            var gs = Ui.Stack(8, Ui.Row(8, Ui.Check(GameKey(gmk), Redraw), Ls.Wrap(title, "h3")), Ui.Text(L10n.T(LayerTitle(layer)) + (L10n.Chinese ? " · 提取自你的游戏副本" : " · from your copy of the game"), "muted small"));
            var gt = Ui.Row(6);
            if (gmk.In) gt.Children.Add(Ui.Tag("inside: a grotto, house or room here"));
            if (gt.Children.Count > 0) gs.Children.Add(new WrapPanel { Children = { gt } });
            if (gmk.K == "cow") gs.Children.Add(Ls.Wrap("Play Epona's Song to it for milk.", "small"));
            if (gmk.K == "scarecrow") gs.Children.Add(Ls.Wrap("Play the Scarecrow's Song here as an adult and Pierre appears.", "small"));
            if (gmk.K == "gossip") gs.Children.Add(Ls.Wrap("Wear the Mask of Truth to hear it; play a song to it for a fairy.", "small"));
            detail.Content = gs;
            return;
        }
        if (pick?.Tag is not ValueTuple<OotChecklists.List, OotChecklists.Entry> t) { detail.Content = Ui.Text("Pick a marker.", "muted"); return; }
        var (l, e) = t;
        var key = l.Key(e);
        var s = Ui.Stack(8, Ui.Row(8, Ui.Check(key, Redraw), Ls.Wrap(e.Name, "h3")), Ui.Text(l.Title, "muted small"));
        var tags = Ui.Row(6);
        if (Ls.AgeName(e.Age) is { Length: > 0 } age) tags.Children.Add(Ui.Tag(age));
        if (e.Night) tags.Children.Add(Ui.Tag("night"));
        if (e.Remake == "moved") tags.Children.Add(Ui.Tag("moved in the Remake", "orange"));
        if (e.Remake == "new") tags.Children.Add(Ui.Tag("new in the Remake", "orange"));
        if (e.Verify) tags.Children.Add(Ui.Tag("to check", "orange"));
        if (tags.Children.Count > 0) s.Children.Add(new WrapPanel { Children = { tags } });
        if (e.Where != null) s.Children.Add(Ui.Row(8, Ui.Text("Where", "faint small"), Ui.Text(L10n.T(e.Where) + (e.Floor != null && M.Get(e.Map)?.Floors.Length > 1 ? " · " + e.Floor : ""), "small")));
        if (e.Needs.Length > 0) s.Children.Add(Ui.Row(8, Ui.Text("Needs", "faint small"), Ls.Wrap(string.Join(", ", e.Needs), "small")));
        if (e.Note != null) s.Children.Add(Ls.Wrap(e.Note, "small"));
        s.Children.Add(Ui.Button("Open in its checklist", () => App.Main.Go(GroupOf(l), key), "small ghost"));
        detail.Content = s;
    }

    static string GroupOf(OotChecklists.List l) => Ls.C.Groups.First(g => g.Lists.Contains(l)).Id;

    // ------------------------------------------------------------------ for --play-check

    public OotMapCanvas Canvas => canvas;
    /// <summary>The entries on this map placed roughly (no spot of the game's found for them).</summary>
    public IEnumerable<string> RoughKeys => placed.Where(kv => kv.Value.rough).Select(kv => kv.Key);
    public string? SheetId => sheet;
    public string? FloorId => floorId;
}
