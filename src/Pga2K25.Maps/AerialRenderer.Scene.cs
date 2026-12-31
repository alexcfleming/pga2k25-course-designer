using System.Numerics;
using System.Runtime.InteropServices;
using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// The Aerial map's picture. Triangles of ground and planting are drawn nearest-first by depth, 2 × 2 samples a pixel, a band
/// of rows at a time so a 300 dpi picture fits in memory. The light is one low sun with cast shadows and a soft sky. Then
/// everything off the golf is blurred and paled by how far off it is, and the whole is graded.
/// </summary>
public sealed partial class AerialRenderer
{
    // Colours of the ground in full light (linear, so not the printed ones).
    static readonly Vector3 DryPale = new(.56f, .455f, .25f), DryDeep = new(.41f, .36f, .18f), LushPale = new(.31f, .37f, .13f), LushDeep = new(.22f, .285f, .095f),
        RoughGreen = new(.20f, .30f, .07f), PathTone = new(.64f, .55f, .38f), FairwayEdge = new(.17f, .27f, .05f), FairwayGreen = new(.375f, .535f, .125f),
        GreenEdge = new(.25f, .35f, .055f), PuttingGreen = new(.56f, .70f, .27f), SandRim = new(.17f, .17f, .05f), SandTone = new(1.08f, .88f, .66f), Beach = new(.80f, .70f, .5f);
    static readonly Vector3 SunLight = Linear("#ffe6bd") * 4.9f, SkyLight = Linear("#b4cbe6") * 1.9f, EarthLight = Linear("#77743f") * 1.9f,
        WaterTone = Linear("#16405a"), Glint = Linear("#b9a882"), Beyond = Linear("#a9ab86");
    /// <summary>Two leaf colours for each kind of plant; every plant is somewhere between them.</summary>
    static readonly Dictionary<PlantLook, (Vector3 A, Vector3 B)> Leaves = new()
    {
        [PlantLook.Broadleaf] = (Linear("#566f2a"), Linear("#7d8a38")), [PlantLook.Conifer] = (Linear("#3f5f2c"), Linear("#5f7a3a")), [PlantLook.Rounded] = (Linear("#66803a"), Linear("#8c9a44")),
        [PlantLook.Spiky] = (Linear("#5c6b2c"), Linear("#8f8e3c")), [PlantLook.Twiggy] = (Linear("#7a7a40"), Linear("#a3965a")),
    };

    static Vector3 Linear(string hex)
    {
        var c = SKColor.Parse(hex); static float L(byte v) { float x = v / 255f; return x <= 0.04045f ? x / 12.92f : MathF.Pow((x + 0.055f) / 1.055f, 2.4f); }
        return new(L(c.Red), L(c.Green), L(c.Blue));
    }

    static float Step(float a, float b, float x) { x = Math.Clamp((x - a) / (b - a), 0, 1); return x * x * (3 - 2 * x); }

    // ---- noise ------------------------------------------------------------------------------------------------------

    static float Hash(int x, int y)
    {
        uint h = unchecked((uint)x * 374761393u + (uint)y * 668265263u); h = unchecked((h ^ (h >> 13)) * 1274126177u);
        return ((h ^ (h >> 16)) & 0xffffff) / 16777216f;
    }

    static float Value(float x, float y)
    {
        float fx = MathF.Floor(x), fy = MathF.Floor(y); int i = (int)fx, j = (int)fy; fx = x - fx; fy = y - fy;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        float a = Hash(i, j), b = Hash(i + 1, j), c = Hash(i, j + 1), d = Hash(i + 1, j + 1);
        return a + (b - a) * fx + (c + (d - c) * fx - a - (b - a) * fx) * fy;
    }

    /// <summary>Cloudy noise, 0 to 1 and mostly near the middle.</summary>
    static float Clouds(float x, float y) => Value(x, y) * .5f + Value(x * 2.1f + 7, y * 2.1f + 7) * .3f + Value(x * 4.3f + 3, y * 4.3f + 3) * .2f;

    // ---- planting -----------------------------------------------------------------------------------------------------

    readonly record struct Plant(Vector3 Foot, float Turn, Vector3 Size, PlantLook Look, Vector3 Leaf, bool Tree);
    readonly List<Plant> _plants;

    List<Plant> Plants()
    {
        var random = new Random(77); var all = new List<Plant>();
        foreach (var p in GreensBook.PlantSpots.Of(_course))
        {
            var at = Flat(p.At); if (Math.Abs(at.X) > Half || Math.Abs(at.Y) > Half) continue;
            float ground = Height(at); if (HasSea && ground <= _sea) continue;
            var look = p.Species.Look; bool tree = look is PlantLook.Broadleaf or PlantLook.Conifer;
            // Bushes are drawn half as large again and trees a little larger, or they are lost at this distance.
            float tall = (float)(PlantSpecies.StandardFeet(look) * 0.3048 * p.Scale) * (tree ? 1.15f : 1.5f);
            float R() => random.NextSingle();
            var (a, b) = Leaves[look];
            all.Add(new(new(at.X, ground - (float)p.SunkMetres - .2f, at.Y), R() * MathF.Tau, new Vector3(.95f + .2f * R(), .9f + .2f * R(), .95f + .2f * R()) * tall, look, Vector3.Lerp(a, b, R()), tree));
        }
        return all;
    }

