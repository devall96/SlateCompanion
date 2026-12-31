using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Xilium.CefGlue;
using Xilium.CefGlue.Avalonia;
using Xilium.CefGlue.Common.Handlers;

namespace SlateCompanion.UI.Views;

/// <summary>
/// Zelda Dungeon's own website, shown as it is in Chromium, which ships with the app (the same on every system).
/// Nothing from it is copied into the app. It costs nothing until it's opened. Whenever this screen isn't showing
/// the page is hidden (Chromium stops drawing it); 30 seconds later it's closed outright, renderer and all (a hidden
/// page with ads still uses some CPU). Minimized, or with Savage Wind running, it's closed at once. Coming back
/// reloads the page it was on, scrolled to where it was.
/// </summary>
public sealed class ZeldaDungeonView : ViewBase
{
    public const string Host = "zeldadungeon.net";
    public const string HomeUrl = "https://www.zeldadungeon.net/breath-of-the-wild-walkthrough/";
    public const string TotkUrl = "https://www.zeldadungeon.net/tears-of-the-kingdom-walkthrough/";
    readonly string home, homeLabel;
    // (SLATE_ZD_UNLOAD_SECONDS shortens it for tests)
    static readonly TimeSpan UnloadAfter = int.TryParse(Environment.GetEnvironmentVariable("SLATE_ZD_UNLOAD_SECONDS"), out var t) && t > 0 ? TimeSpan.FromSeconds(t) : TimeSpan.FromSeconds(30);
    public static int Loads, Unloads;  // (for tests: how often the page was created and closed)

    readonly Border host = new() { ClipToBounds = true };
    readonly TextBlock address = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
    readonly DispatcherTimer unloadTimer = new() { Interval = UnloadAfter };
    Button back = null!, forward = null!;
    Page? web;
    Uri last = new(HomeUrl);
    double scrollY;  // where the page was scrolled to when it was last hidden (restored after a reload)
    Uri? scrollFor;
    // A link to another website, or one that wanted a new window: shown in a bar, opened in the browser only when the
    // player asks. (Never by itself: every ad frame's loads would open tabs.)
    readonly Border notice = new() { IsVisible = false, Padding = new Thickness(12, 8), Margin = new Thickness(0, 0, 0, 10), CornerRadius = new CornerRadius(8) };
    readonly TextBlock noticeText = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
    Button noticeBack = null!;
    Uri? outside;

    public ZeldaDungeonView(string? homeUrl = null, string label = "Walkthrough")
    {
        home = homeUrl ?? HomeUrl; homeLabel = label;
        last = new Uri(home);
        unloadTimer.Tick += (_, _) => Unload("not looked at for a while");
    }

