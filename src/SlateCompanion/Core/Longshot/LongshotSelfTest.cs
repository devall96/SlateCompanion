using System.Text.Json;

namespace SlateCompanion.Longshot;

/// <summary>
/// --longshot-selftest [profile copy]: checks of the Longshot side on made-up trees (no game files: for CI), and,
/// given a copy of a real profile, slot listing and a backup and restore on that copy. Never on the profile itself.
/// --longshot-fake &lt;folder&gt;: a stand-in install (a script answering like Longshot: exit codes, "mod settings") and a
/// profile with made-up saves, set as the app's Longshot (SLATECOMPANION_DATA), for --play-check.
/// </summary>
public static class LongshotSelfTest
{
    /// <summary>
    /// Longshot's index of the player's .nup and the Switch 2 texture layout, on made-up files: an index (LSRI) of a
    /// made-up .nup with a plain file and a zstd one, read back; the Switch 2 GOB sector order; a map's land mask.
    /// </summary>
    static void GameFiles(string work, Action<string, bool> Check)
    {
        var dir = Path.Combine(work, "lsfiles");
        var data = Path.Combine(dir, "builds", "default", "data");
        Directory.CreateDirectory(data);
        // the index pads the game file's path to a multiple of 8, so every length of path is tried
        for (int more = 0; more < 8; more++) MadeUpIndex(dir, data, Path.Combine(dir, "game" + new string('x', more) + ".nup"), Check);
        Check("game files: no index, no files", Totk.TotkFiles.OpenLongshot(Path.Combine(work, "nowhere")) == null);
        Check("game maps: none made from this install yet", new LongshotGameMaps(Path.Combine(work, "lsapp")).Load(dir) == false);

        // Switch 2's GOB: 32 sectors of 16 bytes, each element at its own one, y0 y1 x4 y2 x5 from low to high
        var at = new HashSet<int>();
        for (int y = 0; y < 8; y++) for (int x = 0; x < 4; x++) at.Add(GameAssets.SwizzledOffset(x, y, 4, 16, 0, ounce: true));
        Check("Switch 2 layout: a GOB's 32 sectors all used once", at.Count == 32 && at.Min() == 0 && at.Max() == 496);
        Check("Switch 2 layout: sector order y0 y1 x4 y2 x5", GameAssets.SwizzledOffset(0, 1, 4, 16, 0, true) == 16 && GameAssets.SwizzledOffset(0, 2, 4, 16, 0, true) == 32
            && GameAssets.SwizzledOffset(1, 0, 4, 16, 0, true) == 64 && GameAssets.SwizzledOffset(0, 4, 4, 16, 0, true) == 128 && GameAssets.SwizzledOffset(2, 0, 4, 16, 0, true) == 256);
        Check("Switch 1 layout unchanged", GameAssets.SwizzledOffset(1, 0, 4, 16, 0) == 32 && GameAssets.SwizzledOffset(0, 1, 4, 16, 0) == 16 && GameAssets.SwizzledOffset(2, 0, 4, 16, 0) == 256);

        // a land mask: 4 x 2 cells, land in the left half of the top row
        var bits = new byte[1]; bits[0] = 0b0000_0011;
        var img = new LongshotGameMaps.Image { W = 400, H = 200, Mask = Convert.ToBase64String(bits), MaskW = 4, MaskH = 2 };
        Check("land mask: on and off the land", img.OnLand(0.1, 0.2) && !img.OnLand(0.9, 0.9));
        var (nx, ny) = img.Nearest(0.9, 0.2);
        Check("land mask: a spot off it moves to the nearest land", Math.Abs(nx - 0.375) < 1e-9 && Math.Abs(ny - 0.25) < 1e-9);

        // the Remake's text: UTF-8 MSBT (TOTK's is UTF-16), a colour tag in it dropped, hard wraps joined
        var english = new Dictionary<string, byte[]> { ["ActorMsg/Npc.msbt"] = Msbt8("Test_Name", "Example"u8.ToArray()) };
        var chinese = new Dictionary<string, byte[]> { ["ActorMsg/Npc.msbt"] = Msbt8("Test_Name", "示例"u8.ToArray()) };
        Check("Chinese names match by label", LongshotGameMaps.MatchNames(english, chinese).GetValueOrDefault("Example") == "示例");
        english["LocationMsg/Location.msbt"] = Msbt8("Here", "Example"u8.ToArray());
        chinese["LocationMsg/Location.msbt"] = Msbt8("Here", "另一处"u8.ToArray());
        Check("ambiguous Chinese names keep the source", !LongshotGameMaps.MatchNames(english, chinese).ContainsKey("Example"));

        var msbt = Msbt8("Npc_Test_Name", [.. "Old "u8, 0x0E, 0, 0, 0, 3, 2, 0, 0xAA, 0xBB, .. "Man\nOf the Lake"u8, 0x0F, 0, 0, 0, 3, .. "é"u8]);
        var text = GameText.Read(msbt);
        Check("game text: UTF-8 MSBT read, tags dropped, lines joined", text.GetValueOrDefault("Npc_Test_Name") == "Old Man Of the Lakeé");

        // what the stages' actors are on the maps
        Check("kinds: a Fairy Thought is <area>_Note_NN", LongshotGameMaps.KindOf("HrlField_Note_12") == "ft" && LongshotGameMaps.KindOf("Note_Board") != "ft");
        Check("kinds: people, but not the invisible ones", LongshotGameMaps.KindOf("Npc_Hylia_012_Adult") == "npc" && LongshotGameMaps.KindOf("Npc_Invisible_Talk") == null);
        Check("kinds: soft soil is a bean spot, a silver rupee its own", LongshotGameMaps.KindOf("Obj_SmallFarm_A_01") == "bean" && LongshotGameMaps.KindOf("Obj_RupeeToken_Silver") == "silver");

        // a dungeon's floors told apart by height: B1 low, 1F middle, 2F high (two floors' land overlaps at the middle spots)
        var hs = new List<double> { 0, 1, 2, 10, 11, 12, 20, 21 };
        List<List<int>> onF = [[1], [1], [0, 1], [0], [0, 2], [0], [2], [0, 2]];   // floors: 0 = 1F, 1 = B1, 2 = 2F
        var band = LongshotGameMaps.FloorBands(["1F", "B1", "2F"], hs, onF);
        Check("floors by height: each height in its floor's band", band(1, 1) == 0 && band(0, 11) == 0 && band(2, 21) == 0 && band(0, 21) > 0 && band(1, 11) > 0);

        Check("map variants named", UI.LongshotViews.LsMap.VariantName("Lv1_State00", "water-temple") == "Low" && UI.LongshotViews.LsMap.VariantName("Lv3_State01", "water-temple") == "High, changed"
            && UI.LongshotViews.LsMap.VariantName("01", "kakariko-village") == "Later on" && UI.LongshotViews.LsMap.VariantName("State00", "fire-temple") == "As it starts");
    }

    /// <summary>A made-up .nup and Longshot's index of it, read back.</summary>
    static void MadeUpIndex(string dir, string data, string nup, Action<string, bool> Check)
    {
        var plain = "plain file"u8.ToArray();
        using var comp = new ZstdSharp.Compressor();
        var packed = comp.Wrap("hello from the made-up game"u8).ToArray();
        var files = new (string name, byte[] body)[] { ("UI/a.txt", plain), ("UI/Map/b.txt.zs", packed) };
        using (var f = File.Create(nup)) { f.Write(new byte[16]); foreach (var (_, b) in files) f.Write(b); }
        var names = new MemoryStream();
        var recs = new List<(long off, long size, uint no, uint nl)>();
        long off = 16;
        foreach (var (n, b) in files)
        {
            var nb = System.Text.Encoding.UTF8.GetBytes(n);
            recs.Add((off, b.Length, (uint)names.Length, (uint)nb.Length));
            names.Write(nb); off += b.Length;
        }
        var path = System.Text.Encoding.UTF8.GetBytes(nup);
        using (var w = new BinaryWriter(File.Create(Path.Combine(data, "longshot_romfs.idx"))))
        {
            w.Write("LSRI"u8); w.Write(1u); w.Write((long)files.Length); w.Write(off - 16); w.Write(new byte[32]);
            w.Write((uint)path.Length); w.Write((uint)names.Length); w.Write(path); w.Write(new byte[(8 - path.Length % 8) % 8]);
            foreach (var r in recs) { w.Write(r.off); w.Write(r.size); w.Write(r.size); w.Write(r.no); w.Write(r.nl); }
            w.Write(names.ToArray());
        }
        using (var g = Totk.TotkFiles.OpenLongshot(dir))
        {
            Check("game files: Longshot's index found from the install", g != null);
            Check("game files: both files listed", g != null && g.List("UI/").Count() == 2 && g.Exists("UI/Map/b.txt.zs"));
            Check("game files: a plain file read in place", g != null && g.Read("UI/a.txt").SequenceEqual(plain));
            Check("game files: a zstd file unpacked", g != null && System.Text.Encoding.UTF8.GetString(g.Read("UI/Map/b.txt.zs")) == "hello from the made-up game");
        }
    }

