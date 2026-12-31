using System.Diagnostics;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SlateCompanion.Totk;
using SlateCompanion.UI.Views;

namespace SlateCompanion.UI.TotkViews;

/// <summary>Starting the TOTK PC port, and its saves: back up, restore. Saves are never touched while the game runs.</summary>
public static class TotkGame
{
    public static string? Program => TotkProgress.Program(Tk.P.Settings.InstallFolder);

    /// <summary>The install's own record: the port's release and the game version it was made from.</summary>
    public static (string? release, string? game) Versions(string? install)
    {
        try
        {
            if (install == null) return (null, null);
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(install, "totk-install.json")));
            var r = doc.RootElement;
            string? rel = r.TryGetProperty("release", out var v) ? v.GetString()?.Split('+')[0] : null;
            string? game = null;
            if (r.TryGetProperty("inputs", out var inp) && inp.TryGetProperty("update", out var up) && up.TryGetProperty("name", out var n))
                game = System.Text.RegularExpressions.Regex.Match(n.GetString() ?? "", @"\[(\d+\.\d+\.\d+)\]") is { Success: true } m ? m.Groups[1].Value : null;
            return (rel, game);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException) { return (null, null); }
    }

    public static ClearSkies? Cs => ClearSkies.At(Tk.P.Settings.ClearSkiesProgram) ?? ClearSkies.Find(App.Progress.Settings);

    /// <summary>Starts the game (directly, or through Clear Skies 0.3+ with its look). Null, or why it didn't start.</summary>
    public static string? Play()
    {
        var s = Tk.P.Settings;
        var exe = Program;
        if (exe == null) return "The totk program wasn't found in the game folder.";
        try
        {
            ProcessStartInfo psi;
            if (s.UseClearSkies && Cs is { } cs)
            {
                // Clear Skies takes the TOTK program like Savage Wind's: it knows the game from the name
                psi = new ProcessStartInfo(cs.Program) { WorkingDirectory = cs.Folder, UseShellExecute = false };
                psi.ArgumentList.Add("--game"); psi.ArgumentList.Add(exe);
                if (!string.IsNullOrEmpty(s.ClearSkiesPreset)) { psi.ArgumentList.Add("--preset"); psi.ArgumentList.Add(s.ClearSkiesPreset); }
                if (OperatingSystem.IsWindows()) psi.ArgumentList.Add("--no-update-check");
                psi.ArgumentList.Add("--play");
            }
            else psi = new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe)!, UseShellExecute = false };
            using var p = Process.Start(psi);
            return p == null ? "It didn't start." : null;
        }
        catch (Exception e) { return e.Message; }
    }

    public static string BackupRoot => Path.Combine(Tk.P.Folder, "backups");

    /// <summary>A slot copied to the app's own backups (totk/backups/&lt;time&gt;/&lt;profile&gt;/&lt;slot&gt;), with a note of the profile it's from.</summary>
    public static string Backup(string slotFolder, string why) => Backup(BackupRoot, slotFolder, why, () => Busy(slotFolder));

    public static string Backup(string root, string slotFolder, string why, Func<string?>? busy = null)
    {
        var dest = SlotFiles.Backup(root, slotFolder, why, busy, ProfileOf(slotFolder));
        Log.Info($"TOTK save backed up: {Path.GetFileName(slotFolder)} ({why})");
        return dest;
    }

    /// <summary>The profile a slot is in: the folder with the slots.</summary>
    static string ProfileOf(string slotFolder) => Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(slotFolder)))!;

    /// <summary>Why a slot can't be written now (the game is running, or left a save unfinished in its profile), or null.</summary>
    public static string? Busy(string slotFolder)
    {
        if (TotkProgress.GameRunning()) return "Tears of the Kingdom is running: close it first (it keeps the save open and would write over the change).";
        if (TotkProgress.Unfinished(slotFolder) || TotkProgress.Unfinished(SafeFiles.Real(slotFolder))) return "The game was cut off while it saved, and finishes that save at its next start (save-tx in its profile). Start the game, close it, then try again.";
        return null;
    }

    /// <summary>A backed-up slot put into a slot of the profile: the slot as it is now is backed up first.</summary>
    public static void Restore(string from, string slotFolder) => Restore(BackupRoot, from, slotFolder, () => Busy(slotFolder));

    /// <summary>Restore with its own "is the game running" check, or none (the self-test, on scratch copies).</summary>
    public static void Restore(string root, string from, string slotFolder, Func<string?>? busy = null)
    {
        if (!File.Exists(Path.Combine(from, "progress.sav"))) throw new InvalidDataException("That backup has no progress.sav.");
        _ = new TotkSave(File.ReadAllBytes(Path.Combine(from, "progress.sav")));  // (a damaged file is refused here)
        SlotFiles.Replace(root, from, slotFolder, busy, ProfileOf(slotFolder));
        Log.Info($"TOTK save restored into {Path.GetFileName(slotFolder)}");
    }

    /// <summary>The game's slot folders (slot_00 to slot_05).</summary>
    public static readonly string[] SlotNames = Enumerable.Range(0, 6).Select(n => $"slot_{n:00}").ToArray();

    /// <summary>Slots zipped as &lt;slot&gt;/progress.sav, caption.sav… (read only: the saves are just read).</summary>
    public static void Export(IEnumerable<string> slotFolders, string zip)
    {
        var tmp = zip + ".writing";
        if (File.Exists(tmp)) File.Delete(tmp);
        try
        {
            using (var z = System.IO.Compression.ZipFile.Open(tmp, System.IO.Compression.ZipArchiveMode.Create))
                foreach (var slot in slotFolders)
                    foreach (var f in Directory.GetFiles(slot))
                        System.IO.Compression.ZipFileExtensions.CreateEntryFromFile(z, f, Path.GetFileName(slot) + "/" + Path.GetFileName(f));
            File.Move(tmp, zip, true);
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
        Log.Info($"TOTK saves exported to {Path.GetFileName(zip)}");
    }

    /// <summary>
    /// What a .zip, a progress.sav or a folder holds: its slot folders (each with a progress.sav that reads). A .zip is
    /// unpacked into <paramref name="work"/> first (Cleanup removes it).
    /// </summary>
    public static List<string> Inspect(string path, string work)
    {
        string root;
        if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);
            // (refuses entries that would land outside the folder)
            System.IO.Compression.ZipFile.ExtractToDirectory(path, work);
            root = work;
        }
        else root = File.Exists(path) ? Path.GetDirectoryName(path)! : path;
        var slots = Directory.EnumerateFiles(root, "progress.sav", File.Exists(path) && !path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? SearchOption.TopDirectoryOnly : SearchOption.AllDirectories)
            .Select(f => Path.GetDirectoryName(f)!).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        var good = new List<string>();
        foreach (var sl in slots)
            try { _ = new TotkSave(File.ReadAllBytes(Path.Combine(sl, "progress.sav"))); good.Add(sl); }
            catch (InvalidDataException) { }
        if (good.Count == 0) throw new InvalidDataException("No Tears of the Kingdom save there (a slot folder with a progress.sav).");
        return good;
    }

    /// <summary>A slot copied into a slot of a profile (that slot backed up first when it has a save).</summary>
    public static void CopyInto(string from, string profile, string slotName)
    {
        var to = Path.Combine(profile, slotName);
        if (Path.GetFullPath(from).TrimEnd(Path.DirectorySeparatorChar) == Path.GetFullPath(to).TrimEnd(Path.DirectorySeparatorChar)) throw new IOException("That's the same slot.");
        Restore(from, to);
    }

    /// <summary>A slot removed, backed up first.</summary>
    public static void Delete(string slotFolder) => Delete(BackupRoot, slotFolder, () => Busy(slotFolder));

    /// <summary>Delete with its own "is the game running" check, or none (the self-test, on scratch copies).</summary>
    public static void Delete(string root, string slotFolder, Func<string?>? busy = null)
    {
        if (!File.Exists(Path.Combine(slotFolder, "progress.sav"))) throw new IOException("That isn't a save slot.");
        SlotFiles.Delete(root, slotFolder, busy, ProfileOf(slotFolder));
        Log.Info($"TOTK save deleted: {Path.GetFileName(slotFolder)} (backed up first)");
    }

    /// <summary>A backed-up slot. From: the profile it was in (null: made by 1.2.1 or older, which didn't note it).</summary>
    public sealed record BackupSlot(string Folder, string Label, DateTime Time, string Slot, bool Game, string? From);

    /// <summary>What a restore will do, asked before it: from which profile, slot and date, over what.</summary>
    public static string RestoreQuestion(BackupSlot backup, string target)
    {
        var now = Path.Combine(target, "progress.sav");
        bool full = File.Exists(now);
        if (L10n.Chinese)
            return $"备份来源：{L10n.Slot(backup.Slot)}，保存于 {backup.Time:g}，{(backup.From == null ? "未记录来源配置" : "来自 " + Ui.ShortPath(backup.From))}。\n\n"
                + $"恢复目标：{Ui.ShortPath(ProfileOf(target))} 的 {L10n.Slot(Path.GetFileName(target))}，{(full ? $"当前含有 {File.GetLastWriteTime(now):g} 的存档" : "当前为空")}。\n\n"
                + (full ? "目标槽位现有的存档会先自动备份，且本次恢复所用的备份仍会保留。" : "该备份本身仍会保留。");
        string Name(string slot) => slot.Replace("slot_", "Slot ");
        return $"From the backup: {Name(backup.Slot)}, saved {backup.Time:g}, {(backup.From == null ? "place not recorded" : "from " + Ui.ShortPath(backup.From))}.\n\n"
            + $"Into: {Name(Path.GetFileName(target))} of {Ui.ShortPath(ProfileOf(target))}, {(full ? $"which has a save from {File.GetLastWriteTime(now):g}" : "which is empty")}.\n\n"
            + (full ? "What's in that slot now is backed up first, and the backup you restore stays." : "The backup stays.");
    }

    /// <summary>The app's backups and the game's own (profile/save-backup), the last one made first.</summary>
    public static List<BackupSlot> Backups() => [.. EachBackup()];

    /// <summary>The same, each read only when it's asked for (there can be hundreds).</summary>
    public static IEnumerable<BackupSlot> EachBackup()
    {
        static List<BackupSlot> In(string stamp, string root, bool game)
        {
            var r = new List<BackupSlot>();
            try
            {
                foreach (var p in Directory.EnumerateFiles(stamp, "progress.sav", SearchOption.AllDirectories))
                {
                    var slot = Path.GetDirectoryName(p)!;
                    var why = SlotFiles.Why(Path.GetFileName(stamp));
                    r.Add(new BackupSlot(slot, game ? "The game's own backup" : why.Length > 0 ? why : "Backup", File.GetLastWriteTime(p), Path.GetFileName(slot), game,
                        game ? Path.GetDirectoryName(root) : SlotFiles.Place(stamp)));
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return r;
        }
        var all = SlotFiles.Newest(BackupRoot).Select(s => (stamp: s, root: BackupRoot, game: false));
        if (Tk.P.Settings.InstallFolder is { } inst && Path.Combine(TotkProgress.ProfileFolder(inst), "save-backup") is var own) all = all.Concat(SlotFiles.Newest(own).Select(s => (stamp: s, root: own, game: true)));
        return all.OrderByDescending(x => SlotFiles.Made(x.stamp)).SelectMany(x => In(x.stamp, x.root, x.game));
    }
}

// ---------------------------------------------------------------------------------------------- play

/// <summary>
/// Play, the same as Savage Wind's: starts Tears of the Kingdom (with Clear Skies when it's on), the TOTK PC installs on
/// this computer (which one Play starts), and Clear Skies. The game is never changed by Slate Companion.
/// </summary>
public sealed class TkPlay : ViewBase
{
    readonly ContentControl hero = new(), list = new(), clear = new();
    static List<string>? found;  // installs found by the walk (once a run: it takes a few seconds)
    List<string> installs = [];
    string? install;
    ClearSkies? cs;
    Launcher.Release? csRelease;
    string? csCheckError;
    bool checkedOnline, lastRunning, csUpdating, searching;
    DispatcherTimer? runningPoll;

    protected override Control Build()
    {
        var left = Ui.Stack(16, hero, list);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("6*,5*") };
        left.Margin = new Thickness(0, 0, 16, 0);
        grid.Children.Add(left);
        Grid.SetColumn(clear, 1);
        grid.Children.Add(clear);
        var page = Ui.Stack(16, Ui.Header("Play"), grid);
        return new ScrollViewer { Content = new Border { Padding = new Thickness(24, 20), Child = page } };
    }

    protected override void OnShown(object? arg)
    {
        Refresh();
        runningPoll ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        runningPoll.Tick -= OnPoll; runningPoll.Tick += OnPoll; runningPoll.Start();
        if (!checkedOnline) { checkedOnline = true; _ = CheckClearSkies(); }
        if (found == null && !searching) _ = Search();
    }

    public override void OnHidden() => runningPoll?.Stop();

    void OnPoll(object? s, EventArgs e)
    {
        bool r = TotkProgress.GameRunning();
        if (r != lastRunning) { lastRunning = r; DrawHero(); }
    }

    async Task Search()
    {
        searching = true;
        var cur = Tk.P.Settings.InstallFolder;
        found = await Task.Run(() => TotkProgress.FindInstalls(cur, TimeSpan.FromSeconds(6)));
        searching = false;
        Refresh();
    }

    void Refresh()
    {
        var st = Tk.P.Settings;
        var all = new List<string>();
        void Add(string? d)
        {
            if (!TotkProgress.IsInstall(d)) return;
            var f = Path.GetFullPath(d!);
            if (!all.Contains(f, StringComparer.OrdinalIgnoreCase) && !st.HiddenInstalls.Contains(f, StringComparer.OrdinalIgnoreCase)) all.Add(f);
        }
        Add(st.InstallFolder);
        foreach (var d in st.ExtraInstalls) Add(d);
        foreach (var d in found ?? []) Add(d);
        installs = all;
        install = TotkProgress.IsInstall(st.InstallFolder) ? Path.GetFullPath(st.InstallFolder!) : null;
        cs = TotkGame.Cs;
        lastRunning = TotkProgress.GameRunning();
        DrawHero(); DrawList(); DrawClear();
    }

    static string NameOf(string dir)
    {
        if (Tk.P.Settings.InstallNames.GetValueOrDefault(dir) is { Length: > 0 } n) return n;
        var rel = TotkGame.Versions(dir).release;
        return "TOTK PC" + (rel != null ? " " + rel : "");
    }

    static string VersionLine(string dir)
    {
        var (rel, game) = TotkGame.Versions(dir);
        return string.Join(" · ", new[] { rel != null ? "TOTK PC " + rel : null, game != null ? (L10n.Chinese ? "游戏版本 " : "game version ") + game : null }.Where(x => x != null)) is { Length: > 0 } s ? s : L10n.T("Version unknown");
    }

    // ---------------------------------------------------------------- Play

    void DrawHero()
    {
        var st = Tk.P.Settings;
        var s = Ui.Stack(12);
        s.Children.Add(LaunchView.Head(Ui.Glyph("launch", 48), "TEARS OF THE KINGDOM", install != null ? NameOf(install) : "The Legend of Zelda: Tears of the Kingdom, on PC"));
        if (install == null || TotkGame.Program == null)
        {
            var t = Ui.Text(install == null ? "No TOTK PC install chosen. Add the one you play with below." : (L10n.Chinese ? $"在 {Ui.ShortPath(install)} 中未找到 totk 程序。" : "The totk program wasn't found in " + Ui.ShortPath(install) + "."), "muted small");
            t.TextWrapping = TextWrapping.Wrap; s.Children.Add(t);
            hero.Content = Ui.Panel(s, "panel glow");
            return;
        }
        var (rel, game) = TotkGame.Versions(install);
        var tags = new WrapPanel();
        void T(string t, string kind) { var b = Ui.Tag(t, kind); b.Margin = new Thickness(0, 0, 6, 4); tags.Children.Add(b); }
        T(rel != null ? "Version " + rel : "Version unknown", "blue");
        if (game != null) T((L10n.Chinese ? "游戏版本 " : "Game ") + game, "blue");
        if (cs != null && st.UseClearSkies) T("With Clear Skies", "blue");
        if (lastRunning) T("Running now", "done");
        s.Children.Add(tags);

        var play = new Button { Content = Ui.Row(12, Ui.Glyph("launch", 26), new TextBlock { Text = L10n.T(lastRunning ? "Running" : "Play") }), IsEnabled = !lastRunning, HorizontalAlignment = HorizontalAlignment.Left };
        play.Classes.Add("play");
        play.Click += (_, _) => PlayNow();
        s.Children.Add(play);
        string note = lastRunning ? "Tears of the Kingdom is running. Saves are read as it writes them; nothing is changed while it runs."
            : cs != null && st.UseClearSkies ? "Starts Tears of the Kingdom through Clear Skies, with the look picked here."
            : "Starts Tears of the Kingdom as if you opened it yourself.";
        var n = Ui.Text(note, "muted small"); n.TextWrapping = TextWrapping.Wrap; s.Children.Add(n);
        var log = Path.Combine(install, "logs", "totk.log");
        s.Children.Add(Ui.Row(8,
            Ui.Button("Open folder", () => ErrorWindow.OpenPath(install), "small ghost"),
            Ui.Button("Its log", () => ErrorWindow.OpenPath(File.Exists(log) ? log : Path.Combine(install, "logs")), "small ghost")));
        hero.Content = Ui.Panel(s, "panel glow");
    }

    void PlayNow()
    {
        var st = Tk.P.Settings;
        Log.Info($"Play TOTK{(st.UseClearSkies && cs != null ? $" with Clear Skies ({st.ClearSkiesPreset ?? "saved preset"})" : "")}");
        var err = TotkGame.Play();
        if (err != null) { LaunchView.Report(err, "Tears of the Kingdom didn't start"); return; }
        App.Main.Toast("Starting Tears of the Kingdom…");
        DispatcherTimer.RunOnce(() => { lastRunning = TotkProgress.GameRunning(); DrawHero(); }, TimeSpan.FromSeconds(6));
        if (st.MinimizeOnPlay) App.Main.WindowState = WindowState.Minimized;
    }

    // ---------------------------------------------------------------- the installs: which one Play starts

    void DrawList()
    {
        var s = Ui.Stack(10, Ui.Text("YOUR COPIES OF TEARS OF THE KINGDOM", "h2"));
        foreach (var i in installs) s.Children.Add(InstallRow(i));
        if (searching) s.Children.Add(Ui.Text("Looking for more on this computer…", "faint small"));
        else if (installs.Count == 0) s.Children.Add(Ui.Text("None found on this computer.", "muted small"));
        s.Children.Add(Ui.Row(8, Ui.Button("Add a copy you have…", ChooseInstall, "small ghost")));
        list.Content = Ui.Panel(s);
    }

    Control InstallRow(string dir)
    {
        bool chosen = string.Equals(dir, install, StringComparison.OrdinalIgnoreCase);
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var name = Ui.Text(NameOf(dir), "h3"); name.TextWrapping = TextWrapping.Wrap;
        top.Children.Add(Ui.Stack(2, name, Ui.Text(Ui.ShortPath(dir), "faint small mono")));
        if (chosen) { var t = Ui.Tag("Play starts this one", "done"); Grid.SetColumn(t, 1); t.VerticalAlignment = VerticalAlignment.Top; top.Children.Add(t); }
        var buttons = new WrapPanel();
        void B(string text, Action a, string cls = "small ghost") { var b = Ui.Button(text, a, cls); b.Margin = new Thickness(0, 4, 6, 0); buttons.Children.Add(b); }
        if (!chosen) B("Use this one", () => Use(dir));
        B("Rename", () => Rename(dir));
        B("Open folder", () => ErrorWindow.OpenPath(dir));
        B("Remove from list", () =>
        {
            Tk.P.SaveSettings(x =>
            {
                if (!x.HiddenInstalls.Contains(dir, StringComparer.OrdinalIgnoreCase)) x.HiddenInstalls.Add(dir);
                x.ExtraInstalls.RemoveAll(e => string.Equals(e, dir, StringComparison.OrdinalIgnoreCase));
                if (string.Equals(x.InstallFolder, dir, StringComparison.OrdinalIgnoreCase)) x.InstallFolder = null;
            });
            App.Main.Toast("Removed from the list (nothing was deleted)");
            Refresh();
        });
        return Ui.Panel(Ui.Stack(4, top, Ui.Text(VersionLine(dir), "muted small"), buttons), chosen ? "panel glow" : "panel");
    }

    /// <summary>Makes Play start this install (its saves and game files are the ones used from now on).</summary>
    void Use(string dir)
    {
        Tk.P.SaveSettings(x => { x.InstallFolder = dir; x.HiddenInstalls.RemoveAll(h => string.Equals(h, dir, StringComparison.OrdinalIgnoreCase)); });
        if (Tk.P.Builder.State != "ready") Tk.P.Builder.Start(dir, Tk.P.Settings.GameLanguage);
        _ = Tk.P.RefreshAsync();
        Refresh();
    }

    async void Rename(string dir)
    {
        var box = new TextBox { Text = NameOf(dir), Width = 360 };
        var w = new Window { Title = L10n.T("Rename"), SizeToContent = SizeToContent.WidthAndHeight, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Ui.Brush("Bg") };
        var ok = Ui.Button("Save", () => w.Close(true), "primary"); ok.IsDefault = true;
        var cancel = Ui.Button("Cancel", () => w.Close(false), "ghost"); cancel.IsCancel = true;
        w.Content = new Border { Padding = new Thickness(20), Child = Ui.Stack(12, Ui.Text("A name for this copy", "h3"), box, Ui.Row(8, ok, cancel)) };
        if (await w.ShowDialog<bool>(App.Main) && box.Text is { } name)
        {
            Tk.P.SaveSettings(x => { if (string.IsNullOrWhiteSpace(name)) x.InstallNames.Remove(dir); else x.InstallNames[dir] = name.Trim(); });
            Refresh();
        }
    }

    async void ChooseInstall()
    {
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        var picked = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = L10n.T("Choose your TOTK PC folder (the one with totk-install.json)") });
        var path = picked.FirstOrDefault()?.TryGetLocalPath();
        if (path == null) return;
        var dir = TotkProgress.InstallFor(path);
        if (dir == null) { ErrorWindow.Show(L10n.T("That isn't a TOTK PC folder"), L10n.Chinese ? $"在 {Ui.ShortPath(path)} 中未找到包含 romfs 的 totk-install.json。" : "There's no totk-install.json with a romfs in " + Ui.ShortPath(path) + "."); return; }
        dir = Path.GetFullPath(dir);
        Tk.P.SaveSettings(x => { if (!x.ExtraInstalls.Contains(dir, StringComparer.OrdinalIgnoreCase)) x.ExtraInstalls.Add(dir); });
        Use(dir);
    }

    // ---------------------------------------------------------------- Clear Skies

    async Task CheckClearSkies()
    {
        csCheckError = null;
        try { csRelease = await Launcher.LatestRelease(ClearSkies.Repo); }
        catch (Exception e) { csCheckError = e.Message; Log.Warn("Clear Skies update check: " + e.Message); }
        DrawClear();
    }

    void DrawClear()
    {
        var st = Tk.P.Settings;
        var s = Ui.Stack(10);
        var logo = LaunchView.Load("avares://SlateCompanion/Assets/clearskies.png", 96);
        s.Children.Add(LaunchView.Head(Ui.Img(logo, 52), "CLEAR SKIES", "Cemu's Clarity look for Tears of the Kingdom (Clear Skies 0.3.0 or newer): 20 presets, plus a mod manager and GameBanana browser."));
        if (cs == null)
        {
            s.Children.Add(Ui.Text("Clear Skies isn't on this computer (or Slate Companion hasn't found it).", "muted small"));
            s.Children.Add(Ui.Row(10, Ui.Button("Get Clear Skies", () => ErrorWindow.OpenPath(ClearSkies.Page), "primary small"), Ui.Button("Choose Clear Skies…", ChooseClearSkies, "small ghost")));
            clear.Content = Ui.Panel(s); return;
        }
        var use = new ToggleSwitch { IsChecked = st.UseClearSkies, OnContent = L10n.T("Play with Clear Skies"), OffContent = L10n.T("Play with Clear Skies") };
        use.IsCheckedChanged += (_, _) => { Tk.P.SaveSettings(x => x.UseClearSkies = use.IsChecked == true); DrawHero(); };
        s.Children.Add(use);
        var current = st.ClearSkiesPreset ?? cs.SavedPreset ?? "serfrost";
        var preset = new ComboBox { ItemsSource = ClearSkies.Presets.Select(p => p.name).ToList(), SelectedIndex = Math.Max(0, Array.FindIndex(ClearSkies.Presets, p => p.id == current)), MinWidth = 300 };
        preset.SelectionChanged += (_, _) => { if (preset.SelectedIndex >= 0) Tk.P.SaveSettings(x => x.ClearSkiesPreset = ClearSkies.Presets[preset.SelectedIndex].id); };
        s.Children.Add(Ui.Row(10, Ui.Text("Look", "muted small"), preset));
        s.Children.Add(Ui.Row(8,
            Ui.Button("Mods & GameBanana", () => LaunchView.Report(cs.Open(gamebanana: true), "Clear Skies didn't open"), "small"),
            Ui.Button("Open Clear Skies", () => LaunchView.Report(cs.Open(gamebanana: false), "Clear Skies didn't open"), "small ghost"),
            Ui.Button("Choose…", ChooseClearSkies, "small ghost")));
        var v = cs.Version;
        if (v != null && Launcher.CompareVersions(v, "0.3.0") < 0)
            s.Children.Add(new Border { Classes = { "note" }, Child = Ui.Text("This Clear Skies is older than 0.3.0, which first supports Tears of the Kingdom.", "small") });
        bool newer = csRelease != null && v != null && Launcher.CompareVersions(csRelease.Version, v) > 0;
        if (newer)
        {
            var up = Ui.Button(csUpdating ? "Updating…" : "Update", UpdateClearSkies, "small primary"); up.IsEnabled = !csUpdating;
            s.Children.Add(Ui.Row(8, Ui.Tag("Update", "orange"), Ui.Text(L10n.Chinese ? $"Clear Skies {csRelease!.Version} 可用（当前版本 {v}）。" : $"Clear Skies {csRelease!.Version} is available (you have {v}).", "small"), up));
            var t = Ui.Text(cs.AppImage
                ? "Update downloads the new AppImage next to the one you have and checks it against GitHub's checksum. The old one stays where it is."
                : "Update downloads it, checks it against GitHub's checksum and replaces Clear Skies' files. Your clearskies.ini is kept, and the replaced files are copied to a \"previous\" folder first.", "faint small");
            t.TextWrapping = TextWrapping.Wrap; s.Children.Add(t);
        }
        else
            s.Children.Add(Ui.Text(L10n.Chinese
                ? $"Clear Skies {v ?? "（版本未知）"} · {Ui.ShortPath(cs.Folder)}" + (csRelease != null && v != null ? " · 已是最新" : csCheckError != null ? " · 无法检查更新" : "")
                : $"Clear Skies {v ?? "(version unknown)"} · {Ui.ShortPath(cs.Folder)}" + (csRelease != null && v != null ? " · up to date" : csCheckError != null ? " · couldn't check for updates" : ""), "faint small"));
        clear.Content = Ui.Panel(s);
    }

    async void UpdateClearSkies()
    {
        if (csUpdating || cs == null || csRelease == null) return;
        var (from, release) = (cs, csRelease);
        csUpdating = true;
        DrawClear();
        try
        {
            var program = await Task.Run(() => Launcher.UpdateClearSkies(from, release));
            Tk.P.SaveSettings(x => x.ClearSkiesProgram = program);
            cs = ClearSkies.At(program) ?? cs;
        }
        catch (Exception e)
        {
            Log.Warn("Clear Skies update: " + e);
            ErrorWindow.Show("Clear Skies wasn't updated", e is HttpRequestException or TaskCanceledException
                ? "The download failed (" + e.Message + "). Check your connection and try again, or get it from " + ClearSkies.Page : e.Message);
        }
        finally { csUpdating = false; DrawClear(); DrawHero(); }
    }

    async void ChooseClearSkies()
    {
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        var picked = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = L10n.T(OperatingSystem.IsWindows() ? "Choose ClearSkies.exe" : "Choose Clear Skies' AppImage") });
        var path = picked.FirstOrDefault()?.TryGetLocalPath();
        if (path == null) return;
        if (!ClearSkies.IsProgram(path)) { ErrorWindow.Show("That isn't Clear Skies", "Choose ClearSkies.exe (Windows) or the ClearSkies AppImage (Linux)."); return; }
        Tk.P.SaveSettings(x => x.ClearSkiesProgram = path);
        cs = TotkGame.Cs;
        DrawClear(); DrawHero();
    }
}

