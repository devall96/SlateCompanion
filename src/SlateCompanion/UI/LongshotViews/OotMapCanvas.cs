using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using SlateCompanion.Longshot;

namespace SlateCompanion.UI.LongshotViews;

/// <summary>A marker on an Ocarina of Time map: a checklist entry, drawn in its category's colour, dimmed once ticked.</summary>
public sealed class OotPin
{
    public required string Key { get; init; }
    public required double X { get; init; }
    public required double Y { get; init; }
    public required Color Color { get; init; }
    public Bitmap? Icon { get; init; }
    public bool Done { get; set; }
    public bool Night { get; init; }
    public object? Tag { get; init; }
    /// <summary>The game's own map icon, drawn instead of the coloured disc (on the game's maps).</summary>
    public Bitmap? Art { get; set; }
    /// <summary>Placed roughly: the game's own spot for it wasn't found (drawn fainter, with a dashed edge).</summary>
    public bool Rough { get; init; }
    /// <summary>Drawn smaller (a layer with many: people, silver rupees).</summary>
    public bool Small { get; init; }
}

/// <summary>
/// Draws an Ocarina of Time map: the game's own picture when it was made from the player's copy (on its parchment, with
/// the map's own icons), else one of Slate Companion's drawings (simple shapes in Timeworn colours). Pins, links to
/// other maps, and on the overview the places with their counts. Drag to move, wheel or buttons to zoom, click a pin,
/// a link or a place.
/// </summary>
public sealed class OotMapCanvas : Control
{
    OotMaps.Floor? floor;
    OotMaps.Region[] regions = [];
    string? age;
    double cx, cy, scale = 1;
    Point? press, last;
    bool dragged;

    public List<OotPin> Pins { get; } = [];
    public OotPin? Selected { get; set; }
    /// <summary>Counts shown on the overview's regions ("done/total"), by region id.</summary>
    public Dictionary<string, (int done, int total)> RegionCounts { get; } = [];
    public string? HoverRegion { get; private set; }

    public event Action<OotPin>? PinClicked;
    public event Action<OotMaps.Link>? LinkClicked;
    public event Action<OotMaps.Region>? RegionClicked;

    public OotMapCanvas() { ClipToBounds = true; Focusable = true; }

    /// <summary>The game's picture of this map (covering the floor's W x H), or null to draw the shapes.</summary>
    public Bitmap? Art { get; set; }
    /// <summary>The parchment the game lays area maps on (as tall as the map, wider).</summary>
    public Bitmap? Paper { get; set; }
    /// <summary>The game's door icon, for exits on its maps.</summary>
    public Bitmap? LinkIcon { get; set; }
    /// <summary>The game's own icons on its map (shops, minigames, fountains), drawn under the pins.</summary>
    public List<(double x, double y, Bitmap icon)> Decor { get; } = [];

