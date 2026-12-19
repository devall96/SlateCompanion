namespace SlateCompanion.Totk;

/// <summary>
/// An ASTC decoder (LDR, 2D), written from the Khronos ASTC specification, for the textures of Tears of the
/// Kingdom's game files (the map, icons and compendium photos are ASTC 4x4 to 12x12). HDR blocks, which the game's UI
/// doesn't use, come out magenta, as the specification asks for an error block.
/// </summary>
public static class Astc
{
    /// <summary>RGBA8 pixels of a w x h image from its blocks in row-major order (16 bytes each).</summary>
    public static byte[] Decode(ReadOnlySpan<byte> blocks, int w, int h, int bw, int bh, bool srgb)
    {
        var px = new byte[w * h * 4];
        int bx = (w + bw - 1) / bw, by = (h + bh - 1) / bh;
        var tmp = new byte[bw * bh * 4];
        for (int y = 0; y < by; y++)
            for (int x = 0; x < bx; x++)
            {
                int at = (y * bx + x) * 16;
                if (at + 16 > blocks.Length) return px;
                DecodeBlock(blocks.Slice(at, 16), bw, bh, srgb, tmp);
                for (int ty = 0; ty < bh; ty++)
                {
                    int py = y * bh + ty;
                    if (py >= h) break;
                    int n = Math.Min(bw, w - x * bw);
                    Buffer.BlockCopy(tmp, ty * bw * 4, px, (py * w + x * bw) * 4, n * 4);
                }
            }
        return px;
    }

    /// <summary>Decodes rows of blocks [y0, y1) in parallel into a w x h image (for the big map squares).</summary>
    public static byte[] DecodeParallel(byte[] blocks, int w, int h, int bw, int bh, bool srgb)
    {
        var px = new byte[w * h * 4];
        int bx = (w + bw - 1) / bw, by = (h + bh - 1) / bh;
        Parallel.For(0, by, () => new byte[bw * bh * 4], (y, _, tmp) =>
        {
            for (int x = 0; x < bx; x++)
            {
                int at = (y * bx + x) * 16;
                if (at + 16 > blocks.Length) break;
                DecodeBlock(blocks.AsSpan(at, 16), bw, bh, srgb, tmp);
                for (int ty = 0; ty < bh; ty++)
                {
                    int py = y * bh + ty;
                    if (py >= h) break;
                    int n = Math.Min(bw, w - x * bw);
                    Buffer.BlockCopy(tmp, ty * bw * 4, px, (py * w + x * bw) * 4, n * 4);
                }
            }
            return tmp;
        }, _ => { });
        return px;
    }

    static void Error(byte[] o, int n)
    {
        for (int i = 0; i < n; i++) { o[i * 4] = 255; o[i * 4 + 1] = 0; o[i * 4 + 2] = 255; o[i * 4 + 3] = 255; }
    }

    static int Bits(ReadOnlySpan<byte> b, int start, int count)
    {
        int v = 0;
        for (int i = 0; i < count; i++)
        {
            int p = start + i;
            v |= ((b[p >> 3] >> (p & 7)) & 1) << i;
        }
        return v;
    }

    static readonly int[] ColorLevels = [2, 3, 4, 5, 6, 8, 10, 12, 16, 20, 24, 32, 40, 48, 64, 80, 96, 128, 160, 192, 256];

    /// <summary>The bits, trits and quints of a range of <paramref name="levels"/> values.</summary>
    static (int bits, int trits, int quints) Shape(int levels) => levels switch
    {
        2 => (1, 0, 0), 3 => (0, 1, 0), 4 => (2, 0, 0), 5 => (0, 0, 1), 6 => (1, 1, 0), 8 => (3, 0, 0), 10 => (1, 0, 1),
        12 => (2, 1, 0), 16 => (4, 0, 0), 20 => (2, 0, 1), 24 => (3, 1, 0), 32 => (5, 0, 0), 40 => (3, 0, 1), 48 => (4, 1, 0),
        64 => (6, 0, 0), 80 => (4, 0, 1), 96 => (5, 1, 0), 128 => (7, 0, 0), 160 => (5, 0, 1), 192 => (6, 1, 0), 256 => (8, 0, 0),
        _ => (0, 0, 0),
    };

    static int SeqBits(int n, int levels)
    {
        var (b, t, q) = Shape(levels);
        return n * b + (t != 0 ? (8 * n + 4) / 5 : 0) + (q != 0 ? (7 * n + 2) / 3 : 0);
    }

