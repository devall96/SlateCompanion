using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace SlateCompanion.Totk;

/// <summary>
/// Read-only access to the player's own Tears of the Kingdom game files: the TOTK PC recomp's install (one
/// romfs/romfs.bin with romfs/index.json) or an extracted romfs folder. Files ending in .zs are zstd, most with one of
/// the game's own dictionaries (Pack/ZsDic.pack.zs). Nothing here writes game files.
/// </summary>
public sealed class TotkFiles : IDisposable
{
    readonly string? bin;                                   // romfs.bin (recomp) or null (folder)
    readonly string root;                                   // the romfs folder
    readonly Dictionary<string, (long off, int size)>? index;
    readonly ThreadLocal<FileStream?> streams;
    Dictionary<string, byte[]>? dicts;
    readonly Lock gate = new();

    public string Root => root;

    TotkFiles(string root, string? bin, Dictionary<string, (long, int)>? index)
    {
        this.root = root; this.bin = bin; this.index = index;
        streams = new ThreadLocal<FileStream?>(() => bin == null ? null : new FileStream(bin, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1, FileOptions.RandomAccess), true);
    }

    /// <summary>Game files at <paramref name="path"/>: a TOTK recomp install folder, its romfs folder, or an extracted romfs.</summary>
    public static TotkFiles? Open(string? path)
    {
        var romfs = FindRomfs(path);
        if (romfs == null) return null;
        var bin = Path.Combine(romfs, "romfs.bin");
        if (File.Exists(bin) && File.Exists(Path.Combine(romfs, "index.json")))
        {
            var idx = new Dictionary<string, (long, int)>(310_000, StringComparer.Ordinal);
            using var f = File.OpenRead(Path.Combine(romfs, "index.json"));
            using var doc = JsonDocument.Parse(f);
            foreach (var e in doc.RootElement.GetProperty("files").EnumerateArray())
                idx[e.GetProperty("path").GetString()!] = (e.GetProperty("offset").GetInt64(), e.GetProperty("size").GetInt32());
            return new TotkFiles(romfs, bin, idx);
        }
        return new TotkFiles(romfs, null, null);
    }

