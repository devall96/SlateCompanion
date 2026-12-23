using System.Text.Json;

namespace SlateCompanion.Longshot;

/// <summary>A save slot of a Longshot save (&lt;save id&gt;/slot_NN with progress.sav and caption.sav).</summary>
public sealed record LongshotSlot(string Name, string Folder, DateTime Modified, long Bytes)
{
    /// <summary>"Slot 1" for slot_00 (the game counts from one).</summary>
    public string Label => LabelOf(Name);

    static int Number(string name) => int.TryParse(name.Replace("slot_", ""), out var n) ? n : -1;

    /// <summary>
    /// The number the game shows for a slot folder: 0 to 5 are the game's six and 6 to 11 Master Quest's; past those (with
    /// Longshot's save slots mod, on by default) the even folders are the normal game's and the odd ones Master Quest's.
    /// </summary>
    public static string LabelOf(string name) => Number(name) switch
    {
        < 0 => name,
        var n and < 6 => $"Slot {n + 1}",
        var n and < 12 => $"Master Quest slot {n - 5}",
        var n => $"{(n % 2 == 0 ? "Slot" : "Master Quest slot")} {(n - 12) / 2 + 7}",
    };

    /// <summary>The slot is one of Master Quest's.</summary>
    public static bool MasterQuest(string name) => Number(name) is var n && (n is >= 6 and < 12 || (n > 12 && n % 2 == 1));
}

/// <summary>
/// Longshot's saves, as whole slot folders: listed, backed up, restored and copied. The files are never read or
/// changed inside (their format is the game's own): a slot is copied as it is. Nothing is written while Longshot
/// holds the profile the slot is in (see <see cref="LongshotLocks"/>).
/// </summary>
public static class LongshotSaves
{
    /// <summary>The game's slot folders (slot_00 to slot_05).</summary>
    public static readonly string[] SlotNames = Enumerable.Range(0, 6).Select(n => $"slot_{n:00}").ToArray();

    /// <summary>The slots to show for a save: the game's six, and every other one that holds a save.</summary>
    public static List<string> Shown(string account) => Ordered(SlotNames.Union(Slots(account).Select(s => s.Name)));

    /// <summary>The slots a slot's save can be put into: those of its own quest (the game's six, and others that hold a save).</summary>
    public static List<string> Targets(string account, string slot)
    {
        bool mq = LongshotSlot.MasterQuest(slot);
        return Ordered(Enumerable.Range(mq ? 6 : 0, 6).Select(n => $"slot_{n:00}").Union(Slots(account).Select(s => s.Name).Append(slot).Where(n => LongshotSlot.MasterQuest(n) == mq)));
    }

    static List<string> Ordered(IEnumerable<string> names) => names.OrderBy(LongshotSlot.MasterQuest).ThenBy(n => n, StringComparer.Ordinal).ToList();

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
        var dest = SlotFiles.Backup(root, slotFolder, why);
        NoteProfile(dest, slotFolder);
        Log.Info($"Longshot save backed up: {Path.GetFileName(slotFolder)} ({why})");
        return dest;
    }

    /// <summary>A slot (a backup's, or another slot) put into a slot folder of a save; what was there is backed up first.</summary>
    public static void Restore(string root, string profile, string from, string slotFolder)
    {
        // (the profile whose saves these are, whatever profile is in use: a game playing it must not lose them)
        if ((LongshotLocks.Busy(LongshotLocks.OwnerOf(slotFolder)) ?? LongshotLocks.Busy(profile)) is { } why) throw new IOException(why);
        RestoreUnchecked(root, from, slotFolder);
    }

    /// <summary>Restore without the "is Longshot using the profile" check (the self-test's own trees only).</summary>
    public static void RestoreUnchecked(string root, string from, string slotFolder)
    {
        if (!IsSlot(from)) throw new InvalidDataException("That has no progress.sav: it isn't a Longshot save slot.");
        if (LongshotInstall.SamePath(from, slotFolder)) throw new IOException("That's the same slot.");
        if (new FileInfo(Path.Combine(from, "progress.sav")).Length == 0) throw new InvalidDataException("That slot's progress.sav is empty.");
        SlotFiles.Replace(root, from, slotFolder, made => NoteProfile(made, slotFolder));
        Log.Info($"Longshot save put into {Path.GetFileName(slotFolder.TrimEnd(Path.DirectorySeparatorChar))}");
    }

    /// <summary>A slot copied into another slot of a save (that one backed up first when it has a save).</summary>
    public static void Copy(string root, string profile, string from, string account, string slotName)
        => Restore(root, profile, from, Path.Combine(account, slotName));

    /// <summary>A backed-up slot. From: the profile it was in (null: made by 1.2.1 or older, which didn't note it).</summary>
    public sealed record BackupSlot(string Folder, string Label, DateTime Time, string Account, string Slot, string? From);

    /// <summary>The note beside a backup: &lt;root&gt;/&lt;time&gt;-&lt;why&gt;/from.json.</summary>
    static string FromFile(string backup) => Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(backup)!)!, "from.json");

    /// <summary>Notes which profile a backup is from: two of them can have the same slots. Without it the backup is still whole.</summary>
    static void NoteProfile(string backup, string slotFolder)
    {
        try { File.WriteAllText(FromFile(backup), JsonSerializer.Serialize(new { profile = LongshotLocks.OwnerOf(slotFolder) })); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Warn("Longshot backup: couldn't note its profile: " + e.Message); }
    }

    static string? From(string backup)
    {
        try
        {
            if (!File.Exists(FromFile(backup))) return null;
            using var doc = JsonDocument.Parse(File.ReadAllBytes(FromFile(backup)));
            return doc.RootElement.GetProperty("profile").GetString();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or KeyNotFoundException) { return null; }
    }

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
                        var why = SlotFiles.Why(Path.GetFileName(stamp));
                        r.Add(new BackupSlot(slot, why.Length > 0 ? char.ToUpperInvariant(why[0]) + why[1..] : "Backup",
                            Directory.GetFiles(slot).Max(File.GetLastWriteTime), Path.GetFileName(account), Path.GetFileName(slot), From(slot)));
                    }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return r.OrderByDescending(b => b.Time).ToList();
    }
}