    /// <summary>Integer sequence decoding: n values (trit or quint part, and low bits) from a bit stream.</summary>
    static void Bise(ReadOnlySpan<byte> src, int start, int n, int levels, Span<int> tq, Span<int> m)
    {
        var (b, t, q) = Shape(levels);
        int p = start;
        // (one set of buffers for the whole stream: stackalloc inside the loop would grow the stack with every group)
        Span<int> mm = stackalloc int[5];
        Span<int> tr = stackalloc int[5];
        Span<int> qu = stackalloc int[3];
        if (t != 0)
        {
            for (int i = 0; i < n; i += 5)
            {
                int T = 0;
                mm[0] = Bits(src, p, b); p += b; T |= Bits(src, p, 2); p += 2;
                mm[1] = Bits(src, p, b); p += b; T |= Bits(src, p, 2) << 2; p += 2;
                mm[2] = Bits(src, p, b); p += b; T |= Bits(src, p, 1) << 4; p += 1;
                mm[3] = Bits(src, p, b); p += b; T |= Bits(src, p, 2) << 5; p += 2;
                mm[4] = Bits(src, p, b); p += b; T |= Bits(src, p, 1) << 7; p += 1;
                Trits(T, tr);
                for (int k = 0; k < 5 && i + k < n; k++) { tq[i + k] = tr[k]; m[i + k] = mm[k]; }
            }
        }
        else if (q != 0)
        {
            for (int i = 0; i < n; i += 3)
            {
                int Q = 0;
                mm[0] = Bits(src, p, b); p += b; Q |= Bits(src, p, 3); p += 3;
                mm[1] = Bits(src, p, b); p += b; Q |= Bits(src, p, 2) << 3; p += 2;
                mm[2] = Bits(src, p, b); p += b; Q |= Bits(src, p, 2) << 5; p += 2;
                Quints(Q, qu);
                for (int k = 0; k < 3 && i + k < n; k++) { tq[i + k] = qu[k]; m[i + k] = mm[k]; }
            }
        }
        else
            for (int i = 0; i < n; i++) { tq[i] = 0; m[i] = Bits(src, p, b); p += b; }
    }

    static int Bit(int v, int i) => (v >> i) & 1;

    static void Trits(int T, Span<int> t)
    {
        int C, t4, t3, t2, t1, t0;
        if (((T >> 2) & 7) == 7)
        {
            C = (((T >> 5) & 7) << 2) | (T & 3);
            t4 = 2; t3 = 2;
        }
        else
        {
            C = T & 31;
            if (((T >> 5) & 3) == 3) { t4 = 2; t3 = Bit(T, 7); }
            else { t4 = Bit(T, 7); t3 = (T >> 5) & 3; }
        }
        if ((C & 3) == 3) { t2 = 2; t1 = Bit(C, 4); t0 = (Bit(C, 3) << 1) | (Bit(C, 2) & ~Bit(C, 3) & 1); }
        else if (((C >> 2) & 3) == 3) { t2 = 2; t1 = 2; t0 = C & 3; }
        else { t2 = Bit(C, 4); t1 = (C >> 2) & 3; t0 = (Bit(C, 1) << 1) | (Bit(C, 0) & ~Bit(C, 1) & 1); }
        t[0] = t0; t[1] = t1; t[2] = t2; t[3] = t3; t[4] = t4;
    }

    static void Quints(int Q, Span<int> q)
    {
        int C, q2, q1, q0;
        if (((Q >> 1) & 3) == 3 && ((Q >> 5) & 3) == 0)
        {
            q2 = (Bit(Q, 0) << 2) | ((Bit(Q, 4) & ~Bit(Q, 0) & 1) << 1) | (Bit(Q, 3) & ~Bit(Q, 0) & 1);
            q1 = 4; q0 = 4;
        }
        else
        {
            if (((Q >> 1) & 3) == 3) { q2 = 4; C = (((Q >> 3) & 3) << 3) | ((~(Q >> 5) & 3) << 1) | Bit(Q, 0); }
            else { q2 = (Q >> 5) & 3; C = Q & 31; }
            if ((C & 7) == 5) { q1 = 4; q0 = (C >> 3) & 3; }
            else { q1 = (C >> 3) & 3; q0 = C & 7; }
        }
        q[0] = q0; q[1] = q1; q[2] = q2;
    }

