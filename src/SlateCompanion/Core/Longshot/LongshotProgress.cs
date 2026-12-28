using System.Diagnostics;
using System.Text.Json;
using Avalonia.Threading;
using SlateCompanion.Totk;

namespace SlateCompanion.Longshot;

/// <summary>The Longshot side's own settings (longshot/settings.json in the app's folder).</summary>
public sealed class LongshotSettings
{
    public string? InstallFolder { get; set; }          // the Longshot install (Longshot and builds/, from Recomp Launcher or the Longshot Launcher)
    public Dictionary<string, string> PickedProfiles { get; set; } = [];    // the profile picked by hand for an install (none: the one its launcher plays with)
    public string? Profile { get; set; }                // up to 1.2.1: one profile picked for every install (moved to PickedProfiles)
    public List<string> ExtraProfiles { get; set; } = [];       // profiles added by hand
    public string? SelectedAccount { get; set; }        // the save id folder in use (null: the first)
    public string LastView { get; set; } = "home";
    public bool HideDone { get; set; }
    public bool UseClearSkies { get; set; }
    public string? ClearSkiesProgram { get; set; }
    public string? ClearSkiesPreset { get; set; }
    /// <summary>Play through Clear Skies' launcher (--game longshot): off until a Clear Skies with Longshot support is out.</summary>
    public bool ClearSkiesLongshot { get; set; }
    public bool MinimizeOnPlay { get; set; }
    public List<string> ExtraInstalls { get; set; } = [];       // installs added by hand on Play
    public List<string> HiddenInstalls { get; set; } = [];      // installs taken off Play's list (nothing deleted)
    public Dictionary<string, string> InstallNames { get; set; } = [];
    // the map: categories switched off (list ids), the age shown (null: both), only what's not ticked, the sheet open
    public List<string> MapOff { get; set; } = [];
    public string? MapAge { get; set; }
    public bool MapTodoOnly { get; set; }
    public string? MapSheet { get; set; }
}

/// <summary>
/// Ocarina of Time on Longshot: the checklists are ticked by hand (the saves aren't read: their format is the game's
/// own and isn't known), and the save slots are only listed, for the status line and the Save files screen. Keys are
/// "&lt;list&gt;:&lt;id&gt;" from <see cref="OotChecklists"/>. Changed is raised on the UI thread.
/// </summary>
public sealed class LongshotProgress : IChecks, IDisposable
{
    readonly string folder;
    readonly SaveWatcher watcher = new();
    readonly Lock gate = new();
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public LongshotSettings Settings { get; private set; }
    public HashSet<string> Manual { get; }
    public string Folder => folder;
    /// <summary>The game's own maps, made from the player's copy of Longshot (on this PC only).</summary>
    public LongshotGameMaps GameMaps { get; }

    /// <summary>Loads the game's maps, or starts making them if they're missing or the game was updated (SLATE_NO_GAME_MAPS: never).</summary>
    public void PrepareGameMaps()
    {
        if (GameMaps.State == "building" || Environment.GetEnvironmentVariable("SLATE_NO_GAME_MAPS") != null) return;
        GameMaps.RefreshNames(Install);
        if (GameMaps.Loaded != null && GameMaps.Loaded.Stamp == LongshotGameMaps.StampOf(Install)) return;
        if (!GameMaps.Load(Install) && Install != null) GameMaps.Start(Install);
    }
    public string BackupRoot => Path.Combine(folder, "backups");
    public LongshotNames Names { get; }

    /// <summary>What was read last, and of which profile. Nothing of it is shown once another profile is in use, or it can't be told which.</summary>
    (string? profile, string? account, List<LongshotSlot> slots) read = (null, null, []);
    bool Current => read.profile != null && read.profile == Playing;
    public string? Account => Current ? read.account : null;
    public List<LongshotSlot> Slots => Current ? read.slots : [];
    /// <summary>The profile in use, or null when it can't be told.</summary>
    string? Playing => ProfileUnknown ? null : Profile;
    Timer? look;  // (the profile can change in the launcher: looked at every two seconds)
    public LongshotSlot? Newest => Slots.OrderByDescending(s => s.Modified).FirstOrDefault();
    public event Action? Changed;

    public LongshotProgress(string appFolder)
    {
        folder = Path.Combine(appFolder, "longshot");
        Directory.CreateDirectory(folder);
        Settings = Read<LongshotSettings>("settings") ?? new LongshotSettings();
        Manual = new HashSet<string>(Read<List<string>>("checks") ?? []);
        // 1.2.1 and older kept one pick for every install: it stays with the install it was made for
        if (Settings.Profile is { Length: > 0 } picked)
            try { SaveSettings(x => { x.PickedProfiles[x.InstallFolder ?? ""] = picked; x.Profile = null; }); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Warn("longshot/settings.json couldn't be written: " + e.Message); }  // (in use as it is; written with the next change)
        Names = new LongshotNames(Path.Combine(folder, "names"));
        GameMaps = new LongshotGameMaps(folder);
        watcher.Changed += () => _ = RefreshAsync();
    }

