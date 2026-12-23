using System.Diagnostics;
using System.Text.Json;

namespace SlateCompanion.Longshot;

/// <summary>
/// Longshot (Ocarina of Time, the Switch 2 game recompiled for PC): its install, found by Recomp Launcher's manifest
/// (recomplauncher.json, "name": "Longshot") or as a version of the official Longshot Launcher's
/// (<see cref="LongshotLauncher"/>), and its profiles (a folder with profile.json, settings/, saves/ and the
/// lock files the game holds while it runs). The manifest's "start" says which profile it plays, and its "folders"
/// where older versions kept saves. Nothing here writes to the install or a profile.
/// </summary>
public static class LongshotInstall
{
    const string Manifest = "recomplauncher.json";

    static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>The self-test's own {config} and {local}, so it never looks at the player's.</summary>
    internal static (string config, string local)? TestFolders;

    /// <summary>The manifest's {config}: XDG_CONFIG_HOME or ~/.config; on Windows the roaming AppData folder.</summary>
    public static string ConfigFolder()
    {
        if (TestFolders is { } test) return test.config;
        if (OperatingSystem.IsWindows()) return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var x = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        return !string.IsNullOrEmpty(x) && Path.IsPathRooted(x) ? x : Path.Combine(Home, ".config");
    }

    /// <summary>The manifest's {local}: XDG_DATA_HOME or ~/.local/share; on Windows the local AppData folder.</summary>
    public static string LocalFolder()
    {
        if (TestFolders is { } test) return test.local;
        if (OperatingSystem.IsWindows()) return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var x = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        return !string.IsNullOrEmpty(x) && Path.IsPathRooted(x) ? x : Path.Combine(Home, ".local", "share");
    }

    /// <summary>The profile Recomp Launcher's Longshot had before 4.2.0: {config}/Longshot.</summary>
    public static string OldProfile() => Path.Combine(ConfigFolder(), "Longshot");

    /// <summary>
    /// The profiles Slate Companion up to 1.2.1 started any Recomp Launcher Longshot with, whatever its manifest said, so
    /// saves can be there: {config}/Longshot, and on Windows the local AppData folder's when that one wasn't there.
    /// </summary>
    public static List<string> OldProfiles() =>
        OperatingSystem.IsWindows() ? [OldProfile(), Path.Combine(LocalFolder(), "Longshot")] : [OldProfile()];

    /// <summary>
    /// The profile the installed manifest starts Longshot with ("start"."args": --profile, then {config}/Longshot up to
    /// 4.1.0 and {install}/profile since 4.2.0), its placeholders not filled in; null when it names none.
    /// </summary>
    static string? StartTemplate(string? install)
    {
        try
        {
            var m = install == null ? null : Path.Combine(install, Manifest);
            if (m == null || !File.Exists(m)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllBytes(m));
            if (!doc.RootElement.TryGetProperty("start", out var start) || !start.TryGetProperty("args", out var list) || list.ValueKind != JsonValueKind.Array) return null;
            var args = list.EnumerateArray().Select(a => a.ValueKind == JsonValueKind.String ? a.GetString()! : "").ToList();
            int at = args.IndexOf("--profile");
            var t = at >= 0 ? args.ElementAtOrDefault(at + 1) : args.FirstOrDefault(a => a.StartsWith("--profile=", StringComparison.Ordinal))?["--profile=".Length..];
            return string.IsNullOrEmpty(t) ? null : t.TrimEnd('/');
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException) { return null; }
    }

    /// <summary>
    /// The profile an install's own launcher plays with: what Recomp Launcher's manifest starts it with, or the Longshot
    /// Launcher's choice. {config}/Longshot when there's no install, or its manifest names no profile.
    /// </summary>
    public static string LauncherProfile(string? install)
    {
        if (install == null) return OldProfile();
        if (!FromRecompLauncher(install)) return LongshotLauncher.ProfileFor(install);
        return StartTemplate(install) is { } t && Expand(Path.IsPathRooted(t) || t.StartsWith('{') ? t : "{install}/" + t, install) is { } p ? p : OldProfile();
    }

