using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace SlateCompanion.UI;

/// <summary>
/// First start (or whenever nothing is built): Slate Companion needs the player's own game files. It looks for
/// them in Savage Wind's folders (extracted/romfs), lets the player pick a folder, builds the map, icons, pictures and
/// the game's text once, and only then opens the app. The game files are only read.
/// </summary>
public sealed class SetupOverlay : Border
{
    readonly ContentControl body = new();
    readonly Action done;
    DispatcherTimer? poll;
    string? error;

    public SetupOverlay(Action done)
    {
        this.done = done;
        Background = new SolidColorBrush(Look.Parse("#F2071116"));
        var panel = new Border
        {
            Width = 720, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Background = Ui.Brush("Panel"), BorderBrush = Ui.Brush("Glow"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18),
            Padding = new Thickness(32, 28), BoxShadow = new BoxShadows(new BoxShadow { Blur = 50, Color = Look.Parse("#3039C6FF") }), Child = body,
        };
        Child = panel;
        App.Progress.Changed += () => { if (IsVisible && Look.Current == Games.Botw && App.MapBuilder.State != "building") Draw(); };  // Savage Wind installs found later
    }

    /// <summary>First start (no game chosen yet), or the game on screen isn't set up.</summary>
    public bool Needed => !Program.Demo && (Fresh || !Ready(Look.Game));
    static bool Fresh => App.Progress.Settings.Games == null && !App.Progress.Settings.SetupSeen && !App.MapBuilder.Complete;
    bool choosing;

    public static bool Ready(string game) => Games.Get(game).Ready();

    /// <summary>This game is done: on to the next game chosen that still needs its files, or into the app.</summary>
    void Finish()
    {
        App.Progress.SaveSettings(x => { if (Look.Current == Games.Botw) x.SetupSeen = true; x.Games = [.. App.Games.Append(Look.Game).Distinct()]; });
        var next = (App.Progress.Settings.Games ?? []).FirstOrDefault(g => g != Look.Game && !Ready(g));
        IsVisible = false;
        if (next != null && pendingGames.Contains(next)) { App.SwitchGame(next); return; }
        done();
    }

    static readonly HashSet<string> pendingGames = [];  // chosen at first start and still to be set up

    public void Show()
    {
        IsVisible = Needed;
        if (IsVisible) Draw();
    }


    // TOTK installs found by the background search (null: not searched yet), and whether a search is running
    static List<string>? totkFound;
    static bool searching;

