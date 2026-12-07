using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SlateCompanion.Longshot;
using SlateCompanion.UI.Views;

namespace SlateCompanion.UI.LongshotViews;

/// <summary>
/// The Ocarina of Time map: Slate Companion's own drawings (an overview of Hyrule, a map per area with child and adult
/// versions where they differ, and a map per dungeon floor), with the checklists' entries pinned on them. Ticks are the
/// same as the checklists'. Filters: categories, age, night only, not ticked yet, and search.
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
    readonly ComboBox go = new() { MinWidth = 230 };
    Button back = null!;
    string? sheet, floorId, q;
    bool nightOnly;
    OotPin? pick;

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
        var top = Ui.Row(10, back, title, floors, ages);
        var topBox = new Border { Child = top, Background = new SolidColorBrush(Color.Parse("#D90A0C1C")), CornerRadius = new CornerRadius(16), Padding = new Thickness(10, 6), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(14) };
        mapArea.Children.Add(topBox);
        var note = new Border { Child = Ui.Text("Slate Companion's own drawing: not to scale, places are approximate.", "faint small"), Background = new SolidColorBrush(Color.Parse("#B30A0C1C")), CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 4), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(14) };
        mapArea.Children.Add(note);

        // where to go: every map by name
        var all = M.Sheets.OrderBy(s => s.Kind == "dungeon").ThenBy(s => s.Name).ToList();
        go.ItemsSource = new[] { "Hyrule (overview)" }.Concat(all.Select(s => s.Kind == "dungeon" ? "Dungeon: " + s.Name : s.Name)).ToList();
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
        var todo = new CheckBox { Content = Ui.Text("Only what's not ticked", "small"), IsChecked = P.Settings.MapTodoOnly };
        todo.IsCheckedChanged += (_, _) => { P.SaveSettings(s => s.MapTodoOnly = todo.IsChecked == true); Redraw(); };
        var night = new CheckBox { Content = Ui.Text("Only night ones", "small") };
        night.IsCheckedChanged += (_, _) => { nightOnly = night.IsChecked == true; Redraw(); };
        var search = Rows.SearchBox("Search the map…", s => { q = s.Length == 0 ? null : s; Redraw(); }, 260);

        var side = Ui.Stack(14,
            Ui.Stack(6, Ui.Text("GO TO", "h2"), go),
            Ui.Stack(6, Ui.Text("SHOW", "h2"), list, todo, night, search),
            Ui.Panel(detail, "panel glow"),
            Ui.Stack(6, Ui.Text("ON THIS MAP", "h2"), counts, here));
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
        Ls.C.Groups.SelectMany(g => g.Lists).Where(l => l.Items.Any(e => e.OnMap)).Select(l => (l.Id, l.Title));

    protected override void OnShown(object? arg)
    {
        App.Longshot.Changed += Redraw;
        if (arg is string key && Ls.C.All().FirstOrDefault(t => t.list.Key(t.entry) == key) is { list: not null } hit && hit.entry.OnMap)
        {
            Open(hit.entry.Map, hit.entry.Floor);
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
        title.Text = s?.Name ?? "Hyrule";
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
        var all = M.Sheets.OrderBy(x => x.Kind == "dungeon").ThenBy(x => x.Name).ToList();
        var idx = s == null ? 0 : all.IndexOf(s) + 1;
        if (go.SelectedIndex != idx) go.SelectedIndex = idx;
        var fl = s?.FloorFor(floorId) ?? M.Overview;
        canvas.Show(fl, s == null ? M.Regions : null, s?.Ages == true ? P.Settings.MapAge : null);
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
        var entries = Ls.C.Groups.SelectMany(g => g.Lists).SelectMany(l => l.Items.Where(e => e.OnMap).Select(e => (l, e))).ToList();
        if (sheet == null)
        {
            foreach (var r in M.Regions)
            {
                var mine = entries.Where(t => M.RegionOf(t.e.Map) == r.Id && !P.Settings.MapOff.Contains(t.l.Id)).ToList();
                canvas.RegionCounts[r.Id] = (mine.Count(t => P.IsDone(t.l.Key(t.e))), mine.Count);
            }
            var ov = entries.Where(t => !P.Settings.MapOff.Contains(t.l.Id)).ToList();
            counts.Text = $"{ov.Count(t => P.IsDone(t.l.Key(t.e)))} of {ov.Count} ticked across Hyrule";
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
        var onSheet = entries.Where(t => t.e.Map == sheet && (t.e.Floor ?? M.Get(sheet)?.Floors.FirstOrDefault()?.Id) == floorId).ToList();
        var shown = onSheet.Where(t => Shown(t.l, t.e)).ToList();
        foreach (var (l, e) in shown)
        {
            var (color, glyph) = KindOf(l.Id);
            var key = l.Key(e);
            canvas.Pins.Add(new OotPin { Key = key, X = e.X, Y = e.Y, Color = Color.Parse(color), Icon = Icons.Drawn(glyph, Color.Parse("#14172E"), 3.2f), Done = P.IsDone(key), Night = e.Night, Tag = (l, e) });
        }
        if (pick != null) { pick = canvas.Pins.FirstOrDefault(p => p.Key == pick.Key); canvas.Selected = pick; }
        var whole = entries.Where(t => t.e.Map == sheet).ToList();
        counts.Text = $"{whole.Count(t => P.IsDone(t.l.Key(t.e)))} of {whole.Count} ticked here" + (M.Get(sheet)!.Floors.Length > 1 ? $" · this floor {onSheet.Count(t => P.IsDone(t.l.Key(t.e)))}/{onSheet.Count}" : "");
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

    void ShowDetail()
    {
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
        if (e.Where != null) s.Children.Add(Ui.Row(8, Ui.Text("Where", "faint small"), Ui.Text(e.Where + (e.Floor != null && M.Get(e.Map)?.Floors.Length > 1 ? " · " + e.Floor : ""), "small")));
        if (e.Needs.Length > 0) s.Children.Add(Ui.Row(8, Ui.Text("Needs", "faint small"), Ls.Wrap(string.Join(", ", e.Needs), "small")));
        if (e.Note != null) s.Children.Add(Ls.Wrap(e.Note, "small"));
        s.Children.Add(Ui.Button("Open in its checklist", () => App.Main.Go(GroupOf(l), key), "small ghost"));
        detail.Content = s;
    }

    static string GroupOf(OotChecklists.List l) => Ls.C.Groups.First(g => g.Lists.Contains(l)).Id;

    // ------------------------------------------------------------------ for --play-check

    public OotMapCanvas Canvas => canvas;
    public string? SheetId => sheet;
    public string? FloorId => floorId;
}
