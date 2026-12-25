using Pga2K25.HoleSim;
using SkiaSharp;

namespace Pga2K25.TeeView;

/// <summary>
/// A quick pencil drawing of what the tee camera sees: fairway, green, sand and water in light colour under pencil lines,
/// scribbled trees, and the flags. It is worked out from the ground, not from a picture: each pixel is the first ground
/// its sight line meets. Whatever the check finds hidden is drawn in red and dashed. Heights are stretched
/// (<see cref="MostStretch"/> times, less on a steep short hole) so a green 400 yds away can be read.
/// </summary>
public sealed class TeeViewPencil
{
    public const double MostStretch = 2;
    public const int Width = 2400, Height = 900;
    const double Farthest = 900, MinAngle = 34, MaxAngle = 60;
    const int Steps = 2600, MostTrees = 260;
    static readonly SKColor Paper = new(247, 243, 234), Graphite = new(52, 50, 52), Ink = new(45, 42, 42), Red = new(178, 52, 38), FlagRed = new(196, 58, 42), HiddenGreen = new(38, 96, 62);

    readonly TeeScene _s;
    readonly TeeViewResult _r;
    readonly Random _rng;
    readonly FramePoint _cam, _look, _right;
    readonly double _eye, _focal;
    double _horizon, _stretch = MostStretch;
    readonly float[] _depth = new float[Width * Height];   // yards along the look; infinity is sky
    readonly Seen[] _seen = new Seen[Width * Height];
    readonly ushort[] _piece = new ushort[Width * Height];
    readonly SKBitmap _ink = new(Width, Height, SKColorType.Gray8, SKAlphaType.Opaque);
    readonly float[] _wash = new float[Width * Height * 4];   // premultiplied

    /// <summary>The drawing as an image the caller owns.</summary>
    /// <param name="stretch">How many times its heights are stretched.</param>
    public static SKBitmap Draw(TeeViewResult result, out double stretch)
    {
        var p = new TeeViewPencil(result);
        try { var picture = p.Draw(); stretch = p._stretch; return picture; }
        finally { p._ink.Dispose(); }
    }

    TeeViewPencil(TeeViewResult r)
    {
        _r = r; _s = r.Scene;
        _rng = new Random(1000 + _s.Hole.Number);   // the same drawing every time
        (_cam, var toward) = _s.CameraFor(default);
        _eye = _s.HeightFt(_cam, TeeScene.Drawn) + _s.CameraFeet;

        // Look at the middle of what matters, wide enough to hold it all.
        double Bearing(FramePoint p) { var d = p - _cam; return Math.Atan2(d.Lat * toward.Along - d.Along * toward.Lat, d.Lat * toward.Lat + d.Along * toward.Along) * 180 / Math.PI; }
        var at = _s.Pins.Concat(_s.Letters).Select(t => Bearing(t.At)).Append(Bearing(_s.Hole.GreenFrame)).Append(_s.Hole.Par == 3 ? 0 : Bearing(_s.Hole.AimFrame)).ToList();
        double mid = (at.Min() + at.Max()) / 2 * Math.PI / 180, angle = Math.Clamp((at.Max() - at.Min()) * 1.35, MinAngle, MaxAngle);
        var right = new FramePoint(toward.Along, -toward.Lat);
        _look = toward * Math.Cos(mid) + right * Math.Sin(mid);
        _right = new FramePoint(_look.Along, -_look.Lat);
        _focal = Width / 2.0 / Math.Tan(angle / 2 * Math.PI / 180);
    }

    SKBitmap Draw()
    {
        // A green well above or below a near tee has to fit on the page with its flags.
        (double Top, double Bottom) Span()
        {
            var ends = _s.Pins.SelectMany(t => new[] { Project(t.At, TeeViewCheck.FlagFeet).Y, Project(t.At).Y }).Append(0).ToList();
            return (ends.Min(), ends.Max());
        }
        while (_stretch > 1 && Span() is var (top, bottom) && bottom - top > Height * 0.72) _stretch -= 0.5;
        var trees = Trees();
        March(trees);
        Ground();
        var greenBefore = new bool[_seen.Length];
        for (int i = 0; i < _seen.Length; i++) greenBefore[i] = _seen[i] == Seen.Green;
        var ground = (float[])_depth.Clone();
        foreach (var t in trees) Tree(t);
        foreach (var f in _r.Flags.Where(f => f.SeenIn(TeeScene.Drawn)).OrderByDescending(f => f.Yards)) Flag(f);
        var picture = Compose();
        using (var c = new SKCanvas(picture)) Labels(c, greenBefore, ground);
        return picture;
    }

    // ───────────────────────────── geometry ─────────────────────────────

