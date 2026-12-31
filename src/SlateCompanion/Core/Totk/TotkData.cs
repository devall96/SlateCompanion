using System.Text.Json;

namespace SlateCompanion.Totk;

// Everything the Tears of the Kingdom screens show, built once from the player's own game files by TotkBuilder and
// kept in the app's folder (totk/game/data.json). Nothing of the game ships with the app.

/// <summary>A place on the map. Layer: "sky", "surface" or "depths". X and Z are map units (the map is 12000 x 10000).</summary>
public sealed record TotkPlace(string Id, string Name, string Kind, string Layer, double X, double Y, double Z, string? Region = null);

/// <summary>A Korok: "hidden" ones appear when found (IsAppearKorok), "carry" ones are reunited with their friend.</summary>
public sealed record TotkKorok(string Id, string Kind, string Layer, double X, double Y, double Z);

/// <summary>A quest: its state is an enum in the save whose value is one of Steps (the last, "Complete", when done).</summary>
public sealed record TotkQuest(string Id, string Name, string Category, int Sort, uint State, uint DoneValue, string[] Steps, string? Intro,
    string[] StepTexts, string? Done, string? Giver, string? Location);

public sealed record TotkItem(string Id, string Name, string? Desc, string Category, int Sort, int Hp, int Buy, int Sell, string? Cure);

public sealed record TotkEntry(string Id, string Name, string? Desc, string Category);

public sealed record TotkMat(string Id, int Count);

/// <summary>One rank of a piece of armor (rank 0 is as found; a Great Fairy raises it), with what the next rank costs.</summary>
public sealed record TotkRank(string Actor, int Defense, TotkMat[] Next, int Price);

public sealed record TotkArmor(string Id, string Name, string? Desc, string Slot, string? Set, string? Effect, TotkRank[] Ranks);

public sealed record TotkRecipe(string Result, string Name, string[][] Materials, int Hearts);

public sealed record TotkTip(string Id, string Name, string Text);

public sealed class TotkData
{
    public int Version { get; set; }
    public string Language { get; set; } = "USen";
    public List<TotkPlace> Shrines { get; set; } = [];
    public List<TotkPlace> Lightroots { get; set; } = [];
    public List<TotkPlace> Towers { get; set; } = [];
    public List<TotkPlace> Places { get; set; } = [];      // caves, wells, stables, towns, dragon tears, sky islands, landmarks
    public List<TotkKorok> Koroks { get; set; } = [];
    public List<TotkQuest> Quests { get; set; } = [];
    public List<TotkItem> Items { get; set; } = [];
    public List<TotkEntry> Compendium { get; set; } = [];
    public List<TotkArmor> Armor { get; set; } = [];
    public List<TotkRecipe> Recipes { get; set; } = [];
    public List<TotkTip> Tips { get; set; } = [];
    public Dictionary<string, string> Effects { get; set; } = [];   // cooking effect id → name
    public List<string> PouchActors { get; set; } = [];
    public Dictionary<string, string> Locations { get; set; } = [];  // location id → the game's name for it             // everything the inventory can hold (named or not)

    public static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    internal TotkData? CookingSource { get; private set; }
    internal TotkData DisplayCopy()
    {
        var copy = (TotkData)MemberwiseClone();
        copy.items = null;
        copy.sourceNames = null;
        copy.CookingSource = this;
        return copy;
    }

    Dictionary<(Type, string), string>? sourceNames;
    /// <summary>What the built data calls something shown under its Chinese name (for searching, and for English websites).</summary>
    internal string SourceName<T>(string id, string shown)
    {
        if (CookingSource is not { } d) return shown;
        if (sourceNames == null)
        {
            var names = new Dictionary<(Type, string), string>();
            foreach (var x in d.Shrines.Concat(d.Lightroots).Concat(d.Towers).Concat(d.Places)) names.TryAdd((typeof(TotkPlace), x.Id), x.Name);
            foreach (var x in d.Quests) names.TryAdd((typeof(TotkQuest), x.Id), x.Name);
            foreach (var x in d.Items) names.TryAdd((typeof(TotkItem), x.Id), x.Name);
            foreach (var x in d.Compendium) names.TryAdd((typeof(TotkEntry), x.Id), x.Name);
            foreach (var x in d.Armor) names.TryAdd((typeof(TotkArmor), x.Id), x.Name);
            foreach (var x in d.Recipes) names.TryAdd((typeof(TotkRecipe), x.Result), x.Name);
            foreach (var x in d.Tips) names.TryAdd((typeof(TotkTip), x.Id), x.Name);
            sourceNames = names;
        }
        return sourceNames.GetValueOrDefault((typeof(T), id), shown);
    }

    Dictionary<string, TotkItem>? items;
    public TotkItem? Item(string id) => (items ??= Items.GroupBy(i => i.Id).ToDictionary(g => g.Key, g => g.First())).GetValueOrDefault(id);
    /// <summary>A name for an actor: the item's, the compendium's, or the id itself.</summary>
    public string Name(string id) => Item(id)?.Name ?? Compendium.FirstOrDefault(c => c.Id == id)?.Name ?? id;

    public static TotkData? Load(string file)
    {
        try { return File.Exists(file) ? JsonSerializer.Deserialize<TotkData>(File.ReadAllText(file), Json) : null; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { Log.Warn("TOTK data couldn't be read: " + e.Message); return null; }
    }

    /// <summary>The map layer for a height in the main field (sky islands float far above the tallest peak).</summary>
    public static string LayerOf(double y) => y > 1400 ? "sky" : "surface";
}
