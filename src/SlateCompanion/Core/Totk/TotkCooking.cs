using System.Text.Json;
using SlateCompanion.Cooking;

namespace SlateCompanion.Totk;

/// <summary>
/// The Tears of the Kingdom cooking pot's data, from the player's own game files: every ingredient's hearts, effect,
/// potency, spice bonuses and prices (RSDB/PouchActorInfo), its cooking tags (RSDB/Tag), and the recipe table and
/// cooking constants (Cooking/CookingTable). It is put in the same shape as Breath of the Wild's, so the same cooking
/// steps run on it. Built once (a second or two) and kept next to data.json as cooking/ingredients.json and recipes.json.
/// </summary>
public static class TotkCooking
{
    /// <summary>The game's effect types, by the names the cooking table uses, to the ids the pot uses (the game's own
    /// words: Sunny, Bright, Sticky…). LifeRepair is called HeartRepair in the game's text.</summary>
    static readonly Dictionary<string, string> TextKey = new() { ["LifeRepair"] = "HeartRepair" };

    static readonly Dictionary<string, string> Category = new()
    {
        ["CookFruit"] = "fruit", ["CookMushroom"] = "mushroom", ["CookPlant"] = "plant", ["CookMeat"] = "meat", ["CookFish"] = "fish",
        ["CookInsect"] = "critter", ["CookEnemy"] = "monster_part", ["CookGolem"] = "construct_part", ["CookForeign"] = "dragon_part",
        ["CookOre"] = "ore", ["CookSpice"] = "spice", ["CookEgg"] = "egg", ["CookMilk"] = "milk", ["CookButter"] = "butter", ["CookSugar"] = "sugar",
        ["CookSalt"] = "salt", ["CookRice"] = "grain", ["CookWheat"] = "grain",
    };