    /// <summary>
    /// Longshot's game files (Ocarina of Time's remake, the same engine): its launcher keeps an index of the player's
    /// own .nup (builds/*/data/longshot_romfs.idx) and the game reads the files in place, so they are read the same way
    /// here. <paramref name="path"/> is the install, a build folder, or the index itself.
    /// </summary>
    public static TotkFiles? OpenLongshot(string? path)
    {
        var idx = FindLongshotIndex(path);
        if (idx == null) return null;
        var d = File.ReadAllBytes(idx);
        if (d.Length < 0x41 || Encoding.ASCII.GetString(d, 0, 4) != "LSRI") return null;
        long count = BinaryPrimitives.ReadInt64LittleEndian(d.AsSpan(8));
        int plen = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(0x38));
        if (plen <= 0 || 0x40 + plen >= d.Length) return null;
        var nup = Encoding.UTF8.GetString(d, 0x40, plen);
        // (the path is padded with zeros to a multiple of 8, however long it is)
        long e0 = (0x40 + plen + 7) & ~7L, names = e0 + count * 32;
        if (count <= 0 || names > d.Length || !File.Exists(nup)) return null;
        var map = new Dictionary<string, (long, int)>((int)count, StringComparer.Ordinal);
        for (long i = 0; i < count; i++)
        {
            var r = d.AsSpan((int)(e0 + i * 32), 32);
            long off = BinaryPrimitives.ReadInt64LittleEndian(r);
            long size = BinaryPrimitives.ReadInt64LittleEndian(r[8..]);
            uint no = BinaryPrimitives.ReadUInt32LittleEndian(r[24..]), nl = BinaryPrimitives.ReadUInt16LittleEndian(r[28..]);
            // (r[30]: how it is stored; only files stored as they are can be read in place)
            if (r[30] != 0 || names + no + nl > d.Length || size > int.MaxValue) continue;
            map[Encoding.UTF8.GetString(d, (int)(names + no), (int)nl)] = (off, (int)size);
        }
        return new TotkFiles(Path.GetDirectoryName(idx)!, nup, map);
    }

    /// <summary>Longshot's index of the player's .nup under a path (or null).</summary>
    public static string? FindLongshotIndex(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (File.Exists(path)) return Path.GetFileName(path) == "longshot_romfs.idx" ? path : null;
        if (!Directory.Exists(path)) return null;
        foreach (var c in new[] { Path.Combine(path, "data"), Path.Combine(path, "builds", "default", "data") })
            if (File.Exists(Path.Combine(c, "longshot_romfs.idx"))) return Path.Combine(c, "longshot_romfs.idx");
        var builds = Path.Combine(path, "builds");
        return Directory.Exists(builds)
            ? Directory.EnumerateDirectories(builds).Select(b => Path.Combine(b, "data", "longshot_romfs.idx")).Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault()
            : null;
    }

    /// <summary>The romfs folder under a path the player chose (or null).</summary>
    public static string? FindRomfs(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (File.Exists(path)) path = Path.GetDirectoryName(path);  // (the totk program was picked)
        if (path == null || !Directory.Exists(path)) return null;
        foreach (var c in new[] { path, Path.Combine(path, "romfs") })
        {
            if (File.Exists(Path.Combine(c, "romfs.bin")) && File.Exists(Path.Combine(c, "index.json"))) return c;
            if (File.Exists(Path.Combine(c, "Pack", "ZsDic.pack.zs"))) return c;
        }
        return null;
    }

    public bool Exists(string p) => index != null ? index.ContainsKey(p) : File.Exists(Path.Combine(root, p));

    public IEnumerable<string> List(string prefix)
    {
        if (index != null) return index.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal));
        var dir = Path.Combine(root, prefix.TrimEnd('/'));
        var baseDir = Path.GetDirectoryName(dir) ?? root;
        if (Directory.Exists(dir)) return Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(root, f).Replace('\\', '/'));
        if (!Directory.Exists(baseDir)) return [];
        return Directory.EnumerateFiles(baseDir, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(root, f).Replace('\\', '/'))
            .Where(k => k.StartsWith(prefix, StringComparison.Ordinal));
    }

    /// <summary>
    /// The path of a file the game names by the update that last changed it, "&lt;name&gt;.Product.&lt;number&gt;&lt;ending&gt;":
    /// each update has its own numbers (Mals/USen is Product.142 in 1.4.3 and Product.121 in 1.2.1). When there are several,
    /// the highest number, the newest, is taken. Null when there is none.
    /// </summary>
    public string? FindVersioned(string name, string ending) => Newest(List(name + ".Product.").Where(p => p.EndsWith(ending, StringComparison.Ordinal) && ProductNumber(p[name.Length..^ending.Length]) >= 0));

    /// <summary>The path <see cref="FindVersioned"/> finds; a missing file is an error that names it.</summary>
    public string Versioned(string name, string ending) => FindVersioned(name, ending) ?? throw new FileNotFoundException($"Not in the game files: {name}.Product.*{ending}");

    /// <summary>Of files that differ in their Product number, the one with the highest (the same one whatever the order they're listed in).</summary>
    public static string? Newest(IEnumerable<string> paths) =>
        paths.OrderByDescending(p => System.Text.RegularExpressions.Regex.Match(p, @"\.Product\.\d+") is { Success: true } m ? ProductNumber(m.Value) : -1).ThenBy(p => p, StringComparer.Ordinal).FirstOrDefault();

    /// <summary>The number of ".Product.142" (-1: anything else).</summary>
    static int ProductNumber(string s) => s.StartsWith(".Product.", StringComparison.Ordinal) && int.TryParse(s[".Product.".Length..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : -1;

    public byte[] Raw(string p)
    {
        if (index == null) return File.ReadAllBytes(Path.Combine(root, p));
        if (!index.TryGetValue(p, out var e)) throw new FileNotFoundException("Not in the game files: " + p);
        var s = streams.Value!;
        var buf = new byte[e.size];
        lock (s)
        {
            s.Position = e.off;
            s.ReadExactly(buf);
        }
        return buf;
    }

    /// <summary>A file, unpacked if it's zstd (.zs).</summary>
    public byte[] Read(string p)
    {
        var b = Raw(p);
        if (!p.EndsWith(".zs", StringComparison.Ordinal)) return b;
        return Zstd(b, FrameDictId(b) != 0 ? DictFor(p) : null);   // (the game's dictionaries only for a frame that names one)
    }

    byte[]? DictFor(string p)
    {
        if (p.EndsWith("ZsDic.pack.zs", StringComparison.Ordinal)) return null;
        lock (gate)
        {
            if (dicts == null)
            {
                var pack = Zstd(Raw("Pack/ZsDic.pack.zs"), null);
                dicts = GameAssets.Sarc(pack);
            }
        }
        string name = p.EndsWith(".bcett.byml.zs", StringComparison.Ordinal) ? "bcett.byml.zsdic" : p.EndsWith(".pack.zs", StringComparison.Ordinal) ? "pack.zsdic" : "zs.zsdic";
        return dicts.GetValueOrDefault(name);
    }

    static byte[] Zstd(byte[] src, byte[]? dict)
    {
        // the frame's dictionary id says whether it needs one: a frame without one decompresses without
        using var d = new ZstdSharp.Decompressor();
        if (dict != null && FrameDictId(src) != 0) d.LoadDictionary(dict);
        return d.Unwrap(src).ToArray();
    }

    static uint FrameDictId(byte[] f)
    {
        if (f.Length < 6 || BinaryPrimitives.ReadUInt32LittleEndian(f) != 0xFD2FB528) return 0;
        int fhd = f[4];
        int didSize = (fhd & 3) switch { 0 => 0, 1 => 1, 2 => 2, _ => 4 };
        bool single = (fhd & 0x20) != 0;
        int at = 5 + (single ? 0 : 1);
        if (at + didSize > f.Length) return 0;
        return didSize switch { 0 => 0, 1 => f[at], 2 => BinaryPrimitives.ReadUInt16LittleEndian(f.AsSpan(at)), _ => BinaryPrimitives.ReadUInt32LittleEndian(f.AsSpan(at)) };
    }

    public void Dispose()
    {
        foreach (var s in streams.Values) s?.Dispose();
        streams.Dispose();
    }
}

/// <summary>MurmurHash3 (x86, 32-bit, seed 0): how the game names its save data.</summary>
public static class Mm3
{
    public static uint Hash(string s) => Hash(Encoding.UTF8.GetBytes(s));

    public static uint Hash(ReadOnlySpan<byte> d)
    {
        const uint c1 = 0xcc9e2d51, c2 = 0x1b873593;
        uint h = 0;
        int n = d.Length / 4;
        for (int i = 0; i < n; i++)
        {
            uint k = BinaryPrimitives.ReadUInt32LittleEndian(d[(i * 4)..]);
            k *= c1; k = (k << 15) | (k >> 17); k *= c2;
            h ^= k; h = (h << 13) | (h >> 19); h = h * 5 + 0xe6546b64;
        }
        uint t = 0;
        var tail = d[(n * 4)..];
        for (int i = tail.Length - 1; i >= 0; i--) t = (t << 8) | tail[i];
        if (tail.Length > 0) { t *= c1; t = (t << 15) | (t >> 17); t *= c2; h ^= t; }
        h ^= (uint)d.Length;
        h ^= h >> 16; h *= 0x85ebca6b; h ^= h >> 13; h *= 0xc2b2ae35; h ^= h >> 16;
        return h;
    }
}

/// <summary>
/// BYML (versions 2-7, either byte order), the game's data format: dictionaries become
/// Dictionary&lt;string, object?&gt;, arrays List&lt;object?&gt;, hash maps Dictionary&lt;ulong, object?&gt;.
/// </summary>
public static class Byml
{
    public static object? Parse(byte[] b)
    {
        if (b.Length < 16) throw new InvalidDataException("not BYML");
        bool le = b[0] == (byte)'Y' && b[1] == (byte)'B';
        if (!le && !(b[0] == (byte)'B' && b[1] == (byte)'Y')) throw new InvalidDataException("not BYML");
        var r = new Reader(b, le);
        return r.Root();
    }

    sealed class Reader(byte[] b, bool le)
    {
        string[] keys = [], strs = [];
        uint U32(int at) => le ? BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(at)) : BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at));
        int Count(int at) => le ? (int)(U32(at) >> 8) : (int)(U32(at) & 0xFFFFFF);

        string[] Table(int off)
        {
            if (off == 0) return [];
            int n = Count(off);
            var o = new string[n];
            for (int i = 0; i < n; i++)
            {
                int s = off + (int)U32(off + 4 + 4 * i);
                int e = Array.IndexOf(b, (byte)0, s);
                o[i] = Encoding.UTF8.GetString(b, s, e - s);
            }
            return o;
        }

        public object? Root()
        {
            keys = Table((int)U32(4));
            strs = Table((int)U32(8));
            int root = (int)U32(12);
            return root == 0 ? null : Node(root);
        }

        object? Value(int type, uint v)
        {
            switch (type)
            {
                case 0xA0: return strs[v];
                case 0xA1: { int n = (int)U32((int)v); return b.AsSpan((int)v + 4, n).ToArray(); }
                case 0xA2: { int n = (int)U32((int)v); return b.AsSpan((int)v + 8, n).ToArray(); }
                case 0xD0: return v != 0;
                case 0xD1: return unchecked((int)v);
                case 0xD2: return BitConverter.UInt32BitsToSingle(v);
                case 0xD3: return v;
                case 0xD4: return le ? BinaryPrimitives.ReadInt64LittleEndian(b.AsSpan((int)v)) : BinaryPrimitives.ReadInt64BigEndian(b.AsSpan((int)v));
                case 0xD5: return le ? BinaryPrimitives.ReadUInt64LittleEndian(b.AsSpan((int)v)) : BinaryPrimitives.ReadUInt64BigEndian(b.AsSpan((int)v));
                case 0xD6: return BitConverter.Int64BitsToDouble(le ? BinaryPrimitives.ReadInt64LittleEndian(b.AsSpan((int)v)) : BinaryPrimitives.ReadInt64BigEndian(b.AsSpan((int)v)));
                case 0xFF: return null;
                default: return Node((int)v);
            }
        }

        object? Node(int off)
        {
            int t = b[off];
            int n = Count(off);
            switch (t)
            {
                case 0xC0:
                    {
                        var list = new List<object?>(n);
                        int vals = off + 4 + ((n + 3) & ~3);
                        for (int i = 0; i < n; i++) list.Add(Value(b[off + 4 + i], U32(vals + 4 * i)));
                        return list;
                    }
                case 0xC1:
                    {
                        var d = new Dictionary<string, object?>(n, StringComparer.Ordinal);
                        for (int i = 0; i < n; i++)
                        {
                            int e = off + 4 + 8 * i;
                            uint k = U32(e);
                            int key = le ? (int)(k & 0xFFFFFF) : (int)(k >> 8);
                            d[keys[key]] = Value(b[e + 3], U32(e + 4));
                        }
                        return d;
                    }
                case 0x20:
                case 0x21:
                    {
                        int w = t == 0x20 ? 4 : 8;
                        var d = new Dictionary<ulong, object?>(n);
                        int types = off + 4 + n * (w + 4);
                        for (int i = 0; i < n; i++)
                        {
                            int e = off + 4 + i * (w + 4);
                            ulong h = w == 4 ? U32(e) : (le ? BinaryPrimitives.ReadUInt64LittleEndian(b.AsSpan(e)) : BinaryPrimitives.ReadUInt64BigEndian(b.AsSpan(e)));
                            d[h] = Value(b[types + i], U32(e + w));
                        }
                        return d;
                    }
                default:
                    throw new InvalidDataException($"BYML node 0x{t:X2} at 0x{off:X}");
            }
        }
    }

    // small helpers for reading parsed trees
    public static Dictionary<string, object?>? Dict(object? o) => o as Dictionary<string, object?>;
    public static List<object?> List(object? o) => o as List<object?> ?? [];
    public static string? Str(object? o, string key) => Dict(o)?.GetValueOrDefault(key) as string;
    public static object? Get(object? o, string key) => Dict(o)?.GetValueOrDefault(key);
    public static double Num(object? o) => o switch { int i => i, uint u => u, float f => f, double d => d, long l => l, ulong ul => ul, _ => 0 };
    public static long Int(object? o) => o switch { int i => i, uint u => u, long l => l, ulong ul => (long)ul, float f => (long)f, _ => 0 };
}
