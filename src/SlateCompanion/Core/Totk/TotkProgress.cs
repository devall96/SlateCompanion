using System.Text.Json;
using Avalonia.Threading;

namespace SlateCompanion.Totk;

/// <summary>The Tears of the Kingdom side's own settings (totk/settings.json in the app's folder).</summary>
public sealed class TotkSettings
{
    public string? InstallFolder { get; set; }          // the TOTK PC recomp's folder (totk-install.json, romfs, profile)
    public List<string> SaveFolders { get; set; } = []; // more save folders (a profile/save/<id> folder or one above)
    public string? SelectedProfile { get; set; }        // the profile folder (…/save/<id>) in use
    public string? SelectedSlot { get; set; }           // null: the newest slot
    public string GameLanguage { get; set; } = "USen";
    public string LastView { get; set; } = "home";
    public bool HideDone { get; set; }
    public string MapLayer { get; set; } = "surface";
    public List<string> MapLayersOff { get; set; } = ["place"];
    public bool UseClearSkies { get; set; }
    public string? ClearSkiesProgram { get; set; }
    public string? ClearSkiesPreset { get; set; }
    public bool MinimizeOnPlay { get; set; }
    public List<string> ExtraInstalls { get; set; } = [];       // installs added by hand on Play
    public List<string> HiddenInstalls { get; set; } = [];      // installs taken off Play's list (nothing deleted)
    public Dictionary<string, string> InstallNames { get; set; } = [];  // names given on Play
    public Dictionary<string, int> ArmorPlan { get; set; } = [];
}

/// <summary>A save slot of a TOTK profile (profile/save/&lt;id&gt;/slot_NN with progress.sav).</summary>
public sealed record TotkSlot(string Name, string Folder, DateTime Modified, string? Place);

/// <summary>
/// Tears of the Kingdom progress: the linked save (read when the game writes it) plus ticks by hand. Keys are
/// "&lt;kind&gt;:&lt;id&gt;": shrine:Dungeon000, lightroot:CheckPoint000, tower:Tower01, korok:&lt;instance&gt;, quest:&lt;id&gt;,
/// place:&lt;location&gt;, book:&lt;actor&gt;. Changed is raised on the UI thread. Saves are only read here.
/// </summary>
public sealed class TotkProgress : IChecks, IDisposable
{
    readonly string folder;
    readonly SaveWatcher watcher = new();
    readonly SemaphoreSlim reading = new(1, 1);
    readonly Lock gate = new();
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public TotkSettings Settings { get; private set; }
    public TotkData? Data { get; private set; }
    public TotkBuilder Builder { get; }
    public string Folder => folder;

    public bool Linked { get; private set; }
    public string? Profile { get; private set; }
    public List<TotkSlot> Slots { get; private set; } = [];
    public TotkSlot? Slot { get; private set; }
    public TotkSave? Save { get; private set; }
    public DateTime? Modified => Slot?.Modified;
    public string? Error { get; private set; }
    public HashSet<string> SaveDone { get; private set; } = [];
    public HashSet<string> Manual { get; }
    public Dictionary<string, string> QuestStep { get; private set; } = [];  // quest id → its current step's name
    public double[]? Position { get; private set; }
    public event Action? Changed;

    public TotkProgress(string appFolder)
    {
        folder = Path.Combine(appFolder, "totk");
        Directory.CreateDirectory(folder);
        Settings = Read<TotkSettings>("settings") ?? new TotkSettings();
        Manual = new HashSet<string>(Read<List<string>>("checks") ?? []);
        Builder = new TotkBuilder(folder);
        Builder.Finished += () => Dispatcher.UIThread.Post(() => { ReloadData(); _ = RefreshAsync(); });
        ReloadData();
        watcher.Changed += () => _ = RefreshAsync();
    }

    public void ReloadData()
    {
        var data = Builder.State == "ready" ? TotkData.Load(Path.Combine(Builder.Folder, "data.json")) : null;
        Data = data != null && !SlateCompanion.Program.Demo && UI.L10n.Chinese
            ? TotkBuilder.ChineseView(data, Settings.InstallFolder) : data;
    }
    public bool Ready => Data != null;