    static int UnquantColor(int levels, int tq, int m)
    {
        var (b, t, q) = Shape(levels);
        if (t == 0 && q == 0)
        {
            // bit replication to 8 bits
            int v = m << (8 - b), r = v;
            for (int s = b; s < 8; s += b) r |= v >> s;
            return r & 255;
        }
        int A = (m & 1) != 0 ? 0x1FF : 0, B = 0, C;
        int bb = Bit(m, 1), c = Bit(m, 2), d = Bit(m, 3), e = Bit(m, 4), f = Bit(m, 5);
        if (t != 0)
        {
            switch (b)
            {
                case 1: C = 204; break;
                case 2: C = 93; B = (bb << 8) | (bb << 4) | (bb << 2) | (bb << 1); break;
                case 3: C = 44; { int cb = (c << 1) | bb; B = (cb << 7) | (cb << 2) | cb; } break;
                case 4: C = 22; { int dcb = (d << 2) | (c << 1) | bb; B = (dcb << 6) | dcb; } break;
                case 5: C = 11; { int edcb = (e << 3) | (d << 2) | (c << 1) | bb; B = (edcb << 5) | (edcb >> 2); } break;
                default: C = 5; { int fedcb = (f << 4) | (e << 3) | (d << 2) | (c << 1) | bb; B = (fedcb << 4) | (fedcb >> 4); } break;
            }
        }
        else
        {
            switch (b)
            {
                case 1: C = 113; break;
                case 2: C = 54; B = (bb << 8) | (bb << 3) | (bb << 2); break;
                case 3: C = 26; { int cb = (c << 1) | bb; B = (cb << 7) | (cb << 1) | (cb >> 1); } break;
                case 4: C = 13; { int dcb = (d << 2) | (c << 1) | bb; B = (dcb << 6) | (dcb >> 1); } break;
                default: C = 6; { int edcb = (e << 3) | (d << 2) | (c << 1) | bb; B = (edcb << 5) | (edcb >> 3); } break;
            }
        }
        int T = tq * C + B;
        T ^= A;
        T = (A & 0x80) | (T >> 2);
        return T & 255;
    }

    static int UnquantWeight(int levels, int tq, int m)
    {
        var (b, t, q) = Shape(levels);
        int r;
        if (t == 0 && q == 0)
        {
            r = b switch
            {
                1 => m != 0 ? 63 : 0,
                2 => (m << 4) | (m << 2) | m,
                3 => (m << 3) | m,
                4 => (m << 2) | (m >> 2),
                _ => (m << 1) | (m >> 4),
            };
        }
        else if (b == 0)
            r = t != 0 ? (tq == 0 ? 0 : tq == 1 ? 32 : 63) : tq switch { 0 => 0, 1 => 16, 2 => 32, 3 => 47, _ => 63 };
        else
        {
            int A = (m & 1) != 0 ? 0x7F : 0, B = 0, C, bb = Bit(m, 1), c = Bit(m, 2);
            if (t != 0)
                switch (b)
                {
                    case 1: C = 50; break;
                    case 2: C = 23; B = (bb << 6) | (bb << 2) | bb; break;
                    default: C = 11; { int cb = (c << 1) | bb; B = (cb << 5) | cb; } break;
                }
            else
                switch (b)
                {
                    case 1: C = 28; break;
                    default: C = 13; B = (bb << 6) | (bb << 1); break;
                }
            int T = tq * C + B;
            T ^= A;
            r = (A & 0x20) | (T >> 2);
        }
        if (r > 32) r++;
        return r;
    }

    static uint Hash52(uint p)
    {
        p ^= p >> 15; p -= p << 17; p += p << 7; p += p << 4; p ^= p >> 5; p += p << 16; p ^= p >> 7; p ^= p >> 3; p ^= p << 6; p ^= p >> 17;
        return p;
    }

