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

        await Map(k);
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