    protected override Control Build()
    {
        back = Ui.Button("Back", () => Step(-1), "small ghost");
        forward = Ui.Button("Forward", () => Step(1), "small ghost");
        var reload = Ui.Button("Reload", () => { if (web == null) Load(); else web.Reload(); }, "small ghost");
        var homeBtn = Ui.Button(homeLabel, () => Navigate(new Uri(home)), "small ghost");
        var toBrowser = Ui.Button("Open in your browser", () => ErrorWindow.OpenPath(Current?.ToString() ?? last.ToString()), "small");
        back.IsEnabled = forward.IsEnabled = false;
        var bar = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Margin = new Thickness(0, 0, 0, 10) };
        bar.Children.Add(Ui.Row(6, back, forward, reload, homeBtn));
        address.Margin = new Thickness(12, 0);
        address.Classes.Add("muted"); address.Classes.Add("small");
        Grid.SetColumn(address, 1); bar.Children.Add(address);
        Grid.SetColumn(toBrowser, 2); bar.Children.Add(toBrowser);
        var openOutside = Ui.Button("Open in your browser", () => { if (outside != null) ErrorWindow.OpenPath(outside.ToString()); HideNotice(); }, "small primary");
        noticeBack = Ui.Button("Back to Zelda Dungeon", () => { HideNotice(); Navigate(last); }, "small ghost");
        var close = Ui.Button("Dismiss", HideNotice, "small ghost");
        var ng = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        ng.Children.Add(noticeText);
        var nb = Ui.Row(8, openOutside, noticeBack, close); Grid.SetColumn(nb, 1); ng.Children.Add(nb);
        notice.Child = ng;
        notice.Background = Ui.Brush("Panel");
        notice.BorderBrush = Ui.Brush("Glow"); notice.BorderThickness = new Thickness(1);
        var body = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*") };
        body.Children.Add(bar);
        Grid.SetRow(notice, 1); body.Children.Add(notice);
        Grid.SetRow(host, 2); body.Children.Add(host);
        // the mouse's own back and forward buttons, over the page (Chromium would take them for clicks)
        host.AddHandler(PointerPressedEvent, (_, e) =>
        {
            var kind = e.GetCurrentPoint(host).Properties.PointerUpdateKind;
            if (kind == PointerUpdateKind.XButton1Pressed) { Step(-1); e.Handled = true; }
            else if (kind == PointerUpdateKind.XButton2Pressed) { Step(1); e.Handled = true; }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        host.AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (e.InitialPressMouseButton is MouseButton.XButton1 or MouseButton.XButton2) e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        var note = Ui.Text("Zelda Dungeon's website, as it is. Not part of Slate Companion.", "faint small");
        return Rows.Page(Ui.Header("Zelda Dungeon", note), body);
    }

    /// <summary>Opens a Zelda Dungeon page in this tab.</summary>
    public static void Open(string url) => App.Main.Go("zeldadungeon", url);

    /// <summary>(for --web-check) what the Back and Forward buttons show and the address now; and pressing Back.</summary>
    internal (bool back, bool forward, string? address) TestState => (back.IsEnabled, forward.IsEnabled, web?.Address);
    internal void TestBack() => Step(-1);

    Uri? Current => web?.Address is { Length: > 0 } a && Uri.TryCreate(a, UriKind.Absolute, out var u) ? u : null;

    protected override void OnShown(object? arg)
    {
        unloadTimer.Stop();
        if (arg is string s && Uri.TryCreate(s, UriKind.Absolute, out var u)) { last = u; if (web != null) web.Address = u.ToString(); }
        if (web == null) Load();
        else if (host.Child != web) host.Child = web;  // (back in the window: Chromium draws it again)
    }

    public override void OnHidden()
    {
        if (web == null) return;
        RememberScroll(web);
        // minimized, or the game is what has the focus: give everything back now
        if (App.Main.WindowState == WindowState.Minimized) { Unload("minimized"); return; }
        // (the game switch: this window is being replaced by the other game's)
        if (TopLevel.GetTopLevel(this) is Window own && own != App.Main) { Unload("the other game was picked"); return; }
        if (Launcher.GameRunning()) { Unload("Savage Wind is running"); return; }
        host.Child = null;  // (out of the window: Chromium is told the page is hidden and stops drawing it)
        unloadTimer.Start();
    }

    void Navigate(Uri u)
    {
        last = u;
        if (web == null) Load(); else web.Address = u.ToString();
    }

    void Load()
    {
        if (Chromium.Start() is { } problem)
        {
            host.Child = Unavailable(problem);
            return;
        }
        var w = new Page { Address = last.ToString() };
        w.Settings.WindowlessFrameRate = 30;  // (plenty for reading; half the work of 60)
        // The page can never open anything outside this tab: no new windows, no browser, no other program. Only the
        // player's own press on "Open in your browser" does that.
        // New windows (target=_blank links, ads' pop-ups): always refused; a Zelda Dungeon page opens here instead,
        // anything else is dropped.
        w.LifeSpanHandler = new NoPopups(url => Dispatcher.UIThread.Post(() =>
        {
            if (web == w && Uri.TryCreate(url, UriKind.Absolute, out var r) && IsZeldaDungeon(r)) Navigate(r);
        }));
        // Links the system would hand to another program (mailto:, app links…) are stopped; web pages and frames load
        // as in any browser. Downloads aren't handled, so Chromium drops them.
        w.RequestHandler = new WebOnly();
        w.AddressChanged += (_, a) => Dispatcher.UIThread.Post(() => { if (web == w) address.Text = a; });
        w.LoadEnd += (_, e) =>
        {
            if (!e.Frame.IsMain) return;
            var url = e.Frame.Url;
            Dispatcher.UIThread.Post(() => PageLoaded(w, url));
        };
        w.LoadingStateChange += (_, e) => { if (!e.IsLoading) Dispatcher.UIThread.Post(() => { if (web == w) History(w, null); }); };
        web = w;
        host.Child = w;
        address.Text = last.ToString();
        Loads++;
        Log.Info("Zelda Dungeon: page opened");
    }

    void PageLoaded(Page w, string url)
    {
        if (web != w || !Uri.TryCreate(url, UriKind.Absolute, out var s)) return;
        if (IsZeldaDungeon(s)) { last = s; if (outside != null && noticeBack.IsVisible) HideNotice(); }
        else if (s.Scheme is "http" or "https") ShowNotice(s, L10n.Chinese ? $"当前已跳转至外部网站 {s.Host}，不在 Zelda Dungeon 站内。" : $"You're on {s.Host}, outside Zelda Dungeon.", left: true);
        if (scrollFor != null && scrollFor == s && scrollY > 0)
        {
            scrollFor = null;
            try { w.ExecuteJavaScript($"window.scrollTo(0, {scrollY.ToString(System.Globalization.CultureInfo.InvariantCulture)})"); } catch (Exception) { }
        }
        address.Text = url;
    }

    void ShowNotice(Uri u, string text, bool left)
    {
        outside = u;
        noticeText.Text = text;
        noticeBack.IsVisible = left;
        notice.IsVisible = true;
    }

    void HideNotice() { notice.IsVisible = false; outside = null; }

    async void RememberScroll(Page w)
    {
        try
        {
            var src = Current;
            var y = await w.EvaluateJavaScript<double>("window.scrollY", timeout: TimeSpan.FromSeconds(2));
            scrollY = y; scrollFor = src;
        }
        catch (Exception) { }  // (closed meanwhile, or a page that doesn't answer: it simply opens at the top)
    }

    /// <summary>Closes the page and its renderer; the address is kept, so coming back reloads it.</summary>
    void Unload(string why)
    {
        unloadTimer.Stop();
        if (web is not { } w) return;
        if (Current is { } s && IsZeldaDungeon(s)) last = s;
        host.Child = null;
        web = null;
        // (a moment later, so a scroll position being read can finish)
        DispatcherTimer.RunOnce(() => { try { w.Dispose(); } catch (Exception e) { Log.Warn("Zelda Dungeon page close: " + e.Message); } }, TimeSpan.FromMilliseconds(300));
        Unloads++;
        Log.Info($"Zelda Dungeon: page closed ({why})");
    }

    Control Unavailable(string problem) => Ui.Stack(10,
        Ui.Text("Zelda Dungeon can't be shown here", "h3"),
        new TextBlock { Text = problem, TextWrapping = Avalonia.Media.TextWrapping.Wrap, MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left },
        Ui.Row(8, Ui.Button("Open in your browser", () => ErrorWindow.OpenPath(last.ToString()), "primary small")));

    /// <summary>
    /// Back (-1) or Forward (1) to the nearest page that's really another page: the website's "are you human" check
    /// leaves its own addresses (?__cf_chl_...) in the history, and going back to one shows a broken check again.
    /// </summary>
    void Step(int dir)
    {
        if (web is { } w) History(w, dir);
    }

    /// <summary>Reads the page's history (Chromium answers on its own thread), then steps or just updates the buttons.</summary>
    void History(Page w, int? dir)
    {
        var host = w.Cef?.GetHost();
        if (host == null) { back.IsEnabled = forward.IsEnabled = false; return; }
        host.GetNavigationEntries(new Entries(list => Dispatcher.UIThread.Post(() =>
        {
            if (web != w) return;
            int cur = list.FindIndex(e => e.current);
            if (cur < 0) return;
            int Find(int d)
            {
                var here = Plain(list[cur].url);
                // the nearest other page; a clean entry of it is preferred over the check's address of it
                for (int i = cur + d; i >= 0 && i < list.Count; i += d)
                {
                    var page = Plain(list[i].url);
                    if (page == here) continue;
                    for (int j = i; j >= 0 && j < list.Count && Plain(list[j].url) == page; j += d)
                        if (!Check(list[j].url)) return j;
                    return i;
                }
                return -1;
            }
            int b = Find(-1), f = Find(1);
            back.IsEnabled = b >= 0;
            forward.IsEnabled = f >= 0;
            int to = dir is -1 ? b : dir is 1 ? f : -1;
            if (to < 0) return;
            if (Check(list[to].url)) w.Address = Plain(list[to].url);  // (only the check's address of it is left: the page itself)
            else w.ExecuteJavaScript($"history.go({to - cur})");
        })), false);
    }

    static bool Check(string url) => url.Contains("__cf_chl", StringComparison.Ordinal);

    /// <summary>An address without its #part and the check's own query, to tell pages apart.</summary>
    static string Plain(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return url;
        var q = string.Join("&", u.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries).Where(p => !p.StartsWith("__cf_chl", StringComparison.Ordinal)));
        return u.GetLeftPart(UriPartial.Path) + (q.Length > 0 ? "?" + q : "");
    }