    // Timeworn's map colours (fixed, not mapped: the map keeps its own inks).
    static IBrush B(string hex) => new SolidColorBrush(Color.Parse(hex));
    static readonly IBrush Sea = B("#0A0C1C"), Paper0 = B("#14172E");
    static readonly Dictionary<string, (IBrush fill, Pen? pen)> Inks = new()
    {
        ["ground"] = (B("#1E2240"), new Pen(B("#5A4E2C"), 1.2)),
        ["field"] = (B("#20284A"), new Pen(B("#5A4E2C"), 1.2)),
        ["forest"] = (B("#16302C"), new Pen(B("#2E5A48"), 1.2)),
        ["water"] = (B("#17355A"), new Pen(B("#3C6E9E"), 1.2)),
        ["cliff"] = (B("#2C2A3C"), new Pen(B("#6A6080"), 1.2)),
        ["mountain"] = (B("#2E2838"), new Pen(B("#7A6470"), 1.2)),
        ["lava"] = (B("#4A1E1E"), new Pen(B("#B0502C"), 1.2)),
        ["sand"] = (B("#3A3020"), new Pen(B("#8A7040"), 1.2)),
        ["snow"] = (B("#2E3A52"), new Pen(B("#9AB0D0"), 1.2)),
        ["town"] = (B("#262646"), new Pen(B("#8A7A44"), 1.2)),
        ["building"] = (B("#34304A"), new Pen(B("#C8A452"), 1.4)),
        ["room"] = (B("#22264A"), new Pen(B("#C8A452"), 1.6)),
        ["path"] = (Brushes.Transparent, new Pen(B("#8A7A44"), 3) { DashStyle = new DashStyle([2, 2], 0) }),
        ["bridge"] = (B("#4A3E28"), new Pen(B("#C8A452"), 1.4)),
        ["wall"] = (Brushes.Transparent, new Pen(B("#C8A452"), 2.2)),
    };
    static readonly IBrush LabelInk = B("#E9DCB8"), LabelFaint = B("#A89C80"), LinkFill = B("#C8A452"), RegionHover = B("#22E8C060");
    static readonly Pen RegionPen = new(B("#C8A452"), 1.4), RegionHoverPen = new(B("#FFE6A0"), 2.4), PinEdge = new(B("#E0000000"), 2), SelPen = new(B("#FFFFFF"), 2.5);
    static readonly Typeface Face = new("Inter, Segoe UI, sans-serif", FontStyle.Normal, FontWeight.SemiBold);

    /// <summary>Shows a sheet floor (or the overview with its regions), for an age ("child", "adult" or null for both).</summary>
    public void Show(OotMaps.Floor f, OotMaps.Region[]? overviewRegions, string? forAge)
    {
        bool same = floor == f;
        floor = f; regions = overviewRegions ?? []; age = forAge;
        if (!same) Fit(); else InvalidateVisual();
    }

    public void SetAge(string? a) { age = a; InvalidateVisual(); }

    public void Fit()
    {
        if (floor == null || Bounds.Width < 10) { scale = 1; cx = (floor?.W ?? 1000) / 2; cy = (floor?.H ?? 700) / 2; InvalidateVisual(); return; }
        scale = Math.Min(Bounds.Width / floor.W, Bounds.Height / floor.H) * 0.94;
        cx = floor.W / 2; cy = floor.H / 2;
        InvalidateVisual();
    }

    public void ZoomBy(double f) { scale = Math.Clamp(scale * f, MinScale, MinScale * 8); InvalidateVisual(); }
    double MinScale => floor == null || Bounds.Width < 10 ? 0.2 : Math.Min(Bounds.Width / floor.W, Bounds.Height / floor.H) * 0.5;

    public void CenterOn(double x, double y) { cx = x; cy = y; scale = Math.Max(scale, MinScale * 3); InvalidateVisual(); }

    Point S(double x, double y) => new((x - cx) * scale + Bounds.Width / 2, (y - cy) * scale + Bounds.Height / 2);
    (double x, double y) W(Point p) => ((p.X - Bounds.Width / 2) / scale + cx, (p.Y - Bounds.Height / 2) / scale + cy);
    bool ForAge(string? a) => a == null || age == null || a == age;
    // shapes and labels: "both" draws the young version (pins and exits of both ages still show)
    bool DrawnForAge(string? a) => a == null || a == (age ?? "child");

