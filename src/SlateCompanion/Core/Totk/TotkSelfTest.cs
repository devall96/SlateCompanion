using System.Buffers.Binary;
using SlateCompanion.UI;
using SlateCompanion.UI.TotkViews;

namespace SlateCompanion.Totk;

/// <summary>
/// --totk-selftest [totk data folder] [profile folder]: checks of the TOTK readers. With no arguments only what needs
/// no game files runs (made-up saves, hashing, texture blocks, backup and restore in a temporary folder), so CI can run
/// it. With a built data folder (store/totk/game) and a profile folder (a copy of profile/save/&lt;uid&gt;), the real
/// data and saves are checked too. Nothing outside the temporary folder is written.
/// </summary>
public static class TotkSelfTest
{
    static int failed, passed;

    static void Check(bool ok, string what)
    {
        if (ok) passed++; else failed++;
        Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}");
    }

    /// <summary>
    /// --totk-fake &lt;folder&gt;: a stand-in TOTK PC install (totk-install.json, a romfs index, a program that exits at
    /// once, a made-up save slot) and a stand-in Clear Skies, set as this data folder's, so --play-check can work the
    /// TOTK Play screen without the game (CI). Nothing of the game is in it.
    /// </summary>
    public static int Fake(string[] args)
    {
        var root = Path.GetFullPath(args[1]);
        var install = Path.Combine(root, "TOTK");
        Directory.CreateDirectory(Path.Combine(install, "romfs"));
        Directory.CreateDirectory(Path.Combine(install, "logs"));
        File.WriteAllText(Path.Combine(install, "totk-install.json"),
            "{\"release\":\"0.5.3+fake\",\"inputs\":{\"update\":{\"name\":\"made-up update [1.4.3].nsp\"}}}");
        File.WriteAllText(Path.Combine(install, "romfs", "index.json"), "{\"status\":\"pass\",\"files\":[]}");
        File.WriteAllBytes(Path.Combine(install, "romfs", "romfs.bin"), []);
        File.WriteAllText(Path.Combine(install, "logs", "totk.log"), "made up for the self-test\n");
        foreach (var n in OperatingSystem.IsWindows() ? new[] { "totk.exe" } : ["totk"])
        {
            var p = Path.Combine(install, n);
            File.WriteAllText(p, OperatingSystem.IsWindows() ? "" : "#!/bin/sh\nexit 0\n");
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(p, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        var slot = Path.Combine(install, "profile", "save", "0000000000000001", "slot_00");
        Directory.CreateDirectory(slot);
        File.WriteAllBytes(Path.Combine(slot, "progress.sav"), MakeSave([(TotkSave.T.Int, "PlayerStatus.MaxLife", 12)]));
        // (what the game leaves when it closes)
        SafeFiles.Copy(Path.GetDirectoryName(slot)!, Path.Combine(install, "profile", "save-tx", "work"));
        var cs = Path.Combine(root, "ClearSkies", OperatingSystem.IsWindows() ? "ClearSkies.exe" : "ClearSkies-0.3.0-x86_64.AppImage");
        Directory.CreateDirectory(Path.GetDirectoryName(cs)!);
        File.WriteAllText(cs, "");

        var store = new Store();
        using (var p = new TotkProgress(store.Folder))
            p.SaveSettings(x => { x.InstallFolder = install; x.ClearSkiesProgram = cs; });
        var st = store.LoadSettings();
        st.Games = [.. (st.Games ?? []).Append("totk").Distinct()];
        store.SaveSettings(st);
        Console.WriteLine(install);
        return 0;
    }

    public static int Run(string[] args)
    {
        failed = passed = 0;
        Hashing();
        Saves();
        Textures();
        Looks();
        BackupRestore();
        GameVersions();
        if (args.Length > 1) RealData(args[1], args.Length > 2 ? args[2] : null);
        Console.WriteLine($"{passed} passed, {failed} failed");
        return failed == 0 ? 0 : 1;
    }

    /// <summary>
    /// The game's files under each update's own numbers (made-up files, nothing of the game): 1.1.0's, 1.2.1's and 1.4.3's,
    /// and a set with older ones left beside them (broken on purpose, so reading one fails), as the recomp keeps them
    /// (romfs.bin and index.json) and as an extracted folder. The tables are empty: what is checked is which file is read.
    /// </summary>
    static void GameVersions()
    {
        var work = Path.Combine(Path.GetTempPath(), "slate-totk-versions-" + Environment.ProcessId);
        try
        {
            foreach (var (what, rsdb, mals, gdl, older) in new[] { ("1.1.0-like", 110, 110, 110, false), ("1.2.1-like", 121, 121, 110, false), ("1.4.3-like", 143, 142, 140, false), ("several numbers", 121, 121, 110, true) })
            {
                var files = MadeUpGame(rsdb, mals, gdl, "Place of " + what);
                using var compressor = new ZstdSharp.Compressor();
                files[$"Mals/CNzh.Product.{mals}.sarc.zs"] = compressor.Wrap(OneFileSarc("LocationMsg/Location.msbt",
                    Longshot.LongshotSelfTest.Msbt8("Place", "测试地点"u8.ToArray()))).ToArray();
                if (older) foreach (var (k, _) in files.Where(f => f.Key.Contains(".Product.")).ToList())
                    foreach (var n in new[] { "99", "100" }) files[System.Text.RegularExpressions.Regex.Replace(k, @"\.Product\.\d+", ".Product." + n)] = "an older file"u8.ToArray();
                foreach (var packed in new[] { true, false })
                {
                    var dir = Path.Combine(work, $"{what}-{packed}");
                    WriteGame(dir, files, packed);
                    var how = $"{what}, {(packed ? "romfs.bin" : "extracted folder")}";
                    using var f = TotkFiles.Open(dir);
                    if (f == null) { Check(false, how + ": opened"); continue; }
                    try
                    {
                        Check(f.Versioned("Mals/USen", ".sarc.zs") == $"Mals/USen.Product.{mals}.sarc.zs" && f.Versioned("RSDB/Tag", ".rstbl.byml.zs") == $"RSDB/Tag.Product.{rsdb}.rstbl.byml.zs"
                            && f.Versioned("GameData/GameDataList", ".byml.zs") == $"GameData/GameDataList.Product.{gdl}.byml.zs", how + ": the newest of each file");
                        var d = TotkBuilder.BuildData(f, "USen");
                        Check(d.Locations.GetValueOrDefault("Place") == "Place of " + what, how + ": names and tables read");
                        var view = TotkBuilder.ChineseView(d, dir);
                        Check(view.Locations.GetValueOrDefault("Place") == "测试地点" && d.Locations["Place"] == "Place of " + what
                            && view.CookingSource == d, how + ": optional Chinese display leaves the original data intact");
                        d.Places.Add(new TotkPlace("Test", "English name", "town", "surface", 0, 0, 0));
                        var named = d.DisplayCopy(); named.Places = [d.Places[^1] with { Name = "测试" }];
                        Check(named.SourceName<TotkPlace>("Test", "测试") == "English name" && d.SourceName<TotkPlace>("Test", "English name") == "English name"
                            && named.SourceName<TotkQuest>("Test", "测试") == "测试", how + ": the built data's name is found again by its id");
                        d.Language = "TWzh";
                        Check(TotkBuilder.ChineseView(d, dir) == d, how + ": a text language picked by the player stays");
                        d.Language = "USen";
                        Check(TotkCooking.Load(Path.Combine(work, "out-" + how), dir, view) != null, how + ": cooking tables read");
                        string? missing = null;
                        try { TotkBuilder.BuildData(f, "JPja"); } catch (FileNotFoundException e) { missing = e.Message; }
                        Check(missing?.Contains("Mals/JPja") == true, how + ": a language that isn't there is named");
                    }
                    catch (Exception e) when (e is IOException or InvalidDataException or KeyNotFoundException) { Check(false, $"{how}: {e.Message}"); }
                }
            }
            // a name kept in a tag with all its cases (Russian): "\u000e", group 201, type 10, size, then each form with its size
            static byte[] Tag(params string[] forms)
            {
                var body = forms.SelectMany(x => BitConverter.GetBytes((ushort)(x.Length * 2)).Concat(System.Text.Encoding.Unicode.GetBytes(x))).ToArray();
                return [0x0E, 0, 201, 0, 10, 0, .. BitConverter.GetBytes((ushort)body.Length), .. body, 0, 0];
            }
            Check(GameText.Read(Longshot.LongshotSelfTest.Msbt8("Name", Tag("Лес", "Леса", "Лесу"), false)).GetValueOrDefault("Name") == "Лес", "a name kept with all its cases reads as the first");
            Check(GameText.Read(Longshot.LongshotSelfTest.Msbt8("Name", [0x0E, 0, 201, 0, 10, 0, 2, 0, 0xFF, 0x7F, (byte)'A', 0, 0, 0], false)).GetValueOrDefault("Name") == "A", "a tag that isn't one is skipped as before");
            Check(TotkFiles.Newest(["C.Product.99.x", "C.Product.140.x", "C.Product.110.x"]) == "C.Product.140.x" && TotkFiles.Newest(["b.x", "a.x"]) == "a.x" && TotkFiles.Newest([]) == null, "the newest is by number, not by spelling");
        }
        finally { try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    }

    static Dictionary<string, byte[]> MadeUpGame(int rsdb, int mals, int gdl, string place)
    {
        byte[] Byml(byte node) => [(byte)'Y', (byte)'B', 7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 16, 0, 0, 0, node, 0, 0, 0];   // an empty list (C0) or dictionary (C1)
        using var c = new ZstdSharp.Compressor();
        byte[] Zs(byte[] b) => c.Wrap(b).ToArray();
        var r = new Dictionary<string, byte[]>
        {
            ["Pack/ZsDic.pack.zs"] = Zs(OneFileSarc("zs.zsdic", [])),
            [$"Mals/USen.Product.{mals}.sarc.zs"] = Zs(OneFileSarc("LocationMsg/Location.msbt", Longshot.LongshotSelfTest.Msbt8("Place", System.Text.Encoding.UTF8.GetBytes(place)))),
            [$"GameData/GameDataList.Product.{gdl}.byml.zs"] = Zs(Byml(0xC1)),
            [$"RSDB/Tag.Product.{rsdb}.rstbl.byml.zs"] = Zs(Byml(0xC1)),
            ["Cooking/CookingTable.game__cooking__Table.bgyml"] = Byml(0xC1),
        };
        foreach (var t in new[] { "Challenge", "PouchActorInfo", "EnhancementMaterialInfo" }) r[$"RSDB/{t}.Product.{rsdb}.rstbl.byml.zs"] = Zs(Byml(0xC0));
        return r;
    }

    /// <summary>A SARC archive of one file.</summary>
    static byte[] OneFileSarc(string name, byte[] body)
    {
        var n = System.Text.Encoding.UTF8.GetBytes(name + "\0");
        int start = 0x14 + 0x0C + 0x10 + 8 + (n.Length + 7) / 8 * 8;
        var d = new byte[start + body.Length];
        "SARC"u8.CopyTo(d); d[4] = 0x14; d[6] = 0xFF; d[7] = 0xFE;
        BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(8), d.Length); BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(0x0C), start);
        "SFAT"u8.CopyTo(d.AsSpan(0x14)); d[0x18] = 0x0C; d[0x1A] = 1; d[0x1C] = 0x65;
        d[0x27] = 1;                                                               // (it has a name, the first one)
        BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(0x2C), body.Length);
        "SFNT"u8.CopyTo(d.AsSpan(0x30)); d[0x34] = 8;
        n.CopyTo(d, 0x38); body.CopyTo(d, start);
        return d;
    }

    static void WriteGame(string dir, Dictionary<string, byte[]> files, bool packed)
    {
        Directory.CreateDirectory(dir);
        if (!packed)
        {
            foreach (var (k, v) in files) { var p = Path.Combine(dir, k); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllBytes(p, v); }
            return;
        }
        long at = 0;
        var list = new List<object>();
        using var bin = File.Create(Path.Combine(dir, "romfs.bin"));
        foreach (var (k, v) in files) { list.Add(new { path = k, offset = at, size = v.Length }); bin.Write(v); at += v.Length; }
        File.WriteAllText(Path.Combine(dir, "index.json"), System.Text.Json.JsonSerializer.Serialize(new { files = list }));
    }

    static void Hashing()
    {
        Check(Mm3.Hash("") == 0, "murmur3 of nothing is 0");
        Check(Mm3.Hash("hello") == 0x248bfa47, "murmur3(\"hello\") matches the reference");
        Check(Mm3.Hash("Clear") != Mm3.Hash("clear"), "murmur3 is case sensitive");
    }

    /// <summary>A save with the given entries, laid out as the game does (sections in type order, 0 hash between).</summary>
    internal static byte[] MakeSave(IEnumerable<(TotkSave.T type, string name, uint value)> entries, ulong[]? keys = null)
    {
        var byType = entries.GroupBy(e => e.type).ToDictionary(g => g.Key, g => g.ToList());
        var table = new List<(uint, uint)>();
        int keyCount = keys?.Length ?? 0;
        for (int t = 0; t <= (int)TotkSave.T.Bool64bitKey; t++)
        {
            table.Add((0, 0));
            if ((TotkSave.T)t == TotkSave.T.Bool64bitKey && keyCount > 0) table.Add((0xdead, 0)); // offset patched below
            else if (byType.TryGetValue((TotkSave.T)t, out var list))
                foreach (var e in list) table.Add((Mm3.Hash(e.name), e.value));
        }
        int end = 0x20 + table.Count * 8;
        var d = new byte[end + keyCount * 8];
        BinaryPrimitives.WriteUInt32LittleEndian(d, 0x01020304);
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(4), 0x472);
        BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(8), (uint)end);
        for (int i = 0; i < table.Count; i++)
        {
            var (h, v) = table[i];
            if (h == 0xdead) v = (uint)end;
            BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(0x20 + i * 8), h);
            BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(0x24 + i * 8), v);
        }
        for (int i = 0; i < keyCount; i++) BinaryPrimitives.WriteUInt64LittleEndian(d.AsSpan(end + i * 8), keys![i]);
        return d;
    }

    static void Saves()
    {
        uint clear = Mm3.Hash("Clear");
        var bytes = MakeSave([
            (TotkSave.T.Bool, "IsVisitLocation.Lightroot_A", 1),
            (TotkSave.T.Bool, "IsVisitLocation.Lightroot_B", 0),
            (TotkSave.T.Bool, "IsActivateCannon.Tower_A", 1),
            (TotkSave.T.Bool, "IsAppearKorok.111", 1),
            (TotkSave.T.Int, "PlayerStatus.MaxLife", 40),
            (TotkSave.T.Enum, "DungeonState.Dungeon001", clear),
            (TotkSave.T.Enum, "DungeonState.Dungeon002", Mm3.Hash("Open")),
            (TotkSave.T.Enum, "KorokCarryProgress.222", clear),
            (TotkSave.T.Enum, "PictureBookData.Animal_Horse_A.State", Mm3.Hash("TakePhoto")),
            (TotkSave.T.Enum, "PictureBookData.Animal_Bear_A.State", Mm3.Hash("Unopened")),
            (TotkSave.T.Enum, "Quest_A_State", Mm3.Hash("Step2")),
            (TotkSave.T.Enum, "Quest_B_State", Mm3.Hash("Done")),
        ], [0x1234_5678_9abc_def0]);
        var s = new TotkSave(bytes);
        Check(s.Version == 0x472, "save version read");
        Check(s.Bool("IsVisitLocation.Lightroot_A") && !s.Bool("IsVisitLocation.Lightroot_B"), "bools read");
        Check(!s.Bool("PlayerStatus.MaxLife"), "an int is not read as a bool");
        Check(s.Int("PlayerStatus.MaxLife") == 40, "ints read");
        Check(s.Enum("DungeonState.Dungeon001") == clear, "enums read");
        Check(s.Key(0x1234_5678_9abc_def0) && !s.Key(1), "64-bit keys read");

        bool refused(byte[] b) { try { _ = new TotkSave(b); return false; } catch (InvalidDataException) { return true; } }
        Check(refused(new byte[0x40]), "a file that isn't a save is refused");
        var cut = (byte[])bytes.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(cut.AsSpan(8), (uint)bytes.Length + 100);
        Check(refused(cut), "a damaged header is refused");

        var data = new TotkData
        {
            Shrines = [new("Dungeon001", "A", "shrine", "surface", 0, 0, 0), new("Dungeon002", "B", "shrine", "surface", 0, 0, 0)],
            Lightroots = [new("Lightroot_A", "A", "lightroot", "depths", 0, 0, 0), new("Lightroot_B", "B", "lightroot", "depths", 0, 0, 0)],
            Towers = [new("Tower_A", "A", "tower", "surface", 0, 0, 0)],
            Koroks = [new("111", "hidden", "surface", 0, 0, 0), new("222", "carry", "surface", 0, 0, 0), new("333", "hidden", "surface", 0, 0, 0)],
            Compendium = [new("Animal_Horse_A", "Horse", null, "Creatures"), new("Animal_Bear_A", "Bear", null, "Creatures")],
            Quests = [
                new("QA", "Quest A", "side", 0, Mm3.Hash("Quest_A_State"), Mm3.Hash("Step3"), ["Step1", "Step2", "Step3"], null, [], null, null, null),
                new("QB", "Quest B", "side", 0, Mm3.Hash("Quest_B_State"), Mm3.Hash("Done"), ["Step1", "Done"], null, [], null, null, null),
            ],
        };
        var (done, steps) = TotkProgress.Evaluate(s, data);
        Check(done.SetEquals(["shrine:Dungeon001", "lightroot:Lightroot_A", "tower:Tower_A", "korok:111", "korok:222", "book:Animal_Horse_A", "quest:QB"]),
            "what's done: " + string.Join(", ", done.Order()));
        Check(steps.GetValueOrDefault("QA") == "Step2", "a quest's current step");
    }

    static void Textures()
    {
        // an ASTC "void extent" block: one colour for the whole block (LDR, 16-bit channels)
        var block = new byte[16];
        BinaryPrimitives.WriteUInt64LittleEndian(block, 0xFFFF_FFFF_FFFF_FDFC);
        BinaryPrimitives.WriteUInt16LittleEndian(block.AsSpan(8), 0xFFFF);   // red
        BinaryPrimitives.WriteUInt16LittleEndian(block.AsSpan(10), 0x8080);  // green
        BinaryPrimitives.WriteUInt16LittleEndian(block.AsSpan(12), 0x0000);  // blue
        BinaryPrimitives.WriteUInt16LittleEndian(block.AsSpan(14), 0xFFFF);  // alpha
        var px = Astc.Decode(block, 12, 12, 12, 12, false);
        bool all = true;
        for (int i = 0; i < 144; i++)
            all &= px[i * 4] == 255 && Math.Abs(px[i * 4 + 1] - 128) <= 1 && px[i * 4 + 2] == 0 && px[i * 4 + 3] == 255;
        Check(px.Length == 12 * 12 * 4 && all, "ASTC single-colour block decodes");
    }

    static void Looks()
    {
        var botw = Avalonia.Media.Color.Parse("#4fd1ff");
        Look.Apply("botw");
        Check(Look.Parse("#4fd1ff") == botw, "the Savage Wind look keeps its colours");
        Look.Apply("totk");
        var t = Look.Parse("#4fd1ff");
        Check(t != botw && t.G > t.R, "the TOTK look recolours the Sheikah blue (to teal)");
        Look.Apply("botw");
    }

    static void BackupRestore()
    {
        var tmp = Path.Combine(Path.GetTempPath(), "slatecompanion-selftest-" + Environment.ProcessId);
        try
        {
            var slot = Path.Combine(tmp, "profile", "0123", "slot_00");
            Directory.CreateDirectory(slot);
            var a = MakeSave([(TotkSave.T.Int, "PlayerStatus.MaxLife", 12)]);
            var b = MakeSave([(TotkSave.T.Int, "PlayerStatus.MaxLife", 80)]);
            File.WriteAllBytes(Path.Combine(slot, "progress.sav"), a);
            var root = Path.Combine(tmp, "backups");
            var saved = TotkGame.Backup(root, slot, "test");
            Check(File.ReadAllBytes(Path.Combine(saved, "progress.sav")).SequenceEqual(a), "a slot is backed up");

            File.WriteAllBytes(Path.Combine(slot, "progress.sav"), b);
            TotkGame.Restore(root, saved, slot);
            Check(TotkSave.Load(Path.Combine(slot, "progress.sav")).Int("PlayerStatus.MaxLife") == 12, "a backup is restored");
            var before = Directory.GetDirectories(root).FirstOrDefault(d => d.EndsWith("before-restore"));
            Check(before != null && TotkSave.Load(Path.Combine(before, "0123", "slot_00", "progress.sav")).Int("PlayerStatus.MaxLife") == 80,
                "the slot as it was is backed up before a restore");
            Check(!Directory.Exists(slot + ".old") && !Directory.Exists(slot + ".restoring"), "no leftovers after a restore");

            var zip = Path.Combine(tmp, "export.zip");
            TotkGame.Export([slot], zip);
            var work = Path.Combine(tmp, "import");
            var found = TotkGame.Inspect(zip, work);
            Check(found.Count == 1 && Path.GetFileName(found[0]) == "slot_00" && File.ReadAllBytes(Path.Combine(found[0], "progress.sav")).SequenceEqual(a), "a slot exported to a .zip reads back");
            Check(TotkGame.Inspect(Path.Combine(slot, "progress.sav"), work).Count == 1, "a progress.sav is taken as its slot");
            var other = Path.Combine(tmp, "profile", "0123", "slot_03");
            TotkGame.Restore(root, found[0], other);
            Check(File.ReadAllBytes(Path.Combine(other, "progress.sav")).SequenceEqual(a), "a slot is imported into another slot");
            TotkGame.Delete(root, other);
            Check(!Directory.Exists(other) && Directory.GetDirectories(root).Any(d => d.EndsWith("before-delete") && File.Exists(Path.Combine(d, "0123", "slot_03", "progress.sav"))),
                "a deleted slot is backed up first");
            bool notSave = false;
            try { TotkGame.Inspect(tmp + "-none", work); } catch (Exception e) when (e is IOException or InvalidDataException) { notSave = true; }
            Check(notSave, "a folder without a save is refused");

            var bad = Path.Combine(tmp, "bad");
            Directory.CreateDirectory(bad);
            File.WriteAllBytes(Path.Combine(bad, "progress.sav"), new byte[64]);
            bool refused = false;
            try { TotkGame.Restore(root, bad, slot); } catch (InvalidDataException) { refused = true; }
            Check(refused && TotkSave.Load(Path.Combine(slot, "progress.sav")).Int("PlayerStatus.MaxLife") == 12, "a damaged backup is refused and the slot kept");
        }
        finally { try { Directory.Delete(tmp, true); } catch (IOException) { } }
    }

    static void RealData(string gameData, string? profile)
    {
        var d = TotkData.Load(Path.Combine(gameData, "data.json"));
        Check(d != null, "data.json loads");
        if (d == null) return;
        Check(d.Shrines.Count == 152, $"152 shrines ({d.Shrines.Count})");
        Check(d.Lightroots.Count == 120, $"120 lightroots ({d.Lightroots.Count})");
        Check(d.Towers.Count == 15, $"15 skyview towers ({d.Towers.Count})");
        Check(d.Koroks.Count(k => k.Kind == "hidden") + 2 * d.Koroks.Count(k => k.Kind == "carry") == 1000, "1000 Korok seeds");
        Check(d.Compendium.Count == 509, $"509 compendium entries ({d.Compendium.Count})");
        Check(d.Quests.Count(q => q.State != 0) > 200, "most quests have a save state");
        Check(d.Armor.All(a => a.Ranks.Length >= 1 && a.Ranks.All(r => r.Actor.Length > 0)), "every armor rank names an actor");
        foreach (var layer in new[] { "sky", "surface", "depths" })
            Check(File.Exists(Path.Combine(gameData, "tiles", layer, "0", "0", "0.webp")), $"{layer} map tiles built");
        if (profile == null) return;
        var slots = TotkProgress.SlotsOf(profile);
        Check(slots.Count > 0, $"slots found in the profile ({slots.Count})");
        foreach (var sl in slots)
        {
            var s = TotkSave.Load(Path.Combine(sl.Folder, "progress.sav"));
            var (done, _) = TotkProgress.Evaluate(s, d);
            Console.WriteLine($"     {Path.GetFileName(sl.Folder)}: {done.Count} done, {s.Int("PlayerStatus.MaxLife") / 4} hearts");
            Check(done.Count >= 0 && s.Int("PlayerStatus.MaxLife") is > 0, $"{Path.GetFileName(sl.Folder)} reads");
        }
    }
}
