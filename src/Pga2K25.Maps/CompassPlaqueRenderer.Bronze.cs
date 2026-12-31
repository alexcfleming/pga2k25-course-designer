using System.Runtime.InteropServices;
using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// The Compass Plaque's metal and stone. The masks become one height for every pixel, which is lit from the upper left;
/// colour is copper with age in it, verdigris on the landform and dark patina in the cuts. Worked out on the processor in
/// strips, with its own random numbers, so the same course always gives the same picture.
/// </summary>
public sealed partial class CompassPlaqueRenderer
{
    static readonly SKColor CaptionInk = SKColor.Parse("#22201D");

    /// <summary>Height of the raised landform's step, and page units a metre of its own relief adds.</summary>
    const float LandStep = 3.6f, LandRelief = 0.16f;

    SKImage? _art; float _artScale;

    readonly record struct Rgb(float R, float G, float B)
    {
        public static Rgb Of(string hex) { var c = SKColor.Parse(hex); return new(c.Red / 255f, c.Green / 255f, c.Blue / 255f); }
        public Rgb To(Rgb o, float t) => new(R + (o.R - R) * t, G + (o.G - G) * t, B + (o.B - B) * t);
        public static Rgb operator *(Rgb a, float k) => new(a.R * k, a.G * k, a.B * k);
        public static Rgb operator +(Rgb a, Rgb b) => new(a.R + b.R, a.G + b.G, a.B + b.B);
    }

    static readonly Rgb Copper = Rgb.Of("#A9683F"), Brown = Rgb.Of("#8A4B2C"), Bright = Rgb.Of("#C08256"), Rose1 = Rgb.Of("#9C6A5E"), Tarnish = Rgb.Of("#6E8A70"),
        GreenDeep = Rgb.Of("#2F6B52"), GreenPale = Rgb.Of("#6FA98A"), GreenDark = Rgb.Of("#3A4F39"), Rust = Rgb.Of("#8A5A38"), Worn = Rgb.Of("#D9B98A"), Polished = Rgb.Of("#E0B080"),
        Red = Rgb.Of("#B3261C"), Patina = Rgb.Of("#24140C"), Shade = Rgb.Of("#3A2014"), Glint = Rgb.Of("#FFE6C4"),
        Stone = Rgb.Of("#C9C5BC"), StonePale = Rgb.Of("#DEDBD3"), StoneGrey = Rgb.Of("#8E8B86"), StoneDark = Rgb.Of("#4A4846"), StoneWarm = Rgb.Of("#C7A890"), Plain = Rgb.Of("#C9C5BD");

    static float Step(float a, float b, float x) { float t = Math.Clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }
    static float Bump(float r, float at, float half) { float t = (r - at) / half; return MathF.Sqrt(Math.Max(0, 1 - t * t)); }

    /// <summary>Soft random texture: smooth curves through random heights, finer and fainter in each octave. About −2 to 2.</summary>
    sealed class Mottle
    {
        readonly (float[] At, int Nx, int Ny, float Weight)[] _octaves;

        public Mottle(uint seed, float cell, int octaves, float stretch = 1)
        {
            _octaves = new (float[], int, int, float)[octaves]; float weight = 1, all = 0;
            for (int o = 0; o < octaves; o++)
            {
                int n = Math.Max(3, (int)(PageSide / cell * (1 << o))), nx = Math.Max(3, (int)(n / stretch)); var v = new float[nx * n]; uint s = seed * 7919 + (uint)o * 104729 + 1;
                double Next() { unchecked { s += 0x6D2B79F5; uint t = (s ^ (s >> 15)) * (1 | s); t = (t + ((t ^ (t >> 7)) * (61 | t))) ^ t; return (t ^ (t >> 14)) / 4294967296.0; } }
                for (int i = 0; i < v.Length; i++) v[i] = (float)(Math.Sqrt(-2 * Math.Log(1 - Next())) * Math.Cos(2 * Math.PI * Next()));
                _octaves[o] = (v, nx, n, weight); all += weight * weight; weight *= 0.55f;
            }
            for (int o = 0; o < octaves; o++) _octaves[o].Weight /= MathF.Sqrt(all);
        }

        static (float A, float B, float C, float D) Curve(float t) =>   // cubic convolution, a = −0.75
            (((-0.75f * t + 1.5f) * t - 0.75f) * t, (1.25f * t - 2.25f) * t * t + 1, ((-1.25f * t + 1.5f) * t + 0.75f) * t, (0.75f * t - 0.75f) * t * t);

