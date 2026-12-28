using Avalonia;
using Avalonia.VisualTree;
using Avalonia.Controls;
using Ellipse = Avalonia.Controls.Shapes.Ellipse;
using Path = System.IO.Path;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SlateCompanion.UI;
using SlateCompanion.UI.Views;

namespace SlateCompanion;

/// <summary>A screen of the app. Built once; told when it is shown and hidden so it only works while on screen.</summary>
public abstract class ViewBase : UserControl
{
    bool built, active;
    object? pendingArg;
    protected abstract Control Build();

    /// <summary>
    /// The screen is opened (with what to show, e.g. a shrine to focus). While the window is paused it only remembers
    /// the argument and starts its work on <see cref="Resume"/>, so OnShown and OnHidden always come in pairs.
    /// </summary>
    public void Show(object? arg, bool paused = false)
    {
        if (!built) { Content = Build(); built = true; }
        if (paused) { pendingArg = arg; return; }
        if (active) OnHidden();
        active = true;
        pendingArg = null;
        OnShown(arg);
    }

    /// <summary>The screen stops its work: left for another screen (<paramref name="leaving"/>) or the window is paused.</summary>
    public void Hide(bool leaving)
    {
        if (active) { active = false; OnHidden(); }
        if (leaving) { pendingArg = null; OnLeft(); }
    }

    /// <summary>Back from a pause: picks up where it was, without replaying the argument it was first opened with.</summary>
    public void Resume()
    {
        if (!built || active) return;
        var arg = pendingArg;
        pendingArg = null;
        active = true;
        OnShown(arg);
    }

    protected virtual void OnShown(object? arg) { }
    public virtual void OnHidden() { }
    /// <summary>Another screen took over (or the window was minimized): let go of memory that's quick to get back.</summary>
    protected virtual void OnLeft() { }
}

public sealed class MainWindow : Window
{
    static (string id, string label)[] Nav => Look.Current.Nav;

    readonly Dictionary<string, Button> runes = [];
    readonly Dictionary<string, ViewBase> views = [];
    readonly ContentControl host = new() { Margin = new Thickness(0) };
    readonly TextBlock syncText = new() { FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.NoWrap };
    readonly Ellipse syncDot = new() { Width = 9, Height = 9 };
    readonly Border toast;
    readonly TextBlock toastText = new();
    readonly SearchOverlay search;
    readonly SetupOverlay setup;
    readonly Border updateBar = new() { IsVisible = false, Background = new SolidColorBrush(Look.Parse("#2639C6FF")), BorderBrush = Ui.Brush("LineHi"), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(18, 8) };
    ViewBase? current;
    string currentId = "home";
    DispatcherTimer? toastTimer;
    DateTime? lastStamp;

    /// <summary>
    /// Never larger than what the screen has free (a small laptop, a Steam Deck, a TV or Windows at 200%): the size, and the
    /// smallest size too, or the window's edges can't be reached.
    /// </summary>
    void FitScreen(Avalonia.Platform.Screen? screen)
    {
        if (screen == null || WindowState != WindowState.Normal) return;
        var free = screen.WorkingArea;
        var bar = FrameSize is { } f && f.Height > ClientSize.Height ? f.Height - ClientSize.Height : 40;  // (not known before it's open)
        var (w, h, minW, minH) = FitSize(free.Width / screen.Scaling, free.Height / screen.Scaling - bar, Width, Height);
        (MinWidth, MinHeight) = (minW, minH);
        if (w >= Width && h >= Height) return;
        (Width, Height) = (w, h);
        if (IsVisible) Position = new PixelPoint(free.X + (int)Math.Max(0, (free.Width - w * screen.Scaling) / 2), free.Y + (int)Math.Max(0, (free.Height - (h + bar) * screen.Scaling) / 2));
    }

    /// <summary>The size and smallest size of a window that wants to be w x h where only freeW x freeH is left.</summary>
    public static (double W, double H, double MinW, double MinH) FitSize(double freeW, double freeH, double w, double h)
    {
        (freeW, freeH) = (Math.Max(320, Math.Floor(freeW)), Math.Max(240, Math.Floor(freeH)));
        return (Math.Min(w, freeW), Math.Min(h, freeH), Math.Min(900, freeW), Math.Min(600, freeH));
    }

