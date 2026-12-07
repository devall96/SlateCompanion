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
    public const int Version = 2;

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
        "Obj_Plant_MagicBeanBud_A_01" or "Obj_Plant_MagicBeanLeaf_A_03" => "bean",
        "MapIconEntranceAnchor" => "entrance",
        "LookAttentionActor_HidingHoleEntrance" => "grotto",
        "MapIconFacilityAnchor" => "facility",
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
    ];

    // ------------------------------------------------------------------ building

    sealed record Place(string Location, string Sheet, bool Dungeon, string[] Textures, string[] Bancs, double Cx, double Cz, double Height);

    public static Data Build(TotkFiles f, string dir, Action<double, string>? progress = null, CancellationToken ct = default)
    {
        var d = new Data { Version = Version };
        Directory.CreateDirectory(Path.Combine(dir, "maps"));
        Directory.CreateDirectory(Path.Combine(dir, "icons"));

        var menu = Byml.List(Byml.Get(Byml.Parse(f.Read("Game/MapMenuInfo/MapMenuInfo.game__ui__MapMenuInfo.bgyml")), "MapMenuParamArray"));
        var cams = Byml.List(Byml.Get(Byml.Parse(f.Read("Game/MapCaptureInfo/MapCaptureInfo.game__MapCaptureInfo.bgyml")), "MapCaptureParamArray"));
        var places = new List<Place>();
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
            places.Add(new Place(loc, sheet, dungeon, tex, banc, Byml.Num(Byml.Get(cam, "X")), Byml.Num(Byml.Get(cam, "Z")), h));
        }
        if (places.Count == 0) throw new InvalidDataException("The game's map list wasn't found in its files.");

        var all = f.List("UI/CustomTex/Map/").ToHashSet(StringComparer.Ordinal);
        var bancs = f.List("Banc/").Where(p => p.EndsWith(".bcett.byml.zs", StringComparison.Ordinal)).ToList();
        int done = 0, total = places.Count + 2;
        void Step(string m) { ct.ThrowIfCancellationRequested(); progress?.Invoke((double)done / total, m); }

        foreach (var p in places)
        {
            Step("Reading the map of " + p.Sheet.Replace('-', ' ') + "…");
            if (!p.Dungeon) Field(f, dir, d, p, all, bancs);
            else Dungeon(f, dir, d, p, all, bancs);
            done++;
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
        done = total;
        progress?.Invoke(1, "");
        return d;
    }

    static string Key(string sheet, string floor, string age) => $"{sheet}/{floor}/{age}";

    /// <summary>A field's map: young and adult pictures (the menu's _00 state) and their markers.</summary>
    static void Field(TotkFiles f, string dir, Data d, Place p, HashSet<string> all, List<string> bancs)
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
            d.Images[key] = WithMask(new Image { File = file, W = t.Width, H = t.Height, Land = LandOf(px, t.Width, t.Height) }, px);
            // the stage this age plays in (one banc for both: the same placements)
            var banc = p.Bancs.Length > a ? p.Bancs[a] : p.Bancs.FirstOrDefault();
            if (banc == null) continue;
            // (things off the land are in rooms the stage keeps elsewhere: grottos, houses)
            var alpha = new byte[t.Width * t.Height];
            for (int i = 0; i < alpha.Length; i++) alpha[i] = px[i * 4 + 3];
            // (entrances stay: exits sit at the ends of paths, at the land's edge)
            d.Markers[key] = Markers(f, bancs, banc, p, t.Width, t.Height, null).Where(m => m.K == "entrance" || OnLand(alpha, t.Width, t.Height, m.X, m.Y)).ToList();
        }
    }

    /// <summary>A dungeon's floors: the picture (its shadow under it) and the markers on it.</summary>
    static void Dungeon(TotkFiles f, string dir, Data d, Place p, HashSet<string> all, List<string> bancs)
    {
        var root = p.Textures.FirstOrDefault(s => s.Length > 0) ?? p.Location;
        string? Tex(string floor, params string[] tails) =>
            tails.Select(tl => $"UI/CustomTex/Map/Dungeon/{root}_{floor}_{tl}.bntx.zs").FirstOrDefault(all.Contains);
        var floors = all.Where(n => n.StartsWith($"UI/CustomTex/Map/Dungeon/{root}_", StringComparison.Ordinal))
            .Select(n => Path.GetFileName(n)[(root.Length + 1)..].Split('_')[0]).Where(x => x != "All").Distinct().ToList();
        var pics = new List<(string floor, byte[] alpha, int w, int h)>();
        foreach (var floor in floors)
        {
            var main = Tex(floor, "Main", "State00_Main", "Lv3_Main", "Lv3_State00_Main", "Lv2_State00_Main", "Lv1_State00_Main");
            if (main == null) continue;
            var t = GameAssets.Textures(f.Read(main)).FirstOrDefault();
            if (t == null) continue;
            var px = TotkTex.Rgba(t, true);
            var back = Tex(floor, "Back");
            var bt = back == null ? null : GameAssets.Textures(f.Read(back)).FirstOrDefault();
            if (bt != null) px = Under(px, t.Width, t.Height, TotkTex.Rgba(bt, true), bt.Width, bt.Height);
            var file = $"maps/{p.Sheet}_{floor}.webp";
            TotkTex.Save(px, t.Width, t.Height, Path.Combine(dir, file), 0, 92);
            d.Images[Key(p.Sheet, floor, "all")] = WithMask(new Image { File = file, W = t.Width, H = t.Height, Land = LandOf(px, t.Width, t.Height) }, px);
            var alpha = new byte[t.Width * t.Height];
            for (int i = 0; i < alpha.Length; i++) alpha[i] = px[i * 4 + 3];
            pics.Add((floor, alpha, t.Width, t.Height));
        }
        if (pics.Count == 0) return;
        var w = pics[0].w; var h = pics[0].h;
        var ms = p.Bancs.SelectMany(b => Markers(f, bancs, b, p, w, h, null)).ToList();
        // each marker to the floor it is drawn on: one floor whose picture has land there, else (where floors
        // overlap) the one whose markers' heights are nearest
        var on = ms.Select(m => pics.Select((pic, i) => (i, ok: OnLand(pic.alpha, pic.w, pic.h, m.X, m.Y))).Where(x => x.ok).Select(x => x.i).ToList()).ToList();
        var heights = new List<double>[pics.Count];
        for (int i = 0; i < pics.Count; i++) heights[i] = [];
        for (int k = 0; k < ms.Count; k++) if (on[k].Count == 1) heights[on[k][0]].Add(ms[k].Wy);
        double Mid(int i) => heights[i].Count == 0 ? double.NaN : heights[i].Order().ElementAt(heights[i].Count / 2);
        var lists = pics.Select(_ => new List<Marker>()).ToArray();
        for (int k = 0; k < ms.Count; k++)
        {
            if (on[k].Count == 0) continue;
            int best = on[k].Count == 1 ? on[k][0] : on[k].OrderBy(i => double.IsNaN(Mid(i)) ? 1e9 : Math.Abs(Mid(i) - ms[k].Wy)).First();
            lists[best].Add(ms[k]);
        }
        for (int i = 0; i < pics.Count; i++) d.Markers[Key(p.Sheet, pics[i].floor, "all")] = lists[i];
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
    static List<Marker> Markers(TotkFiles f, List<string> bancs, string banc, Place p, int w, int h, object? _)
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
                if (x < 0 || y < 0 || x > 1 || y > 1) continue;   // placed outside this map (an inside room kept far away)
                var dyn = Byml.Get(a, "Dynamic");
                int icon = kind == "entrance" ? (int)Byml.Int(Byml.Get(dyn, "IconType")) : kind == "facility" ? (Byml.Get(dyn, "MapIconAnchorType") is { } t ? (int)Byml.Int(t) : -1) : -1;
                r.Add(new Marker
                {
                    K = kind, A = actor, X = Math.Round(x, 5), Y = Math.Round(y, 5), Wy = Math.Round(Byml.Num(tr[1]), 2), Icon = icon,
                    To = kind == "entrance" ? SheetOf(Byml.Str(dyn, "Location")) : null,
                    Flag = kind == "facility" ? Byml.Str(dyn, "MapIconFacilityIsOpen") : null,
                });
            }
        }
        return r;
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