    /// <summary>A manifest path with its {config}, {local} and {install} filled in (other placeholders: null).</summary>
    public static string? Expand(string template, string? install)
    {
        if (install == null && template.Contains("{install}")) return null;
        if (template.Replace("{config}", "").Replace("{local}", "").Replace("{install}", "").Contains('{')) return null;
        var s = template.Replace("{config}", ConfigFolder()).Replace("{local}", LocalFolder()).Replace("{install}", install);
        return Path.GetFullPath(s.Replace('/', Path.DirectorySeparatorChar));
    }

    /// <summary>A Longshot install: recomplauncher.json naming Longshot next to its program, or a Longshot Launcher version.</summary>
    public static bool IsInstall(string? dir)
    {
        if (dir == null) return false;
        try
        {
            var m = Path.Combine(dir, Manifest);
            if (Program(dir) == null) return false;
            if (!File.Exists(m)) return LongshotLauncher.IsVersion(dir);
            using var doc = JsonDocument.Parse(File.ReadAllBytes(m));
            return doc.RootElement.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String && n.GetString() == "Longshot";
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Installed by Recomp Launcher (it has the manifest), not by the official Longshot Launcher.</summary>
    public static bool FromRecompLauncher(string? dir) => dir != null && File.Exists(Path.Combine(dir, Manifest));

    /// <summary>The folder of the built game: builds/default (in a Longshot Launcher version without one, a build made for code mods).</summary>
    public static string BuildFolder(string dir) =>
        (FromRecompLauncher(dir) ? null : LongshotLauncher.BuildFolders(dir).FirstOrDefault()) ?? Path.Combine(dir, "builds", "default");

    /// <summary>The game has been built from the player's copy (longshot_build.json is in its build folder).</summary>
    public static bool Built(string? dir) => dir != null && File.Exists(Path.Combine(BuildFolder(dir), "longshot_build.json"));

    /// <summary>The program that starts the game: Longshot.exe on Windows, Longshot (or Longshot.x86_64, the Longshot Launcher's) elsewhere.</summary>
    public static string? Program(string? dir)
    {
        if (dir == null) return null;
        // (SLATECOMPANION_FAKE_GAMES=1: the tests' stand-in, a Longshot.cmd script, counts on Windows)
        foreach (var n in OperatingSystem.IsWindows() ? Environment.GetEnvironmentVariable("SLATECOMPANION_FAKE_GAMES") == "1" ? new[] { "Longshot.exe", "Longshot.cmd" } : ["Longshot.exe"] : ["Longshot", "Longshot.x86_64", "Longshot.exe"])
            if (File.Exists(Path.Combine(dir, n))) return Path.Combine(dir, n);
        return null;
    }

    /// <summary>
    /// The install folder for a path the player chose: the folder, its program or a folder inside it (the built game's), or
    /// the Longshot Launcher's own folder, for the version it plays by default.
    /// </summary>
    public static string? InstallFor(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (File.Exists(path)) path = Path.GetDirectoryName(path);
        for (var d = path; d != null; d = Path.GetDirectoryName(d))
            if (IsInstall(d)) return d;
        return path != null && Directory.Exists(path) && LongshotLauncher.ForFolder(Path.GetFullPath(path)) is { } launcher ? LongshotLauncher.Versions(launcher).FirstOrDefault() : null;
    }

    /// <summary>The version the install's builder reports in its build folder (longshot_version.txt), or null.</summary>
    public static string? Version(string? dir)
    {
        try
        {
            if (dir == null) return null;
            var f = Path.Combine(BuildFolder(dir), "longshot_version.txt");
            // "version=v4.0.0" (key=value lines); an older file may hold the version alone
            var lines = File.Exists(f) ? File.ReadLines(f).Select(l => l.Trim()).Where(l => l.Length > 0).ToList() : [];
            var v = lines.FirstOrDefault(l => l.StartsWith("version=", StringComparison.Ordinal))?["version=".Length..] ?? (lines.FirstOrDefault() is { } first && !first.Contains('=') ? first : null);
            if (v == null && !FromRecompLauncher(dir)) v = LongshotLauncher.VersionName(dir);
            v = v?.TrimStart('v');
            return string.IsNullOrEmpty(v) ? null : v.Length > 40 ? v[..40] : v;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// Longshot installs on this computer: the one set, then Recomp Launcher's library and a walk of the usual places
    /// (Games, Desktop, Downloads, Documents, other drives), with every version of a Longshot Launcher found there or installed.
    /// </summary>
    public static List<string> FindInstalls(string? current, TimeSpan budget)
    {
        var r = new List<string>();
        void Add(string? d) { if (IsInstall(d) && !r.Any(x => SamePath(x, d))) r.Add(Path.GetFullPath(d!)); }
        Add(current);
        void AddAll(LongshotLauncher.Home? h) { if (h != null) foreach (var d in LongshotLauncher.Versions(h)) Add(d); }
        // (a portable launcher's versions are deeper than the walk goes: its data folder is enough to list them)
        foreach (var d in GameSearch.Walk(GameSearch.CommonFolders(), d => IsInstall(d) || LongshotLauncher.At(d) != null, budget))
            if (IsInstall(d)) Add(d); else AddAll(LongshotLauncher.At(d));
        AddAll(LongshotLauncher.Installed());
        return r;
    }

    /// <summary>A profile folder: profile.json, or a settings or saves folder the game made.</summary>
    public static bool IsProfile(string? dir) => dir != null && Directory.Exists(dir)
        && (File.Exists(Path.Combine(dir, "profile.json")) || Directory.Exists(Path.Combine(dir, "saves")) || File.Exists(Path.Combine(dir, ".longshot.lock")));

    /// <summary>
    /// Where a profile keeps its saves (the folder with one folder per save id): &lt;profile&gt;/saves/save, or, while that
    /// isn't there, the first older place the manifest's "folders"."saves" lists that is. Always the profile's own: a
    /// place in another profile isn't taken, though the manifest lists the places of both.
    /// </summary>
    public static string SaveRoot(string profile, string? install)
    {
        var own = Path.Combine(profile, "saves", "save");
        if (Directory.Exists(own)) return own;
        const string old = "{config}/Longshot";
        var start = StartTemplate(install) ?? old;
        bool isOld = SamePath(profile, OldProfile());
        foreach (var (_, cond) in ManifestSaveFolders(install))
        {
            // (the manifest names its own profiles: another one has the same layout under it)
            var under = new[] { start, old }.FirstOrDefault(t => cond?.StartsWith(t + "/", StringComparison.Ordinal) == true);
            var p = under != null ? Path.GetFullPath(Path.Combine(profile, cond![(under.Length + 1)..].Replace('/', Path.DirectorySeparatorChar)))
                : isOld && cond?.StartsWith("{local}/", StringComparison.Ordinal) == true ? Expand(cond, install) : null;  // ({local}/longshot is only the old profile's older place)
            if (p != null && Directory.Exists(p)) return p;
        }
        return own;
    }

    static readonly (string path, string? cond)[] DefaultSaveFolders =
    [
        ("{config}/Longshot/saves/save", "{config}/Longshot/saves/save"),
        ("{local}/longshot/save", "{local}/longshot/save"),
        ("{config}/Longshot/save", "{config}/Longshot/save"),
        ("{config}/Longshot/saves/save", null),
    ];

    static List<(string path, string? cond)> ManifestSaveFolders(string? install)
    {
        try
        {
            var m = install == null ? null : Path.Combine(install, Manifest);
            if (m == null || !File.Exists(m)) return [.. DefaultSaveFolders];
            using var doc = JsonDocument.Parse(File.ReadAllBytes(m));
            if (!doc.RootElement.TryGetProperty("folders", out var f) || !f.TryGetProperty("saves", out var s) || s.ValueKind != JsonValueKind.Array) return [.. DefaultSaveFolders];
            var r = new List<(string, string?)>();
            foreach (var e in s.EnumerateArray())
                if (e.TryGetProperty("path", out var p) && p.GetString() is { } ps)
                    r.Add((ps, e.TryGetProperty("if", out var c) ? c.GetString() : null));
            return r.Count > 0 ? r : [.. DefaultSaveFolders];
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException) { return [.. DefaultSaveFolders]; }
    }

    /// <summary>The same folder or file, also when one of the paths goes through a link (/home is a link to /var/home on some Linux systems).</summary>
    public static bool SamePath(string? a, string? b) => a != null && b != null && (Same(a, b) || Same(Real(a), Real(b)));

    static bool Same(string a, string b) => string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    /// <summary>A path with the links on its way followed.</summary>
    static string Real(string path)
    {
        var full = Path.GetFullPath(path);
        try
        {
            for (int links = 0; links < 40; links++)
            {
                var root = Path.GetPathRoot(full) ?? "";
                var parts = full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
                string at = root;
                int i = 0;
                string? target = null;
                for (; i < parts.Length && target == null; i++) target = new DirectoryInfo(at = Path.Combine(at, parts[i])).LinkTarget;
                if (target == null) return full;
                full = Path.GetFullPath(Path.Combine([Path.GetDirectoryName(at)!, target, .. parts[i..]]));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return full;
    }

    /// <summary>What an exit code of Longshot's means, in plain words (null: not one it explains).</summary>
    public static string? ExitMessage(int code, string? install = null) => code switch
    {
        120 when install != null && !FromRecompLauncher(install) => "Longshot isn't built yet. Open the Longshot Launcher and build this version there: it builds the game from your own copy (10 to 20 minutes the first time).",
        120 => "Longshot isn't built yet. Open Recomp Launcher's page for the game and run Easy Setup: it builds the game from your own copy (10 to 20 minutes the first time).",
        121 => $"Longshot couldn't build or update the game, or start it. The reason is in its update log ({UpdateLog(install)} in the game's folder).",
        123 => "Longshot is already running for this profile. Close the game, or wait for its build to finish, then press Play again.",
        _ => null,
    };

    /// <summary>Longshot's update log, from the install's folder: the last one written, for a version with a build for each set of code mods.</summary>
    static string UpdateLog(string? install)
    {
        const string log = "logs/longshot_update.log";
        try
        {
            var builds = install == null ? null : Path.Combine(install, "builds");
            if (Directory.Exists(builds) && Directory.GetDirectories(builds).Select(b => Path.Combine(b, log)).Where(File.Exists).MaxBy(File.GetLastWriteTimeUtc) is { } last)
                return Path.GetRelativePath(install!, last).Replace('\\', '/');
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return "builds/default/" + log;
    }

    /// <summary>The command that starts the game: &lt;program&gt; --profile &lt;profile&gt;, from the install folder.</summary>
    public static ProcessStartInfo StartInfo(string program, string profile)
    {
        var psi = new ProcessStartInfo(program) { WorkingDirectory = Path.GetDirectoryName(program)!, UseShellExecute = false };
        psi.ArgumentList.Add("--profile");
        psi.ArgumentList.Add(profile);
        return psi;
    }
}

/// <summary>
/// Is Longshot using a profile? Its lock files (.longshot.lock, .longshot-save-transfer.lock and the save-work
/// folder's *.lock) are always there; only a held lock counts. Held means: on Linux a lock on the file in /proc/locks
/// (flock or POSIX) by another process, or a lock this process can't take; on Windows the file can't be opened
/// alone. Plus .longshot.pid naming a live Longshot process.
/// </summary>
public static class LongshotLocks
{
    public static IEnumerable<string> LockFiles(string profile)
    {
        yield return Path.Combine(profile, ".longshot.lock");
        yield return Path.Combine(profile, ".longshot-save-transfer.lock");
        var work = Path.Combine(profile, "saves", "save-work");
        string[] more = [];
        try { if (Directory.Exists(work)) more = Directory.GetFiles(work, "*.lock"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        foreach (var f in more) yield return f;
    }

    /// <summary>The profile whose saves a folder is in (&lt;profile&gt;/saves/save/&lt;id&gt;/slot_NN, or an older &lt;profile&gt;/save/…), or null.</summary>
    public static string? OwnerOf(string saveFolder)
    {
        for (var d = Path.TrimEndingDirectorySeparator(Path.GetFullPath(saveFolder)); d != null; d = Path.GetDirectoryName(d))
            if (Path.GetFileName(d) == "save")
            {
                var up = Path.GetDirectoryName(d);
                return up != null && Path.GetFileName(up) == "saves" ? Path.GetDirectoryName(up) : up;
            }
        return null;
    }

    /// <summary>Why the profile's saves must not be touched now (Longshot runs, or holds a lock), or null.</summary>
    public static string? Busy(string? profile)
    {
        if (profile == null) return null;
        if (RunningPid(profile) is int pid) return $"Longshot is running for this profile (process {pid}): close the game first, so it doesn't write over the change.";
        foreach (var f in LockFiles(profile))
            if (Held(f)) return $"Longshot holds {Path.GetFileName(f)} in this profile (the game or its builder is using it): close it and try again.";
        return null;
    }

    public static bool Running(string? profile) => profile != null && (RunningPid(profile) != null || Held(Path.Combine(profile, ".longshot.lock")));

    /// <summary>The process .longshot.pid names, if it is alive and is Longshot's.</summary>
    public static int? RunningPid(string profile)
    {
        try
        {
            var f = Path.Combine(profile, ".longshot.pid");
            if (!File.Exists(f) || !int.TryParse(File.ReadAllText(f).Trim(), out var pid) || pid <= 0 || pid == Environment.ProcessId) return null;
            using var p = Process.GetProcessById(pid);
            if (p.HasExited) return null;
            return p.ProcessName.Contains("longshot", StringComparison.OrdinalIgnoreCase) ? pid : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return null; }
    }

    /// <summary>Someone holds a lock on this file (a missing file is not held).</summary>
    public static bool Held(string file)
    {
        if (!File.Exists(file)) return false;
        try
        {
            // .NET takes an advisory lock as it opens (shared here): a Longshot holding the file alone makes this fail
            using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, OperatingSystem.IsWindows() ? FileShare.None : FileShare.ReadWrite);
            if (OperatingSystem.IsLinux() && HeldInProcLocks(fs)) return true;
            if (OperatingSystem.IsWindows())
            {
                try { fs.Lock(0, 1); fs.Unlock(0, 1); }
                catch (IOException) { return true; }
            }
            return false;
        }
        catch (IOException) { return true; }
        catch (UnauthorizedAccessException) { return false; }
    }

    /// <summary>Linux: a lock on the open file's inode by another process, in /proc/locks (POSIX or flock).</summary>
    static bool HeldInProcLocks(FileStream fs)
    {
        try
        {
            var fd = fs.SafeFileHandle.DangerousGetHandle().ToInt64();
            var info = File.ReadAllLines($"/proc/self/fdinfo/{fd}");
            var ino = info.FirstOrDefault(l => l.StartsWith("ino:", StringComparison.Ordinal))?[4..].Trim();
            if (ino == null) return false;
            var me = Environment.ProcessId.ToString();
            foreach (var line in File.ReadLines("/proc/locks"))
            {
                // "1: POSIX  ADVISORY  WRITE 3683 103:02:64752218 0 EOF" (a "->" line is one waiting)
                var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 6 || parts[1] == "->") continue;
                var id = parts[5].Split(':');
                if (id.Length == 3 && id[2] == ino && parts[4] != me) return true;
            }
            return false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
