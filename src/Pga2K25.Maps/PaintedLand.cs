using System.Runtime.InteropServices;
using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// The painted ground of RGD Style 3: an island of land in gold, olive and rust, its shaded slopes brushed in dark strokes that
/// run downhill, fading through a white glow into rose plaster paper. Made pixel by pixel, always the same for the same course.
/// </summary>
sealed class PaintedLand : IDisposable
{
    /// <summary>Picture pixels per page unit.</summary>
    const float Density = 1.5f;

    /// <summary>Slopes gentler than these typical values aren't exaggerated further, so flat ground doesn't look mountainous.</summary>
    const float LeastFineSlope = 0.05f, LeastBroadSlope = 0.03f, LeastRidge = 0.004f;

    readonly int _w, _h;
    readonly SKSize _page;
    readonly float _ppm;
    readonly List<SKImage> _images = [];

    /// <summary>The paper with the land painted on it: everything under the golf.</summary>
    public SKImage Ground { get; }
    /// <summary>How strongly contour ink shows at each spot: full on the land, fading out over the glow.</summary>
    public SKImage InkStrength { get; }
    /// <summary>How much of the land's own paint shows over the paper.</summary>
    public SKImage Fade { get; }
    /// <summary>Paint to fill shapes with, the size of the page.</summary>
    public SKImage Turf { get; }
    public SKImage Green { get; }
    public SKImage Tee { get; }
    public SKImage Sand { get; }
    public SKImage Water { get; }

