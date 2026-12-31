using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SlateCompanion.Longshot;
using SlateCompanion.UI.Views;

namespace SlateCompanion.UI.LongshotViews;

/// <summary>Ocarina of Time on Longshot: the screens, one per rune of its rail.</summary>
public static class LongshotScreens
{
    public const string WalkthroughUrl = "https://www.zeldadungeon.net/ocarina-of-time-walkthrough/";

    public static ViewBase Make(string id) => id switch
    {
        "launch" => new LsPlay(),
        "map" => new LsMap(),
        "koroks" or "shrines" or "armor" or "quests" => new LsChecklist(id),
        "saves" => new LsSaves(),
        "zeldadungeon" => new ZeldaDungeonView(WalkthroughUrl),
        "settings" => new LsSettings(),
        _ => new LsHome(),
    };

    public static Dictionary<string, object?> Samples()
    {
        var c = Ls.C;
        string? First(string g) => c.GroupFor(g)?.Lists.FirstOrDefault()?.Items.FirstOrDefault() is { } e ? c.GroupFor(g)!.Lists[0].Key(e) : null;
        return new() { ["map"] = "kokiri-forest", ["koroks"] = First("koroks"), ["shrines"] = First("shrines"), ["armor"] = First("armor"), ["quests"] = First("quests") };
    }

    public static List<SearchHit> SearchIndex()
    {
        var list = new List<SearchHit>();
        foreach (var g in Ls.C.Groups)
            foreach (var l in g.Lists)
                foreach (var e in l.Items)
                {
                    var where = L10n.T(e.Where ?? "");
                    list.Add(new SearchHit(L10n.T(l.Title.TrimEnd('s')), L10n.T(e.Name), where, g.Id, l.Key(e), Ui.Norm(e.Name + " " + e.Where + " " + where + " " + L10n.T(e.Name))));
                }
        return list;
    }
}

/// <summary>Shared bits of the Longshot screens.</summary>
public static class Ls
{
    public static LongshotProgress P => App.Longshot;
    public static OotChecklists C => OotChecklists.Default;
    public static string? Program => LongshotInstall.Program(P.Install);

    public static string AgeName(string? a) => a switch { "child" => "Young Link", "adult" => "Adult Link", "both" => "Young or adult Link", _ => "" };

    /// <summary>The page shown while no Longshot install is chosen.</summary>
    public static Control NotReady() => Ui.Empty("No Longshot install chosen yet. Open Settings to choose it.",
        Ui.Button("Open Settings", () => App.Main.Go("settings"), "primary"));

    public static TextBlock Wrap(string text, string cls = "muted small") { var t = Ui.Text(text, cls); t.TextWrapping = Avalonia.Media.TextWrapping.Wrap; return t; }

    /// <summary>A row that goes on in the next line when it's too wide (a long path, a small window).</summary>
    public static WrapPanel Flow(params Control[] items)
    {
        var w = new WrapPanel();
        foreach (var c in items) { c.Margin = new Thickness(0, 0, 8, 0); c.VerticalAlignment = VerticalAlignment.Center; w.Children.Add(c); }
        return w;
    }

    /// <summary>The profile in use, and whether it's the launcher's or one the player picked.</summary>
    public static Control ProfileLine() => Flow(Ui.Text("Profile", "faint small"), Wrap(Ui.ShortPath(P.Profile), "small mono"), Ui.Text(P.PickedProfile != null ? "picked by you" : "automatic", "faint small"));

