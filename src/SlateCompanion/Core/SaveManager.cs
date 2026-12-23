using System.IO.Compression;

namespace SlateCompanion;

/// <summary>A save folder to manage: a Savage Wind copy's Default saves or one of its save profiles.</summary>
public sealed record SaveTarget(SwInstall Install, string Profile, string SaveDir, bool InUse)
{
    public string Save0 => Path.Combine(SaveDir, "save_0");
    public string Label => Profile + (InUse ? " (in use)" : "");
}

/// <summary>One slot of a save folder: its number, when the game wrote it, its picture, play time.</summary>
public sealed record SaveSlot(string Name, string Dir, DateTime Saved, string? Picture, double? PlaySeconds);

/// <summary>
/// The save file manager. Saves are only ever changed when the player asks, and never without a whole copy of the save
/// folder first, in Savage Wind's own backup folder (&lt;save&gt;-backups/save-YYYYMMDD-HHMMSS: the Saves tab of Savage
/// Wind Configuration lists and restores the same ones). Nothing runs while the game has the save folder's lock
/// (&lt;save&gt;.lock, which the game holds while it plays), and that lock is taken for the change, as Savage Wind does.
/// Wii U (Cemu) saves are converted on import with <see cref="SaveConvert"/>, from the player's own Bootup.pack.
/// </summary>
public static class SaveManager
{
    public sealed class SaveException(string title, string message) : Exception(message) { public string Title { get; } = title; }

    // ---------------------------------------------------------------- what's there

