using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using SlateCompanion.Totk;
using SlateCompanion.UI.Views;

namespace SlateCompanion.UI.TotkViews;

/// <summary>The Tears of the Kingdom screens, one per rune of the rail (the same runes as Breath of the Wild).</summary>
public static class TotkScreens
{
    public static ViewBase Make(string id) => id switch
    {
        "map" => new TkMap(),
        "launch" => new TkPlay(),
        "quests" => new TkQuests(),
        "shrines" => new TkShrines(),
        "koroks" => new TkKoroks(),
        "cooking" => new TkCooking(),
        "compendium" => new TkCompendium(),
        "armor" => new TkArmor(),
        "saves" => new TkSaves(),
        "guides" => new TkGuides(),
        "zeldadungeon" => new ZeldaDungeonView(ZeldaDungeonView.TotkUrl),
        "settings" => new TkSettingsView(),
        _ => new TkHome(),
    };

    /// <summary>What --screenshots opens each screen with.</summary>
    public static Dictionary<string, object?> Samples()
    {
        var d = App.Totk.Data;
        return new()
        {
            ["map"] = d?.Shrines.FirstOrDefault()?.Id, ["quests"] = d?.Quests.FirstOrDefault(q => q.Category == "main")?.Id,
            ["shrines"] = d?.Shrines.FirstOrDefault()?.Id, ["compendium"] = d?.Compendium.FirstOrDefault(c => c.Id == "Animal_Bear_A")?.Id,
            ["armor"] = d?.Armor.FirstOrDefault(a => a.Id == "Armor_001_Head")?.Id, ["cooking"] = "pot:Item_PlantGet_M,Item_PlantGet_M,Item_Meat_01,Item_Mushroom_E,Item_Ore_H",
        };
    }

    public static List<SearchHit> SearchIndex()
    {
        var list = new List<SearchHit>();
        var d = App.Totk.Data;
        if (d == null) return list;
        void Add(string kind, string name, string sub, string view, object? arg, string source)
        {
            var shown = L10n.T(name);
            var norm = Ui.Norm(name);
            if (source != name) norm += " " + Ui.Norm(source);
            if (shown != name) norm += " " + Ui.Norm(shown);
            list.Add(new SearchHit(L10n.T(kind), shown, L10n.T(sub), view, arg, norm));
        }
        foreach (var s in d.Shrines) Add("Shrine", s.Name, Tk.LayerName(s.Layer), "shrines", s.Id, d.SourceName<TotkPlace>(s.Id, s.Name));
        foreach (var s in d.Lightroots) Add("Lightroot", s.Name, "Depths", "shrines", s.Id, d.SourceName<TotkPlace>(s.Id, s.Name));
        foreach (var s in d.Towers) Add("Skyview tower", s.Name, "", "shrines", s.Id, d.SourceName<TotkPlace>(s.Id, s.Name));
        foreach (var p in d.Places) Add(Tk.KindName(p.Kind), p.Name, Tk.LayerName(p.Layer), "map", p.Id, d.SourceName<TotkPlace>(p.Id, p.Name));
        foreach (var q in d.Quests) Add(Tk.QuestCat(q.Category), q.Name, q.Location ?? q.Giver ?? "", "quests", q.Id, d.SourceName<TotkQuest>(q.Id, q.Name));
        foreach (var c in d.Compendium) Add("Compendium", c.Name, c.Category, "compendium", c.Id, d.SourceName<TotkEntry>(c.Id, c.Name));
        foreach (var a in d.Armor) Add("Armor", a.Name, a.Set ?? "", "armor", a.Id, d.SourceName<TotkArmor>(a.Id, a.Name));
        foreach (var r in d.Recipes.GroupBy(r => r.Result).Select(g => g.First())) Add("Recipe", r.Name, "", "cooking", r.Result, d.SourceName<TotkRecipe>(r.Result, r.Name));
        foreach (var i in d.Items.Where(i => i.Category is "Material")) Add("Material", i.Name, "", "cooking", "ing:" + i.Id, d.SourceName<TotkItem>(i.Id, i.Name));
        foreach (var t in d.Tips) Add("Tip", t.Name, "", "guides", t.Id, d.SourceName<TotkTip>(t.Id, t.Name));
        return list;
    }
}

/// <summary>Shared bits of the Tears of the Kingdom screens.</summary>
public static class Tk
{
    public static TotkProgress P => App.Totk;
    public static TotkData D => App.Totk.Data ?? new TotkData();

    static readonly Dictionary<string, Bitmap?> images = [];
    /// <summary>An item or compendium icon (128 px) built from the player's game files, or null.</summary>
    public static Bitmap? Icon(string id) => Load(Path.Combine(P.Builder.Folder, "icons", id + ".png"));
    public static Bitmap? Picture(string id) => Load(Path.Combine(P.Builder.Folder, "pictures", id + ".jpg"));
    static Bitmap? Load(string file)
    {
        if (images.TryGetValue(file, out var b)) return b;
        try { b = File.Exists(file) ? new Bitmap(file) : null; }
        catch (Exception e) when (e is IOException or ArgumentException or InvalidOperationException) { b = null; }
        if (images.Count > 600) images.Clear();
        return images[file] = b;
    }

    public static Control IconBox(string id, double size = 40)
    {
        var img = Icon(id);
        var box = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(8), Background = Ui.Brush("PanelHi"), BorderBrush = Ui.Brush("Line"), BorderThickness = new Thickness(1) };
        if (img != null) box.Child = new Image { Source = img, Width = size - 6, Height = size - 6, Stretch = Stretch.Uniform };
        return box;
    }

    public static string LayerName(string l) => l switch { "sky" => "Sky", "depths" => "Depths", _ => "Surface" };
    public static string KindName(string k) => k switch
    {
        "cave" => "Cave", "well" => "Well", "stable" => "Stable", "town" => "Town", "tear" => "Dragon's Tear geoglyph", "sky" => "Sky archipelago",
        "temple" => "Temple", "shop" => "Shop", "landmark" => "Landmark", "shrine" => "Shrine", "lightroot" => "Lightroot", "tower" => "Skyview tower", _ => k,
    };
    public static string QuestCat(string c) => c switch { "main" => "Main quest", "adventure" => "Side adventure", "shrine" => "Shrine quest", "minigame" => "Mini-game", _ => "Side quest" };
    public static string EffectName(string c) => D.Effects.GetValueOrDefault(c) ?? c;

    /// <summary>The closest named place to a spot (for Koroks, which have no names of their own).</summary>
    public static string Near(double x, double z, string layer)
    {
        TotkPlace? best = null; double bd = double.MaxValue;
        foreach (var p in D.Places.Concat(D.Shrines).Concat(D.Towers))
        {
            if ((p.Layer == "depths") != (layer == "depths")) continue;
            double dd = (p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z);
            if (dd < bd) { bd = dd; best = p; }
        }
        return best == null ? "" : (L10n.Chinese ? $"距 {best.Name} {Math.Sqrt(bd):0} 米" : $"{Math.Sqrt(bd):0} m from {best.Name}");
    }

    public static string Coords(double x, double y, double z) => L10n.Chinese ? $"{x:0}, {z:0} · 高度 {y:0}" : $"{x:0}, {z:0} · height {y:0}";

    /// <summary>The page shown while the game files aren't built (or the data couldn't be read).</summary>
    public static Control NotReady() => Ui.Empty("Tears of the Kingdom's game files aren't built yet. Open Settings to choose the TOTK PC folder.",
        Ui.Button("Open Settings", () => App.Main.Go("settings"), "primary"));

    public static Button MapButton(string id) => Ui.Button("Show on map", () => App.Main.Go("map", id), "small");
    /// <summary>True if the shown name, or the one the built data has for it, holds what was typed.</summary>
    public static bool Named<T>(string id, string name, string q) => Ui.Norm(name).Contains(q) || Ui.Norm(D.SourceName<T>(id, name)).Contains(q);

    public static Button WikiButton(string name) => Ui.Button("Zelda Dungeon", () => ZeldaDungeonView.Open("https://www.zeldadungeon.net/wiki/index.php?search=" + Uri.EscapeDataString(name + " Tears of the Kingdom")), "small ghost");

    public static Control Desc(string? text, string label = "IN-GAME") => Ui.GameDesc(text, label) ?? new Panel();

    /// <summary>A check list page: chips, search, done filter, a summary line and a master/detail list.</summary>
    public static Grid ListPage(Control filters, TextBlock summary, Control md)
    {
        var body = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*") };
        body.Children.Add(filters);
        summary.Margin = new Thickness(0, 10);
        Grid.SetRow(summary, 1); body.Children.Add(summary);
        Grid.SetRow(md, 2); body.Children.Add(md);
        return body;
    }
}