    static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false };

    static string Folder(string gameFolder) => Path.Combine(gameFolder, "cooking");

    /// <summary>The pot's data: read from the folder if built, else built from the game files (null when they aren't there).</summary>
    public static CookingData? Load(string gameFolder, string? installFolder, TotkData data)
    {
        var dir = Folder(gameFolder);
        var ing = Path.Combine(dir, "ingredients.json");
        var rec = Path.Combine(dir, "recipes.json");
        try
        {
            if (File.Exists(ing) && File.Exists(rec)) return CookingData.Load(ing, rec);
        }
        catch (Exception e) when (e is IOException or JsonException or InvalidDataException) { Log.Warn("TOTK cooking data unreadable, building again: " + e.Message); }
        using var f = TotkFiles.Open(installFolder);
        if (f == null) return null;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var (ingredients, recipes) = Build(f, data.CookingSource ?? data);
        Directory.CreateDirectory(dir);
        File.WriteAllText(ing, JsonSerializer.Serialize(new { ingredients }, Options));
        File.WriteAllText(rec, JsonSerializer.Serialize(recipes, Options));
        Log.Info($"TOTK cooking data built in {sw.ElapsedMilliseconds} ms: {ingredients.Count} ingredients, {recipes.Table.Recipes.Count} recipes");
        return CookingData.Load(ing, rec);
    }

    /// <summary>The pot's picture, kept next to the pot's data (cooking/pot.png).</summary>
    public static string PotPicture(string gameFolder) => Path.Combine(Folder(gameFolder), "pot.png");

    /// <summary>
    /// The game's own picture of the pot Link cooks in (the Zonai Portable Pot over its fire, the 1080-pixel picture
    /// of the Zonai devices screen), cut to the pot and kept as cooking/pot.png. False when the game files aren't there.
    /// </summary>
    public static bool EnsurePot(string gameFolder, string? installFolder)
    {
        var file = PotPicture(gameFolder);
        if (File.Exists(file)) return true;
        using var f = TotkFiles.Open(installFolder);
        if (f == null) return false;
        var t = TotkTex.Load(f, "UI/Tex/SpecialParts/SpObj_CookSetOnFire_A_01.bntx.zs") ?? TotkTex.Load(f, "UI/Tex/Icon/SpObj_CookSetOnFire_A_01.bntx.zs");
        if (t is not { } tex) return false;
        // cut to what isn't see-through, with a little room around it
        int x0 = tex.w, y0 = tex.h, x1 = -1, y1 = -1;
        for (int y = 0; y < tex.h; y++)
            for (int x = 0; x < tex.w; x++)
                if (tex.rgba[(y * tex.w + x) * 4 + 3] > 8) { x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y); }
        if (x1 < 0) return false;
        int pad = Math.Max(4, (x1 - x0) / 40);
        x0 = Math.Max(0, x0 - pad); y0 = Math.Max(0, y0 - pad); x1 = Math.Min(tex.w - 1, x1 + pad); y1 = Math.Min(tex.h - 1, y1 + pad);
        int w = x1 - x0 + 1, h = y1 - y0 + 1;
        var cut = new byte[w * h * 4];
        for (int y = 0; y < h; y++) Buffer.BlockCopy(tex.rgba, ((y0 + y) * tex.w + x0) * 4, cut, y * w * 4, w * 4);
        TotkTex.Save(cut, w, h, file + ".tmp.png");
        File.Move(file + ".tmp.png", file, true);
        Log.Info($"TOTK cooking pot picture made ({w}x{h})");
        return true;
    }

    sealed record Recipes(RecipeTable Table, List<Dish> Dishes, CookingSystem System);

    static (List<Ingredient>, Recipes) Build(TotkFiles f, TotkData data)
    {
        var names = data.Items.GroupBy(i => i.Id).ToDictionary(g => g.Key, g => g.First());
        var cook = Byml.Dict(Byml.Parse(f.Read("Cooking/CookingTable.game__cooking__Table.bgyml"))) ?? throw new InvalidDataException("No cooking table");
        var sys = Byml.Dict(cook.GetValueOrDefault("SystemData")) ?? [];

        // effects: the game's type name → the word the game uses for it ("AllSpeed" → "hasty")
        var effectId = new Dictionary<string, string>();
        var effects = new Dictionary<string, EffectDef>();
        foreach (var e in Byml.List(sys.GetValueOrDefault("EffectList")))
        {
            var type = Byml.Str(e, "Name") ?? "";
            if (type is "" or "LifeRecover") continue;
            var word = data.Effects.GetValueOrDefault(TextKey.GetValueOrDefault(type, type)) ?? type;
            var id = word.ToLowerInvariant();
            effectId[type] = id;
            effects[id] = new EffectDef
            {
                GameName = type, BaseTime = (int)Byml.Int(Byml.Get(e, "BaseTime")), Rate = Byml.Num(Byml.Get(e, "Rate")),
                Max = (int)Byml.Int(Byml.Get(e, "MaxLv")), Min = (int)Byml.Int(Byml.Get(e, "MinLv")), CritAmount = (int)Byml.Int(Byml.Get(e, "SuperSuccessAddVolume")),
            };
        }
        var life = Byml.List(sys.GetValueOrDefault("EffectList")).FirstOrDefault(e => Byml.Str(e, "Name") == "LifeRecover");

        // tags: a bit per actor and tag
        var tags = Byml.Dict(Byml.Parse(f.Read(f.Versioned("RSDB/Tag", ".rstbl.byml.zs")))) ?? [];
        var tagList = Byml.List(tags.GetValueOrDefault("TagList")).Select(t => t as string ?? "").ToList();
        var paths = Byml.List(tags.GetValueOrDefault("PathList")).Select(p => p as string ?? "").ToList();
        var bits = tags.GetValueOrDefault("BitTable") as byte[] ?? [];
        var tagsOf = new Dictionary<string, List<string>>();
        var cookTags = tagList.Select((t, j) => (t, j)).Where(x => x.t.StartsWith("Cook", StringComparison.Ordinal)).ToList();
        for (int i = 0; i * 3 + 1 < paths.Count; i++)
        {
            var actor = paths[i * 3 + 1];
            var mine = new List<string>();
            foreach (var (t, j) in cookTags)
            {
                long bit = (long)i * tagList.Count + j;
                if (bit / 8 < bits.Length && (bits[bit / 8] >> (int)(bit % 8) & 1) == 1) mine.Add(t);
            }
            if (mine.Count > 0) tagsOf[actor] = mine;
        }

        // ingredients: whatever has a cooking tag and is something the pouch holds
        var ingredients = new List<Ingredient>();
        foreach (var row in Byml.List(Byml.Parse(f.Read(f.Versioned("RSDB/PouchActorInfo", ".rstbl.byml.zs")))).Select(Byml.Dict).OfType<Dictionary<string, object?>>())
        {
            var id = row.GetValueOrDefault("__RowId") as string ?? "";
            if (!tagsOf.TryGetValue(id, out var t) || row.GetValueOrDefault("PouchCategory") as string != "Material") continue;
            if (!names.TryGetValue(id, out var item)) continue;
            var cure = row.GetValueOrDefault("CureEffectType") as string ?? "None";
            ingredients.Add(new Ingredient
            {
                Id = id, Name = item.Name,
                Category = t.Select(x => Category.GetValueOrDefault(x)).FirstOrDefault(x => x != null) ?? "other",
                Hearts = (int)Byml.Int(row.GetValueOrDefault("HitPointRecover")),
                Effect = cure != "None" ? effectId.GetValueOrDefault(cure) : null,
                Potency = cure != "None" ? (int)Byml.Int(row.GetValueOrDefault("CureEffectLevel")) : 0,
                TimeBoost = (int)Byml.Int(row.GetValueOrDefault("SpiceBoostEffectiveTime")),
                HpBoost = (int)Byml.Int(row.GetValueOrDefault("SpiceBoostHitPointRecover")),
                CritBoost = (int)Byml.Int(row.GetValueOrDefault("SpiceBoostSuccessRate")),
                SellPrice = (int)Byml.Int(row.GetValueOrDefault("SellingPrice")),
                BuyPrice = (int)Byml.Int(row.GetValueOrDefault("BuyingPrice")),
                Tags = t,
            });
        }
        ingredients.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));

        // the recipe table, in its own order (the first match wins)
        var table = new RecipeTable();
        int n = 0;
        foreach (var r in Byml.List(cook.GetValueOrDefault("RecipeList")))
        {
            var e = new MultiRecipeEntry { Index = n++, Result = Byml.Str(r, "ResultActorName") ?? "", Hb = (int)Byml.Int(Byml.Get(Byml.Get(r, "Bonus"), "Heart")) };
            foreach (var slot in Byml.List(Byml.Get(r, "MaterialList")))
            {
                var targets = Byml.List(Byml.Get(slot, "TargetList"));
                var actors = targets.Where(x => Byml.Str(x, "Type") != "Tag").Select(x => Byml.Str(x, "Name") ?? "").ToList();
                var tagSlot = targets.Where(x => Byml.Str(x, "Type") == "Tag").Select(x => Byml.Str(x, "Name") ?? "").ToList();
                if (actors.Count > 0) e.Actors.Add(actors);
                if (tagSlot.Count > 0) e.Tags.Add(tagSlot);
            }
            table.Recipes.Add(e);
        }
        n = 0;
        foreach (var r in Byml.List(cook.GetValueOrDefault("SingleRecipeList")))
        {
            var e = new SingleRecipeEntry { Index = n++, Result = Byml.Str(r, "ResultActorName") ?? "", Hb = (int)Byml.Int(Byml.Get(Byml.Get(r, "Bonus"), "Heart")) };
            foreach (var x in Byml.List(Byml.Get(Byml.List(Byml.Get(r, "MaterialList")).FirstOrDefault(), "TargetList")))
                (Byml.Str(x, "Type") == "Tag" ? e.Tags : e.Actors).Add(Byml.Str(x, "Name") ?? "");
            table.SingleRecipes.Add(e);
        }

        // dish names (the pot names its result; the recipe list has its own screen)
        var results = table.Recipes.Select(r => r.Result).Concat(table.SingleRecipes.Select(r => r.Result))
            .Append(CookingSimulator.DubiousFoodId).Append(CookingSimulator.RockHardFoodId).Append(CookingSimulator.ElixirId).Append(CookingSimulator.FairyTonicId).Distinct();
        var dishes = results.Where(names.ContainsKey).Select(id => new Dish { Id = id, Name = names[id].Name }).ToList();

        static List<T> Rates<T>(object? list, string key, Func<double, T> conv) =>
            Byml.List(list).OrderBy(x => Byml.Int(Byml.Get(x, key))).Select(x => conv(Byml.Num(Byml.Get(x, "Rate")))).ToList();
        var system = new CookingSystem
        {
            LifeRecoverMultiplier = Byml.Num(sys.GetValueOrDefault("LifeRecoverRate")) is > 0 and var lr ? lr : 2,
            // (the table's FailLifeRecover is in hearts; the pot counts quarter hearts)
            FailLifeRecover = 4 * Math.Max(1, (int)Byml.Int(sys.GetValueOrDefault("FailLifeRecover"))),
            FailLifeRecoverMultiplier = 1,
            StoneFoodLifeRecover = 1,
            PriceMultiplierByCount = Rates(sys.GetValueOrDefault("PriceRateList"), "MaterialNum", v => v),
            CritRateByDistinctCount = Rates(sys.GetValueOrDefault("SuperSuccessRateList"), "MaterialTypeNum", v => (int)v),
            CritExtraTime = (int)Byml.Int(sys.GetValueOrDefault("SuperSuccessAddEffectiveTime")),
            Effects = effects,
            LifeRecover = new LifeRecoverDef { Max = (int)Byml.Int(Byml.Get(life, "MaxLv")) is > 0 and var m ? m : 120, CritAmount = (int)Byml.Int(Byml.Get(life, "SuperSuccessAddVolume")) },
            ElixirNames = effects.Keys.ToDictionary(k => k, k => char.ToUpperInvariant(k[0]) + k[1..] + " " + (names.GetValueOrDefault(CookingSimulator.ElixirId)?.Name ?? "Elixir")),
        };
        return (ingredients, new Recipes(table, dishes, system));
    }
}
