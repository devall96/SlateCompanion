namespace SlateCompanion.Totk;

/// <summary>
/// --totk-probe &lt;game folder&gt; &lt;out folder&gt; [what...]: developer checks of the readers against the player's own game
/// files (writes a few decoded textures and text dumps to the out folder; nothing is changed in the game folder).
/// </summary>
public static class TotkProbe
{
    /// <summary>--totk-build &lt;game folder&gt; &lt;totk data folder&gt; [lang] [data-only]: the builder, without the window.</summary>
    public static int Build(string[] args)
    {
        var b = new TotkBuilder(args[2]);
        if (args.Length > 4 && args[4] == "data-only")
        {
            using var f = TotkFiles.Open(args[1])!;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var d = TotkBuilder.BuildData(f, args.Length > 3 ? args[3] : "USen");
            Directory.CreateDirectory(args[2]);
            File.WriteAllText(Path.Combine(args[2], "data.json"), System.Text.Json.JsonSerializer.Serialize(d, TotkData.Json));
            Console.WriteLine($"data in {sw.ElapsedMilliseconds} ms: {d.Shrines.Count} shrines, {d.Lightroots.Count} lightroots, {d.Towers.Count} towers, {d.Places.Count} places, {d.Koroks.Count} koroks, {d.Quests.Count} quests, {d.Items.Count} items, {d.Compendium.Count} compendium, {d.Armor.Count} armor, {d.Recipes.Count} recipes, {d.Tips.Count} tips");
            return 0;
        }
        var t = new Thread(() => { while (b.State is "building" or "none") { Console.WriteLine($"{b.Progress:P0} {b.Message}"); Thread.Sleep(5000); } }) { IsBackground = true };
        t.Start();
        b.RunNow(args[1], args.Length > 3 ? args[3] : "USen");
        Console.WriteLine($"{b.State}: {b.Message}");
        return b.State == "ready" ? 0 : 1;
    }