// ---------------------------------------------------------------------------------------------- adventure log

public sealed class TkHome : ViewBase
{
    readonly ContentControl body = new();
    protected override Control Build() => new ScrollViewer { Content = new Border { Padding = new Thickness(24, 20), Child = body } };
    protected override void OnShown(object? arg) { App.Totk.Changed += Draw; Draw(); }
    public override void OnHidden() => App.Totk.Changed -= Draw;

    void Draw()
    {
        var p = Tk.P; var d = p.Data;
        var page = Ui.Stack(16, Ui.Header("Adventure log"));
        if (d == null) { page.Children.Add(Tk.NotReady()); body.Content = page; return; }
        if (!p.Linked)
            page.Children.Add(Ui.Panel(Ui.Stack(8, Ui.Text("LINK YOUR SAVE", "h2"),
                Ui.Text("Slate Companion reads the saves of your TOTK PC install (never writes to them while you play) and ticks off shrines, lightroots, Koroks, quests and the compendium as you play.", "muted"),
                Ui.Button("Save files…", () => App.Main.Go("saves"), "primary")), "panel glow"));
        int Done(string kind, IEnumerable<string> ids) => ids.Count(i => p.IsDone($"{kind}:{i}"));
        int shrines = Done("shrine", d.Shrines.Select(s => s.Id)), roots = Done("lightroot", d.Lightroots.Select(s => s.Id)), towers = Done("tower", d.Towers.Select(t => t.Id));
        int hidden = d.Koroks.Count(k => k.Kind == "hidden" && p.IsDone("korok:" + k.Id)), carry = d.Koroks.Count(k => k.Kind == "carry" && p.IsDone("korok:" + k.Id));
        int seeds = hidden + carry * 2, seedsAll = d.Koroks.Count(k => k.Kind == "hidden") + d.Koroks.Count(k => k.Kind == "carry") * 2;
        int book = Done("book", d.Compendium.Select(c => c.Id));
        (int, int) Q(string c) { var l = d.Quests.Where(q => q.Category == c).ToList(); return (l.Count(q => p.IsDone("quest:" + q.Id)), l.Count); }
        var caves = d.Places.Where(x => x.Kind == "cave").ToList(); var wells = d.Places.Where(x => x.Kind == "well").ToList();
        var rows = new (string label, int n, int total, string go)[]
        {
            ("Shrines", shrines, d.Shrines.Count, "shrines"), ("Lightroots", roots, d.Lightroots.Count, "shrines"), ("Skyview towers", towers, d.Towers.Count, "shrines"),
            ("Korok seeds", seeds, seedsAll, "koroks"), ("Caves found", Done("place", caves.Select(c => c.Id)), caves.Count, "map"), ("Wells found", Done("place", wells.Select(c => c.Id)), wells.Count, "map"),
            ("Main quests", Q("main").Item1, Q("main").Item2, "quests"), ("Side adventures", Q("adventure").Item1, Q("adventure").Item2, "quests"),
            ("Side quests", Q("side").Item1, Q("side").Item2, "quests"), ("Shrine quests", Q("shrine").Item1, Q("shrine").Item2, "quests"),
            ("Hyrule Compendium", book, d.Compendium.Count, "compendium"),
        };
        int sum = rows.Sum(r => r.n), all = rows.Sum(r => r.total);

        var tiles = new UniformGrid { Columns = 4 };
        Control Tile(string label, string value, string sub, Control? extra = null)
        {
            var s = Ui.Stack(6, Ui.Text(label.ToUpperInvariant(), "label"), Ui.Text(value, "value"));
            if (extra != null) s.Children.Add(extra);
            if (sub != "") s.Children.Add(Ui.Text(sub, "faint"));
            return Ui.Panel(s, "panel", new Thickness(0, 0, 12, 0));
        }
        tiles.Children.Add(Tile("Completion", $"{(all > 0 ? 100.0 * sum / all : 0):0.#}%", L10n.Chinese ? $"已完成 {sum}/{all} 个追踪项目" : $"{sum} of {all} tracked"));
        tiles.Children.Add(Tile("Shrines", $"{shrines} / {d.Shrines.Count}", "", Ui.Meter(shrines, d.Shrines.Count, true)));
        tiles.Children.Add(Tile("Korok seeds", $"{seeds} / {seedsAll}", L10n.Chinese ? $"已发现 {hidden} · 已汇合 {carry}" : $"{hidden} found · {carry} reunited", Ui.Meter(seeds, seedsAll)));
        tiles.Children.Add(Tile("Play time", PlayTime() is double t ? Ui.Duration(t) : "—",
            p.Linked ? (L10n.Chinese ? $"当前配置总计 · {L10n.Slot(p.Slot?.Name)} · {Ui.Ago(p.Modified)}" : $"whole profile · {p.Slot?.Name.Replace("slot_", "slot ")} · {Ui.Ago(p.Modified)}") : "No save linked"));
        page.Children.Add(tiles);

        var bars = Ui.Stack(8, Ui.Text("PROGRESS", "h2"));
        foreach (var r in rows.Where(r => r.total > 0))
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("190,*,74"), Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand), Background = Brushes.Transparent };
            g.Children.Add(Ui.Text(r.label, "small"));
            var m = Ui.Meter(r.n, r.total); m.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(m, 1); g.Children.Add(m);
            var n = Ui.Text($"{r.n}/{r.total}", "mono small"); n.HorizontalAlignment = HorizontalAlignment.Right; Grid.SetColumn(n, 2); g.Children.Add(n);
            var go = r.go;
            g.PointerPressed += (_, _) => App.Main.Go(go);
            bars.Children.Add(g);
        }

        var near = Ui.Stack(6, Ui.Text("CLOSEST TO YOUR LAST SAVE", "h2"));
        if (p.Position is { } pos)
        {
            string layer = pos[1] < -100 ? "depths" : TotkData.LayerOf(pos[1]);
            var cand = d.Shrines.Where(s => !p.IsDone("shrine:" + s.Id)).Select(s => (kind: "Shrine", name: s.Name, id: s.Id, s.X, s.Z, s.Layer))
                .Concat(d.Lightroots.Where(s => !p.IsDone("lightroot:" + s.Id)).Select(s => (kind: "Lightroot", name: s.Name, id: s.Id, s.X, s.Z, s.Layer)))
                .Concat(d.Koroks.Where(k => !p.IsDone("korok:" + k.Id)).Select(k => (kind: "Korok", name: k.Kind == "carry" ? "Korok who needs a lift" : "Hidden Korok", id: k.Id, k.X, k.Z, k.Layer)))
                .Where(m => (m.Layer == "depths") == (layer == "depths"))
                .Select(m => (m, dist: Math.Sqrt((m.X - pos[0]) * (m.X - pos[0]) + (m.Z - pos[2]) * (m.Z - pos[2])))).OrderBy(m => m.dist).Take(7);
            if (!cand.Any()) near.Children.Add(Ui.Text("Nothing left to do near there: every shrine, lightroot and Korok on this layer is done.", "muted"));
            foreach (var (m, dist) in cand)
            {
                var b = new Button { Content = Rows.Item(Ui.Tag(m.kind, m.kind == "Korok" ? "done" : "orange"), m.name, Tk.LayerName(m.Layer), Ui.Text($"{dist:0} m", "mono faint")), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Classes = { "ghost" } };
                var id = m.id;
                b.Click += (_, _) => App.Main.Go("map", id);
                near.Children.Add(b);
            }
        }
        else near.Children.Add(Ui.Text("Once a save is linked, the closest unfinished shrines, lightroots and Koroks to where you last saved show here.", "muted"));

        var two = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
        two.Children.Add(Ui.Panel(bars, "panel", new Thickness(0, 0, 12, 0)));
        var nb = Ui.Panel(near, "panel glow"); Grid.SetColumn(nb, 1); two.Children.Add(nb);
        page.Children.Add(two);

        // the save's numbers
        if (p.Save != null)
        {
            var stats = new UniformGrid { Columns = 4 };
            void Stat(string label, string value) => stats.Children.Add(Ui.Panel(Ui.Stack(4, Ui.Text(label.ToUpperInvariant(), "label"), Ui.Text(value, "h3")), "panel", new Thickness(0, 0, 12, 12)));
            Stat("Hearts", p.Hearts.ToString());
            Stat("Stamina wheels", $"{p.Stamina:0.#}");
            Stat("Rupees", p.Rupees.ToString("N0"));
            if (p.Energy is double e) Stat("Zonai battery", $"{e / 1000:0.#}");
            Stat("Skyview towers", $"{towers} / {d.Towers.Count}");
            Stat("Lightroots", $"{roots} / {d.Lightroots.Count}");
            Stat("Compendium", $"{book} / {d.Compendium.Count}");
            if (p.Position is { } at) Stat("Last save spot", $"{at[0]:0}, {at[2]:0} ({L10n.T(at[1] < -100 ? "Depths" : Tk.LayerName(TotkData.LayerOf(at[1])))})");
            page.Children.Add(Ui.Stack(8, Ui.Text("FROM YOUR SAVE", "h2"), stats));
        }
        body.Content = page;
    }

    /// <summary>The profile's play time (profile/playtime.txt: all slots together; the save keeps none per slot that's known).</summary>
    static double? PlayTime()
    {
        var inst = Tk.P.Settings.InstallFolder;
        if (inst == null || Tk.P.Slot is not { } slot) return null;
        // (only for saves of the install's own profile: a save folder added from elsewhere has no play time here)
        if (!Path.GetFullPath(slot.Folder).StartsWith(Path.GetFullPath(Path.Combine(inst, "profile")), StringComparison.OrdinalIgnoreCase)) return null;
        try
        {
            var f = Path.Combine(inst, "profile", "playtime.txt");
            if (!File.Exists(f)) return null;
            foreach (var line in File.ReadAllLines(f))
                if (line.StartsWith("total_seconds") && double.TryParse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Last(), System.Globalization.CultureInfo.InvariantCulture, out var s)) return s;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return null;
    }
}

