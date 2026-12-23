using System.Diagnostics;
using Avalonia;

namespace SlateCompanion;

/// <summary>
/// Slate Companion: a native window (Avalonia, drawn in software so the game keeps the graphics card) at below-normal
/// priority. It reads saves (never writes them), builds the map from the player's own game files once, and asks a
/// running Savage Wind where Link is over its local read-only companion socket.
/// </summary>
public static class Program
{
    public static string[] Args { get; private set; } = [];

    /// <summary>
    /// --demo: runs without any game assets (no map image, game icons, pictures or game text) and without asking for
    /// game files: for screenshots that show only the app itself.
    /// </summary>
    public static bool Demo => Args.Contains("--demo");
    /// <summary>Set by --play-check / --web-check when a check failed, so the program exits with 1 (CI and scripts see it).</summary>
    public static bool CheckFailed;

    [STAThread]
    public static int Main(string[] args)
    {
        // Chromium's helper processes (the Zelda Dungeon tab's renderer, GPU and network processes) are this program
        // started again with --type=...: they run Chromium's code and exit, before anything else here starts.
        if (args.Any(a => a.StartsWith("--type=", StringComparison.Ordinal))) { Xilium.CefGlue.BrowserProcess.CefSubProcess.Run(args, true); return 0; }
        // The installer's hooks (install, update, uninstall) run here and exit; a normal start just continues.
        Velopack.VelopackApp.Build().Run();
        Args = args;
        try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception) { }