    /// <summary>
    /// Asked when it can't be told which profile the installed Longshot is played with: the profiles there are, to choose
    /// one. Null when it's known.
    /// </summary>
    public static Control? AskProfile(Action changed)
    {
        if (!P.ProfileUnknown) return null;
        var s = Ui.Stack(10, Ui.Text("Which profile do you play with?", "h3"),
            Wrap("Slate Companion can't tell where this version of Longshot keeps its saves. Choose the profile you play with. Until then, nothing is started or changed.", "small"));
        foreach (var dir in P.Profiles())
        {
            var slots = LongshotSaves.Accounts(LongshotInstall.SaveRoot(dir, P.Install)).SelectMany(LongshotSaves.Slots).ToList();
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12 };
            g.Children.Add(Ui.Stack(2, Wrap(Ui.ShortPath(dir), "small mono"), Wrap(slots.Count == 0 ? "No saves here yet" : (L10n.Chinese ? $"最后保存于 {slots.Max(x => x.Modified).ToLocalTime():g} · 已使用 {slots.Count} 个存档槽" : $"Last saved {slots.Max(x => x.Modified).ToLocalTime():g} · {slots.Count} {(slots.Count == 1 ? "slot" : "slots")} used"), "small")));
            var use = Ui.Button("Use this one", async () => { P.PickProfile(dir); changed(); await P.RefreshAsync(); }, "small");
            use.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(use, 1);
            g.Children.Add(use);
            s.Children.Add(g);
        }
        s.Children.Add(Flow(Ui.Button("Choose another folder in Settings…", () => App.Main.Go("settings"), "small ghost")));
        return new Border { Classes = { "note" }, Child = s };
    }

    /// <summary>The launcher this install came from.</summary>
    public static string Launcher => LongshotInstall.FromRecompLauncher(P.Install) ? "Recomp Launcher" : (L10n.Chinese ? "Longshot Launcher" : "the Longshot Launcher");

    /// <summary>
    /// The places with saves, when that isn't only the profile in use: one row each, with its date, its slots and the button
    /// to switch to it. Null when there's nothing to tell. <paramref name="always"/>: also when the newest save is in the
    /// profile in use.
    /// </summary>
    public static Control? OtherSaves(bool always, Action changed)
    {
        if (P.Install == null || P.ProfileUnknown) return null;
        var all = P.ProfilesWithSaves();
        bool InUse(string d) => LongshotInstall.SamePath(d, P.Profile);
        var here = all.FirstOrDefault(x => InUse(x.Profile));
        var others = all.Where(x => !InUse(x.Profile)).ToList();
        if (others.Count == 0) return null;
        if (here.Profile != null && !always && !others.Any(o => o.Newest > here.Newest)) return null;
        var s = Ui.Stack(10, Ui.Text(here.Profile == null ? "Your saves are in another place" : all.Count == 2 ? "You have saves in two places" : (L10n.Chinese ? $"你在 {all.Count} 处配置中都有存档" : $"You have saves in {all.Count} places"), "h3"));

        void Row(string label, string dir, DateTime newest, int slots, bool inUse)
        {
            bool automatic = LongshotInstall.SamePath(dir, P.KnownAutomatic);
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12 };
            var saved = slots == 0 ? L10n.T("No saves here yet")
                : (L10n.Chinese ? $"最后保存于 {newest.ToLocalTime():g} · 已使用 {slots} 个存档槽" : $"Last saved {newest.ToLocalTime():g} · {slots} {(slots == 1 ? "slot" : "slots")} used");
            g.Children.Add(Ui.Stack(2, Ui.Text(label, "h2"), Wrap(Ui.ShortPath(dir), "small mono"), Wrap(saved + (automatic ? (L10n.Chinese ? $" · {Launcher} 默认使用此配置" : $" · {Launcher} plays these") : ""), "small")));
            if (!inUse)
            {
                var use = Ui.Button("Switch to these saves", async () =>
                {
                    // (exactly the folder this row names, also when the launcher's choice changed since it was drawn)
                    P.PickProfile(LongshotInstall.SamePath(dir, P.KnownAutomatic) ? null : dir);
                    changed();
                    await P.RefreshAsync();
                    // (after the refresh is shown, or its own message covers this one)
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => App.Main.Toast(L10n.Chinese ? $"“启动游戏”与“存档文件”现已改用 {Ui.ShortPath(dir)}。未移动或删除任何文件。" : $"Play and Save files now use {Ui.ShortPath(dir)}. Nothing was moved or deleted."), Avalonia.Threading.DispatcherPriority.Background);
                }, "small");
                use.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(use, 1);
                g.Children.Add(use);
            }
            s.Children.Add(g);
        }
        Row("IN USE NOW", P.Profile, here.Newest, here.Slots, true);
        foreach (var o in others) Row(here.Profile != null && o.Newest >= here.Newest ? o.Newest > here.Newest ? "NEWER SAVES" : "OTHER SAVES" : "OLDER SAVES", o.Profile, o.Newest, o.Slots, false);

        bool moved = LongshotInstall.FromRecompLauncher(P.Install) && others.Select(o => o.Profile).Append(P.Profile).Any(d => LongshotInstall.OldProfiles().Any(x => LongshotInstall.SamePath(x, d)));
        s.Children.Add(Wrap(!moved ? "Longshot can keep saves in more than one profile. Nothing is lost: each place keeps its own."
            : P.PickedProfile == null && P.Accounts().Count == 0 ? "Longshot moved to a folder of its own in version 4.2. Nothing is lost: when it first starts there, it copies the older saves over."
            : "Longshot moved to a folder of its own in version 4.2, but Slate Companion kept using the old one until 1.2.2. Nothing is lost: each place keeps its own saves.", "small"));
        s.Children.Add(Wrap("Switching only changes which saves Play and Save files use. Nothing gets moved or deleted, and you can switch back.", "small"));
        return new Border { Classes = { "note" }, Child = s };
    }

    /// <summary>What a restore will do, asked before it: from which place, slot and date, over what.</summary>
    public static string RestoreQuestion(LongshotSaves.BackupSlot backup, string profile, LongshotSlot? now, string slot)
    {
        if (L10n.Chinese)
            return $"备份来源：{L10n.OotSlot(backup.Slot)}，保存于 {backup.Time:g}，{Place(backup)}。\n\n"
                + $"恢复目标：{Ui.ShortPath(profile)} 的 {L10n.OotSlot(slot)}，{(now == null ? "当前为空" : $"当前含有 {now.Modified.ToLocalTime():g} 的存档")}。\n\n"
                + (now == null ? "该备份本身仍会保留。" : "目标槽位现有的存档会先自动备份，且本次恢复所用的备份仍会保留。");
        return $"From the backup: {LongshotSlot.LabelOf(backup.Slot)}, saved {backup.Time:g}, {Place(backup)}.\n\n"
            + $"Into: {LongshotSlot.LabelOf(slot)} of {Ui.ShortPath(profile)}, {(now == null ? "which is empty" : $"which has a save from {now.Modified.ToLocalTime():g}")}.\n\n"
            + (now == null ? "The backup stays." : "What's in that slot now is backed up first, and the backup you restore stays.");
    }

    /// <summary>Where a backup came from, or that it isn't known.</summary>
    public static string Place(LongshotSaves.BackupSlot b) => b.From == null ? L10n.T("place not recorded") : (L10n.Chinese ? "来自 " : "from ") + Ui.ShortPath(b.From);

    public static (int done, int total) Count(OotChecklists.List l) => (l.Items.Count(e => P.IsDone(l.Key(e))), l.Items.Length);
    public static (int done, int total) Count(OotChecklists.Group g) => g.Lists.Select(Count).Aggregate((0, 0), (a, b) => (a.Item1 + b.done, a.Item2 + b.total));
}

// ---------------------------------------------------------------------------------------------- adventure log

public sealed class LsHome : ViewBase
{
    readonly ContentControl body = new();
    protected override Control Build() => new ScrollViewer { Content = new Border { Padding = new Thickness(24, 20), Child = body } };
    protected override void OnShown(object? arg) { App.Longshot.Changed += Draw; Draw(); }
    public override void OnHidden() => App.Longshot.Changed -= Draw;

    void Draw()
    {
        var p = Ls.P;
        var page = Ui.Stack(16, Ui.Header("Adventure log"));
        page.Children.Add(Ui.Panel(Ui.Stack(6, Ui.Text("OCARINA OF TIME", "h2"),
            Ls.Wrap("Your checklists for Ocarina of Time on Longshot. Tick things off as you play: Slate Companion can't read Longshot's saves yet (their format is the game's own), so every tick here is yours."),
            Ui.Row(8, Ui.Button("Play", () => App.Main.Go("launch"), "primary small"), Ui.Button("Save files", () => App.Main.Go("saves"), "small ghost"))), "panel glow"));

        var grid = new WrapPanel();
        foreach (var g in Ls.C.Groups)
        {
            var (done, total) = Ls.Count(g);
            var s = Ui.Stack(8, Ui.Row(10, Ui.Glyph(g.Id, 22), Ui.Text(g.Title, "h3")), Ui.Meter(done, Math.Max(1, total)), Ui.Text(L10n.Chinese ? $"已勾选 {done}/{total}" : $"{done} of {total}", "mono small"));
            foreach (var l in g.Lists)
            {
                var (d, t) = Ls.Count(l);
                s.Children.Add(Ui.Row(8, Ui.Text(l.Title, "muted small"), Ui.Text($"{d}/{t}", "faint small mono")));
            }
            var open = Ui.Button("Open", () => App.Main.Go(g.Id), "small ghost"); open.HorizontalAlignment = HorizontalAlignment.Left;
            s.Children.Add(open);
            var panel = Ui.Panel(s); panel.Width = 300; panel.Margin = new Thickness(0, 0, 12, 12);
            grid.Children.Add(panel);
        }
        page.Children.Add(grid);

        var hearts = Ls.C.GroupFor("koroks")?.Lists.FirstOrDefault(l => l.Id == "poh");
        var containers = Ls.C.GroupFor("koroks")?.Lists.FirstOrDefault(l => l.Id == "hc");
        if (hearts != null && containers != null)
        {
            int h = 3 + Ls.Count(containers).done + Ls.Count(hearts).done / 4;
            page.Children.Add(Ui.Panel(Ui.Stack(4, Ui.Text("HEARTS", "h2"), Ui.Text(L10n.Chinese ? $"根据已勾选项计算：{h} 颗心（距下一颗心已集齐 {Ls.Count(hearts).done % 4}/4 块心之碎片）" : $"{h} hearts from your ticks ({Ls.Count(hearts).done % 4} of 4 pieces toward the next)", "small")), "panel"));
        }

        var slots = p.Slots;
        var ss = Ui.Stack(6, Ui.Text("YOUR SAVES", "h2"));
        if (slots.Count == 0) ss.Children.Add(Ui.Text(p.Install == null ? "No Longshot install chosen yet." : "No saves in this profile yet.", "muted small"));
        foreach (var sl in slots) ss.Children.Add(Ui.Row(10, Ui.Text(L10n.OotSlot(sl.Name), "h3"), Ui.Text((L10n.Chinese ? "保存于 " : "saved ") + Ui.Ago(sl.Modified), "faint small")));
        page.Children.Add(Ui.Panel(ss));
        body.Content = page;
    }
}