// ---------------------------------------------------------------------------------------------- shrines, lightroots, towers

public sealed record TkPlaceRow(string Key, TotkPlace Place);

public sealed class TkShrines : ViewBase
{
    string group = "shrine", q = "", show = "all";
    MasterDetail<TkPlaceRow> md = null!;
    readonly TextBlock summary = Ui.Text("", "muted small");

    protected override Control Build()
    {
        if (Tk.P.Data == null) return Rows.Page(Ui.Header("Shrines & lightroots"), Tk.NotReady());
        md = new MasterDetail<TkPlaceRow>(
            r => Rows.Item(Ui.Check(r.Key, Refresh), r.Place.Name, Meta(r), null, Tk.P.IsDone(r.Key)), Detail, 420, () => Ui.Text("Pick one to see where it is.", "muted"));
        var filters = Ui.Row(10,
            Rows.Chips([("shrine", "Shrines"), ("lightroot", "Lightroots"), ("tower", "Skyview towers"), ("cave", "Caves"), ("well", "Wells")], group, g => { group = g; Refresh(); }),
            Rows.SearchBox("Find…", s => { q = s; Refresh(); }, 200),
            Rows.Chips([("all", "All"), ("todo", "To do"), ("done", "Done")], show, s => { show = s; Refresh(); }));
        return Rows.Page(Ui.Header("Shrines & lightroots"), Tk.ListPage(filters, summary, md));
    }

    static string Meta(TkPlaceRow r) => r.Place.Kind == "shrine" ? $"{L10n.T(Tk.LayerName(r.Place.Layer))} · {r.Place.Id.Replace("Dungeon", "No. ")}" : L10n.T(Tk.LayerName(r.Place.Layer));