        Log.Start();
        // Anything not caught anywhere else: a crash report, and the player is told where it is.
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is not Exception ex) return;
            var file = Log.Crash(ex, "unhandled");
            Log.NativeAlert("Slate Companion crashed", $"Slate Companion ran into a problem it couldn't recover from and has to close.\n\n{ex.Message}\n\nA crash report was saved to:\n{Log.Scrub(file ?? Log.Folder)}\n\nPlease report it at github.com/devall96/SlateCompanion/issues and attach that file.");
        };
        TaskScheduler.UnobservedTaskException += (_, e) => { Log.Error("Background task failed", e.Exception); e.SetObserved(); };

        if (args.Length >= 2 && args[0] == "--build-map") return BuildMapCli(args[1]);
        if (args.Length >= 3 && args[0] == "--totk-probe") return Totk.TotkProbe.Run(args);
        if (args.Length >= 3 && args[0] == "--totk-build") return Totk.TotkProbe.Build(args);
        // --longshot-maps <Longshot install> <longshot data folder>: the game's own maps, without the window
        if (args.Length >= 3 && args[0] == "--longshot-maps")
        {
            var gm = new Longshot.LongshotGameMaps(args[2]);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            gm.RunNow(args[1]);
            var d = gm.Loaded;
            Console.WriteLine($"{gm.State} in {sw.ElapsedMilliseconds} ms{(gm.Message.Length > 0 ? ": " + gm.Message : "")}");
            if (d != null) Console.WriteLine($"{d.Images.Count} pictures, {d.Markers.Values.Sum(m => m.Count)} markers ({string.Join(", ", d.Markers.Values.SelectMany(m => m).GroupBy(m => m.K).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}"))}), {d.Icons.Count} icons, world map {(d.World != null ? "yes" : "no")}");
            return gm.State == "ready" ? 0 : 1;
        }
        // Self-test commands take folders after them, never options: an option there is a typo, not a folder to read
        if (args.Length >= 2 && args[0] is "--totk-selftest" or "--longshot-selftest" or "--cooking-selftest" or "--saves-selftest" or "--longshot-fake" or "--totk-fake"
            && args.Skip(1).FirstOrDefault(a => a.StartsWith("--", StringComparison.Ordinal)) is { } bad)
        {
            Console.Error.WriteLine($"{args[0]}: unknown option {bad} (only folders go after it)");
            return 2;
        }
        // --totk-selftest [totk data folder] [profile folder]: checks of the TOTK readers (no game files needed without arguments)
        if (args.Length >= 1 && args[0] == "--totk-selftest") return Totk.TotkSelfTest.Run(args);
        // --longshot-selftest [copy of a Longshot profile]: checks of the Longshot side on made-up trees (no game files needed)
        if (args.Length >= 1 && args[0] == "--longshot-selftest") return Longshot.LongshotSelfTest.Run(args);
        // --saves-selftest [folder on a small disk]: every way a save is changed, on made-up saves: backed up first, refused while the game runs, untouched when it fails
        if (args.Length >= 1 && args[0] == "--saves-selftest") return SaveSelfTest.Run(args);
        // --longshot-fake <folder> [standalone]: a stand-in Longshot (a script) and profile, set as this data folder's (for --play-check)
        if (args.Length >= 2 && args[0] == "--longshot-fake") return Longshot.LongshotSelfTest.Fake(args);
        // --totk-fake <folder>: a stand-in TOTK PC install and Clear Skies, set as this data folder's (for --play-check)
        if (args.Length >= 2 && args[0] == "--totk-fake") return Totk.TotkSelfTest.Fake(args);
        // --cooking-selftest: the Breath of the Wild cooking pot against its recorded in-game results
        if (args.Length >= 1 && args[0] == "--cooking-selftest")
        {
            var (passed, failed, failures) = Cooking.CookingSelfTest.Run(SlateCompanion.Cooking.CookingData.Load(Path.Combine(AppContext.BaseDirectory, "Data", "ingredients.json"), Path.Combine(AppContext.BaseDirectory, "Data", "recipes.json")));
            foreach (var f in failures.Take(20)) Console.WriteLine("FAIL " + f);
            Console.WriteLine($"{passed} passed, {failed} failed");
            return failed == 0 ? 0 : 1;
        }
        // --render-model <romfs> <file[:model,...]> <out.png> [size] [auto|front|zup|back|side]: one BFRES model drawn
        // offline into a transparent PNG (paper doll prototype)
        // --render-doll <romfs> <out.png> [head=.. upper=.. lower=.. weapon=.. shield=.. bow=.. size=..]: the paper doll;
        // --render-actor <romfs> <actor> <out.png> [size] [view]: one actor's models as a picture (e.g. the cooking pot);
        // --model-info / --actor-info <romfs> <name>: what a model or actor pack holds (debugging)
        if (args.Length >= 3 && args[0] is "--render-model" or "--render-doll" or "--render-actor" or "--model-info" or "--actor-info") return ModelRender.Cli(args);
        // --app-menu on|off (Linux): the app-menu entry, as the switch in Settings does
        if (args.Length >= 2 && args[0] == "--app-menu")
        {
            if (args[1] == "off") { DesktopEntries.RemoveAll(); Console.WriteLine("removed"); }
            else { var st = new Store().LoadSettings(); Console.WriteLine($"{DesktopEntries.Sync(Launcher.FindInstalls(st), st.InstallNames)} entries"); }
            return 0;
        }
        // --cs-update <ClearSkies.exe or AppImage>: the Play screen's Clear Skies Update button as a command (testing)
        if (args.Length >= 2 && args[0] == "--cs-update")
        {
            try
            {
                var cs = ClearSkies.At(args[1]) ?? throw new FileNotFoundException("No Clear Skies there.");
                var rel = Launcher.LatestRelease(ClearSkies.Repo).GetAwaiter().GetResult() ?? throw new InvalidOperationException("No release found.");
                Console.WriteLine($"{cs.Version} -> {rel.Version}");
                var program = Launcher.UpdateClearSkies(cs, rel).GetAwaiter().GetResult();
                Console.WriteLine($"{program}: {ClearSkies.At(program)?.Version}");
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
        }
        // --data-folder: where Slate Companion keeps its data (portable mode included), for tests
        if (args.Length == 1 && args[0] == "--data-folder")
        {
            Console.WriteLine(Store.DefaultFolder() + (Store.PortableFolder() != null ? " (portable)" : ""));
            return 0;
        }
        // --sw-list: every copy of Savage Wind found (where saves are looked for), with its version and data folder
        if (args.Length >= 1 && args[0] == "--sw-list")
        {
            foreach (var i in Launcher.FindInstalls(new Store().LoadSettings()))
            {
                Console.WriteLine(Log.Scrub(i.Exe));
                Console.WriteLine($"  version {i.Version ?? "? (built from source)"}, data {Log.Scrub(i.DataRoot)}");
            }
            return 0;
        }
        // --find-games: what the automatic search finds (launcher folders, Savage Wind copies, TOTK PC installs)
        if (args.Length >= 1 && args[0] == "--find-games")
        {
            var st = new Store().LoadSettings();
            Console.WriteLine("Launcher folders:");
            foreach (var d in GameSearch.LauncherFolders()) Console.WriteLine("  " + Log.Scrub(d));
            Console.WriteLine("Savage Wind:");
            foreach (var i in Launcher.FindInstalls(st)) Console.WriteLine($"  {Log.Scrub(i.Exe)} (data {Log.Scrub(i.DataRoot)})");
            foreach (var d in SaveLocator.SearchSavageWind(TimeSpan.FromSeconds(8))) Console.WriteLine("  folder " + Log.Scrub(d));
            Console.WriteLine("Tears of the Kingdom (TOTK PC):");
            foreach (var d in Totk.TotkProgress.FindInstalls(null, TimeSpan.FromSeconds(8))) Console.WriteLine("  " + Log.Scrub(d));
            return 0;
        }
        // --convert-save <save folder> <output folder> <Bootup.pack> switch|wiiu: a whole save converted (testing)
        if (args.Length >= 5 && args[0] == "--convert-save")
        {
            var report = new List<string>();
            var root = SaveConvert.FindProfile(args[1]) ?? throw new DirectoryNotFoundException("no save there");
            var files = SaveConvert.ConvertProfile(root, new SaveConvert.Format(args[3]), args[4] == "switch", report);
            foreach (var (rel, data) in files) { var p = Path.Combine(args[2], rel); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllBytes(p, data); }
            Console.WriteLine(string.Join(Environment.NewLine, report));
            return 0;
        }

        try
        {
            int code = BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            if (code == 0 && CheckFailed) code = 1;
            Log.Info($"Closed ({code})");
            return code;
        }
        catch (Exception e)
        {
            var file = Log.Crash(e, "start-up or main loop");
            Log.NativeAlert("Slate Companion crashed", $"Slate Companion ran into a problem and has to close.\n\n{e.Message}\n\nA crash report was saved to:\n{Log.Scrub(file ?? Log.Folder)}\n\nPlease report it at github.com/devall96/SlateCompanion/issues and attach that file.");
            return 1;
        }
    }

    /// <summary>
    /// Drawing with the graphics card (the default; much faster for the map), or in software (Settings, or
    /// SLATE_RENDER=software). Either way nothing is drawn while the window is minimized or in the background, so it
    /// doesn't compete with the game. If the graphics card can't be used, Avalonia falls back to software by itself.
    /// </summary>
    public static bool Gpu
    {
        get
        {
            var env = Environment.GetEnvironmentVariable("SLATE_RENDER");
            if (env is "software") return false;
            if (env is "gpu") return true;
            try
            {
                var p = Path.Combine(Store.DefaultFolder(), "settings.json");
                if (File.Exists(p) && System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(p))?["gpuDrawing"] is { } v) return v.GetValue<bool>();
            }
            catch (Exception) { }
            return true;
        }
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        bool gpu = Gpu;
        Log.Info("Drawing: " + (gpu ? "graphics card (software if it can't be used)" : "software"));
        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new Win32PlatformOptions { RenderingMode = gpu ? [Win32RenderingMode.AngleEgl, Win32RenderingMode.Wgl, Win32RenderingMode.Software] : [Win32RenderingMode.Software] })
            .With(new X11PlatformOptions { RenderingMode = gpu ? [X11RenderingMode.Egl, X11RenderingMode.Glx, X11RenderingMode.Software] : [X11RenderingMode.Software] })
            .LogToTrace();
    }

    static int BuildMapCli(string path)
    {
        var store = new Store();
        var romfs = MapBuilder.FindRomfs(path, []);
        if (romfs == null) { Console.Error.WriteLine("No game files (romfs with UI/MapTex) found there."); return 2; }
        var b = new MapBuilder(store.Folder);
        b.Start(romfs);
        while (b.State == "building") { Thread.Sleep(2000); Console.WriteLine($"{b.Progress:P0} {b.Message}"); }
        Console.WriteLine($"{b.State}: {b.Message}");
        return b.State == "ready" ? 0 : 1;
    }
}