    /// <summary>Looks for installs in the background (a few seconds at most), then draws again.</summary>
    void Search(string game)
    {
        if (searching) return;
        // (not for --screenshots: pictures for the README must not list folders of the PC they're taken on)
        if (Program.Args.Contains("--screenshots")) { totkFound ??= []; return; }
        searching = true;
        var current = App.Totk.Settings.InstallFolder;
        _ = Task.Run(() =>
        {
            List<string>? totk = null, sw = null;
            try
            {
                if (game == "totk") totk = Totk.TotkProgress.FindInstalls(current, TimeSpan.FromSeconds(8));
                else sw = SaveLocator.SearchSavageWind(TimeSpan.FromSeconds(8));
            }
            catch (Exception e) { Log.Warn("game search: " + e.Message); }
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                searching = false;
                if (game == "totk") totkFound = totk ?? [];
                else App.Progress.SaveSettings(s =>
                {
                    foreach (var f in sw ?? []) if (!s.SavageWindFolders.Contains(f, StringComparer.OrdinalIgnoreCase)) s.SavageWindFolders.Add(f);
                    s.SearchedForSavageWind = true;
                });
                if (IsVisible) Draw();
            });
        });
    }

    static List<string> Candidates()
    {
        var s = App.Progress.Settings;
        var list = new List<string>();
        // the folders set or found before, and the data folder of every copy of Savage Wind found (launchers' too)
        foreach (var f in new[] { s.GameFilesFolder }.Concat(s.SavageWindFolders).Concat(Launcher.FindInstalls(s).Select(i => i.DataRoot)))
            if (MapBuilder.FindRomfs(f, []) is string r && !list.Contains(r, StringComparer.OrdinalIgnoreCase)) list.Add(r);
        return list;
    }

    void Draw()
    {
        if (Fresh || choosing) { DrawChoose(); return; }
        switch (Look.Game)
        {
            case "totk": DrawTotk(); break;
            case "longshot": DrawLongshot(); break;
            default: DrawBotw(); break;
        }
    }

    /// <summary>First start: which games to set up (one or both; the other can be added later from Settings).</summary>
    void DrawChoose()
    {
        choosing = true;
        var picked = new HashSet<string>(App.Progress.Settings.Games ?? []);
        if (picked.Count == 0) picked.Add(Look.Game);
        var s = Ui.Stack(14, Ui.Row(14, Ui.Eye(56), Ui.Text("Welcome to Slate Companion", "h1")));
        s.Children.Add(Ui.Text($"Which games do you play? Pick {(Games.All.Length == 2 ? "one or both" : "one or more")}: each gets its own checklists, saves and look, and the switch at the top of the window moves between them. You can add {(Games.All.Length == 2 ? "the other one" : "the others")} later in Settings.", "muted"));
        var cards = new StackPanel { Spacing = 10 };
        Button? go = null;
        foreach (var (g, title, what) in Games.All.Select(d => (d.Id, d.Name, d.SetupBlurb)))
        {
            var check = new CheckBox { IsChecked = picked.Contains(g), VerticalAlignment = VerticalAlignment.Center };
            check.IsCheckedChanged += (_, _) => { if (check.IsChecked == true) picked.Add(g); else picked.Remove(g); go!.IsEnabled = picked.Count > 0; };
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            row.Children.Add(check);
            var text = Ui.Stack(2, Ui.Text(title, "h3"), new TextBlock { Text = L10n.T(what), TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Ui.Brush("Muted") });
            text.Margin = new Thickness(10, 0, 0, 0);
            Grid.SetColumn(text, 1); row.Children.Add(text);
            cards.Children.Add(Ui.Panel(row, "panel glow"));
        }
        s.Children.Add(cards);
        go = Ui.Button("Continue", () =>
        {
            var list = Games.All.Select(d => d.Id).Where(picked.Contains).ToList();
            App.Progress.SaveSettings(x => x.Games = list);
            foreach (var g in list) pendingGames.Add(g);
            choosing = false;
            if (!list.Contains(Look.Game)) { IsVisible = false; App.SwitchGame(list[0]); return; }
            if (Ready(Look.Game)) Finish(); else Draw();
        }, "primary");
        go.HorizontalAlignment = HorizontalAlignment.Left;
        s.Children.Add(go);
        body.Content = s;
    }

    /// <summary>Tears of the Kingdom: the TOTK PC install (its romfs is read once; its saves are in its profile folder).</summary>
    void DrawTotk()
    {
        var b = App.Totk.Builder;
        var s = Ui.Stack(14, Ui.Row(14, Ui.Eye(56), Ui.Text("Tears of the Kingdom: your game files", "h1")));
        if (b.State == "building")
        {
            s.Children.Add(Ui.Text("Building the map (surface, sky and depths), item icons, compendium pictures, quests and the game's own text from your game files. This happens once and takes about a minute.", "muted"));
            s.Children.Add(Ui.Meter(b.Progress, 1, false, 10));
            s.Children.Add(Ui.Row(10, Ui.Text($"{b.Progress:P0}", "mono"), Ui.Text(b.Message, "faint")));
            s.Children.Add(Ui.Button("Cancel", () => b.Cancel(), "small ghost"));
            body.Content = s;
            return;
        }
        s.Children.Add(Ui.Text("Slate Companion reads your own TOTK PC install: the map and its layers, item and compendium pictures and the game's own names and quest texts all come from its game files, and your progress from its saves. No game content ships with the app. The files are only read, never changed, and nothing is sent anywhere.", "muted"));
        if (error != null || b.State == "error") s.Children.Add(new Border { Classes = { "note" }, Child = Ui.Text(error ?? b.Message, "small") });
        if (totkFound == null) Search("totk");
        var found = new[] { App.Totk.Settings.InstallFolder, Totk.TotkProgress.SetupRecord() }.Concat(totkFound ?? [])
            .Where(Totk.TotkProgress.IsInstall).Cast<string>().Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (found.Count > 0)
        {
            s.Children.Add(Ui.Text("FOUND ON THIS COMPUTER", "h2"));
            foreach (var r in found)
            {
                var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                g.Children.Add(Ui.Stack(2, Ui.Text("Tears of the Kingdom (TOTK PC)", "h3"), Ui.Text(Ui.ShortPath(r), "faint mono")));
                var use = Ui.Button("Use this", () => StartTotk(r), "primary");
                use.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(use, 1); g.Children.Add(use);
                s.Children.Add(Ui.Panel(g, "panel glow"));
            }
        }
        else s.Children.Add(Ui.Text(searching
            ? "Looking for the TOTK PC port on this computer (Games, Desktop, Downloads, other drives, Recomp Launcher and Quiver Launcher)…"
            : "No TOTK PC install found. Choose its folder below.", "faint"));
        var pick = Ui.Button("Choose your TOTK PC folder…", PickTotk, found.Count == 0 && !searching ? "primary" : "");
        var again = Ui.Button(searching ? "Searching…" : "Search again", () => { totkFound = null; Draw(); }, "ghost");
        again.IsEnabled = !searching;
        s.Children.Add(Ui.Stack(4, Ui.Row(10, pick, again), Ui.Text("The folder the TOTK PC setup installed to: it has the totk program, totk-install.json and a romfs folder.", "faint")));
        if (BackButton() is { } back) s.Children.Add(back);
        body.Content = s;
    }

    // Longshot installs found by the background search (null: not searched yet)
    static List<string>? longshotFound;

    /// <summary>Ocarina of Time: the Longshot install (nothing is built: the checklists are the app's own, ticked by hand).</summary>
    void DrawLongshot()
    {
        var s = Ui.Stack(14, Ui.Row(14, Ui.Eye(56), Ui.Text("Ocarina of Time: your Longshot", "h1")));
        s.Children.Add(Ui.Text("Slate Companion starts Longshot for you, backs up its save slots and keeps your Ocarina of Time checklists: Gold Skulltulas, Pieces of Heart, dungeons, songs, items and side quests. It can't read Longshot's saves yet, so you tick things off yourself. Nothing of the game ships with the app, and nothing is sent anywhere.", "muted"));
        if (error != null) s.Children.Add(new Border { Classes = { "note" }, Child = Ui.Text(error, "small") });
        if (longshotFound == null && !searching)
        {
            if (Program.Args.Contains("--screenshots")) longshotFound = [];
            else
            {
                searching = true;
                var cur = App.Longshot.Settings.InstallFolder;
                _ = Task.Run(() =>
                {
                    List<string> r = [];
                    try { r = Longshot.LongshotInstall.FindInstalls(cur, TimeSpan.FromSeconds(8)); } catch (Exception e) { Log.Warn("Longshot search: " + e.Message); }
                    Dispatcher.UIThread.Post(() => { searching = false; longshotFound = r; if (IsVisible) Draw(); });
                });
            }
        }
        var found = longshotFound ?? [];
        if (found.Count > 0)
        {
            s.Children.Add(Ui.Text("FOUND ON THIS COMPUTER", "h2"));
            foreach (var r in found)
            {
                var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                g.Children.Add(Ui.Stack(2, Longshot.LongshotInstall.Built(r) ? Ui.Program("Longshot", "h3") : Ui.Text("Longshot (not built yet)", "h3"), Ui.Text(Ui.ShortPath(r), "faint mono")));
                var dir = r;
                var use = Ui.Button("Use this", () => UseLongshot(dir), "primary");
                use.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(use, 1); g.Children.Add(use);
                s.Children.Add(Ui.Panel(g, "panel glow"));
            }
        }
        else s.Children.Add(Ui.Text(searching ? "Looking for Longshot on this computer (Recomp Launcher's library, Games, Desktop, Downloads, other drives)…" : "No Longshot install found. Choose its folder below.", "faint"));
        var pick = Ui.Button("Choose your Longshot folder…", PickLongshot, found.Count == 0 && !searching ? "primary" : "");
        var again = Ui.Button(searching ? "Searching…" : "Search again", () => { longshotFound = null; Draw(); }, "ghost");
        again.IsEnabled = !searching;
        s.Children.Add(Ui.Stack(4, Ui.Row(10, pick, again), Ui.Text("The folder Recomp Launcher installed it to (it has recomplauncher.json and the Longshot program), or your Longshot Launcher's folder.", "faint")));
        if (BackButton() is { } back) s.Children.Add(back);
        body.Content = s;
    }

    async void PickLongshot()
    {
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        var picked = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = L10n.T("Choose your Longshot folder") });
        var path = picked.FirstOrDefault()?.TryGetLocalPath();
        if (path == null) return;
        var install = Longshot.LongshotInstall.InstallFor(path);
        if (install == null) { error = "No Longshot install there. Pick the folder with the Longshot program, or your Longshot Launcher's folder once it has a version installed."; Draw(); return; }
        UseLongshot(install);
    }

    void UseLongshot(string install)
    {
        error = null;
        App.Longshot.SaveSettings(x => x.InstallFolder = Path.GetFullPath(install));
        _ = App.Longshot.RefreshAsync();
        if (Ready("longshot")) Finish(); else Draw();
    }

    /// <summary>Back to a game that is set up already (when this one's setup was opened from the switch).</summary>
    Button? BackButton()
    {
        var other = Games.All.FirstOrDefault(d => d.Id != Look.Game && App.Games.Contains(d.Id) && d.Ready());
        return other == null ? null : Ui.Button("Back to " + other.Name, () => { IsVisible = false; App.SwitchGame(other.Id); }, "ghost small");
    }

    async void PickTotk()
    {
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        var picked = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = L10n.T("Choose your TOTK PC folder") });
        var path = picked.FirstOrDefault()?.TryGetLocalPath();
        if (path == null) return;
        var install = Totk.TotkProgress.InstallFor(path);
        if (install == null) { error = "No TOTK PC install there. Pick the folder with totk-install.json and the romfs folder."; Draw(); return; }
        StartTotk(install);
    }

    void StartTotk(string install)
    {
        error = null;
        App.Totk.SaveSettings(x => x.InstallFolder = install);
        App.Totk.Builder.Start(install, App.Totk.Settings.GameLanguage);
        Draw();
        poll?.Stop();
        poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        poll.Tick += (_, _) =>
        {
            if (App.Totk.Builder.State == "building") { if (!App.Main.Paused) Draw(); return; }
            poll!.Stop();
            App.Totk.ReloadData();
            _ = App.Totk.RefreshAsync();
            if (Ready("totk")) Finish(); else Draw();
        };
        poll.Start();
    }

    void DrawBotw()
    {
        var b = App.MapBuilder;
        bool firstStart = !App.Progress.Settings.SetupSeen;
        var s = Ui.Stack(14, Ui.Row(14, Ui.Eye(56), Ui.Text(firstStart ? "Welcome to Slate Companion" : "Your game files are needed", "h1")));
        if (b.State == "building")
        {
            var meter = Ui.Meter(b.Progress, 1, false, 10);
            s.Children.Add(Ui.Text("Building the map, icons, item pictures, compendium photos and in-game text from your game files. This happens once and takes under a minute.", "muted"));
            s.Children.Add(meter);
            s.Children.Add(Ui.Row(10, Ui.Text($"{b.Progress:P0}", "mono"), Ui.Text(b.Message, "faint")));
            s.Children.Add(Ui.Button("Cancel", () => b.Cancel(), "small ghost"));
            body.Content = s;
            return;
        }
        s.Children.Add(Ui.Text("Slate Companion is made to be used with your own, legally obtained copy of Breath of the Wild — the game files in your Savage Wind folder. Everything you see comes from them: the in-game map and its icons, item pictures, compendium photos, your memory photos and the game's own names, descriptions and quest log. No game content ships with the app. Your files are only read, never changed, and nothing is sent anywhere.", "muted"));
        if (firstStart)
        {
            var tips = Ui.Stack(4, Ui.Text("QUICK TIPS", "h2"));
            foreach (var t in new[]
            {
                "Your progress ticks itself off from your save as you play: blue means done in your save, green means ticked by hand.",
                "Turn on Slate Companion in Savage Wind Configuration to see Link move on the map while you play.",
                "Ctrl+K searches everything: shrines, quests, recipes, materials, armor and guides.",
                "Right-click the map to drop your own pin. Drop a save folder or file on the window to read it.",
                "Minimize the window while you play: it goes fully to sleep and keeps your game running smoothly.",
            })
                tips.Children.Add(Ui.Row(8, Ui.Text("◆", "small"), new TextBlock { Text = L10n.T(t), TextWrapping = TextWrapping.Wrap, MaxWidth = 610, FontSize = 13 }));
            foreach (var row in tips.Children.Skip(1).OfType<StackPanel>()) ((TextBlock)row.Children[0]).Foreground = Ui.Brush("Orange");
            s.Children.Add(Ui.Panel(tips, "panel"));
            // the launcher is optional: asked here once, and Settings can change it any time
            var useLauncher = new ToggleSwitch { IsChecked = App.Progress.Settings.UseLauncher, OnContent = "", OffContent = "" };
            useLauncher.IsCheckedChanged += (_, _) => { App.Progress.SaveSettings(x => x.UseLauncher = useLauncher.IsChecked == true); App.Main.ShowLauncher(useLauncher.IsChecked == true); };
            var lg = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            var lt = Ui.Stack(2, Ui.Text("Use Slate Companion as your Savage Wind launcher", "h3"),
                new TextBlock { Text = L10n.T("A Play screen that starts Savage Wind, with Clear Skies if you use it, and lists your copies of it. Turn it off if you only want the guide; Settings can change this later."), TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Ui.Brush("Muted") });
            lg.Children.Add(lt); Grid.SetColumn(useLauncher, 1); useLauncher.VerticalAlignment = VerticalAlignment.Center; useLauncher.Margin = new Thickness(12, 0, 0, 0); lg.Children.Add(useLauncher);
            s.Children.Add(Ui.Panel(lg, "panel"));
            if (DesktopEntries.Supported)
            {
                var menu = new ToggleSwitch { IsChecked = App.Progress.Settings.AddToApplications, OnContent = "", OffContent = "" };
                menu.IsCheckedChanged += (_, _) =>
                {
                    App.Progress.SaveSettings(x => x.AddToApplications = menu.IsChecked == true);
                    if (menu.IsChecked == true) App.SyncDesktopEntries(); else DesktopEntries.RemoveAll();
                };
                var mg = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                mg.Children.Add(Ui.Stack(2, Ui.Text("Add to applications", "h3"),
                    new TextBlock { Text = L10n.T("Slate Companion, and the copies of Savage Wind it knows, in your app menu so you can start and pin them."), TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Ui.Brush("Muted") }));
                Grid.SetColumn(menu, 1); menu.VerticalAlignment = VerticalAlignment.Center; menu.Margin = new Thickness(12, 0, 0, 0); mg.Children.Add(menu);
                s.Children.Add(Ui.Panel(mg, "panel"));
            }
        }
        if (error != null || b.State == "error") s.Children.Add(new Border { Classes = { "note" }, Child = Ui.Text(error ?? b.Message, "small") });

        var found = Candidates();
        if (found.Count > 0)
        {
            s.Children.Add(Ui.Text(found.Count == 1 ? "FOUND ON THIS COMPUTER" : (L10n.Chinese ? $"本机已发现（{found.Count} 处）——任选其一即可" : $"FOUND ON THIS COMPUTER ({found.Count}) — ANY OF THEM WILL DO"), "h2"));
            var list = new StackPanel { Spacing = 8 };
            foreach (var r in found)
            {
                var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                g.Children.Add(Ui.Stack(2, Ui.Text("Breath of the Wild game files", "h3"), Ui.Text(Ui.ShortPath(r), "faint mono")));
                var use = Ui.Button("Use these", () => { App.Progress.SaveSettings(x => x.GameFilesFolder ??= r); Start(r); }, "primary");
                use.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(use, 1); g.Children.Add(use);
                list.Children.Add(Ui.Panel(g, "panel glow"));
            }
            s.Children.Add(new ScrollViewer { Content = list, MaxHeight = 300 });
        }
        else s.Children.Add(Ui.Text(searching || !App.Progress.Settings.SearchedForSavageWind
            ? "Looking for Savage Wind on this computer (Games, Desktop, Downloads, other drives, Recomp Launcher and Quiver Launcher)…"
            : "No game files found. Choose your Savage Wind below.", "faint"));

        var pick = Ui.Button(OperatingSystem.IsWindows() ? "Choose your Savage Wind folder…" : "Choose your Savage Wind AppImage…", Pick, found.Count == 0 && !searching ? "primary" : "");
        var againSw = Ui.Button(searching ? "Searching…" : "Search again", () => { Search("botw"); Draw(); }, "ghost");
        againSw.IsEnabled = !searching;
        s.Children.Add(Ui.Stack(4, Ui.Row(10, pick, againSw), Ui.Text(OperatingSystem.IsWindows()
            ? "The folder with savagewind.exe. An extracted romfs folder works too."
            : "Pick the Savage Wind AppImage you play with: its game files and saves are found from it. (An extracted romfs folder works too: choose Cancel, then pick the folder.)", "faint")));
        body.Content = s;
    }

    async void Pick()
    {
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        string? path = null;
        if (!OperatingSystem.IsWindows())
        {
            // Linux: the AppImage itself; its data folder (~/.local/share/savagewind) is worked out from it
            var file = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = L10n.T("Choose your Savage Wind AppImage") });
            if (file.FirstOrDefault()?.TryGetLocalPath() is { } f && Launcher.IsProgram(f)) path = Launcher.AddProgram(f);
            else if (file.Count > 0) { error = "That isn't a Savage Wind AppImage."; Draw(); return; }
        }
        if (path == null)
        {
            var picked = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = L10n.T("Choose your extracted game files (romfs) or a Savage Wind folder") });
            path = picked.FirstOrDefault()?.TryGetLocalPath();
        }
        if (path == null) return;
        var romfs = MapBuilder.FindRomfs(path, []);
        if (romfs == null) { error = "No Breath of the Wild game files there. Pick the romfs folder of your extracted game, or a Savage Wind folder."; Draw(); return; }
        App.Progress.SaveSettings(x => x.GameFilesFolder = path);
        Start(romfs);
    }

    void Start(string romfs)
    {
        error = null;
        App.MapBuilder.Start(romfs, App.Progress.Settings.GameLanguage);
        Draw();
        poll?.Stop();
        poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        poll.Tick += (_, _) =>
        {
            // (minimized or in the background: no redrawing the progress, just wait for the build to end)
            if (App.MapBuilder.State == "building") { if (!App.Main.Paused) Draw(); return; }
            poll!.Stop();
            Icons.Reset(); Assets.Reset();
            if (App.MapBuilder.Complete) Finish();
            else Draw();
        };
        poll.Start();
    }
}