    static int Partition(int seed, int x, int y, int count, bool small)
    {
        if (small) { x <<= 1; y <<= 1; }
        seed += (count - 1) * 1024;
        uint r = Hash52((uint)seed);
        int s1 = (int)(r & 15), s2 = (int)((r >> 4) & 15), s3 = (int)((r >> 8) & 15), s4 = (int)((r >> 12) & 15);
        int s5 = (int)((r >> 16) & 15), s6 = (int)((r >> 20) & 15), s7 = (int)((r >> 24) & 15), s8 = (int)((r >> 28) & 15);
        s1 *= s1; s2 *= s2; s3 *= s3; s4 *= s4; s5 *= s5; s6 *= s6; s7 *= s7; s8 *= s8;
        int sh1, sh2;
        if ((seed & 1) != 0) { sh1 = (seed & 2) != 0 ? 4 : 5; sh2 = count == 3 ? 6 : 5; }
        else { sh1 = count == 3 ? 6 : 5; sh2 = (seed & 2) != 0 ? 4 : 5; }
        s1 >>= sh1; s2 >>= sh2; s3 >>= sh1; s4 >>= sh2; s5 >>= sh1; s6 >>= sh2; s7 >>= sh1; s8 >>= sh2;
        int a = (int)((s1 * x + s2 * y + (r >> 14)) & 0x3F);
        int b = (int)((s3 * x + s4 * y + (r >> 10)) & 0x3F);
        int c = (int)((s5 * x + s6 * y + (r >> 6)) & 0x3F);
        int d = (int)((s7 * x + s8 * y + (r >> 2)) & 0x3F);
        if (count < 4) d = 0;
        if (count < 3) c = 0;
        if (a >= b && a >= c && a >= d) return 0;
        if (b >= c && b >= d) return 1;
        if (c >= d) return 2;
        return 3;
    }

    static void TransferSigned(ref int a, ref int b)
    {
        b >>= 1; b |= a & 0x80; a >>= 1; a &= 0x3F;
        if ((a & 0x20) != 0) a -= 0x40;
    }

    static int Clamp(int v) => v < 0 ? 0 : v > 255 ? 255 : v;

    /// <summary>The two endpoints (RGBA, 0-255) of one colour endpoint mode; false for an HDR mode.</summary>
    static bool Endpoints(int cem, ReadOnlySpan<int> v, Span<int> e0, Span<int> e1)
    {
        void Set(Span<int> e, int r, int g, int b, int a) { e[0] = Clamp(r); e[1] = Clamp(g); e[2] = Clamp(b); e[3] = Clamp(a); }
        void Blue(Span<int> e, int r, int g, int b, int a) => Set(e, (r + b) >> 1, (g + b) >> 1, b, a);
        switch (cem)
        {
            case 0: Set(e0, v[0], v[0], v[0], 255); Set(e1, v[1], v[1], v[1], 255); return true;
            case 1:
                {
                    int l0 = (v[0] >> 2) | (v[1] & 0xC0), l1 = Math.Min(255, l0 + (v[1] & 0x3F));
                    Set(e0, l0, l0, l0, 255); Set(e1, l1, l1, l1, 255); return true;
                }
            case 4: Set(e0, v[0], v[0], v[0], v[2]); Set(e1, v[1], v[1], v[1], v[3]); return true;
            case 5:
                {
                    int a0 = v[0], a1 = v[1], b0 = v[2], b1 = v[3];
                    TransferSigned(ref a1, ref a0); TransferSigned(ref b1, ref b0);
                    Set(e0, a0, a0, a0, b0); Set(e1, a0 + a1, a0 + a1, a0 + a1, b0 + b1); return true;
                }
            case 6: Set(e0, v[0] * v[3] >> 8, v[1] * v[3] >> 8, v[2] * v[3] >> 8, 255); Set(e1, v[0], v[1], v[2], 255); return true;
            case 8:
            case 12:
                {
                    int a0 = cem == 12 ? v[6] : 255, a1 = cem == 12 ? v[7] : 255;
                    if (v[1] + v[3] + v[5] >= v[0] + v[2] + v[4]) { Set(e0, v[0], v[2], v[4], a0); Set(e1, v[1], v[3], v[5], a1); }
                    else { Blue(e0, v[1], v[3], v[5], a1); Blue(e1, v[0], v[2], v[4], a0); }
                    return true;
                }
            case 9:
            case 13:
                {
                    int r0 = v[0], r1 = v[1], g0 = v[2], g1 = v[3], b0 = v[4], b1 = v[5];
                    int al0 = cem == 13 ? v[6] : 255, al1 = cem == 13 ? v[7] : 0;
                    TransferSigned(ref r1, ref r0); TransferSigned(ref g1, ref g0); TransferSigned(ref b1, ref b0);
                    if (cem == 13) TransferSigned(ref al1, ref al0);
                    if (r1 + g1 + b1 >= 0) { Set(e0, r0, g0, b0, al0); Set(e1, r0 + r1, g0 + g1, b0 + b1, al0 + al1); }
                    else { Blue(e0, r0 + r1, g0 + g1, b0 + b1, al0 + al1); Blue(e1, r0, g0, b0, al0); }
                    return true;
                }
            case 10: Set(e0, v[0] * v[3] >> 8, v[1] * v[3] >> 8, v[2] * v[3] >> 8, v[4]); Set(e1, v[0], v[1], v[2], v[5]); return true;
            default: return false;
        }
    }