// ---------------------------------------------------------------------------------------------- saves

public sealed class TkSaves : ViewBase
{
    readonly ContentControl body = new();
    readonly LongList rows = new() { Spacing = 6 };
    readonly TextBlock none = Ui.Text("No backups yet.", "muted");
    readonly Border backups;
    public TkSaves() => backups = Ui.Panel(Ui.Stack(6, Ui.Text("BACKUPS", "h2"),
        Ui.Text("Restoring puts a backup into the slot of the same name (your current save there is backed up first). It's refused while the game runs or is writing a save.", "faint"), none, rows), "panel");
    protected override Control Build() => new ScrollViewer { Content = new Border { Padding = new Thickness(24, 20), Child = Ui.Stack(16, body, backups) } };
    protected override void OnShown(object? arg) { App.Totk.Changed += Draw; Draw(); }
    public override void OnHidden() => App.Totk.Changed -= Draw;
    protected override void OnLeft() { if (App.Main.WindowState != WindowState.Minimized) rows.Clear(); }

    void Draw()
    {
        var p = Tk.P;
        var page = Ui.Stack(16, Ui.Header("Save files", Ui.Row(8,
            Ui.Button("Import a save…", PickImport, "small"),
            Ui.Button("Export (.zip)", () => ExportZip(p.Slot != null ? TotkProgress.SlotsOf(Path.GetDirectoryName(p.Slot.Folder)!).Select(x => x.Folder).ToList() : [], "TotK saves"), "small"),
            Ui.Button("Add a save folder…", AddFolder, "small ghost"))));
        if (incoming != null) page.Children.Add(ImportPanel());
        var profiles = p.Profiles();
        if (profiles.Count == 0)
        {
            page.Children.Add(Ui.Empty(p.Settings.InstallFolder is { } inst && Ui.Missing(Path.Combine(TotkProgress.ProfileFolder(inst), "save")) is { } gone ? gone : "No Tears of the Kingdom saves found yet. They're in the game folder's profile/save once you've played; you can also add another save folder."));
            body.Content = page;
            backups.IsVisible = false;
            return;
        }
        foreach (var prof in profiles)
        {
            page.Children.Add(Ui.Text(profiles.Count > 1 ? (L10n.Chinese ? "存档配置 " : "PROFILE ") + Path.GetFileName(prof)[..Math.Min(8, Path.GetFileName(prof).Length)] : "YOUR SAVES", "h2"));
            foreach (var dead in SafeFiles.DeadLinks(prof).Where(SlotFiles.IsSlotName)) page.Children.Add(Ui.Text(L10n.Chinese ? $"{L10n.Slot(dead)} 指向的文件夹不存在。" : $"{dead.Replace("slot_", "Slot ")} leads to a folder that isn't there.", "muted small"));
            var grid = new WrapPanel();
            foreach (var slot in TotkProgress.SlotsOf(prof))
            {
                bool inUse = p.Slot?.Folder == slot.Folder;
                var card = Ui.Stack(8);
                if (Thumb(slot.Folder) is { } bmp) card.Children.Add(new Image { Source = bmp, Width = 300, Height = 169, Stretch = Stretch.UniformToFill });
                card.Children.Add(Ui.Row(8, Ui.Text(L10n.Slot(slot.Name), "h3"), inUse ? Ui.Tag("Reading this one", "blue") : new Panel()));
                {
                    var ago = Ui.Ago(slot.Modified);
                    card.Children.Add(Ui.Text(L10n.Chinese
                        ? (ago != slot.Modified.ToLocalTime().ToShortDateString() ? $"保存于 {slot.Modified.ToLocalTime():g} · {ago}" : $"保存于 {slot.Modified.ToLocalTime():g}")
                        : (ago.EndsWith(" ago") || ago == "just now" ? $"Saved {slot.Modified.ToLocalTime():g} · {ago}" : $"Saved {slot.Modified.ToLocalTime():g}"), "faint"));
                }
                if (slot.Place is { Length: > 0 } pl) card.Children.Add(Ui.Text(Tk.D.Locations.GetValueOrDefault(pl) ?? System.Text.RegularExpressions.Regex.Replace(pl, "(?<=[a-z])(?=[A-Z])", " "), "faint"));
                var folder = slot.Folder; var name = slot.Name; var pr = prof;
                var buttons = new WrapPanel { MaxWidth = 300 };
                void B(string text, Action a, string cls = "small ghost") { var b = Ui.Button(text, a, cls); b.Margin = new Thickness(0, 0, 6, 6); buttons.Children.Add(b); }
                B("Read this one", () => { p.SaveSettings(x => { x.SelectedProfile = pr; x.SelectedSlot = name; }); _ = p.RefreshAsync(); }, inUse ? "small ghost" : "small primary");
                B("Back up", () => Try(() => { TotkGame.Backup(folder, "by-hand"); App.Main.Toast("Backed up"); Draw(); }), "small");
                B("Export", () => ExportZip([folder], "TotK " + name.Replace("slot_", "slot ")));
                B("Copy to…", () => CopyTo(folder, pr));
                B("Delete", async () =>
                {
                    if (!await Confirm(L10n.Chinese ? $"删除 {L10n.Slot(name)}？" : $"Delete {name.Replace("slot_", "slot ")}?", L10n.Chinese ? $"将先备份此存档槽{(profiles.Count > 1 ? $"（来自 {Ui.ShortPath(pr)}）" : "")}（可通过下方“备份”列表恢复），随后将其移除。" : $"This slot{(profiles.Count > 1 ? $" of {Ui.ShortPath(pr)}" : "")} is backed up first (Backups, below, can put it back), then removed.", "Back up and delete")) return;
                    Try(() => { bool link = SafeFiles.IsLink(folder); TotkGame.Delete(folder); App.Main.Toast(L10n.Chinese ? $"已删除 {L10n.Slot(name)}（已保存在备份中）" + (link ? "。该槽位是一个链接，原目标文件夹仍保留" : "") : $"{name.Replace("slot_", "Slot ")} deleted (it's in the backups)" + (link ? ". It was a link: the folder it leads to is still there" : "")); _ = p.RefreshAsync(); Draw(); });
                });
                B("Open folder", () => ErrorWindow.OpenPath(folder));
                card.Children.Add(buttons);
                grid.Children.Add(Ui.Panel(card, inUse ? "panel glow" : "panel", new Thickness(0, 0, 12, 12)));
            }
            page.Children.Add(grid);
        }

        body.Content = page;
        backups.IsVisible = true;
        var slots = p.Slot != null ? TotkProgress.SlotsOf(Path.GetDirectoryName(p.Slot.Folder)!) : [];
        string? Into(TotkGame.BackupSlot b) => slots.FirstOrDefault(s => s.Name == b.Slot)?.Folder ?? (p.Slot != null ? Path.Combine(Path.GetDirectoryName(p.Slot.Folder)!, b.Slot) : null);
        rows.Set(TotkGame.EachBackup().Select(b => (b + "\n" + Into(b), (Func<Control>)(() => Row(b, Into(b))))));
        none.IsVisible = !rows.IsVisible;

        Control Row(TotkGame.BackupSlot b, string? target)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            g.Children.Add(Ui.Stack(1, Ui.Text($"{L10n.Slot(b.Slot)} · {b.Time:g}", "small"), Ui.Text(b.Label, "faint")));
            var restore = Ui.Button("Restore", async () =>
            {
                if (target != null && SafeFiles.DeadLink(target) != null) { Try(() => SafeFiles.Reach(target)); return; }
                if (target == null || !await Confirm("Restore this backup?", TotkGame.RestoreQuestion(b, target), File.Exists(Path.Combine(target, "progress.sav")) ? "Back up and restore" : "Restore")) return;
                Try(() => { TotkGame.Restore(b.Folder, target); App.Main.Toast("Restored — your previous save was backed up first"); _ = p.RefreshAsync(); });
            }, "small");
            restore.IsEnabled = target != null;
            Grid.SetColumn(restore, 1); g.Children.Add(restore);
            return g;
        }
    }

    // ---------------------------------------------------------------- import, export, copy

    List<string>? incoming;   // the slots of a save being imported
    static string ImportWork => Path.Combine(Tk.P.Folder, "import");

    async void PickImport()
    {
        var picked = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = L10n.T("Choose a save: a .zip, or a progress.sav inside its slot folder"),
            FileTypeFilter = [new FilePickerFileType(L10n.T("Tears of the Kingdom saves")) { Patterns = ["*.zip", "progress.sav", "*.sav"] }, FilePickerFileTypes.All],
        });
        if (picked.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
        try { incoming = TotkGame.Inspect(path, ImportWork); Draw(); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { ErrorWindow.Show("That save can't be read", e.Message, e); }
    }

    Control ImportPanel()
    {
        var p = Tk.P;
        var profile = p.Slot != null ? Path.GetDirectoryName(p.Slot.Folder)! : p.Profiles().FirstOrDefault();
        var s = Ui.Stack(8, Ui.Text("IMPORT", "h2"));
        if (profile == null) s.Children.Add(Ui.Text("There's no save folder to import into yet: play once (or add a save folder) first.", "muted"));
        foreach (var from in incoming!)
        {
            var to = new ComboBox { ItemsSource = TotkGame.SlotNames.Select(L10n.Slot).ToList(), SelectedIndex = Math.Max(0, Array.IndexOf(TotkGame.SlotNames, Path.GetFileName(from))) };
            var f = from;
            var go = Ui.Button("Import", async () =>
            {
                if (profile == null) return;
                var target = TotkGame.SlotNames[Math.Max(0, to.SelectedIndex)];
                if (!await Confirm("Import this save?", L10n.Chinese ? $"若 {L10n.Slot(target)}{(p.Profiles().Count > 1 ? $"（{Ui.ShortPath(profile)}）" : "")} 已有存档会先自动备份，随后替换为此存档。" : $"{target.Replace("slot_", "Slot ")}{(p.Profiles().Count > 1 ? $" of {Ui.ShortPath(profile)}" : "")} is backed up first if it has a save, then replaced by this one.", "Back up and import")) return;
                Try(() => { TotkGame.CopyInto(f, profile, target); App.Main.Toast(L10n.Chinese ? $"已导入至 {L10n.Slot(target)}，原有存档已先行备份。" : $"Imported into {target.Replace("slot_", "slot ")}. Anything there before was backed up."); _ = p.RefreshAsync(); });
            }, "small primary");
            s.Children.Add(Ui.Row(10, Ui.Text(Path.GetFileName(from), "mono"), Ui.Text("into", "faint small"), to, go));
        }
        s.Children.Add(Ui.Button("Done", () => { incoming = null; try { if (Directory.Exists(ImportWork)) Directory.Delete(ImportWork, true); } catch (IOException) { } Draw(); }, "small ghost"));
        return Ui.Panel(s, "panel glow");
    }

    async void ExportZip(List<string> slots, string label)
    {
        if (slots.Count == 0) { App.Main.Toast("No save to export yet."); return; }
        var file = await TopLevel.GetTopLevel(this)!.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = L10n.T("Save the export"), SuggestedFileName = $"{label} {DateTime.Now:yyyy-MM-dd}.zip", DefaultExtension = "zip",
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        try { await Task.Run(() => TotkGame.Export(slots, path)); App.Main.Toast("Exported to " + Path.GetFileName(path)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ErrorWindow.Show("Export failed", e.Message, e); }
    }

    async void CopyTo(string from, string profile)
    {
        var to = new ComboBox { ItemsSource = TotkGame.SlotNames.Select(L10n.Slot).ToList(), SelectedIndex = 0 };
        var text = Ui.Text(L10n.Chinese ? $"若目标槽位{(Tk.P.Profiles().Count > 1 ? $"（{Ui.ShortPath(profile)}）" : "")}已有存档会先自动备份，随后替换为此存档。" : $"That slot{(Tk.P.Profiles().Count > 1 ? $" of {Ui.ShortPath(profile)}" : "")} is backed up first if it has a save, then replaced by this one.", "muted small");
        if (!await Dialog(L10n.Chinese ? $"复制 {L10n.Slot(Path.GetFileName(from))}" : $"Copy {Path.GetFileName(from).Replace("slot_", "slot ")}", Ui.Stack(10, Ui.Text("Into", "faint small"), to, text), "Back up and copy").ShowDialog<bool>(App.Main)) return;
        var target = TotkGame.SlotNames[Math.Max(0, to.SelectedIndex)];
        Try(() => { TotkGame.CopyInto(from, profile, target); App.Main.Toast(L10n.Chinese ? $"已复制到 {L10n.Slot(target)}" : $"Copied into {target.Replace("slot_", "slot ")}"); _ = Tk.P.RefreshAsync(); Draw(); });
    }

    static Window Dialog(string title, Control body, string okText)
    {
        var w = new Window { Title = L10n.T(title), SizeToContent = SizeToContent.WidthAndHeight, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Ui.Brush("Bg"), MaxWidth = 620 };
        var ok = Ui.Button(okText, () => w.Close(true), "primary"); ok.IsDefault = true;
        var cancel = Ui.Button("Cancel", () => w.Close(false), "ghost"); cancel.IsCancel = true;
        w.Content = new Border { Padding = new Thickness(22), Child = Ui.Stack(14, Ui.Text(title, "h1"), body, Ui.Row(8, ok, cancel)) };
        return w;
    }

    internal static async Task<bool> Confirm(string title, string text, string okText)
    {
        var t = Ui.Text(text, "muted"); t.TextWrapping = TextWrapping.Wrap; t.MaxWidth = 540;
        return await Dialog(title, t, okText).ShowDialog<bool>(App.Main);
    }

    static readonly Dictionary<string, (DateTime, Bitmap?)> thumbs = [];
    static Bitmap? Thumb(string slot)
    {
        var cap = Path.Combine(slot, "caption.sav");
        try
        {
            if (!File.Exists(cap)) return null;
            var t = File.GetLastWriteTimeUtc(cap);
            if (thumbs.TryGetValue(slot, out var have) && have.Item1 == t) return have.Item2;
            var jpg = TotkSave.Load(cap).Jpeg();
            var b = jpg == null ? null : new Bitmap(new MemoryStream(jpg));
            thumbs[slot] = (t, b);
            return b;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException) { return null; }
    }

    void Try(Action a)
    {
        try { a(); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            ErrorWindow.Show("Not done", e.Message);
            _ = Tk.P.RefreshAsync();
            Draw();
        }
    }

    async void AddFolder()
    {
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        var picked = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = L10n.T("Choose a folder with Tears of the Kingdom saves (slot_00…)") });
        var path = picked.FirstOrDefault()?.TryGetLocalPath();
        if (path == null) return;
        Tk.P.SaveSettings(x => { if (!x.SaveFolders.Contains(path)) x.SaveFolders.Add(path); });
        await Tk.P.RefreshAsync();
        if (Tk.P.Profiles().Count == 0) App.Main.Toast("No Tears of the Kingdom saves (slot_00 with progress.sav) there.");
    }
}