    static Control Detail(TkPlaceRow r)
    {
        var p = r.Place;
        var s = Ui.Stack(10, Ui.Text(p.Name, "h3"), Ui.Text($"{L10n.T(Tk.KindName(p.Kind))} · {L10n.T(Tk.LayerName(p.Layer))} · {Tk.Coords(p.X, p.Y, p.Z)}", "muted small"));
        s.Children.Add(Ui.Row(8, Tk.MapButton(p.Id), Tk.WikiButton(Tk.D.SourceName<TotkPlace>(p.Id, p.Name))));
        var save = Tk.P.Save;
        if (p.Kind == "shrine")
        {
            var state = save?.Enum("DungeonState." + p.Id);
            var name = state == null ? null : new[] { "Hidden", "Appear", "Open", "Enter", "Clear" }.FirstOrDefault(n => Mm3.Hash(n) == state);
            s.Children.Add(Ui.Text((L10n.Chinese ? "存档状态：" : "In your save: ") + (L10n.Chinese
                ? name switch { "Clear" => "已通关", "Enter" => "已进入，尚未通关", "Open" or "Appear" => "已发现，尚未进入", null => "—", _ => "尚未发现" }
                : name switch { "Clear" => "cleared", "Enter" => "entered, not cleared", "Open" or "Appear" => "found, not entered", null => "—", _ => "not found yet" }), "small"));
            // each shrine has a lightroot right below it in the Depths
            var root = Tk.D.Lightroots.OrderBy(l => (l.X - p.X) * (l.X - p.X) + (l.Z - p.Z) * (l.Z - p.Z)).FirstOrDefault();
            if (root != null && Math.Abs(root.X - p.X) + Math.Abs(root.Z - p.Z) < 40)
                s.Children.Add(Ui.Row(8, Ui.Text("Below it in the Depths:", "muted small"), Ui.Check("lightroot:" + root.Id), Ui.Text(root.Name, "small")));
        }
        else if (p.Kind == "lightroot")
        {
            var shrine = Tk.D.Shrines.OrderBy(l => (l.X - p.X) * (l.X - p.X) + (l.Z - p.Z) * (l.Z - p.Z)).FirstOrDefault();
            if (shrine != null && Math.Abs(shrine.X - p.X) + Math.Abs(shrine.Z - p.Z) < 40)
                s.Children.Add(Ui.Row(8, Ui.Text("Above it on the surface:", "muted small"), Ui.Check("shrine:" + shrine.Id), Ui.Text(shrine.Name, "small")));
        }
        s.Children.Add(Ui.Text(Tk.P.FromSave(r.Key) ? "Done in your save." : Tk.P.IsDone(r.Key) ? "Ticked by hand." : "Not done yet.", "faint"));
        return s;
    }

    protected override void OnShown(object? arg)
    {
        if (md == null) return;
        App.Totk.Changed += Refresh;
        if (arg is string id)
            group = id.StartsWith("CheckPoint") ? "lightroot" : id.StartsWith("Tower") ? "tower" : Tk.D.Places.FirstOrDefault(x => x.Id == id)?.Kind is string k && k is "cave" or "well" ? k : "shrine";
        Refresh(arg as string);
    }
    public override void OnHidden() { if (md != null) App.Totk.Changed -= Refresh; }
    void Refresh() => Refresh(null);
    void Refresh(string? pick)
    {
        var d = Tk.D; var p = Tk.P;
        var list = group switch { "lightroot" => d.Lightroots, "tower" => d.Towers, "shrine" => d.Shrines, _ => d.Places.Where(x => x.Kind == group).ToList() };
        string kind = group is "cave" or "well" ? "place" : group;
        var rows = list.Select(x => new TkPlaceRow($"{kind}:{x.Id}", x)).ToList();
        int done = rows.Count(r => p.IsDone(r.Key));
        summary.Text = L10n.Chinese
            ? $"已完成 {done}/{rows.Count} · 存档中{(group is "cave" or "well" ? "已发现" : "已完成")}的项目会自动勾选，手动勾选保留"
            : $"{done} of {rows.Count} done · {(group is "cave" or "well" ? "found" : "done")} in your save ticks itself, ticks by hand stay";
        var shown = rows.Where(r => (q == "" || Tk.Named<TotkPlace>(r.Place.Id, r.Place.Name, q)) && (show == "all" || (show == "done") == p.IsDone(r.Key))).ToList();
        md.SetItems(shown, pick == null ? null : r => r.Place.Id == pick);
    }
}

// ---------------------------------------------------------------------------------------------- koroks

public sealed record TkKorokRow(string Key, TotkKorok K, string Near);

public sealed class TkKoroks : ViewBase
{
    string group = "all", q = "", show = "todo";
    MasterDetail<TkKorokRow> md = null!;
    readonly TextBlock summary = Ui.Text("", "muted small");
    List<TkKorokRow>? all;

    protected override Control Build()
    {
        if (Tk.P.Data == null) return Rows.Page(Ui.Header("Korok seeds"), Tk.NotReady());
        md = new MasterDetail<TkKorokRow>(
            r => Rows.Item(Ui.Check(r.Key, Refresh), r.K.Kind == "carry" ? "Korok who needs a lift" : "Hidden Korok", r.Near, Ui.Tag(Tk.LayerName(r.K.Layer)), Tk.P.IsDone(r.Key)),
            Detail, 420, () => Ui.Text("Pick a Korok to see where it is.", "muted"));
        var filters = Ui.Row(10,
            Rows.Chips([("all", "All"), ("hidden", "Hidden (1 seed)"), ("carry", "Needs a lift (2 seeds)"), ("sky", "Sky")], group, g => { group = g; Refresh(); }),
            Rows.SearchBox("Near a place…", s => { q = s; Refresh(); }, 200),
            Rows.Chips([("all", "All"), ("todo", "To do"), ("done", "Done")], show, s => { show = s; Refresh(); }));
        return Rows.Page(Ui.Header("Korok seeds"), Tk.ListPage(filters, summary, md));
    }

    static Control Detail(TkKorokRow r)
    {
        var k = r.K;
        var s = Ui.Stack(10, Ui.Text(k.Kind == "carry" ? "Korok who needs a lift" : "Hidden Korok", "h3"), Ui.Text($"{L10n.T(Tk.LayerName(k.Layer))} · {Tk.Coords(k.X, k.Y, k.Z)}", "muted small"), Ui.Text(r.Near, "small"));
        s.Children.Add(Tk.MapButton("korok:" + k.Id));
        s.Children.Add(Ui.Text(k.Kind == "carry"
            ? "A Korok with a heavy backpack waiting to be taken to its friend nearby: reuniting them gives two Korok seeds."
            : "A Korok hidden by a puzzle here (a rock, a flower trail, a ring, a target…): finding it gives a Korok seed.", "muted"));
        s.Children.Add(Ui.Text(Tk.P.FromSave(r.Key) ? "Done in your save." : Tk.P.IsDone(r.Key) ? "Ticked by hand." : "Not done yet.", "faint"));
        return s;
    }

    protected override void OnShown(object? arg)
    {
        if (md == null) return;
        App.Totk.Changed += Refresh;
        Refresh(arg as string);
    }
    public override void OnHidden() { if (md != null) App.Totk.Changed -= Refresh; }
    void Refresh() => Refresh(null);
    void Refresh(string? pick)
    {
        var p = Tk.P;
        all ??= Tk.D.Koroks.Select(k => new TkKorokRow("korok:" + k.Id, k, Tk.Near(k.X, k.Z, k.Layer))).ToList();
        int hidden = all.Count(r => r.K.Kind == "hidden" && p.IsDone(r.Key)), carry = all.Count(r => r.K.Kind == "carry" && p.IsDone(r.Key));
        summary.Text = L10n.Chinese
            ? $"{hidden + carry * 2} 颗克洛格的果实 · 隐藏克洛格已找到 {hidden}/{all.Count(r => r.K.Kind == "hidden")} · 朋友汇合已完成 {carry}/{all.Count(r => r.K.Kind == "carry")}"
            : $"{hidden + carry * 2} Korok seeds · {hidden} of {all.Count(r => r.K.Kind == "hidden")} hidden Koroks found · {carry} of {all.Count(r => r.K.Kind == "carry")} reunited";
        var shown = all.Where(r => (group == "all" || r.K.Kind == group || r.K.Layer == group) && (q == "" || Ui.Norm(r.Near).Contains(q)) && (show == "all" || (show == "done") == p.IsDone(r.Key)));
        if (p.Position is { } pos) shown = shown.OrderBy(r => (r.K.X - pos[0]) * (r.K.X - pos[0]) + (r.K.Z - pos[2]) * (r.K.Z - pos[2]));
        md.SetItems(shown.ToList(), pick == null ? null : r => r.K.Id == pick || r.Key == pick);
    }
}

