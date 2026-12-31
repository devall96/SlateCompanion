using System.Diagnostics;
using System.Text.Json;
using SkiaSharp;

namespace SlateCompanion.Totk;

/// <summary>
/// Builds the Tears of the Kingdom side of Slate Companion from the player's own game files, once: the map's three
/// layers (UI/Map/MainField: 12 x 10 squares of 3000 x 3000 ASTC each) become WebP tile pyramids like the Savage Wind
/// map, item icons and compendium pictures become PNG and JPEG files, and the game's tables and text become data.json.
/// Everything goes to the app's own folder (totk/game); the game files are only read.
/// </summary>
public sealed class TotkBuilder
{
    public const int Version = 1;
    const int Square = 3000, Cols = 12, RowsN = 10, MapW = Cols * Square, MapH = RowsN * Square, Tile = 256;
    public static readonly string[] Layers = ["surface", "sky", "depths"];
    static readonly Dictionary<string, byte[]> Backgrounds = new()
    {
        ["surface"] = [0x2a, 0x26, 0x1a], ["sky"] = [0x3a, 0x40, 0x48], ["depths"] = [0x0c, 0x0d, 0x12],
    };

    readonly string outDir;
    readonly Lock gate = new();
    public string State { get; private set; } = "none";   // none | building | ready | error
    public double Progress { get; private set; }
    public string Message { get; private set; } = "";
    CancellationTokenSource? cts;
    public event Action? Finished;

    public TotkBuilder(string totkFolder)
    {
        outDir = Path.Combine(totkFolder, "game");
        if (Built(outDir)) State = "ready";
    }

