using System.Text.Json;
using System.Text.Json.Serialization;

namespace SlateCompanion;

public sealed record Marker(string Id, string Type, string Name, double X, double Y, double Z, string? Flag, string? Notes);
public sealed record Korok(string Id, double X, double Y, double Z, string Flag, string? Kind);
public sealed record RaceSegment(string Id, double StartX, double StartZ, double EndX, double EndZ);
public sealed record QuestPin(string Id, string Group, string Name, string Giver, double X, double Y, double Z);
public sealed record BossPin(string Id, string Name, string Actor, string Kind, uint Hash, double X, double Y, double Z);

public sealed record StatDef(string Key, string Label, string? Flag, string? Type, string? Unit);
public sealed record DefeatedDef(string Enemy, string? Actor, string? Flag, string? Type);
public sealed record Quest(string Id, string Name, string? Flag, string? Notes, string[]? Steps, string? Giver, string? Location,
    string? Reward, string? Shrine);
public sealed record Named(string Id, string Name, string? Flag);
public sealed record Flags(StatDef[] Stats, DefeatedDef[] Defeated, Quest[] MainQuests, Quest[] SideQuests, Quest[] ShrineQuests,
    Named[] DivineBeasts, Named[] Memories, DlcFlags? Dlc);
public sealed record DlcFlags(Named[]? Quests);

public sealed record CompendiumEntry(int Id, string Name, string Category,
    [property: JsonPropertyName("common_locations")] string[]? CommonLocations, string[]? Drops,
    [property: JsonPropertyName("cooking_effect")] string? CookingEffect,
    [property: JsonPropertyName("hearts_recovered")] double? HeartsRecovered,
    Dictionary<string, JsonElement>? Properties, string? Image);
public sealed record CompendiumFile(CompendiumEntry[] Entries);

public sealed record Material(string Name, int Count);
public sealed record ArmorUpgrade(int Level, double? Defense, Material[]? Materials, int Rupees);
public sealed record ArmorPiece(string Id, string Name, string? Set, string Slot, double? BaseDefense, bool Upgradeable, string? WhereFound,
    string? Price, SetBonus? SetBonus, string? Effect, ArmorUpgrade[]? Upgrades);
public sealed record SetBonus(string Name, int RequiresLevel);
public sealed record FairyCost(int Order, int Rupees);
public sealed record GreatFairies(string? Note, FairyCost[]? UnlockCostByOrder);
public sealed record ArmorFile(ArmorPiece[] Armor, GreatFairies? GreatFairies);

public sealed record Chapter(string Id, string Title, string? Recommended, string[]? Steps, string[]? Tips, Track? Track);
public sealed record Section(string Id, string Title, string[]? Body, Track? Track);
/// <summary>
/// How a walkthrough chapter follows the save: per step, save keys of which any one done ticks it (null: by hand
/// only); or, for a section without steps, keys that must all be done.
/// </summary>
public sealed record Track(string[]?[]? Steps, string[]? Done);
public sealed record DlcPart(string Title, Section[] Sections);
public sealed record Walkthrough(Chapter[] Chapters, Dictionary<string, DlcPart>? Dlc);
public sealed record ShrineGuide(string Name, string? Region, string? Trial, string? Solution, int? Chests, string? Quest);
public sealed record ShrineGuides(ShrineGuide[] Shrines);
public sealed record Tips(Section[] Sections);

/// <summary>The reference data that ships with the app (Data/), loaded once.</summary>
public sealed class GameData
{
    static readonly JsonSerializerOptions Opt = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    public required Marker[] Markers { get; init; }
    public required Korok[] Koroks { get; init; }
    public required RaceSegment[] RaceSegments { get; init; }
    public required QuestPin[] QuestPins { get; init; }
    public required BossPin[] BossPins { get; init; }
    public required Flags Flags { get; init; }
    public required CompendiumEntry[] Compendium { get; init; }
    public required ArmorFile Armor { get; init; }
    public required Walkthrough Walkthrough { get; init; }
    public required ShrineGuides ShrineGuides { get; init; }
    public required Tips Tips { get; init; }
    public required string Folder { get; init; }
    SlateCompanion.Cooking.CookingData? cooking;
    public SlateCompanion.Cooking.CookingData Cooking => cooking ??= SlateCompanion.Cooking.CookingData.Load(Path.Combine(Folder, "ingredients.json"), Path.Combine(Folder, "recipes.json"));