        /// <summary>One row of pixels, <paramref name="y"/> of <paramref name="side"/>.</summary>
        public void Row(float[] into, int start, int y, int side)
        {
            Array.Clear(into, start, side);
            foreach (var (v, nx, ny, weight) in _octaves)
            {
                float fy = (y + 0.5f) * ny / side - 0.5f; int iy = (int)MathF.Floor(fy); var k = Curve(fy - iy); var line = new float[nx];
                int R(int d) => Math.Clamp(iy + d, 0, ny - 1) * nx; int a = R(-1), b = R(0), c = R(1), e = R(2);
                for (int x = 0; x < nx; x++) line[x] = (v[a + x] * k.A + v[b + x] * k.B + v[c + x] * k.C + v[e + x] * k.D) * weight;
                for (int x = 0; x < side; x++)
                {
                    float fx = (x + 0.5f) * nx / side - 0.5f; int ix = (int)MathF.Floor(fx); var q = Curve(fx - ix);
                    into[start + x] += line[Math.Clamp(ix - 1, 0, nx - 1)] * q.A + line[Math.Clamp(ix, 0, nx - 1)] * q.B + line[Math.Clamp(ix + 1, 0, nx - 1)] * q.C + line[Math.Clamp(ix + 2, 0, nx - 1)] * q.D;
                }
            }
        }
    }

    /// <summary>The picture at this many pixels to a page unit; kept, so the PNG and the PDF share it.</summary>
    SKImage Cast(float scale)
    {
        if (_art is not null && _artScale == scale) return _art;
        int side = (int)MathF.Round(PageSide * scale);
        byte[] Of(Action<SKCanvas> draw)
        {
            var m = Mask(draw, scale, out int row); if (row == side) return m;
            var tight = new byte[side * side]; for (int y = 0; y < side; y++) Array.Copy(m, y * row, tight, y * side, side); return tight;
        }
        var layers = new Layers(Of(RaiseLand), Of(CutCourse), Of(CutRose), Of(c => { CutCross(c); CutCardLines(c); }), Of(RaiseDiscs), Of(CutNumbers), Of(RaiseFlag), Of(RaiseLetters), Of(RaiseCard), Of(Scratch));

        // Each number stands on a small level disc, whatever the ground under it does.
        var level = Rose.Select(r => (r.NumberAt, Height: 1.3f + (layers.Land[Math.Clamp((int)(r.NumberAt.Y * scale), 0, side - 1) * side + Math.Clamp((int)(r.NumberAt.X * scale), 0, side - 1)] > 127 ? LandStep + Relief(r.NumberAt) : 0))).ToList();

        var px = new byte[side * side * 4]; int strip = Math.Max(64, (int)(60 * scale)), strips = (side + strip - 1) / strip;
        // Four at a time is quick enough, and keeps the memory a strip needs from adding up on a PC with many cores.
        int most = (strip + 2 * Pad(scale)) * side;
        Parallel.For(0, strips, new ParallelOptions { MaxDegreeOfParallelism = Math.Min(4, Environment.ProcessorCount) }, () => new Bench(most),
            (i, _, bench) => { Strip(px, side, scale, i * strip, Math.Min(side, (i + 1) * strip), layers, level, bench); bench.Clear(); return bench; }, _ => { });
        var pin = GCHandle.Alloc(px, GCHandleType.Pinned);
        try { _art?.Dispose(); _art = SKImage.FromPixelCopy(new SKImageInfo(side, side, SKColorType.Rgba8888, SKAlphaType.Opaque), pin.AddrOfPinnedObject(), side * 4); }
        finally { pin.Free(); }
        _artScale = scale;
        return _art;
    }

    /// <summary>Rows a strip needs beyond its own to feed the blurs; the widest reaches 9 units.</summary>
    static int Pad(float scale) => (int)MathF.Ceiling(10 * scale) + 2;

    /// <summary>One worker's buffers, used again from strip to strip.</summary>
    sealed class Bench(int size)
    {
        readonly List<float[]> _all = []; int _used;
        public float[] Next() { if (_used == _all.Count) _all.Add(new float[size]); return _all[_used++]; }
        public void Clear() => _used = 0;