    T? Read<T>(string key)
    {
        var p = Path.Combine(folder, key + ".json");
        try { return File.Exists(p) ? JsonSerializer.Deserialize<T>(File.ReadAllText(p), Json) : default; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { Log.Warn($"totk/{key}.json couldn't be read: {e.Message}"); return default; }
    }

    void Write<T>(string key, T value)
    {
        lock (gate)
        {
            var p = Path.Combine(folder, key + ".json");
            var tmp = $"{p}.{Environment.ProcessId}.tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(value, Json));
            File.Move(tmp, p, true);
        }
    }

    public void SaveSettings(Action<TotkSettings> change)
    {
        lock (gate) { change(Settings); Write("settings", Settings); }
    }

    public bool IsDone(string key) => SaveDone.Contains(key) || Manual.Contains(key);
    public bool FromSave(string key) => SaveDone.Contains(key);
    public void ToggleManual(string key)
    {
        lock (gate) { if (!Manual.Remove(key)) Manual.Add(key); Write("checks", Manual.ToList()); }
        Changed?.Invoke();
    }

    // ------------------------------------------------------------------ finding the game and its saves

    /// <summary>The folder the TOTK PC setup installed to, from its record of the last install (or null).</summary>
    public static string? SetupRecord()
    {
        try
        {
            var env = Environment.GetEnvironmentVariable("TOTK_SETUP_RECENT");
            string file = !string.IsNullOrEmpty(env) ? env
                : OperatingSystem.IsWindows() ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TotK Recomp", "setup.json")
                : Path.Combine(Environment.GetEnvironmentVariable("XDG_STATE_HOME") is { Length: > 0 } x && Path.IsPathRooted(x) ? x
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "state"), "totk-recomp", "setup.json");
            if (!File.Exists(file)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            var dest = doc.RootElement.TryGetProperty("dest", out var d) ? d.GetString() : null;
            return IsInstall(dest) ? dest : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException) { return null; }
    }

    /// <summary>
    /// TOTK PC installs on this computer: the one set, the setup's record, then a walk of the usual places (Games,
    /// Desktop, Downloads, Documents, other drives, and Recomp Launcher's and Quiver Launcher's folders).
    /// </summary>
    public static List<string> FindInstalls(string? current, TimeSpan budget)
    {
        var r = new List<string>();
        void Add(string? d) { if (IsInstall(d) && !r.Contains(Path.GetFullPath(d!), StringComparer.OrdinalIgnoreCase)) r.Add(Path.GetFullPath(d!)); }
        Add(current);
        Add(SetupRecord());
        var starts = GameSearch.CommonFolders();
        starts.Insert(0, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TotK Recomp"));
        foreach (var d in GameSearch.Walk(starts.Where(Directory.Exists), IsInstall, budget)) Add(d);
        return r;
    }

    /// <summary>A TOTK PC install: totk-install.json next to the romfs (the program is totk or totk.exe).</summary>
    public static bool IsInstall(string? dir) => dir != null && File.Exists(Path.Combine(dir, "totk-install.json")) && TotkFiles.FindRomfs(dir) != null;

    /// <summary>The install folder for a path the player chose (the folder, its program, or its romfs).</summary>
    public static string? InstallFor(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (File.Exists(path)) path = Path.GetDirectoryName(path);
        for (var d = path; d != null; d = Path.GetDirectoryName(d))
            if (IsInstall(d)) return d;
        return null;
    }

    public static string? Program(string? install)
    {
        if (install == null) return null;
        foreach (var n in OperatingSystem.IsWindows() ? new[] { "totk.exe" } : ["totk", "totk.exe"])
            if (File.Exists(Path.Combine(install, n))) return Path.Combine(install, n);
        return null;
    }

    /// <summary>Profile folders (…/save/&lt;id&gt;, each with slot_NN) of the install and any folders added by hand.</summary>
    public List<string> Profiles()
    {
        var r = new List<string>();
        void Scan(string? dir, int depth)
        {
            if (dir == null || !Directory.Exists(dir) || depth > 3) return;
            try
            {
                if (Directory.EnumerateDirectories(dir, "slot_*").Any(s => File.Exists(Path.Combine(s, "progress.sav")))) { if (!r.Any(x => SafeFiles.SamePath(x, dir))) r.Add(dir); return; }
                foreach (var sub in Directory.EnumerateDirectories(dir)) Scan(sub, depth + 1);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        if (Settings.InstallFolder != null) Scan(Path.Combine(ProfileFolder(Settings.InstallFolder), "save"), 1);
        foreach (var f in Settings.SaveFolders) Scan(f, 0);
        return r.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static List<TotkSlot> SlotsOf(string profile)
    {
        var r = new List<TotkSlot>();
        try
        {
            foreach (var s in Directory.EnumerateDirectories(profile, "slot_*").Where(d => SlotFiles.IsSlotName(Path.GetFileName(d))).Order(StringComparer.Ordinal))
            {
                var p = Path.Combine(s, "progress.sav");
                if (!File.Exists(p)) continue;
                string? place = null;
                try
                {
                    var cap = Path.Combine(s, "caption.sav");
                    if (File.Exists(cap)) place = TotkSave.Load(cap).FirstString64();
                }
                catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException) { }
                r.Add(new TotkSlot(Path.GetFileName(s), s, File.GetLastWriteTimeUtc(p), place));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return r;
    }

    /// <summary>
    /// The install's profile folder, as the game chooses it: "profile_dir" in totk.ini (or TOTK_PROFILE_DIR, which
    /// wins), from the program's folder when it isn't a whole path; else profile/ beside the program.
    /// </summary>
    public static string ProfileFolder(string install)
    {
        var own = Environment.GetEnvironmentVariable("TOTK_PROFILE_DIR");
        try
        {
            var ini = Path.Combine(install, "totk.ini");
            if (string.IsNullOrEmpty(own) && File.Exists(ini))
                foreach (var line in File.ReadLines(ini))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0 || line.TrimStart() is ['#' or ';', ..]) continue;
                    var key = line[..eq].Trim();
                    if (key.StartsWith("TOTK_", StringComparison.OrdinalIgnoreCase)) key = key[5..];
                    if (key.Equals("profile_dir", StringComparison.OrdinalIgnoreCase)) own = line[(eq + 1)..].Trim().Trim('"');
                }
            if (!string.IsNullOrEmpty(own)) return Path.GetFullPath(Path.Combine(install, own));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        return Path.Combine(install, "profile");
    }

    /// <summary>
    /// The game writes a save through folders in &lt;profile&gt;/save-tx (its runtime/fs_host.c, the same in every version so
    /// far): new (being copied), ready-&lt;n&gt; (whole, not in its place yet) and old (the one it replaces). One of them there
    /// is a save not finished: the game's next start finishes or drops it, and would write over a change made before. "work"
    /// is only the game's working copy: it stays when the game closes, and the next start makes it anew from the save.
    /// <paramref name="slotFolder"/> is a slot of the profile: &lt;profile&gt;/save/&lt;id&gt;/slot_NN.
    /// </summary>
    public static bool Unfinished(string slotFolder)
    {
        var profile = Path.GetFullPath(slotFolder);
        for (int i = 0; i < 3 && profile != null; i++) profile = Path.GetDirectoryName(profile);
        if (profile == null) return false;
        var tx = Path.Combine(profile, "save-tx");
        try { return SafeFiles.DeadLink(tx) != null || Directory.EnumerateDirectories(tx).Any(d => Path.GetFileName(d) != "work"); }
        catch (DirectoryNotFoundException) { return false; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return true; }  // (can't tell)
    }

    /// <summary>Is the TOTK PC recomp running (any copy, also the Windows one under Wine or Proton)?</summary>
    public static bool GameRunning() => RunningPrograms.Any("totk");

    // ------------------------------------------------------------------ reading

    public async Task RefreshAsync()
    {
        await reading.WaitAsync();
        try
        {
            var r = await Task.Run(ReadNow);
            Dispatcher.UIThread.Post(() =>
            {
                (Linked, Profile, Slots, Slot, Save, Error, SaveDone, QuestStep, Position) = r;
                watcher.Watch(Slot?.Folder);
                Changed?.Invoke();
            });
        }
        finally { reading.Release(); }
    }

    (bool, string?, List<TotkSlot>, TotkSlot?, TotkSave?, string?, HashSet<string>, Dictionary<string, string>, double[]?) ReadNow()
    {
        var profiles = Profiles();
        var profile = profiles.FirstOrDefault(p => string.Equals(p, Settings.SelectedProfile, StringComparison.OrdinalIgnoreCase)) ?? profiles.FirstOrDefault();
        if (profile == null) return (false, null, [], null, null, null, [], [], null);
        SafeFiles.PutBackAll(profile, () => GameRunning() || Unfinished(Path.Combine(profile, "slot_00")) ? "busy" : null);
        var slots = SlotsOf(profile);
        var slot = slots.FirstOrDefault(s => s.Name == Settings.SelectedSlot) ?? slots.OrderByDescending(s => s.Modified).FirstOrDefault();
        if (slot == null) return (false, profile, slots, null, null, null, [], [], null);
        try
        {
            var save = TotkSave.Load(Path.Combine(slot.Folder, "progress.sav"));
            var (done, steps) = Evaluate(save, Data);
            var pos = save.Vector3("PlayerStatus.SavePos");
            return (true, profile, slots, slot, save, null, done, steps, pos == null ? null : [pos[0], pos[1], pos[2]]);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            return (false, profile, slots, slot, null, e.Message, [], [], null);
        }
    }

    /// <summary>What a save says is done, and each quest's current step.</summary>
    public static (HashSet<string> done, Dictionary<string, string> steps) Evaluate(TotkSave s, TotkData? d)
    {
        var done = new HashSet<string>();
        var steps = new Dictionary<string, string>();
        if (d == null) return (done, steps);
        uint clear = Mm3.Hash("Clear");
        foreach (var x in d.Shrines) if (s.Enum("DungeonState." + x.Id) == clear) done.Add("shrine:" + x.Id);
        foreach (var x in d.Lightroots) if (s.Bool("IsVisitLocation." + x.Id)) done.Add("lightroot:" + x.Id);
        foreach (var x in d.Towers) if (s.Bool("IsActivateCannon." + x.Id)) done.Add("tower:" + x.Id);
        foreach (var x in d.Places) if (s.Bool("IsVisitLocation." + x.Id)) done.Add("place:" + x.Id);
        foreach (var k in d.Koroks)
            if (k.Kind == "hidden" ? s.Bool("IsAppearKorok." + k.Id) : s.Enum("KorokCarryProgress." + k.Id) == clear) done.Add("korok:" + k.Id);
        uint photo = Mm3.Hash("TakePhoto"), buy = Mm3.Hash("Buy");
        foreach (var c in d.Compendium)
            if (s.Enum($"PictureBookData.{c.Id}.State") is uint v && (v == photo || v == buy)) done.Add("book:" + c.Id);
        foreach (var q in d.Quests)
        {
            if (q.State == 0 || s.Enum(q.State) is not uint v) continue;
            var step = q.Steps.FirstOrDefault(n => Mm3.Hash(n) == v);
            if (step != null) steps[q.Id] = step;
            if (v == (q.DoneValue == 0 ? Mm3.Hash("Complete") : q.DoneValue)) done.Add("quest:" + q.Id);
        }
        return (done, steps);
    }

    // ------------------------------------------------------------------ what the save holds

    public int Hearts => (Save?.Int("PlayerStatus.MaxLife") ?? 0) / 4;
    public double Stamina => (Save?.Float("PlayerStatus.MaxStamina") ?? 0) / 1000.0;
    public int Rupees => Save?.Int("PlayerStatus.CurrentRupee") ?? 0;
    public double? Energy => Save?.Float("PlayerStatus.MaxEnergy") is float e ? e : Save?.Int("PlayerStatus.MaxEnergy");

    public sealed record PouchItem(string Id, int Count, int Life, int Index, bool Equipped, string[] Effects);

    /// <summary>A pouch (Weapon, Bow, Arrow, Shield, Armor, Material, Food, KeyItem, SpecialParts) as the save holds it.</summary>
    public List<PouchItem> Pouch(string cat)
    {
        var s = Save;
        if (s == null) return [];
        var names = s.Strings($"Pouch.{cat}.Content.Name");
        var stock = s.Ints($"Pouch.{cat}.Content.StockNum");
        var life = s.Ints($"Pouch.{cat}.Content.Life");
        var equipped = new HashSet<int>();
        if (cat == "Armor")
            foreach (var part in new[] { "Head", "Upper", "Bottom" })
                if (s.Int($"Pouch.Armor.EquipIndexes.{part}") is int i) equipped.Add(i);
                else if (s.Ints($"Pouch.Armor.EquipIndexes.{part}") is { Length: > 0 } a) equipped.Add(a[0]);
        if (s.Ints($"Pouch.{cat}.EquipIndex") is { Length: > 0 } e) equipped.Add(e[0]);
        else if (s.Int($"Pouch.{cat}.EquipIndex") is int ei) equipped.Add(ei);
        var r = new List<PouchItem>();
        for (int i = 0; i < names.Length; i++)
        {
            if (string.IsNullOrEmpty(names[i])) continue;
            r.Add(new PouchItem(names[i], i < stock.Length ? stock[i] : 1, i < life.Length ? life[i] : 0, i, equipped.Contains(i), []));
        }
        return r;
    }

    public void Dispose() => watcher.Dispose();
}

/// <summary>Checklist ticks of the game on screen: what the save says and what was ticked by hand.</summary>
public interface IChecks
{
    bool IsDone(string key);
    bool FromSave(string key);
    void ToggleManual(string key);
}