// ---------------------------------------------------------------------------------------------- checklists

public sealed record LsRow(OotChecklists.List List, OotChecklists.Entry Entry)
{
    public string Key => List.Key(Entry);
}

/// <summary>One rune's checklists (a group): chips for its lists, search, a done filter, and the entries ticked by hand.</summary>
public sealed class LsChecklist(string groupId) : ViewBase
{
    string list = "all", q = "", show = "all";
    MasterDetail<LsRow> md = null!;
    readonly TextBlock summary = Ui.Text("", "muted small");
    OotChecklists.Group? group;

    protected override Control Build()
    {
        group = Ls.C.GroupFor(groupId);
        if (group == null) return Rows.Page(Ui.Header("Checklist"), Ui.Empty("This checklist is missing from the app's files."));
        md = new MasterDetail<LsRow>(
            r => Rows.Item(Ui.Check(r.Key, Refresh), r.Entry.Name, Meta(r), r.Entry.Verify ? Ui.Tag("to check", "orange") : null, Ls.P.IsDone(r.Key)),
            Detail, 400, () => Ui.Text("Pick an entry to see more.", "muted"));
        var chips = new List<(string, string)> { ("all", "All") };
        chips.AddRange(group.Lists.Select(l => (l.Id, l.Title)));
        var filters = Ui.Row(10,
            Rows.Chips(chips, list, g => { list = g; Refresh(); }),
            Rows.SearchBox("Search…", s => { q = s; Refresh(); }, 200),
            Rows.Chips([("all", "All"), ("todo", "To do"), ("done", "Done")], show, s => { show = s; Refresh(); }));
        var body = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*") };
        body.Children.Add(new ScrollViewer { Content = filters, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled });
        summary.Margin = new Thickness(0, 10);
        Grid.SetRow(summary, 1); body.Children.Add(summary);
        Grid.SetRow(md, 2); body.Children.Add(md);
        return Rows.Page(Ui.Header(group.Title), body);
    }

    static string Meta(LsRow r) => L10n.Joined([r.List.Title, r.Entry.Where, Ls.AgeName(r.Entry.Age)]);

    static Control Detail(LsRow r)
    {
        var e = r.Entry;
        var s = Ui.Stack(10, Ls.Wrap(e.Name, "h3"), Ui.Text(r.List.Title, "muted small"));
        if (e.Where != null) s.Children.Add(Ui.Row(8, Ui.Text("Where", "faint small"), Ui.Text(e.Where, "small")));
        if (Ls.AgeName(e.Age) is { Length: > 0 } age) s.Children.Add(Ui.Row(8, Ui.Text("As", "faint small"), Ui.Text(age, "small")));
        if (e.Note != null) s.Children.Add(Ls.Wrap(e.Note, "small"));
        if (e.Verify) s.Children.Add(new Border { Classes = { "note" }, Child = Ls.Wrap("Written from the original game and guides to the Remake: not checked in Longshot yet. Tick it when you find it.", "small") });
        s.Children.Add(Ui.Button("Zelda Dungeon", () => ZeldaDungeonView.Open("https://www.zeldadungeon.net/wiki/index.php?search=" + Uri.EscapeDataString(e.Name + " Ocarina of Time")), "small ghost"));
        s.Children.Add(Ui.Text(Ls.P.IsDone(r.Key) ? "Ticked by hand." : "Not done yet.", "faint"));
        return s;
    }

    protected override void OnShown(object? arg)
    {
        if (md == null) return;
        App.Longshot.Changed += Refresh;
        Refresh(arg as string);
    }
    public override void OnHidden() { if (md != null) App.Longshot.Changed -= Refresh; }
    void Refresh() => Refresh(null);
    void Refresh(string? pick)
    {
        if (group == null) return;
        var p = Ls.P;
        summary.Text = string.Join(" · ", group.Lists.Select(l => { var (d, t) = Ls.Count(l); return $"{L10n.T(l.Title)} {d}/{t}"; }));
        if (pick != null && group.Lists.FirstOrDefault(l => pick.StartsWith(l.Id + ":", StringComparison.Ordinal)) is { } pl && list != "all" && list != pl.Id) list = "all";
        var rows = group.Lists.Where(l => list == "all" || l.Id == list).SelectMany(l => l.Items.Select(e => new LsRow(l, e)))
            .Where(r => (q == "" || Ui.Norm(r.Entry.Name + " " + r.Entry.Where + " " + r.Entry.Note).Contains(q) || (L10n.Chinese && Ui.Norm(L10n.Joined([r.Entry.Name, r.Entry.Where, r.Entry.Note])).Contains(q))) && (show == "all" || (show == "done") == p.IsDone(r.Key)));
        md.SetItems(rows.ToList(), pick == null ? null : r => r.Key == pick);
    }
}

// ---------------------------------------------------------------------------------------------- play

/// <summary>
/// Play, like the other games': starts Longshot for the profile (Longshot --profile &lt;dir&gt;), explains its exit codes,
/// shows while it runs (its lock and pid files), lists the installs, and shows the profile's graphics and HDR rows
/// (changed only through Longshot's own "mod settings").
/// </summary>
public sealed class LsPlay : ViewBase
{
    readonly ContentControl hero = new(), list = new(), clear = new(), gfx = new();
    static List<string>? found;
    List<string> installs = [];
    string? install, exitNote;
    bool running, searching;
    DispatcherTimer? poll;
    List<LongshotGraphics.Row>? rows;
    /// <summary>The last start's exit code (for the play-check).</summary>
    public static int? LastExit { get; private set; }