    /// <param name="height">Ground height (m) at a page spot.</param>
    /// <param name="land">The island, with a hard edge; the paint fades across it.</param>
    /// <param name="mown">Fairway, greens and rough: the ground is rosier near it.</param>
    /// <param name="rough">Mown rough, washed in sage.</param>
    /// <param name="scrub">Where bushes stand, on the page.</param>
    /// <param name="unitsPerMetre">The map's scale.</param>
    public PaintedLand(SKSize page, Func<SKPoint, double> height, SKPath land, SKPath mown, SKPath rough, IEnumerable<SKPoint> scrub, float unitsPerMetre)
    {
        _page = page; _ppm = unitsPerMetre * Density;
        _w = (int)(page.Width * Density); _h = (int)(page.Height * Density);
        int n = _w * _h;

        var z = new float[n];
        Parallel.For(0, _h, y => { for (int x = 0; x < _w; x++) z[y * _w + x] = (float)height(new SKPoint((x + 0.5f) / Density, (y + 0.5f) / Density)); });
        var island = Cover(land); var turf = Cover(mown); var sage = Blur(Cover(rough), 1);
        bool On(int i) => island[i] > 0.5f;

        // Light from the upper right, as on the original: fine slopes over broad ones, each set against what is usual here.
        var (gx, gy) = Slope(Blur(z, Metres(5)));
        var (bx, by) = Slope(Blur(z, Metres(16)));
        const float lx = 0.72f, ly = -0.70f;
        float[] fine = Map(i => -(gx[i] * lx + gy[i] * ly)), broad = Map(i => -(bx[i] * lx + by[i] * ly));
        float fs = Math.Max(LeastFineSlope, Spread(fine, On)), bs = Math.Max(LeastBroadSlope, Spread(broad, On));
        var lit = Map(i => fine[i] / fs * 0.45f + broad[i] / bs * 0.75f);
        gx = gy = fine = broad = [];
        var smooth = Blur(z, Metres(9));
        var ridge = Map(i => { int x = i % _w, y = i / _w; return x == 0 || y == 0 || x == _w - 1 || y == _h - 1 ? 0 : 4 * smooth[i] - smooth[i - 1] - smooth[i + 1] - smooth[i - _w] - smooth[i + _w]; });
        float rs = Math.Max(LeastRidge / (_ppm * _ppm), Spread(ridge, On));
        var stroke = Strokes(bx, by);
        bx = by = smooth = [];

        var toTurf = Distance(turf, inside: true);
        var near = Map(i => MathF.Exp(-toTurf[i] / _ppm / 42));
        float[] toLand = Distance(island, inside: true), toPaper = Distance(island, inside: false);
        float[] n5 = Noise(5, 92), n16 = Noise(16, 91);
        // Metres in from the island's ragged edge.
        var deep = Map(i => (toPaper[i] - toLand[i]) / _ppm + Math.Clamp(n16[i], -1.7f, 1.7f) * 15 + n5[i] * 5 + stroke[i] * 2.2f);
        toTurf = toLand = toPaper = n16 = n5 = [];

        var bushes = new float[n];
        foreach (var p in scrub)
        {
            int x = (int)(p.X * Density), y = (int)(p.Y * Density);
            if (x >= 0 && y >= 0 && x < _w && y < _h) bushes[y * _w + x] += 9;
        }
        bushes = Blur(bushes, 1);

        float[] gold = Noise(38, 21), olive = Noise(30, 22), rust = Noise(24, 23), dirt = Noise(7, 24), speck = Noise(3, 25), grain = Noise(1, 31), dab = Noise(2, 33), blade = Noise(3, 41);
        float[] tone = Noise(120, 84), cloth = Noise(1, 85), plaster = Noise(2, 81), lumps = Noise(4, 82), drift = Noise(170, 34, 83), streak = Noise(40, 9, 86);
        V tan = C("#C9AE84"), goldC = C("#DCBF72"), oliveC = C("#A3A070"), rustC = C("#B98256"), umber = C("#6F5A40"), sepia = C("#35302A"), rosy = C("#B0917A"), pale = C("#F3E6BD"), crest = C("#F0E3BB"), scrubC = C("#4D3F2C"), sageC = C("#97A062");
        V paperC = C("#CBA88F"), band = C("#E2C4A8"), glow = C("#F8F0EE");
        Ground = Picture(i =>
        {
            float l = lit[i], s = stroke[i], nr = near[i];
            var a = tan;
            a = Mix(a, goldC, Step(-0.1f, 1.5f, gold[i] + l * 0.45f) * 0.85f);
            a = Mix(a, oliveC, Step(0.3f, 1.8f, olive[i]) * 0.65f);
            a = Mix(a, rustC, Step(0.7f, 2, rust[i]) * 0.55f);
            a = Mix(a, rosy, nr * 0.72f);
            a = Mix(a, umber, Step(0.35f, 1.5f, dirt[i] + 0.5f * speck[i] + nr * 0.45f) * (0.22f + 0.28f * nr));
            a = Mix(a, pale, Step(0.7f, 2.4f, l) * 0.62f);
            a = Mix(a, umber, Step(-0.1f, 1.1f, -l + s * 0.2f) * (0.5f - 0.2f * nr));
            a = Mix(a, sepia, Step(0.3f, 1.9f, -l + s * 0.5f) * (0.86f - 0.5f * nr));
            a = Mix(a, crest, Step(1.5f, 2.9f, ridge[i] / rs + s * 0.25f) * 0.75f * (1 - 0.5f * nr));
            a *= 1 + 0.035f * grain[i] + 0.03f * s;
            a = Mix(a, scrubC, Math.Min(1, bushes[i]) * 0.55f * Step(-0.8f, 0.8f, dab[i]));
            a = Mix(a, sageC * (1 + 0.05f * blade[i] + Math.Clamp(l, -1.5f, 1.5f) * 0.07f), sage[i] * 0.62f);

            // Plaster: its lumps catch the light in drifting bands.
            float drifts = Step(-0.6f, 1.6f, drift[i] + 0.5f * streak[i]);
            int back = Math.Max(0, i - _w - 1);
            float lump = Math.Clamp((plaster[back] + 0.7f * lumps[back] - plaster[i] - 0.7f * lumps[i]) * (0.25f + drifts), -2.2f, 2.2f);
            var p = Mix(paperC * (1 + 0.014f * tone[i] + 0.06f * lump + 0.012f * cloth[i]), band, drifts * 0.4f);
            p = Mix(p, glow, MathF.Exp(-Math.Max(0, -deep[i] - 10) / 27) * 0.855f);
            return Mix(p, a, Step(-16, 34, deep[i]));
        });
        var hand = Noise(9, 51);
        InkStrength = Picture(i => new V(255, 255, 255), i =>
        {
            float on = Step(-16, 34, deep[i]);
            return Math.Clamp(0.75f + 0.3f * hand[i], 0.25f, 1) * (on * (0.62f + 0.3f * near[i]) + (1 - on) * Step(-34, -6, deep[i]) * 0.55f);
        });

        Fade = Picture(i => new V(255, 255, 255), i => Step(-16, 34, deep[i]));

        V lime = C("#7DA148"), leaf = C("#51823F"), greenC = C("#C4D861"), greenLow = C("#9FBD45"), teeC = C("#256241"), teeLow = C("#174A31"), sandC = C("#FBF9F2"), sandLow = C("#D5CFC4"), waterC = C("#86B9E2"), waterLow = C("#5E97CB"), foam = C("#D6EAF6");
        float[] mow = Noise(30, 61), nap = Noise(1, 62), putt = Noise(10, 72), pad = Noise(5, 71), rake = Noise(4, 73), pool = Noise(12, 74), ripple = Noise(3, 75);
        Turf = Picture(i => Mix(lime, leaf, Step(-1, 1.6f, mow[i] - lit[i] * 0.45f)) * (1 + 0.045f * stroke[i] + 0.03f * nap[i] + Math.Clamp(lit[i], -2, 2) * 0.05f));
        Green = Picture(i => Mix(greenC, greenLow, Step(-1, 1.2f, putt[i] - lit[i] * 0.4f)));
        Tee = Picture(i => Mix(teeC, teeLow, Step(-1, 1, pad[i])));
        Sand = Picture(i => Mix(sandC, sandLow, Step(0.2f, 1.6f, rake[i])));
        Water = Picture(i => Mix(Mix(waterC, waterLow, Step(-0.8f, 1.6f, pool[i])), foam, Step(1.3f, 2.4f, ripple[i]) * 0.7f));
    }