    /// <summary>A one-message MSBT (labels, then texts): in UTF-8 as the Remake has them, or UTF-16 as TOTK does.</summary>
    internal static byte[] Msbt8(string label, byte[] text, bool utf8 = true)
    {
        var lbl = new List<byte>();
        lbl.AddRange(BitConverter.GetBytes(1)); lbl.AddRange(BitConverter.GetBytes(1)); lbl.AddRange(BitConverter.GetBytes(12));
        lbl.Add((byte)label.Length); lbl.AddRange(System.Text.Encoding.ASCII.GetBytes(label)); lbl.AddRange(BitConverter.GetBytes(0));
        var txt = new List<byte>();
        txt.AddRange(BitConverter.GetBytes(1)); txt.AddRange(BitConverter.GetBytes(8)); txt.AddRange(text); txt.Add(0);
        var d = new List<byte>();
        d.AddRange("MsgStdBn"u8.ToArray()); d.AddRange(new byte[] { 0xFF, 0xFE, 0, 0, (byte)(utf8 ? 0 : 1), 3, 2, 0 }); d.AddRange(new byte[16]);
        void Section(string magic, List<byte> body)
        {
            d.AddRange(System.Text.Encoding.ASCII.GetBytes(magic)); d.AddRange(BitConverter.GetBytes(body.Count)); d.AddRange(new byte[8]);
            d.AddRange(body);
            while (d.Count % 16 != 0) d.Add(0xAB);
        }
        Section("LBL1", lbl); Section("TXT2", txt);
        return d.ToArray();
    }

