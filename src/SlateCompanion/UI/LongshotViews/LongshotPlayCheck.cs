using Avalonia.Controls;
using Avalonia.VisualTree;
using SlateCompanion.Longshot;

namespace SlateCompanion.UI.LongshotViews;

/// <summary>
/// --play-check for Longshot, on the stand-in made by --longshot-fake (a script, not the game): Play's controls, each
/// exit code Longshot explains (120, 121, 123) shown in plain words, a clean start, the command line it was given,
/// "running" while the profile's lock is held, the graphics rows, and the copy taken off the list and back.
/// </summary>
public static class LongshotPlayCheck
{
    public static async Task Run(PlayCheckKit k)
    {
        var p = App.Longshot;
        var install = p.Install;
        k.Report("a Longshot install is set (run --longshot-fake first)", install != null);
        if (install == null) return;
        var fake = File.Exists(Path.Combine(install, "exitcode"));
        k.Report("it is the stand-in, not the game", fake);
        if (!fake) return;
        string? chosen = p.Settings.InstallFolder;

        await k.Reopen();
        k.Shot("play");
        k.Report("title shows OCARINA OF TIME", k.Shows("OCARINA OF TIME"));
        k.Report("Play button", k.Btn("Play") != null);
        k.Report("copies list", k.Shows("YOUR COPIES OF LONGSHOT"));
        k.Report("chosen copy marked", k.Shows("Play starts this one"));
        foreach (var b in new[] { "Open folder", "Its logs", "Profile folder", "Rename", "Remove from list", "Add a copy you have…" }) k.Report($"button \"{b}\" there", k.Btn(b) != null);
        k.Report("Clear Skies note for Longshot", k.All().OfType<TextBlock>().Any(t => t.Text?.StartsWith("Longshot doesn't need Clear Skies", StringComparison.Ordinal) == true));
        await Task.Delay(1500);
        k.Report("graphics rows from Longshot", k.Shows("HDR paper white (nits)") && k.Shows("203  (default)"));
        k.Report("graphics rows from the file", k.Shows("Look (ReShade preset)") && k.Shows("system/reshade-presets:clarity-base"));

        var args = Path.Combine(install, "args.txt");
        foreach (var code in new[] { 120, 121, 123, 0 })
        {
            File.WriteAllText(Path.Combine(install, "exitcode"), code.ToString());
            if (File.Exists(args)) File.Delete(args);
            k.Press("Play");
            for (int i = 0; i < 40 && LsPlay.LastExit != code; i++) await Task.Delay(200);
            await Task.Delay(400);
            k.Report($"exit {code} seen", LsPlay.LastExit == code);
            if (code != 0)
            {
                k.Report($"exit {code} explained in plain words", k.Shows(LongshotInstall.ExitMessage(code, install)!));
                k.Shot($"exit-{code}");
            }
            else k.Report("exit 0: no message", new[] { 120, 121, 123 }.All(c => !k.Shows(LongshotInstall.ExitMessage(c, install)!)));
            // the first call is Play's; the Play screen reads the graphics rows again (mod settings) once the game has closed
            var line = File.Exists(args) ? File.ReadLines(args).FirstOrDefault()?.Trim().Replace("\"", "") ?? "" : "";  // (Windows' script writes a path with spaces in quotes)
            k.Report($"exit {code}: started with --profile <profile>" + (line == "--profile " + p.Profile ? "" : $" (it got \"{line}\", wanted \"--profile {p.Profile}\")"), line == "--profile " + p.Profile);
        }

        // the game holds the profile: Play says it's running and can't be pressed
        using (new FileStream(Path.Combine(p.Profile, ".longshot.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            await k.Reopen();
            k.Report("running: shown", k.Shows("Running now"));
            var play = k.All().OfType<Button>().FirstOrDefault(b => b.Classes.Contains("play"));
            k.Report("running: Play can't be pressed", play != null && !play.IsEnabled);
            k.Shot("running");
        }
        await k.Reopen();
        k.Report("closed: Play again", k.All().OfType<Button>().FirstOrDefault(b => b.Classes.Contains("play"))?.IsEnabled == true);

        // off the list and back
        var row = k.All().OfType<TextBlock>().FirstOrDefault(t => t.Text == "Play starts this one")?.GetVisualAncestors().OfType<Border>()
            .FirstOrDefault(r => r.GetVisualDescendants().OfType<Button>().Any(x => x.Content as string == "Remove from list" || x.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Remove from list")));
        var remove = row?.GetVisualDescendants().OfType<Button>().FirstOrDefault(x => x.Content as string == "Remove from list" || x.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Remove from list"));
        k.Report("its Remove from list button", remove != null);
        remove?.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(600);
        k.Report("removed: off the list", !k.Shows("Play starts this one"));
        p.SaveSettings(x => { x.HiddenInstalls.Clear(); x.InstallFolder = chosen; });
        await k.Reopen();
        k.Report("back on the list", k.Shows("Play starts this one"));
        File.WriteAllText(Path.Combine(install, "exitcode"), "0");

        await ProfileChanged(k);
        await Map(k);
    }

    /// <summary>
    /// The profile the game is played with changes (in its launcher) while a screen of Slate Companion is open: nothing is
    /// restored, copied or started for the profile the screen didn't show. And one that can't be told is asked for.
    /// </summary>
    static async Task ProfileChanged(PlayCheckKit k)
    {
        var p = App.Longshot;
        var install = p.Install!;
        var top = Path.Combine(p.Folder, "profile check");
        var (a, b) = (Path.Combine(top, "first"), Path.Combine(top, "second"));
        const string account = "00000000000000000000000000000a01";
        string Slot(string profile, string slot = "slot_00") => Path.Combine(LongshotInstall.SaveRoot(profile, install), account, slot);
        void Save(string profile, string text)
        {
            Directory.CreateDirectory(Slot(profile));
            File.WriteAllText(Path.Combine(profile, "profile.json"), "{}");
            File.WriteAllText(Path.Combine(Slot(profile), "progress.sav"), text);
        }
        string Text(string profile, string slot = "slot_00") => Path.Combine(Slot(profile, slot), "progress.sav") is var f && File.Exists(f) ? File.ReadAllText(f) : "(none)";
        if (Directory.Exists(top)) Directory.Delete(top, true);
        Save(a, "first"); Save(b, "second");
        LongshotSaves.Backup(p.BackupRoot, Slot(b), "manual");
        // what the launcher plays with: in Recomp Launcher's manifest, or the Longshot Launcher's settings
        var picked = p.PickedProfile;
        var manifest = Path.Combine(install, "recomplauncher.json");
        bool ours = File.Exists(manifest);
        var was = ours ? File.ReadAllText(manifest) : "";
        void Choose(string profile)
        {
            if (ours) File.WriteAllText(manifest, System.Text.Json.JsonSerializer.Serialize(new { format = 1, name = "Longshot", start = new { args = new[] { "--profile", profile } } }));
            else p.PickProfile(profile);
        }
        IEnumerable<T> In<T>(Window w) where T : Control => w.GetVisualDescendants().OfType<T>().Where(c => c.IsEffectivelyVisible);
        Button? Btn(Window w, string text) => In<Button>(w).FirstOrDefault(x => x.Content as string == text || x.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text));
        void Click(Window w, string text) { var x = Btn(w, text); k.Report($"profile check: button \"{text}\" there", x != null); x?.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); }
        string Words(Window w) => string.Join("\n", In<TextBlock>(w).Select(t => t.Text));
        async Task Saves() { App.Main.Go("home"); await Task.Delay(300); App.Main.Go("saves"); await Task.Delay(700); }
        void CloseAll() { foreach (var w in App.Main.OwnedWindows.ToList()) w.Close(); UI.ErrorWindow.Last?.Close(); }
        try
        {
            if (ours) p.PickProfile(null);
            Choose(a);
            await Saves();
            // Longshot starts and closes while the screen stays open, also with a question on it
            async Task<bool> Until(bool on) { for (int i = 0; i < 30; i++) { if (Btn(App.Main, "Back up")?.IsEffectivelyEnabled == on && Btn(App.Main, "Copy")?.IsEffectivelyEnabled == on && Btn(App.Main, "Restore")?.IsEffectivelyEnabled == on) return true; await Task.Delay(200); } return false; }
            Window? Open() => App.Main.OwnedWindows.FirstOrDefault(w => Btn(w, "Back up and restore") != null);
            k.Report("saves: Back up, Copy and Restore can be pressed", await Until(true));
            var drawn = Btn(App.Main, "Back up");
            await Task.Delay(5000);
            k.Report("saves: not drawn again while nothing changes", drawn != null && ReferenceEquals(drawn, Btn(App.Main, "Back up")));
            // the slots chosen for Copy and Restore stay chosen; one that can't be picked any more leaves none chosen
            ComboBox? To(string word) => In<ComboBox>(App.Main).FirstOrDefault(c => c.ItemsSource is IEnumerable<string> l && l.FirstOrDefault()?.StartsWith(word + " ") == true);
            void Pick(string word, string slot) { if (To(word) is { } c) c.SelectedItem = $"{word} {slot}"; }
            Pick("into", "Slot 4");
            Click(App.Main, "Restore");
            await Task.Delay(500);
            k.Report("saves: Restore asks about the slot chosen", To("into")?.SelectedItem as string == "into Slot 4" && App.Main.OwnedWindows.Any(w => Words(w).Contains("Slot 4")));
            CloseAll();
            Directory.CreateDirectory(Slot(a, "slot_16")); File.WriteAllText(Path.Combine(Slot(a, "slot_16"), "progress.sav"), "ninth");
            await Saves();
            Pick("to", "Slot 9");
            var ninth = To("to")?.SelectedItem as string;
            Directory.Delete(Slot(a, "slot_16"), true);
            await p.RefreshAsync();
            for (int i = 0; i < 30 && To("to")?.SelectedIndex != -1; i++) await Task.Delay(200);
            k.Report("saves: a chosen slot that's gone leaves none chosen, and Copy waits", ninth == "to Slot 9" && To("to") is { SelectedIndex: -1 } && Btn(App.Main, "Copy")?.IsEffectivelyEnabled == false);
            Pick("to", "Slot 4");
            k.Report("saves: Copy is free once one is chosen", Btn(App.Main, "Copy")?.IsEffectivelyEnabled == true);
            using (new FileStream(Path.Combine(a, ".longshot.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                k.Report("saves: locked within seconds when Longshot starts, on the open screen", await Until(false));
                k.Shot("saves-running");
            }
            k.Report("saves: free again within seconds when it closes, on the open screen", await Until(true));
            // (while a question has the focus the screen behind it waits: it looks again when it's closed)
            Click(App.Main, "Restore");
            await Task.Delay(500);
            var question = Open();
            var asked = question == null ? "" : Words(question);
            using (new FileStream(Path.Combine(a, ".longshot.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                await Task.Delay(4000);
                k.Report("saves: an open question stays as it was", question != null && ReferenceEquals(Open(), question) && Words(question) == asked);
                if (question != null) Click(question, "Back up and restore");
                await Task.Delay(700);
                k.Report("saves: and is refused when it's answered while Longshot runs", Text(a) == "first" && Text(b) == "second");
                CloseAll();
                k.Report("saves: and the screen behind it is locked", await Until(false));
            }
            k.Report("saves: free once Longshot has closed", await Until(true));
            k.Report("saves: Slot 4 is still chosen", To("to")?.SelectedItem as string == "to Slot 4");
            App.Main.WindowState = WindowState.Minimized;
            for (int i = 0; i < 20 && !App.Main.Paused; i++) await Task.Delay(100);
            bool slept = App.Main.Paused;
            App.Main.WindowState = WindowState.Normal;
            App.Main.Activate();
            for (int i = 0; i < 20 && App.Main.Paused; i++) await Task.Delay(100);
            await Task.Delay(500);
            // (a display without a window manager can't minimize, or not bring back)
            if (slept && !App.Main.Paused) k.Report("saves: also after the window was minimized", To("to")?.SelectedItem as string == "to Slot 4");
            else Console.WriteLine($"play-check: NOT CHECKED: minimizing (paused {slept}, back {!App.Main.Paused}, active {App.Main.IsActive}, {To("to")?.SelectedItem})");
            Click(App.Main, "Copy");
            await Task.Delay(700);
            k.Report("saves: and Copy goes there, and nowhere else", Text(a, "slot_03") == "first" && Text(a, "slot_01") == "(none)" && Text(a) == "first" && To("to")?.SelectedItem as string == "to Slot 4");
            Directory.Delete(Slot(a, "slot_03"), true);
            await Saves();
            if (To("to") is { } list)
            {
                list.IsDropDownOpen = true;
                using (new FileStream(Path.Combine(a, ".longshot.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                {
                    k.Report("saves: locked, also while a list is open", await Until(false));
                    await p.RefreshAsync();
                    await Task.Delay(3000);
                    k.Report("saves: an open list isn't closed", list.IsDropDownOpen && ReferenceEquals(list, To("to")));
                    list.IsDropDownOpen = false;
                }
                await Until(true);
            }
            // a slot that leads to an unplugged disk (Windows makes such links only with special rights: junctions are in the save self-test)
            if (!OperatingSystem.IsWindows())
            {
                Directory.CreateSymbolicLink(Slot(a, "slot_01"), Path.Combine(top, "unplugged"));
                await Saves();
                k.Report("saves: a slot that leads nowhere isn't called empty", In<TextBlock>(App.Main).Any(t => t.Text == "Leads to a folder that isn't there"));
                k.Shot("saves-dead-slot");
                File.Delete(Slot(a, "slot_01"));
                await Saves();
            }
            await UI.LongListCheck.Run(p.BackupRoot, stamp =>
            {
                var d = Path.Combine(p.BackupRoot, stamp + "-manual", account, "slot_00");
                Directory.CreateDirectory(d);
                File.WriteAllText(Path.Combine(d, "progress.sav"), stamp);
            }, () => UI.LongListCheck.Drawn(h => p.Changed += h, h => p.Changed -= h, () => _ = p.RefreshAsync()), k.Report);
            await Saves();
            Choose(b);
            Click(App.Main, "Restore");
            await Task.Delay(500);
            k.Report("Restore after the profile changed: stopped before the question, nothing changed", App.Main.OwnedWindows.All(w => Btn(w, "Back up and restore") == null) && Text(a) == "first" && Text(b) == "second");
            CloseAll();

            Choose(a);
            await Saves();
            Click(App.Main, "Restore");
            await Task.Delay(500);
            var asks = App.Main.OwnedWindows.FirstOrDefault(w => Btn(w, "Back up and restore") != null);
            k.Report("Restore asks, and names the profile it goes into", asks != null && Words(asks).Contains($"of {Ui.ShortPath(a)}, which has"));
            Choose(b);
            if (asks != null) Click(asks, "Back up and restore");
            await Task.Delay(700);
            k.Report("the profile changed while the question was open: nothing changed", Text(a) == "first" && Text(b) == "second");
            CloseAll();

            Choose(a);
            await Saves();
            Click(App.Main, "Restore");
            await Task.Delay(500);
            if (App.Main.OwnedWindows.FirstOrDefault(w => Btn(w, "Back up and restore") != null) is { } again) Click(again, "Back up and restore");
            await Task.Delay(700);
            k.Report("Restore: into the profile named, and no other", Text(a) == "second" && Text(b) == "second" && LongshotSaves.Backups(p.BackupRoot)[0] is { Label: "Before restore" } made && File.ReadAllText(Path.Combine(made.Folder, "progress.sav")) == "first");

            // Play
            var args = Path.Combine(install, "args.txt");
            Choose(a);
            await k.Reopen();
            await Task.Delay(1500);
            if (File.Exists(args)) File.Delete(args);
            Choose(b);
            k.Press("Play");
            await Task.Delay(1500);
            bool Started(string profile) => File.Exists(args) && File.ReadLines(args).Any(l => l.Trim().Replace("\"", "") == "--profile " + profile);
            k.Report("Play after the profile changed: not started, says so", !Started(a) && !Started(b) && k.All().OfType<TextBlock>().Any(t => t.Text?.StartsWith("The profile changed since", StringComparison.Ordinal) == true));
            k.Press("Play");
            for (int i = 0; i < 20 && !Started(b); i++) await Task.Delay(200);
            k.Report("Play again: started with the one shown now", Started(b));
            await Task.Delay(2500);

            if (ours)
            {
                p.SaveSettings(s => s.ExtraProfiles.AddRange([a, b]));
                Choose("{somewhere}/profile");
                k.Report("a profile that can't be told: no save of another one is read or shown", p.Account == null && p.Slots.Count == 0 && p.Newest == null && p.Accounts().Count == 0);
                await Task.Delay(3000);
                k.Report("and the line at the top says so by itself", Words(App.Main).Contains("No save found yet"));
                await k.Reopen();
                k.Report("a profile that can't be told: Play asks which", k.Shows("Which profile do you play with?") && k.All().OfType<Button>().All(x => !x.Classes.Contains("play")));
                k.Shot("ask-profile-play");
                await Saves();
                k.Report("and so does Save files, with no save to change", Words(App.Main).Contains("Which profile do you play with?") && Btn(App.Main, "Restore") == null);
                k.Shot("ask-profile-saves");
                Click(App.Main, "Use this one");
                await Task.Delay(800);
                k.Report("the one chosen is used", !p.ProfileUnknown && p.PickedProfile != null && !Words(App.Main).Contains("Which profile do you play with?"));
            }
        }
        finally
        {
            CloseAll();
            if (ours) File.WriteAllText(manifest, was);
            p.SaveSettings(s => s.ExtraProfiles.RemoveAll(d => d == a || d == b));
            p.PickProfile(picked);
        }
    }

    /// <summary>The map: the overview's places open their maps, exits lead on, a pin shows its entry and its tick is the checklist's.</summary>
    static async Task Map(PlayCheckKit k)
    {
        var p = App.Longshot;
        // (the kit looks inside Play; the map is another screen, so these look at the whole window)
        IEnumerable<Control> All() => App.Main.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible);
        bool Shows(string text) => All().OfType<TextBlock>().Any(t => t.Text == text);
        Button? Btn(string text) => All().OfType<Button>().FirstOrDefault(b => b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text) || b.Content as string == text);
        p.SaveSettings(s => { s.MapSheet = null; s.MapOff.Clear(); s.MapTodoOnly = false; s.MapAge = null; });
        App.Main.Go("map");
        await Task.Delay(1200);
        var map = All().OfType<LsMap>().FirstOrDefault();
        k.Report("map: opens on Hyrule's overview", map != null && map.SheetId == null && Shows("Hyrule"));
        if (map == null) return;
        var c = map.Canvas;
        k.Report("map: the overview counts Kokiri Forest", c.RegionCounts.TryGetValue("kokiri-forest", out var kc) && kc.total > 0);
        var kokiri = OotMaps.Default.Regions.First(r => r.Id == "kokiri-forest");
        c.Click(c.ScreenOf(kokiri.Lx, kokiri.Ly));
        await Task.Delay(500);
        k.Report("map: clicking Kokiri Forest opens it", map.SheetId == "kokiri-forest" && Shows("Kokiri Forest"));
        k.Shot("map-kokiri");
        var exit = OotMaps.Default.Get("kokiri-forest")!.Floors[0].Links.First(l => l.To == "inside-the-deku-tree");
        c.Click(c.ScreenOf(exit.X, exit.Y));
        await Task.Delay(500);
        k.Report("map: the Deku Tree's exit opens the dungeon", map.SheetId == "inside-the-deku-tree" && map.FloorId != null);
        k.Report("map: floor buttons", Btn("1F") != null && Btn("B1") != null);
        Btn("B1")?.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(400);
        k.Report("map: a floor button changes floor", map.FloorId == "B1");

        map.Open("kokiri-forest");
        await Task.Delay(400);
        var pin = c.Pins.FirstOrDefault();
        k.Report("map: Kokiri Forest has pins", pin != null);
        if (pin == null) return;
        c.Click(c.ScreenOf(pin.X, pin.Y));
        await Task.Delay(400);
        k.Report("map: a pin shows its entry", c.Selected?.Key == pin.Key && Shows("Open in its checklist"));
        bool before = p.IsDone(pin.Key);
        p.ToggleManual(pin.Key);
        await Task.Delay(400);
        k.Report("map: ticking shows on the pin", c.Pins.First(x => x.Key == pin.Key).Done == !before);
        p.SaveSettings(s => s.MapTodoOnly = true);
        map.Open("kokiri-forest");
        await Task.Delay(300);
        k.Report("map: \"only what's not ticked\" hides it", c.Pins.All(x => x.Key != pin.Key));
        p.ToggleManual(pin.Key);
        p.SaveSettings(s => s.MapTodoOnly = false);

        map.Open("hyrule-castle");
        await Task.Delay(300);
        k.Report("map: young and adult buttons where the place changes", Btn("Young") != null && Btn("Adult") != null);
        Btn("Adult")?.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(300);
        k.Report("map: adult only shows adult and either-age pins", p.Settings.MapAge == "adult" && c.Pins.Select(x => x.Tag).OfType<ValueTuple<OotChecklists.List, OotChecklists.Entry>>().All(t => t.Item2.Age is null or "adult" or "both"));
        k.Shot("map-castle-adult");
        p.SaveSettings(s => { s.MapAge = null; s.MapSheet = null; });
    }
}