    /// <summary>A spot on or over the ground: its pixel, and how far along the look it is (yds).</summary>
    (double X, double Y, double Depth) Project(FramePoint p, double aboveFt = 0)
    {
        var q = p - _cam;
        double d = q.Lat * _look.Lat + q.Along * _look.Along, x = q.Lat * _right.Lat + q.Along * _right.Along;
        return (Width / 2.0 + x / d * _focal, _horizon + Rise(_s.HeightFt(p, TeeScene.Drawn) + aboveFt, d), d);
    }

    double Rise(double ft, double depth) => -(ft - _eye) / 3 / depth * _focal * _stretch;

    void March(List<DrawnTree> trees)
    {
        var d = Enumerable.Range(0, Steps).Select(i => 1.2 * Math.Pow(Farthest / 1.2, i / (Steps - 1.0))).ToArray();
        var lines = new float[Width][];
        Parallel.For(0, Width, i =>
        {
            double x = (i - Width / 2 + 0.5) / _focal, top = double.MaxValue;
            var dir = _look + _right * x; var line = new float[Steps];
            for (int k = 0; k < Steps; k++) line[k] = (float)(top = Math.Min(top, Rise(_s.HeightFt(_cam + dir * d[k], TeeScene.Drawn), d[k])));
            lines[i] = line;
        });

        // Room over the highest ground, tree or flag; but never so much that a green below the tee drops off the page.
        double highest = lines.Min(l => l[^1]), lowest = 0;
        foreach (var t in trees) { var p = Project(t.At, t.Feet); if (p.Depth > 4 && p.X is > 0 and < Width) highest = Math.Min(highest, p.Y); }
        foreach (var t in _s.Pins) { highest = Math.Min(highest, Project(t.At, TeeViewCheck.FlagFeet).Y - 60); lowest = Math.Max(lowest, Project(t.At).Y); }
        foreach (var t in _s.Letters) lowest = Math.Max(lowest, Project(t.At).Y);
        _horizon = Math.Min(Math.Clamp(-highest + 90, Height * 0.24, Height * 0.56), Height - 60 - lowest);
        if (_s.Pins.Count > 0) _horizon = Math.Max(_horizon, 90 - _s.Pins.Min(t => Project(t.At, TeeViewCheck.FlagFeet).Y - _horizon));   // the flags always

        Parallel.For(0, Width, i =>
        {
            var line = lines[i]; int k = 0; double x = (i - Width / 2 + 0.5) / _focal;
            var dir = _look + _right * x;
            // Bottom row up: the first ground whose line of sight reaches as high as this pixel.
            for (int y = Height - 1; y >= 0; y--)
            {
                double want = y - _horizon; int at = y * Width + i;
                while (k < Steps && line[k] > want) k++;
                if (k >= Steps) { _depth[at] = float.PositiveInfinity; continue; }
                double depth = d[k];
                if (k > 0 && line[k - 1] - line[k] > 1e-6) depth = d[k - 1] + (d[k] - d[k - 1]) * Math.Clamp((line[k - 1] - want) / (line[k - 1] - line[k]), 0, 1);
                _depth[at] = (float)depth;
                var p = _cam + dir * depth;
                _seen[at] = _s.At(p) is var on && on == Seen.None && _s.IsSea(p) ? Seen.Water : on; _piece[at] = (ushort)_s.PieceAt(p);
            }
        });
    }

    // ───────────────────────────── pencil ─────────────────────────────

    double Uniform(double a, double b) => a + (b - a) * _rng.NextDouble();
    double Normal() => Math.Sqrt(-2 * Math.Log(1 - _rng.NextDouble())) * Math.Cos(2 * Math.PI * _rng.NextDouble());