    /// <summary>One block into <paramref name="o"/> (bw x bh RGBA).</summary>
    public static void DecodeBlock(ReadOnlySpan<byte> b, int bw, int bh, bool srgb, byte[] o)
    {
        int texels = bw * bh;
        int mode = Bits(b, 0, 11);
        if ((mode & 0x1FF) == 0x1FC)
        {
            // void extent: one colour (LDR: 16-bit UNORM values; the top byte is enough here)
            if ((mode & 0x200) != 0) { Error(o, texels); return; }
            byte r = b[9], g = b[11], bl = b[13], a = b[15];
            for (int i = 0; i < texels; i++) { o[i * 4] = r; o[i * 4 + 1] = g; o[i * 4 + 2] = bl; o[i * 4 + 3] = a; }
            return;
        }

        // block mode: weight grid, weight range, dual plane
        int gw, gh, R, H = Bit(mode, 9), D = Bit(mode, 10);
        if ((mode & 3) != 0)
        {
            R = Bit(mode, 4) | (Bit(mode, 0) << 1) | (Bit(mode, 1) << 2);
            int A = (mode >> 5) & 3, B = (mode >> 7) & 3;
            switch ((mode >> 2) & 3)
            {
                case 0: gw = B + 4; gh = A + 2; break;
                case 1: gw = B + 8; gh = A + 2; break;
                case 2: gw = A + 2; gh = B + 8; break;
                default:
                    if ((mode & 0x100) == 0) { gw = A + 2; gh = (B & 1) + 6; }
                    else { gw = (B & 1) + 2; gh = A + 2; }
                    break;
            }
        }
        else
        {
            R = Bit(mode, 4) | (Bit(mode, 2) << 1) | (Bit(mode, 3) << 2);
            if ((mode & 0xF) == 0) { Error(o, texels); return; }
            int A = (mode >> 5) & 3;
            switch ((mode >> 7) & 3)
            {
                case 0: gw = 12; gh = A + 2; break;
                case 1: gw = A + 2; gh = 12; break;
                case 2: gw = A + 6; gh = ((mode >> 9) & 3) + 6; D = 0; H = 0; break;
                default:
                    if (((mode >> 5) & 3) == 0) { gw = 6; gh = 10; }
                    else if (((mode >> 5) & 3) == 1) { gw = 10; gh = 6; }
                    else { Error(o, texels); return; }
                    break;
            }
        }
        int[] wl = H == 0 ? [0, 0, 2, 3, 4, 5, 6, 8] : [0, 0, 10, 12, 16, 20, 24, 32];
        int weightLevels = wl[R];
        int planes = D + 1;
        int nWeights = gw * gh * planes;
        if (weightLevels == 0 || nWeights > 64 || gw > bw || gh > bh) { Error(o, texels); return; }
        int weightBits = SeqBits(nWeights, weightLevels);
        if (weightBits < 24 || weightBits > 96) { Error(o, texels); return; }

        int parts = Bits(b, 11, 2) + 1;
        if (planes == 2 && parts == 4) { Error(o, texels); return; }
        Span<int> cems = stackalloc int[4];
        int colorStart, extraBits = 0, seed = 0;
        if (parts == 1)
        {
            cems[0] = Bits(b, 13, 4);
            colorStart = 17;
        }
        else
        {
            seed = Bits(b, 13, 10);
            int enc = Bits(b, 23, 6);
            colorStart = 29;
            if ((enc & 3) == 0)
                for (int i = 0; i < parts; i++) cems[i] = enc >> 2;
            else
            {
                extraBits = 3 * parts - 4;
                int extra = Bits(b, 128 - weightBits - extraBits, extraBits);
                int all = (enc >> 2) | (extra << 4);
                int baseClass = (enc & 3) - 1;
                for (int i = 0; i < parts; i++)
                {
                    int c = (all >> i) & 1, m = (all >> (parts + 2 * i)) & 3;
                    cems[i] = ((baseClass + c) << 2) | m;
                }
            }
        }
        int ccsBits = planes == 2 ? 2 : 0;
        int ccs = planes == 2 ? Bits(b, 128 - weightBits - extraBits - 2, 2) : -1;
        int nValues = 0;
        for (int i = 0; i < parts; i++) nValues += ((cems[i] >> 2) + 1) * 2;
        int colorBits = 128 - weightBits - extraBits - ccsBits - colorStart;
        if (nValues > 18 || colorBits < (13 * nValues + 4) / 5) { Error(o, texels); return; }
        int colorLevels = 0;
        for (int i = ColorLevels.Length - 1; i >= 0; i--)
            if (SeqBits(nValues, ColorLevels[i]) <= colorBits) { colorLevels = ColorLevels[i]; break; }
        if (colorLevels == 0) { Error(o, texels); return; }

        Span<int> tq = stackalloc int[64];
        Span<int> mm = stackalloc int[64];
        Bise(b, colorStart, nValues, colorLevels, tq, mm);
        Span<int> vals = stackalloc int[18];
        for (int i = 0; i < nValues; i++) vals[i] = UnquantColor(colorLevels, tq[i], mm[i]);

        Span<int> ep = stackalloc int[32];  // 4 partitions x 2 endpoints x RGBA
        int vi = 0;
        for (int i = 0; i < parts; i++)
        {
            int n = ((cems[i] >> 2) + 1) * 2;
            if (!Endpoints(cems[i], vals.Slice(vi, n), ep.Slice(i * 8, 4), ep.Slice(i * 8 + 4, 4))) { Error(o, texels); return; }
            vi += n;
        }

        // weights: stored bit-reversed from the top of the block
        Span<byte> rev = stackalloc byte[16];
        for (int i = 0; i < 16; i++) rev[i] = ReverseByte(b[15 - i]);
        Bise(rev, 0, nWeights, weightLevels, tq, mm);
        Span<int> grid = stackalloc int[64];
        for (int i = 0; i < nWeights; i++) grid[i] = UnquantWeight(weightLevels, tq[i], mm[i]);

        int ds = (1024 + bw / 2) / (bw - 1), dt = (1024 + bh / 2) / (bh - 1);
        bool small = texels < 31;
        for (int t = 0; t < bh; t++)
            for (int s = 0; s < bw; s++)
            {
                int cs = ds * s, ct = dt * t;
                int gs = (cs * (gw - 1) + 32) >> 6, gt = (ct * (gh - 1) + 32) >> 6;
                int js = gs >> 4, fs = gs & 15, jt = gt >> 4, ft = gt & 15;
                int w11 = (fs * ft + 8) >> 4, w10 = ft - w11, w01 = fs - w11, w00 = 16 - fs - ft + w11;
                int part = parts == 1 ? 0 : Partition(seed, s, t, parts, small);
                int o4 = (t * bw + s) * 4;
                for (int p = 0; p < planes; p++)
                {
                    int x0 = Math.Min(js, gw - 1), x1 = Math.Min(js + 1, gw - 1), y0 = Math.Min(jt, gh - 1), y1 = Math.Min(jt + 1, gh - 1);
                    int wv = (grid[(y0 * gw + x0) * planes + p] * w00 + grid[(y0 * gw + x1) * planes + p] * w01
                              + grid[(y1 * gw + x0) * planes + p] * w10 + grid[(y1 * gw + x1) * planes + p] * w11 + 8) >> 4;
                    for (int c = 0; c < 4; c++)
                    {
                        if (planes == 2 && (p == 1) != (c == ccs)) continue;
                        int c0 = ep[part * 8 + c], c1 = ep[part * 8 + 4 + c];
                        // to 16 bits (sRGB: the low byte 0x80), interpolate, back to 8 bits
                        int e0 = (c0 << 8) | (srgb && c != 3 ? 0x80 : c0), e1 = (c1 << 8) | (srgb && c != 3 ? 0x80 : c1);
                        int v = (e0 * (64 - wv) + e1 * wv + 32) >> 6;
                        o[o4 + c] = (byte)(v >> 8);
                    }
                }
            }
    }

    static byte ReverseByte(byte x)
    {
        int v = x;
        v = ((v >> 1) & 0x55) | ((v & 0x55) << 1);
        v = ((v >> 2) & 0x33) | ((v & 0x33) << 2);
        v = ((v >> 4) & 0x0F) | ((v & 0x0F) << 4);
        return (byte)v;
    }
}
