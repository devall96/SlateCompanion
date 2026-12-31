using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SlateCompanion.Cooking;

namespace SlateCompanion.UI.Views;

/// <summary>Cooking: the pot (the game's own rules, checked against 617 real results), every recipe and ingredient.</summary>
public sealed class CookingView : ViewBase
{
    static readonly Dictionary<string, string> EffectLabel = new()
    {
        ["chilly"] = "Chilly (heat resist)", ["spicy"] = "Spicy (cold resist)", ["electro"] = "Electro (shock resist)", ["fireproof"] = "Fireproof",
        ["hasty"] = "Hasty (speed)", ["sneaky"] = "Sneaky (stealth)", ["mighty"] = "Mighty (attack)", ["tough"] = "Tough (defense)",
        ["enduring"] = "Enduring (extra stamina)", ["energizing"] = "Energizing (stamina)", ["hearty"] = "Hearty (extra hearts)",
    };
    CookingPot pot = null!;
    Dictionary<string, int>? carried;

    /// <summary>How many of each thing the linked save's pouch holds (null: no save).</summary>
    static Dictionary<string, int>? Carried()
    {
        if (Program.Demo || App.Progress.SlotPath is not { } p) return null;
        try { return Equipment.Pouch(SaveFile.Load(Path.Combine(p, "game_data.sav"))).GroupBy(x => x.actor).ToDictionary(g => g.Key, g => g.Sum(x => x.value)); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or FormatException) { return null; }
    }
    readonly ContentControl body = new();
    string tab = "pot", cat = "", q = "";
    CookingData data = null!;
    List<Ingredient> ings = [];

    protected override Control Build()
    {
        data = App.Data.Cooking;
        carried = Carried();
        ings = data.Ingredients.Where(i => i.VariantOf == null || i.VariantOf.Count == 0).OrderBy(i => i.Name).ToList();
        pot = new CookingPot(new PotSource
        {
            Data = data, Icon = (id, size) => Assets.Icon(id, size), Desc = Assets.Desc, DishActor = Assets.DishActor,
            Pot = Assets.PotPicture, EnsurePot = Assets.EnsurePotAsync, EffectLabel = e => EffectLabel.GetValueOrDefault(e, e),
            Carried = id => carried == null ? null : carried.GetValueOrDefault(id),
        }, Draw);
        var tabs = Rows.Chips([("pot", "Cooking pot"), ("recipes", "Recipes"), ("ingredients", "Ingredients")], tab, t => { tab = t; q = ""; Draw(); });
        return Rows.Page(Ui.Header("Cooking", tabs), body);
    }

    protected override void OnShown(object? arg)
    {
        if (arg is ValueTuple<string, string> a)
        {
            if (a.Item1 == "ingredient") { tab = "pot"; pot.Pot.Clear(); pot.Pot.Add(a.Item2); }
            else if (a.Item1 == "recipe") { tab = "recipes"; q = Ui.Norm(data.DishNameById.GetValueOrDefault(a.Item2)); }
        }
        Draw();
    }

    void Draw() => body.Content = tab switch { "recipes" => Recipes(), "ingredients" => Ingredients(), _ => pot.View() };

    static string Pretty(string category) => GameData.TitleCase(category.Replace('_', ' '));

    ComboBox CategoryBox()
    {
        var raw = ings.Select(i => i.Category).Distinct().OrderBy(c => c).ToList();
        var box = new ComboBox { ItemsSource = new[] { "All" }.Concat(raw.Select(Pretty)).Select(L10n.T).ToList(), SelectedIndex = cat == "" ? 0 : raw.IndexOf(cat) + 1, MinWidth = 150 };
        box.SelectionChanged += (_, _) => { cat = box.SelectedIndex <= 0 ? "" : raw[box.SelectedIndex - 1]; Draw(); };
        return box;
    }

