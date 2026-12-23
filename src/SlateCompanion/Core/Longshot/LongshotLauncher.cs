using System.Text.Json;

namespace SlateCompanion.Longshot;

/// <summary>
/// The official Longshot Launcher's folders (LongshotLauncher's docs/paths.md): it has no recomplauncher.json. Its data
/// folder holds versions/&lt;id&gt; (Longshot's program, longshot_release.json, version.json and builds/default, as in a
/// Recomp Launcher install) and profiles/&lt;id&gt;. A portable launcher keeps it in Longshot/data beside itself, marked by
/// Longshot/.portable; an installed one in the account's application data. Only read: nothing is changed.
/// </summary>
public static class LongshotLauncher
{
    const string SettingsFile = "launcher-settings.json";

    /// <summary>A launcher's folders: Control has its settings and version list, Data its profiles and (usually) versions.</summary>
    public sealed record Home(string Control, string Data);

    static JsonElement? Json(string file)
    {
        try
        {
            if (!File.Exists(file)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
            return doc.RootElement.ValueKind == JsonValueKind.Object ? doc.RootElement.Clone() : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    static string? Str(JsonElement? o, string key) =>
        o is { } x && x.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;

    // ------------------------------------------------------------------ one version

    /// <summary>
    /// A version folder of the launcher's (or a copy of one): Longshot's program with the game it built
    /// (builds/&lt;build&gt;/longshot_build.json, with its "builder") or, before the first build, its release record.
    /// </summary>
    public static bool IsVersion(string dir)
    {
        if (LongshotInstall.Program(dir) is not { } program) return false;
        if (BuildFolders(dir).Any(b => Str(Json(Path.Combine(b, "longshot_build.json")), "builder") != null)) return true;
        var release = Json(Path.Combine(dir, "longshot_release.json"));
        return Str(release, "version") != null && Str(release, "program") is { } p && Path.GetFileNameWithoutExtension(p) == Path.GetFileNameWithoutExtension(program);
    }

    /// <summary>The built games of a version folder: builds/default first, then those made for a set of code mods, newest first.</summary>
    public static List<string> BuildFolders(string dir)
    {
        try
        {
            var builds = Path.Combine(dir, "builds");
            return !Directory.Exists(builds) ? [] : Directory.GetDirectories(builds).Where(b => File.Exists(Path.Combine(b, "longshot_build.json")))
                .OrderByDescending(b => Path.GetFileName(b) == "default").ThenByDescending(b => File.GetLastWriteTimeUtc(Path.Combine(b, "longshot_build.json"))).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>The release a version folder says it is (version.json, else the program's release record), or null.</summary>
    public static string? VersionName(string dir) =>
        Str(Json(Path.Combine(dir, "version.json")), "version") ?? Str(Json(Path.Combine(dir, "longshot_release.json")), "version");

    // ------------------------------------------------------------------ the launcher

    /// <summary>The installed launcher's folders for this account.</summary>
    static (string control, string data) InstalledPlaces()
    {
        var b = LongshotInstall.LocalFolder();
        return OperatingSystem.IsWindows() ? (Path.Combine(b, "LongshotLauncher"), Path.Combine(b, "Longshot", "data"))
            : (Path.Combine(b, "longshot", "launcher"), Path.Combine(b, "longshot"));
    }

    /// <summary>The installed (not portable) launcher, if it has been used on this account.</summary>
    public static Home? Installed()
    {
        var (control, data) = InstalledPlaces();
        return File.Exists(Path.Combine(control, SettingsFile)) || Directory.Exists(Path.Combine(data, "versions")) ? Open(control, data) : null;
    }

    static Home Open(string control, string data)
    {
        // a data folder of the player's own (Settings > Files and folders); one that's gone was left behind by a move
        var own = Str(Json(Path.Combine(control, SettingsFile)), "dataFolder");
        return new Home(control, own != null && Path.IsPathFullyQualified(own) && Directory.Exists(own) ? own : data);
    }

    /// <summary>The launcher whose own data this folder is: "Longshot" (with .portable), its "data", or an older portable layout's.</summary>
    public static Home? At(string dir)
    {
        try
        {
            var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(dir));
            var data = Path.Combine(dir, "data");
            if (name.Equals("Longshot", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(dir, ".portable")))
            {
                // (an earlier portable launcher kept everything in Longshot itself)
                bool older = !File.Exists(Path.Combine(data, SettingsFile))
                    && (File.Exists(Path.Combine(dir, "versions.json")) || File.Exists(Path.Combine(dir, "library.json")) || Directory.Exists(Path.Combine(dir, "profiles")));
                return older ? Open(dir, dir) : Open(data, data);
            }
            var (control, installed) = InstalledPlaces();
            if (LongshotInstall.SamePath(dir, control) || LongshotInstall.SamePath(dir, installed)
                || (OperatingSystem.IsWindows() && LongshotInstall.SamePath(data, installed))) return Installed();
            if (File.Exists(Path.Combine(dir, SettingsFile))) return Open(dir, dir);
            var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(dir));
            if (name == "data" && parent != null && File.Exists(Path.Combine(parent, ".portable")) && Path.GetFileName(parent).Equals("Longshot", StringComparison.OrdinalIgnoreCase)) return Open(dir, dir);
            if (name == "LongshotLauncher-data" && parent != null && File.Exists(Path.Combine(parent, "portable"))) return Open(dir, dir);
            if (name.EndsWith(".AppImage.home", StringComparison.Ordinal) && Directory.Exists(Path.Combine(dir, "versions"))) return Open(dir, dir);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The launcher whose program is in this folder: its data is in a folder beside the program, or the installed one's.</summary>
    static Home? Beside(string dir)
    {
        try
        {
            foreach (var sub in Directory.EnumerateDirectories(dir).Order(StringComparer.Ordinal))
                if (Path.GetFileName(sub) is var n && (n.Equals("Longshot", StringComparison.OrdinalIgnoreCase) || n == "LongshotLauncher-data" || n.EndsWith(".AppImage.home", StringComparison.Ordinal))
                    && At(sub) is { } h) return h;
            return File.Exists(Path.Combine(dir, "LongshotLauncher.exe")) || File.Exists(Path.Combine(dir, "LongshotLauncher.AppImage")) ? Installed() : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The launcher a chosen folder belongs to: the folder its program is in, its data folder, or a folder inside that.</summary>
    public static Home? ForFolder(string dir)
    {
        for (var d = dir; d != null; d = Path.GetDirectoryName(d))
            if (At(d) is { } h) return h;
        return Beside(dir);
    }

    static List<string> VersionRoots(Home h)
    {
        var r = new List<string>();
        void Add(string d) { if (Directory.Exists(d) && !r.Any(x => LongshotInstall.SamePath(x, d))) r.Add(Path.GetFullPath(d)); }
        if (Str(Json(Path.Combine(h.Control, SettingsFile)), "buildsFolder") is { } own) Add(Path.Combine(h.Control, own));
        Add(Path.Combine(h.Data, "versions"));
        Add(Path.Combine(h.Control, "versions"));
        return r;
    }

    /// <summary>The folders in a folder; none for one that can't be read (a version in another place is still found).</summary>
    static string[] Folders(string dir)
    {
        try { return Directory.GetDirectories(dir); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>The launcher's versions: its default one first, then the last updated.</summary>
    public static List<string> Versions(Home h)
    {
        try
        {
            var chosen = Str(Json(Path.Combine(h.Control, "library.json")), "default");
            DateTime Updated(string d) => File.GetLastWriteTimeUtc(Path.Combine(d, File.Exists(Path.Combine(d, "version.json")) ? "version.json" : "longshot_release.json"));
            return VersionRoots(h).SelectMany(Folders).Where(d => !Path.GetFileName(d).StartsWith('.') && LongshotInstall.IsInstall(d))
                .OrderByDescending(d => chosen != null && Str(Json(Path.Combine(d, "version.json")), "id") == chosen)
                .ThenByDescending(LongshotInstall.Built).ThenByDescending(Updated).ThenBy(d => d, StringComparer.Ordinal).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>The launcher a version folder belongs to (null: a copy on its own).</summary>
    public static Home? Of(string version)
    {
        var root = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(version)));
        if (root == null) return null;
        bool Has(Home? h) => h != null && VersionRoots(h).Any(r => LongshotInstall.SamePath(r, root));
        if (Path.GetDirectoryName(root) is { } data && At(data) is { } beside && Has(beside)) return beside;
        if (Installed() is { } installed && Has(installed)) return installed;
        // versions kept in a folder of the player's own: version.json names the launcher they belong to
        return Str(Json(Path.Combine(version, "version.json")), "home") is { } home && Path.IsPathFullyQualified(home) && At(home) is { } named && Has(named) ? named : null;
    }

    // ------------------------------------------------------------------ profiles

    /// <summary>The launcher's profile folders (default, p-1234abcd) that have a profile.json.</summary>
    public static List<string> Profiles(Home h)
    {
        try
        {
            var dir = Path.Combine(h.Data, "profiles");
            return !Directory.Exists(dir) ? [] : Directory.GetDirectories(dir).Where(d => IsProfileId(Path.GetFileName(d)) && File.Exists(Path.Combine(d, "profile.json")))
                .OrderByDescending(d => Path.GetFileName(d) == "default").ThenBy(d => d, StringComparer.Ordinal).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    static bool IsProfileId(string id) => id == "default" || (id.Length == 10 && id.StartsWith("p-", StringComparison.Ordinal) && id[2..].All(char.IsAsciiHexDigitLower));

    /// <summary>The Longshot Launcher's settings are there but can't be read (damaged, or being written): its choice can't be told.</summary>
    public static bool SettingsUnreadable(string version) => Of(version) is { } h && File.Exists(Path.Combine(h.Control, SettingsFile)) && Json(Path.Combine(h.Control, SettingsFile)) == null;

    /// <summary>
    /// The profile a version is played with, chosen as Longshot chooses it: the launcher's start-up profile, the last
    /// one used, then Default. A copy on its own has profile/ beside builds/.
    /// </summary>
    public static string ProfileFor(string version)
    {
        if (Of(version) is not { } h) return Path.Combine(version, "profile");
        var settings = Json(Path.Combine(h.Control, SettingsFile));
        var have = Profiles(h);
        foreach (var id in new[] { Str(settings, "startupProfile"), Str(settings, "currentProfile"), "default" })
            if (have.FirstOrDefault(p => Path.GetFileName(p) == id) is { } p) return p;
        return have.FirstOrDefault() ?? Path.Combine(h.Data, "profiles", "default");
    }
}