// ---------------------------------------------------------------------------------------------- settings

public sealed class TkSettingsView : ViewBase
{
    readonly ContentControl body = new();
    DispatcherTimer? poll;
    protected override Control Build() => new ScrollViewer { Content = new Border { Padding = new Thickness(24, 20), Child = body } };
    protected override void OnShown(object? arg) => Draw();
    public override void OnHidden() => poll?.Stop();

    static readonly string[] Languages = ["USen", "EUen", "USfr", "USes", "EUde", "EUes", "EUfr", "EUit", "EUnl", "EUru", "JPja", "KRko", "CNzh", "TWzh"];

    void Draw()
    {
        var p = Tk.P; var s = p.Settings; var b = p.Builder;
        var page = Ui.Stack(16, Ui.Header("Saves & settings"));

        // games
        var games = Ui.Stack(8, Ui.Text("GAMES", "h2"), Ui.Text("The switch at the top of the window moves between the games set up here. Each keeps its own settings, saves and look.", "faint"));
        foreach (var g in new[] { "botw", "totk" })
        {
            bool on = App.Games.Contains(g);
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            row.Children.Add(Ui.Stack(1, Ui.Text(Look.GameName(g), "h3"), Ui.Text(g == "totk" ? "TOTK PC" : "Savage Wind", "faint")));
            var game = g;
            Control right = g == Look.Game ? Ui.Tag("On screen", "blue")
                : on ? Ui.Row(6, Ui.Button("Switch to it", () => App.SwitchGame(game), "small"), Ui.Button("Remove from the switch", () => { App.Progress.SaveSettings(x => x.Games = [.. App.Games.Where(y => y != game)]); Draw(); }, "small ghost"))
                : Ui.Button("Set it up", () => { App.Progress.SaveSettings(x => x.Games = [.. App.Games.Append(game).Distinct()]); App.SwitchGame(game); }, "small primary");
            Grid.SetColumn(right, 1); row.Children.Add(right);
            games.Children.Add(row);
        }
        page.Children.Add(Ui.Panel(games, "panel"));

        // game files
        var files = Ui.Stack(8, Ui.Text("GAME FILES", "h2"));
        files.Children.Add(Ui.Text(s.InstallFolder != null ? Ui.ShortPath(s.InstallFolder) : "Not chosen", "mono small"));
        var (rel, gameV) = TotkGame.Versions(s.InstallFolder);
        if (rel != null) files.Children.Add(Ui.Text($"TOTK PC {rel}" + (gameV != null ? (L10n.Chinese ? $" · 游戏版本 {gameV}" : $" · game {gameV}") : ""), "faint"));
        if (b.State == "building")
        {
            files.Children.Add(Ui.Meter(b.Progress, 1));
            files.Children.Add(Ui.Text(b.Message, "faint"));
            poll ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            poll.Tick -= Tick; poll.Tick += Tick; poll.Start();
        }
        else files.Children.Add(Ui.Text(b.State == "ready" ? "Built: map, icons, pictures and the game's text are ready." : b.State == "error" ? "The last build failed: " + b.Message : "Not built yet.", "faint"));
        var lang = new ComboBox { ItemsSource = Languages, SelectedItem = s.GameLanguage, Width = 120 };
        lang.SelectionChanged += (_, _) => { if (lang.SelectedItem is string l && l != s.GameLanguage) p.SaveSettings(x => x.GameLanguage = l); };
        files.Children.Add(Ui.Row(8, Ui.Button("Choose the TOTK PC folder…", PickInstall, "small"),
            Ui.Button("Build again", () => { if (s.InstallFolder != null) { b.Start(s.InstallFolder, s.GameLanguage); Draw(); } }, "small"),
            Ui.Text("Text language", "small"), lang));
        page.Children.Add(Ui.Panel(files, "panel"));

        // saves
        var saves = Ui.Stack(6, Ui.Text("SAVES", "h2"));
        saves.Children.Add(Ui.Text(p.Linked ? (L10n.Chinese ? $"当前读取：{Ui.ShortPath(Path.GetDirectoryName(p.Slot!.Folder)!)} 中的 {L10n.Slot(p.Slot?.Name)}" : $"Reading {p.Slot?.Name} in {Ui.ShortPath(Path.GetDirectoryName(p.Slot!.Folder)!)}") : "No save found yet.", "small"));
        foreach (var f in s.SaveFolders)
        {
            var folder = f;
            saves.Children.Add(Ui.Row(8, Ui.Text(Ui.ShortPath(f), "mono small"), Ui.Button("Remove", () => { p.SaveSettings(x => x.SaveFolders.Remove(folder)); _ = p.RefreshAsync(); Draw(); }, "small ghost")));
        }
        saves.Children.Add(Ui.Button("Save files…", () => App.Main.Go("saves"), "small"));
        page.Children.Add(Ui.Panel(saves, "panel"));

        // the Play screen, as Savage Wind's settings have it
        var min = new CheckBox { Content = L10n.T("Minimize Slate Companion when the game starts (it then sleeps)"), IsChecked = s.MinimizeOnPlay };
        min.IsCheckedChanged += (_, _) => p.SaveSettings(x => x.MinimizeOnPlay = min.IsChecked == true);
        page.Children.Add(Ui.Panel(Ui.Stack(8, Ui.Text("TEARS OF THE KINGDOM LAUNCHER", "h2"),
            Ui.Text("The Play screen: starts Tears of the Kingdom (with Clear Skies if you use it) and lists your copies of it. Slate Companion never installs, updates or changes the game.", "muted small"), min), "panel"));

        // honest list
        var lim = Ui.Stack(4, Ui.Text("WHAT ISN'T THERE FOR TEARS OF THE KINGDOM", "h2"));
        foreach (var t in new[]
        {
            "Play time per slot: the save keeps none that's known, so the Adventure log shows the profile's total (all slots).",
            "The cooking pot uses Breath of the Wild's cooking steps on the game's own values: not yet checked against meals cooked in the game.",
            "Bubbul gems, Schema stones and Yiga schematics: not tracked yet.",
            "Some quests (about 20) keep their progress in ways not read yet: tick those by hand.",
        })
            lim.Children.Add(Ui.Row(8, Ui.Text("◆", "small"), new TextBlock { Text = L10n.T(t), TextWrapping = TextWrapping.Wrap, MaxWidth = 760, FontSize = 13 }));
        page.Children.Add(Ui.Panel(lim, "panel"));
        page.Children.Add(Ui.Text(L10n.Chinese ? $"Slate Companion 将《王国之泪》数据保存在 {Ui.ShortPath(p.Folder)}。游戏文件仅作只读访问。" : $"Slate Companion keeps its Tears of the Kingdom data in {Ui.ShortPath(p.Folder)}. Game files are only read.", "faint"));
        body.Content = page;
    }

    void Tick(object? sender, EventArgs e)
    {
        if (Tk.P.Builder.State != "building") { poll?.Stop(); Tk.P.ReloadData(); }
        Draw();
    }

    async void PickInstall()
    {
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        var picked = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = L10n.T("Choose your TOTK PC folder") });
        var path = picked.FirstOrDefault()?.TryGetLocalPath();
        if (path == null) return;
        var install = TotkProgress.InstallFor(path);
        if (install == null) { App.Main.Toast("No TOTK PC install there (it has totk-install.json and a romfs folder)."); return; }
        Tk.P.SaveSettings(x => x.InstallFolder = install);
        Tk.P.Builder.Start(install, Tk.P.Settings.GameLanguage);
        _ = Tk.P.RefreshAsync();
        Draw();
    }
}