// ---------------------------------------------------------------------------------------------- quests

public sealed class TkQuests : ViewBase
{
    string group = "main", q = "", show = "all";
    MasterDetail<TotkQuest> md = null!;
    readonly TextBlock summary = Ui.Text("", "muted small");

    protected override Control Build()
    {
        if (Tk.P.Data == null) return Rows.Page(Ui.Header("Quests & adventure log"), Tk.NotReady());
        md = new MasterDetail<TotkQuest>(
            x => Rows.Item(Ui.Check("quest:" + x.Id, Refresh), x.Name, Meta(x), Tk.P.QuestStep.TryGetValue(x.Id, out var st) && !Tk.P.IsDone("quest:" + x.Id) && st != x.Steps.FirstOrDefault() ? Ui.Tag("In progress", "orange") : null, Tk.P.IsDone("quest:" + x.Id)),
            Detail, 460, () => Ui.Text("Pick a quest to see its log.", "muted"));
        var filters = Ui.Row(10,
            Rows.Chips([("main", "Main quests"), ("adventure", "Side adventures"), ("side", "Side quests"), ("shrine", "Shrine quests"), ("minigame", "Mini-games")], group, g => { group = g; Refresh(); }),
            Rows.SearchBox("Find a quest…", s => { q = s; Refresh(); }, 200),
            Rows.Chips([("all", "All"), ("todo", "To do"), ("done", "Done")], show, s => { show = s; Refresh(); }));
        return Rows.Page(Ui.Header("Quests & adventure log"), Tk.ListPage(filters, summary, md));
    }

    static string Meta(TotkQuest x) => string.Join(" · ", new[] { x.Giver, x.Location }.Where(v => !string.IsNullOrEmpty(v)));

    static Control Detail(TotkQuest x)
    {
        var p = Tk.P;
        var s = Ui.Stack(10, Ui.Text(x.Name, "h3"));
        if (Meta(x) is { Length: > 0 } m) s.Children.Add(Ui.Text(m, "muted small"));
        s.Children.Add(Ui.Row(8, Ui.Tag(Tk.QuestCat(x.Category)), Tk.WikiButton(Tk.D.SourceName<TotkQuest>(x.Id, x.Name))));
        bool done = p.IsDone("quest:" + x.Id);
        p.QuestStep.TryGetValue(x.Id, out var step);
        if (x.State == 0) s.Children.Add(Ui.Text("This quest's progress isn't kept where Slate Companion can read it: tick it by hand.", "faint"));
        else s.Children.Add(Ui.Text((L10n.Chinese ? "存档进度：" : "In your save: ") + (L10n.Chinese
            ? (done ? "已完成" : step == null ? "尚未开始" : $"第 {Array.IndexOf(x.Steps, step) + 1}/{x.Steps.Length} 步（{Pretty(step)}）")
            : (done ? "complete" : step == null ? "not started" : $"step {Array.IndexOf(x.Steps, step) + 1} of {x.Steps.Length} ({Pretty(step)})")), "small"));
        s.Children.Add(Tk.Desc(x.Intro, "QUEST LOG"));
        // the log's entries as the game writes them, up to where the save is
        int reached = step == null ? 0 : Array.IndexOf(x.Steps, step);
        for (int i = 0; i < x.StepTexts.Length; i++)
            if (done || i < Math.Max(1, reached) || p.Save == null) s.Children.Add(Tk.Desc(x.StepTexts[i], L10n.Chinese ? $"步骤 {i + 1}" : $"STEP {i + 1}"));
        if (!done && x.StepTexts.Length > Math.Max(1, reached) && p.Save != null) s.Children.Add(Ui.Text(L10n.Chinese ? $"后续还有 {x.StepTexts.Length - Math.Max(1, reached)} 个步骤（推进至此阶段前暂隐藏以防剧透）。" : $"{x.StepTexts.Length - Math.Max(1, reached)} later step(s) hidden until you get there.", "faint"));
        if (done) s.Children.Add(Tk.Desc(x.Done, "COMPLETED"));
        return s;
    }

    /// <summary>A step's internal name made readable ("GoToLightSpotOfPurahPad" → "go to light spot of purah pad").</summary>
    static string Pretty(string step) => System.Text.RegularExpressions.Regex.Replace(step, "(?<=[a-z])(?=[A-Z0-9])", " ").ToLowerInvariant();

    protected override void OnShown(object? arg)
    {
        if (md == null) return;
        App.Totk.Changed += Refresh;
        if (arg is string id && Tk.D.Quests.FirstOrDefault(x => x.Id == id) is { } qq) group = qq.Category;
        Refresh(arg as string);
    }
    public override void OnHidden() { if (md != null) App.Totk.Changed -= Refresh; }
    void Refresh() => Refresh(null);
    void Refresh(string? pick)
    {
        var p = Tk.P;
        var rows = Tk.D.Quests.Where(x => x.Category == group).ToList();
        summary.Text = L10n.Chinese
            ? $"已完成 {rows.Count(x => p.IsDone("quest:" + x.Id))}/{rows.Count} · 可读取存档进度的挑战会自动勾选"
            : $"{rows.Count(x => p.IsDone("quest:" + x.Id))} of {rows.Count} done · ticks itself from your save where the quest's progress is known";
        var shown = rows.Where(x => (q == "" || Tk.Named<TotkQuest>(x.Id, x.Name, q) || Ui.Norm(Meta(x)).Contains(q)) && (show == "all" || (show == "done") == p.IsDone("quest:" + x.Id))).ToList();
        md.SetItems(shown, pick == null ? null : x => x.Id == pick);
    }
}

// ---------------------------------------------------------------------------------------------- cooking

public sealed record TkCookRow(string Id, string Name, string Meta, TotkRecipe[]? Recipes, TotkItem? Item);

public sealed class TkCooking : ViewBase
{
    string group = "pot", q = "";
    MasterDetail<TkCookRow> md = null!;
    readonly TextBlock summary = Ui.Text("", "muted small");
    readonly ContentControl body = new();
    Control listPage = null!;
    CookingPot? pot;
    bool potLoading;
    string? potProblem;
    List<string>? pending;  // (put in the pot once it's ready: "pot:a,b,c" from search or screenshots)

    static readonly Dictionary<string, string> Meaning = new()
    {
        ["hasty"] = "speed", ["mighty"] = "attack", ["tough"] = "defense", ["sneaky"] = "stealth", ["chilly"] = "heat resist", ["spicy"] = "cold resist",
        ["electro"] = "shock resist", ["fireproof"] = "flame guard", ["hearty"] = "extra hearts", ["energizing"] = "stamina", ["enduring"] = "extra stamina",
        ["bright"] = "glow", ["sticky"] = "slip resist", ["sunny"] = "gloom recovery", ["rapid"] = "swim speed", ["warding"] = "gloom resist",
        ["biting"] = "attack in the cold", ["scorching"] = "attack in the heat", ["stormy"] = "attack in storms",
    };

