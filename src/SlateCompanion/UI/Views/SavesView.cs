using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;

namespace SlateCompanion.UI.Views;

/// <summary>
/// Save files: the slots of each Savage Wind copy and save profile (picture, date, play time), backups, importing a
/// save (a Wii U / Cemu one is converted, as Savage Wind's Saves tab does), exporting (for Savage Wind or for Cemu),
/// copying a slot elsewhere and deleting one. Every change backs the whole save folder up first, into Savage Wind's
/// own backup folder, and none runs while the game is open.
/// </summary>
public sealed class SavesView : ViewBase
{
    readonly ContentControl head = new(), slots = new(), backups = new(), import = new();
    readonly LongList rows = new() { Spacing = 8 };
    readonly TextBlock none = Ui.Text("No backups yet. One is made before every change, or with Back up now.", "muted small");
    List<SwInstall> installs = [];
    List<SaveTarget> targets = [];
    SaveTarget? target;
    SaveManager.Incoming? incoming;
    bool busy;

    protected override Control Build()
    {
        backups.Content = Ui.Panel(Ui.Stack(8, Ui.Text("BACKUPS", "h2"), none, rows));
        var page = Ui.Stack(16, Ui.Header("Save files"), head, import, slots, backups);
        return new ScrollViewer { Content = new Border { Padding = new Thickness(24, 20), Child = page } };
    }

    protected override void OnShown(object? arg) { App.Progress.Changed += Saved; Refresh(); }
    public override void OnHidden() => App.Progress.Changed -= Saved;
    protected override void OnLeft() { if (App.Main.WindowState != WindowState.Minimized) rows.Clear(); }
    void Saved() { if (!busy) DrawSlots(); }  // (the game saved: the new dates)

    string NameOf(SwInstall i) => App.Progress.Settings.InstallNames.GetValueOrDefault(i.Exe) ?? i.Label;

    void Refresh()
    {
        installs = Launcher.FindInstalls(App.Progress.Settings).Where(i => Directory.Exists(i.DataRoot)).ToList();
        var keep = target;
        var sw = installs.FirstOrDefault(i => i.Exe == keep?.Install.Exe) ?? installs.FirstOrDefault(i => i.Exe == App.Progress.Settings.GameProgram)
                 ?? installs.FirstOrDefault(i => SaveManager.Targets(i).Any(t => SaveManager.Slots(t).Count > 0)) ?? installs.FirstOrDefault();
        targets = sw != null ? SaveManager.Targets(sw) : [];
        target = targets.FirstOrDefault(t => t.Profile == keep?.Profile) ?? targets.FirstOrDefault(t => t.InUse) ?? targets.FirstOrDefault();
        Draw();
    }

    void Draw() { DrawHead(); DrawImport(); DrawSlots(); DrawBackups(); }

    void DrawHead()
    {
        var s = Ui.Stack(10);
        var note = Ui.Text("Changing saves always backs the whole save folder up first (Savage Wind's own backups, which its Saves tab can restore too), and waits until the game is closed. Your progress tracking only ever reads saves.", "muted small");
        note.TextWrapping = TextWrapping.Wrap;
        s.Children.Add(note);
        if (installs.Count == 0 || target == null) { s.Children.Add(Ui.Text("No Savage Wind on this computer yet.", "muted")); head.Content = Ui.Panel(s); return; }
        var copy = new ComboBox { ItemsSource = installs.Select(NameOf).ToList(), SelectedIndex = Math.Max(0, installs.FindIndex(i => i.Exe == target.Install.Exe)), MinWidth = 380 };
        copy.SelectionChanged += (_, _) =>
        {
            if (copy.SelectedIndex < 0 || installs[copy.SelectedIndex].Exe == target?.Install.Exe) return;
            targets = SaveManager.Targets(installs[copy.SelectedIndex]);
            target = targets.FirstOrDefault(t => t.InUse) ?? targets.FirstOrDefault();
            Draw();
        };
        var profile = new ComboBox { ItemsSource = targets.Select(t => t.Label).ToList(), SelectedIndex = Math.Max(0, targets.IndexOf(target)), MinWidth = 200 };
        profile.SelectionChanged += (_, _) => { if (profile.SelectedIndex >= 0 && targets[profile.SelectedIndex] != target) { target = targets[profile.SelectedIndex]; DrawImport(); DrawSlots(); DrawBackups(); } };
        s.Children.Add(Ui.Row(10, Ui.Text("Savage Wind", "faint small"), copy, Ui.Text("Profile", "faint small"), profile));
        var bar = new WrapPanel();
        void B(string text, Action a, string cls = "small") { var b = Ui.Button(text, a, cls); b.Margin = new Thickness(0, 4, 8, 0); b.IsEnabled = !busy; bar.Children.Add(b); }
        B("Back up now", () => Do(t => SaveManager.Backup(t) is { } p ? $"Backed up to {Path.GetFileName(p)}" : "There were no saves to back up."), "small primary");
        B("Import a save…", PickImport);
        B("Export (.zip)", () => ExportZip(false, null));
        B("Export for Cemu (.zip)", () => ExportZip(true, null), "small ghost");
        B("Open save folder", () => ErrorWindow.OpenPath(target.SaveDir), "small ghost");
        s.Children.Add(bar);
        head.Content = Ui.Panel(s, "panel glow");
    }