    public string Folder => outDir;
    static bool Built(string dir)
    {
        try
        {
            using var m = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "meta.json")));
            return m.RootElement.GetProperty("version").GetInt32() >= Version;
        }
        catch (Exception e) when (e is IOException or JsonException or KeyNotFoundException or UnauthorizedAccessException or InvalidOperationException) { return false; }
    }

    public bool Start(string install, string lang = "USen")
    {
        lock (gate)
        {
            if (State == "building") return false;
            State = "building"; Progress = 0; Message = "Starting";
            cts = new CancellationTokenSource();
        }
        var token = cts.Token;
        new Thread(() => Run(install, lang, token)) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "totk build" }.Start();
        return true;
    }

    public void Cancel() => cts?.Cancel();

    /// <summary>Builds in the calling thread (the --totk-build command and tests).</summary>
    public void RunNow(string install, string lang, CancellationToken ct = default)
    {
        State = "building";
        Run(install, lang, ct);
    }

    void Run(string install, string lang, CancellationToken ct)
    {
        var tmp = outDir + ".building";
        var sw = Stopwatch.StartNew();
        try
        {
            using var f = TotkFiles.Open(install) ?? throw new DirectoryNotFoundException("No Tears of the Kingdom game files were found there.");
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            Directory.CreateDirectory(tmp);
            Message = "Reading the game's text and tables";
            var data = BuildData(f, lang);
            Progress = 0.04;
            Message = "Reading the item pictures";
            int icons = Pictures(f, data, tmp, ct);
            Message = "Reading the map icons";
            MapIcons(f, Path.Combine(tmp, "mapicons"));
            File.WriteAllText(Path.Combine(tmp, "data.json"), JsonSerializer.Serialize(data, TotkData.Json));
            Progress = 0.12;
            long bytes = 0;
            for (int i = 0; i < Layers.Length; i++)
            {
                int li = i;
                Message = $"Building the {Layers[i]} map";
                bytes += BuildLayer(f, Layers[i], Path.Combine(tmp, "tiles", Layers[i]), p => Progress = 0.12 + 0.88 * (li + p) / Layers.Length, ct);
            }
            var meta = new { version = Version, language = lang, built = DateTime.UtcNow, seconds = (int)sw.Elapsed.TotalSeconds, icons, bytes, tileSize = Tile, maxNativeZoom = 8, width = MapW, height = MapH };
            File.WriteAllText(Path.Combine(tmp, "meta.json"), JsonSerializer.Serialize(meta));
            ct.ThrowIfCancellationRequested();
            Message = "Putting the new files in place";
            var old = outDir + ".old";
            if (Directory.Exists(old)) Directory.Delete(old, true);
            if (Directory.Exists(outDir)) Directory.Move(outDir, old);
            Directory.Move(tmp, outDir);
            if (Directory.Exists(old)) Directory.Delete(old, true);
            Progress = 1; Message = $"Built in {sw.Elapsed.TotalSeconds:0} s"; State = "ready";
            Log.Info($"Tears of the Kingdom files built in {sw.Elapsed.TotalSeconds:0} s");
        }
        catch (OperationCanceledException)
        {
            TryDelete(tmp);
            Message = "Cancelled"; State = Built(outDir) ? "ready" : "none";
        }
        catch (Exception e)
        {
            TryDelete(tmp);
            Message = e.Message; State = "error";
            Log.Error("Building from the Tears of the Kingdom files failed", e);
        }
        finally
        {
            GC.Collect(2, GCCollectionMode.Aggressive, true, true);
            Finished?.Invoke();
        }
    }

    // ------------------------------------------------------------------ map icons

    /// <summary>The game's own map icons (shrines, towers, Koroks...), as PNGs named as the game names them.</summary>
    public string MapIconFolder => Path.Combine(outDir, "mapicons");
    public event Action? MapIconsAdded;
    int addingIcons;

    /// <summary>
    /// The map's icons from the game's layout (UI/LayoutArchive/Common...blarc → timg/__Combined.bntx): every texture
    /// whose name says it's for the map. A "done" file marks the set complete. Returns how many were saved.
    /// </summary>
    public static int MapIcons(TotkFiles f, string dir)
    {
        var blarc = TotkFiles.Newest(f.List("UI/LayoutArchive/").Where(n => Path.GetFileName(n).StartsWith("Common.", StringComparison.Ordinal) && n.EndsWith(".blarc.zs", StringComparison.Ordinal)));
        if (blarc == null) return 0;
        var layout = GameAssets.Sarc(f.Read(blarc));
        if (!layout.TryGetValue("timg/__Combined.bntx", out var bntx)) return 0;
        Directory.CreateDirectory(dir);
        int n = 0;
        foreach (var t in GameAssets.Textures(bntx))
        {
            var name = t.Name.Split('^', '+')[0];
            if (!name.Contains("Map", StringComparison.Ordinal) && !name.Contains("Stamp", StringComparison.Ordinal)) continue;
            byte[] px;
            try { px = TotkTex.Rgba(t); } catch (NotSupportedException) { continue; }
            TotkTex.Save(px, t.Width, t.Height, Path.Combine(dir, name + ".png"));
            n++;
        }
        File.WriteAllText(Path.Combine(dir, "done"), n.ToString());
        return n;
    }

    /// <summary>
    /// Files built before the map icons were read: read just them, in the background (a few seconds), so the map shows
    /// the game's icons without building everything again.
    /// </summary>
    public void EnsureMapIcons(string? install)
    {
        if (State != "ready" || install == null || File.Exists(Path.Combine(MapIconFolder, "done"))) return;
        if (Interlocked.Exchange(ref addingIcons, 1) == 1) return;
        Task.Run(() =>
        {
            var tmp = MapIconFolder + ".building";
            try
            {
                using var f = TotkFiles.Open(install);
                if (f == null) return;
                TryDelete(tmp);
                int n = MapIcons(f, tmp);
                if (n == 0) return;
                TryDelete(MapIconFolder);
                Directory.Move(tmp, MapIconFolder);
                Log.Info($"Tears of the Kingdom map icons read: {n}");
                MapIconsAdded?.Invoke();
            }
            catch (Exception e) { Log.Warn("The TOTK map icons couldn't be read: " + e.Message); TryDelete(tmp); }
            finally { Interlocked.Exchange(ref addingIcons, 0); }
        });
    }

    static void TryDelete(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Warn("Couldn't delete a build folder: " + e.Message); }
    }

    // ------------------------------------------------------------------ tables and text

    static string Short(string? workPath) => workPath == null ? "" : Path.GetFileName(workPath).Split('.')[0];

    static Dictionary<string, string> Msbt(Dictionary<string, byte[]> mals, string file) =>
        mals.TryGetValue(file, out var b) ? GameText.Read(b) : [];

    static List<Dictionary<string, object?>> Table(TotkFiles f, string name) =>
        Byml.List(Byml.Parse(f.Read(f.Versioned("RSDB/" + name, ".rstbl.byml.zs")))).Select(Byml.Dict).OfType<Dictionary<string, object?>>().ToList();

    static string Clean(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ").Trim();

    // Only the view is translated. Keep the original tables for cooking and never write the overlay to data.json.
    internal static TotkData ChineseView(TotkData source, string? install)
    {
        // (a text language picked in Settings, such as Traditional Chinese, stays as picked)
        if (source.Language is not ("USen" or "EUen") || string.IsNullOrEmpty(install)) return source;
        try
        {
            using var f = TotkFiles.Open(install);
            if (f == null || f.FindVersioned("Mals/CNzh", ".sarc.zs") is not { } path) return source;
            var cn = GameAssets.Sarc(f.Read(path));
            var loc = Msbt(cn, "LocationMsg/Location.msbt");
            var pouch = Msbt(cn, "ActorMsg/PouchContent.msbt");
            var book = Msbt(cn, "ActorMsg/PictureBook.msbt");
            var tips = Msbt(cn, "StaticMsg/Tips.msbt");
            var effects = Msbt(cn, "StaticMsg/CookEffect.msbt");
            var npc = Msbt(cn, "ActorMsg/Npc.msbt");
            static string? Text(Dictionary<string, string> table, string key, string? fallback) =>
                table.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : fallback;
            static string Name(Dictionary<string, string> table, string key, string fallback) =>
                Text(table, key, null) is { } value ? Clean(value) : fallback;
            TotkPlace Place(TotkPlace p) => p with { Name = Name(loc, p.Id, p.Name) };

            // Recover the original IDs, never reverse-map possibly ambiguous display names.
            var requests = Table(f, "Challenge").GroupBy(r => Short(Byml.Str(r, "__RowId")))
                .Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single());
            var original = source.Quests.Count > 0 && f.FindVersioned("Mals/" + source.Language, ".sarc.zs") is { } src
                ? GameAssets.Sarc(f.Read(src)) : new Dictionary<string, byte[]>();
            TotkQuest Quest(TotkQuest q)
            {
                var file = $"ChallengeMsg/Info_{q.Id}.msbt";
                var text = Msbt(cn, file);
                var steps = Msbt(original, file).Where(k => k.Key.StartsWith("Step", StringComparison.Ordinal))
                    .OrderBy(k => int.TryParse(k.Key[4..], out var n) ? n : 99).ToArray();
                var giver = q.Giver;
                var location = q.Location;
                if (requests.TryGetValue(q.Id, out var row))
                {
                    if (Byml.Str(row, "RequestActor") is { } who) giver = Text(npc, Short(who) + "_Name", giver);
                    if (Byml.Str(row, "RequestLocation") is { } where) location = Text(loc, Short(where), location);
                }
                return q with
                {
                    Name = Name(text, "Name", q.Name), Giver = giver, Location = location,
                    Intro = Text(text, "Order", q.Intro), Done = Text(text, "Complete", q.Done),
                    StepTexts = steps.Select(k => k.Value).SequenceEqual(q.StepTexts)
                        ? steps.Select(k => Text(text, k.Key, k.Value)!).ToArray() : q.StepTexts,
                };
            }

            var view = source.DisplayCopy();
            view.Locations = source.Locations.ToDictionary(k => k.Key, k => Name(loc, k.Key, k.Value));
            view.Shrines = source.Shrines.Select(Place).ToList();
            view.Lightroots = source.Lightroots.Select(Place).ToList();
            view.Towers = source.Towers.Select(Place).ToList();
            view.Places = source.Places.Select(Place).ToList();
            view.Quests = source.Quests.Select(Quest).ToList();
            view.Effects = source.Effects.ToDictionary(k => k.Key, k => Name(effects, k.Key + "_Name", k.Value));
            view.Items = source.Items.Select(i => i with
                { Name = Name(pouch, i.Id + "_Name", i.Name), Desc = Text(pouch, i.Id + "_Caption", i.Desc) }).ToList();
            view.Armor = source.Armor.Select(a => a with
                { Name = Name(pouch, a.Id + "_Name", a.Name), Desc = Text(pouch, a.Id + "_Caption", a.Desc) }).ToList();
            view.Compendium = source.Compendium.Select(c => c with
                { Name = Name(book, c.Id + "_Name", c.Name), Desc = Text(book, c.Id + "_Caption", c.Desc) }).ToList();
            view.Recipes = source.Recipes.Select(r => r with { Name = Name(pouch, r.Result + "_Name", r.Name) }).ToList();
            view.Tips = source.Tips.Select(t => t with
                { Name = Name(tips, t.Id + "_Name", t.Name), Text = Text(tips, t.Id + "_Text", t.Text)! }).ToList();
            return view;
        }
        catch (Exception e)
        {
            Log.Warn("Could not read the optional TOTK Chinese text: " + e.Message);
            return source;
        }
    }

    public static TotkData BuildData(TotkFiles f, string lang)
    {
        var mals = GameAssets.Sarc(f.Read(f.Versioned("Mals/" + lang, ".sarc.zs")));
        var pouchText = Msbt(mals, "ActorMsg/PouchContent.msbt");
        var bookText = Msbt(mals, "ActorMsg/PictureBook.msbt");
        var locText = Msbt(mals, "LocationMsg/Location.msbt");
        var npcText = Msbt(mals, "ActorMsg/Npc.msbt");
        var data = new TotkData { Version = Version, Language = lang };
        string Loc(string id) => locText.GetValueOrDefault(id) ?? id;
        foreach (var (k, v) in locText) if (!string.IsNullOrWhiteSpace(v)) data.Locations[k] = Clean(v);

        // places
        foreach (var (field, layer) in new[] { ("MainField", "surface"), ("MinusField", "depths") })
        {
            var p = $"Banc/{field}/LocationArea/{field}.locationarea.byml.zs";
            if (!f.Exists(p)) continue;
            var cats = Byml.Dict(Byml.Parse(f.Read(p))) ?? [];
            foreach (var (cat, list) in cats)
                foreach (var e in Byml.List(list))
                {
                    var id = Short(Byml.Str(e, "LocationName"));
                    var t = Byml.List(Byml.List(Byml.Get(e, "Trans")).FirstOrDefault());
                    if (id == "" || t.Count < 3) continue;
                    double x = Byml.Num(t[0]), y = Byml.Num(t[1]), z = Byml.Num(t[2]);
                    string lay = layer == "depths" ? "depths" : TotkData.LayerOf(y);
                    string? kind = cat switch
                    {
                        "Shrine" => "shrine", "CheckPoint" => "lightroot", "Tower" => "tower", "CaveEntranceNormal" or "CaveEntranceSpecial" => "cave",
                        "CaveEntranceWell" => "well", "Stable" => "stable", "City" => "town", "DragonTears" => "tear", "SkyArchipelago" => "sky",
                        "Dungeon" => "temple", "ShopGeneral" or "ShopArmor" or "ShopInn" or "ShopJewelry" or "ShopDye" => "shop",
                        _ when cat.StartsWith("SpotBig") || cat.StartsWith("SpotMiddle") => "landmark",
                        _ => null,
                    };
                    if (kind == null) continue;
                    var place = new TotkPlace(id, Loc(id), kind, lay, Math.Round(x, 1), Math.Round(y, 1), Math.Round(z, 1));
                    (kind switch { "shrine" => data.Shrines, "lightroot" => data.Lightroots, "tower" => data.Towers, _ => data.Places }).Add(place);
                }
        }
        // a cave or well has a marker per entrance: one is enough
        data.Places = data.Places.GroupBy(p => (p.Id, p.Kind)).Select(g => g.First()).ToList();
        data.Shrines.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        data.Lightroots.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        data.Towers.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));

        // koroks
        foreach (var (field, layer) in new[] { ("MainField", "surface"), ("MinusField", "depths") })
        {
            var p = $"Banc/{field}/HiddenKorok/{field}.hiddenkorok.byml.zs";
            if (!f.Exists(p)) continue;
            var d = Byml.Dict(Byml.Parse(f.Read(p))) ?? [];
            foreach (var (group, kind) in new[] { ("HiddenKorok", "hidden"), ("CarryKorok", "carry") })
                foreach (var (hash, pos) in Byml.Dict(d.GetValueOrDefault(group)) ?? [])
                {
                    var t = Byml.List(pos);
                    if (t.Count < 3) continue;
                    double y = Byml.Num(t[1]);
                    data.Koroks.Add(new TotkKorok(hash, kind, layer == "depths" ? "depths" : TotkData.LayerOf(y), Math.Round(Byml.Num(t[0]), 1), Math.Round(y, 1), Math.Round(Byml.Num(t[2]), 1)));
                }
        }

        // quests: names and texts from ChallengeMsg/Info_<id>, states from the game data list
        var gdl = Byml.Dict(Byml.Dict(Byml.Parse(f.Read(f.Versioned("GameData/GameDataList", ".byml.zs"))))?.GetValueOrDefault("Data")) ?? [];
        var boolExp = new Dictionary<uint, List<object?>>();
        foreach (var e in Byml.List(gdl.GetValueOrDefault("BoolExp"))) boolExp[(uint)Byml.Int(Byml.Get(e, "Hash"))] = Byml.List(Byml.Get(e, "Values"));
        var enums = new Dictionary<uint, string[]>();
        foreach (var e in Byml.List(gdl.GetValueOrDefault("Enum")))
            enums[(uint)Byml.Int(Byml.Get(e, "Hash"))] = Byml.List(Byml.Get(e, "RawValues")).Select(v => v as string ?? "").ToArray();
        foreach (var row in Table(f, "Challenge"))
        {
            var id = Short(Byml.Str(row, "__RowId"));
            var text = Msbt(mals, $"ChallengeMsg/Info_{id}.msbt");
            if (!text.TryGetValue("Name", out var name) || string.IsNullOrWhiteSpace(name)) continue;
            uint state = 0, doneValue = Mm3.Hash("Complete");
            if (boolExp.TryGetValue(Mm3.Hash(id + "_IsCompleted_Exp"), out var vals))
                foreach (var v in vals)
                {
                    var pair = Byml.List(v);
                    if (pair.Count == 2 && Byml.Int(pair[0]) == 1) state = (uint)Byml.Int(pair[1]);
                    else if (pair.Count == 2 && Byml.Int(pair[0]) == 2) doneValue = (uint)Byml.Int(pair[1]);
                }
            var steps = enums.GetValueOrDefault(state) ?? Byml.List(Byml.Get(row, "Steps")).Select(s => Byml.Str(s, "Name") ?? "").ToArray();
            var cat = Byml.Str(row, "Category") switch
            {
                "Main" => "main", "ImportantMini" => "adventure", "Sub" => "shrine",
                _ => row.ContainsKey("SortIndex") ? "side" : "minigame",
            };
            var stepTexts = text.Where(kv => kv.Key.StartsWith("Step")).OrderBy(kv => int.TryParse(kv.Key[4..], out var n) ? n : 99).Select(kv => kv.Value).ToArray();
            var giver = Short(Byml.Str(row, "RequestActor"));
            data.Quests.Add(new TotkQuest(id, Clean(name), cat, (int)Byml.Int(row.GetValueOrDefault("SortIndex") ?? 99999), state, doneValue, steps,
                text.GetValueOrDefault("Order"), stepTexts, text.GetValueOrDefault("Complete"),
                giver == "" ? null : npcText.GetValueOrDefault(giver + "_Name") ?? null, Byml.Str(row, "RequestLocation") is string l ? Loc(Short(l)) : null));
        }
        data.Quests.Sort((a, b) => a.Sort != b.Sort ? a.Sort.CompareTo(b.Sort) : string.CompareOrdinal(a.Name, b.Name));

        // items
        var pouchRows = Table(f, "PouchActorInfo");
        data.PouchActors = pouchRows.Select(r => Byml.Str(r, "__RowId") ?? "").Where(i => i != "").ToList();
        foreach (var row in pouchRows)
        {
            var id = Byml.Str(row, "__RowId") ?? "";
            var name = pouchText.GetValueOrDefault(id + "_Name");
            // (variants without a name of their own: the Master Sword's are named after it)
            if (string.IsNullOrWhiteSpace(name) && (Byml.Str(row, "WeaponSubType") ?? "").Contains("MasterSword")) name = pouchText.GetValueOrDefault("Weapon_Sword_070_Name");
            if (string.IsNullOrWhiteSpace(name)) continue;
            data.Items.Add(new TotkItem(id, Clean(name), pouchText.GetValueOrDefault(id + "_Caption"), Byml.Str(row, "PouchCategory") ?? "Other",
                (int)Byml.Int(row.GetValueOrDefault("PouchSortKey")), (int)Byml.Int(row.GetValueOrDefault("HitPointRecover")),
                (int)Byml.Int(row.GetValueOrDefault("BuyingPrice")), (int)Byml.Int(row.GetValueOrDefault("SellingPrice")),
                Byml.Str(row, "CureEffectType") is string c && c != "None" ? c : null));
        }

        // compendium: every entry with a name and a picture
        foreach (var (label, name) in bookText)
        {
            if (!label.EndsWith("_Name")) continue;
            var id = label[..^5];
            if (!f.Exists($"UI/Tex/PictureBook/{id}_Icon.bntx.zs") && !f.Exists($"UI/Tex/PictureBook/{id}_Detail.bntx.zs")) continue;
            var cat = id.StartsWith("Animal_Insect") ? "materials" : id.StartsWith("Animal_") || id.StartsWith("Horse") ? "creatures"
                : id.StartsWith("Enemy_") ? "monsters" : id.StartsWith("Item_") || id.StartsWith("Obj_FireWood") ? "materials"
                : id.StartsWith("Weapon_") || id.StartsWith("Armor_") ? "equipment" : "treasure";
            data.Compendium.Add(new TotkEntry(id, Clean(name), bookText.GetValueOrDefault(id + "_Caption"), cat));
        }
        data.Compendium.Sort((a, b) => a.Category != b.Category ? string.CompareOrdinal(a.Category, b.Category) : string.CompareOrdinal(a.Name, b.Name));

        // armor: each piece's ranks (NextRankActor), defense and upgrade cost
        var upgrades = Table(f, "EnhancementMaterialInfo").ToDictionary(r => Short(Byml.Str(r, "__RowId")), r => r);
        var armorParams = new Dictionary<string, Dictionary<string, object?>>();
        Dictionary<string, object?>? ArmorParam(string actor)
        {
            if (armorParams.TryGetValue(actor, out var have)) return have;
            var pack = $"Pack/Actor/{actor}.pack.zs";
            Dictionary<string, object?>? merged = null;
            if (f.Exists(pack))
            {
                var files = GameAssets.Sarc(f.Read(pack));
                // the actor's own ArmorParam, with what it inherits ($parent) from others in the same pack filled in
                var own = files.Keys.Where(k => k.StartsWith("Component/ArmorParam/")).ToDictionary(k => Path.GetFileName(k).Split('.')[0], k => Byml.Dict(Byml.Parse(files[k])));
                var cur = own.GetValueOrDefault(actor);
                merged = [];
                for (int guard = 0; cur != null && guard < 6; guard++)
                {
                    foreach (var (k, v) in cur) merged.TryAdd(k, v);
                    cur = cur.GetValueOrDefault("$parent") is string par ? own.GetValueOrDefault(Short(par)) : null;
                }
            }
            armorParams[actor] = merged;
            return merged;
        }
        var armorItems = data.Items.Where(i => i.Category == "Armor").ToList();
        var nextOf = new HashSet<string>();
        foreach (var a in armorItems)
            if (ArmorParam(a.Id)?.GetValueOrDefault("NextRankActor") is string n) nextOf.Add(Short(n));
        foreach (var a in armorItems.Where(a => !nextOf.Contains(a.Id)))
        {
            var ranks = new List<TotkRank>();
            string? actor = a.Id;
            Dictionary<string, object?>? first = null;
            for (int guard = 0; actor != null && guard < 6; guard++)
            {
                var ap = ArmorParam(actor);
                first ??= ap;
                var up = upgrades.GetValueOrDefault(actor);
                var mats = Byml.List(up?.GetValueOrDefault("Items")).Select(m => new TotkMat(Short(Byml.Str(m, "Actor")), (int)Byml.Int(Byml.Get(m, "Number")))).Where(m => m.Id != "").ToArray();
                ranks.Add(new TotkRank(actor, (int)Byml.Int(ap?.GetValueOrDefault("BaseDefense")), mats, (int)Byml.Int(up?.GetValueOrDefault("Price"))));
                actor = ap?.GetValueOrDefault("NextRankActor") is string n && Short(n) is { Length: > 0 } next ? next : null;
                if (actor != null && ranks.Any(r => r.Actor == actor)) break;
            }
            var slot = a.Id.EndsWith("_Head") || a.Id.Contains("_Head_") ? "head" : a.Id.EndsWith("_Upper") || a.Id.Contains("_Upper_") ? "body" : "legs";
            var effects = Byml.List(first?.GetValueOrDefault("ArmorEffect")).Select(e => Byml.Str(e, "EffectType") ?? Byml.Str(e, "Type") ?? (e as string)).Where(s => !string.IsNullOrEmpty(s));
            data.Armor.Add(new TotkArmor(a.Id, a.Name, a.Desc, slot, first?.GetValueOrDefault("SeriesName") as string, string.Join(", ", effects) is { Length: > 0 } fx ? fx : null, [.. ranks]));
        }
        data.Armor.Sort((x, y) => string.CompareOrdinal(x.Id, y.Id));

        // cooking: the game's recipe table and effect names
        var cookEff = Msbt(mals, "StaticMsg/CookEffect.msbt");
        foreach (var (k, v) in cookEff) if (k.EndsWith("_Name")) data.Effects[k[..^5]] = v;
        if (f.Exists("Cooking/CookingTable.game__cooking__Table.bgyml"))
        {
            var table = Byml.Dict(Byml.Parse(f.Read("Cooking/CookingTable.game__cooking__Table.bgyml"))) ?? [];
            var seen = new HashSet<string>();
            foreach (var list in new[] { "RecipeList", "SingleRecipeList" })
                foreach (var r in Byml.List(table.GetValueOrDefault(list)))
                {
                    var result = Byml.Str(r, "ResultActorName") ?? "";
                    var mats = Byml.List(Byml.Get(r, "MaterialList")).Select(m => Byml.List(Byml.Get(m, "TargetList")).Select(t => (Byml.Str(t, "Type") == "Tag" ? "#" : "") + Byml.Str(t, "Name")).ToArray()).ToArray();
                    var key = result + "|" + string.Join(";", mats.Select(m => string.Join(",", m)));
                    if (result == "" || !seen.Add(key)) continue;
                    var name = pouchText.GetValueOrDefault(result + "_Name") ?? result;
                    data.Recipes.Add(new TotkRecipe(result, Clean(name), mats, (int)Byml.Int(Byml.Get(Byml.Get(r, "Bonus"), "Heart"))));
                }
        }

        // tips
        var tips = Msbt(mals, "StaticMsg/Tips.msbt");
        foreach (var (k, v) in tips.OrderBy(k => k.Key, StringComparer.Ordinal))
            if (k.EndsWith("_Name") && tips.TryGetValue(k[..^5] + "_Text", out var body)) data.Tips.Add(new TotkTip(k[..^5], Clean(v), body));
        return data;
    }

    // ------------------------------------------------------------------ pictures

    /// <summary>Item icons (128 px PNG) and compendium pictures (640 px JPEG) from the player's game files.</summary>
    static int Pictures(TotkFiles f, TotkData data, string root, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.Combine(root, "icons"));
        Directory.CreateDirectory(Path.Combine(root, "pictures"));
        var jobs = new List<(string src, string dst, int size)>();
        var actors = data.Items.Select(i => i.Id).Concat(data.PouchActors).Concat(data.Armor.SelectMany(a => a.Ranks.Select(r => r.Actor))).Concat(data.Recipes.Select(r => r.Result)).Distinct();
        foreach (var a in actors)
            if (f.Exists($"UI/Tex/Icon/{a}.bntx.zs")) jobs.Add(($"UI/Tex/Icon/{a}.bntx.zs", Path.Combine(root, "icons", a + ".png"), 128));
        foreach (var c in data.Compendium)
        {
            if (f.Exists($"UI/Tex/PictureBook/{c.Id}_Detail.bntx.zs")) jobs.Add(($"UI/Tex/PictureBook/{c.Id}_Detail.bntx.zs", Path.Combine(root, "pictures", c.Id + ".jpg"), 640));
            if (f.Exists($"UI/Tex/PictureBook/{c.Id}_Icon.bntx.zs") && !File.Exists(Path.Combine(root, "icons", c.Id + ".png")))
                jobs.Add(($"UI/Tex/PictureBook/{c.Id}_Icon.bntx.zs", Path.Combine(root, "icons", c.Id + ".png"), 128));
        }
        int n = 0;
        Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount - 1, 1, 12), CancellationToken = ct }, j =>
        {
            try
            {
                var t = TotkTex.Load(f, j.src);
                if (t == null) return;
                TotkTex.Save(t.Value.rgba, t.Value.w, t.Value.h, j.dst, j.size, 86);
                Interlocked.Increment(ref n);
            }
            catch (Exception e) when (e is InvalidDataException or NotSupportedException or IndexOutOfRangeException or ArgumentException) { }
        });
        return n;
    }

    // ------------------------------------------------------------------ map

    /// <summary>The file for a square of a layer at full size: the variant with the most of the map revealed.</summary>
    static string? SquareFile(TotkFiles f, string layer, int c, int r)
    {
        var prefix = $"UI/Map/MainField/{layer switch { "sky" => "S", "depths" => "U", _ => "G" }}_{c:00}-{r:00}_00";
        string? best = null; int bestScore = int.MinValue;
        foreach (var p in f.List(prefix))
        {
            var rest = p[prefix.Length..].Replace(".bntx.zs", "");
            if (rest.Length > 0 && rest[0] != '_') continue;
            var parts = rest.Split('_', StringSplitOptions.RemoveEmptyEntries);
            // (most revealed first; then the fullest: a square with a second suffix has its pieces in _T_A_A, _T_A is an overlay)
            int score = (parts.FirstOrDefault() ?? "").Count(ch => ch == 'T') * 10 + parts.Length;
            if (score > bestScore) { bestScore = score; best = p; }
        }
        return best;
    }

    sealed class SquareSet(TotkFiles f, string layer)
    {
        readonly Dictionary<(int, int), (byte[] b, int bw, int bh, bool srgb)?> cache = [];
        public (byte[] b, int bw, int bh, bool srgb)? Get(int c, int r)
        {
            lock (cache) if (cache.TryGetValue((c, r), out var have)) return have;
            (byte[], int, int, bool)? v = null;
            var p = SquareFile(f, layer, c, r);
            if (p != null)
            {
                var t = GameAssets.Textures(f.Read(p)).FirstOrDefault();
                if (t != null && t.Width == Square && t.Height == Square) v = TotkTex.AstcBlocks(t);
            }
            lock (cache) cache[(c, r)] = v;
            return v;
        }
        public void DropRowsBefore(int r) { lock (cache) foreach (var k in cache.Keys.Where(k => k.Item2 < r).ToList()) cache.Remove(k); }
    }

    /// <summary>The Depths texture is a mask (light ground, magenta gloom) the game colours as it draws: coloured here.</summary>
    static void Depths(byte[] rgba)
    {
        for (int i = 0; i < rgba.Length; i += 4)
        {
            int r = rgba[i], g = rgba[i + 1], b = rgba[i + 2];
            double lum = (r + g + b) / 3.0, t = Math.Clamp((r - g - 20) / 80.0, 0, 1) * 0.55;
            rgba[i] = (byte)(lum * 0.26 * (1 - t) + 120 * t);
            rgba[i + 1] = (byte)(lum * 0.29 * (1 - t) + 18 * t);
            rgba[i + 2] = (byte)(lum * 0.36 * (1 - t) + 44 * t);
        }
    }

    static void Region(SquareSet set, string layer, int x0, int y0, int w, int h, byte[] rgba)
    {
        var bg = Backgrounds[layer];
        for (int i = 0; i < w * h; i++) { rgba[i * 4] = bg[0]; rgba[i * 4 + 1] = bg[1]; rgba[i * 4 + 2] = bg[2]; rgba[i * 4 + 3] = 255; }
        int c0 = x0 / Square, c1 = Math.Min(Cols - 1, (x0 + w - 1) / Square), r0 = y0 / Square, r1 = Math.Min(RowsN - 1, (y0 + h - 1) / Square);
        for (int r = r0; r <= r1; r++)
            for (int c = c0; c <= c1; c++)
            {
                if (set.Get(c, r) is not { } sq) continue;
                // the part of this square inside the region, widened to whole blocks
                int sx0 = Math.Max(x0, c * Square) - c * Square, sy0 = Math.Max(y0, r * Square) - r * Square;
                int sx1 = Math.Min(x0 + w, (c + 1) * Square) - c * Square, sy1 = Math.Min(y0 + h, (r + 1) * Square) - r * Square;
                int bx0 = sx0 / sq.bw, by0 = sy0 / sq.bh, bx1 = (sx1 - 1) / sq.bw, by1 = (sy1 - 1) / sq.bh;
                int ew = (Square + sq.bw - 1) / sq.bw, nbx = bx1 - bx0 + 1, nby = by1 - by0 + 1;
                var sub = new byte[nbx * nby * 16];
                for (int by = 0; by < nby; by++) Buffer.BlockCopy(sq.b, ((by0 + by) * ew + bx0) * 16, sub, by * nbx * 16, nbx * 16);
                int pw = nbx * sq.bw, ph = nby * sq.bh;
                var px = Astc.Decode(sub, pw, ph, sq.bw, sq.bh, sq.srgb);
                for (int y = sy0; y < sy1; y++)
                {
                    int sy = y - by0 * sq.bh, dy = r * Square + y - y0;
                    Buffer.BlockCopy(px, (sy * pw + (sx0 - bx0 * sq.bw)) * 4, rgba, (dy * w + (c * Square + sx0 - x0)) * 4, (sx1 - sx0) * 4);
                }
            }
        if (layer == "depths") Depths(rgba);
        for (int i = 3; i < rgba.Length; i += 4) rgba[i] = 255;
    }

    static void Fill(byte[] rgba, byte[] bg) { for (int i = 0; i < rgba.Length; i += 4) { rgba[i] = bg[0]; rgba[i + 1] = bg[1]; rgba[i + 2] = bg[2]; rgba[i + 3] = 255; } }

    static void Half(byte[] src, int sw, int sh, byte[] dst)
    {
        int dw = sw / 2, dh = sh / 2;
        for (int y = 0; y < dh; y++)
            for (int x = 0; x < dw; x++)
                for (int k = 0; k < 3; k++)
                {
                    int a = ((2 * y) * sw + 2 * x) * 4 + k, b = a + sw * 4;
                    dst[(y * dw + x) * 4 + k] = (byte)((src[a] + src[a + 4] + src[b] + src[b + 4] + 2) >> 2);
                }
        for (int i = 3; i < dst.Length; i += 4) dst[i] = 255;
    }

    static long Save(string root, int z, int x, int y, byte[] rgba)
    {
        var dir = Path.Combine(root, z.ToString(), x.ToString());
        Directory.CreateDirectory(dir);
        using var img = SKImage.FromPixelCopy(new SKImageInfo(Tile, Tile, SKColorType.Rgba8888, SKAlphaType.Opaque), rgba);
        using var data = img.Encode(SKEncodedImageFormat.Webp, 80);
        var bytes = data.ToArray();
        File.WriteAllBytes(Path.Combine(dir, y + ".webp"), bytes);
        return bytes.Length;
    }

    /// <summary>
    /// One layer's tile pyramid (zoom 8 = 3 pixels per unit, as the Savage Wind map): each zoom-7 tile's 512 x 512
    /// region is decoded once for its four zoom-8 tiles and itself, and a quarter-size copy goes to a canvas from which
    /// zoom 6 down to 0 are made at the end (4608 x 3840 at zoom 6).
    /// </summary>
    static long BuildLayer(TotkFiles f, string layer, string root, Action<double> progress, CancellationToken ct)
    {
        var set = new SquareSet(f, layer);
        var bg = Backgrounds[layer];
        int t7x = (MapW + 511) / 512, t7y = (MapH + 511) / 512;
        int cw = t7x * 128, ch = t7y * 128;
        var canvas = new byte[cw * ch * 4];
        Fill(canvas, bg);
        long total = 0;
        int workers = Math.Clamp(Environment.ProcessorCount - 1, 1, 12), done = 0;
        for (int ty = 0; ty < t7y; ty++)
        {
            ct.ThrowIfCancellationRequested();
            set.DropRowsBefore(ty * 512 / Square);
            int row = ty;
            long rowBytes = 0;
            Parallel.For(0, t7x, new ParallelOptions { MaxDegreeOfParallelism = workers, CancellationToken = ct },
                () => (region: new byte[512 * 512 * 4], tile: new byte[Tile * Tile * 4], half: new byte[Tile * Tile * 4], quarter: new byte[128 * 128 * 4], bytes: 0L),
                (tx, _, s) =>
                {
                    Region(set, layer, tx * 512, row * 512, 512, 512, s.region);
                    for (int q = 0; q < 4; q++)
                    {
                        int qx = q & 1, qy = q >> 1;
                        if (tx * 512 + qx * Tile >= MapW || row * 512 + qy * Tile >= MapH) continue;
                        for (int y = 0; y < Tile; y++) Buffer.BlockCopy(s.region, ((qy * Tile + y) * 512 + qx * Tile) * 4, s.tile, y * Tile * 4, Tile * 4);
                        s.bytes += Save(root, 8, tx * 2 + qx, row * 2 + qy, s.tile);
                    }
                    Half(s.region, 512, 512, s.half);
                    s.bytes += Save(root, 7, tx, row, s.half);
                    Half(s.half, Tile, Tile, s.quarter);
                    for (int y = 0; y < 128; y++) Buffer.BlockCopy(s.quarter, y * 128 * 4, canvas, ((row * 128 + y) * cw + tx * 128) * 4, 128 * 4);
                    Interlocked.Increment(ref done);
                    return s;
                },
                s => Interlocked.Add(ref rowBytes, s.bytes));
            total += rowBytes;
            progress(0.95 * done / (t7x * t7y));
        }
        // zoom 6 down to 0
        int w = cw, h = ch;
        var tileBuf = new byte[Tile * Tile * 4];
        for (int z = 6; z >= 0; z--)
        {
            ct.ThrowIfCancellationRequested();
            int nx = (w + Tile - 1) / Tile, ny = (h + Tile - 1) / Tile;
            for (int ty = 0; ty < ny; ty++)
                for (int tx = 0; tx < nx; tx++)
                {
                    Fill(tileBuf, bg);
                    for (int y = 0; y < Tile && ty * Tile + y < h; y++)
                        Buffer.BlockCopy(canvas, ((ty * Tile + y) * w + tx * Tile) * 4, tileBuf, y * Tile * 4, Math.Min(Tile, w - tx * Tile) * 4);
                    total += Save(root, z, tx, ty, tileBuf);
                }
            if (z == 0) break;
            int hw = Math.Max(1, w / 2), hh = Math.Max(1, h / 2);
            var smaller = new byte[hw * hh * 4];
            Half(canvas, w, h, smaller);
            canvas = smaller; w = hw; h = hh;
        }
        progress(1);
        return total;
    }
}
