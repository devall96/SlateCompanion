using SkiaSharp;

namespace SlateCompanion.Totk;

/// <summary>Tears of the Kingdom textures (BNTX, ASTC or BC) into RGBA pixels and image files.</summary>
public static class TotkTex
{
    static (int bw, int bh)? AstcBlock(int kind) => kind switch
    {
        0x2D => (4, 4), 0x2E => (5, 4), 0x2F => (5, 5), 0x30 => (6, 5), 0x31 => (6, 6), 0x32 => (8, 5), 0x33 => (8, 6), 0x34 => (8, 8),
        0x35 => (10, 5), 0x36 => (10, 6), 0x37 => (10, 8), 0x38 => (10, 10), 0x39 => (12, 10), 0x3A => (12, 12), _ => null,
    };

    /// <summary>An ASTC texture's blocks in row-major order (16 bytes each), with its block size; null for other formats.</summary>
    public static (byte[] blocks, int bw, int bh, bool srgb)? AstcBlocks(GameAssets.Texture t)
    {
        if (AstcBlock(t.Kind) is not { } blk) return null;
        int ew = (t.Width + blk.bw - 1) / blk.bw, eh = (t.Height + blk.bh - 1) / blk.bh;
        var lin = new byte[ew * eh * 16];
        if (t.TileMode != 0) Buffer.BlockCopy(t.Data, 0, lin, 0, Math.Min(lin.Length, t.Data.Length));
        else
            for (int y = 0; y < eh; y++)
                for (int x = 0; x < ew; x++)
                {
                    int src = GameAssets.SwizzledOffset(x, y, ew, 16, t.BlockHeightLog2, t.Ounce);
                    if (src + 16 <= t.Data.Length) Buffer.BlockCopy(t.Data, src, lin, (y * ew + x) * 16, 16);
                }
        return (lin, blk.bw, blk.bh, (t.Format & 0xFF) == 6);
    }

    /// <summary>RGBA8 pixels of a texture (ASTC here, the BC and plain formats through GameAssets).</summary>
    public static byte[] Rgba(GameAssets.Texture t, bool parallel = false)
    {
        if (AstcBlocks(t) is not { } a) return GameAssets.DecodeRgba(t);
        return parallel ? Astc.DecodeParallel(a.blocks, t.Width, t.Height, a.bw, a.bh, a.srgb) : Astc.Decode(a.blocks, t.Width, t.Height, a.bw, a.bh, a.srgb);
    }

    /// <summary>The first texture of a .bntx(.zs) file, decoded.</summary>
    public static (byte[] rgba, int w, int h)? Load(TotkFiles f, string path, bool parallel = false)
    {
        if (!f.Exists(path)) return null;
        var tex = GameAssets.Textures(f.Read(path)).FirstOrDefault();
        return tex == null ? null : (Rgba(tex, parallel), tex.Width, tex.Height);
    }

    /// <summary>Saves pixels as PNG (with alpha), JPEG or WebP, scaled to fit <paramref name="maxSide"/> if given.</summary>
    public static void Save(byte[] rgba, int w, int h, string file, int maxSide = 0, int quality = 88)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var ext = Path.GetExtension(file).ToLowerInvariant();
        bool opaque = ext is ".jpg" or ".jpeg";
        using var src = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        System.Runtime.InteropServices.Marshal.Copy(rgba, 0, src.GetPixels(), rgba.Length);
        SKBitmap img = src;
        SKBitmap? scaled = null;
        if (maxSide > 0 && Math.Max(w, h) > maxSide)
        {
            double s = (double)maxSide / Math.Max(w, h);
            scaled = src.Resize(new SKImageInfo(Math.Max(1, (int)(w * s)), Math.Max(1, (int)(h * s)), SKColorType.Rgba8888, SKAlphaType.Unpremul), new SKSamplingOptions(SKCubicResampler.Mitchell));
            img = scaled;
        }
        using var image = SKImage.FromBitmap(img);
        using var data = image.Encode(opaque ? SKEncodedImageFormat.Jpeg : ext == ".webp" ? SKEncodedImageFormat.Webp : SKEncodedImageFormat.Png, quality);
        File.WriteAllBytes(file, data.ToArray());
        scaled?.Dispose();
    }
}