    /// <summary>One plant's shape, a metre tall: corners, which way each faces, and how bright its leaves are there.</summary>
    sealed record Shape(Vector3[] At, Vector3[] Faces, float[] Shade);
    static readonly Dictionary<PlantLook, Shape> Shapes = new()
    {
        [PlantLook.Broadleaf] = Clumps(5, (0, .62f, 0, .3f, .3f, true), (.2f, .5f, .08f, .22f, .22f, true), (-.18f, .52f, .12f, .23f, .23f, true), (.02f, .48f, -.2f, .23f, .22f, true), (-.04f, .18f, 0, .05f, .22f, false)),
        [PlantLook.Conifer] = Cone(),
        [PlantLook.Rounded] = Clumps(9, (0, .38f, 0, .62f, .55f, true), (.4f, .28f, .15f, .4f, .36f, false)),
        [PlantLook.Spiky] = Clumps(11, (0, .35f, 0, .7f, .5f, true), (-.45f, .25f, .2f, .42f, .35f, false)),
        [PlantLook.Twiggy] = Clumps(13, (0, .35f, 0, .6f, .5f, true)),
    };

    static Shape Clumps(int seed, params (float X, float Y, float Z, float Wide, float Tall, bool Fine)[] parts)
    {
        var random = new Random(seed); var at = new List<Vector3>(); var faces = new List<Vector3>(); var shade = new List<float>();
        float t = (1 + MathF.Sqrt(5)) / 2;
        Vector3[] v = [new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0), new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t), new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1)];
        int[] f = [0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8, 3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1];
        foreach (var part in parts)
        {
            var corners = new List<Vector3>();
            for (int i = 0; i < f.Length; i += 3)
            {
                Vector3 a = Vector3.Normalize(v[f[i]]), b = Vector3.Normalize(v[f[i + 1]]), c = Vector3.Normalize(v[f[i + 2]]);
                if (!part.Fine) { corners.AddRange([a, b, c]); continue; }
                Vector3 ab = Vector3.Normalize(a + b), bc = Vector3.Normalize(b + c), ca = Vector3.Normalize(c + a);
                corners.AddRange([a, ab, ca, ab, b, bc, ca, bc, c, ab, bc, ca]);
            }
            var bump = new Dictionary<(int, int, int), float>();
            foreach (var p in corners)
            {
                var key = ((int)MathF.Round(p.X * 500), (int)MathF.Round(p.Y * 500), (int)MathF.Round(p.Z * 500));
                if (!bump.TryGetValue(key, out float m)) bump[key] = m = .82f + .32f * random.NextSingle();
                at.Add(new(part.X + p.X * part.Wide * m, part.Y + p.Y * part.Tall * m, part.Z + p.Z * part.Wide * m));
                faces.Add(p + new Vector3(0, .25f, 0));
                shade.Add((.62f + .5f * Math.Max(0, part.Y + p.Y * part.Tall)) * (.85f + .3f * random.NextSingle()));
            }
        }
        return new([.. at], [.. faces], [.. shade]);
    }

    static Shape Cone()
    {
        const int round = 9, rows = 3; const float wide = .24f, tall = .95f, low = .045f; var at = new List<Vector3>(); var faces = new List<Vector3>();
        Vector3 At(int i, int j) { float a = i * MathF.Tau / round, r = wide * (1 - j / (float)rows); return new(MathF.Cos(a) * r, low + tall * j / rows, MathF.Sin(a) * r); }
        Vector3 Face(int i) { float a = i * MathF.Tau / round; return new(MathF.Cos(a), wide / tall, MathF.Sin(a)); }
        for (int j = 0; j < rows; j++)
            for (int i = 0; i < round; i++)
            {
                at.AddRange([At(i, j), At(i + 1, j), At(i, j + 1)]); faces.AddRange([Face(i), Face(i + 1), Face(i)]);
                if (j < rows - 1) { at.AddRange([At(i + 1, j), At(i + 1, j + 1), At(i, j + 1)]); faces.AddRange([Face(i + 1), Face(i + 1), Face(i)]); }
            }
        return new([.. at], [.. faces], [.. at.Select(p => .6f + .5f * (p.Y - .52f + tall / 2))]);
    }

    // ---- triangles -----------------------------------------------------------------------------------------------------

    /// <summary>Corners in pixels with a depth that grows toward the eye (or the sun).</summary>
    readonly record struct Corner(float X, float Y, float Near);

    /// <summary>Calls <paramref name="hit"/> for each pixel centre in rows [from, to) inside the triangle, with its depth and corner weights.</summary>
    static void Fill<T>(in Corner a, in Corner b, in Corner c, int width, int from, int to, ref T hit) where T : struct, IHit
    {
        float top = MathF.Min(a.Y, MathF.Min(b.Y, c.Y)), foot = MathF.Max(a.Y, MathF.Max(b.Y, c.Y));
        int y0 = Math.Max(from, (int)MathF.Ceiling(top - .5f)), y1 = Math.Min(to - 1, (int)MathF.Ceiling(foot - .5f) - 1); if (y0 > y1) return;
        float left = MathF.Min(a.X, MathF.Min(b.X, c.X)), right = MathF.Max(a.X, MathF.Max(b.X, c.X)); if (right < 0 || left > width) return;
        float area = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X); if (MathF.Abs(area) < 1e-9f) return;
        float k = 1 / area;
        // Weights of b and c as planes over the picture.
        float ub = (c.Y - a.Y) * k, vb = -(c.X - a.X) * k, uc = -(b.Y - a.Y) * k, vc = (b.X - a.X) * k;
        int xa = Math.Max(0, (int)MathF.Ceiling(left - .5f)), xb = Math.Min(width - 1, (int)MathF.Ceiling(right - .5f) - 1);
        const float slack = -1e-5f;
        for (int y = y0; y <= y1; y++)
        {
            float dy = y + .5f - a.Y; bool within = false;
            for (int x = xa; x <= xb; x++)
            {
                float dx = x + .5f - a.X, wb = dx * ub + dy * vb, wc = dx * uc + dy * vc;
                if (wb < slack || wc < slack || wb + wc > 1 - slack) { if (within) break; continue; }
                within = true;
                hit.At(x, y, a.Near + (b.Near - a.Near) * wb + (c.Near - a.Near) * wc, wb, wc);
            }
        }
    }

    interface IHit { void At(int x, int y, float near, float wb, float wc); }

    struct DepthOnly(float[] depth, int width) : IHit
    {
        public readonly void At(int x, int y, float near, float wb, float wc) { ref float d = ref depth[y * width + x]; if (near > d) d = near; }
    }

    struct Ground(float[] depth, byte[] kind, int width, int from) : IHit
    {
        public readonly void At(int x, int y, float near, float wb, float wc) { int q = (y - from) * width + x; if (near > depth[q]) { depth[q] = near; kind[q] = 1; } }
    }

    struct Lit(float[] depth, byte[] kind, Vector3[] colour, int width, int from) : IHit
    {
        public Vector3 A, B, C;
        public readonly void At(int x, int y, float near, float wb, float wc)
        {
            int q = (y - from) * width + x; if (near <= depth[q]) return;
            depth[q] = near; kind[q] = 2; colour[q] = A + (B - A) * wb + (C - A) * wc;
        }
    }

    /// <summary>Everything standing on the ground: corners in the world, their colours in the light, and three corners a triangle.</summary>
    sealed record Standing(Vector3[] At, Vector3[] Colour);

    Standing Stand()
    {
        var starts = new int[_plants.Count + 1];
        for (int i = 0; i < _plants.Count; i++) starts[i + 1] = starts[i] + Shapes[_plants[i].Look].At.Length;
        var flags = Flags(); int planted = starts[^1];
        var at = new Vector3[planted + flags.Count]; var colour = new Vector3[at.Length];
        Parallel.For(0, _plants.Count, i =>
        {
            var p = _plants[i]; var shape = Shapes[p.Look]; float s = MathF.Sin(p.Turn), c = MathF.Cos(p.Turn); float shade = Shade(p.Foot.X, p.Foot.Z);
            for (int k = 0, q = starts[i]; k < shape.At.Length; k++, q++)
            {
                Vector3 v = shape.At[k] * p.Size, f = shape.Faces[k];
                at[q] = p.Foot + new Vector3(v.X * c + v.Z * s, v.Y, -v.X * s + v.Z * c);
                colour[q] = p.Leaf * shape.Shade[k] * Light(Vector3.Normalize(new(f.X * c + f.Z * s, f.Y, -f.X * s + f.Z * c)), shade);
            }
        });
        for (int i = 0; i < flags.Count; i++) (at[planted + i], colour[planted + i]) = flags[i];
        return new(at, colour);
    }

    /// <summary>A red flag at each hole's first pin, far larger than life, facing the viewer.</summary>
    List<(Vector3, Vector3)> Flags()
    {
        var all = new List<(Vector3, Vector3)>(); var side = _camera.Right; var up = Vector3.UnitY;
        Vector3 white = Linear("#f6f3e6") * 1.7f, red = Linear("#c8321f") * .8f + Linear("#5a120a");
        void Sheet(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 colour) { foreach (var v in new[] { a, b, c, a, c, d }) all.Add((v, colour)); }
        foreach (var h in _holes)
        {
            var at = Flat(h.Hole.Pins.Count > 0 ? h.Hole.Pins[0] : h.Route[^1]); var foot = new Vector3(at.X, Height(at), at.Y);
            Sheet(foot - side * .35f, foot + side * .35f, foot + side * .35f + up * 11, foot - side * .35f + up * 11, white);
            Sheet(foot + up * 7.2f, foot + side * 6.5f + up * 7.2f, foot + side * 6.5f + up * 11, foot + up * 11, red);
        }
        return all;
    }

    // ---- light ---------------------------------------------------------------------------------------------------------

    /// <summary>What a surface facing <paramref name="n"/> sends back, before its own colour, with this much sun reaching it.</summary>
    Vector3 Light(Vector3 n, float sun) => (SunLight * (Math.Max(0, Vector3.Dot(n, _sun)) * sun) + Vector3.Lerp(EarthLight, SkyLight, n.Y * .5f + .5f)) / MathF.PI;

    /// <summary>How much sun gets past a few soft clouds.</summary>
    static float Shade(float x, float z) => 1 - .42f * Step(.53f, .66f, Clouds(x / 520 + 1.06f, z / 520 + .28f));

    const int ShadowSize = 4096;
    /// <summary>The course as the sun sees it: how near the sun the first thing in each cell is.</summary>
    sealed class ShadowMap
    {
        public required float[] Near; public required Vector3 Middle, Right, Up, Sun; public required float Reach;
        public Corner See(Vector3 p) { var d = p - Middle; float k = ShadowSize / (2 * Reach); return new(Vector3.Dot(d, Right) * k + ShadowSize / 2f, Vector3.Dot(d, Up) * k + ShadowSize / 2f, Vector3.Dot(d, Sun)); }

        /// <summary>The share of the sun that reaches a spot, softened over a few cells.</summary>
        public float At(Vector3 p, Vector3 n)
        {
            var s = See(p + n * 1.2f); float near = s.Near + 2.4f, sum = 0;
            if (s.X < 4 || s.Y < 4 || s.X > ShadowSize - 5 || s.Y > ShadowSize - 5) return 1;
            for (int j = 0; j < 4; j++)
                for (int i = 0; i < 4; i++)
                {
                    float x = s.X + (i - 1.5f) * 1.1f - .5f, y = s.Y + (j - 1.5f) * 1.1f - .5f; int u = (int)x, v = (int)y, q = v * ShadowSize + u; float a = x - u, b = y - v;
                    float t = (Near[q] <= near ? 1 - a : 0) + (Near[q + 1] <= near ? a : 0), l = (Near[q + ShadowSize] <= near ? 1 - a : 0) + (Near[q + ShadowSize + 1] <= near ? a : 0);
                    sum += t * (1 - b) + l * b;
                }
            return sum / 16;
        }
    }

    ShadowMap CastShadows(Standing standing)
    {
        float x0 = _hull.Min(p => p.X), x1 = _hull.Max(p => p.X), z0 = _hull.Min(p => p.Y), z1 = _hull.Max(p => p.Y); var middle = new Vector2((x0 + x1) / 2, (z0 + z1) / 2);
        var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, _sun)); if (!float.IsFinite(right.X)) right = Vector3.UnitX;
        var map = new ShadowMap
        {
            Near = new float[ShadowSize * ShadowSize], Middle = new(middle.X, Height(middle), middle.Y), Right = right, Up = Vector3.Cross(_sun, right), Sun = _sun,
            Reach = Math.Min(1150, new Vector2(x1 - x0, z1 - z0).Length() / 2 * 1.12f),
        };
        Array.Fill(map.Near, float.NegativeInfinity);
        const int step = 2, m = (N - 1) / step + 1; var ground = new Corner[m * m];
        Parallel.For(0, m, j => { for (int i = 0; i < m; i++) ground[j * m + i] = map.See(new(i * step * Cell - Half, _ground[j * step * N + i * step], j * step * Cell - Half)); });
        var stood = new Corner[standing.At.Length]; Parallel.For(0, stood.Length, i => stood[i] = map.See(standing.At[i]));
        const int band = 128;
        Parallel.For(0, ShadowSize / band, b =>
        {
            int from = b * band, to = from + band; var hit = new DepthOnly(map.Near, ShadowSize);
            Grid(ground, m, from, to, ShadowSize, ref hit);
            for (int i = 0; i < stood.Length; i += 3) Fill(stood[i], stood[i + 1], stood[i + 2], ShadowSize, from, to, ref hit);
        });
        return map;
    }

    /// <summary>Every square of a grid of corners as two triangles. Corners behind the eye have no depth and are passed over.</summary>
    static void Grid<T>(Corner[] g, int m, int from, int to, int width, ref T hit) where T : struct, IHit
    {
        for (int j = 0; j < m - 1; j++)
            for (int i = 0; i < m - 1; i++)
            {
                ref readonly var a = ref g[j * m + i]; ref readonly var b = ref g[j * m + i + 1]; ref readonly var c = ref g[(j + 1) * m + i]; ref readonly var d = ref g[(j + 1) * m + i + 1];
                if (a.Y < from && b.Y < from && c.Y < from && d.Y < from || a.Y > to && b.Y > to && c.Y > to && d.Y > to || float.IsNaN(a.Near + b.Near + c.Near + d.Near)) continue;
                Fill(a, c, b, width, from, to, ref hit); Fill(b, c, d, width, from, to, ref hit);
            }
    }

    // ---- the surfaces on the ground ----------------------------------------------------------------------------------------

    const int MaskSize = 4096;
    sealed record Masks(byte[] Fairway, byte[] Green, byte[] Sand, byte[] Rough, byte[] Bare, byte[] Tufts, byte[]? Water);

    Masks Surfaces()
    {
        byte[] fairway = [], green = [], sand = [], rough = [], heavy = [], bare = [], waste = [], tufts = []; byte[]? water = null;
        var l = _layers;
        Parallel.Invoke(
            () => fairway = Cover(MaskSize, (c, p) => Areas(c, p, l.Fairways)),
            () => green = Cover(MaskSize, (c, p) => Areas(c, p, l.Greens)),
            () => sand = Cover(MaskSize, (c, p) => Areas(c, p, l.MergedBunkers(_o.MergeBunkers ? _o.BunkerMergeMetres : 1), SKPathFillType.EvenOdd)),
            () => rough = Cover(MaskSize, (c, p) => Areas(c, p, l.Grass.Except(l.HeavyRough))),
            () => heavy = Cover(MaskSize, (c, p) => Areas(c, p, l.HeavyRough)),
            () => bare = Cover(MaskSize, (c, p) => { Lines(c, p, l.Roads, 3); Areas(c, p, l.PathAreas); if (_o.ShowPaths) Lines(c, p, l.Paths, 2.5); }),
            () => waste = Soft(Cover(MaskSize, (c, p) => { Areas(c, p, l.WasteAreas); Lines(c, p, l.WasteRibbons); Dabs(c, p, l.WasteBrushes); }), 3),
            () => tufts = Soft(Cover(MaskSize, (c, p) =>
            {
                foreach (var o in _course.PlacedObjects.Where(o => o.Species?.Kind == PlantKind.Grass)) c.DrawCircle((float)o.Position.X, (float)o.Position.Z, (float)Math.Clamp(o.Scale * .55, .4, 2.2), p);
            }), 1),
            () =>
            {
                if (l.WaterAreas.Count + l.WaterRibbons.Count + l.WaterBodies.Count + l.WaterWalls.Count == 0) return;
                water = Cover(MaskSize, (c, p) =>
                {
                    Areas(c, p, l.WaterAreas); Lines(c, p, l.WaterRibbons); foreach (var body in l.WaterBodies) Areas(c, p, body, SKPathFillType.EvenOdd);
                    for (int i = 0; i < l.WaterWalls.Count; i++) { p.BlendMode = SKBlendMode.SrcOver; Areas(c, p, [l.WaterWalls[i]]); p.BlendMode = SKBlendMode.Clear; Areas(c, p, l.WaterWallOver[i]); }
                    p.BlendMode = SKBlendMode.SrcOver;
                });
            });
        for (int i = 0; i < rough.Length; i++) { rough[i] = Math.Max(rough[i], (byte)(heavy[i] / 2)); bare[i] = Math.Max(bare[i], (byte)(waste[i] * .55f)); }
        return new(fairway, green, sand, rough, bare, tufts, water);

        static byte[] Soft(byte[] m, float sigma)
        {
            if (Array.TrueForAll(m, v => v == 0)) return m;
            using var bm = new SKBitmap(new SKImageInfo(MaskSize, MaskSize, SKColorType.Alpha8, SKAlphaType.Premul)); Marshal.Copy(m, 0, bm.GetPixels(), m.Length);
            using var to = new SKBitmap(bm.Info);
            using (var c = new SKCanvas(to)) using (var p = new SKPaint { ImageFilter = SKImageFilter.CreateBlur(sigma, sigma) }) { c.Clear(); c.DrawBitmap(bm, 0, 0, p); }
            Marshal.Copy(to.GetPixels(), m, 0, m.Length); return m;
        }
    }

    static float Read(byte[] m, float x, float z)
    {
        const float k = MaskSize / (2 * Half); float u = (x + Half) * k - .5f, v = (z + Half) * k - .5f; int i = (int)u, j = (int)v;
        if (u < 0 || v < 0 || i >= MaskSize - 1 || j >= MaskSize - 1) return 0;
        int q = j * MaskSize + i; float a = u - i, b = v - j;
        return ((m[q] * (1 - a) + m[q + 1] * a) * (1 - b) + (m[q + MaskSize] * (1 - a) + m[q + MaskSize + 1] * a) * b) / 255;
    }

    /// <summary>How dry the native ground is, 0 to 1: full where the planting is bushes and grasses, less the more trees stand near the holes.</summary>
    float Dryness()
    {
        double square = 0; for (int i = 0; i < _zone.Length; i++) if (_zone[i] < 0) square += Cell * Cell;
        if (HasSea) return .45f;
        double trees = _plants.Count(p => p.Tree && Sample(_zone, p.Foot.X, p.Foot.Z) < 60) / Math.Max(1, square / 10000);
        return (float)Math.Clamp(1 - trees / 8 * .8, .2, 1);
    }

    /// <summary>The colour and light of one spot on the ground.</summary>
    Vector3 GroundColour(Vector3 w, Masks m, ShadowMap shadows, float[] hollows, float[] outerX, float[] outerZ, float dryness)
    {
        float x = w.X, z = w.Z; bool inside = Math.Abs(x) < Half && Math.Abs(z) < Half;
        Vector3 n;
        if (inside)
        {
            const float d = 2; n = Vector3.Normalize(new(Sample(_ground, x - d, z) - Sample(_ground, x + d, z), 2 * d, Sample(_ground, x, z - d) - Sample(_ground, x, z + d)));
        }
        else n = Vector3.Normalize(new(-Outer(outerX, x, z), 1, -Outer(outerZ, x, z)));

        float fairway = inside ? Read(m.Fairway, x, z) : 0, green = inside ? Read(m.Green, x, z) : 0, sand = inside ? Read(m.Sand, x, z) : 0;
        float big = Clouds(x / 140, z / 140), mid = Clouds(x / 23, z / 23), fine = Clouds(x / 4.2f, z / 4.2f);
        var colour = Vector3.Lerp(Vector3.Lerp(LushPale, LushDeep, big), Vector3.Lerp(DryPale, DryDeep, big), Math.Clamp(dryness + (big - .5f) * .55f, 0, 1));
        colour *= .72f + .38f * mid + .3f * (fine - .35f);
        // Hollows darker, crests paler, steep faces a little warmer.
        colour *= 1 + Math.Clamp(Sample(hollows, x, z), -.5f, .35f) * .7f;
        colour = Vector3.Lerp(colour, colour * new Vector3(1.12f, 1.02f, .9f), Step(.04f, .2f, 1 - n.Y));
        if (inside)
        {
            colour = Vector3.Lerp(colour, Vector3.Lerp(new(.225f, .235f, .085f), new(.53f, .44f, .2f), fine) * (.8f + .4f * mid), Step(.12f, .7f, Read(m.Tufts, x, z)) * .62f);
            colour = Vector3.Lerp(colour, RoughGreen * (.82f + .3f * mid + .12f * fine), Step(.25f, .65f, Read(m.Rough, x, z)));
            colour = Vector3.Lerp(colour, PathTone * (.9f + .2f * fine), Step(.3f, .7f, Read(m.Bare, x, z)));
            colour = Vector3.Lerp(colour, FairwayEdge, Step(.12f, .5f, fairway) * .85f);
            colour = Vector3.Lerp(colour, FairwayGreen * (.88f + .2f * mid + .08f * fine), Step(.55f, .9f, fairway));
            colour = Vector3.Lerp(colour, GreenEdge, Step(.06f, .45f, green) * .9f);
            colour = Vector3.Lerp(colour, PuttingGreen * (.95f + .08f * mid), Step(.5f, .85f, green));
            float full = Step(.3f, .7f, sand);
            colour = Vector3.Lerp(colour, SandRim, Step(.02f, .3f, sand) * (1 - full) * .5f);
            colour = Vector3.Lerp(colour, SandTone * (.97f + .06f * fine), full);
        }
        if (HasSea && w.Y < _sea + 1.8f) colour = Vector3.Lerp(Beach, colour, Step(_sea + .4f, _sea + 1.8f, w.Y));

        // A bunker's floor sits below its lip, so the light tilts at its edge. Native ground is uneven; mown ground isn't.
        if (sand > .02f) n = Vector3.Normalize(n + new Vector3(Read(m.Sand, x + 1.3f, z) - Read(m.Sand, x - 1.3f, z), 0, Read(m.Sand, x, z + 1.3f) - Read(m.Sand, x, z - 1.3f)) * .5f);
        float wild = .28f * (1 - Step(.3f, .7f, Math.Max(fairway, Math.Max(green, sand))));
        if (wild > 0) n = Vector3.Normalize(n + new Vector3(Clouds(x / 3, z / 3) - .5f, 0, Clouds(z / 3 + 9, x / 3 + 9) - .5f) * wild);

        float sun = Shade(x, z); if (inside && Vector3.Dot(n, _sun) > 0) sun *= shadows.At(w, n);
        var lit = colour * Light(n, sun);
        if (inside && m.Water is { } water && Step(.35f, .65f, Read(water, x, z)) is > 0 and var wet) lit = Vector3.Lerp(lit, WaterColour(w, shadows), wet);
        return lit;
    }

    Vector3 WaterColour(Vector3 w, ShadowMap shadows)
    {
        float x = w.X, z = w.Z, qx = x / 17 + 1.15f, qz = z / 17 + 1.1f;
        var n = Vector3.Normalize(new((Clouds(qx, qz) - .5f) * .32f + (Value(z / 9 - .95f, x / 9 - .29f) - .5f) * .1f, 1, (Clouds(qx + 31, qz + 31) - .5f) * .32f));
        float sun = Math.Abs(x) < Half && Math.Abs(z) < Half ? shadows.At(w, Vector3.UnitY) : 1;
        var toEye = Vector3.Normalize(_camera.At - w); var half = Vector3.Normalize(toEye + _sun); float vh = Math.Max(0, Vector3.Dot(toEye, half));
        float fresnel = MathF.Pow(2, (-5.55473f * vh - 6.98316f) * vh);
        var glint = (Glint * (1 - fresnel) + new Vector3(fresnel)) * (.25f / MathF.PI * 36 * MathF.Pow(Math.Max(0, Vector3.Dot(n, half)), 70));
        return WaterTone * Light(n, sun) + SunLight * glint * (Math.Max(0, Vector3.Dot(n, _sun)) * sun);
    }

    // ---- the land past the plot, made up ------------------------------------------------------------------------------------

    const int OuterN = 221; const float OuterHalf = 4500, OuterCell = 2 * OuterHalf / (OuterN - 1);

    float Past(float x, float z)
    {
        float over = Math.Max(0, Math.Max(Math.Abs(x), Math.Abs(z)) - Half), w = MathF.Exp(-over / 500);
        return Sample(_ground, x, z) * w + (_edge + MathF.Sin(x / 130 + z / 310) * MathF.Sin(z / 170 - x / 420) * 13) * (1 - w);
    }

    static float Outer(float[] m, float x, float z)
    {
        float u = Math.Clamp((x + OuterHalf) / OuterCell, 0, OuterN - 1.001f), v = Math.Clamp((z + OuterHalf) / OuterCell, 0, OuterN - 1.001f); int i = (int)u, j = (int)v, q = j * OuterN + i; float a = u - i, b = v - j;
        return (m[q] * (1 - a) + m[q + 1] * a) * (1 - b) + (m[q + OuterN] * (1 - a) + m[q + OuterN + 1] * a) * b;
    }

    // ---- the picture -----------------------------------------------------------------------------------------------------------

    /// <summary>The picture at <paramref name="scale"/> pixels per page unit (at most <see cref="MaxArtScale"/>), painted once and kept.</summary>
    SKImage Art(float scale)
    {
        scale = Math.Min(scale, MaxArtScale);
        if (_art is not null && _artScale >= scale) return _art;
        _art?.Dispose(); _artScale = scale;
        return _art = Paint((int)MathF.Round(PageW * scale), (int)MathF.Round(PictureH * scale));
    }

    SKImage Paint(int width, int height)
    {
        const int s = 2; int w = width * s, h = height * s;
        var masks = Surfaces(); var standing = Stand(); var shadows = CastShadows(standing); float dryness = Dryness();
        var hollows = new float[N * N];
        Parallel.For(0, N, j =>
        {
            const int r = 6; int u = Math.Max(0, j - r) * N, d = Math.Min(N - 1, j + r) * N;
            for (int i = 0; i < N; i++) hollows[j * N + i] = (_ground[j * N + i] - (_ground[j * N + Math.Max(0, i - r)] + _ground[j * N + Math.Min(N - 1, i + r)] + _ground[u + i] + _ground[d + i]) / 4) * 22 / 128;
        });

        Corner See(Vector3 p) { var q = _camera.See(p); return q.Z < 50 ? new(0, 0, float.NaN) : new((q.X + 1) / 2 * w, (1 - q.Y) / 2 * h, 1 / q.Z); }
        var ground = new Corner[N * N]; Parallel.For(0, N, j => { for (int i = 0; i < N; i++) ground[j * N + i] = See(new(i * Cell - Half, _ground[j * N + i], j * Cell - Half)); });
        var outer = new Corner[OuterN * OuterN]; var outerX = new float[outer.Length]; var outerZ = new float[outer.Length];
        Parallel.For(0, OuterN, j =>
        {
            for (int i = 0; i < OuterN; i++)
            {
                float x = i * OuterCell - OuterHalf, z = j * OuterCell - OuterHalf, y = Past(x, z), inn = Half - Math.Max(Math.Abs(x), Math.Abs(z)); int q = j * OuterN + i;
                outerX[q] = (Past(x + 30, z) - Past(x - 30, z)) / 60; outerZ[q] = (Past(x, z + 30) - Past(x, z - 30)) / 60;
                if (inn > 0) y -= inn > 85 ? 70 : 1.5f;   // under the plot's own ground
                outer[q] = See(new(x, y, z));
            }
        });
        var stood = new Corner[standing.At.Length]; Parallel.For(0, stood.Length, i => stood[i] = See(standing.At[i]));

        var light = new Vector3[width * height]; var blur = new float[width * height]; float most = height / 62f;
        const int band = 32;
        Parallel.For(0, (height + band - 1) / band, b =>
        {
            int from = b * band, to = Math.Min(height, from + band), rows = (to - from) * s;
            var depth = new float[rows * w]; var kind = new byte[depth.Length]; var colour = new Vector3[depth.Length];
            var turf = new Ground(depth, kind, w, from * s); Grid(ground, N, from * s, to * s, w, ref turf); Grid(outer, OuterN, from * s, to * s, w, ref turf);
            var lit = new Lit(depth, kind, colour, w, from * s);
            for (int i = 0; i < stood.Length; i += 3)
            {
                if (float.IsNaN(stood[i].Near + stood[i + 1].Near + stood[i + 2].Near)) continue;
                lit.A = standing.Colour[i]; lit.B = standing.Colour[i + 1]; lit.C = standing.Colour[i + 2];
                Fill(stood[i], stood[i + 1], stood[i + 2], w, from * s, to * s, ref lit);
            }

            for (int y = from; y < to; y++)
                for (int x = 0; x < width; x++)
                {
                    // Samples of the same ground close together are coloured once.
                    Vector3 sum = Vector3.Zero, spot = Vector3.Zero; float grounds = 0, wets = 0, inverse = 0, wetX = 0, wetY = 0, gx = 0, gy = 0, lo = float.MaxValue, hi = 0, nearest = 0;
                    Vector3 Where(float px, float py, float near) => _camera.At + _camera.Out(px / w * 2 - 1, 1 - py / h * 2) / near;
                    for (int k = 0; k < s * s; k++)
                    {
                        int px = x * s + k % s, py = y * s + k / s, q = (py - from * s) * w + px; float near = depth[q]; int what = kind[q];
                        if (HasSea)
                        {
                            float fall = _camera.Out((px + .5f) / w * 2 - 1, 1 - (py + .5f) / h * 2).Y, sea = fall < 0 ? fall / (_sea + .3f - _camera.At.Y) : 0;
                            if (sea > near) { near = sea; what = 3; }
                        }
                        nearest = Math.Max(nearest, near);
                        if (what == 0) sum += Beyond;
                        else if (what == 2) sum += colour[q];
                        else if (what == 3) { wets++; wetX += px + .5f; wetY += py + .5f; }
                        else { grounds++; inverse += near; gx += px + .5f; gy += py + .5f; lo = Math.Min(lo, near); hi = Math.Max(hi, near); }
                    }
                    if (grounds > 0)
                    {
                        if (hi < lo * 1.004f) { spot = Where(gx / grounds, gy / grounds, inverse / grounds); sum += GroundColour(spot, masks, shadows, hollows, outerX, outerZ, dryness) * grounds; }
                        else
                            for (int k = 0; k < s * s; k++)
                            {
                                int px = x * s + k % s, py = y * s + k / s, q = (py - from * s) * w + px; if (kind[q] != 1) continue;
                                if (HasSea && _camera.Out((px + .5f) / w * 2 - 1, 1 - (py + .5f) / h * 2).Y is < 0 and var fall && fall / (_sea + .3f - _camera.At.Y) > depth[q]) continue;
                                sum += GroundColour(Where(px + .5f, py + .5f, depth[q]), masks, shadows, hollows, outerX, outerZ, dryness);
                            }
                    }
                    if (wets > 0)
                    {
                        float fx = wetX / wets, fy = wetY / wets, near = _camera.Out(fx / w * 2 - 1, 1 - fy / h * 2).Y / (_sea + .3f - _camera.At.Y);
                        sum += WaterColour(Where(fx, fy, near), shadows) * wets;
                    }
                    int at = y * width + x; light[at] = sum / (s * s);
                    if (nearest <= 0) { blur[at] = 1; continue; }
                    var hit = Where((x + .5f) * s, (y + .5f) * s, nearest);
                    float past = MathF.Sqrt(MathF.Pow(Math.Max(0, Math.Abs(hit.X) - Half), 2) + MathF.Pow(Math.Max(0, Math.Abs(hit.Z) - Half), 2));
                    blur[at] = Step(-6, 170, Sample(_zone, hit.X, hit.Z) + past);
                }
        });
        return Finish(light, blur, width, height, most);
    }

    /// <summary>Blurs and pales what is off the golf, then sets the tones of the whole picture.</summary>
    static SKImage Finish(Vector3[] light, float[] off, int width, int height, float most)
    {
        const int taps = 64; var spread = new Vector2[taps];
        for (int i = 0; i < taps; i++) { float a = i * 2.39996f, f = MathF.Sqrt(i / (float)taps); spread[i] = new(MathF.Cos(a) * f, MathF.Sin(a) * f); }
        var reach = new float[off.Length]; Parallel.For(0, height, y => { for (int q = y * width; q < (y + 1) * width; q++) reach[q] = MathF.Pow(off[q], .7f) * most; });
        var pixels = new byte[width * height * 4]; var weigh = new Vector3(.3f, .59f, .11f);
        Parallel.For(0, height, y =>
        {
            for (int x = 0; x < width; x++)
            {
                int at = y * width + x; float r = reach[at], w = 1; var sum = light[at];
                if (r > .6f)
                    for (int i = 1; i < taps; i++)
                    {
                        var t = spread[i] * r; int q = Math.Clamp((int)MathF.Round(y + t.Y), 0, height - 1) * width + Math.Clamp((int)MathF.Round(x + t.X), 0, width - 1); float far = spread[i].Length() * r;
                        // A sharp spot doesn't bleed into the blur beside it; bright ones spread a little more.
                        float k = Step(far - 1.5f, far + .5f, reach[q] + .4f); if (k <= 0) continue;
                        var c0 = light[q]; k *= 1 + Math.Min(3, (c0.X + c0.Y + c0.Z) / 3) * .5f; sum += c0 * k; w += k;
                    }
                var c = sum / w; var grey = new Vector3(Vector3.Dot(c, weigh));
                c = Vector3.Lerp(c, Vector3.Lerp(grey, c, .62f) * 1.08f + new Vector3(.045f, .047f, .04f), Step(.05f, 1, off[at]));
                c = Vector3.Lerp(new Vector3(Vector3.Dot(c, weigh)), c, 1.04f);
                pixels[at * 4] = Tone(c.X); pixels[at * 4 + 1] = Tone(c.Y); pixels[at * 4 + 2] = Tone(c.Z); pixels[at * 4 + 3] = 255;
            }
        });
        return SKImage.FromPixelCopy(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque), pixels);

        static byte Tone(float v)
        {
            v = MathF.Pow(Math.Max(0, v) * 1.32f, 1.17f) * .70f; v = v * (2.51f * v + .03f) / (v * (2.43f * v + .59f) + .14f);
            return (byte)(MathF.Pow(Math.Clamp(v, 0, 1), 1 / 2.2f) * 255 + .5f);
        }
    }
}
