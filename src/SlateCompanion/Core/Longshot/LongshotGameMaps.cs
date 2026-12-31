using System.Text.Json;
using System.Text.Json.Serialization;
using SlateCompanion.Totk;

namespace SlateCompanion.Longshot;

/// <summary>
/// The game's own maps, made on the player's PC from their own copy of Longshot (Ocarina of Time's remake): its
/// launcher keeps an index of the player's .nup, and the files are read in place (nothing is shipped, nothing in the
/// game folder is changed). Written to {data}/longshot/game/: each area's map for young and adult Link and each
/// dungeon floor (maps/), the world map and the paper the area maps sit on, the map's own icons (icons/), and
/// game-maps.json: where the game places what (gold Skulltulas, heart pieces, chests, gossip stones, poes, scrubs,
/// entrances...), worked out from its stages and the map's own camera, so pins sit where the game puts things.
/// </summary>
public sealed class LongshotGameMaps
{
    public const int Version = 5;

    // ------------------------------------------------------------------ what is written

    public sealed class Image
    {
        public string File { get; set; } = "";
        public int W { get; set; }
        public int H { get; set; }
        /// <summary>Where the land is on it (left, top, right, bottom, 0-1), to place what the game doesn't.</summary>
        public double[] Land { get; set; } = [0, 0, 1, 1];
        /// <summary>The land as a grid of MaskW cells across (row by row, a bit each, base64), to keep pins on it.</summary>
        public string? Mask { get; set; }
        public int MaskW { get; set; }
        public int MaskH { get; set; }

        bool[]? bits;
        /// <summary>Whether a spot (0-1 across and down) is on the land (true where there's no mask).</summary>
        public bool OnLand(double x, double y)
        {
            if (Mask == null || MaskW <= 0) return true;
            bits ??= Unpack(Mask, MaskW * MaskH);
            int cx = (int)(x * MaskW), cy = (int)(y * MaskH);
            return cx >= 0 && cy >= 0 && cx < MaskW && cy < MaskH && bits[cy * MaskW + cx];
        }

        /// <summary>The nearest spot on the land (the middle of its cell), or the spot itself if it's on it.</summary>
        public (double x, double y) Nearest(double x, double y)
        {
            if (OnLand(x, y)) return (x, y);
            double best = double.MaxValue; (double, double) at = (x, y);
            for (int cy = 0; cy < MaskH; cy++)
                for (int cx = 0; cx < MaskW; cx++)
                {
                    if (!bits![cy * MaskW + cx]) continue;
                    double px = (cx + 0.5) / MaskW, py = (cy + 0.5) / MaskH, d = (px - x) * (px - x) * W * W + (py - y) * (py - y) * H * H;
                    if (d < best) { best = d; at = (px, py); }
                }
            return at;
        }

        static bool[] Unpack(string b64, int n)
        {
            var b = Convert.FromBase64String(b64);
            var r = new bool[n];
            for (int i = 0; i < n && i / 8 < b.Length; i++) r[i] = (b[i / 8] >> (i % 8) & 1) != 0;
            return r;
        }
    }

    public sealed class Marker
    {
        public string K { get; set; } = "";        // gs, poh, hc, poe, scrub, gossip, chest, gf, bean, cow, frog, warp, entrance, facility
        public string A { get; set; } = "";        // the game's actor
        public double X { get; set; }              // 0-1 across the map's picture
        public double Y { get; set; }
        public double Wy { get; set; }             // height in the world
        public int Icon { get; set; } = -1;        // entrances' and facilities' icon type
        public string? To { get; set; }            // an entrance: the sheet it leads to
        public string? Flag { get; set; }          // a facility: the flag that opens it (names what it is)
        public string? H { get; set; }             // the placement's id in the stage (stays the same: ticks use it)
        public string? It { get; set; }            // what's in it: a chest's contents, a scrub's first ware, a heart piece's flag
        public string? T { get; set; }             // its name in the game's own words (an NPC, a chest's contents)
        public string? N { get; set; }             // the placement's own name in the stage (a gossip stone's, a note's...)
        public bool In { get; set; }               // inside a room (a grotto, a house): moved to the door or hole that leads in
        public string? Ic { get; set; }            // the game's icon for what's in it (an item's, under icons/items/)
    }

    public sealed class Data
    {
        public int Version { get; set; }
        public string Stamp { get; set; } = "";
        /// <summary>Pictures by "sheet/floor/age" (age: child, adult or all).</summary>
        public Dictionary<string, Image> Images { get; set; } = [];
        /// <summary>The game's markers by the same keys.</summary>
        public Dictionary<string, List<Marker>> Markers { get; set; } = [];
        public Image? World { get; set; }
        public string? Paper { get; set; }
        /// <summary>The map's icons by name (MapIconCollectSkullSign_00...), files under icons/.</summary>
        public Dictionary<string, string> Icons { get; set; } = [];
        /// <summary>
        /// Other pictures of a map by the same keys: the water levels of the Water Temple ("Lv1"...), and how places look
        /// later in the story ("01", "State01"...), each at "key~variant" in Images.
        /// </summary>
        public Dictionary<string, List<string>> Variants { get; set; } = [];
    }

    public static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    readonly string outDir;
    Data? data;
    CancellationTokenSource? cts;

    public LongshotGameMaps(string longshotFolder) { outDir = Path.Combine(longshotFolder, "game"); }

    public string Folder => outDir;
    public string State { get; private set; } = "none";      // none | building | ready | error
    public double Progress { get; private set; }
    public string Message { get; private set; } = "";
    public event Action? Finished;

    /// <summary>The built maps (null until built for this copy of the game).</summary>
    public Data? Loaded => data;

    // A per-install, in-memory lookup. Never write the player's text into the map cache.
    readonly Lock nameLock = new();
    string? nameInstall, nameStamp;
    Dictionary<string, string>? names;