    public MainWindow()
    {
        Title = "Slate Companion";
        Width = 1400; Height = 900; MinWidth = 900; MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FitScreen(Screens.Primary);
        Opened += (_, _) => FitScreen(Screens.ScreenFromWindow(this));
        try { Icon = new WindowIcon(Avalonia.Platform.AssetLoader.Open(new Uri("avares://SlateCompanion/Assets/icon.ico"))); } catch (Exception) { }

        // rail
        var rail = new StackPanel { Spacing = 4, Margin = new Thickness(0, 14), HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var (id, label) in Nav) rail.Children.Add(Rune(id, label));
        var railGrid = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        railGrid.Children.Add(new ScrollViewer { Content = rail, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden });
        var settingsRune = Rune("settings", "Saves & settings");
        settingsRune.Margin = new Thickness(0, 0, 0, 14);
        settingsRune.HorizontalAlignment = HorizontalAlignment.Center;
        Grid.SetRow(settingsRune, 1);
        railGrid.Children.Add(settingsRune);
        var railBorder = new Border
        {
            Width = 76, Child = railGrid, BorderBrush = Ui.Brush("Line"), BorderThickness = new Thickness(0, 0, 1, 0),
            Background = new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative), GradientStops = { new(Look.Parse("#F20B1A21"), 0), new(Look.Parse("#F2071116"), 1) } },
        };

        // top bar
        var brand = Ui.Row(12, Ui.Eye(40), Ui.Stack(0, Ui.Text(Look.Current.Brand(), "h3", 14), Ui.Text(L10n.Chinese ? "非官方游戏助手 · " + L10n.T(Look.GameName(Look.Game)) : "Unofficial companion for " + Look.GameName(Look.Game), "faint", 11)));
        ((TextBlock)((StackPanel)brand.Children[1]).Children[0]).LetterSpacing = 3;
        var gameSwitch = GameSwitch();
        var searchBtn = new Button { Content = Ui.Row(8, Ui.Glyph("search", 15), Ui.Text("Search", "muted"), Ui.Tag("Ctrl K")), CornerRadius = new CornerRadius(17), Padding = new Thickness(12, 5) };
        searchBtn.Click += (_, _) => search!.Open();
        var pill = new Button { Content = Ui.Row(8, syncDot, syncText), CornerRadius = new CornerRadius(17), Padding = new Thickness(12, 6), MaxWidth = 520 };
        pill.Click += (_, _) => Go("settings");
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto"), Margin = new Thickness(18, 10) };
        top.Children.Add(new Border { Child = brand, ClipToBounds = true });  // (a narrow window cuts the name off, not the buttons)
        Grid.SetColumn(gameSwitch, 1); gameSwitch.Margin = new Thickness(0, 0, 16, 0); top.Children.Add(gameSwitch);
        Grid.SetColumn(searchBtn, 2); searchBtn.Margin = new Thickness(0, 0, 12, 0); top.Children.Add(searchBtn);
        Grid.SetColumn(pill, 3); top.Children.Add(pill);
        var topBorder = new Border { Child = top, BorderBrush = Ui.Brush("Line"), BorderThickness = new Thickness(0, 0, 0, 1), Background = new SolidColorBrush(Look.Parse("#CC0B1A21")) };

        var screen = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*") };
        screen.Children.Add(topBorder);
        Grid.SetRow(updateBar, 1);
        screen.Children.Add(updateBar);
        Grid.SetRow(host, 2);
        screen.Children.Add(host);

        var layout = new Grid { ColumnDefinitions = new ColumnDefinitions("76,*") };
        layout.Children.Add(railBorder);
        Grid.SetColumn(screen, 1);
        layout.Children.Add(screen);

        toast = new Border
        {
            Child = toastText, Background = Ui.Brush("Panel"), BorderBrush = Ui.Brush("Glow"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(18, 10), Margin = new Thickness(0, 0, 0, 22),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, IsVisible = false,
        };
        search = new SearchOverlay(Go);
        // Nothing works without the player's game files: until they're linked and built, this covers the app.
        setup = new SetupOverlay(() => { views.Clear(); Go("home"); Toast("Built from your game files"); });

        var root = new Grid();
        root.Children.Add(new HexBackground());
        root.Children.Add(layout);
        root.Children.Add(toast);
        root.Children.Add(search);
        root.Children.Add(setup);
        Content = root;
        setup.Show();

        KeyDown += (_, e) =>
        {
            if (setup.IsVisible) return;
            if (e.Key == Key.K && e.KeyModifiers.HasFlag(KeyModifiers.Control)) { search.Open(); e.Handled = true; }
            else if (e.Key == Key.Escape && search.IsVisible) { search.Close(); e.Handled = true; }
        };

        // Drop a save folder, a game_data.sav or a .zip anywhere on the window.
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, (_, e) => e.DragEffects = DragDropEffects.Link);
        AddHandler(DragDrop.DropEvent, (_, e) => OnDrop(e));

        // Minimized or in the background (another window has the focus, e.g. the game): the screen stops all its
        // work (timers, polling, redrawing) and catches up when it's back. The map's live position can be kept moving
        // in the background for a second screen (Settings: off by default).
        PropertyChanged += (_, e) =>
        {
            if (e.Property != WindowStateProperty) return;
            if (WindowState == WindowState.Minimized) Pause();
            else if (e.OldValue is WindowState.Minimized && IsActive) Resume();
        };
        Deactivated += (_, _) => { if (!(currentId == "map" && Look.Current.LiveInBackground())) Pause(); };
        Activated += (_, _) => Resume();

        Look.Current.Subscribe(OnProgress);
        pillTimer.Tick += (_, _) => { if (!paused) RenderPill(); };
        pillTimer.Start();
        RenderPill();
        ShowLauncher(Look.Current.LauncherOn());

        var start = ArgView() ?? Look.Current.LastView();
        Opened += (_, _) => Go((Nav.Any(n => n.id == start) || start == "settings") && !(start == "launch" && !Look.Current.LauncherOn()) ? start : "home");
        Opened += async (_, _) => await CheckForUpdate();
        if (Environment.GetEnvironmentVariable("SLATE_TRACE") == "1")
        {
            // Counts layout passes and redraws every 5 s, to catch anything that keeps the window busy.
            int layouts = 0;
            LayoutUpdated += (_, _) => layouts++;
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            t.Tick += (_, _) => { Console.Error.WriteLine($"[trace] layouts {layouts} hexRenders {HexBackground.Renders} mapRenders {MapCanvas.Renders}"); layouts = 0; HexBackground.Renders = 0; MapCanvas.Renders = 0; };
            t.Start();
        }
        int si = Array.IndexOf(Program.Args, "--screenshots");
        if (si >= 0 && si + 1 < Program.Args.Length) Opened += async (_, _) => await Screenshots(Program.Args[si + 1]);
        int wi = Array.IndexOf(Program.Args, "--web-check");
        if (wi >= 0 && wi + 1 < Program.Args.Length) Opened += async (_, _) => await WebCheck(Program.Args[wi + 1]);
        if (Program.Args.Contains("--play-check")) Opened += async (_, _) => await PlayCheck();
    }

    /// <summary>
    /// --play-check [&lt;folder&gt;]: works the Play screen of the game in use through its own controls (Clear Skies on and off, a look,
    /// taking the copy off the list and back), prints what each showed and quits. Settings are put back afterwards.
    /// For a test data folder (SLATECOMPANION_DATA) only.
    /// </summary>
    async Task PlayCheck()
    {
        int ai = Array.IndexOf(Program.Args, "--play-check");
        var shots = ai + 1 < Program.Args.Length && !Program.Args[ai + 1].StartsWith("--", StringComparison.Ordinal) ? Program.Args[ai + 1] : null;
        if (shots != null) Directory.CreateDirectory(shots);
        void Shot(string name)
        {
            if (shots == null) return;
            using var rtb = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)Bounds.Width, (int)Bounds.Height));
            rtb.Render(this);
            rtb.Save(Path.Combine(shots, Look.Game + "-" + name + ".png"));
        }
        await Task.Delay(2500);
        setup.IsVisible = false;
        var hooks = Look.Current.Play;
        int fails = 0;
        void Report(string what, bool ok) { if (!ok) fails++; var t = $"play-check: {(ok ? "ok  " : "FAIL")} {what}"; Console.WriteLine(t); Log.Info(t); }
        IEnumerable<Control> All() => (views.GetValueOrDefault("launch") as Control ?? this).GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible);
        bool Shows(string text) => All().OfType<TextBlock>().Any(t => t.Text == text);
        Button? Btn(string text) => All().OfType<Button>().FirstOrDefault(b => b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text) || b.Content as string == text);
        void Press(string text) { var b = Btn(text); Report($"button \"{text}\" there", b != null); b?.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); }
        async Task Reopen() { Go("home"); await Task.Delay(400); Go("launch"); await Task.Delay(1500); }

        if (hooks.Own != null)
        {
            await hooks.Own(new UI.PlayCheckKit(Report, Shows, Btn, Press, Reopen, Shot, All));
            Console.WriteLine($"play-check: {(fails == 0 ? "all passed" : fails + " failed")}");
            if (fails > 0) Program.CheckFailed = true;
            Close();
            return;
        }
        var (beforeCs, beforePreset, chosen) = hooks.Get();
        await Reopen();
        Shot("play");
        Report("title shows " + hooks.Title, Shows(hooks.Title));
        Report("Play button", Btn("Play") != null);
        Report("copies list", Shows(hooks.Copies));
        Report("chosen copy marked", Shows("Play starts this one"));
        foreach (var b in new[] { "Open folder", "Its log", "Rename", "Remove from list", "Add a copy you have…", "Mods & GameBanana", "Open Clear Skies", "Choose…" }) Report($"button \"{b}\" there", Btn(b) != null);
        Report("Clear Skies version line", All().OfType<TextBlock>().Any(t => t.Text?.StartsWith("Clear Skies ", StringComparison.Ordinal) == true));

        // Clear Skies on: the tag shows on the Play card
        var sw = All().OfType<ToggleSwitch>().FirstOrDefault();
        Report("Play with Clear Skies switch", sw != null);
        if (sw != null)
        {
            sw.IsChecked = true; await Task.Delay(300);
            Report("Clear Skies on shows the tag", Shows("With Clear Skies"));
            Shot("play-clearskies");
            sw.IsChecked = false; await Task.Delay(300);
            Report("Clear Skies off hides it", !Shows("With Clear Skies"));
        }
        // a look is kept
        var combo = All().OfType<ComboBox>().FirstOrDefault();
        Report("Look list", combo != null && combo.ItemCount >= 20);
        if (combo != null)
        {
            combo.SelectedIndex = 3; await Reopen();
            var again = All().OfType<ComboBox>().FirstOrDefault();
            Report("the look picked is kept", again?.SelectedIndex == 3);
        }
        // off the list and back
        // the row of the copy Play starts: its path, and its own Remove button (other copies may be listed above it)
        static bool IsRemove(Button x) => x.Content as string == "Remove from list" || x.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Remove from list");
        var row = All().OfType<TextBlock>().FirstOrDefault(t => t.Text == "Play starts this one")?.GetVisualAncestors().OfType<Border>()
            .FirstOrDefault(r => r.GetVisualDescendants().OfType<Button>().Any(IsRemove));
        var shown = row?.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Classes.Contains("mono"))?.Text;
        Report("the copy in use is listed with its folder", shown != null);
        var remove = row?.GetVisualDescendants().OfType<Button>().FirstOrDefault(IsRemove);
        Report("its Remove from list button", remove != null);
        remove?.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(600);
        // (another copy found on the computer may then be the one Play starts)
        Report("removed: off the list", shown != null && !Shows(shown));
        hooks.Restore(chosen);
        await Reopen();
        Report("back on the list", Shows("Play starts this one"));
        if (Look.Game == "totk") await TotkRestoreCheck(Report, Shot);
        if (Look.Game == "botw") await BotwSavedCheck(Report, Shot);

        hooks.SetCs(beforeCs, beforePreset);
        Console.WriteLine($"play-check: {(fails == 0 ? "all passed" : fails + " failed")}");
            if (fails > 0) Program.CheckFailed = true;
        Close();
    }

    /// <summary>Breath of the Wild's Save files: a save made by the game while the screen is open shows its new date.</summary>
    async Task BotwSavedCheck(Action<string, bool> report, Action<string> shot)
    {
        Go("saves");
        await Task.Delay(1000);
        var file = App.Progress.Settings.GameProgram is { } g ? SlateCompanion.Launcher.FindInstalls(App.Progress.Settings).Where(i => i.Exe == g).SelectMany(SaveManager.Targets).SelectMany(SaveManager.Slots).Select(s => Path.Combine(s.Dir, "game_data.sav")).FirstOrDefault() : null;
        if (file == null) { report("saves: a slot is there", false); return; }
        bool Dated(DateTime t) => this.GetVisualDescendants().OfType<TextBlock>().Any(x => x.IsEffectivelyVisible && x.Text?.StartsWith($"Saved {t:g}", StringComparison.Ordinal) == true);
        var when = new DateTime(2020, 2, 3, 4, 5, 0);
        bool before = Dated(when);
        File.SetLastWriteTime(file, when);
        for (int i = 0; i < 40 && !Dated(when); i++) await Task.Delay(200);
        report("saves: a save made while the screen is open shows its date", !before && Dated(when));
        shot("saves");
        var saves = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(file)!)!)!;
        await UI.LongListCheck.Run(saves + "-backups", stamp => SafeFiles.Copy(saves, Path.Combine(saves + "-backups", "save-" + stamp)),
            async () => { File.SetLastWriteTime(file, when = when.AddDays(1)); for (int i = 0; i < 40 && !Dated(when); i++) await Task.Delay(200); }, report);
    }

    /// <summary>TOTK's Save files: Restore asks first, naming both profiles, and Cancel changes nothing.</summary>
    async Task TotkRestoreCheck(Action<string, bool> report, Action<string> shot)
    {
        if (App.Totk.Slot is not { } slot) { report("Restore asks: a save slot is there", false); return; }
        var backup = UI.TotkViews.TotkGame.Backup(slot.Folder, "by-hand");
        Go("saves");
        await Task.Delay(1000);
        static Button? Find(Window w, string text) => w.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsEffectivelyVisible && (b.Content as string == text || b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text)));
        int before = UI.TotkViews.TotkGame.Backups().Count;
        Find(this, "Restore")?.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(600);
        var asks = OwnedWindows.FirstOrDefault(w => Find(w, "Back up and restore") != null);
        var words = asks == null ? "" : string.Join(" ", asks.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
        var place = Ui.ShortPath(Path.GetDirectoryName(slot.Folder)!);
        report("Restore asks first, and names the profile it's from and the one it goes into", words.Contains($"from {place}.") && words.Contains($"of {place}, which has a save"));
        shot("restore-question");
        if (asks != null && Program.Args.Contains("--hold")) await Task.Delay(8000);  // (time for a picture of the whole screen)
        asks?.Close();
        await Task.Delay(400);
        report("Cancel: nothing changed", asks != null && UI.TotkViews.TotkGame.Backups().Count == before && SafeFiles.Difference(slot.Folder, backup) == null);

        // a change that can't be made: the reason stays in a window until it's closed
        var left = slot.Folder + SafeFiles.Old;
        Directory.CreateDirectory(left);
        File.WriteAllText(Path.Combine(left, "progress.sav"), "older");
        SafeFiles.Stuck = (from, _) => from.EndsWith(SafeFiles.Old, StringComparison.Ordinal);
        Find(this, "Restore")?.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(600);
        asks = OwnedWindows.FirstOrDefault(w => Find(w, "Back up and restore") != null);
        if (asks != null) Find(asks, "Back up and restore")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(1500);
        var error = OwnedWindows.OfType<ErrorWindow>().FirstOrDefault();
        words = error == null ? "" : string.Join(" ", error.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
        report("a change that can't be made: the reason in a window, nothing changed", words.Contains("It is backed up, but it can't be moved or deleted") && words.Contains(Log.Shown(left)) && SafeFiles.Difference(slot.Folder, backup) == null);
        var user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (left.StartsWith(user + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) report("its path without the user folder", error != null && !words.Contains(user, StringComparison.OrdinalIgnoreCase));
        if (error != null && Program.Args.Contains("--hold")) await Task.Delay(8000);
        error?.Close();
        SafeFiles.Stuck = null;
        SafeFiles.TryRemove(left);
        await Task.Delay(400);
        report("the leftover's backup is listed as what it is", this.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Left from an earlier change"));
        shot("leftover-listed");
        await UI.LongListCheck.Run(UI.TotkViews.TotkGame.BackupRoot, stamp => SafeFiles.Copy(slot.Folder, Path.Combine(UI.TotkViews.TotkGame.BackupRoot, stamp + "-by-hand", "0000000000000001", "slot_00")),
            () => UI.LongListCheck.Drawn(h => App.Totk.Changed += h, h => App.Totk.Changed -= h, () => _ = App.Totk.RefreshAsync()), report);
    }

    /// <summary>
    /// --web-check &lt;folder&gt;: opens the Zelda Dungeon tab (Chromium), saves a picture of it once the page has had time
    /// to draw (SLATE_WEB_WAIT seconds, 20 by default) and one with the search open over it, leaves the tab, waits for
    /// the page to be closed (SLATE_ZD_UNLOAD_SECONDS), prints what happened and quits. For checking Chromium on each system.
    /// </summary>
    async Task WebCheck(string folder)
    {
        Directory.CreateDirectory(folder);
        await Task.Delay(2500);
        setup.IsVisible = false;  // (the tab needs no game files: checked on machines that have none)
        Go("zeldadungeon");
        await Task.Delay(TimeSpan.FromSeconds(int.TryParse(Environment.GetEnvironmentVariable("SLATE_WEB_WAIT"), out var w) && w > 0 ? w : 20));
        Shot("zeldadungeon.png");
        // Back and Forward: a second page, then back to the first
        if (views.GetValueOrDefault("zeldadungeon") is ZeldaDungeonView zd)
        {
            var first = zd.TestState.address;
            Go("zeldadungeon", "https://www.zeldadungeon.net/wiki/Link");
            await Task.Delay(8000);
            var mid = zd.TestState;
            zd.TestBack();
            await Task.Delay(8000);
            var after = zd.TestState;
            Report($"first {first}; second {mid.address} (back {(mid.back ? "on" : "off")}); after Back {after.address} (forward {(after.forward ? "on" : "off")})");
            Report(mid.back && after.address == first && after.forward ? "back works" : "back broken");
            // a page whose only history entry is the website's check address (as after "Verify you are human")
            Go("zeldadungeon", "https://www.zeldadungeon.net/wiki/Main_Page?__cf_chl_tk=test");
            await Task.Delay(8000);
            Go("zeldadungeon", "https://www.zeldadungeon.net/wiki/Zelda");
            await Task.Delay(8000);
            zd.TestBack();
            await Task.Delay(8000);
            var clean = zd.TestState.address;
            Report($"after Back past a check address: {clean}");
            Report(clean == "https://www.zeldadungeon.net/wiki/Main_Page" ? "back past the check works" : "back past the check broken");
        }
        search.Open();
        await Task.Delay(800);
        Shot("zeldadungeon-search.png");
        search.Close();
        Go("home");
        await Task.Delay(TimeSpan.FromSeconds((int.TryParse(Environment.GetEnvironmentVariable("SLATE_ZD_UNLOAD_SECONDS"), out var u) && u > 0 ? u : 30) + 3));
        Report($"chromium {(Chromium.Present ? "present" : "missing")}, page opened {ZeldaDungeonView.Loads}, closed {ZeldaDungeonView.Unloads}");
        if (!Chromium.Present || ZeldaDungeonView.Loads == 0) Program.CheckFailed = true;
        Close();

        void Shot(string name)
        {
            using var rtb = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)Bounds.Width, (int)Bounds.Height));
            rtb.Render(this);
            rtb.Save(Path.Combine(folder, name));
        }
        static void Report(string text)
        {
            Console.WriteLine("web-check: " + text); Log.Info("web-check: " + text);
            if (text.EndsWith(" broken", StringComparison.Ordinal)) Program.CheckFailed = true;
        }
    }

    /// <summary>--screenshots &lt;folder&gt;: opens every screen in turn, saves a picture of each, then quits (for checking the UI).</summary>
    async Task Screenshots(string folder)
    {
        Directory.CreateDirectory(folder);
        await Task.Delay(2500);  // the save is read and the window laid out
        if (setup.IsVisible)
        {
            // a profile without game files: the first-start screen is all there is to capture
            var size0 = new PixelSize((int)Bounds.Width, (int)Bounds.Height);
            using var rtb0 = new Avalonia.Media.Imaging.RenderTargetBitmap(size0);
            rtb0.Render(this);
            rtb0.Save(Path.Combine(folder, "welcome.png"));
            Close();
            return;
        }
        // each screen with something picked, so the details (and any game pictures) show
        var samples = Look.Current.Samples();
        foreach (var id in Nav.Select(n => n.id).Where(id => id != "zeldadungeon").Append("settings"))  // (not a website)
        {
            Go(id, samples.GetValueOrDefault(id));
            await Task.Delay(id == "map" ? 3500 : 900);
            var size = new PixelSize((int)Bounds.Width, (int)Bounds.Height);
            using var rtb = new Avalonia.Media.Imaging.RenderTargetBitmap(size);
            rtb.Render(this);
            rtb.Save(Path.Combine(folder, id + ".png"));
            if (id == "map")
            {
                // two more captures with a quest and a boss pin focused, so both detail panels show up in the PNGs;
                // the TOTK look has no such pins, so GetValueOrDefault skips them there
                foreach (var (file, focus) in new[] { ("map-quest", samples.GetValueOrDefault("mapQuest")), ("map-boss", samples.GetValueOrDefault("mapBoss")) })
                {
                    if (focus == null) continue;
                    Go("map", focus);
                    await Task.Delay(900);
                    using var focusShot = new Avalonia.Media.Imaging.RenderTargetBitmap(size);
                    focusShot.Render(this);
                    focusShot.Save(Path.Combine(folder, file + ".png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
                }
            }
            if (id == "map" && this.GetVisualDescendants().OfType<MapCanvas>().FirstOrDefault() is { } mc)
            {
                // the map zoomed out and at a middle zoom too: how the icons read before zooming in
                foreach (var (name, z) in new[] { ("map-zoom3", 3.0), ("map-zoom4", 4.5) })
                {
                    mc.ZoomBy(z - mc.Zoom);
                    await Task.Delay(2500);
                    using var zb = new Avalonia.Media.Imaging.RenderTargetBitmap(size);
                    zb.Render(this);
                    zb.Save(Path.Combine(folder, name + ".png"));
                }
            }
            if (id == "map" && this.GetVisualDescendants().OfType<SlateCompanion.UI.LongshotViews.LsMap>().FirstOrDefault() is { } lm)
            {
                // Ocarina of Time: the overview and a dungeon floor; with SLATE_MAP_ALL=1 every map and floor
                var all = Environment.GetEnvironmentVariable("SLATE_MAP_ALL") == "1";
                var shots = new List<(string? sheet, string? floor)> { (null, null), ("forest-temple", "1F") };
                if (all) shots.AddRange(SlateCompanion.Longshot.OotMaps.Default.Sheets.SelectMany(s => s.Floors.Select(f => ((string?)s.Id, (string?)f.Id))));
                // SLATE_MAP_SHOTS=sheet/floor,sheet/floor...: just those
                if (Environment.GetEnvironmentVariable("SLATE_MAP_SHOTS") is { Length: > 0 } pick)
                    shots = pick.Split(',').Select(x => x.Split('/')).Select(x => ((string?)(x[0].Length == 0 ? null : x[0]), (string?)(x.Length > 1 ? x[1] : null))).ToList();
                foreach (var (sh, fl) in shots)
                {
                    lm.Open(sh, fl);
                    await Task.Delay(500);
                    using var zb = new Avalonia.Media.Imaging.RenderTargetBitmap(size);
                    zb.Render(this);
                    zb.Save(Path.Combine(folder, sh == null ? "map-overview.png" : $"map-{sh}-{fl}.png"));
                    if (all && sh != null) File.AppendAllText(Path.Combine(folder, "map-rough.txt"), $"{sh}/{fl}: {string.Join(", ", lm.RoughKeys)}\n");
                }
                lm.Open("kokiri-forest");
            }
        }
        if (Environment.GetEnvironmentVariable("SLATE_TEST_ERROR") == "1")
        {
            // the UI's error handler: a mistake in a screen's code becomes a crash report and the error window
            Dispatcher.UIThread.Post(() => throw new InvalidOperationException("Test error from --screenshots (SLATE_TEST_ERROR=1)"));
            await Task.Delay(1500);
            if (ErrorWindow.Last is { } w)
            {
                using var er = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)w.Bounds.Width, (int)w.Bounds.Height));
                er.Render(w);
                er.Save(Path.Combine(folder, "error.png"));
                w.Close();
            }
        }
        Close();
    }

    /// <summary>
    /// Once at start (installed copies, unless turned off in Settings): one request to GitHub. A newer version shows a
    /// bar with Update and restart; nothing is downloaded until it's pressed.
    /// </summary>
    async Task CheckForUpdate()
    {
        var s = App.Progress.Settings;
        if (!s.CheckUpdatesOnStart || Program.Demo || Program.Args.Contains("--screenshots") || !Updater.Installed) return;
        try
        {
            var v = await Updater.CheckAsync();
            Log.Info(v == null ? "Update check: this is the newest version" : $"Update check: {v} is available");
            if (v == null || v == s.SkippedVersion) return;
            var status = Ui.Text(L10n.Chinese ? $"Slate Companion {v} 已发布（当前版本 {Updater.Version}）。" : $"Slate Companion {v} is available (you have {Updater.Version}).", "small");
            Button? now = null;
            now = Ui.Button("Update and restart", async () =>
            {
                now!.IsEnabled = false;
                try { await Updater.DownloadAndRestartAsync(p => Dispatcher.UIThread.Post(() => status.Text = L10n.Chinese ? $"正在下载 Slate Companion {v}… {p}%" : $"Downloading Slate Companion {v}… {p}%")); }
                catch (Exception e) { now.IsEnabled = true; ErrorWindow.Show(L10n.T("Update failed"), L10n.Chinese ? $"无法安装 Slate Companion {v}，当前版本仍可正常使用。" : $"Slate Companion {v} couldn't be installed. Your current version still works.", e); }
            }, "primary small");
            var later = Ui.Button("Later", () => updateBar.IsVisible = false, "ghost small");
            var skip = Ui.Button("Skip this version", () => { App.Progress.SaveSettings(x => x.SkippedVersion = v); updateBar.IsVisible = false; }, "ghost small");
            var notes = Ui.Button("What's new", () => ErrorWindow.OpenPath($"{Updater.Repo}/releases/tag/v{v}"), "ghost small");
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            g.Children.Add(Ui.Row(10, Ui.Glyph("settings", 16), status));
            var right = Ui.Row(8, notes, skip, later, now); Grid.SetColumn(right, 1); g.Children.Add(right);
            updateBar.Child = g;
            updateBar.IsVisible = true;
        }
        catch (Exception e) { Log.Warn("Update check failed: " + e.Message); }
    }

    bool paused;
    readonly DispatcherTimer pillTimer = new() { Interval = TimeSpan.FromSeconds(30) };  // "saved 5 min ago" ages

    /// <summary>The screen stops its work (it's minimized or in the background).</summary>
    void Pause()
    {
        if (Program.Args.Contains("--screenshots")) return;
        // (also when already paused: losing the focus usually comes just before the minimize)
        paused = true;
        pillTimer.Stop();
        // minimized: the screen also lets go of memory it can get back quickly (the map's tiles); just in the
        // background (the game has the focus), it keeps it, so coming back shows the map at once
        current?.Hide(leaving: WindowState == WindowState.Minimized);
    }

    /// <summary>Back in front: the screen picks up again and shows what changed meanwhile.</summary>
    void Resume()
    {
        if (!paused || WindowState == WindowState.Minimized) return;
        paused = false;
        current?.Resume();
        pillTimer.Start();
        RenderPill();
    }

    public bool Paused => paused;

    /// <summary>The Play screen (Savage Wind launcher) is optional: its rune shows only when it's on.</summary>
    public void ShowLauncher(bool on)
    {
        if (runes.TryGetValue("launch", out var r)) r.IsVisible = on;
        if (!on && currentId == "launch") Go("home");
    }

    static string? ArgView()
    {
        int i = Array.IndexOf(Program.Args, "--view");
        return i >= 0 && i + 1 < Program.Args.Length ? Program.Args[i + 1] : null;
    }

    Button Rune(string id, string label)
    {
        var b = new Button { Content = Ui.Glyph(id) };
        b.Classes.Add("rune");
        ToolTip.SetTip(b, L10n.T(label));
        ToolTip.SetPlacement(b, PlacementMode.Right);
        b.Click += (_, _) => Go(id);
        runes[id] = b;
        return b;
    }

    public void Go(string id, object? arg = null)
    {
        if (id is "stats" or "inventory") id = "home";  // (the stats are on the Adventure log now; the Inventory is gone)
        current?.Hide(leaving: true);
        if (!views.TryGetValue(id, out var v))
        {
            v = Look.Current.Make(id);
            views[id] = v;
        }
        foreach (var (k, b) in runes) b.Classes.Set("active", k == id);
        current = v;
        currentId = id;
        host.Content = v;
        v.Show(arg, paused);
        Look.Current.SetLastView(id);
    }

    void OnProgress() { if (!paused) RenderPill(); }

    /// <summary>The window is being replaced (the other game was picked): it stops listening and lets its screen go.</summary>
    public void Detach()
    {
        Look.Current.Unsubscribe(OnProgress);
        pillTimer.Stop();
        current?.Hide(leaving: true);
        current = null;
        detached = true;
    }
    bool detached;

    /// <summary>The game switch of the top bar: Breath of the Wild (Savage Wind) or Tears of the Kingdom (TOTK PC).</summary>
    Control GameSwitch()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 0, VerticalAlignment = VerticalAlignment.Center };
        foreach (var def in UI.Games.All)
        {
            var g = def.Id;
            bool on = g == Look.Game, set = App.Games.Contains(g);
            bool first = def == UI.Games.All[0], last = def == UI.Games.All[^1];
            var b = new Button { Content = Ui.Text(def.Short, "small"), Padding = new Thickness(14, 5), CornerRadius = new CornerRadius(first ? 15 : 0, last ? 15 : 0, last ? 15 : 0, first ? 15 : 0) };
            b.Classes.Add("chip");
            b.Classes.Set("on", on);
            b.BorderThickness = new Thickness(1);
            ToolTip.SetTip(b, L10n.Chinese ? $"{L10n.T(def.Name)}（{def.Port}）{(set ? "" : " — 尚未配置：点击打开配置向导")}" : def.Name + $" ({def.Port})" + (set ? "" : " — not set up yet: opens its setup"));
            b.Click += (_, _) =>
            {
                if (on) return;
                if (!set) App.Progress.SaveSettings(s => s.Games = [.. App.Games.Append(g).Distinct()]);
                App.SwitchGame(g);
            };
            row.Children.Add(b);
        }
        return row;
    }

    void RenderPill()
    {
        if (detached) return;
        var (text, dot, stamp) = Look.Current.Status();
        syncText.Text = text;
        syncDot.Fill = Ui.Brush(dot);
        if (stamp == null) return;
        if (lastStamp != null && lastStamp != stamp) Toast(L10n.T("Save updated — progress refreshed"));
        lastStamp = stamp;
    }

    public void Toast(string text)
    {
        toastText.Text = L10n.T(text);
        toast.IsVisible = true;
        toastTimer?.Stop();
        toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.2) };
        toastTimer.Tick += (_, _) => { toast.IsVisible = false; toastTimer?.Stop(); };
        toastTimer.Start();
    }

    async void OnDrop(DragEventArgs e)
    {
        if (e.Handled || e.DataTransfer.TryGetValue(Drag.Item) != null) return;  // (the app's own drags: an item or ingredient let go elsewhere)
        var items = e.DataTransfer.TryGetFiles();
        var path = items?.Select(i => i.TryGetLocalPath()).FirstOrDefault(p => p != null);
        if (path == null) { Toast("Drop a save folder, a game_data.sav or a .zip."); return; }
        try
        {
            string folder = await Task.Run(() => AddSave(path));
            App.Progress.SaveSettings(s => { s.SelectedSource = "custom:" + folder; s.SelectedSlot = null; });
            await App.Progress.RefreshAsync();
            Toast(path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? "Save copied in from the zip" : "Save linked — it updates as you play");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Toast("Could not read that: " + ex.Message);
        }
    }

    /// <summary>A dropped or picked path: zip → copied in; folder or .sav → linked where it is (read only).</summary>
    public static string AddSave(string path)
    {
        string folder;
        if (File.Exists(path) && path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) folder = Importer.FromZip(App.Store.Folder, path);
        else
        {
            var dir = File.Exists(path) ? Path.GetDirectoryName(path)! : path;
            if (SaveLocator.LooksLikeSavageWind(dir))
            {
                App.Progress.SaveSettings(s => { if (!s.SavageWindFolders.Contains(dir, StringComparer.OrdinalIgnoreCase)) s.SavageWindFolders.Add(dir); });
                return SaveLocator.FindProfileFolder(SaveManager.DefaultSaveDir(dir)) ?? throw new InvalidDataException("That Savage Wind folder has no saves yet.");
            }
            folder = SaveLocator.FindProfileFolder(dir) ?? (Path.GetDirectoryName(dir) is string up && SaveLocator.HasSlots(up) ? up : null)
                     ?? throw new InvalidDataException("No Breath of the Wild save (game_data.sav) was found there.");
        }
        App.Progress.SaveSettings(s => { if (!s.CustomFolders.Contains(folder, StringComparer.OrdinalIgnoreCase)) s.CustomFolders.Add(folder); });
        return folder;
    }
}

