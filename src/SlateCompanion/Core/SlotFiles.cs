using System.Globalization;
using System.Text.Json;

namespace SlateCompanion;

/// <summary>
/// Save slots as whole folders (Tears of the Kingdom's and Longshot's): copied to a backup and put in place of another.
/// Before a slot is written over or removed there is a complete backup of it, compared with it and written to the disk;
/// a backup that can't be made (full disk, a folder that can't be written) stops the change, and a change that fails
/// half way puts the slot back as it was. A slot that is a link is changed where it leads. "busy" says why the slot can't
/// be changed now (the game runs): asked before anything is written, and again directly before the slot is moved.
/// </summary>
public static class SlotFiles
{
    static string Trim(string dir) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir));

    /// <summary>The folder has something in it.</summary>
    static bool Holds(string dir) => Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any();

    /// <summary>A slot's own folder name (slot_00): not one left beside it by a change that was cut off.</summary>
    public static bool IsSlotName(string name) => name.StartsWith("slot_", StringComparison.Ordinal) && name.Length > 5 && name[5..].All(char.IsAsciiDigit);

    static void Refuse(Func<string?>? busy) { if (busy?.Invoke() is { } why) throw new IOException(why); }

    // ---------------------------------------------------------------- backups

    internal const string Partial = ".partial", Note = "from.json";

    /// <summary>A slot copied to &lt;root&gt;/&lt;time&gt;-&lt;why&gt;/&lt;save id&gt;/&lt;slot&gt;, with a note of the place it's from.</summary>
    public static string Backup(string root, string slotFolder, string why, Func<string?>? busy = null, string? place = null)
    {
        using var turn = SaveTurn.Take();
        Refuse(busy);
        SafeFiles.Reach(slotFolder);
        return BackupNow(root, Trim(slotFolder), why, busy, place);
    }

    static string BackupNow(string root, string slot, string why, Func<string?>? busy, string? place)
    {
        var top = Free(root, why);
        var inside = Path.Combine(Path.GetFileName(Path.GetDirectoryName(slot)!), Path.GetFileName(slot));
        try
        {
            // (under its real name only once it's complete)
            SafeFiles.Copy(slot, Path.Combine(top + Partial, inside));
            if (place != null) SafeFiles.Write(Path.Combine(top + Partial, Note), JsonSerializer.SerializeToUtf8Bytes(new { profile = place }));
            SafeFiles.SyncFolder(top + Partial);
            Refuse(busy);  // (a game started meanwhile may have written into it)
            Directory.Move(top + Partial, top);
            SafeFiles.SyncFolder(root);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            SafeFiles.TryRemove(top + Partial);
            throw new IOException($"The backup couldn't be made, so nothing was changed. ({e.Message})", e);
        }
        return Path.Combine(top, inside);
    }

    /// <summary>The backup before a change: the newest one of this slot when it holds exactly the same, else a new one.</summary>
    static string BackupBefore(string root, string slot, string why, Func<string?>? busy, string? place)
    {
        var inside = Path.Combine(Path.GetFileName(Path.GetDirectoryName(slot)!), Path.GetFileName(slot));
        var last = Stamps(root).OrderByDescending(Made).FirstOrDefault(b => Directory.Exists(Path.Combine(b, inside)) && Place(b) == place);
        return last != null && SafeFiles.Kept(Path.Combine(last, inside), slot) ? Path.Combine(last, inside) : BackupNow(root, slot, why, busy, place);
    }

    /// <summary>A new folder name for a backup; one made in the same second gets its own.</summary>
    static string Free(string root, string why)
    {
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var top = Path.Combine(root, $"{stamp}-{why}");
        for (int n = 2; Directory.Exists(top) || Directory.Exists(top + Partial); n++) top = Path.Combine(root, $"{stamp}-{n}-{why}");
        return top;
    }

    /// <summary>What an earlier change left beside a slot goes to the backups (as "leftover"), so nothing is lost and its name is free.</summary>
    static void KeepLeftovers(string root, string slot)
    {
        var inside = Path.Combine(Path.GetFileName(Path.GetDirectoryName(slot)!), Path.GetFileName(slot));
        foreach (var left in SafeFiles.Leftovers([slot]))
            SafeFiles.Keep(left, Free(root, "leftover"), inside, Stamps(root).OrderByDescending(Made).Take(10).Select(b => Path.Combine(b, inside)));
    }

    /// <summary>The folders of a backup root that hold a finished backup.</summary>
    public static IEnumerable<string> Stamps(string root) => !Directory.Exists(root) ? [] : Directory.EnumerateDirectories(root).Where(d => !d.EndsWith(Partial, StringComparison.Ordinal));

    /// <summary>The same, the last one made first.</summary>
    public static List<string> Newest(string root)
    {
        try { return [.. Stamps(root).OrderByDescending(Made)]; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>The place noted in a backup's folder (null: made by 1.2.1 or older, which didn't note it).</summary>
    public static string? Place(string stamp)
    {
        try
        {
            var f = Path.Combine(stamp, Note);
            if (!File.Exists(f)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllBytes(f));
            return doc.RootElement.GetProperty("profile").GetString();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or KeyNotFoundException) { return null; }
    }

    /// <summary>The name a backup's folder gives its reason: "20260101-120000-2-before-restore" is "before restore".</summary>
    public static string Why(string folderName) =>
        (folderName.Length > 16 ? folderName[16..].TrimStart('-', '0', '1', '2', '3', '4', '5', '6', '7', '8', '9').Replace('-', ' ') : "") is var why && why == "leftover" ? "Left from an earlier change" : why;

    /// <summary>When a backup was made, from its folder's name ("20260101-120000-2-…", also after "save-"), and which one of that second.</summary>
    public static (DateTime when, int n) Made(string folder)
    {
        var name = Path.GetFileName(folder);
        if (name.StartsWith("save-", StringComparison.Ordinal)) name = name[5..];
        else if (name.StartsWith("leftover-", StringComparison.Ordinal)) name = name[9..];
        if (name.Length >= 15 && DateTime.TryParseExact(name[..15], "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t))
            return (t, int.TryParse(new string(name[15..].TrimStart('-').TakeWhile(char.IsAsciiDigit).Take(9).ToArray()), out var n) ? n : 0);
        try { return (Directory.GetLastWriteTime(folder), 0); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return (DateTime.MinValue, 0); }
    }

    // ---------------------------------------------------------------- changes

    /// <summary>Directly before the slot is moved: the game still isn't running, and the slot is still what the backup holds.</summary>
    static void LastCheck(string slot, string? backup, Func<string?>? busy)
    {
        Refuse(busy);
        if (backup == null ? Holds(slot) : SafeFiles.Difference(slot, backup) != null) throw new IOException("The slot was written to in this moment. Close the game and try again.");
    }

    static void NoLinks(string slot)
    {
        if (SafeFiles.LinkInside(slot) is { } link) throw new IOException($"{Path.GetFileName(slot)} has a link in it ({link}), which would be lost. Nothing was changed.");
    }

    /// <summary>A slot's folder replaced by a copy of another; what was there is backed up first.</summary>
    public static void Replace(string root, string from, string slotFolder, Func<string?>? busy = null, string? place = null)
    {
        using var turn = SaveTurn.Take();
        Refuse(busy);
        var slot = Trim(slotFolder);
        SafeFiles.Reach(slot);
        if (SafeFiles.SamePath(from, slot)) throw new IOException("That's the same slot.");
        SafeFiles.PutBack(slot);
        var real = SafeFiles.Real(slot);
        NoLinks(real);
        KeepLeftovers(root, slot);
        var backup = Holds(real) ? BackupBefore(root, slot, "before-restore", busy, place) : null;
        var made = real + SafeFiles.New;
        try
        {
            SafeFiles.Remove(made);
            SafeFiles.Copy(from, made);
            SafeFiles.Swap([(made, real)], () => LastCheck(real, backup, busy));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            SafeFiles.TryRemove(made);
            throw new IOException($"The slot wasn't changed. ({e.Message})", e);
        }
    }

    /// <summary>A slot removed, backed up first. It is moved aside in one step, so it is either there whole or gone.</summary>
    public static void Delete(string root, string slotFolder, Func<string?>? busy = null, string? place = null)
    {
        using var turn = SaveTurn.Take();
        Refuse(busy);
        var slot = Trim(slotFolder);
        SafeFiles.Reach(slot);
        SafeFiles.PutBack(slot);
        NoLinks(SafeFiles.Real(slot));
        KeepLeftovers(root, slot);
        var backup = BackupBefore(root, slot, "before-delete", busy, place);
        try { SafeFiles.TakeAway(slot, () => LastCheck(slot, backup, busy)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new IOException($"The slot wasn't deleted. ({e.Message})", e); }
    }
}
