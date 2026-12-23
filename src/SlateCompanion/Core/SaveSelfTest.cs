using System.Diagnostics;
using SlateCompanion.Longshot;
using SlateCompanion.Totk;
using SlateCompanion.UI.TotkViews;

namespace SlateCompanion;

/// <summary>
/// --saves-selftest [folder on a small, nearly empty disk]: every way Slate Companion writes to, replaces or deletes a
/// save, in all three games, on made-up saves. For each: it works, and a complete backup of what was there restores it;
/// it is refused while the game runs; and when the backup folder can't be written, or the disk is full at any point
/// (only with the small disk), the save is left exactly as it was. Nothing of a real game or save is used.
/// </summary>
public static class SaveSelfTest
{
    static int pass, fail;
    static void Check(bool ok, string what) { if (ok) pass++; else fail++; Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}"); }

    /// <summary>One way to change a save. Watched: the folder that must not change when it's refused or fails.</summary>
    sealed record Change(string Name, string Watched, string Backups, Action Do, Action? DoWhileRunning, Func<string, string> BackedUp, Action<string> PutBack);

    public static int Run(string[] args)
    {
        var work = Path.Combine(Path.GetTempPath(), "slate-saves-selftest-" + Environment.ProcessId);
        string? disk = args.Length > 1 ? Path.Combine(Path.GetFullPath(args[1]), "slate-saves-selftest") : null;
        if (Process.GetProcessesByName("savagewind").Length + Process.GetProcessesByName("totk").Length > 0)
        {
            Console.WriteLine("Savage Wind or the TOTK PC recomp is running, so changing a save is refused, as it should be: close it, then run this again.");
            return 1;
        }
        try
        {
            foreach (var (game, process, make) in new (string, string, Func<string, List<Change>>)[] { ("BotW", "savagewind", Botw), ("TOTK", "totk", Totk), ("OoT", "longshot", Oot) })
            {
                var names = make(Fresh(work)).Select(c => c.Name).ToList();
                for (int i = 0; i < names.Count; i++)
                {
                    int n = i;
                    Change One(string at) => make(Fresh(at))[n];
                    Works(game, One(work));
                    Running(game, process, One(work), work);
                    CannotWrite(game, One(work));
                    if (disk != null) DiskFull(game, () => One(disk), disk);
                }
            }
            Folders(Fresh(work));
        }
        catch (Exception e) { fail++; Console.WriteLine("FAIL " + e); }
        finally { foreach (var d in new[] { work, disk }) if (d != null) Remove(d); }
        Console.WriteLine($"{pass} passed, {fail} failed");
        return fail == 0 ? 0 : 1;
    }

    // ---------------------------------------------------------------- what is checked for each

    static void Works(string game, Change c)
    {
        var before = Tree(c.Watched);
        c.Do();
        Check(!Same(before, Tree(c.Watched)), $"{game} {c.Name}: done");
        var made = Newest(c.Backups);
        Check(made != null && Same(before, Tree(c.BackedUp(made))), $"{game} {c.Name}: a complete backup of what was there");
        if (made == null) return;
        c.PutBack(made);
        Check(Same(before, Tree(c.Watched)), $"{game} {c.Name}: the backup restores it exactly");
    }

    static void Running(string game, string process, Change c, string work)
    {
        var before = Tree(c.Watched);
        int backups = Count(c.Backups);
        bool refused = false;
        using (Stand(process, work, c.Watched))
            try { (c.DoWhileRunning ?? c.Do)(); } catch (Exception e) when (e is IOException or SaveManager.SaveException) { refused = true; }
        Check(refused && Same(before, Tree(c.Watched)) && Count(c.Backups) == backups, $"{game} {c.Name}: refused while the game runs, nothing written");
    }