    /// <summary>The browser control, with Chromium's own browser object reachable (for its history).</summary>
    sealed class Page : AvaloniaCefBrowser
    {
        public CefBrowser? Cef => UnderlyingBrowser;
    }

    sealed class Entries(Action<List<(string url, bool current)>> done) : CefNavigationEntryVisitor
    {
        readonly List<(string url, bool current)> list = [];
        protected override bool Visit(CefNavigationEntry entry, bool current, int index, int total)
        {
            list.Add((entry.Url, current));
            if (index == total - 1) done(list);
            return true;
        }
    }

    static bool IsZeldaDungeon(Uri u) => u.Host.Equals(Host, StringComparison.OrdinalIgnoreCase) || u.Host.EndsWith("." + Host, StringComparison.OrdinalIgnoreCase);

    /// <summary>No new windows: Chromium is told not to open one, and a Zelda Dungeon address is handed back to open here.</summary>
    sealed class NoPopups(Action<string> openHere) : LifeSpanHandler
    {
        protected override bool OnBeforePopup(CefBrowser browser, CefFrame frame, int popupId, string targetUrl, string targetFrameName, CefWindowOpenDisposition targetDisposition,
            bool userGesture, CefPopupFeatures popupFeatures, CefWindowInfo windowInfo, ref CefClient client, CefBrowserSettings settings, ref CefDictionaryValue extraInfo, ref bool noJavascriptAccess)
        {
            if (userGesture) openHere(targetUrl);
            return true;
        }
    }

