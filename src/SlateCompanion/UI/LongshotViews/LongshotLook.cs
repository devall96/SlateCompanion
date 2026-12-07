using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;

namespace SlateCompanion.UI.LongshotViews;

/// <summary>
/// Ocarina of Time's look: three original proposals, not taken from the game, until one is picked.
/// Timeworn: night indigo with a clock-gold glow. Hearthwood: dark forest green with an amber lantern glow.
/// Lantern: deep teal night with a soft fairy-pink glow. Each maps the Sheikah palette like Tears of the Kingdom's
/// Zonai look, and draws its own background and title emblem. SLATE_LONGSHOT_THEME picks one for screenshots.
/// </summary>
public static class LongshotLook
{
    public sealed record Theme(string Id, string Name, Func<Color, Color> Map, Action<DrawingContext, Rect> Background, Func<double, Control> Emblem);

    public static readonly Theme[] Themes =
    [
        new("timeworn", "Timeworn", Timeworn, (c, b) => Draw(c, b, "timeworn"), w => Emblem(w, "timeworn")),
        new("hearthwood", "Hearthwood", Hearthwood, (c, b) => Draw(c, b, "hearthwood"), w => Emblem(w, "hearthwood")),
        new("lantern", "Lantern", Lantern, (c, b) => Draw(c, b, "lantern"), w => Emblem(w, "lantern")),
    ];

    /// <summary>The theme in use: SLATE_LONGSHOT_THEME, else the one chosen in Settings, else Timeworn.</summary>
    public static Theme Current
    {
        get
        {
            var id = Environment.GetEnvironmentVariable("SLATE_LONGSHOT_THEME") is { Length: > 0 } e ? e : App.Longshot?.Settings.Theme;
            return Themes.FirstOrDefault(t => t.Id == id) ?? Themes[0];
        }
    }

    // The Sheikah palette: backgrounds and lines are dark blues, text near-white blue, muted text greyish blue, the
    // glow a bright cyan, accents orange, "done" green. Each theme moves those families and keeps lightness.
    static Color Remap(Color c, Func<double, double, double, (double h, double s, double l)> blues, (double h, double s) orange, (double h, double s) green)
    {
        var hsl = c.ToHsl();
        double h = hsl.H, s = hsl.S, l = hsl.L;
        if (s < 0.06) return c;
        if (h >= 175 && h <= 230) (h, s, l) = blues(h, s, l);
        else if (h >= 12 && h < 48) { h = orange.h; s = Math.Min(1, s) * orange.s; }
        else if (h >= 140 && h < 175) { h = green.h; s *= green.s; }
        return HslColor.ToRgb(h, Math.Clamp(s, 0, 1), Math.Clamp(l, 0, 1), c.A / 255.0);
    }

    static Color Timeworn(Color c) => Remap(c, (h, s, l) =>
        l < 0.24 ? (246, Math.Min(s, 0.6) * 0.55, l * 1.02)          // night indigo stone
        : l > 0.8 ? (44, Math.Min(s, 0.6) * 0.45, l)                // parchment text
        : s < 0.35 ? (236, s * 0.6, l)                              // muted lavender grey
        : (43, Math.Min(1, s * 0.85), Math.Min(l, 0.62)),           // clock gold glow
        (200, 0.75), (150, 0.8));                                   // sky-blue accent, jade done

    static Color Hearthwood(Color c) => Remap(c, (h, s, l) =>
        l < 0.24 ? (112, Math.Min(s, 0.55) * 0.45, l * 0.95)         // deep forest
        : l > 0.8 ? (50, Math.Min(s, 0.6) * 0.5, l)                 // warm cream text
        : s < 0.35 ? (85, s * 0.6, l)                               // moss grey
        : (34, Math.Min(1, s * 0.9), Math.Min(l, 0.6)),             // amber lantern glow
        (352, 0.7), (96, 0.85));                                    // berry accent, leaf done

    static Color Lantern(Color c) => Remap(c, (h, s, l) =>
        l < 0.24 ? (192, Math.Min(s, 0.6) * 0.6, l)                  // teal night
        : l > 0.8 ? (190, Math.Min(s, 0.5) * 0.35, l)               // cool white text
        : s < 0.35 ? (196, s * 0.7, l)                              // misty grey
        : (318, Math.Min(1, s * 0.75), Math.Min(l, 0.7)),           // fairy pink glow
        (52, 0.9), (160, 0.85));                                    // star-yellow accent, mint done