    /// <summary>The Default profile's save folder: "save_dir" in savagewind.ini when the player chose one there (the last one, when it's there twice), else save/ in the data folder.</summary>
    public static string DefaultSaveDir(string dataRoot)
    {
        try
        {
            var ini = Path.Combine(dataRoot, "savagewind.ini");
            string own = "";
            if (File.Exists(ini))
                foreach (var line in File.ReadLines(ini))
                    if (line.Split('=', 2) is [var key, var value] && key.Trim() == "save_dir") own = value.Trim() is "default" ? "" : value.Trim();
            if (own.Length > 0) return Path.GetFullPath(Path.Combine(dataRoot, own)).TrimEnd(Path.DirectorySeparatorChar);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        return Path.Combine(dataRoot, "save");
    }

    public static List<SaveTarget> Targets(SwInstall sw)
    {
        var list = new List<SaveTarget>();
        // (Savage Wind's own override, which Play passes on: that folder is played, whatever profile is chosen)
        var over = Environment.GetEnvironmentVariable("SAVAGEWIND_SAVE_DIR");
        if (!string.IsNullOrEmpty(over)) list.Add(new SaveTarget(sw, "SAVAGEWIND_SAVE_DIR", Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(sw.DataRoot, over))), true));
        string? active = null;
        try { var m = Path.Combine(sw.DataRoot, "save_profile.txt"); if (File.Exists(m)) active = File.ReadAllText(m).Trim(); } catch (IOException) { }
        if (string.IsNullOrEmpty(active)) active = "Default";
        if (list.Count > 0) active = "";
        list.Add(new SaveTarget(sw, "Default", DefaultSaveDir(sw.DataRoot), active.Equals("Default", StringComparison.OrdinalIgnoreCase)));
        var profiles = Path.Combine(sw.DataRoot, "save-profiles");
        if (SafeFiles.DeadLink(profiles) == null && Directory.Exists(profiles))
            foreach (var d in Directory.GetDirectories(profiles).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                var name = Path.GetFileName(d);
                list.Add(new SaveTarget(sw, name, Path.Combine(d, "save"), name.Equals(active, StringComparison.OrdinalIgnoreCase)));
            }
        return list;
    }

    public static List<SaveSlot> Slots(SaveTarget t)
    {
        var list = new List<SaveSlot>();
        SafeFiles.PutBackAll(Path.GetDirectoryName(t.SaveDir), () => Busy(t.SaveDir));
        SafeFiles.PutBackAll(t.SaveDir, () => Busy(t.SaveDir));
        SafeFiles.PutBackAll(t.Save0, () => Busy(t.SaveDir));
        if (SafeFiles.DeadLink(t.Save0) != null || !Directory.Exists(t.Save0)) return list;
        foreach (var dir in Directory.GetDirectories(t.Save0).Where(d => Path.GetFileName(d).All(char.IsAsciiDigit)).OrderBy(d => int.Parse(Path.GetFileName(d))))
        {
            var gd = Path.Combine(dir, "game_data.sav");
            if (!File.Exists(gd)) continue;
            var cap = Path.Combine(dir, "caption.sav");
            var when = File.GetLastWriteTime(File.Exists(cap) ? cap : gd);
            double? play = null;
            // one read, no retries: this lists slots on the Saves screen (UI thread), where Load's retries cost about
            // 3.75 s per unreadable slot; a slot the game is writing just shows no play time this once
            try { if (SaveFile.Parse(ReadShared(gd)).Get("PlayReport_PlayTime") is { Words.Length: > 0 } v) play = v.Words[0]; }
            catch (Exception) { }  // (only the play time is missing)
            var jpg = Path.Combine(dir, "caption.jpg");
            list.Add(new SaveSlot(Path.GetFileName(dir), dir, when, File.Exists(jpg) ? jpg : null, play));
        }
        return list;
    }

    public static List<(string path, DateTime when)> Backups(SaveTarget t)
    {
        var dir = t.SaveDir + "-backups";
        if (SafeFiles.DeadLink(dir) != null || !Directory.Exists(dir)) return [];
        return Directory.GetDirectories(dir, "save-*").Select(d => (d, Directory.GetLastWriteTime(d))).OrderByDescending(x => SlotFiles.Made(x.d)).ToList();
    }

    // ---------------------------------------------------------------- the lock and the backup before every change

    const string RunningTitle = "Savage Wind is running", RunningText = "Close the game first: it writes its saves while it runs. Nothing was changed.";

    static string? Busy(string saveDir)
    {
        try { using var lk = new SaveLock(saveDir, false); return null; }
        catch (SaveException e) { return e.Message; }
    }

    /// <summary>
    /// The save folder's lock, as Savage Wind takes it, for one change (<paramref name="turn"/>: and Slate Companion's own,
    /// one change at a time). A folder that is a link has a second one, beside the folder it leads to. (A link further up
    /// doesn't: that's the same file by another path, which can't be locked twice.)
    /// </summary>
    sealed class SaveLock : IDisposable
    {
        readonly List<FileStream> held = [];
        readonly IDisposable? turn;
        public SaveLock(string saveDir, bool turn = true)
        {
            if (Launcher.GameRunning()) throw new SaveException(RunningTitle, RunningText);
            try { SafeFiles.Reach(Path.Combine(saveDir, "save_0")); SafeFiles.Reach(saveDir + "-backups"); }
            catch (IOException e) { throw new SaveException("The saves weren't changed", e.Message); }
            try
            {
                if (turn) this.turn = SaveTurn.Take();
                foreach (var dir in new[] { saveDir, SafeFiles.Real(saveDir) }.Select(d => Path.TrimEndingDirectorySeparator(Path.GetFullPath(d)))
                    .DistinctBy(d => Path.Combine(SafeFiles.Real(Path.GetDirectoryName(d)!), Path.GetFileName(d)), OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal))
                {
                    SafeFiles.MakeFolder(Path.GetDirectoryName(dir)!);
                    if (OperatingSystem.IsWindows())
                    {
                        var fs = new FileStream(dir + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite);
                        held.Add(fs);
                        fs.Lock(0, 1);  // (the same byte Savage Wind locks with LockFileEx)
                    }
                    else held.Add(new FileStream(dir + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None));  // (flock, as Savage Wind)
                }
            }
            catch (IOException e)
            {
                Dispose();
                throw turn && this.turn == null ? new SaveException("The saves weren't changed", e.Message)
                    : new SaveException("These saves are in use", "A running Savage Wind has this save folder. Close it first. Nothing was changed.");
            }
            catch (UnauthorizedAccessException e) { Dispose(); throw new SaveException("The save folder can't be written", $"Nothing was changed. ({e.Message})"); }
        }
        public void Dispose()
        {
            foreach (var fs in held)
            {
                try { if (OperatingSystem.IsWindows()) fs.Unlock(0, 1); } catch (Exception) { }
                fs.Dispose();
            }
            turn?.Dispose();
        }
    }

    static string Making(string backup) => Path.Combine(Path.GetDirectoryName(backup)!, ".making-" + Path.GetFileName(backup));

    /// <summary>A new dated backup folder name: &lt;save&gt;-backups/save-YYYYMMDD-HHMMSS (-2, -3… when taken).</summary>
    static string NewBackupPath(string saveDir)
    {
        var bas = Path.Combine(saveDir + "-backups", "save-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        var p = bas;
        for (int i = 2; Directory.Exists(p) || Directory.Exists(Making(p)); i++) p = $"{bas}-{i}";
        return p;
    }

    /// <summary>
    /// A whole copy of the save folder, links followed, compared with it and written to the disk; returns where it went
    /// (null: there was nothing to back up). It gets its name, and so a place in the lists, only once it is complete.
    /// Before a change (not <paramref name="asked"/> for) the newest one does when it holds exactly the same.
    /// </summary>
    static string? BackupNoLock(string saveDir, bool asked = false)
    {
        if (!Directory.Exists(saveDir) || !Directory.EnumerateFileSystemEntries(saveDir).Any()) return null;
        if (!asked && Directory.Exists(saveDir + "-backups") && Directory.GetDirectories(saveDir + "-backups", "save-*").OrderByDescending(SlotFiles.Made).FirstOrDefault() is { } last && SafeFiles.Kept(last, saveDir)) return last;
        var dest = NewBackupPath(saveDir);
        var making = Making(dest);
        try
        {
            SafeFiles.Copy(saveDir, making);
            Directory.Move(making, dest);
            SafeFiles.SyncFolder(saveDir + "-backups");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            SafeFiles.TryRemove(making);
            throw new SaveException("The backup didn't work", $"Nothing was changed. ({e.Message})");
        }
        Log.Info($"Saves: backed up {Log.Scrub(saveDir)} to {Log.Scrub(dest)}");
        return dest;
    }

    /// <summary>Directly before anything is moved: the game still isn't running, and the saves are still what the backup holds.</summary>
    static void LastCheck(string saveDir, string? backup)
    {
        if (Launcher.GameRunning()) throw new IOException(RunningTitle + ". " + RunningText);
        if (backup != null && SafeFiles.Difference(saveDir, backup) is { } what) throw new IOException($"The saves were written to in this moment. Close the game and try again. ({what})");
    }

    public static string? Backup(SaveTarget t)
    {
        using var lk = new SaveLock(t.SaveDir);
        return BackupNoLock(t.SaveDir, true);
    }

    /// <summary>Puts a backup back: the saves now are backed up first, then replaced by a copy of it (it stays).</summary>
    public static void Restore(SaveTarget t, string backup)
    {
        using var lk = new SaveLock(t.SaveDir);
        PutBackCut(t);
        ReplaceWith(t.SaveDir, BackupNoLock(t.SaveDir), d => SafeFiles.Copy(backup, d));
        Log.Info($"Saves: restored {Log.Scrub(backup)}");
    }

    static void PutBackCut(SaveTarget t)
    {
        try
        {
            SafeFiles.PutBack(t.SaveDir);
            SafeFiles.PutBackIn(t.SaveDir, t.Save0);
            // what else an earlier change left goes to the backups' folder (not into their list: it isn't a whole save)
            IEnumerable<string> In(string dir) => Directory.Exists(dir) ? Directory.GetFileSystemEntries(dir) : [];
            static string Plain(string p) => p.EndsWith(SafeFiles.Old, StringComparison.Ordinal) ? p[..^SafeFiles.Old.Length] : p.EndsWith(SafeFiles.Gone, StringComparison.Ordinal) ? p[..^SafeFiles.Gone.Length] : p;
            foreach (var left in SafeFiles.Leftovers(In(t.SaveDir).Concat(In(t.Save0)).Select(Plain).Prepend(t.SaveDir)))
            {
                var bas = Path.Combine(t.SaveDir + "-backups", "leftover-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
                var to = bas;
                for (int i = 2; Directory.Exists(to) || Directory.Exists(to + SlotFiles.Partial); i++) to = $"{bas}-{i}";
                var rel = Path.GetRelativePath(SafeFiles.Real(t.SaveDir), Plain(left));
                IEnumerable<string> Newest(string kind) => Directory.Exists(t.SaveDir + "-backups") ? Directory.GetDirectories(t.SaveDir + "-backups", kind + "-*").OrderByDescending(SlotFiles.Made).Take(10) : [];
                SafeFiles.Keep(left, to, Path.GetFileName(Plain(left)), Newest("leftover").Select(b => Path.Combine(b, Path.GetFileName(Plain(left))))
                    .Concat(rel.StartsWith("..", StringComparison.Ordinal) ? [] : Newest("save").Select(b => Path.GetFullPath(Path.Combine(b, rel)))));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new SaveException("The saves weren't changed", e.Message); }
    }

    /// <summary>
    /// The save folder replaced by a new one made by <paramref name="fill"/> beside it; the old one goes only once the new
    /// one is complete and in place (it's in a backup already), and comes back if anything fails. When save_0 or another
    /// folder in it is a link, the folder it leads to is the one replaced, and the link stays.
    /// </summary>
    static void ReplaceWith(string saveDir, string? backup, Action<string> fill)
    {
        var real = SafeFiles.Real(saveDir);
        var made = real + SafeFiles.New;
        var beside = new List<string> { made };
        try
        {
            SafeFiles.Remove(made);
            fill(made);
            var pairs = new List<(string, string)>();
            var there = Directory.Exists(real) ? Directory.GetFileSystemEntries(real) : [];
            bool links = there.Any(SafeFiles.IsLink);
            foreach (var e in there)
                if (Directory.Exists(e) && SafeFiles.LinkInside(e) is { } link)
                    throw new IOException($"{Path.Combine(Path.GetFileName(e), link)} is a link to another place, which would be lost. Single slots can be copied or imported instead.");
            if (!links)
            {
                // what the old folder held besides save_0 (sdcard…) comes along, as in Savage Wind's import
                foreach (var e in there)
                {
                    var to = Path.Combine(made, Path.GetFileName(e));
                    if (Path.GetFileName(e) == "save_0" || File.Exists(to) || Directory.Exists(to)) continue;
                    if (Directory.Exists(e)) SafeFiles.Copy(e, to); else SafeFiles.CopyFile(e, to);
                }
                pairs.Add((made, real));
            }
            else
                foreach (var e in Directory.GetFileSystemEntries(made))
                {
                    var place = SafeFiles.Real(Path.Combine(real, Path.GetFileName(e)));
                    var part = place + SafeFiles.New;  // (beside the folder it goes in place of: that can be another disk)
                    beside.Add(part);
                    SafeFiles.Remove(part);
                    if (Directory.Exists(e)) SafeFiles.Copy(e, part); else SafeFiles.CopyFile(e, part);
                    pairs.Add((part, place));
                }
            SafeFiles.SyncFolder(made);
            SafeFiles.Swap(pairs, () => LastCheck(saveDir, backup));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            foreach (var d in beside) SafeFiles.TryRemove(d);
            throw new SaveException("The saves weren't changed", e.Message);
        }
        SafeFiles.TryRemove(made);
    }

    /// <summary>A save file read without keeping the game from writing it meanwhile (File.ReadAllBytes would).</summary>
    internal static byte[] ReadShared(string path)
    {
        using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var data = new byte[f.Length];
        f.ReadExactly(data);
        return data;
    }

    // ---------------------------------------------------------------- import

    /// <summary>What a picked save is: where its slots are, the byte order, how many slots.</summary>
    public sealed record Incoming(string Root, bool WiiU, int Slots, string? TempDir);

    /// <summary>Finds the save in a folder, a game_data.sav or a .zip (unpacked to a temporary folder).</summary>
    public static Incoming Inspect(string path)
    {
        string? temp = null;
        var dir = path;
        if (File.Exists(path) && path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            temp = Path.Combine(Path.GetTempPath(), "slate-save-" + Guid.NewGuid().ToString("N")[..8]);
            var full = Path.GetFullPath(temp) + Path.DirectorySeparatorChar;
            using var z = ZipFile.OpenRead(path);
            foreach (var e in z.Entries)
            {
                var dest = Path.GetFullPath(Path.Combine(temp, e.FullName));
                if (!dest.StartsWith(full, StringComparison.Ordinal)) throw new SaveException("That zip isn't safe", "It has files that would go outside their folder.");
                if (e.FullName.EndsWith('/')) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                e.ExtractToFile(dest);
            }
            dir = temp;
        }
        else if (File.Exists(path)) dir = Path.GetDirectoryName(path)!;
        var root = SaveConvert.FindProfile(dir) ?? (File.Exists(Path.Combine(dir, "game_data.sav")) ? Path.GetDirectoryName(dir) : null);
        if (root == null || SaveConvert.FindProfile(root, 0) == null)
            throw new SaveException("No Breath of the Wild save there", "Pick the folder with the numbered slot folders (0, 1, 2… each with a game_data.sav), a game_data.sav, or a .zip of them. For Cemu that's mlc01/usr/save/00050000/<game>/user/80000001.");
        var slots = Directory.GetDirectories(root).Count(d => Path.GetFileName(d).All(char.IsAsciiDigit) && File.Exists(Path.Combine(d, "game_data.sav")));
        var first = Directory.GetDirectories(root).First(d => Path.GetFileName(d).All(char.IsAsciiDigit) && File.Exists(Path.Combine(d, "game_data.sav")));
        bool wiiu = !SaveConvert.IsLittle(File.ReadAllBytes(Path.Combine(first, "game_data.sav")));
        return new Incoming(root, wiiu, slots, temp);
    }

    static string Bootup(SwInstall sw)
    {
        var p = Path.Combine(sw.DataRoot, "extracted", "romfs", "Pack", "Bootup.pack");
        if (File.Exists(p)) return p;
        var app = MapBuilder.GameRomfs();
        if (app != null && File.Exists(Path.Combine(app, "Pack", "Bootup.pack"))) return Path.Combine(app, "Pack", "Bootup.pack");
        throw new SaveException("Your game files are needed", "Converting a Wii U save uses the flag tables in your own game files (Pack/Bootup.pack). Set this copy of Savage Wind up with its game files first.");
    }

    /// <summary>
    /// Imports a whole save into the target: everything it has now is backed up, then the save folder is replaced (all
    /// slots, options, Hero's Path, album). A Wii U / Cemu save is converted for this game on the way in.
    /// </summary>
    public static List<string> ImportAll(SaveTarget t, Incoming inc)
    {
        var report = new List<string>();
        using var lk = new SaveLock(t.SaveDir);
        PutBackCut(t);
        var files = inc.WiiU ? SaveConvert.ConvertProfile(inc.Root, new SaveConvert.Format(Bootup(t.Install)), true, report) : CopyProfile(inc.Root);
        var backup = BackupNoLock(t.SaveDir);
        ReplaceWith(t.SaveDir, backup, stage =>
        {
            foreach (var (rel, data) in files)
            {
                var p = Path.Combine(stage, "save_0", rel.Replace('/', Path.DirectorySeparatorChar));
                SafeFiles.MakeFolder(Path.GetDirectoryName(p)!);
                SafeFiles.Write(p, data);
            }
        });
        report.Add(backup != null ? $"Your previous saves are in {Path.GetFileName(backup)}." : "There were no saves before.");
        Log.Info($"Saves: imported {Log.Scrub(inc.Root)} into {Log.Scrub(t.SaveDir)}{(inc.WiiU ? " (converted from Wii U)" : "")}");
        Cleanup(inc);
        return report;
    }

    /// <summary>One slot of the incoming save into one slot here (that slot is replaced; everything is backed up first).</summary>
    public static void ImportSlot(SaveTarget t, Incoming inc, string fromSlot, string toSlot)
    {
        using var lk = new SaveLock(t.SaveDir);
        var report = new List<string>();
        Dictionary<string, byte[]> files;
        if (inc.WiiU)
        {
            var fmt = new SaveConvert.Format(Bootup(t.Install));
            var src = Path.Combine(inc.Root, fromSlot);
            files = new() { ["game_data.sav"] = SaveConvert.ConvertFlags(File.ReadAllBytes(Path.Combine(src, "game_data.sav")), fmt, "game_data.sav", true, report) };
            if (File.Exists(Path.Combine(src, "caption.sav"))) files["caption.sav"] = SaveConvert.ConvertFlags(File.ReadAllBytes(Path.Combine(src, "caption.sav")), fmt, "caption.sav", true, report);
            if (File.Exists(Path.Combine(src, "caption.jpg"))) files["caption.jpg"] = File.ReadAllBytes(Path.Combine(src, "caption.jpg"));
        }
        else files = CopyProfile(Path.Combine(inc.Root, fromSlot));
        PutBackCut(t);
        WriteSlot(t, toSlot, files, BackupNoLock(t.SaveDir));
        Log.Info($"Saves: slot {fromSlot} of {Log.Scrub(inc.Root)} into slot {toSlot} of {Log.Scrub(t.SaveDir)}");
        Cleanup(inc);
    }

    /// <summary>
    /// A slot replaced: the new one is written beside it, the old one moved aside, the new one moved in, and only then
    /// is the old one deleted (backed up already). Deleting first could leave a half-deleted slot if a file is held.
    /// </summary>
    static void WriteSlot(SaveTarget t, string slot, Dictionary<string, byte[]> files, string? backup)
    {
        // (a slot that is a link is changed where it leads)
        var dir = SafeFiles.Real(Path.Combine(t.Save0, slot));
        var made = dir + SafeFiles.New;
        try
        {
            if (SafeFiles.LinkInside(dir) is { } link) throw new IOException($"It has a link in it ({link}), which would be lost.");
            SafeFiles.Remove(made);
            SafeFiles.MakeFolder(made);
            foreach (var (name, data) in files)
            {
                var f = Path.Combine(made, name.Replace('/', Path.DirectorySeparatorChar));
                SafeFiles.MakeFolder(Path.GetDirectoryName(f)!);
                SafeFiles.Write(f, data);
            }
            SafeFiles.SyncFolder(made);
            SafeFiles.Swap([(made, dir)], () => LastCheck(t.SaveDir, backup));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            SafeFiles.TryRemove(made);
            throw new SaveException($"Slot {slot} wasn't changed", e.Message);
        }
    }

    static Dictionary<string, byte[]> CopyProfile(string root)
    {
        var files = new Dictionary<string, byte[]>();
        foreach (var f in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(root, f).Replace('\\', '/');
            if (rel.EndsWith(".lock", StringComparison.OrdinalIgnoreCase)) continue;
            files[rel] = ReadShared(f);
        }
        return files;
    }

    public static void Cleanup(Incoming inc)
    {
        if (inc.TempDir != null) try { Directory.Delete(inc.TempDir, true); } catch (Exception) { }
    }

    // ---------------------------------------------------------------- slots: copy, delete

    public static void CopySlot(SaveTarget from, string slot, SaveTarget to, string toSlot)
    {
        using var lk = new SaveLock(to.SaveDir);
        var files = CopyProfile(Path.Combine(from.Save0, slot));
        if (SafeFiles.SamePath(Path.Combine(from.Save0, slot), Path.Combine(to.Save0, toSlot))) throw new SaveException("That's the same slot", "Nothing was changed.");
        PutBackCut(to);
        WriteSlot(to, toSlot, files, BackupNoLock(to.SaveDir));
        Log.Info($"Saves: slot {slot} of {from.Label} copied to slot {toSlot} of {to.Label}");
    }

    public static void DeleteSlot(SaveTarget t, string slot)
    {
        using var lk = new SaveLock(t.SaveDir);
        PutBackCut(t);
        var backup = BackupNoLock(t.SaveDir);
        var dir = Path.Combine(t.Save0, slot);
        try
        {
            if (SafeFiles.LinkInside(dir) is { } link) throw new IOException($"It has a link in it ({link}), which would be lost.");
            SafeFiles.TakeAway(dir, () => LastCheck(t.SaveDir, backup));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new SaveException($"Slot {slot} wasn't deleted", e.Message); }
        Log.Info($"Saves: slot {slot} of {Log.Scrub(t.SaveDir)} deleted (backed up first)");
    }

    // ---------------------------------------------------------------- editing one slot's game_data.sav (equipment)

    /// <summary>
    /// Changes a slot's game_data.sav: Savage Wind's save lock taken, the whole save folder backed up first, the
    /// edit made on a copy, the copy read back to check it, then swapped in. <paramref name="change"/> edits the
    /// <see cref="SaveFile"/> and returns what it did (for the log and the message).
    /// </summary>
    public static string EditGameData(string saveDir, string slotDir, Func<SaveFile, string> change)
    {
        using var lk = new SaveLock(saveDir);
        var file = SafeFiles.Real(Path.Combine(slotDir, "game_data.sav"));
        if (OperatingSystem.IsWindows() && File.Exists(file) && File.GetAttributes(file).HasFlag(FileAttributes.ReadOnly))
            throw new SaveException("The save wasn't changed", $"{file} is marked read-only. Take that mark off (right-click it, Properties), then try again.");
        var save = SaveFile.Load(file);
        var before = save.ToBytes();
        var what = change(save);
        var bytes = save.ToBytes();
        if (bytes.AsSpan().SequenceEqual(before)) return what;  // nothing changed: no backup (a whole save folder) and no write
        SaveFile.Parse(bytes);  // (still a well-formed save)
        var backup = BackupNoLock(saveDir);
        var tmp = file + SafeFiles.New;
        try
        {
            SafeFiles.Write(tmp, bytes);
            // (the new file beside it is the only thing that may differ from the backup)
            LastCheck(saveDir, backup);
            File.Move(tmp, file, true);
            SafeFiles.SyncFolder(Path.GetDirectoryName(file)!);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            SafeFiles.TryRemove(tmp);
            throw new SaveException("The save wasn't changed", e.Message);
        }
        Log.Info($"Saves: {Log.Scrub(file)}: {what}");
        return what;
    }

    // ---------------------------------------------------------------- export

    /// <summary>The saves as a .zip: for Savage Wind / Switch, or converted for Wii U (Cemu: unpack into user/80000001).</summary>
    public static void Export(SaveTarget t, string zipPath, bool forWiiU, string? onlySlot = null)
    {
        var report = new List<string>();
        Dictionary<string, byte[]> files = forWiiU ? SaveConvert.ConvertProfile(t.Save0, new SaveConvert.Format(Bootup(t.Install)), false, report) : CopyProfile(t.Save0);
        if (onlySlot != null) files = files.Where(kv => kv.Key.StartsWith(onlySlot + "/", StringComparison.Ordinal)).ToDictionary();
        // (written beside it first: an export that fails must not cost the one it would replace)
        var tmp = zipPath + ".writing";
        try
        {
            if (File.Exists(tmp)) File.Delete(tmp);
            using (var z = ZipFile.Open(tmp, ZipArchiveMode.Create))
                foreach (var (rel, data) in files)
                {
                    using var s = z.CreateEntry(rel, CompressionLevel.Optimal).Open();
                    s.Write(data);
                }
            File.Move(tmp, zipPath, true);
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
        Log.Info($"Saves: exported {Log.Scrub(t.SaveDir)} to {Log.Scrub(zipPath)}{(forWiiU ? " for Wii U" : "")}");
    }
}