    static readonly Dictionary<string, string> Tags = new()
    {
        ["CookOre"] = "any ore or gem", ["CookInsect"] = "any critter", ["CookEnemy"] = "any monster part", ["CookGolem"] = "any Construct part",
        ["CookForeign"] = "any dragon part", ["CookMushroom"] = "any mushroom", ["CookPlant"] = "any herb or flower", ["CookFruit"] = "any fruit",
        ["CookMeat"] = "any meat", ["CookFish"] = "any fish", ["CookSpice"] = "any spice", ["CookEgg"] = "an egg", ["CookMilk"] = "fresh milk",
        ["CookButter"] = "goat butter", ["CookSugar"] = "cane sugar", ["CookSalt"] = "rock salt", ["CookRice"] = "Hylian rice", ["CookWheat"] = "Tabantha wheat",
    };
    static readonly Dictionary<string, string> TagItems = new()
    {
        ["CookSugar"] = "Item_Material_01", ["CookRice"] = "Item_Material_03", ["CookEgg"] = "Item_Material_04",
        ["CookMilk"] = "Item_Material_05", ["CookButter"] = "Item_Material_06", ["CookWheat"] = "Item_Material_07", ["CookSalt"] = "Item_Ore_H",
    };
    static string Mat(string m) => !m.StartsWith('#') ? Tk.D.Name(m)
        : (L10n.Chinese && TagItems.TryGetValue(m[1..], out var actor) && Tk.D.Item(actor) is { } it ? it.Name
        : L10n.T(Tags.GetValueOrDefault(m[1..]) ?? System.Text.RegularExpressions.Regex.Replace(m[1..].Replace("Cook", ""), "(?<=[a-z])(?=[A-Z])", " ").ToLowerInvariant()));

    protected override Control Build()
    {
        if (Tk.P.Data == null) return Rows.Page(Ui.Header("Cooking"), Tk.NotReady());
        md = new MasterDetail<TkCookRow>(r => Rows.Item(Tk.IconBox(r.Item?.Id ?? r.Id, 34), r.Name, r.Meta), Detail, 440, () => Ui.Text("Pick a dish or an ingredient.", "muted"));
        var filters = Ui.Row(10, Rows.SearchBox("Find…", s => { q = s; Refresh(); }, 220));
        summary.Text = L10n.T("The game's own recipe table and ingredient values.");
        listPage = Tk.ListPage(filters, summary, md);
        var tabs = Rows.Chips([("pot", "Cooking pot"), ("recipes", "Recipes"), ("ingredients", "Ingredients")], group, g => { group = g; Draw(); });
        return Rows.Page(Ui.Header("Cooking", tabs), body);
    }

    void Draw()
    {
        if (group != "pot") { body.Content = listPage; Refresh(); return; }
        if (pot != null)
        {
            if (pending != null) { pot.Pot.Clear(); pot.Pot.AddRange(pending.Where(pot.Ingredients.Select(i => i.Id).Contains).Take(5)); pending = null; }
            body.Content = pot.View();
            return;
        }
        if (potProblem != null) { body.Content = Ui.Text(potProblem, "muted"); return; }
        body.Content = Ui.Text("Getting the cooking pot ready from your game files…", "muted");
        if (potLoading) return;
        potLoading = true;
        var folder = Tk.P.Builder.Folder;
        var install = Tk.P.Settings.InstallFolder;
        var d = Tk.D;
        _ = Task.Run(() => TotkCooking.Load(folder, install, d)).ContinueWith(t => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            potLoading = false;
            if (t.IsCompletedSuccessfully && t.Result is { } data)
                pot = new CookingPot(new PotSource
                {
                    Data = data, Icon = (id, _) => Tk.Icon(id), Desc = id => Tk.D.Item(id)?.Desc,
                    DisplayName = (id, fallback) => L10n.Chinese ? Tk.D.Item(id)?.Name ?? fallback : fallback,
                    Pot = () => PotBitmap(folder), EnsurePot = () => Task.Run(() => TotkCooking.EnsurePot(folder, install)),
                    EffectLabel = e => char.ToUpperInvariant(e[0]) + e[1..] + (Meaning.TryGetValue(e, out var m) ? $" ({m})" : ""),
                    Carried = id => Tk.P.Save == null ? null : id == "" ? 0 : Tk.P.Pouch("Material").Where(m => m.Id == id).Sum(m => m.Count),
                    Note = "Tears of the Kingdom's own ingredient values, recipe table and cooking constants, with the cooking steps of Breath of the Wild's pot. Not yet checked against results cooked in the game.",
                }, Draw);
            else
            {
                potProblem = t.Exception?.InnerException is { } ex ? "The cooking pot couldn't be made from your game files: " + ex.Message : "The cooking pot needs your Tears of the Kingdom game files (Settings → Games).";
                if (t.Exception?.InnerException is { } e2) Log.Error("TOTK cooking pot", e2);
            }
            if (group == "pot") Draw();
        }));
    }

    static Bitmap? potBitmap;
    static Bitmap? PotBitmap(string folder)
    {
        if (potBitmap != null) return potBitmap;
        var f = TotkCooking.PotPicture(folder);
        try { return potBitmap = File.Exists(f) ? new Bitmap(f) : null; } catch (Exception) { return null; }
    }

    static Control Detail(TkCookRow r)
    {
        var s = Ui.Stack(10, Ui.Row(12, Tk.IconBox(r.Item?.Id ?? r.Id, 72), Ui.Text(r.Name, "h3")));
        if (r.Recipes != null)
        {
            s.Children.Add(Tk.Desc(Tk.D.Item(r.Id)?.Desc));
            s.Children.Add(Ui.Text(r.Recipes.Length == 1 ? "RECIPE" : (L10n.Chinese ? $"{r.Recipes.Length} 种制作方法" : $"{r.Recipes.Length} WAYS TO MAKE IT"), "h2"));
            foreach (var rec in r.Recipes)
            {
                var lines = Ui.Stack(2);
                foreach (var m in rec.Materials) lines.Children.Add(Ui.Text("• " + string.Join(L10n.Chinese ? " 或 " : " or ", m.Select(Mat)), "small"));
                if (rec.Hearts > 0) lines.Children.Add(Ui.Text(L10n.Chinese ? $"额外恢复 +{rec.Hearts / 4.0:0.##} 颗心" : $"+{rec.Hearts / 4.0:0.##} hearts bonus", "faint"));
                s.Children.Add(Ui.Panel(lines, "panel"));
            }
            s.Children.Add(Ui.Text("Add effect ingredients (critters, monster parts for elixirs; herbs, mushrooms, fruit and meat for meals) to give a dish its effect. Different effects cancel out.", "faint"));
        }
        else if (r.Item is { } i)
        {
            s.Children.Add(Tk.Desc(i.Desc));
            if (i.Hp > 0) s.Children.Add(Ui.Text(L10n.Chinese ? $"恢复生命：生食 {i.Hp / 4.0:0.##} 颗心 · 烹调后约 {i.Hp * 2 / 4.0:0.##} 颗心" : $"Hearts: {i.Hp / 4.0:0.##} raw · cooked about {i.Hp * 2 / 4.0:0.##}", "small"));
            if (i.Cure is { } c) s.Children.Add(Ui.Text("Effect: " + Tk.EffectName(c), "small"));
            if (i.Buy > 0 || i.Sell > 0) s.Children.Add(Ui.Text(L10n.Chinese ? $"买价 {i.Buy} · 售价 {i.Sell} 卢比" : $"Buy {i.Buy} · sell {i.Sell} rupees", "faint"));
            var uses = Tk.D.Recipes.Where(x => x.Materials.Any(m => m.Contains(i.Id))).Select(x => x.Name).Distinct().Take(12).ToList();
            if (uses.Count > 0) s.Children.Add(Ui.Text("Named in: " + string.Join(L10n.Chinese ? "、" : ", ", uses), "small"));
            var have = Tk.P.Pouch("Material").FirstOrDefault(m => m.Id == i.Id)?.Count ?? 0;
            if (Tk.P.Save != null) s.Children.Add(Ui.Text(L10n.Chinese ? $"当前持有 {have} 个" : $"You carry {have}", "faint"));
        }
        return s;
    }

    protected override void OnShown(object? arg)
    {
        if (md == null) return;
        string? pick = arg as string;
        if (pick?.StartsWith("pot:") == true) { group = "pot"; pending = [.. pick[4..].Split(',', StringSplitOptions.RemoveEmptyEntries)]; pick = null; }
        else if (pick?.StartsWith("ing:") == true) { group = "ingredients"; pick = pick[4..]; }
        else if (pick != null) group = "recipes";
        Draw();
        if (group != "pot") Refresh(pick);
    }
    void Refresh() => Refresh(null);
    void Refresh(string? pick)
    {
        var d = Tk.D;
        List<TkCookRow> rows = group == "recipes"
            ? d.Recipes.GroupBy(r => r.Result).Select(g => new TkCookRow(g.Key, g.First().Name, L10n.Chinese ? $"{g.Count()} 种配方" : $"{g.Count()} recipe{(g.Count() == 1 ? "" : "s")}", [.. g], null)).OrderBy(r => r.Name).ToList()
            : d.Items.Where(i => i.Category == "Material").OrderBy(i => i.Sort).Select(i => new TkCookRow(i.Id, i.Name, i.Cure is { } c ? Tk.EffectName(c) : i.Hp > 0 ? (L10n.Chinese ? $"{i.Hp / 4.0:0.##} 颗心" : $"{i.Hp / 4.0:0.##} hearts") : "", null, i)).ToList();
        var shown = rows.Where(r => q == "" || (group == "recipes" ? Tk.Named<TotkRecipe>(r.Id, r.Name, q) : Tk.Named<TotkItem>(r.Id, r.Name, q)) || Ui.Norm(r.Meta).Contains(q)).ToList();
        md.SetItems(shown, pick == null ? null : r => r.Id == pick);
    }
}