    protected override Control Build()
    {
        var left = Ui.Stack(16, hero, list);
        var right = Ui.Stack(16, clear, gfx);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("6*,5*") };
        left.Margin = new Thickness(0, 0, 16, 0);
        grid.Children.Add(left);
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);
        return new ScrollViewer { Content = new Border { Padding = new Thickness(24, 20), Child = Ui.Stack(16, Ui.Header("Play"), grid) } };
    }

    protected override void OnShown(object? arg)
    {
        Refresh();
        poll ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        poll.Tick -= OnPoll; poll.Tick += OnPoll; poll.Start();
        if (found == null && !searching) _ = Search();
        _ = ReadGraphics();
    }

    public override void OnHidden() => poll?.Stop();

    void OnPoll(object? s, EventArgs e)
    {
        bool r = LongshotLocks.Running(Ls.P.Profile);
        if (r != running) { running = r; DrawHero(); }
    }

    async Task Search()
    {
        // (not for --screenshots: pictures for the README must not list folders of the PC they're taken on)
        if (Program.Args.Contains("--screenshots")) { found = []; return; }
        searching = true;
        var cur = Ls.P.Settings.InstallFolder;
        found = await Task.Run(() => LongshotInstall.FindInstalls(cur, TimeSpan.FromSeconds(6)));
        searching = false;
        Refresh();
    }

    void Refresh()
    {
        var st = Ls.P.Settings;
        var all = new List<string>();
        void Add(string? d)
        {
            if (!LongshotInstall.IsInstall(d)) return;
            var f = Path.GetFullPath(d!);
            if (!all.Contains(f, StringComparer.OrdinalIgnoreCase) && !st.HiddenInstalls.Contains(f, StringComparer.OrdinalIgnoreCase)) all.Add(f);
        }
        Add(st.InstallFolder);
        foreach (var d in st.ExtraInstalls) Add(d);
        foreach (var d in found ?? []) Add(d);
        installs = all;
        install = Ls.P.Install;
        running = LongshotLocks.Running(Ls.P.Profile);
        DrawHero(); DrawList(); DrawClear(); DrawGraphics();
    }

    static string NameOf(string dir) => Ls.P.Settings.InstallNames.GetValueOrDefault(dir) is { Length: > 0 } n ? n : "Longshot" + (LongshotInstall.Version(dir) is { } v ? " " + v : "");

    void DrawHero()
    {
        var p = Ls.P;
        var s = Ui.Stack(12);
        s.Children.Add(LaunchView.Head(Ui.Glyph("launch", 48), "OCARINA OF TIME", install != null ? NameOf(install) : "The Legend of Zelda: Ocarina of Time, on PC with Longshot", install != null));
        if (install == null || Ls.Program == null)
        {
            s.Children.Add(Ls.Wrap(install == null ? "No Longshot install chosen. Add the one you play with below." : (L10n.Chinese ? $"在 {Ui.ShortPath(install)} 中未找到 Longshot 程序。" : "Longshot's program wasn't found in " + Ui.ShortPath(install) + ".")));
            hero.Content = Ui.Panel(s, "panel glow");
            return;
        }
        var tags = new WrapPanel();
        void T(string t, string kind) { var b = Ui.Tag(t, kind); b.Margin = new Thickness(0, 0, 6, 4); tags.Children.Add(b); }
        T(LongshotInstall.Version(install) is { } v ? "Version " + v : "Version unknown", "blue");
        T(LongshotInstall.Built(install) ? "Built" : "Not built yet", LongshotInstall.Built(install) ? "blue" : "orange");
        if (CsOn) T("With Clear Skies", "blue");
        if (running) T("Running now", "done");
        s.Children.Add(tags);
        var play = new Button { Content = Ui.Row(12, Ui.Glyph("launch", 26), new TextBlock { Text = L10n.T(running ? "Running" : "Play") }), IsEnabled = !running, HorizontalAlignment = HorizontalAlignment.Left };
        play.Classes.Add("play");
        var shown = p.Profile;
        play.Click += (_, _) => PlayNow(shown);
        if (Ls.AskProfile(() => { Refresh(); _ = ReadGraphics(); }) is { } ask) { s.Children.Add(ask); hero.Content = Ui.Panel(s, "panel glow"); return; }
        s.Children.Add(play);
        s.Children.Add(Ls.Wrap(running ? "Longshot is running for this profile. Save files can't be changed until it closes."
            : CsOn ? "Starts Longshot through Clear Skies, with the look picked here."
            : p.KnownAutomatic == null ? "Starts Longshot with the profile you picked."
            : LongshotInstall.SamePath(p.Profile, p.AutomaticProfile) ? (L10n.Chinese ? $"使用与 {Ls.Launcher} 相同的配置启动 Longshot。" : $"Starts Longshot with the same profile as {Ls.Launcher}.")
            : (L10n.Chinese ? $"使用你手动指定的配置启动 Longshot。{(LongshotInstall.FromRecompLauncher(install) ? "Recomp Launcher" : "Longshot Launcher")} 默认使用的是另一处配置：{Ui.ShortPath(p.AutomaticProfile)}。可在设置中切回“自动”。" : $"Starts Longshot with the profile you picked. {(LongshotInstall.FromRecompLauncher(install) ? "Recomp Launcher" : "The Longshot Launcher")} plays another one: {Ui.ShortPath(p.AutomaticProfile)}. Settings has the automatic choice.")));
        if (exitNote != null) s.Children.Add(new Border { Classes = { "note" }, Child = Ls.Wrap(exitNote, "small") });
        s.Children.Add(Ls.ProfileLine());
        if (p.PickedProfile is { } gone && !Directory.Exists(gone)) s.Children.Add(new Border { Classes = { "note" }, Child = Ls.Wrap("The profile you picked isn't there now. Pick another in Settings: Longshot would start a new one there.", "small") });
        if (Ls.OtherSaves(false, () => { Refresh(); _ = ReadGraphics(); }) is { } other) s.Children.Add(other);
        var log = Path.Combine(LongshotInstall.BuildFolder(install), "diagnostics", "logs");
        s.Children.Add(Ui.Row(8,
            Ui.Button("Open folder", () => ErrorWindow.OpenPath(install), "small ghost"),
            Ui.Button("Its logs", () => ErrorWindow.OpenPath(Directory.Exists(log) ? log : install), "small ghost"),
            Ui.Button("Profile folder", () => ErrorWindow.OpenPath(p.Profile), "small ghost")));
        hero.Content = Ui.Panel(s, "panel glow");
    }

    static bool CsOn => Ls.P.Settings.ClearSkiesLongshot && Ls.P.Settings.UseClearSkies && Cs != null;
    static ClearSkies? Cs => ClearSkies.At(Ls.P.Settings.ClearSkiesProgram) ?? ClearSkies.Find(App.Progress.Settings);

    /// <summary>Starts the game with the profile the screen shows; if that isn't the one in use any more, it only shows the new one.</summary>
    void PlayNow(string shown)
    {
        var p = Ls.P;
        var program = Ls.Program;
        if (program == null) return;
        exitNote = null;
        if (p.ProfileUnknown || !LongshotInstall.SamePath(shown, p.Profile))
        {
            exitNote = p.ProfileUnknown ? null : (L10n.Chinese ? $"当前页面打开后配置已发生变更：现在使用的是 {Ui.ShortPath(p.Profile)}。请再次点击“启动游戏”以使用新配置启动。" : $"The profile changed since this was shown: it's {Ui.ShortPath(p.Profile)} now. Press Play again to start with it.");
            _ = p.RefreshAsync();
            Refresh();
            return;
        }
        if (LongshotLocks.Running(p.Profile)) { exitNote = LongshotInstall.ExitMessage(123, install); DrawHero(); return; }
        ProcessStartInfo psi;
        if (CsOn && Cs is { } cs)
        {
            // Clear Skies' launcher with Longshot support takes the game by name and starts it with its look
            psi = new ProcessStartInfo(cs.Program) { WorkingDirectory = cs.Folder, UseShellExecute = false };
            foreach (var a in new[] { "--game", "longshot" }) psi.ArgumentList.Add(a);
            if (!string.IsNullOrEmpty(p.Settings.ClearSkiesPreset)) { psi.ArgumentList.Add("--preset"); psi.ArgumentList.Add(p.Settings.ClearSkiesPreset); }
            psi.ArgumentList.Add("--play");
        }
        else psi = LongshotInstall.StartInfo(program, shown);
        Log.Info("Play Longshot" + (CsOn ? " with Clear Skies" : ""));
        try
        {
            var proc = Process.Start(psi);
            if (proc == null) { exitNote = "Longshot didn't start."; DrawHero(); return; }
            App.Main.Toast("Starting Ocarina of Time…");
            _ = WatchExit(proc);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException) { exitNote = "Longshot didn't start: " + e.Message; DrawHero(); return; }
        DispatcherTimer.RunOnce(() => { running = LongshotLocks.Running(p.Profile); DrawHero(); }, TimeSpan.FromSeconds(4));
        if (p.Settings.MinimizeOnPlay) App.Main.WindowState = WindowState.Minimized;
    }

    /// <summary>When Longshot ends: its exit code in plain words (120 not built, 121 build or start failed, 123 already running).</summary>
    async Task WatchExit(Process proc)
    {
        try
        {
            await proc.WaitForExitAsync();
            int code = proc.ExitCode;
            LastExit = code;
            Log.Info($"Longshot ended ({code})");
            Dispatcher.UIThread.Post(() =>
            {
                exitNote = code == 0 ? null : LongshotInstall.ExitMessage(code, install) ?? (L10n.Chinese ? $"Longshot 已退出（退出代码 {code}），请查看其日志了解原因。" : $"Longshot stopped with exit code {code}. Its logs may say why.");
                running = LongshotLocks.Running(Ls.P.Profile);
                if (App.Main.WindowState == WindowState.Minimized && code != 0) App.Main.WindowState = WindowState.Normal;
                DrawHero();
            });
        }
        finally { proc.Dispose(); }
    }

    // ---------------------------------------------------------------- installs

    void DrawList()
    {
        var s = Ui.Stack(10, Ui.Text("YOUR COPIES OF LONGSHOT", "h2"));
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
        var name = Ui.Program(NameOf(dir), "h3"); name.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        top.Children.Add(Ui.Stack(2, name, Ui.Text(Ui.ShortPath(dir), "faint small mono")));
        if (chosen) { var t = Ui.Tag("Play starts this one", "done"); Grid.SetColumn(t, 1); t.VerticalAlignment = VerticalAlignment.Top; top.Children.Add(t); }
        var buttons = new WrapPanel();
        void B(string text, Action a) { var b = Ui.Button(text, a, "small ghost"); b.Margin = new Thickness(0, 4, 6, 0); buttons.Children.Add(b); }
        if (!chosen) B("Use this one", () => Use(dir));
        B("Rename", () => Rename(dir));
        B("Open folder", () => ErrorWindow.OpenPath(dir));
        B("Remove from list", () =>
        {
            Ls.P.SaveSettings(x =>
            {
                if (!x.HiddenInstalls.Contains(dir, StringComparer.OrdinalIgnoreCase)) x.HiddenInstalls.Add(dir);
                x.ExtraInstalls.RemoveAll(e => string.Equals(e, dir, StringComparison.OrdinalIgnoreCase));
                if (string.Equals(x.InstallFolder, dir, StringComparison.OrdinalIgnoreCase)) x.InstallFolder = null;
            });
            App.Main.Toast("Removed from the list (nothing was deleted)");
            Refresh();
        });
        var line = LongshotInstall.Built(dir) ? "Built from your copy of the game" : LongshotInstall.FromRecompLauncher(dir) ? "Not built yet: Recomp Launcher's Easy Setup builds it" : "Not built yet: the Longshot Launcher builds it";
        return Ui.Panel(Ui.Stack(4, top, Ui.Text(line, "muted small"), buttons), chosen ? "panel glow" : "panel");
    }

    void Use(string dir)
    {
        Ls.P.SaveSettings(x => { x.InstallFolder = dir; x.HiddenInstalls.RemoveAll(h => string.Equals(h, dir, StringComparison.OrdinalIgnoreCase)); });
        _ = Ls.P.RefreshAsync();
        Refresh();
        _ = ReadGraphics();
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
            Ls.P.SaveSettings(x => { if (string.IsNullOrWhiteSpace(name)) x.InstallNames.Remove(dir); else x.InstallNames[dir] = name.Trim(); });
            Refresh();
        }
    }

    async void ChooseInstall()
    {
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        var picked = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = L10n.T("Choose your Longshot folder, or your Longshot Launcher's") });
        var path = picked.FirstOrDefault()?.TryGetLocalPath();
        if (path == null) return;
        var dir = LongshotInstall.InstallFor(path);
        if (dir == null) { ErrorWindow.Show(L10n.T("That isn't a Longshot folder"), L10n.Chinese ? $"在 {Ui.ShortPath(path)} 中未找到来自 Recomp Launcher 或 Longshot Launcher 的 Longshot。请选择包含 Longshot 程序的目录，或已安装游戏版本的 Longshot Launcher 目录。" : "There's no Longshot from Recomp Launcher or the Longshot Launcher in " + Ui.ShortPath(path) + ". Pick the folder with the Longshot program, or your Longshot Launcher's folder once it has a version installed."); return; }
        dir = Path.GetFullPath(dir);
        Ls.P.SaveSettings(x => { if (!x.ExtraInstalls.Contains(dir, StringComparer.OrdinalIgnoreCase)) x.ExtraInstalls.Add(dir); });
        Use(dir);
    }

    // ---------------------------------------------------------------- Clear Skies (behind a switch until its Longshot support is out)

    void DrawClear()
    {
        var st = Ls.P.Settings;
        var s = Ui.Stack(10);
        var logo = LaunchView.Load("avares://SlateCompanion/Assets/clearskies.png", 96);
        s.Children.Add(LaunchView.Head(Ui.Img(logo, 52), "CLEAR SKIES", "Clarity looks for Ocarina of Time on Longshot."));
        if (!st.ClearSkiesLongshot)
        {
            s.Children.Add(Ls.Wrap("Longshot doesn't need Clear Skies: it has the twenty Clarity looks and HDR built in. Pick a look in Longshot's graphics menu while you play; Play starts Longshot directly."));
            clear.Content = Ui.Panel(s); return;
        }
        var cs = Cs;
        if (cs == null)
        {
            s.Children.Add(Ui.Text("Clear Skies isn't on this computer (or Slate Companion hasn't found it).", "muted small"));
            s.Children.Add(Ui.Button("Get Clear Skies", () => ErrorWindow.OpenPath(ClearSkies.Page), "primary small"));
            clear.Content = Ui.Panel(s); return;
        }
        var use = new ToggleSwitch { IsChecked = st.UseClearSkies, OnContent = L10n.T("Play with Clear Skies"), OffContent = L10n.T("Play with Clear Skies") };
        use.IsCheckedChanged += (_, _) => { Ls.P.SaveSettings(x => x.UseClearSkies = use.IsChecked == true); DrawHero(); };
        s.Children.Add(use);
        var current = st.ClearSkiesPreset ?? cs.SavedPreset ?? "serfrost";
        var preset = new ComboBox { ItemsSource = ClearSkies.Presets.Select(p => p.name).ToList(), SelectedIndex = Math.Max(0, Array.FindIndex(ClearSkies.Presets, p => p.id == current)), MinWidth = 300 };
        preset.SelectionChanged += (_, _) => { if (preset.SelectedIndex >= 0) Ls.P.SaveSettings(x => x.ClearSkiesPreset = ClearSkies.Presets[preset.SelectedIndex].id); };
        s.Children.Add(Ui.Row(10, Ui.Text("Look", "muted small"), preset));
        s.Children.Add(Ui.Text($"Clear Skies {cs.Version ?? "(version unknown)"} · {Ui.ShortPath(cs.Folder)}", "faint small"));
        clear.Content = Ui.Panel(s);
    }

    // ---------------------------------------------------------------- graphics and HDR (read only; changed through Longshot)

    string? rowsOf;  // the profile the graphics rows were read from
    async Task ReadGraphics()
    {
        var program = Ls.Program;
        var profile = rowsOf = Ls.P.Profile;
        rows = Ls.P.ProfileUnknown ? [] : await Task.Run(() => LongshotGraphics.Read(program, profile));
        DrawGraphics();
    }

    void DrawGraphics()
    {
        var s = Ui.Stack(8, Ui.Text("GRAPHICS & HDR", "h2"), Ls.Wrap("This profile's settings, as Longshot reports them. Change one here (it goes through Longshot's own settings tool while the game is closed) or in the game's menu."));
        if (Ls.P.ProfileUnknown) s = Ui.Stack(8, Ui.Text("GRAPHICS & HDR", "h2"), Ls.Wrap("Longshot's settings are shown here once you've chosen the profile you play with."));
        else if (rows == null) s.Children.Add(Ui.Text("Reading…", "faint small"));
        else if (rows.Count == 0) s.Children.Add(Ui.Text("No settings found for this profile yet.", "muted small"));
        else
            foreach (var r in rows)
            {
                var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
                g.Children.Add(Ui.Text(r.Label, "small"));
                var v = Ui.Text(r.Value + (r.IsDefault ? (L10n.Chinese ? "  （默认）" : "  (default)") : ""), r.IsDefault ? "faint small mono" : "small mono"); v.Margin = new Thickness(10, 0); Grid.SetColumn(v, 1); g.Children.Add(v);
                var row = r;
                // (a built-in look can't be chosen offline: Longshot adds them while the game runs)
                Control right = r.Key == "reshade_preset" ? Ui.Text("in the game's menu", "faint small")
                    : Ui.Button("Change", () => Change(row), "small ghost");
                if (right is Button b) b.IsEnabled = !running;
                Grid.SetColumn(right, 2); right.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(right);
                s.Children.Add(g);
            }
        gfx.Content = Ui.Panel(s);
    }

    async void Change(LongshotGraphics.Row r)
    {
        var box = new TextBox { Text = r.Value, Width = 320 };
        var err = Ui.Text("", "small"); err.TextWrapping = Avalonia.Media.TextWrapping.Wrap; err.MaxWidth = 360;
        var w = new Window { Title = L10n.T(r.Label), SizeToContent = SizeToContent.WidthAndHeight, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Ui.Brush("Bg") };
        Button? ok = null;
        ok = Ui.Button("Set", async () =>
        {
            ok!.IsEnabled = false;
            var value = box.Text ?? "";
            var why = await Task.Run(() => LongshotGraphics.Set(Ls.Program, rowsOf ?? Ls.P.Profile, r.Mod, r.Key, value));
            if (why == null) { w.Close(true); return; }
            err.Text = why; ok.IsEnabled = true;
        }, "primary");
        ok.IsDefault = true;
        var cancel = Ui.Button("Cancel", () => w.Close(false), "ghost"); cancel.IsCancel = true;
        w.Content = new Border { Padding = new Thickness(20), Child = Ui.Stack(12, Ui.Text(r.Label, "h3"), Ui.Text($"{r.Mod} · {r.Key}", "faint small mono"), box, err, Ui.Row(8, ok, cancel)) };
        if (await w.ShowDialog<bool>(App.Main)) { App.Main.Toast(L10n.Chinese ? $"{L10n.T(r.Label)} 已修改" : r.Label + " changed"); await ReadGraphics(); }
    }
}

