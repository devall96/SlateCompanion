using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using SlateCompanion.Cooking;

namespace SlateCompanion.UI.Views;

/// <summary>Where the pot gets its ingredients, pictures and words: one per game.</summary>
public sealed class PotSource
{
    public required CookingData Data { get; init; }
    public required Func<string, int, Bitmap?> Icon { get; init; }
    public required Func<string, string?> Desc { get; init; }
    /// <summary>The actor whose picture and description a dish shows (Breath of the Wild has one per effect).</summary>
    public Func<string, string?, string> DishActor { get; init; } = (recipe, _) => recipe;
    /// <summary>Display name for an actor id and fallback English name.</summary>
    public Func<string, string, string> DisplayName { get; init; } = Assets.DisplayActor;
    /// <summary>The game's pot, drawn from the player's game files (null: a pot drawn by the app).</summary>
    public Func<Bitmap?> Pot { get; init; } = () => null;
    public Func<Task<bool>>? EnsurePot { get; init; }
    /// <summary>How an effect is named on the result ("Hasty (speed)").</summary>
    public required Func<string, string> EffectLabel { get; init; }
    /// <summary>How many of an ingredient the player carries (null: not known).</summary>
    public Func<string, int?> Carried { get; init; } = _ => null;
    /// <summary>A line under the result about where the rules come from.</summary>
    public string? Note { get; init; }
}

/// <summary>
/// The cooking pot, the same for both games: drag ingredients in (or click them), up to five, take one out with a
/// click, and see what the game's cooking rules make of them.
/// </summary>
public sealed class CookingPot
{
    readonly PotSource src;
    readonly Action redraw;
    public readonly List<string> Pot = [];
    public bool BloodMoon;
    public string Category = "", Query = "";
    public bool OnlyCarried;
    readonly List<Ingredient> ings;

    public CookingPot(PotSource src, Action redraw)
    {
        this.src = src; this.redraw = redraw;
        ings = src.Data.Ingredients.Where(i => i.VariantOf == null || i.VariantOf.Count == 0).OrderBy(i => i.Name).ToList();
    }

    public IReadOnlyList<Ingredient> Ingredients => ings;
    static string Pretty(string category) => GameData.TitleCase(category.Replace('_', ' '));

    public ComboBox CategoryBox()
    {
        var raw = ings.Select(i => i.Category).Distinct().OrderBy(c => c).ToList();
        var box = new ComboBox { ItemsSource = new[] { "All" }.Concat(raw.Select(Pretty)).Select(L10n.T).ToList(), SelectedIndex = Category == "" ? 0 : raw.IndexOf(Category) + 1, MinWidth = 150 };
        box.SelectionChanged += (_, _) => { Category = box.SelectedIndex <= 0 ? "" : raw[box.SelectedIndex - 1]; redraw(); };
        return box;
    }

    public void Add(string id)
    {
        if (Pot.Count >= 5) { App.Main.Toast("The pot holds five ingredients"); return; }
        Pot.Add(id);
        redraw();
    }