    // ---------------------------------------------------------------- import

    async void PickImport()
    {
        var picked = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = L10n.T("Choose a save: a .zip, or a game_data.sav inside its slot folder (Cemu, Ryujinx, Yuzu, Switch or Savage Wind)"),
            FileTypeFilter = [new FilePickerFileType(L10n.T("Breath of the Wild saves")) { Patterns = ["*.zip", "*.sav"] }, FilePickerFileTypes.All],
        });
        if (picked.FirstOrDefault()?.TryGetLocalPath() is { } path) Inspect(path);
    }

    void Inspect(string path)
    {
        try
        {
            if (incoming != null) SaveManager.Cleanup(incoming);
            incoming = SaveManager.Inspect(path);
            DrawImport();
        }
        catch (SaveManager.SaveException e) { ErrorWindow.Show(e.Title, e.Message); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { ErrorWindow.Show("That save can't be read", e.Message, e); }
    }

    void DrawImport()
    {
        var s = Ui.Stack(10, Ui.Text("IMPORT", "h2"));
        if (incoming == null)
        {
            var others = App.Progress.Sources.Where(x => x.Kind != "savagewind").ToList();
            if (others.Count > 0)
            {
                s.Children.Add(Ui.Text("Found on this computer:", "faint small"));
                foreach (var o in others)
                    s.Children.Add(Ui.Row(10, Ui.Tag(o.Kind == "cemu" ? "Cemu (Wii U)" : o.Label, o.Kind == "cemu" ? "orange" : "blue"), Ui.Text(Ui.ShortPath(o.Folder), "faint small mono"), Ui.Button("Import…", () => Inspect(o.Folder), "small")));
            }
            else s.Children.Add(Ui.Text("Import a save… takes a Cemu (Wii U) save, a Switch or emulator save, or a .zip of one.", "muted small"));
            import.Content = Ui.Panel(s);
            return;
        }
        var inc = incoming;
        s.Children.Add(Ui.Row(10, Ui.Tag(inc.WiiU ? "Wii U save (Cemu)" : "Switch save", inc.WiiU ? "orange" : "blue"), Ui.Text(L10n.Chinese ? $"{inc.Slots} 个存档槽 · {Ui.ShortPath(inc.Root)}" : $"{inc.Slots} slot{(inc.Slots == 1 ? "" : "s")} · {Ui.ShortPath(inc.Root)}", "small")));
        if (inc.WiiU) s.Children.Add(Ui.Text("It's converted for Savage Wind on the way in: the same conversion as Savage Wind's Saves tab, using your own game files.", "muted small"));
        var into = target;
        var all = Ui.Button(L10n.Chinese ? $"用它替换 {target?.Label} 的全部存档" : $"Replace all saves of {target?.Label} with it", async () =>
        {
            if (!await Confirm("Replace all saves?", L10n.Chinese ? $"将先备份 {into!.Label} 的全部现有存档，然后用此存档替换（包含全部存档槽、设置、足迹模式与相册）。" : $"All saves of {into!.Label} are backed up first, then replaced by this save (every slot, options, Hero's Path and album).", "Back up and replace")) return;
            Do(t => SaveManager.ImportAll(t, inc).LastOrDefault() ?? "Imported", after: () => incoming = null, on: into);
        }, "small primary");
        var fromSlots = Directory.GetDirectories(inc.Root).Select(d => Path.GetFileName(d)!).Where(n => n.All(char.IsAsciiDigit) && File.Exists(Path.Combine(inc.Root, n, "game_data.sav"))).OrderBy(int.Parse).ToList();
        var from = new ComboBox { ItemsSource = fromSlots.Select(n => L10n.Chinese ? $"来源槽 {n}" : "its slot " + n).ToList(), SelectedIndex = 0 };
        var to = new ComboBox { ItemsSource = Enumerable.Range(0, 6).Select(n => L10n.Chinese ? $"导入至槽 {n}" : "into slot " + n).ToList(), SelectedIndex = 0 };
        var one = Ui.Button("Import that slot", async () =>
        {
            var f = fromSlots[Math.Max(0, from.SelectedIndex)]; var tsl = Math.Max(0, to.SelectedIndex).ToString();
            if (!await Confirm("Import one slot?", L10n.Chinese ? $"将先备份 {into!.Label} 的全部存档，然后用此存档的槽 {f} 替换存档槽 {tsl}。" : $"All saves of {into!.Label} are backed up first, then slot {tsl} is replaced by slot {f} of this save.", "Back up and import")) return;
            Do(t => { SaveManager.ImportSlot(t, inc, f, tsl); return L10n.Chinese ? $"已将存档槽 {f} 导入至存档槽 {tsl}" : $"Slot {f} imported into slot {tsl}"; }, after: () => incoming = null, on: into);
        }, "small");
        s.Children.Add(all);
        s.Children.Add(Ui.Row(8, Ui.Text("Or just one:", "faint small"), from, to, one, Ui.Button("Cancel", () => { SaveManager.Cleanup(inc); incoming = null; DrawImport(); }, "small ghost")));
        import.Content = Ui.Panel(s, "panel glow");
    }

    // ---------------------------------------------------------------- slots

    void DrawSlots()
    {
        if (target == null) { slots.Content = null; return; }
        var shown = target;
        var list = SaveManager.Slots(target);
        var s = Ui.Stack(10, Ui.Text(L10n.Chinese ? $"存档槽 · {target.Label}" : $"SLOTS · {target.Label.ToUpperInvariant()}", "h2"));
        if (Ui.Missing(target.Save0) is { } gone) { s.Children.Add(Ui.Text(gone, "muted small")); slots.Content = Ui.Panel(s); return; }
        foreach (var name in SafeFiles.DeadLinks(target.Save0).Where(n => n.All(char.IsAsciiDigit))) s.Children.Add(Ui.Text(L10n.Chinese ? $"存档槽 {name} 指向的文件夹不存在。" : $"Slot {name} leads to a folder that isn't there.", "muted small"));
        if (list.Count == 0) { s.Children.Add(Ui.Text("No saves in this profile yet.", "muted small")); slots.Content = Ui.Panel(s); return; }
        var wrap = new WrapPanel();
        foreach (var sl in list)
        {
            Bitmap? pic = null;
            if (sl.Picture != null) try { using var f = File.OpenRead(sl.Picture); pic = Bitmap.DecodeToWidth(f, 320); } catch (Exception) { }
            var info = Ui.Stack(4, Ui.Text(L10n.Slot(sl.Name), "h3"), Ui.Text(L10n.Chinese ? $"保存于 {sl.Saved:g}" + (sl.PlaySeconds is { } p ? $" · 游玩 {Ui.Duration(p)}" : "") : $"Saved {sl.Saved:g}" + (sl.PlaySeconds is { } p2 ? $" · played {Ui.Duration(p2)}" : ""), "muted small"));
            var actions = new WrapPanel();
            void B(string text, Action a) { var b = Ui.Button(text, a, "small ghost"); b.Margin = new Thickness(0, 4, 6, 0); b.IsEnabled = !busy; actions.Children.Add(b); }
            B("Export", () => ExportZip(false, sl.Name));
            B("Copy to…", () => CopyTo(sl.Name));
            B("Delete", async () =>
            {
                if (!await Confirm(L10n.Chinese ? $"删除存档槽 {sl.Name}？" : $"Delete slot {sl.Name}?", "All saves of this profile are backed up first, then this slot is removed.", "Back up and delete")) return;
                Do(t =>
                {
                    bool link = SafeFiles.IsLink(Path.Combine(t.Save0, sl.Name));
                    SaveManager.DeleteSlot(t, sl.Name);
                    return L10n.Chinese ? $"已删除存档槽 {sl.Name}（已保存在备份中）" + (link ? "。该槽位是一个链接，原目标文件夹仍保留" : "") : $"Slot {sl.Name} deleted (it's in the backup)" + (link ? ". It was a link: the folder it leads to is still there" : "");
                }, on: shown);
            });
            info.Children.Add(actions);
            var card = Ui.Panel(Ui.StackOf(8, Ui.Picture(pic, 300), info), "panel");
            card.Width = 334; card.Margin = new Thickness(0, 0, 12, 12);
            wrap.Children.Add(card);
        }
        s.Children.Add(wrap);
        slots.Content = Ui.Panel(s);
    }

    async void CopyTo(string slot)
    {
        var all = installs.SelectMany(SaveManager.Targets).ToList();
        var where = new ComboBox { ItemsSource = all.Select(t => $"{NameOf(t.Install)} · {t.Label}").ToList(), SelectedIndex = Math.Max(0, all.FindIndex(t => t.SaveDir == target!.SaveDir)), MinWidth = 460 };
        var to = new ComboBox { ItemsSource = Enumerable.Range(0, 6).Select(n => L10n.Chinese ? $"存档槽 {n}" : "slot " + n).ToList(), SelectedIndex = 0 };
        var w = Dialog(L10n.Chinese ? $"复制存档槽 {slot}" : $"Copy slot {slot}", Ui.Stack(10, Ui.Text("Where to", "faint small"), where, to, Ui.Text("The saves there are backed up first; that slot is replaced.", "muted small")), "Back up and copy");
        if (!await w.ShowDialog<bool>(App.Main) || where.SelectedIndex < 0) return;
        var dest = all[where.SelectedIndex]; var tsl = Math.Max(0, to.SelectedIndex).ToString(); var src = target!;
        Do(_ => { SaveManager.CopySlot(src, slot, dest, tsl); return L10n.Chinese ? $"已将存档槽 {slot} 复制到 {dest.Label} 的存档槽 {tsl}" : $"Slot {slot} copied to slot {tsl} of {dest.Label}"; }, on: dest);
    }

    // ---------------------------------------------------------------- backups

    void DrawBackups()
    {
        backups.IsVisible = target != null;
        if (target is not { } t0) return;
        rows.Set(SaveManager.Backups(t0).Select(b => ($"{t0}\n{b.path}\n{b.when:O}", (Func<Control>)(() => Row(b.path, b.when)))));
        none.IsVisible = !rows.IsVisible;
        foreach (var g in rows.Children.OfType<Grid>()) g.Children[1].IsEnabled = !busy;

        Control Row(string path, DateTime when)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            var slotCount = SaveLocator.ListSlots(Path.Combine(path, "save_0")).Count;
            g.Children.Add(Ui.Stack(2, Ui.Text(Path.GetFileName(path), "small mono"), Ui.Text(L10n.Chinese ? $"{when:g} · {slotCount} 个存档槽" : $"{when:g} · {slotCount} slots", "faint small")));
            var r = Ui.Row(6, Ui.Button("Restore", async () =>
            {
                if (!await Confirm("Restore this backup?", L10n.Chinese ? $"将先备份 {t0.Label} 当前的存档，然后用 {Path.GetFileName(path)} 替换（该备份本身仍会保留）。" : $"The saves of {t0.Label} now are backed up first, then replaced by {Path.GetFileName(path)} (which stays).", "Back up and restore")) return;
                Do(t => { SaveManager.Restore(t, path); return L10n.Chinese ? $"已恢复 {Path.GetFileName(path)}" : $"{Path.GetFileName(path)} restored"; }, on: t0);
            }, "small"), Ui.Button("Open", () => ErrorWindow.OpenPath(path), "small ghost"));
            r.IsEnabled = !busy;
            Grid.SetColumn(r, 1); g.Children.Add(r);
            return g;
        }
    }

    // ---------------------------------------------------------------- export

    async void ExportZip(bool cemu, string? slot)
    {
        if (target == null) return;
        var file = await TopLevel.GetTopLevel(this)!.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = L10n.T(cemu ? "Save the export for Cemu (unpack it into Cemu's user/80000001 folder)" : "Save the export"),
            SuggestedFileName = $"BotW save{(slot != null ? " slot " + slot : "")}{(cemu ? " (Wii U)" : "")} {DateTime.Now:yyyy-MM-dd}.zip",
            DefaultExtension = "zip",
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        var t = target;
        busy = true; Draw();
        try { await Task.Run(() => SaveManager.Export(t, path, cemu, slot)); App.Main.Toast("Exported to " + Path.GetFileName(path)); }
        catch (SaveManager.SaveException e) { ErrorWindow.Show(e.Title, e.Message); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { ErrorWindow.Show("Export failed", e.Message, e); }
        catch (Exception e) { ErrorWindow.Show("Export failed", e.Message, e); }
        finally { busy = false; }
        Draw();
    }

    // ---------------------------------------------------------------- helpers

    /// <summary>One change, to the save folder the question named (<paramref name="on"/>; else the one shown).</summary>
    async void Do(Func<SaveTarget, string> work, Action? after = null, SaveTarget? on = null)
    {
        var t = on ?? target;
        if (t == null) return;
        // (the folder of that profile was changed in Savage Wind since this was shown: not a word about it in the question)
        if (!SaveManager.Targets(t.Install).Any(x => x.Profile == t.Profile && x.SaveDir == t.SaveDir && x.InUse == t.InUse))
        {
            ErrorWindow.Show("Not done", "Savage Wind's save folder or profile changed since this was shown. Nothing was changed. Save files shows the new one now.");
            Refresh();
            return;
        }
        busy = true; Draw();
        var watching = App.Progress.PauseWatching();  // (a watched save_0 keeps "save" from being renamed on Windows)
        try
        {
            App.Main.Toast(await Task.Run(() => work(t)));
            after?.Invoke();
            watching.Dispose();
            _ = App.Progress.RefreshAsync();
        }
        catch (SaveManager.SaveException e) { ErrorWindow.Show(e.Title, e.Message); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { ErrorWindow.Show("Something went wrong", e.Message + " Look at your slots; anything that was changed was backed up first.", e); }
        // anything else (a Bootup.pack laid out differently trips the converter) still shows, and never leaves the
        // screen stuck with every button off
        catch (Exception e) { ErrorWindow.Show("Something went wrong", e.Message + " Look at your slots; anything that was changed was backed up first.", e); }
        finally { busy = false; watching.Dispose(); }
        Refresh();
    }

    static Window Dialog(string title, Control body, string okText)
    {
        var w = new Window { Title = L10n.T(title), SizeToContent = SizeToContent.WidthAndHeight, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Ui.Brush("Bg"), MaxWidth = 620 };
        var ok = Ui.Button(okText, () => w.Close(true), "primary"); ok.IsDefault = true;
        var cancel = Ui.Button("Cancel", () => w.Close(false), "ghost"); cancel.IsCancel = true;
        w.Content = new Border { Padding = new Thickness(22), Child = Ui.Stack(14, Ui.Text(title, "h1"), body, Ui.Row(8, ok, cancel)) };
        return w;
    }

    static async Task<bool> Confirm(string title, string text, string okText)
    {
        var t = Ui.Text(text, "muted"); t.TextWrapping = TextWrapping.Wrap; t.MaxWidth = 540;
        return await Dialog(title, t, okText).ShowDialog<bool>(App.Main);
    }
}