    public static int Run(string[] args)
    {
        int pass = 0, fail = 0;
        _ = Avalonia.Threading.Dispatcher.UIThread;  // (belongs to the thread that asks first: this one)
        void Check(string what, bool ok) { if (ok) pass++; else fail++; Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}"); }
        var work = Path.Combine(Path.GetTempPath(), "slate-longshot-selftest-" + Environment.ProcessId);
        try
        {
            if (Directory.Exists(work)) Directory.Delete(work, true);
            LongshotInstall.TestFolders = (Path.Combine(work, "userconfig"), Path.Combine(work, "userlocal"));
            var (install, profile) = MakeFake(work);

            // ---- install and profile
            Check("install found by its manifest", LongshotInstall.IsInstall(install));
            Check("its program", LongshotInstall.Program(install) != null);
            Check("an install from a folder inside it", LongshotInstall.SamePath(LongshotInstall.InstallFor(Path.Combine(install, "builds")), install));
            Check("a folder without a manifest isn't one", !LongshotInstall.IsInstall(profile));
            Check("built: no until longshot_build.json", !LongshotInstall.Built(install));
            File.WriteAllText(Path.Combine(install, "builds", "default", "longshot_build.json"), "{}");
            Check("built: yes with it", LongshotInstall.Built(install));
            File.WriteAllText(Path.Combine(install, "builds", "default", "longshot_version.txt"), "version=v4.0.0\nsource=v4.0.0 (source 0)\n");
            Check("version from longshot_version.txt", LongshotInstall.Version(install) == "4.0.0");
            var other = Path.Combine(work, "NotLongshot");
            Directory.CreateDirectory(other);
            File.WriteAllText(Path.Combine(other, "recomplauncher.json"), "{\"name\":\"Something else\"}");
            File.WriteAllText(Path.Combine(other, OperatingSystem.IsWindows() ? "Longshot.exe" : "Longshot"), "");
            Check("another game's manifest isn't Longshot", !LongshotInstall.IsInstall(other));
            Check("the profile is one", LongshotInstall.IsProfile(profile));
            Check("{config} filled in", LongshotInstall.Expand("{config}/Longshot", null) == Path.GetFullPath(Path.Combine(LongshotInstall.ConfigFolder(), "Longshot")));
            Check("{install} needs an install", LongshotInstall.Expand("{install}/builds", null) == null);
            var root = LongshotInstall.SaveRoot(profile, install);
            Check("saves: the manifest's first folder that exists", LongshotInstall.SamePath(root, Path.Combine(profile, "saves", "save")));
            var bare = Path.Combine(work, "bare-profile");
            Directory.CreateDirectory(bare);
            Check("saves: a profile without saves gets the manifest's last folder", LongshotInstall.SamePath(LongshotInstall.SaveRoot(bare, install), Path.Combine(bare, "saves", "save")));
            StandaloneLauncher(work, install, Check);
            ProfileChoice(work, Check);
            foreach (var code in new[] { 120, 121, 123 }) Check($"exit code {code} explained", LongshotInstall.ExitMessage(code) != null);
            Check("other exit codes aren't", LongshotInstall.ExitMessage(1) == null);

            // ---- saves
            var accounts = LongshotSaves.Accounts(root);
            Check("two save ids", accounts.Count == 2);
            var acc = accounts[0];
            var slots = LongshotSaves.Slots(acc);
            Check("three slots in the first", slots.Count == 3 && slots[0].Name == "slot_00");
            Check("slot_00 is Slot 1", slots[0].Label == "Slot 1");

            // ---- locks
            var lockFile = Path.Combine(profile, ".longshot.lock");
            Check("lock files there but not held: not busy", LongshotLocks.Busy(profile) == null && !LongshotLocks.Running(profile));
            using (new FileStream(lockFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Check("held .longshot.lock: busy", LongshotLocks.Busy(profile) != null);
                Check("held .longshot.lock: running", LongshotLocks.Running(profile));
            }
            Check("released: not busy", LongshotLocks.Busy(profile) == null);
            var workLock = Path.Combine(profile, "saves", "save-work", Path.GetFileName(acc) + ".lock");
            using (new FileStream(workLock, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Check("held save-work lock: busy", LongshotLocks.Busy(profile) != null);
            using (new FileStream(Path.Combine(profile, ".longshot-save-transfer.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Check("held save-transfer lock: busy", LongshotLocks.Busy(profile) != null);
            File.WriteAllText(Path.Combine(profile, ".longshot.pid"), "999999999");
            Check("a pid file of no process: not busy", LongshotLocks.Busy(profile) == null);
            File.WriteAllText(Path.Combine(profile, ".longshot.pid"), Environment.ProcessId.ToString());
            Check("a pid file of this (not Longshot) process: not busy", LongshotLocks.Busy(profile) == null);
            File.Delete(Path.Combine(profile, ".longshot.pid"));

            // ---- backup, restore, copy
            var backups = Path.Combine(work, "app", "backups");
            var b = LongshotSaves.Backup(backups, slots[0].Folder, "manual");
            Check("backup: same files", SameFiles(slots[0].Folder, b));
            var listed = LongshotSaves.Backups(backups);
            Check("backup listed as Manual", listed.Count == 1 && listed[0].Label == "Manual" && listed[0].Slot == "slot_00" && listed[0].Account == Path.GetFileName(acc));
            var slot2 = Path.Combine(acc, "slot_02");
            var before = File.ReadAllBytes(Path.Combine(slot2, "progress.sav"));
            using (new FileStream(lockFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                bool refused = false;
                try { LongshotSaves.Restore(backups, b, slot2, profile); } catch (IOException) { refused = true; }
                Check("restore refused while Longshot holds the profile", refused && File.ReadAllBytes(Path.Combine(slot2, "progress.sav")).SequenceEqual(before));
            }
            LongshotSaves.Restore(backups, b, slot2, profile);
            Check("restore: the slot now has the backup's files", SameFiles(b, slot2));
            Check("restore: what was there was backed up first", LongshotSaves.Backups(backups).Any(x => x.Label == "Before restore" && File.ReadAllBytes(Path.Combine(x.Folder, "progress.sav")).SequenceEqual(before)));
            Check("restore: no work folders left", !Directory.Exists(slot2 + ".restoring") && !Directory.Exists(slot2 + ".old"));
            LongshotSaves.Copy(backups, slots[1].Folder, acc, "slot_05", profile);
            Check("copy into an empty slot", SameFiles(slots[1].Folder, Path.Combine(acc, "slot_05")));
            bool same = false; try { LongshotSaves.Copy(backups, slots[1].Folder, acc, "slot_01", profile); } catch (IOException) { same = true; }
            Check("copy onto itself refused", same);
            bool notSlot = false; try { LongshotSaves.Restore(backups, work, slot2, profile); } catch (InvalidDataException) { notSlot = true; }
            Check("a folder without progress.sav refused", notSlot);
            Check("account and option files untouched", File.Exists(Path.Combine(acc, "account.sav")) && File.Exists(Path.Combine(acc, "option.sav")));

            // ---- graphics rows (read only; set through Longshot)
            var toml = LongshotGraphics.ParseToml(Path.Combine(profile, "settings", "settings.toml"));
            Check("settings.toml read", toml.GetValueOrDefault(("system/hdr", "hdr")) == "native" && toml.GetValueOrDefault(("system/graphics", "fullscreen")) == "true");
            var list = LongshotGraphics.ParseList("hdr = 2\nhdr_peak_brightness = 1000 (default)\n").ToList();
            Check("mod settings lines read", list.Count == 2 && list[1] is ("hdr_peak_brightness", "1000", true));
            var program = LongshotInstall.Program(install)!;
            var rows = LongshotGraphics.Read(program, profile);
            Check("rows: from Longshot and the file", rows.Any(r => r.Key == "hdr_paper_white" && r.Value == "203" && r.IsDefault) && rows.Any(r => r.Key == "hdr" && r.Value == "native" && !r.IsDefault));
            Check("a value Longshot refuses: its reason", LongshotGraphics.Set(program, profile, "system/hdr", "hdr_contrast", "bogus") is { } why && why.Contains("number"));
            Check("a value it takes", LongshotGraphics.Set(program, profile, "system/hdr", "hdr_contrast", "150") == null);
            using (new FileStream(lockFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Check("no change while the game holds the profile", LongshotGraphics.Set(program, profile, "system/hdr", "hdr_contrast", "150") != null);
            Check("the settings file is never written by Slate", File.ReadAllText(Path.Combine(profile, "settings", "settings.toml")).Contains("hdr_contrast = 155"));

            // ---- checklists
            var c = OotChecklists.Load(Path.Combine(AppContext.BaseDirectory, "Data", "longshot", "checklists.json"));
            Check("four checklist groups", c.Groups.Length == 4 && c.Groups.Select(g => g.Id).Order().SequenceEqual(new[] { "armor", "koroks", "quests", "shrines" }));
            int Count(string id) => c.All().Count(x => x.list.Id == id);
            Check("100 Gold Skulltulas", Count("gs") == 100);
            Check("36 Pieces of Heart", Count("poh") == 36);
            Check("8 Heart Containers", Count("hc") == 8);
            Check("12 songs and the Scarecrow's", Count("song") == 13);
            Check("6 Great Fairies", Count("gf") == 6);
            var keys = c.All().Select(x => x.list.Key(x.entry)).ToList();
            Check("every tick key unique", keys.Count == keys.Distinct().Count());
            Check("Fairy Thoughts, Big Poes and bean spots listed", Count("ft") >= 20 && Count("poe") == 10 && Count("bean") >= 10);
            var spotIds = UI.LongshotViews.LsMap.ItemSpots.Select(x => x.id).Where(id => !c.All().Any(x => x.entry.Id == id)).ToList();
            Check("every item the game's files place is in a checklist" + (spotIds.Count > 0 ? ": " + string.Join(", ", spotIds) : ""), spotIds.Count == 0);

            // ---- maps (our own drawings) and the pins on them
            var m = OotMaps.Load(Path.Combine(AppContext.BaseDirectory, "Data", "longshot", "maps.json"));
            Check("21 places on the overview", m.Regions.Length == 21 && m.Regions.All(r => m.Get(r.Id)?.Kind == "area"));
            Check("12 dungeon maps, each in an area", m.Sheets.Count(s => s.Kind == "dungeon") == 12 && m.Sheets.Where(s => s.Kind == "dungeon").All(s => m.Get(s.In)?.Kind == "area"));
            Check("every map has a floor with shapes", m.Sheets.All(s => s.Floors.Length > 0 && s.Floors.All(f => f.Shapes.Length > 0)));
            var badLinks = m.Sheets.SelectMany(s => s.Floors.SelectMany(f => f.Links)).Where(l => m.Get(l.To) is not { } t || (l.Floor != null && t.Floors.All(f => f.Id != l.Floor))).ToList();
            Check("every exit leads to a map that exists", badLinks.Count == 0);
            var pinned = c.All().Where(x => x.entry.OnMap).ToList();
            Check("most entries pinned (250+)", pinned.Count >= 250);
            Check("every Gold Skulltula and Piece of Heart pinned", c.All().Where(x => x.list.Id is "gs" or "poh").All(x => x.entry.OnMap));
            var badPins = pinned.Where(x => m.Get(x.entry.Map)?.FloorFor(x.entry.Floor) is not { } f || x.entry.X < 0 || x.entry.Y < 0 || x.entry.X > f.W || x.entry.Y > f.H
                || (x.entry.Floor != null && m.Get(x.entry.Map)!.Floors.All(ff => ff.Id != x.entry.Floor))).Select(x => x.list.Key(x.entry)).ToList();
            Check("every pin on a map and floor that exist, inside it" + (badPins.Count > 0 ? ": " + string.Join(", ", badPins.Take(5)) : ""), badPins.Count == 0);
            Check("the overview counts reach every pin", pinned.All(x => m.RegionOf(x.entry.Map) != null));

            // ---- the game's own maps: reading the player's files, made-up here
            GameFiles(work, Check);
            Check("game maps: every place the game's map menu names is a sheet", LongshotGameMaps.Sheets.Values.All(id => m.Get(id) != null));
            Check("game maps: every entrance's destination is a sheet", new[] { "GanonCastle", "InsideGanonCastle", "GerudoTrainingGround", "KokiriForest" }.All(l => m.Get(LongshotGameMaps.SheetOf(l)) != null));
            Check("game maps: every facility icon is one copied out", Enumerable.Range(0, 64).Select(LongshotGameMaps.FacilityIcon).OfType<string>().All(LongshotGameMaps.IconNames.Contains));
            Check("game maps: every place has a spot on the world map", m.Regions.All(r => UI.LongshotViews.LsMap.WorldSpots.ContainsKey(r.Id)));
            Check("game maps: kinds of the game's markers", LongshotGameMaps.KindOf("Enemy_Skulltula_Gold") == "gs" && LongshotGameMaps.KindOf("HeartPieceAnchor") == "poh"
                && LongshotGameMaps.KindOf("Obj_TBox_A_01") == "chest" && LongshotGameMaps.KindOf("Land_Kokiri_Rock_A_07") == null);

            // ---- ticks and names
            var app = Path.Combine(work, "app");
            using (var p = new LongshotProgress(app)) { p.ToggleManual(keys[0]); p.SetMany(keys.Skip(1).Take(3), true); }
            using (var p = new LongshotProgress(app)) Check("ticks kept", p.IsDone(keys[0]) && p.IsDone(keys[3]) && !p.IsDone(keys[4]) && !p.FromSave(keys[0]));
            var names = new LongshotNames(Path.Combine(work, "names"));
            Directory.CreateDirectory(names.Folder);
            File.WriteAllText(names.DataFile, "{\"lists\":{\"items\":[{\"id\":\"item_a\",\"name\":\"Made-up item\"},{\"id\":\"item_b\"}]}}");
            Check("names: indexed from a made-up reference", names.Name("item_a") == "Made-up item" && names.Name("item_b") == null && names.Count == 1);

            // ---- a copy of a real profile (optional)
            if (args.Length >= 2) RealProfile(args[1], work, Check);
        }
        catch (Exception e) { fail++; Console.WriteLine("FAIL " + e); }
        finally { try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch (Exception) { } }
        Console.WriteLine($"{pass} passed, {fail} failed");
        return fail == 0 ? 0 : 1;
    }

    /// <summary>
    /// The official Longshot Launcher's own layout (no recomplauncher.json), made up as its docs/paths.md has it: portable,
    /// each of the folders a player might choose, its profiles and versions; and folders that only look a little like it.
    /// </summary>
    static void StandaloneLauncher(string work, string recomp, Action<string, bool> Check)
    {
        var top = Path.Combine(work, "standalone");
        var (version, profile) = MakeFake(top, true);
        var launcher = Path.Combine(top, "Longshot Launcher");
        var container = Path.Combine(launcher, "Longshot");
        var data = Path.Combine(container, "data");
        var build = Path.Combine(version, "builds", "default");
        bool Finds(string path, string? want) => LongshotInstall.InstallFor(path) is var got && (want == null ? got == null : LongshotInstall.SamePath(got, want));

        Check("launcher: no recomplauncher.json anywhere", !Directory.EnumerateFiles(top, "recomplauncher.json", SearchOption.AllDirectories).Any());
        Check("launcher: its folder finds its version", Finds(launcher, version));
        Check("launcher: the version folder (Longshot's program)", Finds(version, version));
        Check("launcher: the built game's folder (longshot_build.json)", Finds(build, version));
        Check("launcher: its Longshot, data and versions folders too", Finds(container, version) && Finds(data, version) && Finds(Path.Combine(data, "versions"), version));
        Check("launcher: the version's program file", Finds(LongshotInstall.Program(version)!, version));
        Check("launcher: built, and its version", LongshotInstall.Built(version) && LongshotInstall.Version(version) == "4.2.0" && !LongshotInstall.FromRecompLauncher(version));
        Check("launcher: the profile it last used", LongshotInstall.SamePath(LongshotLauncher.ProfileFor(version), profile));
        Check("launcher: that profile's saves", LongshotSaves.Accounts(LongshotInstall.SaveRoot(profile, version)).Count == 2);
        Check("launcher: both its profiles", LongshotLauncher.Of(version) is { } h && LongshotLauncher.Profiles(h).Count == 2);
        var start = LongshotInstall.StartInfo(LongshotInstall.Program(version)!, profile);
        Check("launcher: Play starts the version's program with that profile", start.WorkingDirectory == version && start.ArgumentList.SequenceEqual(new[] { "--profile", profile }));
        Check("launcher: not built says to use the Longshot Launcher; Recomp Launcher's text as before",
            LongshotInstall.ExitMessage(120, version)!.Contains("Longshot Launcher") && LongshotInstall.ExitMessage(120, recomp) == LongshotInstall.ExitMessage(120));
        File.WriteAllText(Path.Combine(data, "launcher-settings.json"), "{\"format\":2,\"startupProfile\":\"default\",\"currentProfile\":\"p-12345678\"}");
        Check("launcher: its start-up profile comes first", Path.GetFileName(LongshotLauncher.ProfileFor(version)) == "default");
        using (var p = new LongshotProgress(Path.Combine(work, "standalone-app")))
        {
            p.SaveSettings(x => x.InstallFolder = version);
            Check("launcher: the app uses its profile and lists both", p.Ready && p.Profile == LongshotLauncher.ProfileFor(version) && p.Profiles().Count(x => x.StartsWith(data, StringComparison.Ordinal)) == 2);
            p.SaveSettings(x => x.InstallFolder = recomp);
            // (this asserted {config}/Longshot for every manifest, which is wrong since Longshot 4.2.0: the stand-in's manifest is 4.1.0's, and ProfileChoice tests both)
            Check("Recomp Launcher: the profile its manifest starts it with", p.Profile == LongshotInstall.OldProfile());
        }

        // the game's index of the .nup, in the version folder's build
        Directory.CreateDirectory(Path.Combine(build, "data"));
        var idx = Path.Combine(build, "data", "longshot_romfs.idx");
        File.WriteAllText(idx, "LSRI");
        Check("launcher: the index of the player's game is found", new[] { version, build }.All(x => LongshotInstall.SamePath(Totk.TotkFiles.FindLongshotIndex(x), idx)));

        // a second version, not built yet: listed, after the default one
        var second = Path.Combine(data, "versions", "fedcba9876543210");
        Directory.CreateDirectory(second);
        File.Copy(LongshotInstall.Program(version)!, Path.Combine(second, Path.GetFileName(LongshotInstall.Program(version)!)));
        Check("launcher: a program alone isn't a version", !LongshotInstall.IsInstall(second));
        File.Copy(Path.Combine(version, "longshot_release.json"), Path.Combine(second, "longshot_release.json"));
        Check("launcher: with its release record it is, not built", LongshotInstall.IsInstall(second) && !LongshotInstall.Built(second));
        File.WriteAllText(Path.Combine(second, "version.json"), "{\"format\":1,\"id\":\"second\",\"version\":\"v4.3.0\"}");
        Check("launcher: two versions, the default first", LongshotLauncher.Versions(LongshotLauncher.At(data)!) is [var a, _] && LongshotInstall.SamePath(a, version));
        File.WriteAllText(Path.Combine(data, "library.json"), "{\"format\":1,\"default\":\"second\"}");
        Check("launcher: the default version changed", Finds(launcher, second));

        // versions kept in a folder of the player's own
        var elsewhere = Path.Combine(top, "elsewhere");
        Directory.Move(Path.Combine(data, "versions"), elsewhere);
        var moved = Path.Combine(elsewhere, Path.GetFileName(version));
        File.WriteAllText(Path.Combine(data, "library.json"), "{\"format\":1,\"default\":\"first\"}");
        File.WriteAllText(Path.Combine(data, "launcher-settings.json"), JsonSerializer.Serialize(new { format = 2, buildsFolder = elsewhere, currentProfile = "p-12345678" }));
        File.WriteAllText(Path.Combine(moved, "version.json"), JsonSerializer.Serialize(new { format = 1, id = "first", version = "v4.2.0", home = data }));
        Check("launcher: versions in another folder", Finds(launcher, moved) && LongshotInstall.SamePath(LongshotLauncher.ProfileFor(moved), profile));

        // the same version by way of a link (/home is one to /var/home on some systems)
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(Path.Combine(work, "standalone-link"), top);
            var linked = Path.Combine(work, "standalone-link", "elsewhere", Path.GetFileName(version));
            Check("launcher: found for a version reached through a link", LongshotLauncher.Of(linked) != null && LongshotInstall.SamePath(LongshotLauncher.ProfileFor(linked), profile));
        }

        // one versions folder that can't be read doesn't hide the others
        if (!OperatingSystem.IsWindows() && Environment.UserName != "root")
        {
            Directory.CreateDirectory(Path.Combine(data, "versions"));
            File.SetUnixFileMode(Path.Combine(data, "versions"), UnixFileMode.None);
            Check("launcher: an unreadable versions folder doesn't hide the other", Finds(launcher, moved));
            File.SetUnixFileMode(Path.Combine(data, "versions"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        // a version copied out on its own keeps its profile beside builds/
        var alone = Path.Combine(top, "alone");
        Directory.Move(moved, alone);
        File.Delete(Path.Combine(alone, "version.json"));
        Check("a version on its own: profile/ beside builds/", LongshotInstall.IsInstall(alone) && LongshotInstall.SamePath(LongshotLauncher.ProfileFor(alone), Path.Combine(alone, "profile")));

        // folders that aren't Longshot's
        var no = Path.Combine(top, "unrelated");
        var program = Path.GetFileName(LongshotInstall.Program(alone)!);
        string Made(string name, params (string file, string text)[] files)
        {
            var d = Path.Combine(no, name);
            Directory.CreateDirectory(d);
            foreach (var (file, text) in files) { Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(d, file))!); File.WriteAllText(Path.Combine(d, file), text); }
            return d;
        }
        Check("not Longshot: an empty folder", Finds(Made("empty"), null));
        Check("not Longshot: a program of that name alone", Finds(Made("program", (program, "")), null));
        Check("not Longshot: a build folder without the program", Finds(Made("build", ("builds/default/longshot_build.json", "{\"builder\":\"v4.2.0\"}")), null));
        Check("not Longshot: a longshot_build.json of something else", Finds(Made("other", (program, ""), ("builds/default/longshot_build.json", "[]")), null));
        Check("not Longshot: a Longshot folder no launcher marked", Finds(Made("unmarked", ("Longshot/data/notes.txt", "")), null));
        Check("not Longshot: a launcher with no version yet", Finds(Made("fresh", ("Longshot/.portable", ""), ("Longshot/data/launcher-settings.json", "{\"format\":2}")), null));
        Check("not Longshot: the folder above the launcher's", Finds(top, null));
    }

    /// <summary>
    /// Which profile a Recomp Launcher install is played with, with the manifests of Longshot 4.1.0 ({config}/Longshot) and
    /// 4.2.0 and newer ({install}/profile): Play, the saves, the lock and the player's own pick, with saves in one, the
    /// other or both, and the settings of 1.2.1.
    /// </summary>
    static void ProfileChoice(string work, Action<string, bool> Check)
    {
        var top = Path.Combine(work, "choice with spaces");
        var config = Path.Combine(top, "config");
        var before = LongshotInstall.TestFolders;
        LongshotInstall.TestFolders = (config, Path.Combine(top, "local"));
        try
        {
            string Install(string name, bool newer, params string[]? args)
            {
                var d = Path.Combine(top, name);
                Directory.CreateDirectory(d);
                File.WriteAllText(Path.Combine(d, OperatingSystem.IsWindows() ? "Longshot.exe" : "Longshot"), "");
                var places = new[] { "{config}/Longshot/saves/save", "{local}/longshot/save", "{config}/Longshot/save" };
                if (newer) places = ["{install}/profile/saves/save", .. places];
                File.WriteAllText(Path.Combine(d, "recomplauncher.json"), JsonSerializer.Serialize(new
                {
                    name = "Longshot", start = new { program = new[] { "Longshot" }, args = args is { Length: > 0 } ? args : ["--profile", newer ? "{install}/profile" : "{config}/Longshot"] },
                    folders = new { saves = places.Select(p => new { path = p, @if = p }) },
                }));
                return d;
            }
            void Save(string profile, string text, DateTime when, string id = "00000000000000000000000000000a01")
            {
                var slot = Path.Combine(profile, "saves", "save", id, "slot_00");
                Directory.CreateDirectory(slot);
                File.WriteAllText(Path.Combine(profile, "profile.json"), "{}");
                File.WriteAllText(Path.Combine(profile, ".longshot.lock"), "");
                File.WriteAllText(Path.Combine(slot, "progress.sav"), text);
                File.SetLastWriteTimeUtc(Path.Combine(slot, "progress.sav"), when);
            }
            string Text(string profile) => File.ReadAllText(Path.Combine(profile, "saves", "save", "00000000000000000000000000000a01", "slot_00", "progress.sav"));
            var older = Path.Combine(config, "Longshot");
            var day = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
            var a = Install("lib 4.1", false);
            var b = Install("lib 4.3", true);
            var own = Path.Combine(b, "profile");
            LongshotProgress App(string name, string install) { var p = new LongshotProgress(Path.Combine(top, "app " + name)); p.SaveSettings(x => x.InstallFolder = install); return p; }

            using (var p = App("none", b))
            {
                Check("profile: 4.2 and newer, nothing played yet: the install's own", p.Profile == own && LongshotInstall.SamePath(p.SaveRoot, Path.Combine(own, "saves", "save")) && p.ProfilesWithSaves().Count == 0);
                p.SaveSettings(x => x.InstallFolder = a);
                Check("profile: 4.1 and older: {config}/Longshot", p.Profile == older && LongshotInstall.SamePath(p.SaveRoot, Path.Combine(older, "saves", "save")));
            }
            // (Longshot makes an empty {config}/Longshot when it starts, whichever profile it plays)
            using (var p = App("empty older one", b))
            {
                Directory.CreateDirectory(older);
                bool bare = p.Profile == own && !p.Profiles().Contains(older) && p.ProfilesWithSaves().Count == 0;
                Directory.CreateDirectory(Path.Combine(older, "saves", "save", "00000000000000000000000000000a01"));
                bool noSlots = p.Profile == own && p.ProfilesWithSaves().Count == 0;
                Save(own, "mine", day);
                Check("profile: an empty {config}/Longshot is never chosen, and no second place with saves", bare && noSlots && p.Profile == own && p.ProfilesWithSaves() is [var only] && only.Profile == own);
                Directory.Delete(older, true); Directory.Delete(own, true);
            }
            Check("profile: --profile=<folder> is read too", LongshotInstall.LauncherProfile(Install("equals", true, "--profile={install}/profile")) == Path.Combine(top, "equals", "profile"));
            // a manifest that says it in a way that isn't known here: not guessed, asked
            foreach (var (what, args) in new (string, string[])[] { ("names none", ["--other"]), ("another placeholder", ["--profile", "{somewhere}/profile"]), ("another option", ["--data", "{install}/profile"]), ("~", ["--profile", "~/x"]), ("%APPDATA%", ["--profile", "%APPDATA%/x"]), ("a folder that is none", ["--profile", "/"]), ("a path that can't be", ["--profile", "/a\0b"]) })
                using (var p = App("unknown " + args[^1].Length, Install("unknown " + args[^1].Length, true, args)))
                {
                    bool asks = p.ProfileUnknown && p.KnownAutomatic == null && p.Busy() != null && p.Accounts().Count == 0;
                    p.PickProfile(older);
                    Check($"profile: a manifest with {what}: not guessed; the one picked is used", asks && !p.ProfileUnknown && p.Profile == older);
                }
            // a save read before is not shown for a profile that isn't in use any more, or can't be told
            {
                var at = Install("changes", true, "--profile", "{install}/profile");
                foreach (var dir in new[] { "profile", "other" })
                {
                    var slot = Path.Combine(at, dir, "saves", "save", "00000000000000000000000000000a01", dir == "profile" ? "slot_00" : "slot_01");
                    Directory.CreateDirectory(slot);
                    File.WriteAllText(Path.Combine(slot, "progress.sav"), dir);
                }
                using var p = App("changes", at);
                string Shows() => p.Account == null ? "none" : string.Join(",", p.Slots.Select(s => s.Name));
                void Read() { p.RefreshAsync().GetAwaiter().GetResult(); Avalonia.Threading.Dispatcher.UIThread.RunJobs(); }
                Read();
                var known = Shows();
                Install("changes", true, "--profile", "{somewhere}/profile");
                var unknown = Shows() + p.Accounts().Count + (p.Newest == null);
                Read();
                var still = Shows();
                Install("changes", true, "--profile", "{install}/other");
                var next = Shows();
                Read();
                Check($"the save read is only shown for the profile in use, none while it can't be told ({known}, {unknown}, {still}, {next}, {Shows()})", (known, unknown, still, next, Shows()) == ("slot_00", "none0True", "none", "none", "slot_01"));
            }
            {
                var (version, _) = MakeFake(Path.Combine(top, "damaged"), true);
                var launcher = Path.Combine(LongshotLauncher.Of(version)!.Control, "launcher-settings.json");
                bool known = LongshotInstall.LauncherProfile(version) != null;
                File.WriteAllText(launcher, "{\"format\":2,\"curr");
                Check("profile: the Longshot Launcher's settings half written: not guessed", known && LongshotInstall.LauncherProfile(version) == null);
            }
            {
                var list = Path.Combine(top, "list"); Directory.CreateDirectory(list);
                File.WriteAllText(Path.Combine(list, OperatingSystem.IsWindows() ? "Longshot.exe" : "Longshot"), ""); File.WriteAllText(Path.Combine(list, "recomplauncher.json"), "[]");
                Check("not Longshot: a manifest that is a list", !LongshotInstall.IsInstall(list));
            }
            Check("profile: an install folder with braces in its name", LongshotInstall.LauncherProfile(Install("{games}", true)) == Path.Combine(top, "{games}", "profile"));

            Save(older, "old", day);
            using (var p = App("old", b))
                Check("profile: saves only in the older one: still the install's own, and they are pointed out", p.Profile == own && p.ProfilesWithSaves() is [var one] && one == (older, day, 1) && p.Accounts().Count == 0);
            Save(own, "own", day.AddDays(1));
            using (var p = App("both", b))
            {
                Check("profile: saves in both: the install's own is used, both listed with their dates", p.Profile == own && p.ProfilesWithSaves() is [var x, var y] && x == (own, day.AddDays(1), 1) && y == (older, day, 1));
                Check("profile: Play starts the program with it", LongshotInstall.StartInfo(LongshotInstall.Program(b)!, p.Profile).ArgumentList.SequenceEqual(new[] { "--profile", own }));
                Check("profile: the saves shown are its own", p.Accounts() is [var acc] && acc.StartsWith(own, StringComparison.Ordinal));
                var slot = Path.Combine(p.Accounts()[0], "slot_00");
                var saved = LongshotSaves.Backup(p.BackupRoot, slot, "manual");
                void Refused(string what, string profile, string held)
                {
                    using var game = new FileStream(Path.Combine(held, ".longshot.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                    int had = LongshotSaves.Backups(p.BackupRoot).Count;
                    bool no = false;
                    try { LongshotSaves.Restore(p.BackupRoot, saved, Path.Combine(held, "saves", "save", "00000000000000000000000000000a01", "slot_00"), profile); } catch (IOException) { no = true; }
                    Check(what, no && Text(held) == (held == own ? "own" : "old") && LongshotSaves.Backups(p.BackupRoot).Count == had);
                }
                using (new FileStream(Path.Combine(own, ".longshot.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    Check("lock: the game plays the install's own profile: running, and its saves can't be changed", LongshotLocks.Running(p.Profile) && p.Busy() != null);
                using (new FileStream(Path.Combine(older, ".longshot.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    Check("lock: another profile's game doesn't stop this one", !LongshotLocks.Running(p.Profile) && p.Busy() == null);
                Refused("lock: restore refused while its profile is played", p.Profile, own);
                Refused("lock: restore refused by the save's own profile, whatever profile is said to be in use", own, older);

                p.PickProfile(older);
                Check("pick: the older one, with its saves", p.Profile == older && p.PickedProfile == older && p.Accounts() is [var o] && o.StartsWith(older, StringComparison.Ordinal));
                Check("pick: both are still listed, the one in use first", p.ProfilesWithSaves() is [var f, var g] && f.Profile == older && g.Profile == own);
                p.SaveSettings(x => x.InstallFolder = Install("another", true));
                Check("pick: not carried over to another install", p.PickedProfile == null && p.Profile == Path.Combine(top, "another", "profile"));
                p.SaveSettings(x => x.InstallFolder = b);
                Check("pick: kept for the install it was made for", p.Profile == older);
                p.PickProfile(null);
                Check("pick: automatic again", p.PickedProfile == null && p.Profile == own);
                Check("profiles to choose from: both", p.Profiles().Count(x => x == own || x == older) == 2);
            }
            // which place a backup is from, and what the Restore question says
            using (var p = App("from", b))
            {
                string Slot(string profile) => Path.Combine(profile, "saves", "save", "00000000000000000000000000000a01", "slot_00");
                LongshotSaves.Backup(p.BackupRoot, Slot(own), "manual");
                LongshotSaves.Backup(p.BackupRoot, Slot(older), "manual");
                var made = LongshotSaves.Backups(p.BackupRoot);
                Check("backups: each names the profile it came from", made.Count == 2 && made.Single(x => x.From == own).Time == day.AddDays(1).ToLocalTime() && made.Single(x => x.From == older).Time == day.ToLocalTime());
                var question = UI.LongshotViews.Ls.RestoreQuestion(made.Single(x => x.From == older), own, new LongshotSlot("slot_03", "", day.AddDays(1), 1), "slot_03");
                Check("restore question: from which place, slot and date, over which, backed up first", question.Contains($"Slot 1, saved {day.ToLocalTime():g}, from {UI.Ui.ShortPath(older)}")
                    && question.Contains($"Slot 4 of {UI.Ui.ShortPath(own)}, which has a save from {day.AddDays(1).ToLocalTime():g}") && question.Contains("backed up first"));
                Check("restore question: into an empty slot", UI.LongshotViews.Ls.RestoreQuestion(made[0], own, null, "slot_05") is var empty && empty.Contains($"Slot 6 of {UI.Ui.ShortPath(own)}, which is empty") && !empty.Contains("backed up first"));
                // (1.2.1's backups have no note; one that can't be read is the same)
                foreach (var (what, note) in new[] { ("1.2.1's", null), ("an unreadable note's", "{") })
                {
                    foreach (var f in Directory.GetFiles(p.BackupRoot, "from.json", SearchOption.AllDirectories)) if (note == null) File.Delete(f); else File.WriteAllText(f, note);
                    if (note != null) File.WriteAllText(Path.Combine(Directory.GetDirectories(p.BackupRoot)[0], "from.json"), note);
                    Check($"backups: {what} say the place isn't recorded", LongshotSaves.Backups(p.BackupRoot) is { Count: 2 } old && old.All(x => x.From == null && UI.LongshotViews.Ls.Place(x) == "place not recorded")
                        && UI.LongshotViews.Ls.RestoreQuestion(LongshotSaves.Backups(p.BackupRoot)[0], own, null, "slot_00").Contains("place not recorded"));
                }
                LongshotSaves.Restore(p.BackupRoot, made.Single(x => x.From == older).Folder, Slot(own), own);
                Check("backups: the one made before a restore names its place too", LongshotSaves.Backups(p.BackupRoot).Any(x => x.Label == "Before restore" && x.From == own) && Text(own) == "old");
                Save(own, "own", day.AddDays(1));
            }
            // 0, 1, 6, 7 and 50 slots, alone and with Master Quest's 50: numbered as the game does, and each written in its own folder
            foreach (var (n, mq) in new[] { (0, 0), (1, 0), (6, 0), (7, 0), (50, 0), (0, 50), (50, 50) })
            {
                var profile = Path.Combine(top, $"slots-{n}-{mq}"); var root = profile + "-backups";
                var account = Path.Combine(profile, "saves", "save", "a"); Directory.CreateDirectory(account);
                string Folder(int i, bool q) => $"slot_{(i <= 6 ? i - 1 + (q ? 6 : 0) : 12 + 2 * (i - 7) + (q ? 1 : 0)):00}";
                void Fill(string slot, string text) { var d = Path.Combine(account, slot); Directory.CreateDirectory(d); File.WriteAllText(Path.Combine(d, "progress.sav"), text); }
                Dictionary<string, string> Now() => Directory.GetDirectories(account).ToDictionary(d => Path.GetFileName(d), d => File.ReadAllText(Path.Combine(d, "progress.sav")));
                var want = Enumerable.Range(1, n).Select(i => (slot: Folder(i, false), label: $"Slot {i}")).Concat(Enumerable.Range(1, mq).Select(i => (slot: Folder(i, true), label: $"Master Quest slot {i}"))).ToList();
                foreach (var (slot, label) in want) Fill(slot, label);
                var shown = LongshotSaves.Shown(account);
                var all = Enumerable.Range(1, Math.Max(6, n)).Select(i => $"Slot {i}").Concat(Enumerable.Range(1, mq).Select(i => $"Master Quest slot {i}"));
                bool listed = shown.Select(LongshotSlot.LabelOf).SequenceEqual(all) && want.All(w => LongshotSlot.LabelOf(w.slot) == w.label);
                // each save put into every place offered for it: only that folder changes, and what was there is in a new backup
                bool right = true; int tried = 0;
                foreach (var (slot, label) in want.Where((_, i) => i == 0 || i == want.Count - 1 || i == 6))
                    foreach (var to in LongshotSaves.Targets(account, slot).Where(t => t != slot))
                    {
                        var was = Now(); tried++;
                        if (tried % 2 == 0) LongshotSaves.Copy(root, Path.Combine(account, slot), account, to, profile);
                        else LongshotSaves.Restore(root, LongshotSaves.Backup(root, Path.Combine(account, slot), "manual"), Path.Combine(account, to), profile);
                        var now = Now();
                        right &= now[to] == label && now.All(x => x.Key == to || was.TryGetValue(x.Key, out var old) && old == x.Value) && now.Count == was.Count + (was.ContainsKey(to) ? 0 : 1)
                            && LongshotSlot.MasterQuest(to) == LongshotSlot.MasterQuest(slot)
                            && (!was.TryGetValue(to, out var gone) || LongshotSaves.Backups(root).Any(b => b.Slot == to && b.Label == "Before restore" && File.ReadAllText(Path.Combine(b.Folder, "progress.sav")) == gone));
                        if (was.TryGetValue(to, out var back)) Fill(to, back); else Directory.Delete(Path.Combine(account, to), true);
                        if (Directory.Exists(root)) Directory.Delete(root, true);
                    }
                Check($"slots: {n} and {mq} of Master Quest listed by the game's numbers", listed);
                Check($"slots: {n} and {mq} of Master Quest, each written only where it was meant to go ({tried} tries)", right && (want.Count == 0 || tried > 0));
            }
            // the window: never larger than what the screen has free, its smallest size included
            {
                var F = SlateCompanion.MainWindow.FitSize;
                Check("window: its usual size where there's room", F(1920, 1000, 1400, 900) == (1400, 900, 900, 600));
                Check("window: fits a 1366x768 laptop, a Steam Deck, a TV at 265% and Windows at 200%", F(1366, 700, 1400, 900) == (1366, 700, 900, 600) && F(1280, 760, 1400, 900) == (1280, 760, 900, 600)
                    && F(1449.06, 775.1, 1400, 900) == (1400, 775, 900, 600) && F(960, 480, 1400, 900) == (960, 480, 900, 480));
            }
            // more than the game's six slots (Longshot's own save slots mod: 50, in folders shared with Master Quest's)
            {
                var account = Path.Combine(top, "many", "save", "a");
                foreach (var n in new[] { 0, 7, 12, 14, 13 }) { var d = Path.Combine(account, $"slot_{n:00}"); Directory.CreateDirectory(d); File.WriteAllText(Path.Combine(d, "progress.sav"), n.ToString()); }
                string Labels(IEnumerable<string> names) => string.Join(", ", names.Select(LongshotSlot.LabelOf));
                Check("slots: all that hold a save are listed, by the game's numbers", Labels(LongshotSaves.Shown(account)) == "Slot 1, Slot 2, Slot 3, Slot 4, Slot 5, Slot 6, Slot 7, Slot 8, Master Quest slot 2, Master Quest slot 7");
                Check("slots: a save goes only into a slot of its own quest", Labels(LongshotSaves.Targets(account, "slot_12")) == "Slot 1, Slot 2, Slot 3, Slot 4, Slot 5, Slot 6, Slot 7, Slot 8"
                    && Labels(LongshotSaves.Targets(account, "slot_07")) == string.Join(", ", Enumerable.Range(1, 7).Select(n => "Master Quest slot " + n)));
            }
            Check("nothing was moved, merged or written over", Text(own) == "own" && Text(older) == "old");

            // 1.2.1's settings: one pick for every install
            var app = Path.Combine(top, "app upgrade");
            Directory.CreateDirectory(Path.Combine(app, "longshot"));
            var settings = Path.Combine(app, "longshot", "settings.json");
            File.WriteAllText(settings, JsonSerializer.Serialize(new { installFolder = b, profile = older, extraProfiles = Array.Empty<string>(), selectedAccount = "x", hideDone = true }));
            for (int start = 1; start <= 2; start++)
                using (var p = new LongshotProgress(app)) Check($"upgrade from 1.2.1: a picked profile stays picked (start {start})", p.Profile == older && p.PickedProfile == older && p.Settings.HideDone);
            using (var p = new LongshotProgress(app)) { p.SaveSettings(x => x.InstallFolder = a); p.SaveSettings(x => x.InstallFolder = Path.Combine(top, "another")); Check("upgrade from 1.2.1: and only for its install", p.PickedProfile == null); }
            File.WriteAllText(settings, JsonSerializer.Serialize(new { profile = older }));
            using (var p = new LongshotProgress(app)) { bool kept = p.PickedProfile == older; p.SaveSettings(x => x.InstallFolder = b); Check("upgrade from 1.2.1: picked with no copy chosen: stays picked for the one chosen next", kept && p.PickedProfile == older); p.SaveSettings(x => x.InstallFolder = Path.Combine(top, "another")); Check("upgrade from 1.2.1: and for no other", p.PickedProfile == null); }
            if (!OperatingSystem.IsWindows() && Environment.UserName != "root")
            {
                File.WriteAllText(settings, JsonSerializer.Serialize(new { installFolder = b, profile = older }));
                var dir = Path.GetDirectoryName(settings)!;
                File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserExecute);
                try { using var p = new LongshotProgress(app); Check("upgrade from 1.2.1: settings that can't be written: it starts, with the pick", p.PickedProfile == older); }
                catch (Exception e) { Check("upgrade from 1.2.1: settings that can't be written: it starts, with the pick (" + e.GetType().Name + ")", false); }
                finally { File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); }
            }
            File.WriteAllText(settings, JsonSerializer.Serialize(new { installFolder = b, profile = (string?)null }));
            using (var p = new LongshotProgress(app)) Check("upgrade from 1.2.1: nothing picked: the install's own now", p.PickedProfile == null && p.Profile == own);

            if (!OperatingSystem.IsWindows())
            {
                // /home a link to /var/home: the same folders by another way
                var link = Path.Combine(work, "link");
                Directory.CreateSymbolicLink(link, "choice with spaces");
                Check("links: the same folder by another way", LongshotInstall.SamePath(Path.Combine(link, "lib 4.3", "profile"), own) && !LongshotInstall.SamePath(link, own));
                var shared = Path.Combine(top, "shared"); Directory.CreateDirectory(shared); File.WriteAllText(Path.Combine(shared, "profile.json"), "{}");
                Directory.CreateSymbolicLink(Path.Combine(shared, "saves"), Path.Combine(own, "saves"));
                using (var q = App("shared", b))
                {
                    q.SaveSettings(x => x.ExtraProfiles.Add(shared));
                    using (new FileStream(Path.Combine(shared, ".longshot.lock"), FileMode.Create, FileAccess.ReadWrite, FileShare.None))
                        Check("links: a game playing another profile whose saves folder leads here: these saves are busy", q.Profile == own && q.Busy() != null);
                    q.PickProfile(shared);
                    Check("links: two profiles with one saves folder aren't two places", q.ProfilesWithSaves().Count(x => x.Profile == own || x.Profile == shared) == 1);
                }
                using var p = App("link", b);
                p.PickProfile(older);
                p.SaveSettings(x => x.InstallFolder = Path.Combine(link, "lib 4.3"));
                Check("links: a pick found for the same install", p.Profile == older);
            }
        }
        finally { LongshotInstall.TestFolders = before; }
    }

    static void RealProfile(string copy, string work, Action<string, bool> check)
    {
        copy = Path.GetFullPath(copy);
        if (LongshotInstall.OldProfiles().Any(d => LongshotInstall.SamePath(d, copy)) || copy.Contains(Path.DirectorySeparatorChar + ".config" + Path.DirectorySeparatorChar + "Longshot", StringComparison.Ordinal))
        {
            check("refuses the real profile: give a copy of it", false);
            return;
        }
        var root = LongshotInstall.SaveRoot(copy, null);
        var accounts = LongshotSaves.Accounts(root);
        check($"copy: {accounts.Count} save id(s)", accounts.Count > 0);
        if (accounts.Count == 0) return;
        var slots = LongshotSaves.Slots(accounts[0]);
        check($"copy: {slots.Count} slot(s)", slots.Count > 0);
        check("copy: not busy (no Longshot holds it)", LongshotLocks.Busy(copy) == null);
        if (slots.Count == 0) return;
        var backups = Path.Combine(work, "real-backups");
        var b = LongshotSaves.Backup(backups, slots[0].Folder, "manual");
        check("copy: backup same as the slot", SameFiles(slots[0].Folder, b));
        var target = Path.Combine(accounts[0], slots.Count < 6 ? LongshotSaves.SlotNames.First(n => slots.All(s => s.Name != n)) : slots[^1].Name);
        LongshotSaves.Restore(backups, b, target);
        check($"copy: restored into {Path.GetFileName(target)}", SameFiles(b, target));
    }

    static bool SameFiles(string a, string b)
    {
        var fa = Directory.GetFiles(a).Select(Path.GetFileName).Order().ToList();
        var fb = Directory.GetFiles(b).Select(Path.GetFileName).Order().ToList();
        return fa.SequenceEqual(fb) && fa.All(f => File.ReadAllBytes(Path.Combine(a, f!)).SequenceEqual(File.ReadAllBytes(Path.Combine(b, f!))));
    }

    /// <summary>
    /// A stand-in install (recomplauncher.json and a script for Longshot: "mod settings" answers like it, Play exits with
    /// the code in its exitcode file and writes its arguments to args.txt) and a profile with made-up saves.
    /// <paramref name="standalone"/>: as a version of a portable Longshot Launcher's instead of Recomp Launcher's.
    /// </summary>
    public static (string install, string profile) MakeFake(string folder, bool standalone = false)
    {
        var data = Path.Combine(folder, "Longshot Launcher", "Longshot", "data");
        var install = standalone ? Path.Combine(data, "versions", "0123456789abcdef") : Path.Combine(folder, "Recomp Library", "longshot");
        var profile = standalone ? Path.Combine(data, "profiles", "p-12345678") : Path.Combine(folder, "config", "Longshot");
        Directory.CreateDirectory(Path.Combine(install, "builds", "default"));
        if (standalone)
        {
            Directory.CreateDirectory(Path.Combine(data, "profiles", "default"));
            File.WriteAllText(Path.Combine(folder, "Longshot Launcher", "LongshotLauncher-v2.2.0-windows-x64.exe"), "");
            File.WriteAllText(Path.Combine(data, "..", ".portable"), "");
            File.WriteAllText(Path.Combine(data, "launcher-settings.json"), "{\"format\":2,\"currentProfile\":\"p-12345678\"}");
            File.WriteAllText(Path.Combine(data, "library.json"), "{\"format\":1,\"default\":\"first\"}");
            File.WriteAllText(Path.Combine(data, "profiles", "default", "profile.json"), "{\"v\":1,\"name\":\"Default\"}");
            File.WriteAllText(Path.Combine(install, "version.json"), "{\"format\":1,\"id\":\"first\",\"version\":\"v4.2.0\",\"build\":\"default\"}");
            File.WriteAllText(Path.Combine(install, "longshot_release.json"), "{\"v\":1,\"version\":\"v4.2.0\",\"program\":\"Longshot.exe\"}");
            File.WriteAllText(Path.Combine(install, "builds", "default", "longshot_build.json"), "{\"format\":1,\"builder\":\"v4.2.0\"}");
            File.WriteAllText(Path.Combine(install, "builds", "default", "longshot_version.txt"), "version=v4.2.0\n");
        }
        else File.WriteAllText(Path.Combine(install, "recomplauncher.json"), JsonSerializer.Serialize(new
        {
            format = 1, name = "Longshot",
            start = new { program = new[] { "Longshot.exe", "Longshot" }, args = new[] { "--profile", "{config}/Longshot" } },
            folders = new { saves = new object[] { new { path = "{config}/Longshot/saves/save", @if = "{config}/Longshot/saves/save" }, new { path = "{local}/longshot/save", @if = "{local}/longshot/save" }, new { path = "{config}/Longshot/saves/save" } } },
        }));
        File.WriteAllText(Path.Combine(install, "exitcode"), "0");
        if (OperatingSystem.IsWindows())
        {
            File.WriteAllText(Path.Combine(install, "Longshot.cmd"), string.Join("\r\n",
                "@echo off",
                "echo %* >> \"%~dp0args.txt\"",
                "if \"%3\"==\"mod\" goto mod",
                "set /p code=<\"%~dp0exitcode\"",
                "exit /b %code%",
                ":mod",
                "if \"%6\"==\"--set\" goto set",
                "if \"%5\"==\"system/hdr\" (echo hdr = 2& echo hdr_paper_white = 203 ^(default^)& echo hdr_contrast = 155) else (echo fullscreen = true& echo resolution = 1 ^(default^))",
                "exit /b 0",
                ":set",
                "if \"%8\"==\"bogus\" (echo mod settings: system/hdr: hdr_contrast ^(a slider^): a number from 50 to 200 1>&2& exit /b 2)",
                "exit /b 0", ""));
        }
        else
        {
            var sh = Path.Combine(install, standalone ? "Longshot.x86_64" : "Longshot");
            File.WriteAllText(sh, string.Join("\n",
                "#!/bin/sh",
                "d=$(dirname \"$0\")",
                "echo \"$@\" >> \"$d/args.txt\"",
                "if [ \"$3\" = mod ] && [ \"$4\" = settings ]; then",
                "  if [ \"$6\" = --set ]; then",
                "    case \"$7\" in *=bogus) echo 'mod settings: system/hdr: hdr_contrast (a slider): a number from 50 to 200' >&2; exit 2;; esac; exit 0; fi",
                "  if [ \"$5\" = system/hdr ]; then printf 'hdr = 2\\nhdr_paper_white = 203 (default)\\nhdr_contrast = 155\\n'; else printf 'fullscreen = true\\nresolution = 1 (default)\\n'; fi",
                "  exit 0",
                "fi",
                "sleep 1",
                "exit $(cat \"$d/exitcode\" 2>/dev/null || echo 0)", ""));
            File.SetUnixFileMode(sh, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute);
        }

        Directory.CreateDirectory(Path.Combine(profile, "settings"));
        File.WriteAllText(Path.Combine(profile, "profile.json"), "{\"v\":1,\"name\":\"Default\"}");
        File.WriteAllText(Path.Combine(profile, "settings", "settings.toml"),
            "# made up for the self-test\n\n[\"system/graphics\"]\nfullscreen = true\nreshade_preset = \"system/reshade-presets:clarity-base\"\n\n[\"system/hdr\"]\nhdr = \"native\"\nhdr_contrast = 155\n");
        foreach (var f in new[] { ".longshot.lock", ".longshot-save-transfer.lock", ".longshot-edit.lock" }) File.WriteAllText(Path.Combine(profile, f), "");
        var rng = new Random(7);
        var ids = new[] { "00000000000000000000000000000a01", "00000000000000000000000000000b02" };
        Directory.CreateDirectory(Path.Combine(profile, "saves", "save-work"));
        foreach (var id in ids)
        {
            var acc = Path.Combine(profile, "saves", "save", id);
            Directory.CreateDirectory(acc);
            File.WriteAllBytes(Path.Combine(acc, "account.sav"), Fake(rng, 64));
            File.WriteAllBytes(Path.Combine(acc, "option.sav"), Fake(rng, 64));
            File.WriteAllText(Path.Combine(profile, "saves", "save-work", id + ".lock"), "");
            foreach (var slot in new[] { "slot_00", "slot_01", "slot_02" })
            {
                var s = Path.Combine(acc, slot);
                Directory.CreateDirectory(s);
                File.WriteAllBytes(Path.Combine(s, "progress.sav"), Fake(rng, 4096));
                File.WriteAllBytes(Path.Combine(s, "caption.sav"), Fake(rng, 1024));
            }
        }
        return (install, profile);
    }

    /// <summary>A made-up file: the saves' header shape (magic, size) and random bytes. Nothing of a real save.</summary>
    static byte[] Fake(Random rng, int size)
    {
        var b = new byte[size];
        rng.NextBytes(b);
        byte[] head = [0x04, 0x03, 0x02, 0x01, 0xeb, 0x80, 0x2d, 0x00];
        head.CopyTo(b, 0);
        BitConverter.GetBytes(size - 0x30).CopyTo(b, 8);
        return b;
    }

    /// <summary>
    /// --longshot-fake &lt;folder&gt; [standalone]: the stand-in made and set as this data folder's Longshot (install and
    /// profile). "standalone": a portable Longshot Launcher's, set the way a player would, by choosing the launcher's folder.
    /// </summary>
    public static int Fake(string[] args)
    {
        bool standalone = args.Length > 2 && args[2] == "standalone";
        var (install, profile) = MakeFake(Path.GetFullPath(args[1]), standalone);
        if (standalone) install = LongshotInstall.InstallFor(Path.Combine(Path.GetFullPath(args[1]), "Longshot Launcher")) ?? throw new DirectoryNotFoundException("The stand-in launcher's version wasn't found.");
        var store = new Store();
        using var p = new LongshotProgress(store.Folder);
        p.SaveSettings(x => x.InstallFolder = install);
        if (!standalone) p.PickProfile(profile);
        var st = store.LoadSettings();
        st.Games = [.. (st.Games ?? []).Append("longshot").Distinct()];
        store.SaveSettings(st);
        Console.WriteLine(install);
        Console.WriteLine(profile);
        return 0;
    }
}