    /// <summary>One pencil stroke through the points: it wavers, and its pressure comes and goes.</summary>
    void Stroke(SKCanvas c, IReadOnlyList<(double X, double Y)> pts, double width, double dark, double waver = 0.9, bool twice = false)
    {
        int n = pts.Count;
        if (n < 2) return;
        using var paint = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = (float)width, IsAntialias = true, StrokeCap = SKStrokeCap.Round, BlendMode = SKBlendMode.Lighten };
        for (int go = 0; go < (twice ? 2 : 1); go++)
        {
            var dx = Enumerable.Range(0, n).Select(_ => Normal()).ToArray(); var dy = Enumerable.Range(0, n).Select(_ => Normal()).ToArray();
            if (n > 9) { dx = Blur.Row(dx, 6).Select(v => v * 3).ToArray(); dy = Blur.Row(dy, 6).Select(v => v * 3).ToArray(); }
            double turns = Uniform(2, 9), start = Uniform(0, 6);
            int step = Math.Max(1, n / 160);
            for (int i = 0; i < n - 1; i += step)
            {
                int j = Math.Min(n - 1, i + step);
                double v = Math.Clamp(dark * (1 + 0.25 * Math.Sin(turns * i / Math.Max(1, n - 1) + start)), 0.05, 1) * (go == 1 ? 0.6 : 1);
                byte g = (byte)(255 * v); paint.Color = new SKColor(g, g, g);
                c.DrawLine((float)(pts[i].X + dx[i] * waver), (float)(pts[i].Y + dy[i] * waver), (float)(pts[j].X + dx[j] * waver), (float)(pts[j].Y + dy[j] * waver), paint);
            }
        }
    }

    /// <summary>Rows of short strokes at a slant, kept inside <paramref name="inside"/>.</summary>
    void Hatch(SKCanvas c, Func<int, int, bool> inside, SKRectI box, double gap, double degrees, double width, double dark, (double, double) length, (double, double) rest)
    {
        double slope = Math.Tan(degrees * Math.PI / 180), reach = Math.Abs(slope) * box.Width;
        for (double y0 = box.Top - reach; y0 < box.Bottom + reach; y0 += gap)
        {
            double y = y0 + Normal() * gap * 0.18, x = box.Left + Uniform(0, Math.Min(60, rest.Item2 + 5));
            while (x < box.Right)
            {
                double to = Math.Min(x + Uniform(length.Item1, length.Item2), box.Right - 1);
                var run = new List<(double, double)>();
                void End() { if (run.Count > 2) Stroke(c, run, width, dark, 0.4); run.Clear(); }
                for (double xx = x; xx < to; xx += 3)
                {
                    double yy = y + slope * (xx - box.Left);
                    if (yy >= box.Top && yy < box.Bottom && inside((int)xx, (int)yy)) run.Add((xx, yy)); else End();
                }
                End();
                x = to + Uniform(rest.Item1, rest.Item2) + 0.01;
            }
        }
    }

    /// <summary>Light colour pencil over part of the page.</summary>
    void Colour(Func<int, int, bool> inside, SKRectI box, SKColor colour, double strength)
    {
        if (box.Width <= 0 || box.Height <= 0) return;
        using var layer = new SKBitmap(box.Width, box.Height, SKColorType.Gray8, SKAlphaType.Opaque);
        using (var c = new SKCanvas(layer))
        {
            c.Clear(SKColors.Black); c.Translate(-box.Left, -box.Top);
            Hatch(c, inside, box, 5, -18, 3.4, 0.9, (120, 400), (2, 12));
        }
        var px = layer.GetPixelSpan(); int row = layer.RowBytes;
        for (int y = box.Top; y < box.Bottom; y++)
            for (int x = box.Left; x < box.Right; x++)
            {
                double v = Math.Max(px[(y - box.Top) * row + x - box.Left] / 255.0 * 0.9, inside(x, y) ? 0.35 : 0);
                if (v <= 0) continue;
                Lay((y * Width + x) * 4, colour, (float)(strength * v));
            }
    }

    void Lay(int i, SKColor c, float a)
    {
        _wash[i] = _wash[i] * (1 - a) + c.Red / 255f * a; _wash[i + 1] = _wash[i + 1] * (1 - a) + c.Green / 255f * a;
        _wash[i + 2] = _wash[i + 2] * (1 - a) + c.Blue / 255f * a; _wash[i + 3] = _wash[i + 3] * (1 - a) + a;
    }

    void Ground()
    {
        var page = new SKRectI(0, 0, Width, Height);
        Func<int, int, bool> Of(Seen kind) => (x, y) => _seen[y * Width + x] == kind;
        Colour(Of(Seen.Fairway), page, new SKColor(128, 176, 92), 0.55);
        Colour(Of(Seen.Green), page, new SKColor(52, 140, 84), 0.8);
        Colour(Of(Seen.Bunker), page, new SKColor(232, 200, 128), 0.75);
        Colour(Of(Seen.Water), page, new SKColor(92, 154, 196), 0.7);

        using var c = new SKCanvas(_ink);
        c.Clear(SKColors.Black);
        Hatch(c, Of(Seen.Fairway), page, 15, 0, 1.1, 0.22, (40, 160), (50, 190));
        Hatch(c, Of(Seen.Green), page, 4, -12, 1.1, 0.42, (20, 90), (3, 12));
        Hatch(c, Of(Seen.Water), page, 9, 0, 1.5, 0.55, (50, 220), (12, 70));
        for (int i = 0; i < _seen.Length; i++)   // dots of sand
            if (_seen[i] == Seen.Bunker && _rng.NextDouble() < 0.03) Stroke(c, [(i % Width, i / Width), (i % Width + 1.6, i / Width + 0.6)], 1.6, 0.75, 0);
        for (int k = 0; k < 9000; k++)   // tufts of rough, fewer and smaller with distance
        {
            int x = _rng.Next(8, Width - 8), y = _rng.Next(0, Height - 4); double d = _depth[y * Width + x];
            if (_seen[y * Width + x] != Seen.None || double.IsInfinity(d) || _rng.NextDouble() > Math.Min(1, Math.Pow(30 / d, 0.35)) * (d > 14 ? 0.75 : 0.35)) continue;
            double h = Math.Clamp(240 / Math.Pow(d, 0.75), 3, 26);
            for (int q = 0; q < 3; q++) Stroke(c, [(x + q * h * 0.28, y), (x + q * h * 0.28 + Normal() * h * 0.18, y - h * Uniform(0.6, 1.1))], 1.2, 0.33, 0.2);
        }
        Outline(c, Seen.Fairway, 2.8, 0.8, 26); Outline(c, Seen.Water, 2.4, 0.75, 26); Outline(c, Seen.Green, 3.4, 1, 12); Outline(c, Seen.Bunker, 3.6, 1, 10);
        Ridges(c);
    }

    void Outline(SKCanvas c, Seen kind, double width, double dark, int shortest)
    {
        foreach (var ring in Contour.Trace(Width, Height, (x, y) => _seen[y * Width + x] == kind))
        {
            if (ring.Count < shortest) continue;
            bool thin = ring.Max(p => p.Y) - ring.Min(p => p.Y) < 14;   // a sliver: a heavy line would fill it
            var x = Blur.Row(ring.Select(p => (double)p.X).ToArray(), 2.2, wrap: true); var y = Blur.Row(ring.Select(p => (double)p.Y).ToArray(), 1.2, wrap: true);
            var run = new List<(double, double)>();
            void End() { if (run.Count > 8) Stroke(c, run, thin ? Math.Min(width, 1.6) : width, dark, thin ? 0.3 : 0.9, !thin); run = []; }
            for (int i = 0; i <= ring.Count; i++)
            {
                int k = i % ring.Count;
                if (x[k] < 4 || x[k] > Width - 5 || y[k] > Height - 5) End(); else run.Add((x[k], y[k]));   // not along the page's edge
            }
            End();
        }
    }

    /// <summary>The skyline, and the brows where nearer ground stands in front of ground well beyond it.</summary>
    void Ridges(SKCanvas c)
    {
        var jump = new bool[Width * Height]; var wide = new bool[Width * Height];
        for (int y = 3; y < Height - 1; y++)
            for (int x = 0; x < Width; x++)
            {
                double far = _depth[y * Width + x], near = _depth[(y + 1) * Width + x];
                if (double.IsInfinity(far) || far - near <= 8 || far <= near * 1.1) continue;
                jump[y * Width + x] = true;
                for (int yy = y - 1; yy <= y + 1; yy++) for (int xx = Math.Max(0, x - 2); xx <= Math.Min(Width - 1, x + 2); xx++) wide[yy * Width + xx] = true;
            }
        var stack = new Stack<int>();
        for (int s = 0; s < wide.Length; s++)
        {
            if (!wide[s]) continue;
            var rows = new SortedDictionary<int, List<int>>(); var near = new List<double>();
            wide[s] = false; stack.Push(s);
            while (stack.Count > 0)
            {
                int i = stack.Pop(), x = i % Width, y = i / Width;
                if (jump[i]) { if (!rows.TryGetValue(x, out var at)) rows[x] = at = []; at.Add(y); near.Add(_depth[i + Width]); }
                for (int yy = Math.Max(0, y - 1); yy <= Math.Min(Height - 1, y + 1); yy++)
                    for (int xx = Math.Max(0, x - 1); xx <= Math.Min(Width - 1, x + 1); xx++)
                        if (wide[yy * Width + xx]) { wide[yy * Width + xx] = false; stack.Push(yy * Width + xx); }
            }
            if (rows.Count < 40) continue;
            near.Sort(); double d = near[near.Count / 2];
            var xs = rows.Keys.ToArray(); var ys = Blur.Row(rows.Values.Select(v => { v.Sort(); return (double)v[v.Count / 2]; }).ToArray(), 3);
            var run = new List<(double, double)>();
            void End() { if (run.Count > 40) Stroke(c, run, d < 80 ? 3.2 : 1.8, d < 60 ? 0.8 : 0.55, 0.9, d < 60); run = []; }
            for (int i = 0; i < xs.Length; i++)
            {
                if (i > 0 && (xs[i] - xs[i - 1] > 3 || Math.Abs(ys[i] - ys[i - 1]) > 4)) End();
                run.Add((xs[i], ys[i]));
            }
            End();
        }
        var sky = Blur.Row(Enumerable.Range(0, Width).Select(x => { int y = 0; while (y < Height - 1 && float.IsInfinity(_depth[y * Width + x])) y++; return (double)y; }).ToArray(), 4);
        Stroke(c, Enumerable.Range(0, Width / 3).Select(i => ((double)i * 3, sky[i * 3])).ToList(), 2.4, 0.75, 0.9, true);
    }

    // ───────────────────────────── trees and flags ─────────────────────────────

    sealed record DrawnTree(FramePoint At, double Feet, double WideYards, bool Conifer);

    /// <summary>
    /// The trees to draw, farthest first: the planted ones where they stand, and for each patch of trees on the sketch
    /// enough to fill it (a drawing shows a patch, not each tree).
    /// </summary>
    List<DrawnTree> Trees()
    {
        var all = _s.PlantedTrees.Select(t => new DrawnTree(t.At, t.TopFt, 2 * t.RadiusYards, t.Conifer)).ToList();
        foreach (var patch in _s.DrawnTrees)
        {
            var spots = new List<FramePoint>();
            double l0 = patch.Min(p => p.Lat), l1 = patch.Max(p => p.Lat), a0 = patch.Min(p => p.Along), a1 = patch.Max(p => p.Along);
            for (double a = a0 + 1; a < a1; a += 2) for (double l = l0 + 1; l < l1; l += 2) if (Within(patch, new FramePoint(l, a))) spots.Add(new FramePoint(l, a));
            if (spots.Count == 0) spots.Add(new FramePoint((l0 + l1) / 2, (a0 + a1) / 2));
            int n = Math.Clamp((int)Math.Round(spots.Count * 4 / 155.0), 1, 40);
            var chosen = new List<FramePoint>();
            // Spread out: each next tree is the spot farthest from the outline's middle or the trees so far.
            var mid = new FramePoint(spots.Average(p => p.Lat), spots.Average(p => p.Along));
            chosen.Add(n == 1 ? spots.MinBy(p => p.DistanceTo(mid)) : spots.MaxBy(p => p.DistanceTo(mid) - 0.5 * Edge(patch, p)));
            while (chosen.Count < n) chosen.Add(spots.MaxBy(p => Math.Min(chosen.Min(q => q.DistanceTo(p)), 2.5 * Edge(patch, p))));
            all.AddRange(chosen.Select(p => new DrawnTree(p, _s.TreeFeet * Uniform(0.94, 1.08), _s.TreeFeet * Uniform(0.44, 0.52), false)));
        }
        return all.Select(t => (t, Project(t.At))).Where(t => t.Item2.Depth > 6 && t.Item2.X is > -200 and < Width + 200)
            .OrderBy(t => t.Item2.Depth).Take(MostTrees).OrderByDescending(t => t.Item2.Depth).Select(t => t.t).ToList();
    }

    static double Edge(IReadOnlyList<FramePoint> ring, FramePoint p) => Polyline.Nearest([.. ring, ring[0]], p).Distance;

    static bool Within(IReadOnlyList<FramePoint> ring, FramePoint p)
    {
        bool inside = false;
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            if (ring[i].Along > p.Along != ring[j].Along > p.Along
                && p.Lat < (ring[j].Lat - ring[i].Lat) * (p.Along - ring[i].Along) / (ring[j].Along - ring[i].Along) + ring[i].Lat) inside = !inside;
        return inside;
    }

    void Tree(DrawnTree t)
    {
        var (x, y, d) = Project(t.At);
        double tall = t.Feet / 3 / d * _focal * _stretch, r = t.WideYards / 2 / d * _focal, top = y - tall;
        if (tall < 3 || r < 1) return;
        double cy = top + tall * 0.38, ry = tall * 0.4;
        var rim = new List<(double X, double Y)>();
        if (t.Conifer)
        {
            int tiers = Math.Clamp((int)(tall / 22), 3, 7);
            for (int side = 1; side >= -1; side -= 2)
                for (int k = 0; k <= tiers * 2; k++)
                {
                    int i = side == 1 ? k : tiers * 2 - k;
                    double f = i / (tiers * 2.0), reach = r * f * (i % 2 == 0 && i > 0 && i < tiers * 2 ? 0.72 : 1);
                    rim.Add((x + side * reach, top + tall * 0.85 * f));
                }
        }
        else
        {
            var wobble = Blur.Row(Enumerable.Range(0, 90).Select(_ => Normal() * 0.25).ToArray(), 4, wrap: true);
            int lobes = Math.Clamp((int)(r / 7), 5, 13); double turn = Uniform(0, 3);
            for (int i = 0; i < 90; i++)
            {
                double a = 2 * Math.PI * i / 90, rr = 0.96 + 0.1 * Math.Abs(Math.Sin(a * lobes / 2 + turn)) + wobble[i];
                rim.Add((x + r * rr * Math.Cos(a), cy + ry * rr * Math.Sin(a)));
            }
        }
        rim.Add(rim[0]);

        var box = SKRectI.Intersect(new SKRectI(0, 0, Width, Height), new SKRectI((int)(x - r * 1.4 - 6), (int)(top - ry * 0.3 - 6), (int)(x + r * 1.4 + 7), (int)(y + 8)));
        if (box.Width <= 0 || box.Height <= 0) return;
        using var crown = new SKBitmap(box.Width, box.Height, SKColorType.Gray8, SKAlphaType.Opaque);
        using (var c = new SKCanvas(crown))
        {
            c.Clear(SKColors.Black); c.Translate(-box.Left, -box.Top);
            using var b = new SKPathBuilder();
            b.AddPoly(rim.Select(p => new SKPoint((float)p.X, (float)p.Y)).ToArray(), true);
            using var path = b.Detach(); using var fill = new SKPaint { Color = SKColors.White, IsAntialias = false };
            c.DrawPath(path, fill);
        }
        var mask = new bool[box.Width * box.Height]; var clear = new bool[mask.Length];
        for (int yy = 0; yy < box.Height; yy++)
            for (int xx = 0; xx < box.Width; xx++)
            {
                clear[yy * box.Width + xx] = _depth[(yy + box.Top) * Width + xx + box.Left] > d * 0.985;
                mask[yy * box.Width + xx] = clear[yy * box.Width + xx] && crown.GetPixelSpan()[yy * crown.RowBytes + xx] > 127;
            }
        bool Crown(int px, int py) => px >= box.Left && py >= box.Top && px < box.Right && py < box.Bottom && mask[(py - box.Top) * box.Width + px - box.Left];

        using var lines = new SKBitmap(box.Width, box.Height, SKColorType.Gray8, SKAlphaType.Opaque);
        using (var c = new SKCanvas(lines))
        {
            c.Clear(SKColors.Black); c.Translate(-box.Left, -box.Top);
            double trunk = Math.Max(1.5, r * 0.09);
            foreach (double o in new[] { -trunk, trunk }) Stroke(c, [(x + o, y), (x + o * 0.8, t.Conifer ? top + tall * 0.85 : cy + ry * 0.8)], Math.Clamp(r * 0.05, 1.3, 3), 0.75, 0.4);
            Stroke(c, rim, r > 12 ? 2.4 : 1.3, 0.75, 0.6, r > 12);
            Hatch(c, (px, py) => Crown(px, py) && px > x - r * 0.15 && py > cy - ry * 0.6, box, Math.Max(4, r * 0.09), -38, 1.3, 0.45, (20, 70), (3, 12));
        }
        var ink = _ink.GetPixelSpan(); var line = lines.GetPixelSpan();
        for (int yy = 0; yy < box.Height; yy++)
            for (int xx = 0; xx < box.Width; xx++)
            {
                int k = yy * box.Width + xx, i = (yy + box.Top) * Width + xx + box.Left; byte v = line[yy * lines.RowBytes + xx];
                if (!clear[k]) continue;
                ref byte at = ref Unwritten(ink, (yy + box.Top) * _ink.RowBytes + xx + box.Left);
                at = mask[k] ? v : Math.Max(at, v);
                if (!mask[k]) continue;
                _wash.AsSpan(i * 4, 4).Clear(); _depth[i] = (float)d; _seen[i] = Seen.None; _piece[i] = 0;
            }
        Colour(Crown, box, t.Conifer ? new SKColor(70, 104, 78) : new SKColor(92, 122, 78), 0.5);
    }

    static ref byte Unwritten(ReadOnlySpan<byte> span, int i) =>
        ref System.Runtime.CompilerServices.Unsafe.Add(ref System.Runtime.InteropServices.MemoryMarshal.GetReference(span), i);

    (SKPoint Foot, SKPoint Top, SKPoint Tip, SKPoint Low) FlagShape(FramePoint at)
    {
        var (x, foot, _) = Project(at); double top = Project(at, TeeViewCheck.FlagFeet).Y, h = Math.Max(9, (foot - top) * 0.36), w = Math.Max(26, (foot - top) * 0.42);
        return (new((float)x, (float)foot), new((float)x, (float)top), new((float)(x + w), (float)(top + h / 2)), new((float)x, (float)(top + h)));
    }

    /// <summary>A flag that shows: its stick as far down as it can be seen, and the flag in red.</summary>
    void Flag(TargetView f)
    {
        var (foot, top, tip, low) = FlagShape(f.Target.At); double depth = Project(f.Target.At).Depth; int x = (int)top.X;
        if (x < 1 || x >= Width - 1) return;
        double end = top.Y + 2;
        while (end < foot.Y && end >= 0 && end < Height && _depth[(int)end * Width + x] > depth * 0.985) end++;
        using var b = new SKPathBuilder(); b.AddPoly([top, tip, low], true); using var path = b.Detach();
        for (int y = Math.Max(0, (int)top.Y); y <= Math.Min(Height - 1, (int)low.Y + 1); y++)
            for (int xx = x; xx <= Math.Min(Width - 1, (int)tip.X + 1); xx++)
                if (path.Contains(xx + 0.5f, y + 0.5f)) Lay((y * Width + xx) * 4, FlagRed, 0.95f);
        using var c = new SKCanvas(_ink);
        using (var clear = new SKPaint { Color = SKColors.Black }) c.DrawPath(path, clear);
        Stroke(c, [(top.X, top.Y), (top.X, end)], 2.6, 1, 0.15);
        Stroke(c, [(top.X, top.Y), (tip.X, tip.Y), (low.X, low.Y), (top.X, top.Y)], 2.2, 1, 0.2);
    }

    // ───────────────────────────── the page ─────────────────────────────

    static readonly Lazy<(float[] Fine, float[] Broad)> Grain = new(() =>
    {
        float[] Noise(int seed, double sigma, int shrink)
        {
            int w = Width / shrink, h = Height / shrink; var rng = new Random(seed); var v = new float[w * h];
            for (int i = 0; i < v.Length; i++) v[i] = (float)(Math.Sqrt(-2 * Math.Log(1 - rng.NextDouble())) * Math.Cos(2 * Math.PI * rng.NextDouble()));
            Blur.InPlace(v, w, h, sigma);
            float sd = (float)Math.Sqrt(v.Average(x => x * x));
            for (int i = 0; i < v.Length; i++) v[i] /= sd;
            return v;
        }
        return (Noise(1, 0.9, 1), Noise(2, 10, 4));
    });

    /// <summary>Pencil and colour on paper: the paper's tooth breaks both up.</summary>
    unsafe SKBitmap Compose()
    {
        var page = new SKBitmap(Width, Height, SKColorType.Rgba8888, SKAlphaType.Opaque);
        var (fine, broad) = Grain.Value;
        byte* px = (byte*)page.GetPixels(), ink = (byte*)_ink.GetPixels(); int row = page.RowBytes, inkRow = _ink.RowBytes;
        Parallel.For(0, Height, y =>
        {
            for (int x = 0; x < Width; x++)
            {
                int i = y * Width + x; float g = fine[i], shade = g * 0.006f + broad[y / 4 * (Width / 4) + x / 4] * 0.006f, a = _wash[i * 4 + 3];
                float cover = a * Math.Clamp(0.86f + 0.16f * g, 0.4f, 1), k = ink[y * inkRow + x] / 255f * Math.Clamp(0.8f + 0.22f * g, 0.25f, 1);
                for (int c = 0; c < 3; c++)
                {
                    float v = (c == 0 ? Paper.Red : c == 1 ? Paper.Green : Paper.Blue) / 255f + shade;
                    if (a > 0) v = v * (1 - cover) + Math.Min(1, _wash[i * 4 + c] / a) * cover;
                    v = v * (1 - k) + (c == 0 ? Graphite.Red : c == 1 ? Graphite.Green : Graphite.Blue) / 255f * k;
                    px[y * row + x * 4 + c] = (byte)Math.Clamp(v * 255, 0, 255);
                }
                px[y * row + x * 4 + 3] = 255;
            }
        });
        return page;
    }

    void Labels(SKCanvas c, bool[] green, float[] ground)
    {
        // The part of the green behind trees, dashed over them.
        foreach (var ring in Contour.Trace(Width, Height, (x, y) => green[y * Width + x]))
        {
            var run = new List<SKPoint>();
            void End() { if (run.Count > 10) Dashed(c, run, HiddenGreen, 3, 9, 8); run = []; }
            foreach (var p in ring)
            {
                int i = Math.Clamp(p.Y, 0, Height - 1) * Width + Math.Clamp(p.X, 0, Width - 1), up = Math.Max(0, i - Width);
                if (_depth[i] < ground[i] * 0.98f || _depth[up] < ground[up] * 0.98f) run.Add(new SKPoint(p.X, p.Y)); else End();
            }
            End();
        }

        var taken = new List<SKRect>();
        using var number = Lora.Font(30); using var letter = Lora.Font(40); using var note = Lora.Font(28, italic: true);
        SKRect Box(string s, float x, float y, SKFont f) { float w = f.MeasureText(s) + 12; return new SKRect(x - w / 2, y - f.Size * 0.78f, x + w / 2, y + 5); }
        void Say(string s, float x, float y, SKFont f, SKColor colour) => Lora.Halo(c, s, x, y, f, colour, Paper);

        foreach (var l in _r.Letters)
        {
            var (x, y, d) = Project(l.Target.At);
            if (d < 4) continue;
            bool seen = l.SeenIn(TeeScene.Drawn);
            using var dot = new SKPaint { Color = seen ? Ink : Red, IsAntialias = true, Style = seen ? SKPaintStyle.Fill : SKPaintStyle.Stroke, StrokeWidth = 3 };
            c.DrawCircle((float)x, (float)y, seen ? 6 : 7, dot);
            float lx = (float)x + 30, ly = (float)y + 14;
            taken.Add(Box(l.Target.Name, lx, ly, letter)); Say(l.Target.Name, lx, ly, letter, seen ? Ink : Red);
        }
        foreach (var f in _r.Flags.OrderBy(f => Project(f.Target.At).X))
        {
            var (foot, top, tip, low) = FlagShape(f.Target.At); bool seen = f.SeenIn(TeeScene.Drawn);
            if (!seen) Dashed(c, [foot, top, tip, low], Red, 3, 6, 5);
            float x = top.X + 9, y = top.Y - 12;
            for (int go = 0; go < 12 && taken.Any(t => t.IntersectsWith(Box(f.Target.Name, x, y, number))); go++) y -= 14;
            taken.Add(Box(f.Target.Name, x, y, number)); Say(f.Target.Name, x, y, number, seen ? Ink : Red);
            taken.Add(new SKRect(top.X - 4, top.Y, tip.X, foot.Y));
        }

        // Water is named on the water. Sand is named only where so thin a sliver shows that it wouldn't be made out.
        var show = new Dictionary<int, (int N, long X, long Y, int Top, int Bottom)>();
        for (int i = 0; i < _piece.Length; i++)
        {
            if (_piece[i] == 0 || _depth[i] < ground[i] * 0.98f) continue;   // none, or a tree in front
            int x = i % Width, y = i / Width;
            var v = show.GetValueOrDefault(_piece[i], (0, 0L, 0L, int.MaxValue, 0));
            show[_piece[i]] = (v.Item1 + 1, v.Item2 + x, v.Item3 + y, Math.Min(v.Item4, y), Math.Max(v.Item5, y));
        }
        foreach (var h in _s.Hazards.OrderByDescending(h => h.Yards))
        {
            if (!show.TryGetValue(h.Id, out var v) || v.N < 60) continue;
            float x = v.X / v.N, y = v.Y / v.N;
            if (h.Kind == Seen.Water)
            {
                if (v.N < 4000 || _piece[(int)y * Width + (int)x] != h.Id || taken.Any(t => t.IntersectsWith(Box("water", x, y, note)))) continue;
                taken.Add(Box("water", x, y, note)); Say("water", x, y + 9, note, new SKColor(70, 66, 60));
                continue;
            }
            if (v.Bottom - v.Top >= 14 || _r.Hazards.Any(z => z.Piece == h && z.Share.Verdict == Verdict.Hidden)) continue;   // plain to see, or counted as hidden
            string s = $"bunker, {h.Yards:0} yds"; float half = note.MeasureText(s) / 2 + 10;
            float lx = Math.Clamp(x + 60, half, Width - half), ly = y - 70;
            for (int go = 0; go < 9 && taken.Any(t => t.IntersectsWith(Box(s, lx, ly, note))); go++) { if (go % 3 == 2) lx = Math.Clamp(lx + 190, half, Width - half); else ly -= 44; }
            if (ly < 30) continue;
            using var pen = new SKPaint { Color = Lora.Gray, StrokeWidth = 2, IsAntialias = true };
            c.DrawLine(x, y - 4, x + (lx - x) * 0.85f, ly + 10, pen);
            taken.Add(Box(s, lx, ly, note)); Say(s, lx, ly, note, new SKColor(70, 66, 60));
        }
    }

    internal static void Dashed(SKCanvas c, IReadOnlyList<SKPoint> pts, SKColor colour, float width, float on, float off)
    {
        using var b = new SKPathBuilder(); b.MoveTo(pts[0]);
        for (int i = 1; i < pts.Count; i++) b.LineTo(pts[i]);
        using var path = b.Detach(); using var dash = SKPathEffect.CreateDash([on, off], 0);
        using var pen = new SKPaint { Color = colour, Style = SKPaintStyle.Stroke, StrokeWidth = width, IsAntialias = true, PathEffect = dash };
        c.DrawPath(path, pen);
    }
}