// ---------------------------------------------------------------------------------------------- compendium

public sealed class TkCompendium : ViewBase
{
    string group = "all", q = "", show = "all";
    MasterDetail<TotkEntry> md = null!;
    readonly TextBlock summary = Ui.Text("", "muted small");

    protected override Control Build()
    {
        if (Tk.P.Data == null) return Rows.Page(Ui.Header("Hyrule Compendium"), Tk.NotReady());
        md = new MasterDetail<TotkEntry>(c => Rows.Item(Ui.Check("book:" + c.Id, Refresh), c.Name, c.Category, Tk.IconBox(c.Id, 34), Tk.P.IsDone("book:" + c.Id)), Detail, 460, () => Ui.Text("Pick an entry.", "muted"));
        var filters = Ui.Row(10,
            Rows.Chips([("all", "All"), ("creatures", "Creatures"), ("monsters", "Monsters"), ("materials", "Materials"), ("equipment", "Equipment"), ("treasure", "Treasure")], group, g => { group = g; Refresh(); }),
            Rows.SearchBox("Find…", s => { q = s; Refresh(); }, 200),
            Rows.Chips([("all", "All"), ("todo", "Missing"), ("done", "Registered")], show, s => { show = s; Refresh(); }));
        return Rows.Page(Ui.Header("Hyrule Compendium"), Tk.ListPage(filters, summary, md));
    }

    static Control Detail(TotkEntry c)
    {
        var s = Ui.Stack(10);
        if (Ui.Picture(Tk.Picture(c.Id), 420) is { } pic) s.Children.Add(pic);
        s.Children.Add(Ui.Text(c.Name, "h3"));
        s.Children.Add(Ui.Row(8, Ui.Tag(c.Category), Tk.WikiButton(Tk.D.SourceName<TotkEntry>(c.Id, c.Name))));
        s.Children.Add(Tk.Desc(c.Desc));
        s.Children.Add(Ui.Text(Tk.P.FromSave("book:" + c.Id) ? "Registered in your save (photo taken or bought)." : "Not in your compendium yet: take its picture with the camera.", "faint"));
        return s;
    }

    protected override void OnShown(object? arg) { if (md == null) return; App.Totk.Changed += Refresh; Refresh(arg as string); }
    public override void OnHidden() { if (md != null) App.Totk.Changed -= Refresh; }
    void Refresh() => Refresh(null);
    void Refresh(string? pick)
    {
        var p = Tk.P;
        var rows = Tk.D.Compendium.Where(c => group == "all" || c.Category == group).ToList();
        summary.Text = L10n.Chinese ? $"已登录 {rows.Count(c => p.IsDone("book:" + c.Id))}/{rows.Count}" : $"{rows.Count(c => p.IsDone("book:" + c.Id))} of {rows.Count} registered";
        md.SetItems(rows.Where(c => (q == "" || Tk.Named<TotkEntry>(c.Id, c.Name, q)) && (show == "all" || (show == "done") == p.IsDone("book:" + c.Id))).ToList(), pick == null ? null : c => c.Id == pick);
    }
}

// ---------------------------------------------------------------------------------------------- armor

public sealed class TkArmor : ViewBase
{
    string slot = "all", q = "", show = "all";
    MasterDetail<TotkArmor> md = null!;
    readonly TextBlock summary = Ui.Text("", "muted small");
    HashSet<string> owned = [];

    protected override Control Build()
    {
        if (Tk.P.Data == null) return Rows.Page(Ui.Header("Armor & upgrades"), Tk.NotReady());
        md = new MasterDetail<TotkArmor>(a => Rows.Item(Tk.IconBox(a.Id, 34), a.Name, Meta(a), Rank(a) is int r ? Ui.Tag(r == 0 ? "Owned" : $"★{r}", "blue") : null), Detail, 460, () => Ui.Text("Pick a piece of armor.", "muted"));
        var filters = Ui.Row(10,
            Rows.Chips([("all", "All"), ("head", "Head"), ("body", "Body"), ("legs", "Legs")], slot, g => { slot = g; Refresh(); }),
            Rows.SearchBox("Find armor or a set…", s => { q = s; Refresh(); }, 220),
            Rows.Chips([("all", "All"), ("owned", "Owned"), ("missing", "Missing")], show, s => { show = s; Refresh(); }));
        return Rows.Page(Ui.Header("Armor & upgrades"), Tk.ListPage(filters, summary, md));
    }