// ---------------------------------------------------------------------------------------------- saves

/// <summary>Save files: each slot folder of the save in use backed up, restored or copied whole. Never while Longshot holds the profile.</summary>
public sealed class LsSaves : ViewBase
{
    readonly ContentControl body = new();
    readonly LongList rows = new() { Spacing = 8 };
    readonly TextBlock none = Ui.Text("None yet. Back up a slot above; one is also made before anything is written over.", "muted small");
    readonly StackPanel backups;
    public LsSaves() => backups = Ui.Stack(8, Ui.Text("BACKUPS", "h2"), none, rows);
    protected override Control Build() => new ScrollViewer { Content = new Border { Padding = new Thickness(24, 20), Child = Ui.Stack(16, body, backups) } };
    protected override void OnShown(object? arg)
    {
        App.Longshot.Changed += Redraw;
        Draw();
        _ = Ls.P.RefreshAsync();
        poll ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        poll.Tick -= OnPoll; poll.Tick += OnPoll; poll.Start();
        App.Main.Activated -= OnPoll; App.Main.Activated += OnPoll;
    }
    public override void OnHidden() { App.Longshot.Changed -= Redraw; poll?.Stop(); App.Main.Activated -= OnPoll; }
    protected override void OnLeft() { if (App.Main.WindowState != WindowState.Minimized) { chosen.Clear(); rows.Clear(); } }