    T? Read<T>(string key)
    {
        var p = Path.Combine(folder, key + ".json");
        try { return File.Exists(p) ? JsonSerializer.Deserialize<T>(File.ReadAllText(p), Json) : default; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { Log.Warn($"longshot/{key}.json couldn't be read: {e.Message}"); return default; }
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

    public void SaveSettings(Action<LongshotSettings> change)
    {
        lock (gate)
        {
            change(Settings);
            // (a profile picked while no copy of Longshot was chosen goes with the one chosen next)
            if (Settings.InstallFolder is { Length: > 0 } install && Settings.PickedProfiles.Remove("", out var early)) Settings.PickedProfiles.TryAdd(install, early);
            Write("settings", Settings);
        }
    }

    public bool IsDone(string key) => Manual.Contains(key);
    public bool FromSave(string key) => false;
    public void ToggleManual(string key)
    {
        lock (gate) { if (!Manual.Remove(key)) Manual.Add(key); Write("checks", Manual.ToList()); }
        Changed?.Invoke();
    }

    /// <summary>Several ticks set at once (a whole group ticked or cleared).</summary>
    public void SetMany(IEnumerable<string> keys, bool done)
    {
        lock (gate)
        {
            foreach (var k in keys) if (done) Manual.Add(k); else Manual.Remove(k);
            Write("checks", Manual.ToList());
        }
        Changed?.Invoke();
    }

    // ------------------------------------------------------------------ the install and its profile

    public string? Install => LongshotInstall.IsInstall(Settings.InstallFolder) ? Path.GetFullPath(Settings.InstallFolder!) : null;

    /// <summary>The profile the install's own launcher plays with: what Play uses unless the player picked another.</summary>
    public string AutomaticProfile => KnownAutomatic ?? LongshotInstall.OldProfile();

    /// <summary>The same, or null when it can't be told.</summary>
    public string? KnownAutomatic => LongshotInstall.LauncherProfile(Install);

    /// <summary>
    /// Which profile the game is played with can't be told: the install doesn't say it in a way known here, and the player
    /// picked none. Nothing is started or changed until they do.
    /// </summary>
    public bool ProfileUnknown => PickedProfile == null && KnownAutomatic == null;

    /// <summary>The profile the player picked by hand for this install, or null (automatic).</summary>
    public string? PickedProfile
    {
        get
        {
            lock (gate)
            {
                var folder = Settings.InstallFolder ?? "";
                return Settings.PickedProfiles.TryGetValue(folder, out var p) ? p
                    : folder.Length > 0 ? Settings.PickedProfiles.FirstOrDefault(x => x.Key.Length > 0 && LongshotInstall.SamePath(x.Key, folder)).Value : null;
            }
        }
    }

    /// <summary>The one profile Play, the saves, the settings and the "is it running" check all use.</summary>
    public string Profile => PickedProfile ?? AutomaticProfile;

    /// <summary>Picks a profile for this install only (null: automatic again).</summary>
    public void PickProfile(string? profile) => SaveSettings(x =>
    {
        var folder = x.InstallFolder ?? "";
        foreach (var k in x.PickedProfiles.Keys.Where(k => k == folder || (k.Length > 0 && folder.Length > 0 && LongshotInstall.SamePath(k, folder))).ToList()) x.PickedProfiles.Remove(k);
        if (profile != null) x.PickedProfiles[folder] = profile;
        x.SelectedAccount = null;
    });

    /// <summary>Profiles to choose from: the one in use, the launcher's, the older one if it's there, and those added or picked by hand.</summary>
    public List<string> Profiles()
    {
        var r = new List<string>();
        void Add(string? d) { if (d != null && LongshotInstall.IsProfile(d) && !r.Any(x => LongshotInstall.SamePath(x, d))) r.Add(Path.GetFullPath(d)); }
        Add(PickedProfile);
        if (Install is { } dir && LongshotInstall.LauncherProfile(dir) == null) Add(Path.Combine(dir, "profile"));
        Add(AutomaticProfile);
        if (Install is { } i && !LongshotInstall.FromRecompLauncher(i) && LongshotLauncher.Of(i) is { } launcher)
            foreach (var d in LongshotLauncher.Profiles(launcher)) Add(d);
        foreach (var d in LongshotInstall.OldProfiles()) Add(d);
        foreach (var d in Settings.ExtraProfiles) Add(d);
        foreach (var d in Settings.PickedProfiles.Values) Add(d);
        return r;
    }

    /// <summary>
    /// Of the profile in use, the launcher's and the older one of Recomp Launcher's Longshot: those with saves, when the
    /// newest was written, and how many slots there are. (Two of them: the player may be looking for a save in the other.)
    /// </summary>
    public List<(string Profile, DateTime Newest, int Slots)> ProfilesWithSaves()
    {
        var r = new List<(string Profile, DateTime Newest, int Slots)>();
        var install = Install;
        foreach (var d in (string[])[Profile, AutomaticProfile, .. install != null && LongshotInstall.FromRecompLauncher(install) ? LongshotInstall.OldProfiles() : []])
        {
            // (one saves folder that two profiles share through a link is one place)
            if (r.Any(x => LongshotInstall.SamePath(x.Profile, d) || LongshotInstall.SamePath(LongshotInstall.SaveRoot(x.Profile, install), LongshotInstall.SaveRoot(d, install)))) continue;
            var slots = LongshotSaves.Accounts(LongshotInstall.SaveRoot(d, install)).SelectMany(LongshotSaves.Slots).ToList();
            if (slots.Count > 0) r.Add((d, slots.Max(s => s.Modified), slots.Count));
        }
        return r;
    }

    /// <summary>Why the saves shown must not be changed now: Longshot is using the profile they are in. Null: they can be.</summary>
    public string? Busy() => ProfileUnknown ? "Choose the profile you play with first." : LongshotSaves.Busy(SaveRoot, Sharing(SaveRoot));

    /// <summary>The profile in use, and every other one known whose saves are the same folder (through a link): a game playing any of them writes there.</summary>
    public List<string> Sharing(string saves) =>
        [Profile, .. Profiles().Where(d => !LongshotInstall.SamePath(d, Profile) && (SafeFiles.Within(saves, LongshotInstall.SaveRoot(d, Install)) || SafeFiles.Within(LongshotInstall.SaveRoot(d, Install), saves)))];

    public string SaveRoot => LongshotInstall.SaveRoot(Profile, Install);
    public List<string> Accounts() => ProfileUnknown ? [] : LongshotSaves.Accounts(SaveRoot);

    /// <summary>The save folder shown: the one chosen in <paramref name="accounts"/>, or the first.</summary>
    public string? Chosen(List<string> accounts) => accounts.FirstOrDefault(x => Path.GetFileName(x) == Settings.SelectedAccount) ?? accounts.FirstOrDefault();

    public bool Ready => Install != null;

    void Look()
    {
        // (an error in a timer would close the app)
        try { if (read.profile != Playing) _ = RefreshAsync(); }
        catch (Exception e) { if (!lookFailed) Log.Warn("Longshot's profile couldn't be looked at: " + e.Message); lookFailed = true; }
    }
    bool lookFailed;

    public async Task RefreshAsync()
    {
        lock (gate) look ??= new Timer(_ => Look(), null, 2000, 2000);
        var (profile, account, slots) = await Task.Run(() =>
        {
            var from = Playing;
            var a = from == null ? null : Chosen(LongshotSaves.Accounts(LongshotInstall.SaveRoot(from, Install)));
            SafeFiles.PutBackAll(a, Busy);
            return (from, a, a == null ? new List<LongshotSlot>() : LongshotSaves.Slots(a));
        });
        Dispatcher.UIThread.Post(() =>
        {
            read = (profile, account, slots);
            watcher.Watch(account);
            Changed?.Invoke();
        });
    }

    public void Dispose() { look?.Dispose(); watcher.Dispose(); }
}

/// <summary>
/// Graphics and HDR rows of a profile, read only: from Longshot's own "mod settings &lt;id&gt;" (which knows the
/// defaults), with settings.toml's written values over them. A change goes through "mod settings &lt;id&gt; --set",
/// never by editing the file, and only while the game is closed.
/// </summary>
public static class LongshotGraphics
{
    public sealed record Row(string Mod, string Key, string Label, string Value, bool IsDefault);

    /// <summary>The rows shown, in order: (mod, key, label).</summary>
    public static readonly (string mod, string key, string label)[] Shown =
    [
        ("system/graphics", "fullscreen", "Fullscreen"),
        ("system/graphics", "resolution", "Resolution"),
        ("system/graphics", "output_res", "Output resolution"),
        ("system/graphics", "dlss", "Upscaler"),
        ("system/graphics", "upscaling", "Upscaling filter"),
        ("system/graphics", "sharpness", "Sharpness"),
        ("system/graphics", "frame_generation", "Frame generation"),
        ("system/graphics", "frame_rate_cap", "Frame rate cap"),
        ("system/graphics", "vsync", "V-sync"),
        ("system/graphics", "reshade_preset", "Look (ReShade preset)"),
        ("system/hdr", "hdr", "HDR"),
        ("system/hdr", "hdr_paper_white", "HDR paper white (nits)"),
        ("system/hdr", "hdr_peak_brightness", "HDR peak brightness (nits)"),
        ("system/hdr", "hdr_contrast", "HDR contrast"),
    ];

    /// <summary>The rows; Longshot's program is asked when there is one (a few seconds at most), else only the file is read.</summary>
    public static List<Row> Read(string? program, string profile)
    {
        var values = new Dictionary<(string, string), (string v, bool def)>();
        // (a profile that isn't there yet is left for Longshot's first start to make: it brings older saves in then)
        if (program != null && LongshotInstall.IsProfile(profile))
            foreach (var mod in Shown.Select(s => s.mod).Distinct())
                if (Run(program, profile, ["mod", "settings", mod], 15) is (0, var output, _))
                    foreach (var (k, v, d) in ParseList(output)) values[(mod, k)] = (v, d);
        foreach (var ((mod, k), v) in ParseToml(Path.Combine(profile, "settings", "settings.toml"))) values[(mod, k)] = (v, false);
        return Shown.Where(s => values.ContainsKey((s.mod, s.key)))
            .Select(s => new Row(s.mod, s.key, s.label, values[(s.mod, s.key)].v, values[(s.mod, s.key)].def)).ToList();
    }

    /// <summary>Changes one row through Longshot ("mod settings &lt;mod&gt; --set key=value"). Null, or why not.</summary>
    public static string? Set(string? program, string profile, string mod, string key, string value)
    {
        if (program == null) return "Longshot's program wasn't found.";
        if (LongshotLocks.Busy(profile) is { } why) return why;
        if (string.IsNullOrWhiteSpace(value) || value.Contains('\n')) return "Type a value.";
        var (code, output, error) = Run(program, profile, ["mod", "settings", mod, "--set", $"{key}={value.Trim()}"], 20);
        if (code == 0) { Log.Info($"Longshot setting {mod} {key} changed"); return null; }
        var msg = (error + "\n" + output).Trim();
        var colon = msg.LastIndexOf(": ", StringComparison.Ordinal);
        return msg.Length == 0 ? $"Longshot refused it (exit code {code})." : Log.Scrub(colon > 0 && colon < msg.Length - 2 ? msg[(colon + 2)..] : msg);
    }

    /// <summary>"key = value" or "key = value (default)" lines.</summary>
    public static IEnumerable<(string key, string value, bool def)> ParseList(string text)
    {
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            int eq = line.IndexOf(" = ", StringComparison.Ordinal);
            if (eq <= 0) continue;
            var v = line[(eq + 3)..];
            bool def = v.EndsWith(" (default)", StringComparison.Ordinal);
            if (def) v = v[..^" (default)".Length];
            yield return (line[..eq], Unquote(v), def);
        }
    }

    /// <summary>The written values of settings.toml: ["mod"] sections of key = value (a small reader: no arrays or tables).</summary>
    public static Dictionary<(string mod, string key), string> ParseToml(string file)
    {
        var r = new Dictionary<(string, string), string>();
        try
        {
            if (!File.Exists(file)) return r;
            string? section = null;
            foreach (var raw in File.ReadLines(file))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                if (line.StartsWith('[') && line.EndsWith(']')) { section = Unquote(line[1..^1].Trim()); continue; }
                int eq = line.IndexOf('=');
                if (eq <= 0 || section == null) continue;
                r[(section, line[..eq].Trim())] = Unquote(line[(eq + 1)..].Trim());
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return r;
    }

    static string Unquote(string v) => v.Length >= 2 && v[0] == '"' && v[^1] == '"' ? v[1..^1] : v;

    /// <summary>Longshot's program run with --profile, for its own tools (no window, at most <paramref name="seconds"/>).</summary>
    public static (int code, string output, string error) Run(string program, string profile, string[] args, int seconds)
    {
        try
        {
            var psi = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(program)! };
            psi.ArgumentList.Add("--profile"); psi.ArgumentList.Add(profile);
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi)!;
            var o = p.StandardOutput.ReadToEndAsync();
            var e = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(seconds * 1000)) { try { p.Kill(true); } catch (Exception) { } return (-1, "", "Longshot didn't answer in time."); }
            return (p.ExitCode, o.Result, e.Result);
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or InvalidOperationException) { return (-1, "", ex.Message); }
    }
}
