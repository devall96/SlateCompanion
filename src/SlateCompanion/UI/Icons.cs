using Avalonia.Media;
using Avalonia.Media.Imaging;
using SkiaSharp;

namespace SlateCompanion.UI;

/// <summary>
/// Icons extracted from the player's game files (gamemap/icons/*.png, built by MapBuilder). The game draws most map
/// icons as white masks it tints; here they're tinted once per colour and cached, with a dark outline copy for contrast.
/// </summary>
public static class Icons
{
    static readonly Dictionary<(string, uint), Bitmap?> tinted = [];
    static readonly Dictionary<string, Bitmap?> plain = [];

    public static string Folder => Path.Combine(App.MapBuilder.Folder, "icons");
    public static bool Available => !Program.Demo && App.MapBuilder.State == "ready" && Directory.Exists(Folder);

    /// <summary>
    /// Forget the icons (the game files were built again). They aren't disposed: screens built earlier may still be
    /// showing them, and drawing a disposed bitmap throws on every frame; the GC frees them once nothing shows them.
    /// </summary>
    public static void Reset()
    {
        tinted.Clear(); plain.Clear();
    }

    /// <summary>The icon as the game stores it (for icons with their own light tile and dark symbol).</summary>
    public static Bitmap? Plain(string name)
    {
        if (plain.TryGetValue(name, out var b)) return b;
        var path = Path.Combine(Folder, name + ".png");
        try { b = File.Exists(path) ? new Bitmap(path) : null; } catch (Exception) { b = null; }
        return plain[name] = b;
    }

    /// <summary>The mask filled with one colour, keeping its alpha.</summary>
    public static Bitmap? Tinted(string name, Color color)
    {
        var key = (name, color.ToUInt32());
        if (tinted.TryGetValue(key, out var b)) return b;
        b = null;
        var path = Path.Combine(Folder, name + ".png");
        if (File.Exists(path))
        {
            try
            {
                using var src = SKBitmap.Decode(path);
                using var dst = new SKBitmap(new SKImageInfo(src.Width, src.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
                for (int y = 0; y < src.Height; y++)
                    for (int x = 0; x < src.Width; x++)
                    {
                        var s = src.GetPixel(x, y);
                        dst.SetPixel(x, y, new SKColor(color.R, color.G, color.B, (byte)(s.Alpha * color.A / 255)));
                    }
                using var data = dst.Encode(SKEncodedImageFormat.Png, 100);
                b = new Bitmap(new MemoryStream(data.ToArray()));
            }
            catch (Exception) { b = null; }
        }
        return tinted[key] = b;
    }

    public static Bitmap? Outline(string name) => Tinted(name, Color.FromArgb(200, 0, 0, 0));

    /// <summary>
    /// For the few map layers the game has no icon for (memory spots, Great Fairy fountains): one of the app's own
    /// line glyphs (a 32×32 SVG path) drawn into a 64-pixel bitmap, so it sits on the map like the game's icons.
    /// </summary>
    public static Bitmap? Drawn(string svgPath, Color color, float width = 3.6f)
    {
        var key = ("drawn:" + svgPath + width, color.ToUInt32());
        if (tinted.TryGetValue(key, out var b)) return b;
        try
        {
            using var path = SKPath.ParseSvgPathData(svgPath);
            using var surface = SKSurface.Create(new SKImageInfo(64, 64, SKColorType.Rgba8888, SKAlphaType.Premul));
            var c = surface.Canvas;
            c.Clear(SKColors.Transparent);
            c.Scale(2);
            using var paint = new SKPaint
            {
                IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = width, StrokeCap = SKStrokeCap.Round,
                StrokeJoin = SKStrokeJoin.Round, Color = new SKColor(color.R, color.G, color.B, color.A),
            };
            c.DrawPath(path, paint);
            using var img = surface.Snapshot();
            using var data = img.Encode(SKEncodedImageFormat.Png, 100);
            b = new Bitmap(new MemoryStream(data.ToArray()));
        }
        catch (Exception) { b = null; }
        return tinted[key] = b;
    }

    /// <summary>The dark edge drawn behind a <see cref="Drawn"/> icon. Map pins pass a thinner width so they don't
    /// look bold next to the game's stamp icons, which have only a slim edge.</summary>
    public static Bitmap? DrawnOutline(string svgPath, float width = 6.5f) => Drawn(svgPath, Color.FromArgb(200, 0, 0, 0), width);

    /// <summary>
    /// A line glyph baked onto a padded, light rounded tile with a slim dark edge, all in one 64px bitmap so pins
    /// need no custom background drawing. The cache key includes the tile, edge and inset as well as the path, ink
    /// and stroke, and uses its own prefix so it can never collide with a transparent <see cref="Drawn"/> glyph.
    /// </summary>
    public static Bitmap? DrawnTiled(string svgPath, Color ink, float width, Color tile, Color edge, float inset)
    {
        var key = ($"tiled:{svgPath}|{width}|{tile.ToUInt32()}|{edge.ToUInt32()}|{inset}", ink.ToUInt32());
        if (tinted.TryGetValue(key, out var b)) return b;
        try
        {
            using var path = SKPath.ParseSvgPathData(svgPath);
            using var surface = SKSurface.Create(new SKImageInfo(64, 64, SKColorType.Rgba8888, SKAlphaType.Premul));
            var c = surface.Canvas;
            c.Clear(SKColors.Transparent);
            var rect = new SKRect(inset, inset, 64 - inset, 64 - inset);
            using (var fill = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = new SKColor(tile.R, tile.G, tile.B, tile.A) })
                c.DrawRoundRect(rect, 8, 8, fill);
            using (var border = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = Math.Max(1f, inset / 3f), Color = new SKColor(edge.R, edge.G, edge.B, edge.A) })
                c.DrawRoundRect(rect, 8, 8, border);
            c.Scale(2);
            using var paint = new SKPaint
            {
                IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = width, StrokeCap = SKStrokeCap.Round,
                StrokeJoin = SKStrokeJoin.Round, Color = new SKColor(ink.R, ink.G, ink.B, ink.A),
            };
            c.DrawPath(path, paint);
            using var img = surface.Snapshot();
            using var data = img.Encode(SKEncodedImageFormat.Png, 100);
            b = new Bitmap(new MemoryStream(data.ToArray()));
        }
        catch (Exception) { b = null; }
        return tinted[key] = b;
    }
}