    public Control View()
    {
        var bm = new CheckBox { Content = L10n.T("Blood Moon"), IsChecked = BloodMoon };
        bm.IsCheckedChanged += (_, _) => { BloodMoon = bm.IsChecked == true; redraw(); };
        var left = Ui.Stack(12, Ui.Text("POT", "h2"), PotView(), Ui.Row(10, Ui.Button("Empty the pot", () => { Pot.Clear(); redraw(); }, "small"), bm), Result());

        var search = Rows.SearchBox("Find an ingredient…", s => { Query = s; redraw(); }, 220, Query);
        var tools = Ui.Row(10, search, CategoryBox());
        if (src.Carried("") != null)
        {
            var mine = new CheckBox { Content = L10n.T("Only what I carry"), IsChecked = OnlyCarried };
            mine.IsCheckedChanged += (_, _) => { OnlyCarried = mine.IsChecked == true; redraw(); };
            tools.Children.Add(mine);
        }
        var grid = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var i in ings.Where(i => (Category == "" || i.Category == Category) && (Query == "" || L10n.Matches(i.Name, Query) || Ui.Norm(src.DisplayName(i.Id, i.Name)).Contains(Query))))
        {
            var have = src.Carried(i.Id);
            if (OnlyCarried && have is not > 0) continue;
            var sub = string.Join(" · ", new[] { i.Effect is { } e ? L10n.T(src.EffectLabel(e)).Split(' ', '（')[0] : null, i.Hearts > 0 ? $"{i.Hearts / 4.0:0.##}♥" : null, have > 0 ? $"×{have}" : null }.Where(x => x != null));
            var label = Ui.Stack(0, Ui.Text(src.DisplayName(i.Id, i.Name), "small"), Ui.Text(sub.Length > 0 ? sub : Pretty(i.Category), "faint"));
            var pic = Ui.Img(src.Icon(i.Id, 32), 32);
            var b = new Button
            {
                Width = 176, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(7, 5), HorizontalContentAlignment = HorizontalAlignment.Left,
                Content = pic != null ? Ui.Row(8, pic, label) : label,
            };
            if (src.Desc(i.Id) is string tip) ToolTip.SetTip(b, tip);
            var id = i.Id;
            // drag it into the pot, or click it
            Drag.Source(b, "ing:" + id, () => Add(id), src.Icon(id, 64));
            grid.Children.Add(b);
        }
        var right = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        right.Children.Add(tools);
        var gridScroll = new ScrollViewer { Content = grid, Margin = new Thickness(0, 10, 0, 0) };
        Grid.SetRow(gridScroll, 1); right.Children.Add(gridScroll);
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
        g.Children.Add(Ui.Panel(left, "panel glow", new Thickness(0, 0, 14, 0)));
        var r = Ui.Panel(right); Grid.SetColumn(r, 1); g.Children.Add(r);
        return g;
    }

    /// <summary>
    /// The cooking pot (the game's own when it could be drawn from the player's game files), with what's in it sitting
    /// in its opening. Ingredients are dragged in (or clicked in the list); click one here to take it out.
    /// </summary>
    Control PotView()
    {
        const double W = 380, H = 300;
        var canvas = new Canvas { Width = W, Height = H };
        if (src.Pot() is { } pic)
            canvas.Children.Add(new Image { Source = pic, Width = W, Height = H, Stretch = Stretch.Uniform });
        else
        {
            var wait = Ui.Text(src.EnsurePot != null ? "Getting the pot from your game files…" : "The pot is shown once your game files are set up.", "faint small");
            Canvas.SetLeft(wait, 0); Canvas.SetTop(wait, H / 2); wait.Width = W; wait.TextAlignment = TextAlignment.Center;
            canvas.Children.Add(wait);
            // the game's pot, once made (a moment, the first time); redrawn only if the picture can now be shown
            if (src.EnsurePot is { } ensure)
                _ = ensure().ContinueWith(t => Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (t.IsCompletedSuccessfully && t.Result && src.Pot() != null) redraw(); }));
        }
        // what's in the pot: in an arc over its opening, each one taken out by a click
        for (int i = 0; i < Pot.Count; i++)
        {
            int idx = i;
            double a = Math.PI * (0.18 + 0.64 * (Pot.Count == 1 ? 0.5 : (double)i / (Pot.Count - 1)));
            double cx = W / 2 - Math.Cos(a) * 120, cy = 92 - Math.Sin(a) * 48;
            var ing = src.Data.IngredientById[Pot[i]];
            Control face = src.Icon(Pot[i], 64) is { } icon ? new Image { Source = icon, Width = 58, Height = 58, Clip = new EllipseGeometry(new Rect(0, 0, 58, 58)) }
                : new TextBlock { Text = src.DisplayName(ing.Id, ing.Name), FontSize = 11, TextWrapping = TextWrapping.Wrap, Width = 58, TextAlignment = TextAlignment.Center };
            var b = new Button { Content = face, Padding = new Thickness(2), Background = new SolidColorBrush(Look.Parse("#B0071116")), BorderBrush = Ui.Brush("Glow"), CornerRadius = new CornerRadius(30), Width = 66, Height = 66 };
            ToolTip.SetTip(b, src.DisplayName(ing.Id, ing.Name) + (L10n.Chinese ? "（点击取出）" : " (click to take it out)"));
            b.Click += (_, _) => { Pot.RemoveAt(idx); redraw(); };
            Canvas.SetLeft(b, cx - 33); Canvas.SetTop(b, cy - 33);
            canvas.Children.Add(b);
        }
        var hint = Ui.Text(Pot.Count == 0 ? "Drag ingredients into the pot, or click them" : (L10n.Chinese ? $"已放入 {Pot.Count}/5 · 点击食材可取出" : $"{Pot.Count} of 5 · click one to take it out"), "faint small");
        hint.HorizontalAlignment = HorizontalAlignment.Center;
        var target = new Border { Child = Ui.Stack(4, canvas, hint), Padding = new Thickness(8), CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(1.5), BorderBrush = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Center, Background = Brushes.Transparent };
        Drag.Target(target, d => d.StartsWith("ing:", StringComparison.Ordinal) && Pot.Count < 5, d => Add(d[4..]));
        return target;
    }

    Control Result()
    {
        if (Pot.Count == 0) return Ui.Text("Add up to five ingredients. The result uses the game's own cooking rules.", "muted");
        CookResult r;
        try { r = CookingSimulator.Cook(Pot, src.Data, BloodMoon); }
        catch (ArgumentException e) { return Ui.Text(e.Message, "muted"); }
        var dish = Ui.Text(src.DisplayName(src.DishActor(r.RecipeId, r.Effect), r.Name)); dish.FontSize = 22; dish.FontWeight = FontWeight.SemiBold; dish.Foreground = Ui.Brush("Glow2");
        var actor = src.DishActor(r.RecipeId, r.Effect);
        var pic = Ui.Img(src.Icon(actor, 72), 72);
        var s = Ui.Stack(8, Ui.Text("RESULT", "eyebrow"), pic != null ? Ui.Row(12, pic, dish) : dish);
        if (Ui.GameDesc(src.Desc(actor) ?? src.Desc(r.RecipeId)) is { } gd) s.Children.Add(gd);
        if (r.FullRestore) s.Children.Add(Ui.Row(8, Ui.Tag("Full recovery", "done"), Ui.Text(L10n.Chinese ? $"+{r.ExtraHearts} 颗额外心心" : $"+{r.ExtraHearts} extra hearts")));
        else s.Children.Add(Ui.Row(8, Hearts(r.Hearts), Ui.Text(L10n.Chinese ? $"{r.Hearts / 4.0:0.##} 颗心" : (r.Hearts == 4 ? "1 heart" : $"{r.Hearts / 4.0:0.##} hearts"), "muted")));
        if (r.Effect != null)
        {
            var parts = new List<string>();
            if (r.Effect == "sunny") parts.Add(L10n.Chinese ? $"恢复 {r.Level / 4.0:0.##} 颗因瘴气受损的心心" : $"restores {r.Level / 4.0:0.##} gloom-damaged hearts");
            else if (r.Level is > 0 and <= 3 && r.Effect is not ("hearty" or "energizing" or "enduring")) parts.Add(L10n.Chinese ? $"等级 {r.Level}" : $"level {r.Level}");
            if (r.DurationSec > 0) parts.Add($"{r.DurationSec / 60}:{r.DurationSec % 60:00}");
            if (r.StaminaWheels is double w) parts.Add(L10n.Chinese ? $"{w:0.#} 圈精力" : $"{w:0.#} wheel{(w == 1 ? "" : "s")}");
            if (r.ExtraStaminaWheels is double ew) parts.Add(L10n.Chinese ? $"+{ew:0.#} 圈额外精力" : $"+{ew:0.#} wheels");
            s.Children.Add(Ui.Row(8, Ui.Tag(src.EffectLabel(r.Effect), "orange"), Ui.Text(string.Join(" · ", parts), "small")));
        }
        s.Children.Add(Ui.Text(L10n.Chinese ? $"售价 {r.SellPrice} 卢比 · 大成功：{L10n.T(r.Critical)}（概率 {r.CritChance}%）" : $"Sells for {r.SellPrice} rupees · critical cook: {r.Critical} ({r.CritChance}%)", "muted small"));
        foreach (var w in r.Warnings) s.Children.Add(new Border { Classes = { "note" }, Child = Ui.Text(w, "small") });
        if (src.Note != null) s.Children.Add(Ui.Text(src.Note, "faint"));
        return s;
    }

    static Control Hearts(int quarters)
    {
        int full = Math.Min(quarters / 4, 40);
        var t = Ui.Text(new string('♥', full) + (quarters % 4 > 0 ? "♥" : ""));
        t.Foreground = new SolidColorBrush(Look.Parse("#FF6B81")); t.FontSize = 18; t.TextWrapping = TextWrapping.Wrap; t.MaxWidth = 360;
        return t;
    }
}