    public static GameData Load(string folder)
    {
        T Read<T>(string rel) => JsonSerializer.Deserialize<T>(File.ReadAllBytes(Path.Combine(folder, rel)), Opt)
                                 ?? throw new InvalidDataException(rel);
        return new GameData
        {
            Folder = folder,
            Markers = Read<Marker[]>("map/markers.json"),
            Koroks = Read<Korok[]>("map/koroks.json"),
            RaceSegments = Read<RaceSegment[]>("map/korok-races.json"),
            QuestPins = Read<QuestPin[]>("map/quest-givers.json"),
            BossPins = Read<BossPin[]>("map/bosses.json"),
            Flags = Read<Flags>("flags.json"),
            Compendium = Read<CompendiumFile>("compendium.json").Entries.OrderBy(e => e.Id).ToArray(),
            Armor = Read<ArmorFile>("armor.json"),
            Walkthrough = Read<Walkthrough>("guides/walkthrough.json"),
            ShrineGuides = Read<ShrineGuides>("guides/shrines.json"),
            Tips = Read<Tips>("guides/tips.json"),
        };
    }

    /// <summary>
    /// Problems with the shipped map datasets, all collected in one pass: a quest pin must name a quest in its group
    /// that has a flag, ids must be unique within a group, required text must be present and coordinates finite and
    /// inside the map. Used by --check-map-data.
    /// </summary>
    public static List<string> Validate(GameData data)
    {
        var problems = new List<string>();

        void Strings(string label, params (string Field, string? Value)[] fields)
        {
            foreach (var (field, value) in fields)
                if (string.IsNullOrWhiteSpace(value)) problems.Add($"{label}: empty {field}");
        }

        void Coords(string label, double x, double y, double z)
        {
            if (!double.IsFinite(x)) problems.Add($"{label}: non-finite x ({x})");
            if (!double.IsFinite(y)) problems.Add($"{label}: non-finite y ({y})");
            if (!double.IsFinite(z)) problems.Add($"{label}: non-finite z ({z})");
            if (x < -7000 || x > 7000) problems.Add($"{label}: x {x} outside [-7000, 7000]");
            if (z < -6000 || z > 6000) problems.Add($"{label}: z {z} outside [-6000, 6000]");
        }

        var groups = new Dictionary<string, Dictionary<string, Quest>>(StringComparer.Ordinal);
        foreach (var (group, quests) in new[]
                 {
                     ("mainQuests", data.Flags.MainQuests), ("sideQuests", data.Flags.SideQuests),
                     ("shrineQuests", data.Flags.ShrineQuests),
                 })
        {
            var byId = new Dictionary<string, Quest>(StringComparer.Ordinal);
            foreach (var q in quests) if (!string.IsNullOrEmpty(q.Id)) byId[q.Id] = q;
            groups[group] = byId;
        }

        var seenQuests = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pin in data.QuestPins)
        {
            var key = $"{pin.Group}:{pin.Id}";
            var label = $"quest pin '{key}' ('{pin.Name}', giver '{pin.Giver}')";
            if (!groups.TryGetValue(pin.Group, out var byId))
                problems.Add($"{label}: unknown group '{pin.Group}'");
            else if (!byId.TryGetValue(pin.Id, out var quest))
                problems.Add($"{label}: no quest '{pin.Id}' in {pin.Group}");
            else if (string.IsNullOrWhiteSpace(quest.Flag))
                problems.Add($"{label}: quest '{pin.Id}' has no flag");
            if (!seenQuests.Add(key)) problems.Add($"{label}: duplicate id in {pin.Group}");
            Strings(label, ("id", pin.Id), ("group", pin.Group), ("name", pin.Name), ("giver", pin.Giver));
            Coords(label, pin.X, pin.Y, pin.Z);
        }

        var seenBosses = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pin in data.BossPins)
        {
            var label = $"boss pin '{pin.Id}' ('{pin.Name}', kind '{pin.Kind}')";
            if (!seenBosses.Add(pin.Id)) problems.Add($"{label}: duplicate id");
            Strings(label, ("id", pin.Id), ("name", pin.Name), ("actor", pin.Actor), ("kind", pin.Kind));
            if (pin.Hash == 0) problems.Add($"{label}: missing/zero hash");
            Coords(label, pin.X, pin.Y, pin.Z);
        }
        return problems;
    }

    public static string KindOf(string type) => type == "shrine_dlc" ? "shrine" : type;

    public static string PlaceLabel(string type) => type switch
    {
        "shrine" or "shrine_dlc" => "Shrine", "tower" => "Tower", "stable" => "Stable", "village" => "Village",
        "great_fairy" => "Great Fairy", "memory" => "Memory", "divine_beast" => "Divine Beast", "hestu" => "Hestu",
        "castle" => "Castle", "lab" => "Tech Lab", "landmark" => "Landmark", _ => "Place",
    };

    public static string TitleCase(string s) =>
        string.Join(' ', s.Split(' ').Select(w => w.Length > 0 ? char.ToUpperInvariant(w[0]) + w[1..] : w));
}
