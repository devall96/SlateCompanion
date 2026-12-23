namespace SlateCompanion;

/// <summary>
/// Save slots as whole folders (Tears of the Kingdom's and Longshot's): copied to a backup and put in place of another.
/// Nothing is written over or removed before a complete copy of it exists: a backup that can't be made (full disk, a
/// folder that can't be written) stops the change, and a change that fails half way puts the slot back as it was.
/// </summary>
public static class SlotFiles
{
    static string Trim(string dir) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir));

    /// <summary>The folder has something in it.</summary>
    static bool Holds(string dir) => Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any();

    /// <summary>A slot copied to &lt;root&gt;/&lt;time&gt;-&lt;why&gt;/&lt;save id&gt;/&lt;slot&gt;; a backup made in the same second gets its own folder.</summary>
    public static string Backup(string root, string slotFolder, string why)
    {
        var slot = Trim(slotFolder);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var top = Path.Combine(root, $"{stamp}-{why}");
        for (int n = 2; Directory.Exists(top); n++) top = Path.Combine(root, $"{stamp}-{n}-{why}");
        var dest = Path.Combine(top, Path.GetFileName(Path.GetDirectoryName(slot)!), Path.GetFileName(slot));
        try { Copy(slot, dest); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            TryDelete(top);  // (half a backup must not be offered as one)
            throw new IOException($"The backup couldn't be made, so nothing was changed. ({e.Message})", e);
        }
        return dest;
    }

    /// <summary>The name a backup's folder gives its reason: "20260101-120000-2-before-restore" is "before restore".</summary>
    public static string Why(string folderName) =>
        folderName.Length > 16 ? folderName[16..].TrimStart('-', '0', '1', '2', '3', '4', '5', '6', '7', '8', '9').Replace('-', ' ') : "";

    /// <summary>A slot's folder replaced by a copy of another; what was there is backed up first (backedUp: told where).</summary>
    public static void Replace(string root, string from, string slotFolder, Action<string>? backedUp = null)
    {
        var slot = Trim(slotFolder);
        string tmp = slot + ".restoring", old = slot + ".old";
        // (a change cut off by a crash or a power cut left the slot under its other name)
        if (!Directory.Exists(slot) && Holds(old)) Directory.Move(old, slot);
        if (Holds(slot)) { var made = Backup(root, slot, "before-restore"); backedUp?.Invoke(made); }
        try
        {
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            Copy(from, tmp);
            if (Directory.Exists(old)) Directory.Delete(old, true);
            if (Directory.Exists(slot)) Directory.Move(slot, old);
            try { Directory.Move(tmp, slot); }
            catch (Exception) { if (Directory.Exists(old) && !Directory.Exists(slot)) Directory.Move(old, slot); throw; }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            TryDelete(tmp);
            throw new IOException($"The slot wasn't changed. ({e.Message})", e);
        }
        TryDelete(old);
    }

    /// <summary>A slot removed, backed up first. It is moved aside in one step, so it is either there whole or gone.</summary>
    public static void Delete(string root, string slotFolder)
    {
        var slot = Trim(slotFolder);
        Backup(root, slot, "before-delete");
        var gone = slot + ".deleted";
        try
        {
            if (Directory.Exists(gone)) Directory.Delete(gone, true);
            Directory.Move(slot, gone);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new IOException($"The slot wasn't deleted. ({e.Message})", e); }
        TryDelete(gone);
    }

    /// <summary>A folder copied with everything in it, and each copy's size checked against the file it came from.</summary>
    static void Copy(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from))
        {
            var dest = Path.Combine(to, Path.GetFileName(f));
            File.Copy(f, dest, true);
            if (new FileInfo(dest).Length != new FileInfo(f).Length) throw new IOException($"{Path.GetFileName(f)} wasn't copied whole.");
        }
        foreach (var d in Directory.GetDirectories(from)) Copy(d, Path.Combine(to, Path.GetFileName(d)));
    }

    static void TryDelete(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Warn($"Saves: couldn't remove {Log.Scrub(dir)} (it can be deleted by hand): {e.Message}"); }
    }
}
