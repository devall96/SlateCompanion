using System.Text.Json;

namespace SlateCompanion.Longshot;

/// <summary>
/// Slate Companion's own Ocarina of Time checklists (Data/longshot/checklists.json): written by hand, with no text or
/// art from the game. Four groups (a rune each), each with lists of entries. A tick's key is "&lt;list&gt;:&lt;id&gt;".
/// </summary>
public sealed class OotChecklists
{
    /// <summary>
    /// One thing to tick. Where it is (area), as which Link, notes, and for the map: the sheet, floor and x/y it is
    /// pinned at (our own placement on our own drawing), whether it only shows at night, what it needs, and whether
    /// the Remake moved it or added it.
    /// </summary>
    public sealed record Entry(string Id, string Name, string? Where, string? Age, string? Note, bool Verify)
    {
        public string? Map { get; init; }
        public string? Floor { get; init; }
        public double X { get; init; }
        public double Y { get; init; }
        public bool Night { get; init; }
        public string[] Needs { get; init; } = [];
        public string? Remake { get; init; }
        public bool OnMap => Map != null;
    }
    public sealed record List(string Id, string Title, Entry[] Items)
    {
        public string Key(Entry e) => Id + ":" + e.Id;
    }
    public sealed record Group(string Id, string Title, List[] Lists);

    public Group[] Groups { get; init; } = [];

    public Group? GroupFor(string rune) => Groups.FirstOrDefault(g => g.Id == rune);
    public IEnumerable<(List list, Entry entry)> All() => Groups.SelectMany(g => g.Lists).SelectMany(l => l.Items.Select(e => (l, e)));

    static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    sealed class FileEntry { public string Id { get; set; } = ""; public string Name { get; set; } = ""; public string? Where { get; set; } public string? Age { get; set; } public string? Note { get; set; } public bool Verify { get; set; }
        public string? Map { get; set; } public string? Floor { get; set; } public double X { get; set; } public double Y { get; set; } public bool Night { get; set; } public string[]? Needs { get; set; } public string? Remake { get; set; } }
    sealed class FileList { public string Id { get; set; } = ""; public string Title { get; set; } = ""; public FileEntry[] Items { get; set; } = []; }
    sealed class FileGroup { public string Id { get; set; } = ""; public string Title { get; set; } = ""; public FileList[] Lists { get; set; } = []; }
    sealed class FileRoot { public FileGroup[] Groups { get; set; } = []; }

    public static OotChecklists Load(string file)
    {
        try
        {
            var root = JsonSerializer.Deserialize<FileRoot>(File.ReadAllText(file), Json) ?? new FileRoot();
            return new OotChecklists
            {
                Groups = root.Groups.Select(g => new Group(g.Id, g.Title, g.Lists.Select(l => new List(l.Id, l.Title,
                    l.Items.Select(e => new Entry(e.Id, e.Name, e.Where, e.Age, e.Note, e.Verify)
                    { Map = e.Map, Floor = e.Floor, X = e.X, Y = e.Y, Night = e.Night, Needs = e.Needs ?? [], Remake = e.Remake }).ToArray())).ToArray())).ToArray(),
            };
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Warn("Longshot checklists couldn't be read: " + e.Message);
            return new OotChecklists();
        }
    }

    static OotChecklists? loaded;
    public static OotChecklists Default => loaded ??= Load(Path.Combine(AppContext.BaseDirectory, "Data", "longshot", "checklists.json"));
}

/// <summary>
/// Names from the player's own game, made on this computer: Longshot's "mod data --json" (its reference of the game's
/// names and texts) written into the app's folder (longshot/names, never shared). Each object of it with a name and an
/// id is indexed, so a screen can show the game's own name for something when it has one. Built when the player asks.
/// </summary>
public sealed class LongshotNames(string folder)
{
    public string Folder => folder;
    public string DataFile => Path.Combine(folder, "gamedata.json");
    public bool Built => File.Exists(DataFile);
    public string State { get; private set; } = "idle";
    public string Message { get; private set; } = "";
    Dictionary<string, string>? byId;

    /// <summary>Runs Longshot's "mod data --json --out" for a profile (a minute at most). Null, or why it didn't work.</summary>
    public async Task<string?> BuildAsync(string program, string profile)
    {
        State = "building"; Message = "Reading your game's names…";
        Directory.CreateDirectory(folder);
        var tmp = DataFile + ".writing";
        var (code, output, error) = await Task.Run(() => LongshotGraphics.Run(program, profile, ["mod", "data", "--json", "--out", tmp], 120));
        if (code == 0 && File.Exists(tmp))
        {
            File.Move(tmp, DataFile, true);
            byId = null;
            State = "ready"; Message = $"{Index().Count} names from your game";
            Log.Info("Longshot names built: " + Message);
            return null;
        }
        try { if (File.Exists(tmp)) File.Delete(tmp); } catch (IOException) { }
        var why = Log.Scrub(((error + "\n" + output).Trim().Split('\n').LastOrDefault() ?? "").Trim());
        State = "error"; Message = why.Length > 0 ? why : $"Longshot stopped (exit code {code}).";
        Log.Warn("Longshot names: " + Message);
        return Message;
    }

    /// <summary>The game's name for an id it uses (null when not built or not there).</summary>
    public string? Name(string id) => Index().GetValueOrDefault(id);

    public int Count => Built ? Index().Count : 0;

    Dictionary<string, string> Index()
    {
        if (byId != null) return byId;
        var r = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            if (Built)
            {
                using var doc = JsonDocument.Parse(File.ReadAllBytes(DataFile));
                Walk(doc.RootElement, r, 0);
            }
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { Log.Warn("Longshot names: " + e.Message); }
        return byId = r;
    }

    static void Walk(JsonElement e, Dictionary<string, string> r, int depth)
    {
        if (depth > 12) return;
        if (e.ValueKind == JsonValueKind.Object)
        {
            string? id = null, name = null;
            foreach (var p in e.EnumerateObject())
            {
                if (p.Value.ValueKind == JsonValueKind.String)
                {
                    if (id == null && p.Name is "id" or "key" or "name_id" or "label_id") id = p.Value.GetString();
                    else if (name == null && p.Name is "name" or "label" or "title" or "text") name = p.Value.GetString();
                }
                else Walk(p.Value, r, depth + 1);
            }
            if (id is { Length: > 0 } && name is { Length: > 0 }) r.TryAdd(id, name);
        }
        else if (e.ValueKind == JsonValueKind.Array)
            foreach (var x in e.EnumerateArray()) Walk(x, r, depth + 1);
    }
}