    /// <summary>Only web pages: any other kind of link (one the system would give to another program) is cancelled.</summary>
    sealed class WebOnly : RequestHandler
    {
        protected override bool OnBeforeBrowse(CefBrowser browser, CefFrame frame, CefRequest request, bool userGesture, bool isRedirect)
            => !Web(request.Url);

        // (middle-click or Ctrl-click, "open in a new tab": there are no tabs, so nothing)
        protected override bool OnOpenUrlFromTab(CefBrowser browser, CefFrame frame, string targetUrl, CefWindowOpenDisposition targetDisposition, bool userGesture) => true;

        static bool Web(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" or "about" or "data" or "blob";
    }
}

/// <summary>Which Zelda Dungeon page belongs to each walkthrough chapter, quest and shrine (Data/guides/zeldadungeon.json).</summary>
public static class ZeldaDungeonLinks
{
    public sealed record Link(string Title, string Url);
    static Dictionary<string, Link[]>? links;

    /// <summary>The pages for an app key ("chapter:vah-ruta", "sideQuests:&lt;id&gt;", "shrine:Dungeon000"…); empty when none was checked.</summary>
    public static Link[] For(string key)
    {
        links ??= Read();
        return links.GetValueOrDefault(key) ?? [];
    }

    /// <summary>"Read on Zelda Dungeon" (one button per page: a Divine Beast chapter has the town and the dungeon), or null.</summary>
    public static Control? Buttons(string key)
    {
        var ls = For(key);
        if (ls.Length == 0) return null;
        var row = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var l in ls)
        {
            var b = Ui.Button(ls.Length == 1 ? "Read on Zelda Dungeon" : "Zelda Dungeon: " + L10n.T(l.Title), () => ZeldaDungeonView.Open(l.Url), "small ghost");
            b.Margin = new Thickness(0, 0, 8, 6);
            ToolTip.SetTip(b, l.Url);
            row.Children.Add(b);
        }
        return row;
    }

    static Dictionary<string, Link[]> Read()
    {
        try
        {
            var path = Path.Combine(App.Data.Folder, "guides", "zeldadungeon.json");
            using var doc = JsonDocument.Parse(File.ReadAllBytes(path));
            return doc.RootElement.GetProperty("links").EnumerateObject().ToDictionary(p => p.Name,
                p => p.Value.EnumerateArray().Select(l => new Link(l.GetProperty("title").GetString()!, l.GetProperty("url").GetString()!)).ToArray());
        }
        catch (Exception e) { Log.Warn("Zelda Dungeon links not read: " + e.Message); return []; }
    }
}
