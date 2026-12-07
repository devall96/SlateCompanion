using System.Text.Json;

namespace SlateCompanion.Longshot;

/// <summary>
/// Slate Companion's own maps of Ocarina of Time (Data/longshot/maps.json): simple drawings made for the app from
/// walkthrough facts, with no art, map images or marker positions taken from the game or from anyone's map. One
/// overview of Hyrule, a map per area (some with a child and an adult version) and a map per dungeon floor. Each sheet
/// is in its own units (w × h); checklist entries are pinned on them by map id, floor and x/y.
/// </summary>
public sealed class OotMaps
{
    /// <summary>A filled or drawn shape: kind sets its look (ground, forest, water, cliff, lava, sand, snow, building, path, room, bridge).</summary>
    public sealed record Shape(string Kind, double[][] Pts, string? Age, bool Closed);
    public sealed record Label(string Text, double X, double Y, double Size, string? Age);
    /// <summary>A way to another map (an exit, a door to another floor), drawn as a marker that opens it.</summary>
    public sealed record Link(string To, string? Floor, double X, double Y, string Text, string? Age);
    public sealed record Floor(string Id, string Name, double W, double H, Shape[] Shapes, Label[] Labels, Link[] Links);
    public sealed record Sheet(string Id, string Name, string Kind, bool Ages, Floor[] Floors, string? In)
    {
        public Floor? FloorFor(string? id) => Floors.FirstOrDefault(f => f.Id == id) ?? Floors.FirstOrDefault();
    }
    /// <summary>A place on the overview: its outline, where its name goes, and the map it opens.</summary>
    public sealed record Region(string Id, string Name, double[][] Pts, double Lx, double Ly, string Kind);

    public Floor Overview { get; init; } = new("overview", "Hyrule", 1000, 700, [], [], []);
    public Region[] Regions { get; init; } = [];
    public Sheet[] Sheets { get; init; } = [];

    public Sheet? Get(string? id) => Sheets.FirstOrDefault(s => s.Id == id);
    /// <summary>The overview region a sheet belongs to: an area's own, or for a dungeon the area its entrance is in.</summary>
    public string? RegionOf(string? sheet) => Get(sheet) is { } s ? (s.Kind == "dungeon" ? s.In : s.Id) : null;

    // ------------------------------------------------------------------ file

    static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    sealed class FShape { public string K { get; set; } = "ground"; public double[][] P { get; set; } = []; public string? Age { get; set; } public bool Open { get; set; } }
    sealed class FLabel { public string T { get; set; } = ""; public double X { get; set; } public double Y { get; set; } public double S { get; set; } = 1; public string? Age { get; set; } }
    sealed class FLink { public string To { get; set; } = ""; public string? Floor { get; set; } public double X { get; set; } public double Y { get; set; } public string T { get; set; } = ""; public string? Age { get; set; } }
    sealed class FFloor
    {
        public string Id { get; set; } = "main"; public string Name { get; set; } = ""; public double W { get; set; } = 1000; public double H { get; set; } = 700;
        public FShape[] Shapes { get; set; } = []; public FLabel[] Labels { get; set; } = []; public FLink[] Links { get; set; } = [];
    }
    sealed class FSheet { public string Id { get; set; } = ""; public string Name { get; set; } = ""; public string Kind { get; set; } = "area"; public bool Ages { get; set; } public FFloor[] Floors { get; set; } = []; public string? In { get; set; } }
    sealed class FRegion { public string Id { get; set; } = ""; public string Name { get; set; } = ""; public double[][] P { get; set; } = []; public double[] L { get; set; } = [0, 0]; public string K { get; set; } = "ground"; }
    sealed class FRoot { public FFloor? Overview { get; set; } public FRegion[] Regions { get; set; } = []; public FSheet[] Sheets { get; set; } = []; }

    static Floor Make(FFloor f) => new(f.Id, f.Name, f.W, f.H,
        f.Shapes.Select(s => new Shape(s.K, s.P, s.Age, !s.Open)).ToArray(),
        f.Labels.Select(l => new Label(l.T, l.X, l.Y, l.S, l.Age)).ToArray(),
        f.Links.Select(l => new Link(l.To, l.Floor, l.X, l.Y, l.T, l.Age)).ToArray());

    public static OotMaps Load(string file)
    {
        try
        {
            var r = JsonSerializer.Deserialize<FRoot>(File.ReadAllText(file), Json) ?? new FRoot();
            return new OotMaps
            {
                Overview = r.Overview != null ? Make(r.Overview) : new("overview", "Hyrule", 1000, 700, [], [], []),
                Regions = r.Regions.Select(g => new Region(g.Id, g.Name, g.P, g.L.ElementAtOrDefault(0), g.L.ElementAtOrDefault(1), g.K)).ToArray(),
                Sheets = r.Sheets.Select(s => new Sheet(s.Id, s.Name, s.Kind, s.Ages, s.Floors.Select(Make).ToArray(), s.In)).ToArray(),
            };
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Warn("Longshot maps couldn't be read: " + e.Message);
            return new OotMaps();
        }
    }

    static OotMaps? loaded;
    public static OotMaps Default => loaded ??= Load(Path.Combine(AppContext.BaseDirectory, "Data", "longshot", "maps.json"));
}