    public static int Run(string[] args)
    {
        using var f = TotkFiles.Open(args[1]) ?? TotkFiles.OpenLongshot(args[1]) ?? throw new DirectoryNotFoundException("No TOTK or Longshot game files there.");
        var outDir = args[2];
        Directory.CreateDirectory(outDir);
        foreach (var what in args.Skip(3))
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            if (what.StartsWith("tex:"))
            {
                var p = what[4..];
                var t = TotkTex.Load(f, p, true);
                if (t == null) { Console.WriteLine("missing " + p); continue; }
                var name = Path.GetFileName(p).Replace(".bntx.zs", "") + ".png";
                TotkTex.Save(t.Value.rgba, t.Value.w, t.Value.h, Path.Combine(outDir, name), 1024);
                Console.WriteLine($"{p}: {t.Value.w}x{t.Value.h} in {sw.ElapsedMilliseconds} ms -> {name}");
            }
            else if (what.StartsWith("ls:"))
            {
                // ls:<prefix>: the files under a folder, with their sizes
                foreach (var n in f.List(what[3..]).Order()) Console.WriteLine(n);
            }
            else if (what.StartsWith("texall:"))
            {
                // texall:<prefix>: every texture in a .bntx under it (a file can hold several), named file~texture.png
                foreach (var n in f.List(what[7..]).Where(n => n.EndsWith(".bntx.zs")).Order())
                    foreach (var t in GameAssets.Textures(f.Read(n)))
                    {
                        var name = Path.GetFileName(n).Replace(".bntx.zs", "") + "~" + t.Name + ".png";
                        TotkTex.Save(TotkTex.Rgba(t, true), t.Width, t.Height, Path.Combine(outDir, name), Environment.GetEnvironmentVariable("PROBE_MAX") is { } pm ? int.Parse(pm) : 1024);
                        Console.WriteLine($"{n} {t.Name} {t.Width}x{t.Height} fmt {t.Format:X} bh {t.BlockHeightLog2} tile {t.TileMode} size {t.Data.Length}");
                    }
            }
            else if (what.StartsWith("msbt:"))
            {
                var parts = what[5..].Split(':');  // lang:file
                var sarc = GameAssets.Sarc(f.Read(f.Versioned("Mals/" + parts[0], ".sarc.zs")));
                var text = GameText.Read(sarc[parts[1]]);
                File.WriteAllLines(Path.Combine(outDir, Path.GetFileName(parts[1]) + ".txt"), text.OrderBy(k => k.Key).Select(kv => kv.Key + "\t" + kv.Value.Replace("\n", "\\n")));
                Console.WriteLine($"{parts[1]}: {text.Count} labels");
            }
            else if (what.StartsWith("save:"))
            {
                var s = TotkSave.Load(what[5..]);
                Console.WriteLine($"save v{s.Version:X}: rupees {s.Int("PlayerStatus.CurrentRupee")} life {s.Int("PlayerStatus.MaxLife")} stamina {s.Float("PlayerStatus.MaxStamina")} pos {string.Join(",", s.Vector3("PlayerStatus.SavePos") ?? [])} keys {s.KeyCount}");
                Console.WriteLine("weapons: " + string.Join(", ", s.Strings("Pouch.Weapon.Content.Name").Where(n => n != "")));
                uint clear = Mm3.Hash("Clear");
                Console.WriteLine("shrines clear: " + Enumerable.Range(0, 160).Count(i => s.Enum($"DungeonState.Dungeon{i:000}") == clear));
            }
            else if (what.StartsWith("cook:"))
            {
                // cook:<built data folder>:<ingredient,...>[;<ingredient,...>...]: the pot's results (the data folder is the app's totk/game)
                var parts = what[5..].Split(':', 2);
                var data = TotkData.Load(Path.Combine(parts[0], "data.json")) ?? throw new FileNotFoundException("No data.json in " + parts[0]);
                var cook = TotkCooking.Load(parts[0], args[1], data)!;
                Console.WriteLine($"{cook.Ingredients.Count} ingredients, {cook.Table.Recipes.Count} recipes, {cook.Table.SingleRecipes.Count} single recipes");
                foreach (var set in parts[1].Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    var ids = set.Split(',').Select(x => cook.Ingredients.FirstOrDefault(i => i.Id == x || i.Name.Equals(x, StringComparison.OrdinalIgnoreCase))?.Id ?? x).ToList();
                    try
                    {
                        var r = Cooking.CookingSimulator.Cook(ids, cook);
                        Console.WriteLine($"{set} => {r.Name} ({r.RecipeId}) {r.Hearts / 4.0:0.##} hearts{(r.FullRestore ? $" full +{r.ExtraHearts}" : "")} {r.Effect} L{r.Level} {r.DurationSec}s price {r.SellPrice} crit {r.CritChance}% {string.Join(" / ", r.Warnings)}");
                    }
                    catch (ArgumentException e) { Console.WriteLine($"{set} => {e.Message}"); }
                }
            }
            else if (what == "mapicons")
                Console.WriteLine($"map icons: {TotkBuilder.MapIcons(f, Path.Combine(outDir, "mapicons"))}");
            else if (what.StartsWith("list:"))
            {
                // list:<prefix>[:contains]: game files under a folder (developer look-around)
                var parts = what[5..].Split(':', 2);
                foreach (var p in f.List(parts[0]).Where(p => parts.Length < 2 || p.Contains(parts[1], StringComparison.OrdinalIgnoreCase)).Take(400)) Console.WriteLine(p);
            }
            else if (what.StartsWith("pack:"))
            {
                // pack:<file>[:inner]: what an archive holds, or one file in it as JSON
                var parts = what[5..].Split(':', 2);
                var sarc = GameAssets.Sarc(f.Read(parts[0]));
                if (parts.Length < 2) foreach (var k in sarc.Keys.OrderBy(k => k)) Console.WriteLine(k);
                else Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(Byml.Parse(sarc[parts[1]]), new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            }
            else if (what.StartsWith("raw:"))
            {
                // raw:<file>: the file as it is (unpacked if .zs), saved into the out folder
                var b = f.Read(what[4..]);
                File.WriteAllBytes(Path.Combine(outDir, Path.GetFileName(what[4..])), b);
                Console.WriteLine($"{what[4..]}: {b.Length} bytes");
            }
            else if (what.StartsWith("byml:"))
            {
                var o = Byml.Parse(f.Read(what[5..]));
                var json = System.Text.Json.JsonSerializer.Serialize(o, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(Path.Combine(outDir, Path.GetFileName(what[5..]) + ".json"), json);
                Console.WriteLine($"{what[5..]}: {json.Length} chars");
            }
        }
        return 0;
    }
}
