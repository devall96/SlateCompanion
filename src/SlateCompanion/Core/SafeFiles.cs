using System.Runtime.InteropServices;

namespace SlateCompanion;

/// <summary>
/// What every change to a save is made of, in all three games: a folder copied whole (links followed), compared with
/// what it was copied from and written to the disk; and a new folder put in place of an old one, which comes back if
/// anything fails. Everything here throws an IOException (or UnauthorizedAccessException) rather than leave something out.
/// </summary>
public static class SafeFiles
{
    /// <summary>Beside a folder that is being changed: the new one, the old one, and one that was deleted.</summary>
    public const string New = ".slate-new", Old = ".slate-old", Gone = ".slate-deleted", Done = ".slate-done";
    static bool Ours(string name) => name.EndsWith(New, StringComparison.Ordinal) || name.EndsWith(Old, StringComparison.Ordinal) || name.EndsWith(Gone, StringComparison.Ordinal) || name.EndsWith(Done, StringComparison.Ordinal);

    // ---------------------------------------------------------------- links

    /// <summary>A path with the links on its way followed (symbolic links, and junctions on Windows).</summary>
    public static string Real(string path)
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

    static StringComparison Case => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>The same folder or file, also when one of the paths goes through a link.</summary>
    public static bool SamePath(string? a, string? b)
    {
        if (a == null || b == null) return false;
        static string Plain(string p) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p));
        return string.Equals(Plain(a), Plain(b), Case) || string.Equals(Plain(Real(a)), Plain(Real(b)), Case);
    }

    /// <summary><paramref name="path"/> is <paramref name="folder"/> or in it, links followed.</summary>
    public static bool Within(string path, string folder)
    {
        string p = Path.TrimEndingDirectorySeparator(Real(path)), f = Path.TrimEndingDirectorySeparator(Real(folder));
        return string.Equals(p, f, Case) || p.StartsWith(f + Path.DirectorySeparatorChar, Case);
    }

    public static bool IsLink(string path) => new DirectoryInfo(path).LinkTarget != null;

    /// <summary>Removes a link to a folder, not the folder (on Linux and macOS as a file, so also one that leads nowhere).</summary>
    public static void RemoveLink(string link) { if (OperatingSystem.IsWindows() && File.GetAttributes(link).HasFlag(FileAttributes.Directory)) Directory.Delete(link); else File.Delete(link); }

    /// <summary>
    /// The link on the way to a path (or the path itself) that leads to a place that isn't there, like an unplugged disk; or null.
    /// Not one whose place a cut-off change left under its other name: that comes back. (Directory.Exists says yes for a dead
    /// junction on Windows and no for a dead link elsewhere, so it's never asked about the link itself.)
    /// </summary>
    public static string? DeadLink(string path)
    {
        try
        {
            for (var p = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)); p != null; p = Path.GetDirectoryName(p))
                if (IsLink(p) && Real(p) is var to && !There(to) && Aside(to) == null) return p;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return null;
    }

    /// <summary>Refused when a path leads to a place that isn't there: writing would make that place anew, as if it had been empty.</summary>
    public static void Reach(string path)
    {
        if (DeadLink(path) is { } link) throw new IOException($"{Path.GetFileName(link)} is a link to {Real(link)}, which isn't there. Bring that back or remove the link, then try again. Nothing was changed.");
    }

    /// <summary>The names in a folder that are links to a place that isn't there.</summary>
    public static List<string> DeadLinks(string folder)
    {
        try { return DeadLink(folder) != null || !Directory.Exists(folder) ? [] : [.. Directory.GetFileSystemEntries(folder).Where(e => IsLink(e) && DeadLink(e) != null).Select(e => Path.GetFileName(e)).Order(StringComparer.Ordinal)]; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>The first link somewhere inside a folder (its path from there), or null. Folders of a cloud drive aren't links.</summary>
    public static string? LinkInside(string folder)
    {
        if (!Directory.Exists(folder)) return null;
        foreach (var e in Directory.GetFileSystemEntries(folder))
        {
            var name = Path.GetFileName(e);
            if (Ours(name)) continue;
            if (IsLink(e)) return name;
            if (Directory.Exists(e) && LinkInside(e) is { } deeper) return Path.Combine(name, deeper);
        }
        return null;
    }

    // ---------------------------------------------------------------- copy and compare

    /// <summary>Every file and folder in a folder, as paths from it; links are followed, a link in a circle is an error.</summary>
    static (List<string> files, List<string> dirs) Walk(string root)
    {
        var files = new List<string>();
        var dirs = new List<string>();
        void In(string dir, string rel, List<string> above)
        {
            var real = Real(dir);
            if (above.Contains(real)) throw new IOException($"{rel} is a link to a folder it is in.");
            above.Add(real);
            foreach (var f in Directory.GetFiles(dir))
            {
                if (Ours(f)) continue;
                LeadsSomewhere(f, Path.Combine(rel, Path.GetFileName(f)));
                files.Add(Path.Combine(rel, Path.GetFileName(f)));
            }
            foreach (var d in Directory.GetDirectories(dir))
            {
                var name = Path.GetFileName(d);
                LeadsSomewhere(d, Path.Combine(rel, name));
                if (Ours(name)) continue;  // (left from an earlier change, or being made for this one)
                dirs.Add(Path.Combine(rel, name));
                In(d, Path.Combine(rel, name), above);
            }
            above.RemoveAt(above.Count - 1);
        }
        In(root, "", []);
        return (files, dirs);
    }

    /// <summary>
    /// A folder copied with everything in it: each file written to the disk (not only to its cache), then the whole copy
    /// compared with the original, byte by byte. Anything that can't be read, written or doesn't match is an error.
    /// </summary>
    public static void Copy(string from, string to)
    {
        if (!Directory.Exists(from)) throw new IOException($"{Path.GetFileName(from)} isn't there.");
        if (Within(to, from)) throw new IOException("The copy would be inside the folder it is made of.");
        var (files, dirs) = Walk(from);
        MakeFolder(to);
        foreach (var d in dirs) Directory.CreateDirectory(Path.Combine(to, d));
        foreach (var f in files) CopyFile(Path.Combine(from, f), Path.Combine(to, f));
        foreach (var d in dirs) SyncFolder(Path.Combine(to, d));
        SyncFolder(to);
        AfterCopy?.Invoke(to);
        if (Difference(from, to) is { } what) throw new IOException(what);
    }

    /// <summary>For the self-test: runs between a copy and its comparison with the original.</summary>
    internal static Action<string>? AfterCopy;

    public static void CopyFile(string from, string to)
    {
        using var r = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var w = new FileStream(to, FileMode.Create, FileAccess.Write, FileShare.None);
        r.CopyTo(w);
        w.Flush();
        File.SetLastWriteTimeUtc(w.SafeFileHandle, File.GetLastWriteTimeUtc(r.SafeFileHandle));  // (a slot's date is its files')
        w.Flush(true);
    }

    /// <summary>A file written and flushed to the disk, so a rename after it never puts an empty file in place after a power cut.</summary>
    public static void Write(string path, byte[] data)
    {
        using (var f = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            f.Write(data);
            f.Flush(true);
        }
        if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(data)) throw new IOException($"{Path.GetFileName(path)} wasn't written whole.");
    }

    /// <summary>What differs between two folders (a file missing, extra or with other contents), or null when they hold the same.</summary>
    public static string? Difference(string a, string b)
    {
        var (fa, da) = Walk(a);
        var (fb, db) = Walk(b);
        if (fa.Except(fb).Concat(da.Except(db)).Concat(fb.Except(fa)).Concat(db.Except(da)).FirstOrDefault() is { } one) return $"{one} is only in one of the two.";
        foreach (var f in fa) if (!SameFile(Path.Combine(a, f), Path.Combine(b, f))) return $"{f} isn't the same in both.";
        return null;
    }

    static bool SameFile(string a, string b)
    {
        using var x = new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var y = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (x.Length != y.Length) return false;
        byte[] p = new byte[81920], q = new byte[81920];
        for (; ; )
        {
            int n = x.ReadAtLeast(p, p.Length, false), m = y.ReadAtLeast(q, q.Length, false);
            if (n != m || !p.AsSpan(0, n).SequenceEqual(q.AsSpan(0, m))) return false;
            if (n < p.Length) return true;
        }
    }

    // ---------------------------------------------------------------- written to the disk

    /// <summary>A folder made with those above it that aren't there, each one's name written to the disk.</summary>
    public static void MakeFolder(string dir)
    {
        if (Directory.Exists(dir)) return;
        var up = Path.GetDirectoryName(Path.GetFullPath(dir));
        if (up != null) MakeFolder(up);
        Directory.CreateDirectory(dir);
        if (up != null) SyncFolder(up);
    }

    [DllImport("libc", EntryPoint = "open", SetLastError = true)] static extern int OpenFolder([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);
    [DllImport("libc", EntryPoint = "fsync", SetLastError = true)] static extern int Sync(int fd);
    [DllImport("libc", EntryPoint = "close")] static extern int Close(int fd);

    /// <summary>The names in a folder (files made, renamed or removed) written to the disk. Windows does that itself (NTFS keeps a journal).</summary>
    public static void SyncFolder(string dir)
    {
        if (OperatingSystem.IsWindows()) return;
        int fd = OpenFolder(dir, 0);
        if (fd < 0) return;  // (a folder that may be written but not listed: nothing to flush it by)
        try
        {
            const int eio = 5, enospc = 28;
            if (Sync(fd) != 0 && Marshal.GetLastPInvokeError() is eio or enospc) throw new IOException("The disk didn't take the change.");
        }
        finally { _ = Close(fd); }
    }

    // ---------------------------------------------------------------- put in place, take away

    static bool There(string path) => Directory.Exists(path) || File.Exists(path);
    static void Move(string from, string to) { if (Stuck?.Invoke(from, to) == true) throw new IOException("(self-test) it can't be moved"); if (File.Exists(from)) File.Move(from, to); else Directory.Move(from, to); }

    /// <summary>A save moved to its other name; what a program holds open can't be (on Windows): said so.</summary>
    static void MoveAside(string from, string to)
    {
        try { Move(from, to); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new IOException($"{Path.GetFileName(from)} can't be moved. Close the program that uses it, then try again. ({e.Message})", e); }
    }

    /// <summary>
    /// Finished new folders (or files) put in place of others. <paramref name="lastCheck"/> runs directly before the first
    /// is moved and stops it all by throwing. The old ones are moved aside and go only when every new one is in place; if
    /// anything fails they all come back.
    /// </summary>
    public static void Swap(IReadOnlyList<(string made, string place)> pairs, Action lastCheck)
    {
        foreach (var (_, place) in pairs) Free(place + Old);
        var aside = new List<(string made, string place, bool had)>();
        lastCheck();
        try
        {
            foreach (var (made, place) in pairs)
            {
                bool had = There(place);
                if (had) MoveAside(place, place + Old);
                aside.Add((made, place, had));
                Move(made, place);
                SyncFolder(Path.GetDirectoryName(place)!);
            }
        }
        catch (Exception)
        {
            foreach (var (made, place, had) in Enumerable.Reverse(aside))
            {
                if (There(place)) Move(place, made);
                if (had) Move(place + Old, place);
            }
            throw;
        }
        foreach (var (_, place) in pairs) Discard(place + Old);
    }

    static void LeadsSomewhere(string path, string name) { if (IsLink(path) && !There(Real(path))) throw new IOException($"{name} is a link to {Real(path)}, which isn't there. Bring that back or remove the link, then try again."); }

    static void Free(string path) { if (There(path)) throw new IOException($"{path} is in the way. Move it to another place, then try again."); }

    /// <summary>What an earlier change (also one by 1.2.1) left under another name beside these folders or in the place they lead to.</summary>
    public static List<string> Leftovers(IEnumerable<string> folders) =>
        [.. folders.SelectMany(f => new[] { Real(f), Path.Combine(Real(Path.GetDirectoryName(f)!), Path.GetFileName(f)) }).Distinct().SelectMany(f => new[] { f + Old, f + Gone }).Distinct().Where(There)];

    /// <summary>
    /// A leftover makes room for a change: copied to <paramref name="inside"/> in the new folder <paramref name="top"/> like a
    /// backup and compared, unless one of <paramref name="backups"/> holds the same, and only then removed. It is usually
    /// older than the save beside it, but it could be the only copy of something.
    /// </summary>
    public static void Keep(string leftover, string top, string inside, IEnumerable<string> backups)
    {
        if (!backups.Any(b => SameAs(leftover, b)))
            try
            {
                var to = Path.Combine(top + SlotFiles.Partial, inside);
                if (Directory.Exists(leftover)) Copy(leftover, to);
                else
                {
                    MakeFolder(Path.GetDirectoryName(to)!);
                    CopyFile(leftover, to);
                    if (!SameFile(leftover, to)) throw new IOException($"{Path.GetFileName(leftover)} wasn't copied whole.");
                }
                SyncFolder(Path.GetDirectoryName(to)!);
                Directory.Move(top + SlotFiles.Partial, top);
                SyncFolder(Path.GetDirectoryName(top)!);
                Log.Info($"Saves: {Path.GetFileName(leftover)}, left from an earlier change, kept in {top}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new IOException($"{Path.GetFileName(leftover)}, left from an earlier change, couldn't be backed up, so nothing was changed. ({e.Message})", e); }
        string done;
        try { done = SetDone(leftover); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new IOException($"{leftover} is left from an earlier change and in the way. It is backed up, but it can't be moved or deleted. Close the program that uses it, or delete it by hand, then try again. Nothing was changed. ({e.Message})", e);
        }
        TryRemove(done);
    }

    /// <summary>
    /// A finished backup holds exactly what this folder does, in files of its own, and is on the disk: another one isn't
    /// needed (a change that is refused and tried again would make one each time).
    /// </summary>
    public static bool Kept(string backup, string folder)
    {
        try
        {
            if (!Directory.Exists(backup) || LinkInside(backup) != null || Within(backup, folder) || Within(folder, backup) || Difference(folder, backup) != null) return false;
            var (files, dirs) = Walk(backup);
            foreach (var f in files) using (var s = new FileStream(Path.Combine(backup, f), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete)) s.Flush(true);
            foreach (var d in dirs.Append("")) SyncFolder(Path.Combine(backup, d));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    static bool SameAs(string a, string b)
    {
        try { return Directory.Exists(a) ? Directory.Exists(b) && Difference(a, b) == null : File.Exists(b) && SameFile(a, b); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>A folder taken away in one step (it is either there whole or gone), then deleted as best it can. Of a link only the link goes: what it leads to may be used by something else.</summary>
    public static void TakeAway(string folder, Action lastCheck)
    {
        if (IsLink(folder))
        {
            Free(folder + Old);
            lastCheck();
            RemoveLink(folder);
            SyncFolder(Path.GetDirectoryName(folder)!);
            return;
        }
        var real = Real(folder);
        Free(real + Gone);
        Free(real + Old);  // (PutBack would take it for this slot)
        if (Directory.Exists(real + ".old") && Directory.Exists(real + ".restoring")) Remove(real + ".restoring");
        lastCheck();
        MoveAside(real, real + Gone);
        try { SyncFolder(Path.GetDirectoryName(real)!); }
        catch (Exception) { Directory.Move(real + Gone, real); throw; }
        Discard(real + Gone);
    }

    /// <summary>What a cut-off change left of a folder under its other name, or null.</summary>
    static string? Aside(string real) => Holds(real + Old) ? real + Old : Holds(real + ".old") && Directory.Exists(real + ".restoring") ? real + ".old" : null;

    static bool Holds(string dir) => Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any();

    /// <summary>
    /// A change cut off half way (a crash, a power cut) leaves the folder under its other name: it is put back.
    /// (1.2.1 and older named them .old and .restoring; both there and the slot gone means the same.)
    /// </summary>
    public static bool PutBack(string folder)
    {
        var real = Real(folder);
        if (There(real)) return false;
        if (Aside(real) is not { } aside) return false;
        Directory.Move(aside, real);
        SyncFolder(Path.GetDirectoryName(real)!);
        Log.Info($"Saves: {Path.GetFileName(real)} put back after a change that was cut off");
        return true;
    }

    /// <summary>The folders in one that a cut-off change left aside: under the other name, or as a link whose folder is under it.</summary>
    static List<string> CutOff(string? parent)
    {
        if (parent == null || !Directory.Exists(parent)) return [];
        var names = Directory.GetDirectories(parent).Where(d => d.EndsWith(Old, StringComparison.Ordinal)).Select(d => d[..^Old.Length])
            .Concat(Directory.GetDirectories(parent, "*.old").Where(d => d.EndsWith(".old", StringComparison.Ordinal)).Select(d => d[..^4]));
        var links = Directory.GetFileSystemEntries(parent).Where(IsLink);
        return [.. names.Concat(links).Where(d => !There(Real(d))).Distinct()];
    }

    /// <summary>Puts back what a cut-off change left aside in these folders (the caller holds the turn and knows nothing uses them).</summary>
    public static void PutBackIn(params string?[] parents) { foreach (var p in parents) foreach (var d in CutOff(p)) PutBack(d); }

    /// <summary>The same for a list being read: not while something uses the folder, or another Slate Companion is changing a save.</summary>
    public static void PutBackAll(string? parent, Func<string?> busy)
    {
        try
        {
            if (CutOff(parent).Count == 0) return;
            using var turn = SaveTurn.Take(0);
            if (busy() == null) PutBackIn(parent);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Warn("Saves: couldn't put a cut-off slot back: " + e.Message); }
    }

    /// <summary>For the self-test: what can't be moved (from, to) or deleted (from, null).</summary>
    internal static Func<string, string?, bool>? Stuck;

    /// <summary>
    /// What a change took out of a save, which its backup holds: renamed first, to a name nothing is ever put back from and no
    /// change needs, then deleted. What can't be renamed (a program uses it) stays whole, for the next change to deal with.
    /// </summary>
    static void Discard(string path)
    {
        if (!There(path)) return;
        try { TryRemove(SetDone(path)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Warn($"Saves: couldn't remove {path} (it's in the backups): {e.Message}"); }
    }

    static string SetDone(string path)
    {
        var bas = path[..^(path.EndsWith(Old, StringComparison.Ordinal) ? Old : Gone).Length];
        var done = bas + Done;
        for (int n = 2; There(done); n++) done = $"{bas}-{n}{Done}";
        Move(path, done);
        return done;
    }

    /// <summary>
    /// Takes off what keeps the folder's contents from being deleted (Windows: a file's read-only mark; else: a folder's), and
    /// the links in it, one by one: only the link goes (.NET reports an error for a junction in a folder it deletes whole).
    /// </summary>
    static void Unlock(string path)
    {
        if (IsLink(path)) return;
        if (Directory.Exists(path))
        {
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, File.GetUnixFileMode(path) | UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            foreach (var p in Directory.GetFileSystemEntries(path)) if (IsLink(p)) RemoveLink(p); else Unlock(p);
        }
        if (OperatingSystem.IsWindows() && File.GetAttributes(path) is var a && (a & FileAttributes.ReadOnly) != 0) File.SetAttributes(path, a & ~FileAttributes.ReadOnly);
    }

    public static void Remove(string dir)
    {
        if (!There(dir) && !IsLink(dir)) return;
        if (Stuck?.Invoke(dir, null) == true) throw new IOException("(self-test) it can't be deleted");
        if (Ours(dir) || dir.EndsWith(".restoring", StringComparison.Ordinal)) Unlock(dir);  // (never a save itself, or a backup)
        if (IsLink(dir)) RemoveLink(dir); else if (Directory.Exists(dir)) Directory.Delete(dir, true); else if (File.Exists(dir)) File.Delete(dir);
    }

    public static void TryRemove(string dir)
    {
        try { Remove(dir); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Warn($"Saves: couldn't remove {Log.Scrub(dir)} (it can be deleted by hand): {e.Message}"); }
    }
}

/// <summary>One change to a save at a time, also with two Slate Companions open: a lock file held while it's made.</summary>
public static class SaveTurn
{
    public static IDisposable Take(int waitSeconds = 5)
    {
        var file = Path.Combine(Path.GetTempPath(), $"slatecompanion-{Environment.UserName}-saves.lock");
        for (var until = DateTime.UtcNow.AddSeconds(waitSeconds); ; Thread.Sleep(50))
            try { return new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (!Held(e)) throw new IOException($"Slate Companion can't write to the folder for temporary files ({Path.GetTempPath()}), which it needs to change a save safely. Nothing was changed. ({e.Message})", e);
                if (DateTime.UtcNow >= until) throw new IOException("Another Slate Companion is changing a save right now. Nothing was changed: try again in a moment.", e);
            }
    }

    /// <summary>The file is locked by another program (Windows: sharing or lock violation; Linux and macOS: EAGAIN).</summary>
    static bool Held(Exception e) => e is IOException && (OperatingSystem.IsWindows() ? (e.HResult & 0xFFFF) is 32 or 33 : e.HResult == (OperatingSystem.IsMacOS() ? 35 : 11));
}

/// <summary>Is one of these programs running? Also under Wine or Proton, where it keeps its Windows name. When that can't be told: yes.</summary>
public static class RunningPrograms
{
    /// <summary>The first 4 KB of a file in /proc (a program's path is never longer).</summary>
    static string Start(string file)
    {
        Span<byte> b = stackalloc byte[4096];
        using var h = File.OpenHandle(file);
        return System.Text.Encoding.UTF8.GetString(b[..RandomAccess.Read(h, b, 0)]);
    }

    public static bool Any(params string[] names)
    {
        try
        {
            if (!OperatingSystem.IsLinux())
            {
                foreach (var n in names)
                {
                    var ps = System.Diagnostics.Process.GetProcessesByName(n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? n[..^4] : n);
                    foreach (var p in ps) p.Dispose();
                    if (ps.Length > 0) return true;
                }
                return false;
            }
            var wanted = names.Concat(names.Where(n => !n.EndsWith(".exe", StringComparison.Ordinal)).Select(n => n + ".exe")).ToList();
            bool seen = false;
            foreach (var d in Directory.EnumerateDirectories("/proc"))
            {
                if (!Path.GetFileName(d).All(char.IsAsciiDigit)) continue;
                try
                {
                    var comm = Start(d + "/comm").TrimEnd('\n');
                    seen = true;
                    var program = Start(d + "/cmdline").Split('\0')[0];
                    var name = program[(program.LastIndexOfAny(['/', '\\']) + 1)..];
                    // (the kernel keeps 15 letters of a name)
                    if (!wanted.Any(w => comm.Equals(w.Length > 15 ? w[..15] : w, StringComparison.OrdinalIgnoreCase) || name.Equals(w, StringComparison.OrdinalIgnoreCase))) continue;
                    if (program.Length == 0 && File.ReadLines(d + "/status").Any(l => l.StartsWith("State:", StringComparison.Ordinal) && l.Contains('Z'))) continue;  // (ended, only not cleared away)
                    return true;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }  // (it ended meanwhile)
            }
            return !seen;
        }
        catch (Exception e) { Log.Warn("Which programs are running couldn't be read: " + e.Message); return true; }
    }
}
