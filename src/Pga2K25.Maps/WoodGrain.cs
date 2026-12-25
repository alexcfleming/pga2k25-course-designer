using System.Runtime.InteropServices;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// Flat-sawn wood drawn from noise: wandering growth rings, each sharp on one side and soft on the other, over fine fibres
/// that run along the board. The same seed always gives the same board.
/// </summary>
static class WoodGrain
{
    /// <summary>Texture pixels per page unit.</summary>
    const float Scale = 1.5f;

    public sealed record Board(int Seed, string Wood, string Ring, float Rings, float RingStrength, float Fibre, float Cloud);

    /// <summary>One picture of each board, <paramref name="page"/> in size, made side by side.</summary>
    public static SKImage[] Saw(SKSize page, IReadOnlyList<Board> boards)
    {
        int w = (int)(page.Width * Scale), h = (int)(page.Height * Scale);
        var fibre = Noise(w, h, 21, 0, 5);
        var cut = new SKImage[boards.Count];
        Parallel.For(0, boards.Count, i => cut[i] = Saw(boards[i], w, h, fibre));
        return cut;
    }

    static SKImage Saw(Board b, int w, int h, float[] fibre)
    {
        const int coarse = 3;   // rings and clouds are soft, so a third of the size is enough
        int cw = w / coarse + 2, ch = h / coarse + 2;
        // Noise lengths are in coarse cells of two page units.
        float[] broad = Noise(cw, ch, 100, 35, b.Seed), fine = Noise(cw, ch, 47, 11, b.Seed + 1), gate = Noise(cw, ch, 60, 27, b.Seed + 2), cloud = Noise(cw, ch, 60, 40, b.Seed + 3);
        var turn = new float[cw * ch];     // how many rings in from the board's edge
        var strength = new float[cw * ch];
        for (int y = 0; y < ch; y++)
            for (int x = 0; x < cw; x++)
            {
                int i = y * cw + x;
                turn[i] = (broad[i] * 1.15f + fine[i] * 0.10f + 1.6f * y / ch) * b.Rings / 2;
                strength[i] = 0.45f + 0.55f * Math.Clamp(gate[i] * 0.5f + 0.6f, 0, 1);
            }

        SKColor wood = SKColor.Parse(b.Wood), line = SKColor.Parse(b.Ring);
        var px = new byte[w * h * 4];
        int shift = b.Seed * 37 % h;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (float)x / coarse, v = (float)y / coarse;
                int cx = (int)u, cy = (int)v, c = cy * cw + cx;
                u -= cx; v -= cy;
                float At(float[] a) => (a[c] * (1 - u) + a[c + 1] * u) * (1 - v) + (a[c + cw] * (1 - u) + a[c + cw + 1] * u) * v;
                float r = Math.Clamp(Ring(At(turn)) * At(strength) * b.RingStrength, 0, 1);
                float lit = 1 + At(cloud) * b.Cloud + fibre[(y + shift) % h * w + x] * b.Fibre;
                byte Mix(byte a, byte z) => (byte)Math.Clamp((a + (z - a) * r) * lit, 0, 255);
                int o = (y * w + x) * 4;
                px[o] = Mix(wood.Red, line.Red); px[o + 1] = Mix(wood.Green, line.Green); px[o + 2] = Mix(wood.Blue, line.Blue); px[o + 3] = 255;
            }
        var pin = GCHandle.Alloc(px, GCHandleType.Pinned);
        try { return SKImage.FromPixelCopy(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Opaque), pin.AddrOfPinnedObject(), w * 4); }
        finally { pin.Free(); }
    }

    /// <summary>One growth ring's darkness: a slow rise to a dark line, then a quick fall, never a step.</summary>
    static float Ring(float turn)
    {
        const float fall = 0.07f;
        float f = turn - MathF.Floor(turn), after = MathF.Exp(-(1 - f) / 0.16f) + 0.35f * MathF.Exp(-f / 0.05f);
        if (f >= fall) return after;
        float t = f / fall; t = t * t * (3 - 2 * t);
        return 1 + (after - 1) * t;
    }

    /// <summary>A shader laying the board over the page, its grain level or (for a frame's uprights) standing.</summary>
    public static SKShader Lay(SKImage board, bool upright = false)
    {
        var m = SKMatrix.CreateScale(1 / Scale, 1 / Scale);
        if (upright) m = SKMatrix.CreateRotationDegrees(90).PreConcat(m);
        return board.ToShader(SKShaderTileMode.Mirror, SKShaderTileMode.Mirror, new SKSamplingOptions(SKCubicResampler.Mitchell), m);
    }

    /// <summary>Smooth noise with a spread of 1: white noise blurred by three box passes each way.</summary>
    internal static float[] Noise(int w, int h, double alongX, double alongY, int seed)
    {
        var random = new Random(seed);
        var f = new float[w * h];
        for (int i = 0; i < f.Length; i++) f[i] = random.NextSingle() - 0.5f;
        var t = new float[w * h];
        int rx = (int)Math.Round(alongX), ry = (int)Math.Round(alongY);
        for (int pass = 0; pass < 3; pass++)
        {
            if (rx > 0) { Parallel.For(0, h, y => Box(f, t, y * w, 1, w, rx)); (f, t) = (t, f); }
            if (ry > 0) { Parallel.For(0, w, x => Box(f, t, x, w, h, ry)); (f, t) = (t, f); }
        }
        double sum = 0, squares = 0;
        foreach (float v in f) { sum += v; squares += (double)v * v; }
        double mean = sum / f.Length, spread = Math.Sqrt(Math.Max(1e-12, squares / f.Length - mean * mean));
        for (int i = 0; i < f.Length; i++) f[i] = (float)((f[i] - mean) / spread);
        return f;
    }

    /// <summary>A running mean of 2r + 1 cells along one line, wrapping at its ends.</summary>
    static void Box(float[] from, float[] to, int start, int step, int n, int r)
    {
        double sum = 0;
        int At(int i) => start + ((i % n) + n) % n * step;
        for (int i = -r; i <= r; i++) sum += from[At(i)];
        for (int i = 0; i < n; i++)
        {
            to[start + i * step] = (float)(sum / (2 * r + 1));
            sum += from[At(i + r + 1)] - from[At(i - r)];
        }
    }
}