    Control Recipes()
    {
        string Slot(DishSlot s) => s.AnyOf != null ? string.Join(L10n.Chinese ? " 或 " : " or ", s.AnyOf.Select(i => data.IngredientById.TryGetValue(i, out var x) ? Assets.DisplayActor(x.Id, x.Name) : i))
            : (L10n.Chinese ? "任意" : "any ") + string.Join(" / ", (s.AnyOfTags ?? []).Select(t => L10n.Chinese ? L10n.T(GameData.TitleCase(t.Replace("Cook", "").Trim())) : t.Replace("Cook", "").Trim().ToLowerInvariant()));
        var md = new MasterDetail<Dish>(
            d => Rows.Item(Ui.Img(Assets.Icon(Assets.DishActor(d.BaseId ?? d.Id, d.Effect), 36), 36), Assets.DisplayActor(Assets.DishActor(d.BaseId ?? d.Id, d.Effect), d.Name), d.Kind),
            d =>
            {
                var actor = Assets.DishActor(d.BaseId ?? d.Id, d.Effect);
                var s = Ui.StackOf(10, Ui.Img(Assets.Icon(actor, 96), 96), Ui.Text(Assets.DisplayActor(actor, d.Name), "h3"), Ui.Tag(d.Kind), Ui.GameDesc(Assets.Desc(actor) ?? Assets.Desc(d.Id)));
                s.Children.Add(Ui.Text("WAYS TO MAKE IT", "h2"));
                foreach (var req in d.Requires.Take(8)) s.Children.Add(Ui.Text("• " + string.Join(" + ", req.Slots.Select(Slot)), "small"));
                if (!string.IsNullOrEmpty(d.Notes)) s.Children.Add(Ui.Text(d.Notes, "muted small"));
                s.Children.Add(Ui.Text("Effect names (Hasty, Mighty…) come from the ingredients, not the recipe.", "faint"));
                return s;
            }, 460, () => Ui.Text("Pick a dish to see what goes into it.", "muted"));
        md.SetItems(data.Dishes.Where(d => q == "" || Ui.Norm(d.Name).Contains(q) || Ui.Norm(Assets.DisplayActor(Assets.DishActor(d.BaseId ?? d.Id, d.Effect), d.Name)).Contains(q)).OrderBy(d => d.Name).ToList(), q == "" ? null : _ => true);
        var search = Rows.SearchBox("Find a recipe…", s => { q = s; Draw(); }, 260, q);
        var g = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        g.Children.Add(search);
        md.Margin = new Thickness(0, 12, 0, 0); Grid.SetRow(md, 1); g.Children.Add(md);
        return g;
    }

    Control Ingredients()
    {
        var md = new MasterDetail<Ingredient>(
            i => Rows.Item(Ui.Img(Assets.Icon(i.Id, 36), 36), Assets.DisplayActor(i.Id, i.Name), L10n.Joined([Pretty(i.Category), i.Effect != null && L10n.Chinese ? EffectLabel.GetValueOrDefault(i.Effect, i.Effect) : i.Effect]), Ui.Text(i.Hearts > 0 ? $"{i.Hearts / 4.0:0.##}♥" : "", "mono faint")),
            i => Ui.StackOf(8, Ui.Img(Assets.Icon(i.Id, 96), 96), Ui.Text(Assets.DisplayActor(i.Id, i.Name), "h3"), Ui.Text(Pretty(i.Category), "muted"), Ui.GameDesc(Assets.Desc(i.Id)),
                Ui.Text(L10n.Chinese ? $"生食恢复：{i.Hearts / 4.0:0.##} 颗心 · 售价 {i.SellPrice} 卢比" + (i.BuyPrice > 0 ? $" · 买价 {i.BuyPrice} 卢比" : "") : $"Hearts (raw): {i.Hearts / 4.0:0.##} · sells for {i.SellPrice} rupees" + (i.BuyPrice > 0 ? $" · buy {i.BuyPrice}" : ""), "small"),
                Ui.Text(i.Effect != null ? (L10n.Chinese ? $"效果：{L10n.T(EffectLabel.GetValueOrDefault(i.Effect, i.Effect))}（强度 {i.Potency}）" : $"Effect: {EffectLabel.GetValueOrDefault(i.Effect, i.Effect)} (potency {i.Potency})") : "No effect", "small"),
                Ui.Text(string.IsNullOrEmpty(i.WhereFound) ? "" : "Where: " + i.WhereFound, "small muted"),
                Ui.Button("Put in the pot", () => { tab = "pot"; if (pot.Pot.Count < 5) pot.Pot.Add(i.Id); Draw(); }, "small")),
            420, () => Ui.Text("Pick an ingredient.", "muted"));
        md.SetItems(ings.Where(i => (cat == "" || i.Category == cat) && (q == "" || Ui.Norm(i.Name).Contains(q) || Ui.Norm(Assets.DisplayActor(i.Id, i.Name)).Contains(q))).ToList());
        var search = Rows.SearchBox("Find an ingredient…", s => { q = s; Draw(); }, 260, q);
        var g = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        g.Children.Add(Ui.Row(10, search, CategoryBox()));
        md.Margin = new Thickness(0, 12, 0, 0); Grid.SetRow(md, 1); g.Children.Add(md);
        return g;
    }
}