    /// <summary>A background: the theme's dark gradient, a soft glow from above and a faint original motif.</summary>
    static void Draw(DrawingContext ctx, Rect b, string id)
    {
        Color P(string hex) => Look.Parse(hex);
        ctx.FillRectangle(new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new(P("#0B1A21"), 0), new(P("#071116"), 1) },
        }, new Rect(b.Size));
        ctx.FillRectangle(new RadialGradientBrush
        {
            Center = new RelativePoint(0.5, -0.25, RelativeUnit.Relative), GradientOrigin = new RelativePoint(0.5, -0.25, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(0.75, RelativeUnit.Relative), RadiusY = new RelativeScalar(0.75, RelativeUnit.Relative),
            GradientStops = { new(P("#2239C6FF"), 0), new(P("#0039C6FF"), 1) },
        }, new Rect(b.Size));
        var line = new Pen(new SolidColorBrush(P("#0F39C6FF")), 1);
        var accent = new Pen(new SolidColorBrush(P("#14FF9A3C")), 1);
        const double step = 160;
        for (double cy = 0; cy < b.Height + step; cy += step)
            for (double cx = ((int)(cy / step) % 2) * step / 2; cx < b.Width + step; cx += step)
            {
                var c = new Point(cx, cy);
                switch (id)
                {
                    case "timeworn":  // a clock face: a ring, twelve ticks and a small centre
                        ctx.DrawEllipse(null, line, c, 44, 44);
                        for (int k = 0; k < 12; k++)
                        {
                            double a = k * Math.PI / 6, r0 = k % 3 == 0 ? 34 : 38;
                            ctx.DrawLine(line, new Point(cx + Math.Cos(a) * r0, cy + Math.Sin(a) * r0), new Point(cx + Math.Cos(a) * 44, cy + Math.Sin(a) * 44));
                        }
                        ctx.DrawEllipse(null, accent, c, 4, 4);
                        break;
                    case "hearthwood":  // a leaf with its vein, turned a little
                        var g = new StreamGeometry();
                        using (var k = g.Open())
                        {
                            k.BeginFigure(new Point(cx - 30, cy + 18), false);
                            k.QuadraticBezierTo(new Point(cx - 6, cy - 34), new Point(cx + 30, cy - 18));
                            k.QuadraticBezierTo(new Point(cx + 6, cy + 34), new Point(cx - 30, cy + 18));
                            k.BeginFigure(new Point(cx - 30, cy + 18), false);
                            k.LineTo(new Point(cx + 18, cy - 10));
                        }
                        ctx.DrawGeometry(null, line, g);
                        ctx.DrawEllipse(null, accent, new Point(cx + step / 2, cy + step / 2), 3, 3);
                        break;
                    default:  // a small light with four short rays, and a dot between them
                        ctx.DrawEllipse(null, line, c, 7, 7);
                        for (int k = 0; k < 4; k++)
                        {
                            double a = k * Math.PI / 2 + Math.PI / 4;
                            ctx.DrawLine(line, new Point(cx + Math.Cos(a) * 12, cy + Math.Sin(a) * 12), new Point(cx + Math.Cos(a) * 22, cy + Math.Sin(a) * 22));
                        }
                        ctx.DrawEllipse(null, accent, new Point(cx + step / 2, cy + step / 2), 2.5, 2.5);
                        break;
                }
            }
    }

    /// <summary>The title bar's emblem for a theme (original line drawings).</summary>
    static Control Emblem(double width, string id)
    {
        string data = id switch
        {
            "timeworn" => "M32 2a18 18 0 1 0 0.01 0z M32 6v4 M32 34v4 M14 20h4 M46 20h4 M32 20 32 10 M32 20 40 25",
            "hearthwood" => "M8 34Q20 -2 56 6Q44 42 8 34z M8 34 42 14",
            _ => "M32 20m-6 0a6 6 0 1 0 12 0a6 6 0 1 0-12 0 M22 10 12 2 M42 10 52 2 M22 30 12 38 M42 30 52 38",
        };
        var p = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(data), Stroke = Ui.Brush("Glow"), StrokeThickness = 2.4, Stretch = Stretch.Uniform, Width = width * 0.62, Height = width * 0.62 };
        var dot = new Ellipse { Width = width * 0.1, Height = width * 0.1, Fill = Ui.Brush("Orange"), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom };
        return new Grid { Children = { p, dot }, Width = width, Height = width * 0.62 };
    }
}
