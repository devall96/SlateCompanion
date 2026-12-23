using Avalonia.Controls;
using Avalonia.Threading;

namespace SlateCompanion.UI;

/// <summary>
/// The rows at the end of a scrolled page (backups: one more with every change of a save): the first 40, and the next 40
/// each time their end comes near the view, by scrolling or with the keyboard. When it's set again, rows that are still
/// the same (by their key) stay as they are, so nothing that is open, chosen or in focus in them changes.
/// </summary>
public sealed class LongList : StackPanel
{
    public const int Step = 40;
    /// <summary>The next rows are made when the last one is less than this below the view.</summary>
    public const double Near = 1000;
    protected override Type StyleKeyOverride => typeof(StackPanel);

    readonly List<string> keys = [];             // of the rows there are
    readonly List<(string key, Func<Control> row)> read = [];
    IEnumerator<(string key, Func<Control> row)>? rest;
    int want = Step;
    double seen;
    bool posted;

    public LongList()
    {
        EffectiveViewportChanged += (_, e) => { seen = e.EffectiveViewport.Bottom; Look(); };
        SizeChanged += (_, _) => Look();
    }

    /// <summary>There are more rows than the ones made so far.</summary>
    public bool More => Read(want + 1);

    /// <summary>The page is left: the next <see cref="Set"/> starts with the first rows, made anew.</summary>
    public void Clear() { want = Step; Set([]); }

    /// <summary>What the list holds: read only as far as rows are made. A key says everything its row depends on.</summary>
    public void Set(IEnumerable<(string key, Func<Control> row)> items)
    {
        rest?.Dispose();
        rest = items.GetEnumerator();
        read.Clear();
        Fill();
        Dispatcher.UIThread.Post(Look, DispatcherPriority.Background);  // (once it's laid out)
    }

    bool Read(int n)
    {
        while (read.Count < n && rest != null) if (rest.MoveNext()) read.Add(rest.Current); else { rest.Dispose(); rest = null; }
        return read.Count >= n;
    }

    void Fill()
    {
        Read(want);
        int n = Math.Min(want, read.Count);
        var stay = read.Take(n).Select(x => x.key).ToHashSet();
        for (int i = keys.Count - 1; i >= 0; i--) if (!stay.Contains(keys[i])) Drop(i);
        for (int i = 0; i < n; i++)
        {
            while (i < keys.Count && keys[i] != read[i].key && keys.IndexOf(read[i].key, i) > 0) Drop(i);  // (another order)
            if (i < keys.Count && keys[i] == read[i].key) continue;
            Children.Insert(i, read[i].row());
            keys.Insert(i, read[i].key);
        }
        while (keys.Count > n) Drop(keys.Count - 1);
        IsVisible = n > 0;
    }

    void Drop(int i) { Children.RemoveAt(i); keys.RemoveAt(i); }

    void Look()
    {
        if (posted || seen + Near < Bounds.Height || !More) return;
        posted = true;
        Dispatcher.UIThread.Post(() =>
        {
            posted = false;
            if (seen + Near < Bounds.Height || !IsEffectivelyVisible || !More) return;
            want += Step;
            Fill();
        });
    }
}
