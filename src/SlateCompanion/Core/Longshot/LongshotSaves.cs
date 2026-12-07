namespace SlateCompanion.Longshot;

/// <summary>A save slot of a Longshot save (&lt;save id&gt;/slot_NN with progress.sav and caption.sav).</summary>
public sealed record LongshotSlot(string Name, string Folder, DateTime Modified, long Bytes)
{
    /// <summary>"Slot 1" for slot_00 (the game counts from one).</summary>
    public string Label => int.TryParse(Name.Replace("slot_", ""), out var n) ? $"Slot {n + 1}" : Name;
}

/// <summary>
/// Longshot's saves, as whole slot folders: listed, backed up, restored and copied. The files are never read or
/// changed inside (their format is the game's own): a slot is copied as it is. Nothing is written while Longshot
/// holds the profile (see <see cref="LongshotLocks"/>).
/// </summary>
public static class LongshotSaves
{
    /// <summary>The game's slot folders (slot_00 to slot_05).</summary>
    public static readonly string[] SlotNames = Enumerable.Range(0, 6).Select(n => $"slot_{n:00}").ToArray();

    /// <summary>The save folders (one per save id: account.sav, option.sav, slot_NN) under a save root.</summary>
    public static List<string> Accounts(string saveRoot)
    {
        try
        {
            if (!Directory.Exists(saveRoot)) return [];
            return Directory.EnumerateDirectories(saveRoot)
                .Where(d => File.Exists(Path.Combine(d, "account.sav")) || Directory.EnumerateDirectories(d, "slot_*").Any())
                .Order(StringComparer.Ordinal).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    public static bool IsSlot(string? dir) => dir != null && File.Exists(Path.Combine(dir, "progress.sav"));

    public static List<LongshotSlot> Slots(string account)
    {
        var r = new List<LongshotSlot>();
        try
        {
            foreach (var s in Directory.EnumerateDirectories(account, "slot_*").Order(StringComparer.Ordinal))
            {
                if (!IsSlot(s)) continue;
                var files = new DirectoryInfo(s).GetFiles();
                r.Add(new LongshotSlot(Path.GetFileName(s), s, files.Max(f => f.LastWriteTimeUtc), files.Sum(f => f.Length)));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return r;
    }

    /// <summary>A slot copied to a backup folder: &lt;root&gt;/&lt;time&gt;-&lt;why&gt;/&lt;save id&gt;/&lt;slot&gt;.</summary>
    public static string Backup(string root, string slotFolder, string why)
    {
        if (!IsSlot(slotFolder)) throw new IOException("That isn't a save slot (no progress.sav).");
        var account = Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(slotFolder).TrimEnd(Path.DirectorySeparatorChar))!);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var dest = Path.Combine(root, stamp + "-" + why, account, Path.GetFileName(slotFolder.TrimEnd(Path.DirectorySeparatorChar)));
        for (int n = 2; Directory.Exists(dest); n++)
            dest = Path.Combine(root, $"{stamp}-{n}-{why}", account, Path.GetFileName(slotFolder.TrimEnd(Path.DirectorySeparatorChar)));
        CopyFolder(slotFolder, dest);
        Log.Info($"Longshot save backed up: {Path.GetFileName(slotFolder)} ({why})");
        return dest;
    }

    /// <summary>A slot (a backup's, or another slot) put into a slot folder of a save; what was there is backed up first.</summary>
    public static void Restore(string root, string profile, string from, string slotFolder)
    {
        if (LongshotLocks.Busy(profile) is { } why) throw new IOException(why);
        RestoreUnchecked(root, from, slotFolder);
    }

    /// <summary>Restore without the "is Longshot using the profile" check (the self-test's own trees only).</summary>
    public static void RestoreUnchecked(string root, string from, string slotFolder)
    {
        if (!IsSlot(from)) throw new InvalidDataException("That has no progress.sav: it isn't a Longshot save slot.");
        if (LongshotInstall.SamePath(from, slotFolder)) throw new IOException("That's the same slot.");
        if (new FileInfo(Path.Combine(from, "progress.sav")).Length == 0) throw new InvalidDataException("That slot's progress.sav is empty.");
        if (IsSlot(slotFolder)) Backup(root, slotFolder, "before-restore");
        var tmp = slotFolder.TrimEnd(Path.DirectorySeparatorChar) + ".restoring";
        if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        CopyFolder(from, tmp);
        var old = slotFolder.TrimEnd(Path.DirectorySeparatorChar) + ".old";
        if (Directory.Exists(old)) Directory.Delete(old, true);
        if (Directory.Exists(slotFolder)) Directory.Move(slotFolder, old);
        Directory.Move(tmp, slotFolder);
        if (Directory.Exists(old)) Directory.Delete(old, true);
        Log.Info($"Longshot save put into {Path.GetFileName(slotFolder.TrimEnd(Path.DirectorySeparatorChar))}");
    }

    /// <summary>A slot copied into another slot of a save (that one backed up first when it has a save).</summary>
    public static void Copy(string root, string profile, string from, string account, string slotName)
        => Restore(root, profile, from, Path.Combine(account, slotName));

    public sealed record BackupSlot(string Folder, string Label, DateTime Time, string Account, string Slot);

    /// <summary>The backups under a root, newest first.</summary>
    public static List<BackupSlot> Backups(string root)
    {
        var r = new List<BackupSlot>();
        if (!Directory.Exists(root)) return r;
        try
        {
            foreach (var stamp in Directory.EnumerateDirectories(root))
                foreach (var account in Directory.EnumerateDirectories(stamp))
                    foreach (var slot in Directory.EnumerateDirectories(account).Where(IsSlot))
                    {
                        var name = Path.GetFileName(stamp);
                        var why = name.Length > 16 ? name[16..].TrimStart('-', '0', '1', '2', '3', '4', '5', '6', '7', '8', '9').Replace('-', ' ') : "";
                        r.Add(new BackupSlot(slot, why.Length > 0 ? char.ToUpperInvariant(why[0]) + why[1..] : "Backup",
                            Directory.GetFiles(slot).Max(File.GetLastWriteTime), Path.GetFileName(account), Path.GetFileName(slot)));
                    }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return r.OrderByDescending(b => b.Time).ToList();
    }

    static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
        foreach (var d in Directory.GetDirectories(from)) CopyFolder(d, Path.Combine(to, Path.GetFileName(d)));
    }
}