    internal string ChineseName(string? install, string value)
    {
        if (install == null || value.Length > 100 || value.Contains('\n')) return value;
        lock (nameLock)
        {
            if (names == null || install != nameInstall)
            {
                nameInstall = install;
                names = [];
                try
                {
                    nameStamp = StampOf(install);
                    using var f = TotkFiles.OpenLongshot(install);
                    if (f == null) return value;
                    string? Pack(string lang) => f.FindVersioned("Mals/" + lang, ".sarc.zs")
                        ?? (f.Exists($"Mals/{lang}.sarc.zs") ? $"Mals/{lang}.sarc.zs" : null);
                    var en = Pack("USen") ?? Pack("EUen");
                    var zh = Pack("CNzh");
                    if (en == null || zh == null) return value;
                    names = MatchNames(GameAssets.Sarc(f.Read(en)), GameAssets.Sarc(f.Read(zh)));
                }
                catch (Exception e) { Log.Warn("Could not read the optional Longshot Chinese text: " + e.Message); }
            }
            return names.GetValueOrDefault(value, value);
        }
    }

    internal void RefreshNames(string? install)
    {
        lock (nameLock)
            if (names != null && (install != nameInstall || StampOf(install) != nameStamp)) names = null;
    }

    internal static Dictionary<string, string> MatchNames(Dictionary<string, byte[]> en, Dictionary<string, byte[]> zh)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var ambiguous = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in new[] { "ActorMsg/PouchContent.msbt", "ActorMsg/Npc.msbt", "LocationMsg/Location.msbt" })
        {
            if (!en.TryGetValue(file, out var a) || !zh.TryGetValue(file, out var b)) continue;
            var translated = GameText.Read(b);
            foreach (var (id, name) in GameText.Read(a))
            {
                if (file.StartsWith("ActorMsg/", StringComparison.Ordinal) && !id.EndsWith("_Name", StringComparison.Ordinal)) continue;
                if (string.IsNullOrWhiteSpace(name) || name.Contains('\n')) continue;
                if (!translated.TryGetValue(id, out var text) || string.IsNullOrWhiteSpace(text) || text.Contains('\n')
                    || (result.TryGetValue(name, out var prev) && prev != text)) ambiguous.Add(name);
                else result[name] = text;
            }
        }
        foreach (var key in ambiguous) result.Remove(key);
        return result;
    }

    /// <summary>What the maps were built from: the index of the player's .nup (it changes when the game updates).</summary>
    public static string? StampOf(string? install)
    {
        var idx = TotkFiles.FindLongshotIndex(install);
        if (idx == null) return null;
        var fi = new FileInfo(idx);
        return $"{Version}:{fi.Length}:{fi.LastWriteTimeUtc.Ticks}";
    }

    /// <summary>Loads what was built, if it was built from this install as it is now.</summary>
    public bool Load(string? install)
    {
        var stamp = StampOf(install);
        var file = Path.Combine(outDir, "game-maps.json");
        if (stamp == null || !File.Exists(file)) { data = null; State = "none"; return false; }
        try
        {
            var d = JsonSerializer.Deserialize<Data>(File.ReadAllText(file), Json);
            if (d == null || d.Version != Version || d.Stamp != stamp) { data = null; State = "none"; return false; }
            data = d; State = "ready"; return true;
        }
        catch (Exception e) { Log.Warn("Longshot's maps couldn't be read" + ": " + e.Message); data = null; State = "none"; return false; }
    }

    public string PathOf(string file) => Path.Combine(outDir, file);

    /// <summary>Builds in the background (false: already building, or no game files to read).</summary>
    public bool Start(string? install)
    {
        if (State == "building" || TotkFiles.FindLongshotIndex(install) == null) return false;
        cts = new CancellationTokenSource();
        var ct = cts.Token;
        State = "building"; Progress = 0; Message = "Reading the maps from your game…";
        Task.Run(() => RunNow(install!, ct));
        return true;
    }

    public void Cancel() => cts?.Cancel();

    public void RunNow(string install, CancellationToken ct = default)
    {
        State = "building";
        var tmp = outDir + ".building";
        try
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            Directory.CreateDirectory(tmp);
            using var f = TotkFiles.OpenLongshot(install) ?? throw new FileNotFoundException("Longshot's index of your game files wasn't found.");
            var d = Build(f, tmp, (p, m) => { Progress = p; Message = m; }, ct);
            d.Stamp = StampOf(install)!;
            File.WriteAllText(Path.Combine(tmp, "game-maps.json"), JsonSerializer.Serialize(d, Json));
            var old = outDir + ".old";
            if (Directory.Exists(old)) Directory.Delete(old, true);
            if (Directory.Exists(outDir)) Directory.Move(outDir, old);
            Directory.Move(tmp, outDir);
            if (Directory.Exists(old)) Directory.Delete(old, true);
            data = d; State = "ready"; Progress = 1; Message = "";
        }
        catch (OperationCanceledException) { Message = "Cancelled"; State = data != null ? "ready" : "none"; TryDelete(tmp); }
        catch (Exception e)
        {
            Log.Error("Longshot's maps couldn't be made", e);
            Message = e.Message; State = data != null ? "ready" : "error"; TryDelete(tmp);
        }
        Finished?.Invoke();
    }

    static void TryDelete(string d) { try { if (Directory.Exists(d)) Directory.Delete(d, true); } catch { } }

    // ------------------------------------------------------------------ the game's names for Slate Companion's maps

    /// <summary>The map menu's places (LocationName) as Slate Companion's sheets.</summary>
    public static readonly Dictionary<string, string> Sheets = new()
    {
        ["KokiriForest"] = "kokiri-forest", ["LostWood"] = "lost-woods", ["SacredForestMeadow"] = "sacred-forest-meadow",
        ["HyruleField"] = "hyrule-field", ["LonLonRanch"] = "lon-lon-ranch", ["Market"] = "market", ["HyruleCastle"] = "hyrule-castle",
        ["KakarikoVillage"] = "kakariko-village", ["Graveyard"] = "graveyard", ["DeathMountainTrail"] = "death-mountain-trail",
        ["DeathMountainCrater"] = "death-mountain-crater", ["GoronCity"] = "goron-city", ["ZoraRiver"] = "zoras-river",
        ["ZoraDomain"] = "zoras-domain", ["ZoraFountain"] = "zoras-fountain", ["LakeHylia"] = "lake-hylia",
        ["GerudoValley"] = "gerudo-valley", ["GerudoFortress"] = "gerudos-fortress", ["HountedWasteland"] = "haunted-wasteland",
        ["DesertColossus"] = "desert-colossus",
        ["InsideTheDekuTree"] = "inside-the-deku-tree", ["DodongoCavern"] = "dodongos-cavern", ["InsideJabuJabuBelly"] = "inside-jabu-jabus-belly",
        ["ForestTemple"] = "forest-temple", ["FireTemple"] = "fire-temple", ["WaterTemple"] = "water-temple", ["ShadowTemple"] = "shadow-temple",
        ["SpiritTemple"] = "spirit-temple", ["BottomOfTheWell"] = "bottom-of-the-well", ["IceCavern"] = "ice-cavern",
    };

    /// <summary>Where an entrance leads (its Location) as a sheet: the map menu's places and a few more.</summary>
    public static string? SheetOf(string? location) => location switch
    {
        null => null,
        "GanonCastle" or "InsideGanonCastle" => "ganons-castle",
        "GerudoTrainingGround" => "gerudo-training-ground",
        "TempleOfTime" => "temple-of-time",
        _ => Sheets.GetValueOrDefault(location),
    };

    /// <summary>A facility's map icon (its MapIconAnchorType), named from the flag that opens each.</summary>
    public static string? FacilityIcon(int type) => type switch
    {
        1 => "MapIconShopMask_00", 3 => "MapIconTraining_00", 4 => "MapIconShopBombchu_00", 5 => "MapIconMiniGameDampe_01",
        6 => "MapIconMiniGameFrog_00", 7 => "MapIconMiniGameArchery_00", 8 => "MapIconMiniGameCocco_00", 9 => "MapIconMiniGameEpona_00",
        11 => "MapIconGreatFairy_00", 13 => "MapIconKokiriShop_00", 14 => "MapIconGoronShop_00", 15 => "MapIconZolaShop_00",
        16 or 17 => "MapIconShopMedicine_00", 18 or 19 => "MapIconShopGeneral_00", 20 or 21 => "MapIconMiniGameTarget_00",
        22 => "MapIconMiniGameBowling_00", 23 => "MapIconShopTreasure_00", 24 => "MapIconSign_00", 26 => "MapIconMiniGameDampe_00",
        27 => "MapIconMiniGameDiving_00", 28 => "MapIconMiniGameFishing_00", 29 => "MapIconObaba_00", 31 => "MapIconSkullKid_00",
        32 => "MapIconRunningRace_00", 33 => "MapIconSurfaceFair_00", 34 => "MapIconMagicBean_00", 35 => "MapIconCarpenter_00",
        36 => "MapIconCarpenter_01", 37 => "MapIconCarpenter_02", 38 => "MapIconCarpenter_03",
        _ => null,
    };

    /// <summary>The kind of marker a placed actor is (null: not one shown).</summary>
    public static string? KindOf(string actor) => actor switch
    {
        "Enemy_Skulltula_Gold" => "gs",
        "HeartPieceAnchor" or "Obj_Heart_Piece" or "Obj_GerudoValley_Heart_Piece" => "poh",
        "Obj_Heart_Container" => "hc",
        "Enemy_Poe_Big" => "poe",
        "Enemy_Scrub_Business" => "scrub",
        "AreaBgmOverrideActor_BgmGreatFairyFountain" => "gf",
        // soft soil (where beans grow and bugs dig up gold Skulltulas)
        "Obj_SmallFarm_A_01" or "Obj_SmallFarm_A_02" or "Obj_Plant_MagicBeanBud_A_01" => "bean",
        "MapIconEntranceAnchor" => "entrance",
        "LookAttentionActor_HidingHoleEntrance" => "grotto",
        "MapIconFacilityAnchor" => "facility",
        "Obj_RupeeToken_Silver" => "silver",
        "Obj_ScarecrowMarker_B_00" => "scarecrow",
        "Obj_Bottle_Letter" or "Obj_Ocarina_Time_A_01" => "item",
        _ when System.Text.RegularExpressions.Regex.IsMatch(actor, @"^[A-Za-z]+_Note_\d+$") => "ft",
        _ when actor.StartsWith("Npc_", StringComparison.Ordinal) && !actor.StartsWith("Npc_Invisible_", StringComparison.Ordinal) => "npc",
        _ when actor.StartsWith("Item_", StringComparison.Ordinal) => "item",
        _ when actor.StartsWith("Obj_GossipStone_", StringComparison.Ordinal) => "gossip",
        _ when actor.StartsWith("Obj_TBox_", StringComparison.Ordinal) => "chest",
        _ when actor.StartsWith("Animal_Cow", StringComparison.Ordinal) => "cow",
        _ when actor.StartsWith("Animal_Frog_", StringComparison.Ordinal) => "frog",
        _ when actor.StartsWith("Obj_", StringComparison.Ordinal) && actor.Contains("_WarpPoint_", StringComparison.Ordinal) => "warp",
        _ => null,
    };

    /// <summary>The map's icons copied out (the menu's own, from its layout textures).</summary>
    public static readonly string[] IconNames =
    [
        "MapIconCollectSkullSign_00", "MapIconCollectSkullSignCheck_00", "MapIconCollectHeartPiece_00", "MapIconCollectHeartPieceCheck_00",
        "MapIconMagicBean_00", "MapIconGreatFairy_00", "MapIconTreasure_00", "MapIconTreasure_01", "MapIconDoor_01", "MapIconDoor_02",
        "MapIconBoss_01", "MapIconMiniGameFrog_00", "MapIconSign_00", "MapIconPlayer_00", "MapIconShopGeneral_00", "MapIconKokiriShop_00",
        "MapIconGoronShop_00", "MapIconZolaShop_00", "MapIconShopBombchu_00", "MapIconShopMask_00", "MapIconShopMedicine_00",
        "MapIconShopTreasure_00", "MapIconMiniGameArchery_00", "MapIconMiniGameBowling_00", "MapIconMiniGameCocco_00", "MapIconMiniGameDampe_00",
        "MapIconMiniGameDiving_00", "MapIconMiniGameEpona_00", "MapIconMiniGameFishing_00", "MapIconMiniGameTarget_00", "MapIconRunningRace_00",
        "MapIconObaba_00", "MapIconCarpenter_00", "MapIconCarpenter_01", "MapIconCarpenter_02", "MapIconCarpenter_03", "MapIconRuto_00",
        "MapIconSkullKid_00", "MapIconTraining_00", "MapIconGhostShop_00", "MapIconMiniGameDampe_01", "MapIconSurfaceFair_00",
        "MapIconTreasure_02", "MapIconTreasure_03", "MapIconCollectSkullSign_01", "MapIconSmallKey_00", "MapIconBossKey_00", "MapIconCompass_00",
        "MapIconDungeonMap_00", "MapIconGossipStone_00", "MapIconCow_00", "MapIconFairyThought_00", "MapIconFairy_00", "MapIconNpc_00",
        // the pause menu's songs (OcarinaMelodyIcon_00..12) and spiritual stones and medallions (DataFileImportantIcon_00..08)
        .. Enumerable.Range(0, 13).Select(i => $"OcarinaMelodyIcon_{i:00}"), .. Enumerable.Range(0, 9).Select(i => $"DataFileImportantIcon_{i:00}"),
    ];

    // ------------------------------------------------------------------ building

    sealed record Place(string Location, string Sheet, bool Dungeon, string[] Textures, string[] Bancs, double Cx, double Cz, double Height,
        (double x, double z, double h)? AdultCam = null)
    {
        public string[] Alternatives { get; init; } = [];
    }

    public static Data Build(TotkFiles f, string dir, Action<double, string>? progress = null, CancellationToken ct = default)
    {
        var d = new Data { Version = Version };
        Directory.CreateDirectory(Path.Combine(dir, "maps"));
        Directory.CreateDirectory(Path.Combine(dir, "icons"));

        var menu = Byml.List(Byml.Get(Byml.Parse(f.Read("Game/MapMenuInfo/MapMenuInfo.game__ui__MapMenuInfo.bgyml")), "MapMenuParamArray"));
        var cams = Byml.List(Byml.Get(Byml.Parse(f.Read("Game/MapCaptureInfo/MapCaptureInfo.game__MapCaptureInfo.bgyml")), "MapCaptureParamArray"));
        var places = new List<Place>();
        // a picture's own camera, where a place of the menu has it as its first (Hyrule Castle's adult map is Ganon's Castle's)
        var camOf = new Dictionary<string, (double x, double z, double h)>(StringComparer.Ordinal);
        for (int i = 0; i < menu.Count && i < cams.Count; i++)
            if (Byml.List(Byml.Get(menu[i], "TextureName")).FirstOrDefault() is string t0 && t0.Length > 0 && Byml.Get(cams[i], "CameraPos") is { } c0 && Byml.Num(Byml.Get(cams[i], "Height")) is > 0 and var h0)
                camOf.TryAdd(t0, (Byml.Num(Byml.Get(c0, "X")), Byml.Num(Byml.Get(c0, "Z")), h0));
        // the menu's places and the map captures' cameras are in the same order
        for (int i = 0; i < menu.Count && i < cams.Count; i++)
        {
            var loc = Byml.Str(menu[i], "LocationName");
            if (loc == null || !Sheets.TryGetValue(loc, out var sheet)) continue;
            var cam = Byml.Get(cams[i], "CameraPos");
            double h = Byml.Num(Byml.Get(cams[i], "Height"));
            if (cam == null || h <= 0) continue;
            var tex = Byml.List(Byml.Get(menu[i], "TextureName")).Select(o => o as string ?? "").ToArray();
            var banc = Byml.List(Byml.Get(menu[i], "BancName")).Select(o => o as string ?? "").Where(s => s.Length > 0).Distinct().ToArray();
            bool dungeon = Byml.Get(cams[i], "IsDungeon") is true;
            places.Add(new Place(loc, sheet, dungeon, tex, banc, Byml.Num(Byml.Get(cam, "X")), Byml.Num(Byml.Get(cam, "Z")), h,
                !dungeon && tex.Length > 1 && tex[1] != tex[0] && camOf.TryGetValue(tex[1], out var c1) && camOf.GetValueOrDefault(tex[0]) != c1 ? c1 : null)
            { Alternatives = Byml.List(Byml.Get(menu[i], "ChangeBancInfo")).Select(o => Byml.Str(o, "BancName")).OfType<string>().ToArray() });
        }
        if (places.Count == 0) throw new InvalidDataException("The game's map list wasn't found in its files.");

        var all = f.List("UI/CustomTex/Map/").ToHashSet(StringComparer.Ordinal);
        var bancs = f.List("Banc/").Where(p => p.EndsWith(".bcett.byml.zs", StringComparison.Ordinal)).ToList();
        var ctx = new Ctx(Names(f), f.List("UI/Tex/Icon/").Where(n => n.EndsWith(".bntx.zs", StringComparison.Ordinal))
            .Select(n => Path.GetFileName(n)[..^".bntx.zs".Length]).ToHashSet(StringComparer.Ordinal));
        int done = 0, total = places.Count + 2;
        void Step(string m) { ct.ThrowIfCancellationRequested(); progress?.Invoke((double)done / total, m); }

        foreach (var p in places)
        {
            Step("Reading the map of " + p.Sheet.Replace('-', ' ') + "…");
            if (!p.Dungeon) Field(f, dir, d, p, all, bancs, ctx);
            else Dungeon(f, dir, d, p, all, bancs, ctx);
            done++;
        }

        // places that share a stage (Lake Hylia and Lon Lon Ranch are in Hyrule Field's): what is off one's land but on
        // another's belongs to that one (the field's grottos and Big Poes near the ranch or the lake)
        foreach (var (key, (banc, _)) in ctx.FieldStage)
        {
            var others = ctx.FieldStage.Where(o => o.Key != key && o.Value.banc == banc).Select(o => o.Value.onLand).ToList();
            if (others.Count > 0 && d.Markers.TryGetValue(key, out var ms))
                ms.RemoveAll(m => m.In && m.H != null && others.Any(o => o.Contains(m.H)));
        }

        Step("Reading the world map and the map's icons…");
        var common = f.List("UI/Layout2Archive/").FirstOrDefault(n => n.StartsWith("UI/Layout2Archive/Common.", StringComparison.Ordinal) && n.EndsWith(".bntx.zs", StringComparison.Ordinal));
        if (common != null)
        {
            var want = new HashSet<string>(IconNames) { "MapTexWorldAll_00", "LocalMapPaper_00" };
            foreach (var t in GameAssets.Textures(f.Read(common)).Where(t => want.Contains(t.Name)))
            {
                ct.ThrowIfCancellationRequested();
                var px = TotkTex.Rgba(t, true);
                if (t.Name == "MapTexWorldAll_00")
                {
                    TotkTex.Save(px, t.Width, t.Height, Path.Combine(dir, "world.webp"), 0, 92);
                    d.World = new Image { File = "world.webp", W = t.Width, H = t.Height, Land = LandOf(px, t.Width, t.Height) };
                }
                else if (t.Name == "LocalMapPaper_00")
                {
                    TotkTex.Save(px, t.Width, t.Height, Path.Combine(dir, "paper.webp"), 1600, 88);
                    d.Paper = "paper.webp";
                }
                else
                {
                    var file = "icons/" + t.Name + ".png";
                    TotkTex.Save(px, t.Width, t.Height, Path.Combine(dir, file), 96);
                    d.Icons[t.Name] = file;
                }
            }
        }
        // the icons of what chests hold (the game's own item icons)
        Directory.CreateDirectory(Path.Combine(dir, "icons", "items"));
        foreach (var name in ctx.UsedIcons.Order(StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var t = GameAssets.Textures(f.Read($"UI/Tex/Icon/{name}.bntx.zs")).FirstOrDefault();
                if (t == null) continue;
                var file = $"icons/items/{name}.png";
                TotkTex.Save(TotkTex.Rgba(t, true), t.Width, t.Height, Path.Combine(dir, file), 72);
                d.Icons["item:" + name] = file;
            }
            catch (Exception e) when (e is not OperationCanceledException) { Log.Warn($"An item icon couldn't be read ({name}): {e.Message}"); }
        }
        done = total;
        progress?.Invoke(1, "");
        return d;
    }

    /// <summary>What the build looks things up in: the game's names for things, and which item icons it has.</summary>
    sealed class Ctx(Dictionary<string, string> names, HashSet<string> icons)
    {
        public readonly HashSet<string> UsedIcons = new(StringComparer.Ordinal);
        /// <summary>Each field map's stage, and the placements on its land (by id): for places that share a stage.</summary>
        public readonly Dictionary<string, (string banc, HashSet<string> onLand)> FieldStage = [];

        /// <summary>The ways the game may name the same thing (a chest's "TBox_Rupee_Red" is the "Obj_Rupee_Red"...).</summary>
        static IEnumerable<string> Candidates(string actor)
        {
            yield return actor;
            var rest = System.Text.RegularExpressions.Regex.Replace(actor, "^(Item_|TBox_|Tbox_|Obj_|Shop_|Weapon_|Armor_)", "");
            var bare = System.Text.RegularExpressions.Regex.Replace(rest, "(Bundle)?(_Small|_Medium|_Large|_\\d+)*$", "");
            foreach (var r in new[] { rest, bare }.Distinct())
                foreach (var pre in new[] { "Item_", "Obj_", "Weapon_", "Armor_", "Armor_Adult_", "Armor_Child_" })
                    yield return pre + r;
        }

        public string? Name(string? actor)
        {
            if (actor == null) return null;
            foreach (var c in Candidates(actor))
                if (names.TryGetValue(c, out var n) && n.Length > 0) return n;
            // an NPC's name is often kept without its age or variant: Npc_Hylia_Talon_Child → Npc_Hylia_Talon
            var parts = actor.Split('_');
            for (int k = parts.Length - 1; k >= 2; k--)
                if (names.TryGetValue(string.Join('_', parts.Take(k)), out var n) && n.Length > 0) return n;
            return null;
        }

        public string? Icon(string? actor)
        {
            if (actor == null) return null;
            foreach (var c in Candidates(actor))
                if (icons.Contains(c)) { UsedIcons.Add(c); return c; }
            return null;
        }
    }

    /// <summary>The game's own names for things (its item and character names, in English), by actor.</summary>
    static Dictionary<string, string> Names(TotkFiles f)
    {
        var r = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            var mals = f.List("Mals/").Where(n => n.EndsWith(".sarc.zs", StringComparison.Ordinal))
                .OrderBy(n => n.Contains("/USen.") ? 0 : n.Contains("/EUen.") ? 1 : 2).FirstOrDefault();
            if (mals == null) return r;
            var files = GameAssets.Sarc(f.Read(mals));
            foreach (var file in new[] { "ActorMsg/PouchContent.msbt", "ActorMsg/Npc.msbt" })
                if (files.TryGetValue(file, out var b))
                    foreach (var (label, text) in GameText.Read(b))
                        if (label.EndsWith("_Name", StringComparison.Ordinal))
                            r[label[..^5]] = System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").Trim();
        }
        catch (Exception e) { Log.Warn("The game's names couldn't be read: " + e.Message); }
        return r;
    }

    static string Key(string sheet, string floor, string age) => $"{sheet}/{floor}/{age}";

    /// <summary>A field's map: young and adult pictures (the menu's _00 state, and later ones) and their markers.</summary>
    static void Field(TotkFiles f, string dir, Data d, Place p, HashSet<string> all, List<string> bancs, Ctx ctx)
    {
        // TextureName and BancName: [young, adult]
        for (int a = 0; a < 2; a++)
        {
            if (a >= p.Textures.Length || p.Textures[a].Length == 0) continue;
            var path = $"UI/CustomTex/Map/Field/{p.Textures[a]}.bntx.zs";
            if (!all.Contains(path)) continue;
            var age = a == 0 ? "child" : "adult";
            var t = GameAssets.Textures(f.Read(path)).FirstOrDefault();
            if (t == null) continue;
            var px = TotkTex.Rgba(t, true);
            var file = $"maps/{p.Sheet}_{age}.webp";
            TotkTex.Save(px, t.Width, t.Height, Path.Combine(dir, file), 0, 92);
            var key = Key(p.Sheet, "main", age);
            var img = WithMask(new Image { File = file, W = t.Width, H = t.Height, Land = LandOf(px, t.Width, t.Height) }, px);
            d.Images[key] = img;
            // the place later in the story (_01: the lake filled again, the domain thawed...)
            if (p.Textures[a].EndsWith("_00", StringComparison.Ordinal))
                for (int st = 1; st <= 3; st++)
                {
                    var later = $"UI/CustomTex/Map/Field/{p.Textures[a][..^3]}_{st:00}.bntx.zs";
                    if (!all.Contains(later) || GameAssets.Textures(f.Read(later)).FirstOrDefault() is not { } lt) continue;
                    var lpx = TotkTex.Rgba(lt, true);
                    var lfile = $"maps/{p.Sheet}_{age}_{st:00}.webp";
                    TotkTex.Save(lpx, lt.Width, lt.Height, Path.Combine(dir, lfile), 0, 90);
                    d.Images[key + "~" + $"{st:00}"] = WithMask(new Image { File = lfile, W = lt.Width, H = lt.Height, Land = LandOf(lpx, lt.Width, lt.Height) }, lpx);
                    (d.Variants.TryGetValue(key, out var vl) ? vl : d.Variants[key] = []).Add($"{st:00}");
                }
            // the stage this age plays in (one banc for both: the same placements)
            var banc = p.Bancs.Length > a ? p.Bancs[a] : p.Bancs.FirstOrDefault();
            if (banc == null) continue;
            var alpha = new byte[t.Width * t.Height];
            for (int i = 0; i < alpha.Length; i++) alpha[i] = px[i * 4 + 3];
            // (Lake Hylia and Lon Lon Ranch have no stage of their own: they are placed in Hyrule Field's)
            if (!bancs.Any(b => b.EndsWith($"/{banc}_Static.bcett.byml.zs", StringComparison.Ordinal))) banc = a == 0 ? "HyruleField_Child" : "HyruleField_Adult";
            var cp = a == 1 && p.AdultCam is { } ac ? p with { Cx = ac.x, Cz = ac.z, Height = ac.h } : p;
            var ms = Markers(f, bancs, banc, cp, t.Width, t.Height, ctx);
            // the stage the place switches to later (Kakariko, Zora's Domain): what only it places, too
            if (a == 1) foreach (var alt in p.Alternatives)
                foreach (var m in Markers(f, bancs, alt, cp, t.Width, t.Height, ctx))
                    if (!ms.Any(o => o.A == m.A && Math.Abs(o.X - m.X) < 0.004 && Math.Abs(o.Y - m.Y) < 0.004)) ms.Add(m);
            // things off the land are in rooms the stage keeps beside the place (grottos, houses, shops): each to the
            // hole or door nearest it, else onto the land nearby (entrances stay: exits sit at the land's edge)
            var doors = ms.Where(m => m.K is "grotto" or "entrance" && OnLand(alpha, t.Width, t.Height, m.X, m.Y)).ToList();
            ctx.FieldStage[key] = (banc, ms.Where(m => m.H != null && OnLand(alpha, t.Width, t.Height, m.X, m.Y)).Select(m => m.H!).ToHashSet(StringComparer.Ordinal));
            foreach (var m in ms)
            {
                if (m.K == "entrance" || OnLand(alpha, t.Width, t.Height, m.X, m.Y)) continue;
                var door = doors.OrderBy(o => Sq((o.X - m.X) * t.Width) + Sq((o.Y - m.Y) * t.Height)).FirstOrDefault();
                if (door != null && Math.Sqrt(Sq((door.X - m.X) * t.Width) + Sq((door.Y - m.Y) * t.Height)) < t.Width * 0.09) (m.X, m.Y) = (door.X, door.Y);
                else (m.X, m.Y) = img.Nearest(m.X, m.Y);
                m.In = true;
            }
            d.Markers[key] = ms;
        }
    }

    static double Sq(double v) => v * v;

    /// <summary>A dungeon's floors: the picture (its shadow under it), its other states (water levels...), and the markers on it.</summary>
    static void Dungeon(TotkFiles f, string dir, Data d, Place p, HashSet<string> all, List<string> bancs, Ctx ctx)
    {
        var root = p.Textures.FirstOrDefault(s => s.Length > 0) ?? p.Location;
        const string pre = "UI/CustomTex/Map/Dungeon/", post = ".bntx.zs";
        var names = all.Where(n => n.StartsWith($"{pre}{root}_", StringComparison.Ordinal) && n.EndsWith(post, StringComparison.Ordinal))
            .Select(n => n[(pre.Length + root.Length + 1)..^post.Length]).ToList();
        var floors = names.Select(n => n.Split('_')[0]).Where(x => x != "All" && !x.StartsWith("State", StringComparison.Ordinal)).Distinct().ToList();
        // the picture shown first: the plain one, else the first state, else the highest water
        string[] order = ["Main", "State00_Main", "Lv3_Main", "Lv3_State00_Main", "Lv2_State00_Main", "Lv1_State00_Main"];
        byte[] Picture(string name, string floor, out GameAssets.Texture tex)
        {
            tex = GameAssets.Textures(f.Read(pre + name + post)).First();
            var px = TotkTex.Rgba(tex, true);
            var back = $"{root}_{floor}_Back";
            if (all.Contains(pre + back + post) && GameAssets.Textures(f.Read(pre + back + post)).FirstOrDefault() is { } bt)
                px = Under(px, tex.Width, tex.Height, TotkTex.Rgba(bt, true), bt.Width, bt.Height);
            return px;
        }
        var pics = new List<(string floor, byte[] alpha, int w, int h)>();
        foreach (var floor in floors)
        {
            var tails = names.Where(n => n.StartsWith(floor + "_", StringComparison.Ordinal) && n.EndsWith("_Main", StringComparison.Ordinal)).Select(n => n[(floor.Length + 1)..]).ToList();
            var main = order.FirstOrDefault(tails.Contains);
            if (main == null) continue;
            var px = Picture($"{root}_{floor}_{main}", floor, out var t);
            var file = $"maps/{p.Sheet}_{floor}.webp";
            TotkTex.Save(px, t.Width, t.Height, Path.Combine(dir, file), 0, 92);
            var key = Key(p.Sheet, floor, "all");
            d.Images[key] = WithMask(new Image { File = file, W = t.Width, H = t.Height, Land = LandOf(px, t.Width, t.Height) }, px);
            var alpha = new byte[t.Width * t.Height];
            for (int i = 0; i < alpha.Length; i++) alpha[i] = px[i * 4 + 3];
            pics.Add((floor, alpha, t.Width, t.Height));
            // its other pictures: water levels, rooms changed by what was done (State01...)
            var others = tails.Where(x => x != main).OrderBy(x => x, StringComparer.Ordinal).ToList();
            if (others.Count == 0) continue;
            d.Variants[key] = [main[..^"_Main".Length]];
            foreach (var tail in others)
            {
                var v = tail[..^"_Main".Length];
                var vpx = Picture($"{root}_{floor}_{tail}", floor, out var vt);
                var vfile = $"maps/{p.Sheet}_{floor}_{v}.webp";
                TotkTex.Save(vpx, vt.Width, vt.Height, Path.Combine(dir, vfile), 0, 90);
                d.Images[key + "~" + v] = WithMask(new Image { File = vfile, W = vt.Width, H = vt.Height, Land = LandOf(vpx, vt.Width, vt.Height) }, vpx);
                d.Variants[key].Add(v);
            }
        }
        if (pics.Count == 0) return;
        var w = pics[0].w; var h = pics[0].h;
        var ms = p.Bancs.SelectMany(b => Markers(f, bancs, b, p, w, h, ctx)).ToList();
        // each marker to the floor it is drawn on: one floor whose picture has land there, else (where floors
        // overlap) the one whose markers' heights are nearest
        var on = ms.Select(m => pics.Select((pic, i) => (i, ok: OnLand(pic.alpha, pic.w, pic.h, m.X, m.Y))).Where(x => x.ok).Select(x => x.i).ToList()).ToList();
        var band = FloorBands(pics.Select(x => x.floor).ToList(), ms.Select(m => m.Wy).ToList(), on);
        var lists = pics.Select(_ => new List<Marker>()).ToArray();
        for (int k = 0; k < ms.Count; k++)
        {
            // drawn on one floor: that one; on several (floors overlap): the one at its height; on none (a room the
            // map doesn't draw): kept on the floor at its height, so nothing the game places is lost
            int best = on[k].Count == 1 ? on[k][0] : (on[k].Count > 0 ? on[k] : Enumerable.Range(0, pics.Count).ToList()).OrderBy(i => band(i, ms[k].Wy)).First();
            if (on[k].Count == 0) ms[k].In = true;
            lists[best].Add(ms[k]);
        }
        for (int i = 0; i < pics.Count; i++)
        {
            var img = d.Images[Key(p.Sheet, pics[i].floor, "all")];
            foreach (var m in lists[i].Where(m => m.In)) (m.X, m.Y) = img.Nearest(m.X, m.Y);
            d.Markers[Key(p.Sheet, pics[i].floor, "all")] = lists[i];
        }
    }

    /// <summary>Floors are told apart by height: the cut-off heights (floors kept in order, B2 under B1 under 1F...)
    /// that put the most markers on a floor that has land where they are. Returns how far a height is from a floor's
    /// band (0 inside it).</summary>
    internal static Func<int, double, double> FloorBands(List<string> floors, List<double> heights, List<List<int>> on)
    {
        static int Level(string f) => f.StartsWith('B') && int.TryParse(f[1..], out var b) ? -b : int.TryParse(f.TrimEnd('F'), out var n) ? n : 0;
        var rank = floors.Select((f, i) => (f, i)).OrderBy(x => Level(x.f)).Select(x => x.i).ToList();   // rank → floor index
        int F = rank.Count, N = heights.Count;
        var lo = new double[floors.Count]; var hi = new double[floors.Count];
        if (F == 0) return (_, _) => 0;
        var order = Enumerable.Range(0, N).OrderBy(k => heights[k]).ToList();
        // best[i, r]: markers right (on that floor's land) among the first i by height, the i-th on the floor ranked r
        var best = new int[N + 1, F]; var from = new int[N + 1, F];
        for (int i = 1; i <= N; i++)
        {
            int k = order[i - 1];
            for (int r = 0; r < F; r++)
            {
                int gain = on[k].Contains(rank[r]) ? 1 : 0, b = -1, bf = r;
                for (int q = 0; q <= r; q++) if (i == 1 ? q == r : best[i - 1, q] > b) { b = i == 1 ? 0 : best[i - 1, q]; bf = q; }
                best[i, r] = b + gain; from[i, r] = bf;
            }
        }
        var at = new int[N];
        if (N > 0)
        {
            int r = Enumerable.Range(0, F).OrderByDescending(x => best[N, x]).ThenBy(x => -x).First();
            for (int i = N; i >= 1; i--) { at[i - 1] = r; r = from[i, r]; }
        }
        for (int r = 0; r < F; r++)
        {
            var hs = Enumerable.Range(0, N).Where(i => at[i] == r).Select(i => heights[order[i]]).ToList();
            lo[rank[r]] = hs.Count > 0 ? hs.Min() : double.NaN; hi[rank[r]] = hs.Count > 0 ? hs.Max() : double.NaN;
        }
        return (i, y) => double.IsNaN(lo[i]) ? 1e9 : y < lo[i] ? lo[i] - y : y > hi[i] ? y - hi[i] : 0;
    }

    static bool OnLand(byte[] alpha, int w, int h, double x, double y)
    {
        int cx = (int)(x * w), cy = (int)(y * h), r = Math.Max(4, w / 200);
        for (int yy = Math.Max(0, cy - r); yy <= Math.Min(h - 1, cy + r); yy += 2)
            for (int xx = Math.Max(0, cx - r); xx <= Math.Min(w - 1, cx + r); xx += 2)
                if (alpha[yy * w + xx] > 160) return true;
        return false;
    }

    /// <summary>The markers of a stage (its _Static and _Dynamic placements) on a map's picture.</summary>
    static List<Marker> Markers(TotkFiles f, List<string> bancs, string banc, Place p, int w, int h, Ctx ctx)
    {
        var r = new List<Marker>();
        double mh = p.Height, mw = p.Height * w / h;
        foreach (var file in bancs.Where(b => b.EndsWith($"/{banc}_Static.bcett.byml.zs", StringComparison.Ordinal) || b.EndsWith($"/{banc}_Dynamic.bcett.byml.zs", StringComparison.Ordinal)))
        {
            object? doc;
            try { doc = Byml.Parse(f.Read(file)); } catch (Exception e) { Log.Warn("A Longshot stage couldn't be read: " + file + ": " + e.Message); continue; }
            foreach (var a in Byml.List(Byml.Get(doc, "Actors")))
            {
                var actor = Byml.Str(a, "Gyaml");
                if (actor == null || KindOf(actor) is not { } kind) continue;
                var tr = Byml.List(Byml.Get(a, "Translate"));
                if (tr.Count < 3) continue;
                double x = (Byml.Num(tr[0]) - p.Cx) / mw + 0.5, y = (Byml.Num(tr[2]) - p.Cz) / mh + 0.5;
                if (x < 0 || y < 0 || x > 1 || y > 1) continue;   // placed outside this map (a room kept far away)
                var dyn = Byml.Get(a, "Dynamic");
                int icon = kind == "entrance" ? (int)Byml.Int(Byml.Get(dyn, "IconType")) : kind == "facility" ? (Byml.Get(dyn, "MapIconAnchorType") is { } t ? (int)Byml.Int(t) : -1) : -1;
                // what's in it: a chest's contents, a business scrub's first ware, the flag a heart piece's icon follows
                var it = kind switch
                {
                    "chest" => Byml.Str(dyn, "Drop__DropActor"),
                    "scrub" => Byml.Str(dyn, "ScrubBusiness_ShopItemActorName0"),
                    "poh" => Byml.Str(dyn, "HeartPieceAnchor_GameDataPath"),
                    "item" => actor,
                    _ => null,
                };
                var hash = Byml.Get(a, "Hash");
                r.Add(new Marker
                {
                    K = kind, A = actor, X = Math.Round(x, 5), Y = Math.Round(y, 5), Wy = Math.Round(Byml.Num(tr[1]), 2), Icon = icon,
                    To = kind == "entrance" ? SheetOf(Byml.Str(dyn, "Location")) : null,
                    Flag = kind == "facility" ? Byml.Str(dyn, "MapIconFacilityIsOpen") : null,
                    H = hash == null ? null : Convert.ToString(hash, System.Globalization.CultureInfo.InvariantCulture),
                    It = it, N = Byml.Str(a, "Name"),
                    T = kind is "npc" ? ctx.Name(actor) : it != null && kind is "chest" or "scrub" or "item" ? ctx.Name(it) : null,
                    Ic = kind is "chest" or "scrub" or "item" && it != null ? ctx.Icon(it) : null,
                });
            }
        }
        // a heart piece the stage places twice (its map icon's anchor and the piece itself): once
        return r.Where((m, i) => !(m.A == "Obj_Heart_Piece" && r.Any(o => o.A == "HeartPieceAnchor" && Math.Abs(o.X - m.X) < 0.004 && Math.Abs(o.Y - m.Y) < 0.004))).ToList();
    }

    const int MaskCells = 160;

    /// <summary>The picture's land as a grid of cells (a cell is land where any of its samples is mostly opaque).</summary>
    static Image WithMask(Image img, byte[] px)
    {
        int gw = MaskCells, gh = Math.Max(1, (int)Math.Round((double)MaskCells * img.H / img.W));
        var bytes = new byte[(gw * gh + 7) / 8];
        for (int cy = 0; cy < gh; cy++)
            for (int cx = 0; cx < gw; cx++)
            {
                bool land = false;
                for (int sy = 0; sy < 3 && !land; sy++)
                    for (int sx = 0; sx < 3 && !land; sx++)
                    {
                        int x = Math.Min(img.W - 1, (int)((cx + (sx + 0.5) / 3) * img.W / gw)), y = Math.Min(img.H - 1, (int)((cy + (sy + 0.5) / 3) * img.H / gh));
                        land = px[(y * img.W + x) * 4 + 3] > 160;
                    }
                if (land) bytes[(cy * gw + cx) / 8] |= (byte)(1 << ((cy * gw + cx) % 8));
            }
        img.Mask = Convert.ToBase64String(bytes); img.MaskW = gw; img.MaskH = gh;
        return img;
    }

    /// <summary>Where a picture's land is (alpha over half), as fractions of it.</summary>
    static double[] LandOf(byte[] px, int w, int h)
    {
        int l = w, t = h, rr = -1, b = -1;
        for (int y = 0; y < h; y += 2)
            for (int x = 0; x < w; x += 2)
                if (px[(y * w + x) * 4 + 3] > 128) { if (x < l) l = x; if (x > rr) rr = x; if (y < t) t = y; if (y > b) b = y; }
        return rr < 0 ? [0, 0, 1, 1] : [Math.Round((double)l / w, 4), Math.Round((double)t / h, 4), Math.Round((double)rr / w, 4), Math.Round((double)b / h, 4)];
    }

    /// <summary>A floor's shadow picture (smaller) drawn under its map.</summary>
    static byte[] Under(byte[] top, int w, int h, byte[] under, int uw, int uh)
    {
        var o = new byte[top.Length];
        for (int y = 0; y < h; y++)
        {
            int sy = Math.Min(uh - 1, y * uh / h);
            for (int x = 0; x < w; x++)
            {
                int sx = Math.Min(uw - 1, x * uw / w);
                int i = (y * w + x) * 4, j = (sy * uw + sx) * 4;
                int ta = top[i + 3], ua = under[j + 3];
                int oa = ta + ua * (255 - ta) / 255;
                if (oa == 0) continue;
                for (int c = 0; c < 3; c++) o[i + c] = (byte)((top[i + c] * ta + under[j + c] * ua * (255 - ta) / 255) / oa);
                o[i + 3] = (byte)oa;
            }
        }
        return o;
    }
}