    static string Meta(TotkArmor a) => L10n.Joined([a.Slot, a.Ranks.Length > 1 ? (L10n.Chinese ? $"防御 {a.Ranks[0].Defense}–{a.Ranks[^1].Defense}" : $"defense {a.Ranks[0].Defense}–{a.Ranks[^1].Defense}") : (L10n.Chinese ? $"防御 {a.Ranks[0].Defense}" : $"defense {a.Ranks[0].Defense}")]);

    /// <summary>The rank owned in the save (0 = as found), or null.</summary>
    int? Rank(TotkArmor a)
    {
        for (int i = a.Ranks.Length - 1; i >= 0; i--) if (owned.Contains(a.Ranks[i].Actor)) return i;
        return null;
    }

    Control Detail(TotkArmor a)
    {
        var s = Ui.Stack(10, Ui.Row(12, Tk.IconBox(a.Id, 72), Ui.Stack(2, Ui.Text(a.Name, "h3"), Ui.Text(Meta(a), "muted small"))));
        s.Children.Add(Tk.Desc(a.Desc));
        int? have = Rank(a);
        s.Children.Add(Ui.Text(have == null ? "Not in your save's inventory." : have == 0 ? "You have it, not upgraded yet." : (L10n.Chinese ? $"当前强化等级：★{have}。" : $"You have it at ★{have}."), "small"));
        var mats = Tk.P.Pouch("Material").GroupBy(m => m.Id).ToDictionary(g => g.Key, g => g.Sum(x => x.Count));
        if (a.Ranks.Length > 1)
        {
            s.Children.Add(Ui.Text("UPGRADES (A GREAT FAIRY)", "h2"));
            var need = new Dictionary<string, int>();
            for (int i = 0; i < a.Ranks.Length - 1; i++)
            {
                var r = a.Ranks[i];
                bool done = have != null && have > i;
                var lines = Ui.Stack(2, Ui.Text(L10n.Chinese
                    ? $"★{i} → ★{i + 1}：防御 {r.Defense} → {a.Ranks[i + 1].Defense}" + (r.Price > 0 ? $" · {r.Price} 卢比" : "")
                    : $"★{i} → ★{i + 1}: defense {r.Defense} → {a.Ranks[i + 1].Defense}" + (r.Price > 0 ? $" · {r.Price} rupees" : ""), done ? "small done" : "small"));
                foreach (var m in r.Next)
                {
                    int got = mats.GetValueOrDefault(m.Id);
                    lines.Children.Add(Ui.Row(6, Tk.IconBox(m.Id, 22), Ui.Text($"{Tk.D.Name(m.Id)} ×{m.Count}", "small"), Tk.P.Save != null && !done ? Ui.Text(L10n.Chinese ? $"（持有 {got}）" : $"(you have {got})", got >= m.Count ? "faint done" : "faint") : new Panel()));
                    if (!done) need[m.Id] = need.GetValueOrDefault(m.Id) + m.Count;
                }
                s.Children.Add(Ui.Panel(lines, "panel"));
            }
            if (need.Count > 0)
            {
                s.Children.Add(Ui.Text(L10n.Chinese ? $"升至 ★{a.Ranks.Length - 1} 仍需材料" : "STILL NEEDED FOR ★" + (a.Ranks.Length - 1), "h2"));
                foreach (var (id, n) in need.OrderBy(k => Tk.D.Name(k.Key)))
                    s.Children.Add(Ui.Row(6, Tk.IconBox(id, 22), Ui.Text($"{Tk.D.Name(id)}: {n}" + (Tk.P.Save != null ? (L10n.Chinese ? $"（持有 {mats.GetValueOrDefault(id)}）" : $" (have {mats.GetValueOrDefault(id)})") : ""), "small")));
            }
        }
        else s.Children.Add(Ui.Text("This piece can't be upgraded.", "faint"));
        s.Children.Add(Tk.WikiButton(Tk.D.SourceName<TotkArmor>(a.Id, a.Name)));
        return s;
    }

    protected override void OnShown(object? arg) { if (md == null) return; App.Totk.Changed += Refresh; Refresh(arg as string); }
    public override void OnHidden() { if (md != null) App.Totk.Changed -= Refresh; }
    void Refresh() => Refresh(null);
    void Refresh(string? pick)
    {
        owned = Tk.P.Pouch("Armor").Select(i => i.Id).ToHashSet();
        var rows = Tk.D.Armor.Where(a => slot == "all" || a.Slot == slot).ToList();
        summary.Text = L10n.Chinese
            ? $"已持有 {rows.Count(a => Rank(a) != null)}/{rows.Count} · 强化材料读取自游戏内置参数表"
            : $"{rows.Count(a => Rank(a) != null)} of {rows.Count} owned · upgrade costs from the game's own table";
        md.SetItems(rows.Where(a => (q == "" || Tk.Named<TotkArmor>(a.Id, a.Name, q) || Ui.Norm(a.Set).Contains(q)) && (show == "all" || (show == "owned") == (Rank(a) != null))).ToList(), pick == null ? null : a => a.Id == pick);
    }
}

// ---------------------------------------------------------------------------------------------- guides

public sealed class TkGuides : ViewBase
{
    string q = "";
    MasterDetail<TotkTip> md = null!;
    readonly TextBlock summary = Ui.Text("", "muted small");
    protected override Control Build()
    {
        if (Tk.P.Data == null) return Rows.Page(Ui.Header("Guides & tips"), Tk.NotReady());
        md = new MasterDetail<TotkTip>(t => Rows.Item(null, t.Name, Group(t.Id)), t => Ui.Stack(10, Ui.Text(t.Name, "h3"), Ui.Text(Group(t.Id), "muted small"), Tk.Desc(t.Text, "THE GAME'S TIP")), 460,
            () => Ui.Stack(10, Ui.Text("The game's own tips, from your game files.", "muted"), Ui.Text("For walkthroughs and maps of everything, the Zelda Dungeon rune opens its Tears of the Kingdom guide.", "faint")));
        summary.Text = L10n.T("The tips Tears of the Kingdom shows while loading, all in one place");
        return Rows.Page(Ui.Header("Guides & tips"), Tk.ListPage(Rows.SearchBox("Find a tip…", s => { q = s; Refresh(); }, 260), summary, md));
    }
    static string Group(string id) => System.Text.RegularExpressions.Regex.Replace(id.Split('_')[0], "(?<=[a-z])(?=[A-Z])", " ");
    protected override void OnShown(object? arg) { if (md != null) Refresh(arg as string); }
    void Refresh() => Refresh(null);
    void Refresh(string? pick) => md.SetItems(Tk.D.Tips.Where(t => q == "" || Tk.Named<TotkTip>(t.Id, t.Name, q) || Ui.Norm(t.Text).Contains(q)).ToList(), pick == null ? null : t => t.Id == pick);
}