        /// <summary>A blurred copy of the first <paramref name="rows"/> rows; what lies outside them counts as nothing.</summary>
        public float[] Soft(float[] f, int w, int rows, double sigma)
        {
            int r = Math.Max(1, (int)Math.Ceiling(sigma * 3)); var k = new float[2 * r + 1]; float sum = 0;
            for (int i = -r; i <= r; i++) sum += k[i + r] = (float)Math.Exp(-i * i / (2 * sigma * sigma));
            var o = Next(); var across = Next(); _used--;   // the second is only needed here
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < w; x++)
                {
                    float a = 0; int lo = Math.Max(-r, -x), hi = Math.Min(r, w - 1 - x), at = y * w + x;
                    for (int j = lo; j <= hi; j++) a += f[at + j] * k[j + r];
                    across[at] = a / sum;
                }
            for (int y = 0; y < rows; y++)
            {
                var line = o.AsSpan(y * w, w); line.Clear();
                for (int j = Math.Max(-r, -y); j <= Math.Min(r, rows - 1 - y); j++) { float q = k[j + r] / sum; var row = across.AsSpan((y + j) * w, w); for (int x = 0; x < w; x++) line[x] += row[x] * q; }
            }
            return o;
        }
    }

    sealed record Layers(byte[] Land, byte[] Course, byte[] Rose, byte[] Lines, byte[] Discs, byte[] Numbers, byte[] Flag, byte[] Letters, byte[] Card, byte[] Scratches);

    /// <summary>The landform's own shape above its edge, in page units.</summary>
    float Relief(SKPoint p) => Math.Clamp((float)(_ground.Sample(Projection.Unmap(p)) - LandformLevel) * LandRelief, -0.5f, 5);

    static void Scratch(SKCanvas c)
    {
        uint s = 5; float Next() { unchecked { s = s * 1664525 + 1013904223; return (s >> 8) / 16777216f; } }
        using var pen = Pen(0.5f);
        for (int i = 0; i < 170; i++)
        {
            float x = 60 + 1080 * Next(), y = 60 + 1080 * Next(), l = 8 + 52 * Next(), a = -0.7f + 1.2f * Next();
            pen.Color = SKColors.White.WithAlpha((byte)(25 + 100 * Next())); c.DrawLine(x, y, x + l * MathF.Cos(a), y + l * MathF.Sin(a), pen);
        }
    }

    // One texture each, the same on every plaque.
    static readonly Lazy<Mottle> Age = new(() => new(1, 330, 4)), Cloud = new(() => new(2, 150, 4)), Spot = new(() => new(3, 60, 4)), Rough = new(() => new(4, 6, 3)), Swell = new(() => new(5, 90, 3)),
        Fine = new(() => new(6, 3, 2)), Brush = new(() => new(7, 5, 2, 9)), Fleck = new(() => new(8, 28, 3)), Grain = new(() => new(9, 9, 3)), GrainGrey = new(() => new(10, 4, 2)),
        GrainDark = new(() => new(11, 6, 2)), GrainWarm = new(() => new(12, 11, 2)), StoneCloud = new(() => new(13, 260, 4)), StoneFace = new(() => new(14, 14, 4));

    void Strip(byte[] px, int side, float scale, int from, int to, Layers m, List<(SKPoint At, float Height)> discs, Bench bench)
    {
        int pad = Pad(scale), top = Math.Max(0, from - pad), end = Math.Min(side, to + pad), rows = end - top, n = rows * side;
        float[] Take(params byte[][] masks) { var f = bench.Next(); Array.Clear(f, 0, n); foreach (var b in masks) for (int i = 0; i < n; i++) f[i] = Math.Max(f[i], b[top * side + i] / 255f); return f; }
        float[] Soft(float[] f, float units) => bench.Soft(f, side, rows, Math.Max(0.05, units * scale));
        float[] Texture(Lazy<Mottle> of) { var f = bench.Next(); for (int y = 0; y < rows; y++) of.Value.Row(f, y * side, top + y, side); return f; }

        float[] land = Take(m.Land), disc = Take(m.Discs), flag = Take(m.Flag), letters = Take(m.Letters), card = Take(m.Card);
        var cuts = Take(m.Rose); var numbers = Take(m.Numbers); var fine = Take(m.Course); var lines = Take(m.Lines);
        for (int i = 0; i < n; i++)
        {
            cuts[i] = Math.Min(1, cuts[i] * (1 - disc[i]) * (1 - flag[i]) + numbers[i]);
            fine[i] *= (1 - disc[i]) * (1 - flag[i]) * (1 - cuts[i]); lines[i] *= 1 - disc[i];
        }
        float[] landEdge = Soft(land, 0.9f), landIn = Soft(land, 2), discEdge = Soft(disc, 0.5f), raised = Soft(letters, 0.45f), cardUp = Soft(card, 0.4f), flagUp = Soft(flag, 0.6f),
            cutDeep = Soft(cuts, 0.4f), cutFine = Soft(fine, 0.38f), cutLines = Soft(lines, 0.4f), scratch = Soft(Take(m.Scratches), 0.3f), rough = Texture(Rough), swell = Texture(Swell), grit = Texture(Fine), faceHs = Texture(StoneFace);

        var height = bench.Next(); Array.Clear(height, 0, n);
        for (int y = 0; y < rows; y++)
            for (int x = 0; x < side; x++)
            {
                int i = y * side + x; float ux = (x + 0.5f) / scale, uy = (top + y + 0.5f) / scale, dx = ux - Middle, dy = uy - Middle, r = MathF.Sqrt(dx * dx + dy * dy); if (r > Radius + 4) continue;
                float h = Bump(r, Radius - 9, 9) * 7 + Bump(r, Ring + 4, 4) * 4 + 2 * (1 - Step(Radius - 20, Radius - 16, r)) * Step(Ring + 6, Ring + 9, r);
                if (Math.Abs(r - (Radius - 16)) < 3) { float t = (r - (Radius - 16)) / 3; h += Math.Max(0, MathF.Cos(MathF.Atan2(dy, dx) * 300)) * (1 - t * t) * 1.3f; }
                if (landEdge[i] > 0)
                {
                    h += landEdge[i] * LandStep;
                    if (land[i] > 0) h += land[i] * (Math.Clamp((landIn[i] - 0.5f) * 2, 0, 1) * Relief(new SKPoint(ux, uy)) + rough[i] * LandRelief);
                }
                if (discEdge[i] > 0)
                {
                    float near = float.MaxValue, flat = 0; foreach (var d in discs) if (SKPoint.DistanceSquared(d.At, new SKPoint(ux, uy)) is var q && q < near) (near, flat) = (q, d.Height);
                    h = h * (1 - discEdge[i]) + flat * discEdge[i];
                }
                h += raised[i] * 3 + cardUp[i] * 2.3f + flagUp[i] * 2.6f * (1 - discEdge[i]) - cutDeep[i] * 2.6f - (cutFine[i] + cutLines[i]) * 1.7f;
                height[i] = h + swell[i] * 0.22f + grit[i] * 0.035f - scratch[i] * 0.35f;
            }

        float[] around = Soft(height, 3), inkDeep = Soft(cuts, 0.25f), inkFine = Soft(fine, 0.25f), inkLines = Soft(lines, 0.25f), halo = Soft(Take(m.Letters, m.Card), 1.8f), stoneFace = Soft(faceHs, 0.6f),
            age = Texture(Age), cloud = Texture(Cloud), spot = Texture(Spot), brush = Texture(Brush), fleck = Texture(Fleck), grain = Texture(Grain), grey = Texture(GrainGrey), dark = Texture(GrainDark), warm = Texture(GrainWarm), wash = Texture(StoneCloud);
        float left = CaptionEdge + Wide(StyleCredit, _semi, CaptionSize, 0) + 8, right = PageSide - CaptionEdge - Wide(Attribution.Text, _semi, CaptionSize, 0) - 8;

        var light = Unit(-0.52f, -0.62f, 0.59f); var half = Unit(light.X, light.Y, light.Z + 1);
        for (int y = from - top; y < to - top; y++)
            for (int x = 0; x < side; x++)
            {
                int i = y * side + x; float ux = (x + 0.5f) / scale, uy = (top + y + 0.5f) / scale, dx = ux - Middle, dy = uy - Middle, r = MathF.Sqrt(dx * dx + dy * dy), metal = Math.Clamp((Radius - r) * scale + 0.5f, 0, 1);
                int l = x > 0 ? i - 1 : i, e = x < side - 1 ? i + 1 : i, u = y > 0 ? i - side : i, d = y < rows - 1 ? i + side : i, lu = u - i + l, eu = u - i + e, ld = d - i + l, ed = d - i + e;
                float Across(float[] f) => (f[eu] - f[lu] + 2 * (f[e] - f[l]) + f[ed] - f[ld]) / 8 * scale; float Down(float[] f) => (f[ld] - f[lu] + 2 * (f[d] - f[u]) + f[ed] - f[eu]) / 8 * scale;
                Rgb c = default;
                if (metal > 0)
                {
                    float gx = Across(height), gy = Down(height), nz = 1 / MathF.Sqrt(1 + gx * gx + gy * gy), nx = -gx * nz, ny = -gy * nz;
                    float lit = Math.Max(0, nx * light.X + ny * light.Y + nz * light.Z) / light.Z, shine = MathF.Pow(Math.Clamp(nx * half.X + ny * half.Y + nz * half.Z, 0, 1), 26), sunk = Math.Clamp((around[i] - height[i]) * 0.16f, 0, 0.55f);
                    c = Copper.To(Brown, Step(-1, 1.3f, age[i])); c = c.To(Bright, Step(0.2f, 1.8f, cloud[i]) * 0.65f); c = c.To(Rose1, Step(0.4f, 1.9f, -cloud[i]) * 0.45f);
                    c = c.To(Tarnish, Step(0.9f, 2.2f, spot[i] * 0.6f - age[i] * 0.7f) * 0.42f * (1 - Step(Ring - 3, Ring + 1, r))) * (1 + brush[i] * 0.018f);
                    float green = land[i] * (1 - disc[i]);
                    if (green > 0)
                    {
                        var v = GreenDeep.To(GreenPale, Step(-1.4f, 1.3f, spot[i])); v = v.To(GreenDark, Step(0.5f, 1.8f, cloud[i]) * 0.55f); v = v.To(Rust, Step(1.1f, 2.2f, fleck[i]) * 0.5f);
                        c = c.To(v, green * 0.95f); c = c.To(Worn, Math.Clamp(1 - (landIn[i] - 0.5f) / 0.38f, 0, 1) * 0.55f * green);
                    }
                    float up = Math.Max(letters[i], card[i]); c = c.To(Polished, Math.Clamp(up * 0.8f + disc[i] * 0.55f, 0, 1) * 0.92f); c = c.To(Red, flag[i] * (1 - disc[i]) * 0.93f);
                    float ink = Math.Clamp(inkDeep[i] + inkFine[i] * 0.8f + inkLines[i] * 0.75f, 0, 1); c = c.To(Patina, ink * 0.86f); c = c.To(Shade, Math.Clamp(halo[i] * 1.3f - up * 2, 0, 1) * 0.85f);
                    c = c * ((0.36f + 0.66f * lit) * (1 - sunk)) + Glint * (shine * (0.30f - 0.18f * green) * (1 - ink * 0.9f));
                    c *= Math.Clamp(1.10f - ((ux - 330) * (ux - 330) + (uy - 300) * (uy - 300)) / 1.5e6f, 0.74f, 1.12f);
                }
                if (metal < 1)
                {
                    var s = Stone.To(StonePale, Step(-1, 1, grain[i])); s = s.To(StoneGrey, Step(0.7f, 1.3f, grey[i]) * 0.8f); s = s.To(StoneDark, Step(1.35f, 1.75f, dark[i]) * 0.85f); s = s.To(StoneWarm, Step(1.1f, 1.8f, warm[i]) * 0.5f);
                    // The stone is plainer behind the small print, so it reads.
                    float off = Math.Max(Math.Max(Math.Min(ux - left, right - ux), 1156 - uy), Math.Max(uy - 1178, 0)); s = s.To(Plain, (1 - Step(-4, 14, off)) * 0.8f);
                    s *= (0.86f + 0.05f * wash[i]) * Math.Clamp(1 + (Across(stoneFace) + Down(stoneFace)) * 0.175f, 0.7f, 1.3f);
                    float cast = 1 - Math.Clamp(MathF.Sqrt((dx - 9) * (dx - 9) + (dy - 11) * (dy - 11)) - Radius, 0, 24) / 24, touch = 1 - Math.Clamp(r - Radius, 0, 9) / 9;
                    s *= (1 - 0.62f * MathF.Pow(cast, 1.4f)) * (1 - 0.55f * touch * touch); c = s.To(c, metal);
                }
                int o = ((top + y) * side + x) * 4; px[o] = Byte(c.R); px[o + 1] = Byte(c.G); px[o + 2] = Byte(c.B); px[o + 3] = 255;
            }
    }

    static byte Byte(float v) => (byte)(Math.Clamp(v, 0, 1) * 255 + 0.5f);
    static (float X, float Y, float Z) Unit(float x, float y, float z) { float l = MathF.Sqrt(x * x + y * y + z * z); return (x / l, y / l, z / l); }
}