/// <summary>The slate's surface: a faint hex lattice and a cold glow, drawn once per size.</summary>
public sealed class HexBackground : Control
{
    public static int Renders;
    public override void Render(DrawingContext ctx)
    {
        Renders++;
        var b = Bounds;
        if (Look.Current.Background is { } draw) { draw(ctx, b); return; }
        ctx.FillRectangle(new SolidColorBrush(Look.Parse("#071116")), new Rect(b.Size));
        var glow = new RadialGradientBrush
        {
            Center = new RelativePoint(0.5, -0.2, RelativeUnit.Relative), GradientOrigin = new RelativePoint(0.5, -0.2, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(0.7, RelativeUnit.Relative), RadiusY = new RelativeScalar(0.7, RelativeUnit.Relative),
            GradientStops = { new(Look.Parse("#1F39C6FF"), 0), new(Look.Parse("#0039C6FF"), 1) },
        };
        ctx.FillRectangle(glow, new Rect(b.Size));
        var pen = new Pen(new SolidColorBrush(Look.Parse("#0D39C6FF")), 1);
        const double w = 56, h = 98;
        for (double y = -h; y < b.Height + h; y += h)
            for (double x = 0; x < b.Width + w; x += w)
            {
                var g = new StreamGeometry();
                using (var c = g.Open())
                {
                    c.BeginFigure(new Point(x + 28, y), false);
                    c.LineTo(new Point(x + 56, y + 16)); c.LineTo(new Point(x + 56, y + 48)); c.LineTo(new Point(x + 28, y + 64));
                    c.LineTo(new Point(x, y + 48)); c.LineTo(new Point(x, y + 16)); c.LineTo(new Point(x + 28, y));
                    c.BeginFigure(new Point(x + 28, y + 64), false); c.LineTo(new Point(x + 28, y + 98));
                }
                ctx.DrawGeometry(null, pen, g);
            }
    }

    /// <summary>
    /// Tears of the Kingdom: dark carved stone with a faint teal glow from above and rings of an original Zonai-like
    /// motif (concentric circles, spokes and small squares), not taken from the game.
    /// </summary>
    public static void Zonai(DrawingContext ctx, Rect b)
    {
        ctx.FillRectangle(new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new(Color.Parse("#121510"), 0), new(Color.Parse("#0B0D0A"), 1) },
        }, new Rect(b.Size));
        var glow = new RadialGradientBrush
        {
            Center = new RelativePoint(0.5, -0.25, RelativeUnit.Relative), GradientOrigin = new RelativePoint(0.5, -0.25, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(0.75, RelativeUnit.Relative), RadiusY = new RelativeScalar(0.75, RelativeUnit.Relative),
            GradientStops = { new(Color.Parse("#2236E0B0"), 0), new(Color.Parse("#0036E0B0"), 1) },
        };
        ctx.FillRectangle(glow, new Rect(b.Size));
        var line = new Pen(new SolidColorBrush(Color.Parse("#0E36E0B0")), 1);
        var gold = new Pen(new SolidColorBrush(Color.Parse("#12E0B040")), 1);
        const double step = 150;
        for (double cy = 0; cy < b.Height + step; cy += step)
            for (double cx = ((int)(cy / step) % 2) * step / 2; cx < b.Width + step; cx += step)
            {
                var c = new Point(cx, cy);
                ctx.DrawEllipse(null, line, c, 46, 46);
                ctx.DrawEllipse(null, line, c, 30, 30);
                ctx.DrawEllipse(null, gold, c, 8, 8);
                for (int k = 0; k < 8; k++)
                {
                    double a = k * Math.PI / 4;
                    ctx.DrawLine(line, new Point(cx + Math.Cos(a) * 30, cy + Math.Sin(a) * 30), new Point(cx + Math.Cos(a) * 46, cy + Math.Sin(a) * 46));
                }
                ctx.DrawRectangle(null, gold, new Rect(cx + step / 2 - 4, cy - 4, 8, 8));
            }
    }
}