    // Longshot started or closed: nothing else tells this screen, and its buttons are locked while the game runs
    DispatcherTimer? poll;
    string? busy;
    Border? note;
    Control top = new Panel();
    bool waiting;
    void OnPoll(object? sender, EventArgs e)
    {
        if (Ls.P.Busy() is var now && now != busy) ShowBusy(now);
        if (waiting) Redraw();
    }

    /// <summary>Only the note and the buttons change: nothing is drawn again.</summary>
    void ShowBusy(string? now)
    {
        busy = now;
        if (note != null) { note.IsVisible = now != null; ((TextBlock)note.Child!).Text = now == null ? "" : L10n.T(now); }
        foreach (var b in new[] { top, backups }.SelectMany(x => x.GetVisualDescendants()).OfType<Border>().Where(b => b.Tag as string == Lock)) b.IsEnabled = now == null;
    }

    /// <summary>A button that can't be pressed while the game runs.</summary>
    Border Locked(Button b) => new() { Tag = Lock, Child = b, IsEnabled = busy == null };
    const string Lock = "locked while Longshot runs";

    /// <summary>Drawn again by itself: not while one of its lists is open (the next look does it).</summary>
    void Redraw() { waiting = ((Control)Content!).GetVisualDescendants().OfType<ComboBox>().Any(c => c.IsDropDownOpen); if (!waiting) Draw(); }

    // The slot each Copy and Restore is set to, by its save or backup: the screen is drawn again while it's open (the game
    // starts or closes, a new save), and the button must not lead to another slot than the one chosen
    readonly Dictionary<string, string> chosen = [];