    StreamGeometry Geo(double[][] pts, bool closed)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        for (int i = 0; i < pts.Length; i++)
        {
            if (pts[i].Length < 2) continue;
            var p = S(pts[i][0], pts[i][1]);
            if (i == 0) c.BeginFigure(p, closed); else c.LineTo(p);
        }
        if (pts.Length > 0) c.EndFigure(closed);
        return g;
    }

    public override void Render(DrawingContext ctx)
    {
        ctx.FillRectangle(Sea, new Rect(Bounds.Size));
        if (floor == null) return;
        if (Art != null) { RenderArt(ctx); return; }
        ctx.FillRectangle(Paper0, new Rect(S(0, 0), S(floor.W, floor.H)));

        // the overview: places filled first (the big field under the rest), then the river and roads, then outlines
        foreach (var r in regions.Reverse())
            if (r.Pts.Length >= 3) ctx.DrawGeometry(Inks.TryGetValue(r.Kind, out var ink0) ? ink0.fill : Inks["ground"].fill, null, Geo(r.Pts, true));

        foreach (var s in floor.Shapes)
        {
            if (!DrawnForAge(s.Age) || s.Pts.Length < 2) continue;
            var (fill, pen) = Inks.TryGetValue(s.Kind, out var ink) ? ink : Inks["ground"];
            ctx.DrawGeometry(s.Closed ? fill : null, pen, Geo(s.Pts, s.Closed));
        }

        foreach (var r in regions.Reverse())
        {
            if (r.Pts.Length < 3) continue;
            var hover = r.Id == HoverRegion;
            ctx.DrawGeometry(hover ? RegionHover : null, hover ? RegionHoverPen : RegionPen, Geo(r.Pts, true));
        }

        foreach (var l in floor.Labels)
            if (DrawnForAge(l.Age)) Text(ctx, l.Text, S(l.X, l.Y), 12 * l.Size * Math.Clamp(scale, 0.7, 1.6), l.Size >= 1.4 ? LabelInk : LabelFaint);

        foreach (var r in regions)
        {
            var p = S(r.Lx, r.Ly);
            Text(ctx, r.Name, p, 13 * Math.Clamp(scale, 0.75, 1.5), LabelInk);
            if (RegionCounts.TryGetValue(r.Id, out var c) && c.total > 0)
                Text(ctx, $"{c.done}/{c.total}", new Point(p.X, p.Y + 16 * Math.Clamp(scale, 0.75, 1.5)), 11 * Math.Clamp(scale, 0.75, 1.5), c.done >= c.total ? B("#7FE0B0") : LabelFaint);
        }

        foreach (var l in floor.Links)
        {
            if (!ForAge(l.Age)) continue;
            var p = S(l.X, l.Y);
            var g = new StreamGeometry();
            using (var c = g.Open()) { c.BeginFigure(new Point(p.X, p.Y - 8), true); c.LineTo(new Point(p.X + 8, p.Y)); c.LineTo(new Point(p.X, p.Y + 8)); c.LineTo(new Point(p.X - 8, p.Y)); c.EndFigure(true); }
            ctx.DrawGeometry(LinkFill, PinEdge, g);
            Text(ctx, "→ " + l.Text, new Point(p.X, p.Y + 16), 11, LabelInk);
        }

        DrawPins(ctx);
    }

    static readonly IBrush ChipFill = B("#E6201608"), ChipHover = B("#F23A2A10"), ChipInk = B("#F6E7C4"), ChipDone = B("#9BE0A0");
    static readonly Pen ChipPen = new(B("#C8A452"), 1.2), ChipHoverPen = new(B("#FFE6A0"), 2), RoughPen = new(B("#E0000000"), 2) { DashStyle = new DashStyle([2, 2], 0) };

    /// <summary>The game's picture: the paper, the map, its exits and pins (and on the world map, the places' chips).</summary>
    void RenderArt(DrawingContext ctx)
    {
        var f = floor!;
        if (Paper != null)
        {
            double pw = f.H * Paper.Size.Width / Paper.Size.Height;
            ctx.DrawImage(Paper, new Rect(S((f.W - pw) / 2, 0), S((f.W + pw) / 2, f.H)));
        }
        using (ctx.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
            ctx.DrawImage(Art!, new Rect(S(0, 0), S(f.W, f.H)));

        foreach (var r in regions)
        {
            var p = S(r.Lx, r.Ly);
            var hover = r.Id == HoverRegion;
            double size = 12.5 * Math.Clamp(scale, 0.8, 1.4);
            var name = new FormattedText(r.Name, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, size, ChipInk);
            RegionCounts.TryGetValue(r.Id, out var c);
            var count = c.total > 0 ? new FormattedText($"{c.done}/{c.total}", System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, size * 0.85, c.done >= c.total ? ChipDone : LabelFaint) : null;
            double w = name.Width + (count != null ? count.Width + 8 : 0) + 16, h = name.Height + 6;
            var box = new Rect(p.X - w / 2, p.Y - h / 2, w, h);
            ctx.DrawRectangle(hover ? ChipHover : ChipFill, hover ? ChipHoverPen : ChipPen, box, h / 2, h / 2);
            ctx.DrawText(name, new Point(box.X + 8, box.Y + 3));
            if (count != null) ctx.DrawText(count, new Point(box.Right - 8 - count.Width, box.Y + 3 + (name.Height - count.Height) / 2));
        }

        double rd = Math.Clamp(12 * Math.Sqrt(scale), 10, 18);
        foreach (var (x, y, icon) in Decor)
        {
            var p = S(x, y);
            ctx.DrawImage(icon, new Rect(p.X - rd, p.Y - rd, 2 * rd, 2 * rd));
        }

        foreach (var l in f.Links)
        {
            if (!ForAge(l.Age)) continue;
            var p = S(l.X, l.Y);
            double r = Math.Clamp(13 * Math.Sqrt(scale), 11, 20);
            if (LinkIcon != null) ctx.DrawImage(LinkIcon, new Rect(p.X - r, p.Y - r, 2 * r, 2 * r));
            else ctx.DrawEllipse(LinkFill, PinEdge, p, r * 0.6, r * 0.6);
            var t = new FormattedText(l.Text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, 11, ChipInk);
            var box = new Rect(p.X - t.Width / 2 - 6, p.Y + r + 1, t.Width + 12, t.Height + 4);
            ctx.DrawRectangle(ChipFill, null, box, 7, 7);
            ctx.DrawText(t, new Point(box.X + 6, box.Y + 2));
        }
        DrawPins(ctx);
    }

    void DrawPins(DrawingContext ctx)
    {
        foreach (var pin in Pins)
        {
            var p = S(pin.X, pin.Y);
            double r0 = pin.Small ? PinRadius * 0.72 : PinRadius;
            if (p.X < -20 || p.Y < -20 || p.X > Bounds.Width + 20 || p.Y > Bounds.Height + 20) continue;
            if (pin.Art != null)
            {
                double ra = r0 * 1.35;
                using (ctx.PushOpacity(pin.Rough ? 0.7 : pin.Done ? 0.5 : 1))
                    ctx.DrawImage(pin.Art, new Rect(p.X - ra, p.Y - ra, 2 * ra, 2 * ra));
                if (pin.Done) ctx.DrawGeometry(null, new Pen(B("#7CE38B"), 2.4), Geometry.Parse($"M{p.X - ra * 0.45},{p.Y} l{ra * 0.35},{ra * 0.35} l{ra * 0.6},{-ra * 0.7}"));
                if (pin.Night) ctx.DrawEllipse(B("#E9DCB8"), PinEdge, new Point(p.X + ra * 0.7, p.Y - ra * 0.7), 3, 3);
                if (pin == Selected) ctx.DrawEllipse(null, SelPen, p, ra + 3, ra + 3);
                continue;
            }
            var col = pin.Done ? Color.FromArgb(110, pin.Color.R, pin.Color.G, pin.Color.B) : pin.Rough ? Color.FromArgb(200, pin.Color.R, pin.Color.G, pin.Color.B) : pin.Color;
            ctx.DrawEllipse(new SolidColorBrush(col), pin.Rough ? RoughPen : PinEdge, p, r0, r0);
            if (pin.Icon != null) ctx.DrawImage(pin.Icon, new Rect(p.X - r0 * 0.7, p.Y - r0 * 0.7, r0 * 1.4, r0 * 1.4));
            if (pin.Night) ctx.DrawEllipse(B("#E9DCB8"), null, new Point(p.X + r0 * 0.75, p.Y - r0 * 0.75), 2.6, 2.6);
            if (pin == Selected) ctx.DrawEllipse(null, SelPen, p, r0 + 4, r0 + 4);
        }
    }

    static void Text(DrawingContext ctx, string text, Point at, double size, IBrush brush)
    {
        var ft = new FormattedText(text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, size, brush);
        var shadow = new FormattedText(text, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, size, Brushes.Black);
        var o = new Point(at.X - ft.Width / 2, at.Y - ft.Height / 2);
        ctx.DrawText(shadow, o + new Point(1, 1));
        ctx.DrawText(ft, o);
    }

    // ------------------------------------------------------------------ input

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        press = last = e.GetPosition(this); dragged = false;
        e.Pointer.Capture(this); e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        var p = e.GetPosition(this);
        if (press != null && last != null && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            if (!dragged && Math.Abs(p.X - press.Value.X) + Math.Abs(p.Y - press.Value.Y) > 4) dragged = true;
            if (dragged) { cx -= (p.X - last.Value.X) / scale; cy -= (p.Y - last.Value.Y) / scale; InvalidateVisual(); }
            last = p;
        }
        else if (regions.Length > 0)
        {
            var h = RegionAt(p)?.Id;
            if (h != HoverRegion) { HoverRegion = h; Cursor = h != null ? new Cursor(StandardCursorType.Hand) : Cursor.Default; InvalidateVisual(); }
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        e.Pointer.Capture(null);
        if (press != null && !dragged) Click(e.GetPosition(this));
        press = null;
    }

    /// <summary>What a click at a point does (also used by --play-check).</summary>
    public void Click(Point p)
    {
        double r0 = PinRadius + 3;
        var pin = Pins.Select(x => (x, d: Dist(S(x.X, x.Y), p))).Where(t => t.d <= r0).OrderBy(t => t.d).Select(t => t.x).FirstOrDefault();
        if (pin != null) { Selected = pin; InvalidateVisual(); PinClicked?.Invoke(pin); return; }
        if (floor != null)
        {
            var link = floor.Links.Where(l => ForAge(l.Age)).FirstOrDefault(l => Dist(S(l.X, l.Y), p) <= (Art != null ? 18 : 12));
            if (link != null) { LinkClicked?.Invoke(link); return; }
        }
        if (RegionAt(p) is { } r) RegionClicked?.Invoke(r);
    }

    public Point ScreenOf(double x, double y) => S(x, y);
    double PinRadius => Math.Clamp(10 * Math.Sqrt(scale), 9, 16);

    static double Dist(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    OotMaps.Region? RegionAt(Point p)
    {
        var (x, y) = W(p);
        // (on the game's world map a place is its chip)
        return regions.FirstOrDefault(r => r.Pts.Length >= 3 ? Inside(r.Pts, x, y) : Dist(S(r.Lx, r.Ly), p) <= 34);
    }

    static bool Inside(double[][] pts, double x, double y)
    {
        bool c = false;
        for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
        {
            double xi = pts[i][0], yi = pts[i][1], xj = pts[j][0], yj = pts[j][1];
            if ((yi > y) != (yj > y) && x < (xj - xi) * (y - yi) / (yj - yi) + xi) c = !c;
        }
        return c;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        var p = e.GetPosition(this);
        var (wx, wy) = W(p);
        scale = Math.Clamp(scale * (e.Delta.Y > 0 ? 1.25 : 0.8), MinScale, MinScale * 8);
        cx = wx - (p.X - Bounds.Width / 2) / scale;
        cy = wy - (p.Y - Bounds.Height / 2) / scale;
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == BoundsProperty && change.OldValue is Rect o && o.Width < 10) Fit();
        else if (change.Property == BoundsProperty) InvalidateVisual();
    }
}