/// <summary>The outlines of a mask, walked along the edges of its pixels; holes come out as rings of their own.</summary>
static class Contour
{
    public static List<List<(int X, int Y)>> Trace(int w, int h, Func<int, int, bool> inside)
    {
        bool In(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && inside(x, y);
        var rings = new List<List<(int, int)>>();
        var done = new HashSet<int>();   // top edges walked already
        (int X, int Y)[] step = [(1, 0), (0, 1), (-1, 0), (0, -1)];
        for (int sy = 0; sy < h; sy++)
            for (int sx = 0; sx < w; sx++)
            {
                if (!In(sx, sy) || In(sx, sy - 1) || done.Contains(sy * w + sx)) continue;
                var ring = new List<(int, int)>();
                int x = sx, y = sy, d = 0;   // the corner, and the way on; the mask is on the right
                do
                {
                    if (d == 0) done.Add(y * w + x);
                    ring.Add((x, y));
                    x += step[d].X; y += step[d].Y;
                    // The two pixels ahead of the new corner.
                    var (left, right) = d switch
                    {
                        0 => (In(x, y - 1), In(x, y)), 1 => (In(x, y), In(x - 1, y)),
                        2 => (In(x - 1, y), In(x - 1, y - 1)), _ => (In(x - 1, y - 1), In(x, y - 1)),
                    };
                    if (!right) d = (d + 1) % 4; else if (left) d = (d + 3) % 4;
                } while (x != sx || y != sy || d != 0);
                rings.Add(ring);
            }
        return rings;
    }
}