    static void CannotWrite(string game, Change c)
    {
        if (OperatingSystem.IsWindows() || Environment.UserName == "root") return;  // (a folder's read-only mark doesn't stop writing there)
        var before = Tree(c.Watched);
        Directory.CreateDirectory(c.Backups);
        File.SetUnixFileMode(c.Backups, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        bool refused = Fails(c.Do);
        File.SetUnixFileMode(c.Backups, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        Check(refused && Same(before, Tree(c.Watched)), $"{game} {c.Name}: backup folder can't be written: stopped, the save as it was");
    }

    /// <summary>The same change with less and less room, from enough for everything to none at all.</summary>
    static void DiskFull(string game, Func<Change> make, string disk)
    {
        int stopped = 0, done = 0;
        bool whole = true, half = false;
        for (long room = 0; room <= 640 * 1024; room += 32 * 1024)
        {
            var c = make();
            var before = Tree(c.Watched);
            var fill = Path.Combine(Path.GetDirectoryName(disk)!, "slate-fill");
            Fill(fill, disk, room);
            bool failed = Fails(c.Do);
            File.Delete(fill);
            var after = Tree(c.Watched);
            if (failed) { stopped++; whole &= Same(before, after); half |= Newest(c.Backups) is { } b && !Same(before, Tree(c.BackedUp(b))); }
            else { done++; whole &= Newest(c.Backups) is { } b && Same(before, Tree(c.BackedUp(b))); }
        }
        Check(stopped > 0 && done > 0 && whole, $"{game} {c0(make)}: disk full at {stopped} of {stopped + done} sizes: the save as it was each time, and never changed without a whole backup");
        Check(!half, $"{game} {c0(make)}: disk full: no half-made backup left to restore by mistake");
        static string c0(Func<Change> m) => m().Name;
    }

    // ---------------------------------------------------------------- the changes, game by game

    static List<Change> Botw(string at)
    {
        var data = Path.Combine(at, "sw data");
        var save = Path.Combine(data, "save");
        for (int s = 0; s < 3; s++) BotwSlot(Path.Combine(save, "save_0", s.ToString()), s);
        File.WriteAllBytes(Path.Combine(save, "save_0", "option.sav"), Flags(9));
        Directory.CreateDirectory(Path.Combine(save, "album"));
        File.WriteAllBytes(Path.Combine(save, "album", "picture.jpg"), Bytes(77, 20_000));
        var other = Path.Combine(at, "import", "save_0");
        BotwSlot(Path.Combine(other, "0"), 20);
        BotwSlot(Path.Combine(other, "4"), 24);
        var kept = Path.Combine(at, "kept backup", "save-1");
        BotwSlot(Path.Combine(kept, "save_0", "1"), 31);
        var t = SaveManager.Targets(new SwInstall(Path.Combine(at, "sw", "savagewind"), data))[0];
        Change C(string name, Action a) => new(name, save, save + "-backups", a, null, b => b, b => SaveManager.Restore(t, b));
        return
        [
            C("restore a backup", () => SaveManager.Restore(t, kept)),
            C("import a whole save", () => SaveManager.ImportAll(t, SaveManager.Inspect(other))),
            C("import one slot", () => SaveManager.ImportSlot(t, SaveManager.Inspect(other), "4", "1")),
            C("copy to another slot", () => SaveManager.CopySlot(t, "0", t, "2")),
            C("delete a slot", () => SaveManager.DeleteSlot(t, "1")),
            C("edit a slot", () => SaveManager.EditGameData(save, Path.Combine(save, "save_0", "0"), f => f.SetWord("PlayReport_PlayTime", 0, 12345) ? "edited" : "not there")),
        ];
    }

    static List<Change> Totk(string at)
    {
        var account = Path.Combine(at, "game", "profile", "save", "0123456789abcdef");
        string Slot(string dir, uint life)
        {
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, "progress.sav"), TotkSelfTest.MakeSave(Enumerable.Range(0, 5000).Select(i => (TotkSave.T.Int, i == 0 ? "PlayerStatus.MaxLife" : "Made.Up" + i, life + (uint)i))));
            File.WriteAllBytes(Path.Combine(dir, "caption.sav"), Bytes((int)life, 30_000));
            return dir;
        }
        var one = Slot(Path.Combine(account, "slot_00"), 12);
        var two = Slot(Path.Combine(account, "slot_01"), 40);
        var import = Slot(Path.Combine(at, "import", "slot_03"), 80);
        var root = Path.Combine(at, "backups");
        Change C(string name, string slot, Action a, Action running) => new(name, slot, root, a, running, b => Path.Combine(b, "0123456789abcdef", Path.GetFileName(slot)), b => TotkGame.Restore(root, Path.Combine(b, "0123456789abcdef", Path.GetFileName(slot)), slot));
        return
        [
            C("restore a backup or import a slot", two, () => TotkGame.Restore(root, import, two), () => TotkGame.Restore(import, two)),
            C("copy to another slot", two, () => TotkGame.Restore(root, one, two), () => TotkGame.CopyInto(one, account, "slot_01")),
            C("delete a slot", two, () => TotkGame.Delete(root, two), () => TotkGame.Delete(two)),
        ];
    }

