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
    static void Check(bool ok, string what) { if (ok) pass++; else fail++; Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}{way}"); }
    static string way = "";

    /// <summary>One way to change a save. Watched: the folder that must not change when it's refused or fails.</summary>
    sealed record Change(string Name, string Watched, string Backups, Action Do, Action? DoWhileRunning, Func<string, string> BackedUp, Action<string> PutBack);

    public static int Run(string[] args)
    {
        var work = Path.Combine(Path.GetTempPath(), "slate-saves-selftest-" + Environment.ProcessId);
        string? disk = args.Length > 1 ? Path.Combine(Path.GetFullPath(args[1]), "slate-saves-selftest") : null;
        if (Launcher.GameRunning() || TotkProgress.GameRunning())
        {
            Console.WriteLine("Savage Wind or the TOTK PC recomp is running, so changing a save is refused, as it should be: close it, then run this again.");
            return 1;
        }
        try
        {
            All(work, disk);
            // the same again with every folder reached through a link further up (games on another disk, /home on Silverblue)
            Directory.CreateDirectory(work + "-real");
            Link(work + "-link", work + "-real");
            way = " [through a link]";
            All(Path.Combine(work + "-link", "x"), null);
        }
        catch (Exception e) { fail++; Console.WriteLine("FAIL " + e); }
        finally { if (Directory.Exists(work + "-link")) SafeFiles.RemoveLink(work + "-link"); foreach (var d in new[] { work, work + "-real", disk }) if (d != null) Remove(d); }
        Console.WriteLine($"{pass} passed, {fail} failed");
        return fail == 0 ? 0 : 1;
    }

    static void All(string work, string? disk)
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
                // (the Windows program under Wine or Proton keeps its name)
                if (OperatingSystem.IsLinux() && process != "longshot") Running(game, process + ".exe", One(work), work);
                foreach (var part in game switch { "BotW" => new[] { "save_0", ".", ".." }, "TOTK" or _ => [".", ".."] }) Linked(game, make, n, work, part);
                foreach (var part in game == "BotW" ? new[] { "save_0", ".", "../save-backups", "save_0/1", "save_0/2" } : [".", ".."]) Unplugged(game, One(work), work, part);
                CannotWrite(game, One(work));
                if (disk != null) DiskFull(game, () => One(disk), disk);
                if (names[n] == "edit a slot") continue;  // (one file replaced in one step: nothing is set aside)
                ReadOnly(game, One(work));
                InTheWay(game, One(work));
                InUse(game, One(work));
            }
        }
        Folders(Fresh(work));
        Careful(Fresh(work));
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
        Check(refused && Same(before, Tree(c.Watched)) && Count(c.Backups) == backups, $"{game} {c.Name}: refused while the game runs{(process.EndsWith(".exe") ? $" (as {process}, under Wine)" : "")}, nothing written");
    }

    /// <summary>The same change when the folder it's made in (or one above) is a link to another place: whole backup, changed there, and the link stays.</summary>
    static void Linked(string game, Func<string, List<Change>> make, int n, string work, string part)
    {
        var c = make(Fresh(work))[n];
        var what = $"{game} {c.Name}, {(part == "save_0" ? "save_0" : part == "." ? game == "BotW" ? "the save folder" : "the slot" : "the folder above")} a link";
        var link = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(c.Watched, part)));
        var real = Path.Combine(work, "other disk", "the real one");
        var before = Tree(c.Watched);
        Directory.CreateDirectory(Path.GetDirectoryName(real)!);
        Directory.Move(link, real);
        Link(link, real);
        c.Do();
        var made = Newest(c.Backups);
        Check(made != null && Same(before, Tree(c.BackedUp(made))), $"{what}: a complete backup");
        bool gone = c.Name == "delete a slot" && part == ".";
        Check(gone && game != "BotW" ? Same(before, Tree(real)) && !Directory.Exists(link) && !SafeFiles.IsLink(link) : SafeFiles.IsLink(link) && !Same(before, Tree(c.Watched)), what + (gone && game != "BotW" ? ": only the link is removed, the folder it leads to stays as it was" : ": done where the link leads, and the link stays"));
        if (made == null) return;
        c.PutBack(made);
        Check(Same(before, Tree(c.Watched)), $"{what}: the backup restores it exactly");
    }

    /// <summary>The folder it's made in (or one above) is a link to a disk that isn't plugged in: refused, and that place isn't made anew.</summary>
    static void Unplugged(string game, Change c, string work, string part)
    {
        var link = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(c.Watched, part)));
        var disk = Path.Combine(work, "unplugged disk");
        Remove(link);
        Link(link, Path.Combine(disk, "saves"));
        string why = "";
        try { c.Do(); } catch (Exception e) when (e is IOException or InvalidDataException or SaveManager.SaveException) { why = e.Message; }
        // (TOTK's Delete and a copy from the same place find no save there before anything else)
        Check(why.Length > 0 && (why.Contains("isn't there") || c.Name == "delete a slot" || part == "..") && !Directory.Exists(disk) && SafeFiles.IsLink(link) && Count(c.Backups) == 0, $"{game} {c.Name}, {part} a link to a disk that isn't there: refused, nothing made ({why})");
        SafeFiles.RemoveLink(link);
    }

    /// <summary>A program has the save open, so it can't be moved (Windows): refused with what to do, and trying again makes no second backup.</summary>
    static void InUse(string game, Change c)
    {
        var before = Tree(c.Watched);
        string Try() { try { c.Do(); return ""; } catch (Exception e) when (e is IOException or SaveManager.SaveException) { return e.Message; } }
        SafeFiles.Stuck = (from, to) => to != null && (to.EndsWith(SafeFiles.Old, StringComparison.Ordinal) || to.EndsWith(SafeFiles.Gone, StringComparison.Ordinal));
        string first = Try();
        int made = Count(c.Backups);
        string second = Try();
        Check(first.Contains("can't be moved. Close the program that uses it, then try again") && second == first && Same(before, Tree(c.Watched)) && made == 1 && Count(c.Backups) == 1, $"{game} {c.Name}: a save another program has open: refused with what to do, one backup");
        SafeFiles.Stuck = null;
        c.Do();
        Check(!Same(before, Tree(c.Watched)) && Count(c.Backups) == 1 && Same(before, Tree(c.BackedUp(Newest(c.Backups)!))), $"{game} {c.Name}: and done once it's closed, with that backup");
    }

    /// <summary>A link to a folder; on Windows a junction, which needs no special rights.</summary>
    static void Link(string at, string to)
    {
        if (!OperatingSystem.IsWindows()) { Directory.CreateSymbolicLink(at, to); return; }
        using var p = Process.Start(new ProcessStartInfo("cmd", $"/c mklink /J \"{at}\" \"{to}\"") { RedirectStandardOutput = true })!;
        p.WaitForExit();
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

    /// <summary>A save with read-only files (Windows) or folders (else), changed twice with a restore after each: nothing stays beside it.</summary>
    static void ReadOnly(string game, Change c)
    {
        var before = Tree(c.Watched);
        bool whole = true, clean = true;
        for (int i = 0; i < 2; i++)
        {
            Protect(c.Watched); c.Do();
            var made = Newest(c.Backups)!;
            whole &= Same(before, Tree(c.BackedUp(made)));
            Protect(c.Watched); c.PutBack(made);
            clean &= Beside(c).Count == 0;
        }
        Check(whole && Same(before, Tree(c.Watched)), $"{game} {c.Name}: twice with read-only files, restored after each");
        Check(clean && Count(c.Backups) == (game != "BotW" && c.Name == "delete a slot" ? 1 : 4), $"{game} {c.Name}: nothing left beside the save, and one backup for each state of it that was changed");  // (deleted, restored and deleted again: the first backup holds it)
    }

    /// <summary>(A slot's folder that can't be written stands for Windows' read-only files, which can't be deleted there.)</summary>
    static void Protect(string dir)
    {
        if (!Directory.Exists(dir)) return;
        foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)) if (!SafeFiles.IsLink(f)) File.SetAttributes(f, FileAttributes.ReadOnly);
        if (OperatingSystem.IsWindows()) return;
        foreach (var d in Directory.GetDirectories(dir, "*", SearchOption.AllDirectories).Append(dir))
            if (Directory.GetDirectories(d).Length == 0) File.SetUnixFileMode(d, UnixFileMode.UserRead | UnixFileMode.UserExecute);
    }

    static List<string> Beside(Change c) => [.. Directory.GetFileSystemEntries(Path.GetDirectoryName(c.Watched)!, "*", SearchOption.AllDirectories).Where(f => Path.GetFileName(f).Contains(".slate-"))];

    /// <summary>What an earlier change left, and can't be deleted: the change goes on when it can be renamed, else it's refused with the reason. One copy of it.</summary>
    static void InTheWay(string game, Change c)
    {
        var slot = game == "BotW" ? Path.Combine(c.Watched, "save_0", "1") : c.Watched;
        var left = slot + SafeFiles.Old;
        Directory.CreateDirectory(left); File.WriteAllText(Path.Combine(left, "progress.sav"), "older");
        // (without what Slate Companion set aside)
        Dictionary<string, byte[]> Saves() => Tree(c.Watched).Where(x => !x.Key.Contains(".slate-")).ToDictionary();
        var before = Saves();
        int Kept() => Directory.Exists(c.Backups) ? Directory.GetDirectories(c.Backups, "*leftover*").Length : 0;
        string Try() { try { c.Do(); return ""; } catch (Exception e) when (e is IOException or SaveManager.SaveException) { return e.Message; } }
        SafeFiles.Stuck = (from, to) => from.EndsWith("1" + SafeFiles.Old, StringComparison.Ordinal);
        string first = Try(), second = Try();
        Check(first.Contains(Path.GetFileName(left)) && first.Contains("It is backed up, but it can't be moved or deleted") && second == first && Same(before, Saves()) && File.Exists(Path.Combine(left, "progress.sav")) && Kept() == 1, $"{game} {c.Name}: a leftover in use: refused with the reason, nothing changed, one copy of it");
        SafeFiles.Stuck = (from, to) => to == null;
        first = Try();
        var after = Saves();
        SafeFiles.PutBackAll(Path.GetDirectoryName(slot), () => null);
        Check(first == "" && !Same(before, after) && Same(after, Saves()) && !Directory.Exists(left) && Kept() == 1, $"{game} {c.Name}: a leftover that can only be renamed: done, it isn't put back, still one copy");
        c.PutBack(Directory.GetDirectories(c.Backups).Where(d => !d.Contains("leftover")).OrderBy(SlotFiles.Made).Last());
        Check(Same(before, Saves()) && Kept() == 1, $"{game} {c.Name}: and restored, with the old one still undeletable");
        SafeFiles.Stuck = null;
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
            C("restore a backup or import a slot", two, () => TotkGame.Restore(root, import, two), () => TotkGame.Restore(root, import, two, () => TotkGame.Busy(two))),
            C("copy to another slot", two, () => TotkGame.Restore(root, one, two), () => TotkGame.Restore(root, one, two, () => TotkGame.Busy(two))),
            C("delete a slot", two, () => TotkGame.Delete(root, two), () => TotkGame.Delete(root, two, () => TotkGame.Busy(two))),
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
        Change C(string name, Action a) => new(name, two, root, a, null, b => Path.Combine(b, Path.GetFileName(account), "slot_01"), b => LongshotSaves.Restore(root, Path.Combine(b, Path.GetFileName(account), "slot_01"), two, profile));
        return
        [
            C("restore a backup", () => LongshotSaves.Restore(root, kept, two, elsewhere)),
            C("copy to another slot", () => LongshotSaves.Copy(root, one, account, "slot_01", elsewhere)),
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
        var tx = Path.Combine(totk, "other profile", "save-tx");
        Check(!TotkProgress.Unfinished(slot), "TOTK: no save-tx: no save unfinished");
        Directory.CreateDirectory(tx);
        Check(!TotkProgress.Unfinished(slot), "TOTK: save-tx empty: no save unfinished");
        foreach (var name in new[] { "new", "old", "ready-0000000001" })
        {
            Directory.CreateDirectory(Path.Combine(tx, name));
            Check(TotkProgress.Unfinished(slot), $"TOTK: save-tx/{name} alone is a save cut off");
            Directory.Delete(Path.Combine(tx, name));
        }
        var working = Path.Combine(tx, "work");
        Directory.CreateDirectory(working);
        Check(!TotkProgress.Unfinished(slot), "TOTK: the game's working copy, empty, is no unfinished save");
        Directory.CreateDirectory(Path.Combine(working, "slot_00"));
        File.WriteAllText(Path.Combine(working, "slot_00", "progress.sav"), "working copy");
        File.WriteAllText(Path.Combine(working, "x"), "");
        Check(!TotkProgress.Unfinished(slot), "TOTK: the working copy the game leaves when it closes is no unfinished save");
        Directory.CreateDirectory(slot);
        File.WriteAllText(Path.Combine(slot, "progress.sav"), "the player's");
        var other = Path.Combine(at, "totk from");
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(other, "progress.sav"), "restored");
        string? Cut() => TotkProgress.Unfinished(slot) ? "cut off" : null;
        string Now() => File.ReadAllText(Path.Combine(slot, "progress.sav"));
        foreach (var name in new[] { "new", "old", "ready-0000000001" })
        {
            Directory.CreateDirectory(Path.Combine(tx, name, "slot_00"));
            File.WriteAllText(Path.Combine(tx, name, "slot_00", "progress.sav"), name);
            Check(Fails(() => SlotFiles.Replace(Path.Combine(at, "totk backups"), other, slot, Cut)) && Fails(() => SlotFiles.Delete(Path.Combine(at, "totk backups"), slot, Cut)) && Now() == "the player's"
                && File.ReadAllText(Path.Combine(tx, name, "slot_00", "progress.sav")) == name, $"TOTK: a save cut off (save-tx/{name}, beside work): refused, nothing touched");
            Directory.Delete(Path.Combine(tx, name), true);
        }
        SlotFiles.Replace(Path.Combine(at, "totk backups"), other, slot, Cut);
        Check(Now() == "restored" && File.ReadAllText(Path.Combine(working, "slot_00", "progress.sav")) == "working copy" && Directory.GetFileSystemEntries(tx).Length == 1, "TOTK: with only the working copy there, a restore works, and leaves it alone");
        if (!OperatingSystem.IsWindows())
        {
            Directory.Move(working, Path.Combine(at, "work elsewhere"));
            Directory.CreateSymbolicLink(working, Path.Combine(at, "work elsewhere"));
            Check(!TotkProgress.Unfinished(slot), "TOTK: the working copy as a link is no unfinished save");
            Directory.CreateSymbolicLink(Path.Combine(tx, "ready-0000000002"), Path.Combine(at, "work elsewhere"));
            Check(TotkProgress.Unfinished(slot), "TOTK: a cut-off save as a link is seen");
            Directory.Move(tx, Path.Combine(at, "tx elsewhere"));
            Directory.CreateSymbolicLink(tx, Path.Combine(at, "tx elsewhere"));
            Check(TotkProgress.Unfinished(slot), "TOTK: also when save-tx is a link");
            Directory.Delete(Path.Combine(at, "tx elsewhere"), true);
            Check(TotkProgress.Unfinished(slot), "TOTK: save-tx as a link to nowhere: can't be told, so refused");
            File.Delete(tx);
        }

        File.WriteAllText(Path.Combine(sw, "savagewind.ini"), $"save_dir = {sw}\nsave_dir = {own}\n");
        Check(SaveManager.DefaultSaveDir(sw) == own, "BotW: save_dir there twice: the last one, as Savage Wind reads it");
        Environment.SetEnvironmentVariable("SAVAGEWIND_SAVE_DIR", Path.Combine(at, "override"));
        Check(SaveManager.Targets(install) is [{ InUse: true } over, { InUse: false }] && over.SaveDir == Path.Combine(at, "override"), "BotW: SAVAGEWIND_SAVE_DIR is the folder in use when it's set");
        Environment.SetEnvironmentVariable("SAVAGEWIND_SAVE_DIR", null);

        // a change cut off half way (a crash, a power cut) left the slot beside its place
        var cut = Path.Combine(at, "cut", "0123", "slot_00");
        Directory.CreateDirectory(cut + ".old");
        Directory.CreateDirectory(cut + ".restoring");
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

    /// <summary>What must hold whatever goes wrong: nothing changed without a whole backup, and only what was named.</summary>
    static void Careful(string at)
    {
        string root = Path.Combine(at, "backups"), account = Path.Combine(at, "p", "saves", "save", "0123");
        string Slot(string name, string text)
        {
            var d = Path.Combine(account, name);
            Remove(d);
            Directory.CreateDirectory(d);
            File.WriteAllText(Path.Combine(d, "progress.sav"), text);
            File.WriteAllText(Path.Combine(d, "caption.sav"), text);
            return d;
        }
        string Text(string slot) => File.Exists(Path.Combine(slot, "progress.sav")) ? File.ReadAllText(Path.Combine(slot, "progress.sav")) : "(gone)";
        var one = Slot("slot_00", "one");
        var two = Slot("slot_01", "two");

        // the game started, or the slot written to, between the backup and the change
        int asked = 0;
        Check(Fails(() => SlotFiles.Replace(root, one, two, () => ++asked > 2 ? "it runs" : null)) && Text(two) == "two" && asked == 3, "a game started while the backup was made: noticed before the slot is touched");
        asked = 0; Remove(root);
        Check(Fails(() => SlotFiles.Replace(root, one, two, () => { if (++asked == 3) File.WriteAllText(Path.Combine(two, "progress.sav"), "newer"); return null; })) && Text(two) == "newer", "a slot written to after its backup: left as it is");
        Check(Fails(() => SlotFiles.Delete(root, two, () => { File.AppendAllText(Path.Combine(two, "progress.sav"), "!"); return null; })) && Text(two).StartsWith("newer!"), "the same for Delete");
        // (also when the backup was there already)
        two = Slot("slot_01", "two"); asked = 0; Remove(root); SlotFiles.Backup(root, two, "manual");
        Check(Fails(() => SlotFiles.Replace(root, one, two, () => { if (++asked == 2) File.WriteAllText(Path.Combine(two, "progress.sav"), "newer"); return null; })) && Text(two) == "newer" && Count(root) == 1, "and when the newest backup already held it");
        // the new slot can't be moved into place: the old one comes back
        two = Slot("slot_01", "two"); asked = 0; Remove(root);
        Check(Fails(() => SlotFiles.Replace(root, one, two, () => { if (++asked == 3) Directory.Delete(two + SafeFiles.New, true); return null; })) && Text(two) == "two" && Directory.GetDirectories(account).Length == 2, "a new slot that can't be put in place: the old one is back, and nothing is left beside it");
        string placeA = Path.Combine(at, "swap a"), placeB = Path.Combine(at, "swap b");
        foreach (var d in new[] { placeA, placeB, placeA + SafeFiles.New }) { Directory.CreateDirectory(d); File.WriteAllText(Path.Combine(d, "f"), d); }
        Check(Fails(() => SafeFiles.Swap([(placeA + SafeFiles.New, placeA), (placeB + SafeFiles.New, placeB)], () => { })) && File.ReadAllText(Path.Combine(placeA, "f")) == placeA && File.ReadAllText(Path.Combine(placeB, "f")) == placeB, "two folders changed together, the second fails: both are back");

        // a copy that isn't the same as what it was made of (a bad disk): noticed, in the backup and in the new slot
        foreach (var nth in new[] { 1, 2 })
        {
            two = Slot("slot_01", "two");
            int copies = 0;
            SafeFiles.AfterCopy = d => { if (++copies == nth) { var f = Directory.GetFiles(d, "progress.sav", SearchOption.AllDirectories)[0]; var b = File.ReadAllBytes(f); b[^1] ^= 1; File.WriteAllBytes(f, b); } };
            Remove(root);
            bool stopped = Fails(() => SlotFiles.Replace(root, one, two)); int made = copies; copies = 0;
            bool kept = nth == 2 || (Fails(() => SlotFiles.Delete(root, two)) && Count(root) == 0);
            SafeFiles.AfterCopy = null;
            Check(stopped && made == nth && kept && Text(two) == "two", $"a copy that differs in one byte ({(nth == 1 ? "the backup" : "the new slot")}): stopped, nothing changed");
        }

        // a slot that is deleted stays deleted, also with an older one left beside it by a change that was done
        two = Slot("slot_01", "two"); Slot("slot_01" + SafeFiles.Old, "older"); Remove(root);
        SlotFiles.Delete(root, two); SafeFiles.PutBackAll(account, () => null);
        Check(!Directory.Exists(two), "a deleted slot doesn't come back from what an earlier change left");
        Check(LongshotSaves.Backups(root) is { Count: 2 } kept2 && kept2.Any(b => b.Label == "Left from an earlier change" && Text(b.Folder) == "older") && !Directory.Exists(two + SafeFiles.Old), "and that is kept as a backup of its own");
        two = Slot("slot_01", "two"); Slot("slot_01" + SafeFiles.Old, "older"); Slot("slot_01" + SafeFiles.Gone, "deleted once"); Remove(root);
        SlotFiles.Replace(root, one, two);
        Check(Text(two) == "one" && LongshotSaves.Backups(root).Select(b => Text(b.Folder)).Order().SequenceEqual(["deleted once", "older", "two"]), "the same when a slot is replaced: both kept");
        two = Slot("slot_01", "two"); Slot("slot_01" + SafeFiles.Old, "older"); Remove(root); File.WriteAllText(root, "in the way");
        Check(Fails(() => SlotFiles.Delete(root, two)) && Text(two) == "two" && Text(two + SafeFiles.Old) == "older", "a leftover that can't be backed up: nothing changed");
        File.Delete(root); Remove(two + SafeFiles.Old);
        two = Slot("slot_01", "two"); Slot("slot_01.old", "older"); Slot("slot_01.restoring", "half");
        SlotFiles.Delete(root, two); SafeFiles.PutBackAll(account, () => null);
        Check(!Directory.Exists(two), "nor from what 1.2.1 left");
        foreach (var left in Directory.GetDirectories(account).Where(d => Path.GetFileName(d).Contains('.'))) Remove(left);
        two = Slot("slot_01", "two");

        // a slot that a cut-off change left aside, deleted from a list drawn before: put back first, so the backup has it
        Remove(root); two = Slot("slot_01", "only"); Directory.Move(two, two + SafeFiles.Old);
        SlotFiles.Delete(root, two);
        Check(!Directory.Exists(two) && !Directory.Exists(two + SafeFiles.Old) && LongshotSaves.Backups(root) is [{ Label: "Before delete" } b1] && Text(b1.Folder) == "only", "a slot left aside by a cut-off change can be deleted, with its backup");
        two = Slot("slot_01", "two");

        // the newest backup does only when it holds the same, is of the same profile, and isn't the save itself
        Remove(root);
        SlotFiles.Backup(root, two, "manual", null, "here"); SlotFiles.Backup(root, two, "manual", null, "here");
        Check(Count(root) == 2, "a backup that is asked for is always made");
        SlotFiles.Replace(root, one, two, null, "elsewhere"); two = Slot("slot_01", "two");
        Check(Count(root) == 3, "one of another profile doesn't count for a change");
        Remove(root); Directory.CreateDirectory(Path.Combine(root, "20260101-000000-manual", "0123")); Link(Path.Combine(root, "20260101-000000-manual", "0123", "slot_01"), two);
        SlotFiles.Replace(root, one, two);
        Check(Count(root) == 2 && LongshotSaves.Backups(root).Any(b => Text(b.Folder) == "two"), "nor one that is a link to the save");
        SafeFiles.RemoveLink(Path.Combine(root, "20260101-000000-manual", "0123", "slot_01"));

        // a link in what Slate Companion set aside: only the link goes, and nothing stays
        two = Slot("slot_01", "two"); Remove(root); var mine = Path.Combine(at, "mine"); Directory.CreateDirectory(mine); File.WriteAllText(Path.Combine(mine, "f"), "the player's");
        Slot("slot_01" + SafeFiles.Old, "older"); Link(Path.Combine(two + SafeFiles.Old, "j"), mine);
        SlotFiles.Replace(root, one, two);
        Check(Text(two) == "one" && File.ReadAllText(Path.Combine(mine, "f")) == "the player's" && !Directory.GetFileSystemEntries(account).Any(d => Path.GetFileName(d).Contains(".slate-")), "a link in a leftover: only the link goes, the leftover is gone whole");
        two = Slot("slot_01", "two"); Remove(root);
        Link(Path.Combine(account, "slot_02"), Path.Combine(at, "nowhere"));
        Check(Fails(() => SlotFiles.Backup(root, Path.Combine(account, "slot_02"), "manual")) && Count(root) == 0 && SafeFiles.DeadLinks(account) is ["slot_02"], "a slot that leads nowhere: no backup of it, and it's seen");
        SafeFiles.RemoveLink(Path.Combine(account, "slot_02"));

        // unfinished backups stay where they are, and aren't listed; so does everything else in that folder
        Remove(root);
        foreach (var d in new[] { "20260101-000000-manual.partial", "my own.partial" }) { Directory.CreateDirectory(Path.Combine(root, d, "0123", "slot_01")); File.WriteAllText(Path.Combine(root, d, "0123", "slot_01", "progress.sav"), "half"); }
        SlotFiles.Backup(root, two, "manual");
        Check(Directory.GetDirectories(root, "*.partial").Length == 2 && LongshotSaves.Backups(root).Count == 1, "unfinished backups are left alone, and not listed");
        Remove(root);

        // the log and "Copy details", which players paste: also without Windows' short form of the name
        Check(Log.Scrub(@"D:\PEOPLE\LONGNA~1\AppData\Local\Temp\x, D:\People\Long Name.old, D:\People\Long Name\y", [@"D:\People\Long Name", @"D:\People\LONGNA~1"]) == @"~\AppData\Local\Temp\x, ~.old, ~\y", "the log shortens the user folder, by its short name too");

        // error windows: a path without the user's name, which can be pasted
        Check(Log.Shown(@"Access to 'D:\People\Some One\AppData\x' is denied, D:\People\Some One2\y, ~\z, SLOT~1\a", [@"D:\People\some one"], true) == @"Access to '%USERPROFILE%\AppData\x' is denied, D:\People\Some One2\y, %USERPROFILE%\z, SLOT~1\a"
            && Log.Shown("/people/one/x and /disk/people/one, /people/one2/y", ["/people/one", "/disk/people/one"], false) == "~/x and ~, /people/one2/y", "error windows show the user folder as %USERPROFILE% or ~");

        // the folder for temporary files can't be written: said so, not "another Slate Companion"
        if (!OperatingSystem.IsWindows())
        {
            var tmp = Environment.GetEnvironmentVariable("TMPDIR");
            string why = "";
            Environment.SetEnvironmentVariable("TMPDIR", Path.Combine(at, "no such folder"));
            try { SlotFiles.Replace(root, one, two); } catch (IOException e) { why = e.Message; }
            Environment.SetEnvironmentVariable("TMPDIR", tmp);
            Check(why.Contains("temporary files") && Text(two) == "two", "no folder for temporary files: says so, nothing changed");
        }

        // links in a slot: followed for the backup when it's the slot itself, else refused
        foreach (var (what, to) in new[] { ("a link in the slot", one), ("a link to nowhere in the slot", Path.Combine(at, "nowhere")), ("a link in a circle", account) })
        {
            two = Slot("slot_01", "two");
            Link(Path.Combine(two, "sub"), to);
            bool refused = Fails(() => SlotFiles.Replace(root, one, two)) & Fails(() => SlotFiles.Delete(root, two));
            Check(refused && Text(two) == "two" && Text(one) == "one", $"{what}: refused, nothing changed");
            SafeFiles.RemoveLink(Path.Combine(two, "sub"));
        }
        two = Slot("slot_01", "two");
        var alias = Path.Combine(account, "slot_02");
        Link(alias, two);
        Check(Fails(() => SlotFiles.Replace(root, two, alias)) && Text(two) == "two", "a slot copied onto itself through a link: refused");
        SafeFiles.RemoveLink(alias);

        // Breath of the Wild: one slot of the save is a link
        {
            var data = Path.Combine(at, "sw"); var save = Path.Combine(data, "save"); var away = Path.Combine(at, "away", "1");
            for (int s = 0; s < 2; s++) BotwSlot(Path.Combine(save, "save_0", s.ToString()), s);
            Directory.CreateDirectory(Path.GetDirectoryName(away)!);
            Directory.Move(Path.Combine(save, "save_0", "1"), away);
            Link(Path.Combine(save, "save_0", "1"), away);
            var t = SaveManager.Targets(new SwInstall(Path.Combine(data, "savagewind"), data))[0];
            var before = Tree(save); var there = Tree(away);
            var whole = SaveManager.Backup(t);
            Check(whole != null && Same(before, Tree(whole)), "BotW: a slot that is a link is in the backup");
            Check(Fails(() => SaveManager.Restore(t, whole!)) && Same(before, Tree(save)) && SafeFiles.IsLink(Path.Combine(save, "save_0", "1")), "BotW: a whole restore that would lose that link: refused, nothing changed");
            SaveManager.CopySlot(t, "0", t, "1");
            Check(SafeFiles.IsLink(Path.Combine(save, "save_0", "1")) && Same(Tree(Path.Combine(save, "save_0", "0")), Tree(away)), "BotW: a copy into it is written where it leads");
            SaveManager.DeleteSlot(t, "1");
            Check(Same(Tree(away), Tree(Path.Combine(save, "save_0", "0"))) && !Directory.Exists(Path.Combine(save, "save_0", "1")) && Newest(save + "-backups") is { } b && Same(Tree(Path.Combine(b, "save_0", "1")), Tree(Path.Combine(save, "save_0", "0"))), "BotW: deleting it backs up what was there first");
            // what an earlier change (or 1.2.1, whose backups left out links) left is kept before anything is changed
            foreach (var left in new[] { save + SafeFiles.Old, Path.Combine(save, "save_0", "0" + SafeFiles.Gone), away + SafeFiles.Old }) { Directory.CreateDirectory(left); File.WriteAllText(Path.Combine(left, "f"), left); }
            Remove(away); Directory.CreateDirectory(away); BotwSlot(away, 5); Link(Path.Combine(save, "save_0", "1"), away);
            var half = Path.Combine(save + "-backups", ".making-save-20260101-000000"); Directory.CreateDirectory(half);
            SaveManager.DeleteSlot(t, "1");
            var keptOnes = Directory.GetDirectories(save + "-backups", "leftover-*").SelectMany(d => Directory.GetFiles(d, "f", SearchOption.AllDirectories)).Select(File.ReadAllText).Order().ToList();
            Check(keptOnes.SequenceEqual(new[] { save + SafeFiles.Old, Path.Combine(save, "save_0", "0" + SafeFiles.Gone), away + SafeFiles.Old }.Order()) && Directory.Exists(away) && !Directory.Exists(away + SafeFiles.Old), "BotW: leftovers of an earlier change are kept before a slot is deleted");
            Check(Directory.Exists(half) && SaveManager.Backups(t).All(b => Path.GetFileName(b.path).StartsWith("save-", StringComparison.Ordinal)), "BotW: an unfinished backup is left alone, and neither it nor a leftover is listed");
            // a link that leads nowhere is named
            string says = "";
            Link(Path.Combine(save, "save_0", "7"), Path.Combine(at, "unplugged disk"));
            try { SaveManager.Backup(t); } catch (Exception e) { says = e.Message; }
            Check(says.Contains(Path.Combine("save_0", "7") + " is a link to") && says.Contains("unplugged disk"), "BotW: a link that leads nowhere is named");
            SafeFiles.RemoveLink(Path.Combine(save, "save_0", "7"));
            // a save folder that is a link: the lock beside the folder it leads to counts too
            var there2 = Path.Combine(at, "away", "whole");
            Remove(there2); Directory.Move(save, there2); Link(save, there2);
            before = Tree(save);
            using (var g = new FileStream(there2 + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, OperatingSystem.IsWindows() ? FileShare.ReadWrite : FileShare.None))
            {
                if (OperatingSystem.IsWindows()) g.Lock(0, 1);
                Check(Fails(() => SaveManager.CopySlot(t, "0", t, "2")) && Same(before, Tree(save)), "BotW: a game that has the folder the save folder leads to: refused");
            }
            SafeFiles.RemoveLink(save); Directory.Move(there2, save);

            // the game started while a slot is edited
            if (!OperatingSystem.IsMacOS())
            {
                before = Tree(save);
                IDisposable? game = null;
                bool stopped = Fails(() => SaveManager.EditGameData(save, Path.Combine(save, "save_0", "0"), f => { game = Stand("savagewind", at, save); return f.SetWord("PlayReport_PlayTime", 0, 4711) ? "edited" : "not there"; }));
                game?.Dispose();
                Check(stopped && Same(before, Tree(save)), "BotW: the game started during a change: noticed before the save is touched");
            }
            // a whole restore cut off by a crash, with save_0 a link: the folder it leads to is put back
            var far = Path.Combine(at, "away", "save_0");
            Directory.Move(Path.Combine(save, "save_0"), far); Link(Path.Combine(save, "save_0"), far);
            before = Tree(save);
            Directory.Move(far, far + SafeFiles.Old);
            Check(SaveManager.Slots(t).Count == 1 && Same(before, Tree(save)), "BotW: save_0 a link and a restore cut off by a crash: put back when the saves are listed");
            Directory.Move(far, far + SafeFiles.Old);
            SaveManager.Restore(t, whole!);
            Check(Same(Tree(whole!), Tree(save)) && SafeFiles.IsLink(Path.Combine(save, "save_0")) && Same(before, Tree(Newest(save + "-backups")!)), "BotW: and before the next restore, so its backup is complete");
            // a slot left aside by a crash is back in the list, and older leftovers aren't shown
            Directory.Move(Path.Combine(save, "save_0", "0"), Path.Combine(save, "save_0", "0" + SafeFiles.Old));
            Check(SaveManager.Slots(t).Select(x => x.Name).SequenceEqual(["0", "1"]), "BotW: a slot left aside by a crash is put back when the saves are listed");
        }

        // leftovers beside the slots aren't slots, and one cut off is put back
        foreach (var (n, slots) in new (string, Func<List<string>>)[] { ("TOTK", () => [.. TotkProgress.SlotsOf(account).Select(x => x.Name)]), ("OoT", () => [.. LongshotSaves.Slots(account).Select(x => x.Name)]) })
        {
            foreach (var left in new[] { "slot_00.old", "slot_01.restoring", "slot_00" + SafeFiles.Old, "slot_05.my copy" }) Slot(left, "left");
            Check(slots() is ["slot_00", "slot_01"], $"{n}: leftovers of a change aren't listed as slots");
            foreach (var left in Directory.GetDirectories(account).Where(d => Path.GetFileName(d).Contains('.'))) Remove(left);
        }
        Directory.Move(one, one + SafeFiles.Old);
        SafeFiles.PutBackAll(account, () => "it runs");
        bool waited = !Directory.Exists(one);
        SafeFiles.PutBackAll(account, () => null);
        Check(waited && Text(one) == "one", "a slot left aside by a crash is put back, not while the game runs");
        Slot("slot_03.old", "the player's own"); SafeFiles.PutBackAll(account, () => null);
        Check(!Directory.Exists(Path.Combine(account, "slot_03")) && Directory.Exists(Path.Combine(account, "slot_03.old")), "a folder of the player's own (slot_03.old) is left alone");
        Remove(Path.Combine(account, "slot_03.old"));

        // Longshot's lock: one that can't be read, and a saves folder shared by two profiles through a link
        var profile = Path.Combine(at, "p");
        if (!OperatingSystem.IsWindows() && Environment.UserName != "root")
        {
            var locked = Path.Combine(profile, ".longshot.lock");
            File.WriteAllText(locked, ""); File.SetUnixFileMode(locked, UnixFileMode.None);
            Check(LongshotLocks.Busy(profile) != null && Fails(() => LongshotSaves.Restore(root, one, two)) && Text(two) == "two", "OoT: a lock that can't be read counts as the game running");
            File.Delete(locked);
        }
        var second = Path.Combine(at, "second");
        Directory.CreateDirectory(second);
        Link(Path.Combine(second, "saves"), Path.Combine(profile, "saves"));
        File.WriteAllText(Path.Combine(profile, ".longshot.lock"), "");
        using (new FileStream(Path.Combine(profile, ".longshot.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Check(Fails(() => LongshotSaves.Copy(root, Path.Combine(second, "saves", "save", "0123", "slot_00"), Path.Combine(second, "saves", "save", "0123"), "slot_01", second)) && Text(two) == "two", "OoT: saves reached through a link: refused while the profile they are in is played");
        // no backup of a slot the game may be writing
        using (new FileStream(Path.Combine(profile, ".longshot.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            int had = Count(root);
            Check(Fails(() => LongshotSaves.Backup(root, one, "manual")) && Count(root) == had, "OoT: Back up is refused while the game runs");
        }
        using (Stand("totk", at, one))
        {
            int had = Count(root);
            Check(Fails(() => TotkGame.Backup(root, one, "by-hand", () => TotkGame.Busy(one))) && Count(root) == had, "TOTK: Back up is refused while the game runs");
        }

        // the last backup made is the first in the list, whatever the save's own date; all are there
        var many = Path.Combine(at, "many");
        for (int i = 0; i < 45; i++) SlotFiles.Backup(many, two, "manual");
        File.SetLastWriteTimeUtc(Path.Combine(one, "progress.sav"), new DateTime(2020, 1, 1)); File.SetLastWriteTimeUtc(Path.Combine(one, "caption.sav"), new DateTime(2020, 1, 1));
        var last = SlotFiles.Backup(many, one, "manual");
        Check(LongshotSaves.Backups(many) is { Count: 46 } list && list[0].Folder == last && list[0].Time.Year is 2019 or 2020, "a backup just made of an old save is the first of 46, with the save's own date");
        // half a backup is never in the list
        Directory.Move(Path.GetDirectoryName(Path.GetDirectoryName(last))!, Path.GetDirectoryName(Path.GetDirectoryName(last)) + ".partial");
        Check(LongshotSaves.Backups(many).Count == 45, "a backup that was never finished isn't listed");

        // two Slate Companions: one change at a time
        using (SaveTurn.Take())
            Check(Fails(() => SlotFiles.Replace(root, one, two)) && Text(two) == "two", "another Slate Companion is changing a save: this one waits, then changes nothing");
        int lost = 0, broken = 0;
        for (int k = 0; k < 60; k++)
        {
            Remove(root);
            two = Slot("slot_01", "original");
            var x = Slot("slot_10", "xxxx"); var y = Slot("slot_11", "yyyy");
            Task.WaitAll(new[] { x, y }.Select(f => Task.Run(() => Fails(() => SlotFiles.Replace(root, f, two)))).ToArray());
            if (!Directory.EnumerateFiles(root, "progress.sav", SearchOption.AllDirectories).Any(f => File.ReadAllText(f) == "original")) lost++;
            if (Text(two) is not ("xxxx" or "yyyy") || Directory.GetFiles(two).Select(File.ReadAllText).Distinct().Count() != 1) broken++;
        }
        Check(lost == 0 && broken == 0, $"two changes of one slot at the same moment, 60 times: the original always in a backup, the slot always whole ({lost}, {broken})");

        // Tears of the Kingdom: the question names both profiles
        var asks = TotkGame.RestoreQuestion(new TotkGame.BackupSlot("", "", new DateTime(2026, 1, 2), "slot_00", false, Path.Combine(at, "other profile")), two);
        Check(asks.Contains(UI.Ui.ShortPath(Path.Combine(at, "other profile"))) && asks.Contains(UI.Ui.ShortPath(account)) && asks.Contains("Slot 01") && asks.Contains("backed up first"), "TOTK restore question: from which profile, over which slot of which profile");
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

    /// <summary>Every file of a folder with its contents, links followed.</summary>
    static Dictionary<string, byte[]> Tree(string dir)
    {
        var r = new Dictionary<string, byte[]>();
        void In(string d, string rel)
        {
            foreach (var f in Directory.GetFiles(d)) r[Path.Combine(rel, Path.GetFileName(f))] = File.ReadAllBytes(f);
            foreach (var s in Directory.GetDirectories(d)) In(s, Path.Combine(rel, Path.GetFileName(s)));
        }
        if (Directory.Exists(dir)) In(dir, "");
        return r;
    }

    static bool Same(Dictionary<string, byte[]> a, Dictionary<string, byte[]> b) => a.Count == b.Count && a.All(x => b.TryGetValue(x.Key, out var y) && x.Value.AsSpan().SequenceEqual(y));

    static string? Newest(string backups) => Directory.Exists(backups) ? Directory.GetDirectories(backups).OrderByDescending(Directory.GetCreationTimeUtc).ThenByDescending(d => d, StringComparer.Ordinal).FirstOrDefault() : null;
    static int Count(string backups) => SafeFiles.DeadLink(backups) == null && Directory.Exists(backups) ? Directory.GetDirectories(backups).Length : 0;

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
        for (int i = 0; i < 50 && !RunningPrograms.Any(name); i++) Thread.Sleep(50);
        return new Stop(p);
    }

    sealed class Stop(Process p) : IDisposable
    {
        public void Dispose() { try { p.Kill(true); p.WaitForExit(); } catch (InvalidOperationException) { } p.Dispose(); }
    }
}
