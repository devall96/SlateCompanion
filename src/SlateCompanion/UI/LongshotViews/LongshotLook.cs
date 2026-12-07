using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;

namespace SlateCompanion.UI.LongshotViews;

/// <summary>
/// Ocarina of Time's look, "Timeworn": an original design, not taken from the game. Night indigo with a clock-gold
/// glow. It maps the Sheikah palette like Tears of the Kingdom's Zonai look, and draws its own background (faint
/// clock faces) and title emblem.
/// </summary>
public static class LongshotLook
{
    public const string Name = "Timeworn";

    // The Sheikah palette: backgrounds and lines are dark blues, text near-white blue, muted text greyish blue, the
    // glow a bright cyan, accents orange, "done" green. Timeworn moves those families and keeps lightness.
    public static Color Map(Color c)
    {
        var hsl = c.ToHsl();
        double h = hsl.H, s = hsl.S, l = hsl.L;
        if (s < 0.06) return c;
        if (h >= 175 && h <= 230)
            (h, s, l) = l < 0.24 ? (246, Math.Min(s, 0.6) * 0.55, l * 1.02)   // night indigo stone
                : l > 0.8 ? (44, Math.Min(s, 0.6) * 0.45, l)                   // parchment text
                : s < 0.35 ? (236, s * 0.6, l)                                 // muted lavender grey
                : (43, Math.Min(1, s * 0.85), Math.Min(l, 0.62));              // clock gold glow
        else if (h >= 12 && h < 48) { h = 200; s = Math.Min(1, s) * 0.75; }   // sky-blue accent
        else if (h >= 140 && h < 175) { h = 150; s *= 0.8; }                   // jade "done"
        return HslColor.ToRgb(h, Math.Clamp(s, 0, 1), Math.Clamp(l, 0, 1), c.A / 255.0);
    }

    /// <summary>The background: a dark gradient, a soft glow from above and faint clock faces.</summary>
    public static void Background(DrawingContext ctx, Rect b)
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
                // a clock face: a ring, twelve ticks and a small centre
                var c = new Point(cx, cy);
                ctx.DrawEllipse(null, line, c, 44, 44);
                for (int k = 0; k < 12; k++)
                {
                    double a = k * Math.PI / 6, r0 = k % 3 == 0 ? 34 : 38;
                    ctx.DrawLine(line, new Point(cx + Math.Cos(a) * r0, cy + Math.Sin(a) * r0), new Point(cx + Math.Cos(a) * 44, cy + Math.Sin(a) * 44));
                }
                ctx.DrawEllipse(null, accent, c, 4, 4);
            }
    }

    /// <summary>The title bar's emblem: an original clock line drawing.</summary>
    public static Control Emblem(double width)
    {
        var p = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M32 2a18 18 0 1 0 0.01 0z M32 6v4 M32 34v4 M14 20h4 M46 20h4 M32 20 32 10 M32 20 40 25"),
            Stroke = Ui.Brush("Glow"), StrokeThickness = 2.4, Stretch = Stretch.Uniform, Width = width * 0.62, Height = width * 0.62,
        };
        var dot = new Ellipse { Width = width * 0.1, Height = width * 0.1, Fill = Ui.Brush("Orange"), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom };
        return new Grid { Children = { p, dot }, Width = width, Height = width * 0.62 };
    }
}