    static List<Change> Oot(string at)
    {
        var profile = Path.Combine(at, "install", "profile");
        var account = Path.Combine(profile, "saves", "save", "00000000000000000000000000000a01");
        string Slot(string dir, int seed)
        {
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, "progress.sav"), Bytes(seed, 60_000));
            File.WriteAllBytes(Path.Combine(dir, "caption.sav"), Bytes(seed + 1, 30_000));
            return dir;
        }
        var one = Slot(Path.Combine(account, "slot_00"), 1);
        var two = Slot(Path.Combine(account, "slot_01"), 3);
        var kept = Slot(Path.Combine(at, "kept backup", "slot_04"), 5);
        File.WriteAllText(Path.Combine(profile, ".longshot.lock"), "");
        var root = Path.Combine(at, "backups");
        // (the profile said to be in use is another one: the save's own must be the one looked at)
        var elsewhere = Path.Combine(at, "another profile");
        Change C(string name, Action a) => new(name, two, root, a, null, b => Path.Combine(b, Path.GetFileName(account), "slot_01"), b => LongshotSaves.Restore(root, profile, Path.Combine(b, Path.GetFileName(account), "slot_01"), two));
        return
        [
            C("restore a backup", () => LongshotSaves.Restore(root, elsewhere, kept, two)),
            C("copy to another slot", () => LongshotSaves.Copy(root, elsewhere, one, account, "slot_01")),
        ];
    }

    /// <summary>The save folders the games are set to use, when that isn't the usual place.</summary>
    static void Folders(string at)
    {
        var sw = Path.Combine(at, "sw");
        Directory.CreateDirectory(sw);
        Check(SaveManager.DefaultSaveDir(sw) == Path.Combine(sw, "save"), "BotW: save/ in the data folder");
        File.WriteAllText(Path.Combine(sw, "savagewind.ini"), "volume = 1\r\nsave_dir = default\r\n");
        Check(SaveManager.DefaultSaveDir(sw) == Path.Combine(sw, "save"), "BotW: save_dir = default is the same");
        var own = Path.Combine(at, "my saves");
        BotwSlot(Path.Combine(own, "save_0", "0"), 1);
        File.WriteAllText(Path.Combine(sw, "savagewind.ini"), $"volume = 1\r\nsave_dir = {own} \r\n");
        var install = new SwInstall(Path.Combine(sw, "savagewind"), sw);
        Check(SaveManager.DefaultSaveDir(sw) == own && SaveManager.Slots(SaveManager.Targets(install)[0]).Count == 1, "BotW: the save folder chosen in Savage Wind (save_dir) is the one used");

        var totk = Path.Combine(at, "totk");
        Directory.CreateDirectory(totk);
        Check(TotkProgress.ProfileFolder(totk) == Path.Combine(totk, "profile"), "TOTK: profile/ beside the program");
        File.WriteAllText(Path.Combine(totk, "totk.ini"), "# profile_dir = no\n[paths]\nprofile_dir = \"other profile\"\n");
        Check(TotkProgress.ProfileFolder(totk) == Path.Combine(totk, "other profile"), "TOTK: the profile folder set in totk.ini (profile_dir) is the one used");
        var slot = Path.Combine(totk, "other profile", "save", "0123", "slot_00");
        Directory.CreateDirectory(Path.Combine(totk, "other profile", "save-tx", "work"));
        Check(!TotkProgress.Writing(slot), "TOTK: no save being written");
        File.WriteAllText(Path.Combine(totk, "other profile", "save-tx", "work", "x"), "");
        Check(TotkProgress.Writing(slot), "TOTK: a save being written in that profile is seen");

        // a change cut off half way (a crash, a power cut) left the slot beside its place
        var cut = Path.Combine(at, "cut", "0123", "slot_00");
        Directory.CreateDirectory(cut + ".old");
        File.WriteAllText(Path.Combine(cut + ".old", "progress.sav"), "the player's");
        var from = Path.Combine(at, "from");
        Directory.CreateDirectory(from);
        File.WriteAllText(Path.Combine(from, "progress.sav"), "new");
        SlotFiles.Replace(Path.Combine(at, "cut backups"), from, cut);
        Check(File.ReadAllText(Path.Combine(cut, "progress.sav")) == "new" && Newest(Path.Combine(at, "cut backups")) is { } kept && File.ReadAllText(Path.Combine(kept, "0123", "slot_00", "progress.sav")) == "the player's",
            "a slot left aside by a crash is backed up, not deleted");
        var twice = new[] { 1, 2, 3 }.Select(_ => SlotFiles.Backup(Path.Combine(at, "same second"), cut, "manual")).ToList();
        Check(twice.Distinct().Count() == 3 && SlotFiles.Why("20260102-030405-2-before-restore") == "before restore", "backups made in the same second don't write over each other");
    }

    // ---------------------------------------------------------------- made-up files

    static byte[] Bytes(int seed, int size) { var b = new byte[size]; new Random(seed).NextBytes(b); return b; }

    /// <summary>A made-up flag save: the header, sorted entries (one is the play time) and the footer.</summary>
    static byte[] Flags(int seed)
    {
        var m = new MemoryStream();
        var w = new BinaryWriter(m);
        w.Write(0x471f); w.Write(0xFFFFFFFF); w.Write(1);
        foreach (var h in Enumerable.Range(0, 5000).Select(i => SaveFile.Hash("Made_Up_" + i)).Append(SaveFile.Hash("PlayReport_PlayTime")).Order()) { w.Write(h); w.Write(seed); }
        w.Write(0xFFFFFFFF);
        return m.ToArray();
    }

    static void BotwSlot(string dir, int seed)
    {
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "game_data.sav"), Flags(seed));
        File.WriteAllBytes(Path.Combine(dir, "caption.jpg"), Bytes(seed, 5000));
    }

    // ---------------------------------------------------------------- helpers

    static bool Fails(Action a)
    {
        try { a(); return false; }
        catch (Exception e) when (e is IOException or SaveManager.SaveException or UnauthorizedAccessException) { return true; }
    }

    static Dictionary<string, byte[]> Tree(string dir) => !Directory.Exists(dir) ? [] :
        Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).ToDictionary(f => Path.GetRelativePath(dir, f), File.ReadAllBytes);

    static bool Same(Dictionary<string, byte[]> a, Dictionary<string, byte[]> b) => a.Count == b.Count && a.All(x => b.TryGetValue(x.Key, out var y) && x.Value.AsSpan().SequenceEqual(y));

    static string? Newest(string backups) => Directory.Exists(backups) ? Directory.GetDirectories(backups).OrderByDescending(Directory.GetCreationTimeUtc).ThenByDescending(d => d, StringComparer.Ordinal).FirstOrDefault() : null;
    static int Count(string backups) => Directory.Exists(backups) ? Directory.GetDirectories(backups).Length : 0;

    static string Fresh(string dir) { Remove(dir); Directory.CreateDirectory(dir); return dir; }
    static void Remove(string dir) { try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }

    /// <summary>Takes the disk's room up to what is left for the change.</summary>
    static void Fill(string file, string disk, long leave)
    {
        using var f = File.Create(file);
        var block = new byte[4096];
        try { while (new DriveInfo(Path.GetDirectoryName(disk)!).AvailableFreeSpace > leave) { f.Write(block); f.Flush(); } }
        catch (IOException) { }
    }

    /// <summary>A stand-in for the running game: for Longshot its profile's lock held, else a program of the game's name.</summary>
    static IDisposable Stand(string name, string work, string slot)
    {
        if (name == "longshot") return new FileStream(Path.Combine(LongshotLocks.OwnerOf(slot)!, ".longshot.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var dir = Path.Combine(work, "running");
        Directory.CreateDirectory(dir);
        ProcessStartInfo psi;
        if (OperatingSystem.IsWindows())
        {
            var exe = Path.Combine(dir, name + ".exe");
            File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), exe, true);
            psi = new ProcessStartInfo(exe, "-n 60 127.0.0.1") { RedirectStandardOutput = true, RedirectStandardInput = true };
        }
        else
        {
            var sh = Path.Combine(dir, name);
            File.WriteAllText(sh, "#!/bin/sh\nread x\n");
            File.SetUnixFileMode(sh, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            psi = new ProcessStartInfo(sh) { RedirectStandardInput = true };
        }
        var p = Process.Start(psi)!;
        for (int i = 0; i < 50 && Process.GetProcessesByName(name).Length == 0; i++) Thread.Sleep(50);
        return new Stop(p);
    }

    sealed class Stop(Process p) : IDisposable
    {
        public void Dispose() { try { p.Kill(true); p.WaitForExit(); } catch (InvalidOperationException) { } p.Dispose(); }
    }
}