    public void Dispose() { foreach (var i in _images) i.Dispose(); }

    /// <summary>A shader laying one of the pictures over the page.</summary>
    public static SKShader Lay(SKImage picture) =>
        picture.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, new SKSamplingOptions(SKCubicResampler.Mitchell), SKMatrix.CreateScale(1 / Density, 1 / Density));

    // ---- fields -----------------------------------------------------------------------------------------------------

    int Metres(double m) => Math.Max(1, (int)Math.Round(m * _ppm));

    float[] Map(Func<int, float> at)
    {
        var f = new float[_w * _h];
        Parallel.For(0, _h, y => { for (int i = y * _w; i < (y + 1) * _w; i++) f[i] = at(i); });
        return f;
    }

    static float Step(float a, float b, float x) { float t = Math.Clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }

    /// <summary>Clamp-edged blur: three running means of 2r + 1 pixels each way, close to a bell curve about r wide.</summary>
    float[] Blur(float[] from, int r)
    {
        var f = (float[])from.Clone(); var t = new float[f.Length];
        for (int pass = 0; pass < 3; pass++)
        {
            Parallel.For(0, _h, y => Run(f, t, y * _w, 1, _w, r));
            Parallel.For(0, _w, x => Run(t, f, x, _w, _h, r));
        }
        return f;
    }

    static void Run(float[] from, float[] to, int start, int step, int n, int r)
    {
        double sum = 0;
        int At(int i) => start + Math.Clamp(i, 0, n - 1) * step;
        for (int i = -r; i <= r; i++) sum += from[At(i)];
        for (int i = 0; i < n; i++) { to[start + i * step] = (float)(sum / (2 * r + 1)); sum += from[At(i + r + 1)] - from[At(i - r)]; }
    }

    float[] Noise(int size, int seed) => Noise(size, size, seed);
    float[] Noise(int alongX, int alongY, int seed) => WoodGrain.Noise(_w, _h, alongX, alongY, seed);

    /// <summary>Rise per metre across and down the page.</summary>
    (float[] X, float[] Y) Slope(float[] z) => (
        Map(i => { int x = i % _w; return (z[i + (x < _w - 1 ? 1 : 0)] - z[i - (x > 0 ? 1 : 0)]) * _ppm / 2; }),
        Map(i => { int y = i / _w; return (z[i + (y < _h - 1 ? _w : 0)] - z[i - (y > 0 ? _w : 0)]) * _ppm / 2; }));

    static float Spread(float[] f, Func<int, bool> where)
    {
        double sum = 0, squares = 0; int n = 0;
        for (int i = 0; i < f.Length; i++) if (where(i)) { sum += f[i]; squares += (double)f[i] * f[i]; n++; }
        return n == 0 ? 0 : (float)Math.Sqrt(Math.Max(0, squares / n - sum / n * (sum / n)));
    }

    /// <summary>Brush strokes: noise averaged along the fall line through each pixel, so it streaks downhill.</summary>
    float[] Strokes(float[] gx, float[] gy)
    {
        const int reach = 13; const float stride = 1.3f;
        float[] a = Noise(1, 5), b = Noise(2, 6);
        var n = Map(i => a[i] + 0.6f * b[i]);
        var f = Map(i =>
        {
            float sum = n[i];
            for (int way = -1; way <= 1; way += 2)
            {
                float x = i % _w, y = i / _w;
                for (int k = 0; k < reach; k++)
                {
                    int at = (int)(y + 0.5f) * _w + (int)(x + 0.5f);
                    float len = MathF.Sqrt(gx[at] * gx[at] + gy[at] * gy[at]) + 1e-5f;
                    x = Math.Clamp(x + way * gx[at] / len * stride, 0, _w - 1.001f); y = Math.Clamp(y + way * gy[at] / len * stride, 0, _h - 1.001f);
                    int cx = Math.Min((int)x, _w - 2), cy = Math.Min((int)y, _h - 2), c = cy * _w + cx; float u = x - cx, v = y - cy;
                    sum += (n[c] * (1 - u) + n[c + 1] * u) * (1 - v) + (n[c + _w] * (1 - u) + n[c + _w + 1] * u) * v;
                }
            }
            return sum;
        });
        float spread = Spread(f, _ => true);
        return Map(i => f[i] / spread);
    }

    float[] Cover(SKPath path)
    {
        using var map = new SKBitmap(new SKImageInfo(_w, _h, SKColorType.Gray8, SKAlphaType.Opaque));
        using (var canvas = new SKCanvas(map))
        {
            canvas.Clear(SKColors.Black);
            canvas.Scale(Density);
            using var white = new SKPaint { Color = SKColors.White, IsAntialias = true };
            canvas.DrawPath(path, white);
        }
        var bytes = map.Bytes; int row = map.RowBytes;
        return Map(i => bytes[i / _w * row + i % _w] / 255f);
    }

    /// <summary>Pixels from each spot to the shape, or (not <paramref name="inside"/>) to the nearest spot outside it.</summary>
    float[] Distance(float[] cover, bool inside)
    {
        var target = new bool[cover.Length];
        bool any = false;
        for (int i = 0; i < target.Length; i++) any |= target[i] = cover[i] > 0.5f == inside;
        if (!any) return Map(_ => 1e5f);
        var d = ShapeMerger.DistanceTransform(target, _w, _h);
        return Map(i => (float)Math.Sqrt(d[i]));
    }

    // ---- colours ----------------------------------------------------------------------------------------------------

    readonly record struct V(float R, float G, float B)
    {
        public static V operator *(V a, float k) => new(a.R * k, a.G * k, a.B * k);
    }

    static V C(string hex) { var c = SKColor.Parse(hex); return new V(c.Red, c.Green, c.Blue); }
    static V Mix(V a, V b, float t) => new(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);

    /// <summary>How strongly the land is painted at a spot on the page, 0 (bare paper) to 1.</summary>
    public Func<SKPoint, float> Painted()
    {
        using var shot = Fade.ToRasterImage(); using var map = SKBitmap.FromImage(shot);
        var alpha = Array.ConvertAll(map.Pixels, c => c.Alpha);
        return p =>
        {
            int x = (int)(p.X * Density), y = (int)(p.Y * Density);
            return x < 0 || y < 0 || x >= _w || y >= _h ? 0 : alpha[y * _w + x] / 255f;
        };
    }

    SKImage Picture(Func<int, V> colour, Func<int, float>? alpha = null)
    {
        var px = new byte[_w * _h * 4];
        Parallel.For(0, _h, y =>
        {
            for (int i = y * _w; i < (y + 1) * _w; i++)
            {
                var c = colour(i); int o = i * 4;
                px[o] = (byte)Math.Clamp(c.R, 0, 255); px[o + 1] = (byte)Math.Clamp(c.G, 0, 255); px[o + 2] = (byte)Math.Clamp(c.B, 0, 255);
                px[o + 3] = alpha is null ? (byte)255 : (byte)Math.Clamp(alpha(i) * 255, 0, 255);
            }
        });
        var pin = GCHandle.Alloc(px, GCHandleType.Pinned);
        try
        {
            var image = SKImage.FromPixelCopy(new SKImageInfo(_w, _h, SKColorType.Rgba8888, alpha is null ? SKAlphaType.Opaque : SKAlphaType.Unpremul), pin.AddrOfPinnedObject(), _w * 4);
            _images.Add(image);
            return image;
        }
        finally { pin.Free(); }
    }
}
