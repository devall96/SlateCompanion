using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace SlateCompanion.UI;

/// <summary>--play-check: Save files with 300 backups. The first ones at once, every one reachable, and nothing moves when the page is drawn again.</summary>
public static class LongListCheck
{
    /// <summary>Waits until a game's data has told the open page that it changed (its own handler came first).</summary>
    public static async Task Drawn(Action<Action> add, Action<Action> remove, Action refresh)
    {
        var done = new TaskCompletionSource();
        void Told() => done.TrySetResult();
        add(Told);
        refresh();
        await done.Task;
        remove(Told);
    }

    /// <param name="root">The game's backups folder.</param>
    /// <param name="make">Makes one made-up backup from the time in its folder's name.</param>
    /// <param name="redraw">What draws the page again while it's open.</param>
    public static async Task Run(string root, Action<string> make, Func<Task> redraw, Action<string, bool> report)
    {
        const int Many = 300;
        var made = new List<string>();
        void Make(DateTime when) { made.Add(when.ToString("yyyyMMdd-HHmmss")); make(made[^1]); }
        try
        {
            var win = App.Main;
            LongList? Rows() => win.GetVisualDescendants().OfType<LongList>().FirstOrDefault(l => l.IsEffectivelyVisible);
            async Task Settle() { for (int i = 0, n = -1; i < 100 && n != Rows()?.Children.Count; i++) { n = Rows()?.Children.Count ?? 0; await Task.Delay(100); } }
            if (Look.Game != "botw")  // (its redraw is for the slots only)
            {
                // exactly as many as are drawn first, and then one more
                win.Go("saves");
                await Settle();
                for (int i = Rows()?.Children.Count ?? 0; i < LongList.Step; i++) Make(new DateTime(2019, 1, 1).AddHours(i));
                await redraw();
                await Settle();
                bool full = Rows()?.Children.Count == LongList.Step && !Rows()!.More;
                if (Rows()?.FindAncestorOfType<ScrollViewer>() is { } page) page.Offset = new Vector(0, page.Extent.Height);
                await Settle();
                Make(new DateTime(2020, 1, 1));
                await redraw();
                await Settle();
                report($"{LongList.Step} backups and one more: all {LongList.Step + 1} are there", full && Rows()?.Children.Count == LongList.Step + 1);
            }

            for (int i = 0; i < Many; i++) Make(new DateTime(2018, 1, 1).AddHours(i));
            // (a page opens again where it was scrolled to: at the end of the first rows, that would draw the next)
            if (Rows()?.FindAncestorOfType<ScrollViewer>() is { } top) top.Offset = default;
            win.Go("home");
            await Task.Delay(500);
            var watch = Stopwatch.StartNew();
            win.Go("saves");
            win.UpdateLayout();
            Console.WriteLine($"play-check: time {Many} backups: opened in {watch.ElapsedMilliseconds} ms");
            await Settle();
            if (Rows() is not { } rows || rows.FindAncestorOfType<ScrollViewer>() is not { } scroll) { report($"{Many} backups: a list", false); return; }
            Console.WriteLine($"play-check: list: {rows.Children.Count} rows, {rows.Bounds.Height:0} high, {rows.TranslatePoint(default, scroll)?.Y:0} from the top of a view of {scroll.Viewport.Height:0}, scrolled {scroll.Offset.Y:0}");
            // (small letters, or a high window: 40 rows may not reach far enough, then it's the next 40 too, and no more than that)
            int first = rows.Children.Count;
            double far = scroll.Viewport.Height - (rows.TranslatePoint(default, scroll)?.Y ?? 0) + LongList.Near;
            report($"{Many} backups: the first {LongList.Step} rows, not all", first >= LongList.Step && first % LongList.Step == 0 && rows.More && (first == LongList.Step || rows.Children[first - LongList.Step - 1].Bounds.Bottom <= far));

            // by scrolling
            for (int i = 0; i < 40 && rows.More; i++) { scroll.Offset = new Vector(0, scroll.Extent.Height); await Settle(); }
            int all = rows.Children.Count;
            report($"{Many} backups: every one is there after scrolling down ({all} rows)", !rows.More && all >= Many);

            // drawn again, in the middle of the list
            scroll.Offset = new Vector(0, scroll.Extent.Height / 2);
            await Settle();
            var (at, row) = (scroll.Offset, rows.Children[all / 2]);
            var box = row.GetVisualDescendants().OfType<ComboBox>().FirstOrDefault();
            if (box != null) box.SelectedIndex = 3;
            await redraw();
            await Task.Delay(1000);
            report($"{Many} backups: drawn again, it stays where it was, with the same rows", scroll.Offset == at && ReferenceEquals(Rows(), rows) && rows.Children.Count == all && ReferenceEquals(rows.Children[all / 2], row) && (box == null || box.SelectedIndex == 3));

            // with the keyboard only
            win.Go("home");
            await Task.Delay(300);
            win.Go("saves");
            await Settle();
            rows = Rows()!;
            rows.Children[0].GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyEnabled).Focus(NavigationMethod.Tab);
            Control? Focused() => win.FocusManager?.GetFocusedElement() as Control;
            int reached = 0;
            for (int i = 0; i < 6 * Many && Focused() is { } on && rows.IsVisualAncestorOf(on); i++)
            {
                for (int r = reached; r < rows.Children.Count; r++) if (rows.Children[r].IsVisualAncestorOf(on)) { reached = r; break; }
                on.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Tab, Source = on });
                await Task.Delay(5);
            }
            report($"{Many} backups: the last one can be reached with the Tab key (row {reached + 1} of {all})", reached == all - 1 && !rows.More);
        }
        finally
        {
            foreach (var d in made.SelectMany(s => Directory.GetDirectories(root, $"*{s}*"))) Directory.Delete(d, true);
        }
    }
}