    /// <summary>A list of slots for the button beside it. When the chosen one can't be picked any more, none is, and the button waits.</summary>
    ComboBox SlotList(string key, string word, List<string> names, string first, Button use, double width)
    {
        if (!chosen.TryGetValue(key, out var name)) chosen[key] = name = first;
        var w = L10n.Chinese ? (word == "into" ? "恢复至" : "复制到") : word;
        var box = new ComboBox { ItemsSource = names.Select(n => w + " " + L10n.OotSlot(n)).ToList(), SelectedIndex = names.IndexOf(name), PlaceholderText = w + " …", MinWidth = width };
        use.IsEnabled = box.SelectedIndex >= 0;
        box.SelectionChanged += (_, _) => { if (box.SelectedIndex >= 0) chosen[key] = names[box.SelectedIndex]; use.IsEnabled = box.SelectedIndex >= 0; };
        return box;
    }

    void Draw()
    {
        var p = Ls.P;
        var page = Ui.Stack(16, Ui.Header("Save files", Ui.Button("Open the backups folder", () => { Directory.CreateDirectory(p.BackupRoot); ErrorWindow.OpenPath(p.BackupRoot); }, "small ghost")));
        page.Children.Add(Ls.Wrap("Slate Companion copies a slot folder whole: it never opens or changes the files inside. Before a slot is written over, what was in it is backed up."));
        top = page;
        note = new Border { Classes = { "note" }, Child = Ls.Wrap("", "small") };
        page.Children.Add(note);
        backups.IsVisible = false;

        var accounts = p.Accounts();
        var head = Ui.Stack(4, Ls.ProfileLine());
        if (accounts.Count > 1)
        {
            var pick = new ComboBox { ItemsSource = accounts.Select(Path.GetFileName).ToList(), SelectedIndex = Math.Max(0, accounts.FindIndex(a => Path.GetFileName(a) == p.Settings.SelectedAccount)) };
            pick.SelectionChanged += (_, _) => { if (pick.SelectedIndex >= 0) { p.SaveSettings(x => x.SelectedAccount = Path.GetFileName(accounts[pick.SelectedIndex])); _ = p.RefreshAsync(); } };
            head.Children.Add(Ui.Row(8, Ui.Text("Save", "faint small"), pick));
        }
        page.Children.Add(head);
        if (Ls.AskProfile(Draw) is { } ask) { page.Children.Clear(); page.Children.Add(Ui.Header("Save files")); page.Children.Add(ask); body.Content = page; return; }
        ShowBusy(p.Busy());
        if (Ls.OtherSaves(true, Draw) is { } other) page.Children.Add(other);

        var account = p.Chosen(accounts);
        var profile = p.Profile;
        if (account == null) { page.Children.Add(Ui.Empty(p.Install == null ? "No Longshot install chosen yet." : Ui.Missing(p.SaveRoot) ?? "No saves in this profile yet: play once and they show here.")); body.Content = page; return; }
        var slots = LongshotSaves.Slots(account);
        var list = Ui.Stack(8, Ui.Text("SLOTS", "h2"));
        foreach (var name in LongshotSaves.Shown(account))
        {
            var sl = slots.FirstOrDefault(x => x.Name == name);
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            var label = L10n.OotSlot(name);
            g.Children.Add(Ui.Stack(2, Ui.Text(label, "h3"), Ui.Text(sl == null ? SafeFiles.DeadLink(Path.Combine(account, name)) != null ? "Leads to a folder that isn't there" : "Empty" : (L10n.Chinese ? $"保存于 {Ui.Ago(sl.Modified)} · {sl.Bytes / 1024} KB" : $"saved {Ui.Ago(sl.Modified)} · {sl.Bytes / 1024} KB"), "faint small")));
            var buttons = Ui.Row(6);
            if (sl != null)
            {
                buttons.Children.Add(Locked(Ui.Button("Back up", () => Act(profile, () => { LongshotSaves.Backup(p.BackupRoot, sl.Folder, "manual", p.Sharing(sl.Folder)); return "Backed up " + label; }), "small")));
                var targets = LongshotSaves.Targets(account, name).Where(n => n != name).ToList();
                var copy = Ui.Button("Copy", () => { var into = chosen[sl.Folder]; Act(profile, () => { LongshotSaves.Copy(p.BackupRoot, sl.Folder, account, into, p.Sharing(account)); return L10n.Chinese ? $"已将 {label} 复制到 {L10n.OotSlot(into)}" : $"{label} copied to {LongshotSlot.LabelOf(into)}"; }); }, "small ghost");
                buttons.Children.Add(Locked(copy)); buttons.Children.Add(SlotList(sl.Folder, "to", targets, targets[0], copy, 110));
            }
            Grid.SetColumn(buttons, 1); g.Children.Add(buttons);
            list.Children.Add(Ui.Panel(g, "panel"));
        }
        page.Children.Add(list);

        body.Content = page;

        var into = new[] { false, true }.ToDictionary(mq => mq, mq => LongshotSaves.Targets(account, mq ? "slot_06" : "slot_00"));
        var here = $"{profile}\n{account}\n{string.Join(' ', into.Values.SelectMany(x => x))}\n";
        rows.Set(LongshotSaves.EachBackup(p.BackupRoot).Select(b => (here + b, (Func<Control>)(() => Row(b)))));
        none.IsVisible = !rows.IsVisible;
        backups.IsVisible = true;

        Control Row(LongshotSaves.BackupSlot b)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            var place = Ls.Place(b);
            g.Children.Add(Ui.Stack(2, Ui.Text($"{L10n.OotSlot(b.Slot)} · {L10n.T(b.Label)}", "h3"), Ls.Wrap(L10n.Chinese ? $"保存于 {b.Time:g} · 存档账户 {b.Account[..Math.Min(8, b.Account.Length)]}…" : $"saved {b.Time:g} · save {b.Account[..Math.Min(8, b.Account.Length)]}…", "faint small"), Ls.Wrap(char.ToUpperInvariant(place[0]) + place[1..], "small")));
            var places = LongshotSaves.Targets(account, b.Slot);
            var backup = b;
            var key = account + "\n" + b.Folder;
            var restore = Ui.Button("Restore", async () =>
            {
                var name = chosen[key];
                var target = Path.Combine(account, name);
                var now = LongshotSaves.Slots(account).FirstOrDefault(x => x.Name == name);
                if (!Still(profile)) return;
                if (SafeFiles.DeadLink(target) != null) { Act(profile, () => { SafeFiles.Reach(target); return ""; }); return; }
                if (!await TotkViews.TkSaves.Confirm("Restore this backup?", Ls.RestoreQuestion(backup, LongshotLocks.OwnerOf(target) ?? profile, now, name), now == null ? "Restore" : "Back up and restore")) return;
                Act(profile, () => { LongshotSaves.Restore(p.BackupRoot, backup.Folder, target, p.Sharing(target)); return L10n.Chinese ? $"已恢复至 {Ui.ShortPath(LongshotLocks.OwnerOf(target) ?? profile)} 的 {L10n.OotSlot(name)}" : $"Restored into {LongshotSlot.LabelOf(name)} of {Ui.ShortPath(LongshotLocks.OwnerOf(target) ?? profile)}"; });
            }, "small");
            var right = Ui.Row(6, Locked(restore), SlotList(key, "into", places, b.Slot, restore, 120), Ui.Button("Open", () => ErrorWindow.OpenPath(backup.Folder), "small ghost"));
            Grid.SetColumn(right, 1); g.Children.Add(right);
            return Ui.Panel(g);
        }
    }

    /// <summary>The profile this screen was drawn for is still the one in use; if not, nothing is done and the screen shows the new one.</summary>
    bool Still(string profile)
    {
        if (!Ls.P.ProfileUnknown && LongshotInstall.SamePath(profile, Ls.P.Profile)) return true;
        ErrorWindow.Show("Not done", L10n.Chinese
            ? $"当前页面打开后配置已发生变更：Longshot 现在使用的是{(Ls.P.ProfileUnknown ? "未知配置" : " " + Ui.ShortPath(Ls.P.Profile))}。未执行任何修改，存档文件页面现已刷新。"
            : $"The profile changed since this was shown: Longshot plays with {(Ls.P.ProfileUnknown ? "one that isn't known" : Ui.ShortPath(Ls.P.Profile))} now. Nothing was changed. Save files shows the new one now.");
        _ = Ls.P.RefreshAsync();
        Draw();
        return false;
    }

    void Act(string profile, Func<string> work)
    {
        if (!Still(profile)) return;
        try { App.Main.Toast(work()); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { ErrorWindow.Show("Not done", e.Message); }
        _ = Ls.P.RefreshAsync();
        Draw();
    }
}

// ---------------------------------------------------------------------------------------------- settings

public sealed class LsSettings : ViewBase
{
    readonly ContentControl body = new();
    protected override Control Build() => new ScrollViewer { Content = new Border { Padding = new Thickness(24, 20), Child = body } };
    protected override void OnShown(object? arg) => Draw();

    void Draw()
    {
        var p = Ls.P;
        var page = Ui.Stack(16, Ui.Header("Saves & settings"));

        var game = Ui.Stack(8, Ui.Program("LONGSHOT", "h2"));
        game.Children.Add(Ui.Row(8, Ui.Text("Install", "faint small"), Ui.Text(p.Install != null ? Ui.ShortPath(p.Install) : "none chosen", "small mono")));
        game.Children.Add(Ui.Row(8, Ui.Button("Choose on Play", () => App.Main.Go("launch"), "small ghost")));
        var profiles = p.Profiles();
        // (first the automatic choice; a profile picked below it is for this install only)
        var picked = p.PickedProfile;
        if (picked != null && !profiles.Any(x => LongshotInstall.SamePath(x, picked))) profiles.Insert(0, picked);
        var prof = new ComboBox { ItemsSource = profiles.Select(Ui.ShortPath).Select(x => L10n.T("Always: " + x)).Prepend(p.KnownAutomatic is { } auto ? (L10n.Chinese ? $"自动（当前：{Ui.ShortPath(auto)}）" : $"Automatic (now: {Ui.ShortPath(auto)})") : L10n.T("Automatic (can't tell which: pick one)")).ToList(), SelectedIndex = picked == null ? 0 : 1 + profiles.FindIndex(x => LongshotInstall.SamePath(x, picked)), MinWidth = 320 };
        prof.SelectionChanged += (_, _) => { if (prof.SelectedIndex >= 0) { p.PickProfile(prof.SelectedIndex == 0 ? null : profiles[prof.SelectedIndex - 1]); _ = p.RefreshAsync(); } };
        game.Children.Add(Ls.Flow(Ui.Text("Profile", "faint small"), prof, Ui.Button("Add a profile folder…", AddProfile, "small ghost")));
        game.Children.Add(Ls.Wrap("The profile is where Longshot keeps its settings, mods and saves. Play starts the game with it, and Save files works on its saves. Automatic follows your launcher, also when a new version moves its profile. Always stays with the one you pick, for this copy of Longshot only.", "faint small"));
        page.Children.Add(Ui.Panel(game));

        var opts = Ui.Stack(8, Ui.Text("PLAY", "h2"));
        opts.Children.Add(Switch("Minimize Slate Companion when the game starts", p.Settings.MinimizeOnPlay, v => p.SaveSettings(x => x.MinimizeOnPlay = v)));
        opts.Children.Add(Switch("Clear Skies for Longshot (needs a Clear Skies that supports it)", p.Settings.ClearSkiesLongshot, v => p.SaveSettings(x => x.ClearSkiesLongshot = v)));
        page.Children.Add(Ui.Panel(opts));

        var names = Ui.Stack(8, Ui.Text("NAMES FROM YOUR GAME", "h2"));
        names.Children.Add(Ls.Wrap("Longshot can make a reference of your own game's names and texts on this computer. Slate Companion keeps it in its own folder and never shares it. The checklists work without it."));
        names.Children.Add(Ui.Text(p.Names.Built ? (L10n.Chinese ? $"已提取：{p.Names.Count} 条名称。" : $"Built: {p.Names.Count} names.") : p.Names.State == "error" ? "Not built: " + p.Names.Message : p.Names.State == "building" ? p.Names.Message : "Not built.", "small"));
        var build = Ui.Button(p.Names.Built ? "Build again" : "Build from your game", async () =>
        {
            if (Ls.Program == null) { ErrorWindow.Show("No Longshot install", "Choose your Longshot install on Play first."); return; }
            if (p.ProfileUnknown) { ErrorWindow.Show("Which profile do you play with?", "Slate Companion can't tell. Choose it above first."); return; }
            if (!LongshotInstall.IsProfile(p.Profile)) { ErrorWindow.Show("Longshot hasn't been played yet", "Start the game once first: it makes its profile then."); return; }
            Draw();
            var why = await p.Names.BuildAsync(Ls.Program, p.Profile);
            App.Main.Toast(why == null ? "Names built from your game" : "Names weren't built");
            Draw();
        }, "small");
        build.IsEnabled = p.Names.State != "building";
        names.Children.Add(build);
        page.Children.Add(Ui.Panel(names));

        var ticks = Ui.Stack(8, Ui.Text("YOUR TICKS", "h2"), Ui.Text(L10n.Chinese ? $"已手动勾选 {p.Manual.Count} 项。" : $"{p.Manual.Count} ticked by hand.", "small"));
        ticks.Children.Add(Ui.Button("Open the app's Longshot folder", () => ErrorWindow.OpenPath(p.Folder), "small ghost"));
        page.Children.Add(Ui.Panel(ticks));

        page.Children.Add(Ui.Panel(SettingsView.GamesPanel()));
        body.Content = page;
    }

    static Control Switch(string text, bool on, Action<bool> set)
    {
        var sw = new ToggleSwitch { IsChecked = on, OnContent = "", OffContent = "" };
        sw.IsCheckedChanged += (_, _) => set(sw.IsChecked == true);
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        g.Children.Add(Ls.Wrap(text, "small"));
        Grid.SetColumn(sw, 1); g.Children.Add(sw);
        return g;
    }

    async void AddProfile()
    {
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        var picked = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = L10n.T("Choose a Longshot profile folder") });
        var path = picked.FirstOrDefault()?.TryGetLocalPath();
        if (path == null) return;
        if (!LongshotInstall.IsProfile(path)) { ErrorWindow.Show("That isn't a Longshot profile", "A profile folder has profile.json or a saves folder."); return; }
        Ls.P.SaveSettings(x => { if (!x.ExtraProfiles.Any(e => LongshotInstall.SamePath(e, path))) x.ExtraProfiles.Add(path); });
        Ls.P.PickProfile(path);
        _ = Ls.P.RefreshAsync();
        Draw();
    }
}
