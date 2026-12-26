using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.HoleSim;
using Pga2K25.TerrainMap;
using SkiaSharp;

namespace Pga2K25.TeeView;

/// <summary>What the view shows on the ground, in the order it is painted (later covers earlier).</summary>
public enum Seen : byte { None, Water, Fairway, Bunker, Green }

/// <summary>The hole's drawing, as the view needs it: its shapes in world metres.</summary>
public sealed record SketchedHole(IReadOnlyList<SketchShape> Shapes)
{
    /// <summary>Hole <paramref name="hole"/>'s imported sketch with its fairways, or null when it has none with shapes.</summary>
    public static SketchedHole? Load(string sketchFolder, int hole)
    {
        var set = HoleSketches.Load(sketchFolder);
        var sheet = set.Sheets.FirstOrDefault(s => s.Hole == hole);
        var lines = sheet is { Lines.Length: > 0 } ? HoleSketches.LoadLines(Path.Combine(sketchFolder, sheet.Lines)) : null;
        return Of(hole, lines, set.Fairways);
    }

    public static SketchedHole? Of(int hole, SketchLines? lines, IReadOnlyList<SketchShape> fairways)
    {
        if (lines is null) return null;
        var shapes = lines.Shapes.Concat(fairways.Where(f => f.Kind == SketchKinds.Fairway && f.Holes?.Contains(hole) == true))
            .Where(s => s.Kind is not (SketchKinds.Dot or SketchKinds.Other) && s.Xz.Length >= 6).ToList();
        return shapes.Count == 0 ? null : new SketchedHole(shapes);
    }
}

/// <summary>A target on the ground: a pin or a key position, with its name.</summary>
public sealed record TeeTarget(string Name, FramePoint At);

/// <summary>A connected piece of sand or water by the hole.</summary>
/// <param name="From">Yards from the marker to its nearest part.</param>
/// <param name="Yards">Yards from the marker to its middle.</param>
public sealed record HazardPiece(int Id, Seen Kind, FramePoint Middle, double From, double Yards, int SquareYards);

/// <summary>
/// One hole as the tee camera meets it, in the hole's frame (yards; heights in feet from the green's centre): the ground
/// in two readings, the surfaces, the trees, the pins and the key positions. A sketched hole's drawing stands in for what
/// is built, kind by kind: where the sketch has greens its greens are used, and where it has none the course's are.
/// </summary>
public sealed class TeeScene
{
    /// <summary>Surface cells a yard.</summary>
    public const int Fine = 4;
    /// <summary>Readings of the ground: the replay as it is, and smoothed 4 m. Neither is checked against the game, so a result is given across both.</summary>
    public const int Readings = 2;
    /// <summary>The reading the drawing shows.</summary>
    public const int Drawn = 1;
    const double SmoothMetres = 4, HazardReachYards = 55;
    const int MinHazardSquareYards = 12;

    public HoleModel Hole { get; }
    public bool FromSketch { get; }
    /// <summary>What to call the tee, or null on a hole with one.</summary>
    public string? TeeText { get; init; }
    public IReadOnlyList<TeeTarget> Pins { get; }
    /// <summary>The pins were placed by hand (false: the course file's own).</summary>
    public bool PinsPlaced { get; }
    public IReadOnlyList<TeeTarget> Letters { get; }
    public IReadOnlyList<HazardPiece> Hazards { get; }
    public IReadOnlyList<IReadOnlyList<FramePoint>> DrawnTrees { get; }
    public IReadOnlyList<SimTree> PlantedTrees { get; }
    /// <summary>The drawn tee the marker stands on, or null.</summary>
    public IReadOnlyList<FramePoint>? DrawnTee { get; }
    public double TreeFeet { get; }
    public double CameraFeet { get; }
    public double BackYards { get; }

    public int LatMin { get; }
    public int AlongMin { get; }
    /// <summary>The surfaces' size in cells, <see cref="Fine"/> a yard.</summary>
    public int Width { get; }
    public int Height { get; }
    readonly byte[] _cells;
    readonly ushort[] _pieces;
    readonly float[] _treeTops;   // feet above the ground, 0 for none
    readonly float[][] _near;
    readonly float[] _wide;
    readonly int _nl, _na, _wl, _wa, _wideLat, _wideAlong;
    const int WideCell = 3, WideSide = 450, WideBehind = 60, WideBeyond = 500;

    readonly double _seaFt;

    /// <param name="water">The course's traced ponds and creeks when already known; traced here otherwise.</param>
    public TeeScene(CourseModel course, HoleModel hole, SketchedHole? sketch, TeeViewFile settings, WaterMap? water = null)
    {
        Hole = hole;
        var frame = hole.Frame;
        FromSketch = sketch is not null;
        TreeFeet = settings.TreeFeet; CameraFeet = settings.CameraFeet; BackYards = settings.BackFeet / 3;

        var marks = settings.On(hole.Number);
        var placed = marks.Where(m => m.IsPin).Select(m => new TeeTarget(m.Name, frame.ToFrame(m.At))).ToList();
        PinsPlaced = placed.Count > 0;
        Pins = PinsPlaced ? placed : hole.Pins.Select(p => new TeeTarget(p.Number.ToString(), p.Frame)).ToList();
        Letters = marks.Where(m => !m.IsPin).Select(m => new TeeTarget(m.Name, frame.ToFrame(m.At))).ToList();

        // ── surfaces ──
        var g = hole.Grid;
        LatMin = g.LatMin; AlongMin = g.AlongMin;
        Width = g.Width * Fine; Height = g.Height * Fine;
        _cells = new byte[Width * Height];
        foreach (var (kind, ground, drawn) in new[]
        {
            (Seen.Water, Ground.Water, SketchKinds.Water), (Seen.Fairway, Ground.Fairway, SketchKinds.Fairway),
            (Seen.Bunker, Ground.Bunker, SketchKinds.Bunker), (Seen.Green, Ground.Green, SketchKinds.Green),
        })
        {
            var shapes = sketch?.Shapes.Where(s => s.Kind == drawn).ToList() ?? [];
            // A pond in the course is there whatever is drawn; the other kinds are the sketch's where it has them.
            if (shapes.Count == 0 || kind == Seen.Water) PaintBuilt(g, ground, kind);
            if (shapes.Count > 0) PaintDrawn(shapes, kind);
        }

        // ── trees ──
        DrawnTrees = sketch?.Shapes.Where(s => s.Kind == SketchKinds.Tree).Select(s => (IReadOnlyList<FramePoint>)s.Points().Select(frame.ToFrame).ToList()).ToList() ?? [];
        PlantedTrees = hole.Trees?.Trees ?? [];
        _treeTops = new float[Width * Height];
        foreach (var t in PlantedTrees) Disc(t.At, t.RadiusYards, (float)t.TopFt);
        if (DrawnTrees.Count > 0)
        {
            var mask = Mask(c => { foreach (var t in DrawnTrees) using (var p = PathOf([t])) c.DrawPath(p.Path, p.Paint); });
            for (int i = 0; i < mask.Length; i++) if (mask[i]) _treeTops[i] = Math.Max(_treeTops[i], (float)TreeFeet);
        }

        DrawnTee = sketch?.Shapes.Where(s => s.Kind == SketchKinds.Tee && s.Contains(frame.Origin)).OrderBy(s => s.SquareYards)
            .Select(s => (IReadOnlyList<FramePoint>)s.Points().Select(frame.ToFrame).ToList()).FirstOrDefault();

        (_pieces, Hazards) = FindHazards();

        // ── ground ──
        var raw = ReplayTerrain.BuildField(course, hole);
        ITerrainModel[] models = [ReplayTerrain.FromField(hole, raw), ReplayTerrain.Smoothed(hole, raw, SmoothMetres)];
        _nl = g.Width + 1; _na = g.Height + 1;
        double zero = raw.Sample(hole.Green);
        water ??= HoleModelBuilder.TraceWater(course);
        _seaFt = (TerrainReplay.DetectSeaLevel(course) - zero) / HoleFrame.Foot;
        // Over water the eye meets the water, not the bed under it.
        double Top(Vec2 w, double ground) => Math.Max(Math.Max(ground, _seaFt), water?.BodyAt(w) is >= 0 and var body ? (water.Bodies[body].Level - zero) / HoleFrame.Foot : double.MinValue);
        _near = models.Select(m => Grid(_nl, _na, (l, a) => { var p = new FramePoint(LatMin + l, AlongMin + a); return Top(frame.ToWorld(p), m.HeightFt(p)); })).ToArray();
        _wideLat = -WideSide; _wideAlong = -WideBehind;
        _wl = 2 * WideSide / WideCell + 1; _wa = ((int)hole.GreenFrame.Along + WideBehind + WideBeyond) / WideCell + 1;
        double lo = -WideSide, hi = WideSide, a0 = -WideBehind, a1 = hole.GreenFrame.Along + WideBeyond;
        Vec2[] corners = [frame.ToWorld(new(lo, a0)), frame.ToWorld(new(hi, a0)), frame.ToWorld(new(lo, a1)), frame.ToWorld(new(hi, a1))];
        var wide = TerrainReplay.Build(course, new Vec2(corners.Min(c => c.X), corners.Min(c => c.Z)), new Vec2(corners.Max(c => c.X), corners.Max(c => c.Z)),
            new TerrainModelOptions { CellMetres = 3 });
        _wide = Grid(_wl, _wa, (l, a) => { var w = frame.ToWorld(new FramePoint(_wideLat + l * WideCell, _wideAlong + a * WideCell)); return Top(w, (wide.Sample(w) - zero) / HoleFrame.Foot); });
    }

    static float[] Grid(int w, int h, Func<int, int, double> at)
    {
        var v = new float[w * h];
        Parallel.For(0, h, y => { for (int x = 0; x < w; x++) v[y * w + x] = (float)at(x, y); });
        return v;
    }

    static double Sample(float[] v, int w, int h, double x, double y)
    {
        x = Math.Clamp(x, 0, w - 1.001); y = Math.Clamp(y, 0, h - 1.001);
        int x0 = (int)x, y0 = (int)y; double tx = x - x0, ty = y - y0; int k = y0 * w + x0;
        return (v[k] * (1 - tx) + v[k + 1] * tx) * (1 - ty) + (v[k + w] * (1 - tx) + v[k + w + 1] * tx) * ty;
    }

    /// <summary>The sea lies here: the ground is under its level.</summary>
    public bool IsSea(FramePoint p) => HeightFt(p, Drawn) <= _seaFt + 0.02;

    /// <summary>Height of the ground, or of the water over it (ft from the green's centre). Off the hole's own grid it comes from a coarser replay, eased in over the last 15 yds.</summary>
    public double HeightFt(FramePoint p, int reading)
    {
        double side = Math.Min(p.Lat - LatMin, LatMin + _nl - 1 - p.Lat), ends = Math.Min((p.Along - AlongMin) * 3, AlongMin + _na - 1 - p.Along);
        double t = Math.Clamp(Math.Min(side, ends) / 15, 0, 1);
        double near = t > 0 ? Sample(_near[reading], _nl, _na, p.Lat - LatMin, p.Along - AlongMin) : 0;
        if (t >= 1) return near;
        double wide = Sample(_wide, _wl, _wa, (p.Lat - _wideLat) / WideCell, (p.Along - _wideAlong) / WideCell);
        return near * t + wide * (1 - t);
    }

    int CellAt(FramePoint p)
    {
        int x = (int)Math.Floor((p.Lat - LatMin) * Fine), y = (int)Math.Floor((p.Along - AlongMin) * Fine);
        return x < 0 || y < 0 || x >= Width || y >= Height ? -1 : y * Width + x;
    }

    public Seen At(FramePoint p) => CellAt(p) is >= 0 and var i ? (Seen)_cells[i] : Seen.None;
    /// <summary>The hazard at a point: its <see cref="HazardPiece.Id"/>, or 0.</summary>
    public int PieceAt(FramePoint p) => CellAt(p) is >= 0 and var i ? _pieces[i] : 0;
    /// <summary>How tall the trees over a point stand, in feet (0: none).</summary>
    public double TreeTopFt(FramePoint p) => CellAt(p) is >= 0 and var i ? _treeTops[i] : 0;
    public FramePoint Centre(int cell) => new(LatMin + (cell % Width + 0.5) / Fine, AlongMin + (cell / Width + 0.5) / Fine);
    public Seen this[int cell] => (Seen)_cells[cell];
    public int PieceOf(int cell) => _pieces[cell];

    /// <summary>Where the camera stands with the marker at <paramref name="marker"/>: behind it, looking at the aim marker (the green on a par 3).</summary>
    public (FramePoint At, FramePoint Toward) CameraFor(FramePoint marker)
    {
        var aim = Hole.Par == 3 ? Hole.GreenFrame : Hole.AimFrame;
        var d = aim - marker;
        var u = d.Length < 1 ? new FramePoint(0, 1) : d * (1 / d.Length);
        return (marker - u * BackYards, u);
    }

    // ───────────────────────────── painting ─────────────────────────────

    sealed class Shape(SKPath path) : IDisposable
    {
        public SKPath Path { get; } = path;
        public SKPaint Paint { get; } = new() { Color = SKColors.White, IsAntialias = false, Style = SKPaintStyle.Fill };
        public void Dispose() { Path.Dispose(); Paint.Dispose(); }
    }

    Shape PathOf(IEnumerable<IReadOnlyList<FramePoint>> rings)
    {
        using var b = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
        foreach (var ring in rings)
            b.AddPoly(ring.Select(p => new SKPoint((float)((p.Lat - LatMin) * Fine), (float)((p.Along - AlongMin) * Fine))).ToArray(), true);
        return new Shape(b.Detach());
    }

    bool[] Mask(Action<SKCanvas> draw)
    {
        using var bmp = new SKBitmap(Width, Height, SKColorType.Gray8, SKAlphaType.Opaque);
        using (var canvas = new SKCanvas(bmp)) { canvas.Clear(SKColors.Black); draw(canvas); }
        var px = bmp.GetPixelSpan(); int row = bmp.RowBytes;
        var mask = new bool[Width * Height];
        for (int y = 0; y < Height; y++) for (int x = 0; x < Width; x++) mask[y * Width + x] = px[y * row + x] > 127;
        return mask;
    }

    void Paint(bool[] mask, Seen kind)
    {
        for (int i = 0; i < mask.Length; i++) if (mask[i]) _cells[i] = (byte)kind;
    }

    void PaintDrawn(List<SketchShape> shapes, Seen kind) => Paint(Mask(c =>
    {
        foreach (var s in shapes)
        {
            var rings = new[] { s.Xz }.Concat(s.Islands ?? []).Select(xz =>
                (IReadOnlyList<FramePoint>)Enumerable.Range(0, xz.Length / 2).Select(i => Hole.Frame.ToFrame(new Vec2(xz[2 * i], xz[2 * i + 1]))).ToList());
            using var p = PathOf(rings);
            c.DrawPath(p.Path, p.Paint);
        }
    }), kind);

    /// <summary>One of the course's own surfaces, its 1-yard steps rounded off.</summary>
    void PaintBuilt(SurfaceGrid g, Ground ground, Seen kind)
    {
        var v = new float[Width * Height];
        bool any = false;
        for (int y = 0; y < g.Height; y++)
            for (int x = 0; x < g.Width; x++)
            {
                if (g[x, y] != ground) continue;
                any = true;
                for (int yy = 0; yy < Fine; yy++) for (int xx = 0; xx < Fine; xx++) v[(y * Fine + yy) * Width + x * Fine + xx] = 1;
            }
        if (!any) return;
        Blur.InPlace(v, Width, Height, kind switch { Seen.Water => 6, Seen.Fairway => 5, _ => 3 });
        for (int i = 0; i < v.Length; i++) if (v[i] > 0.5f) _cells[i] = (byte)kind;
    }

    void Disc(FramePoint at, double radius, float top)
    {
        int x0 = Math.Max(0, (int)((at.Lat - radius - LatMin) * Fine)), x1 = Math.Min(Width - 1, (int)((at.Lat + radius - LatMin) * Fine));
        int y0 = Math.Max(0, (int)((at.Along - radius - AlongMin) * Fine)), y1 = Math.Min(Height - 1, (int)((at.Along + radius - AlongMin) * Fine));
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
                if (Centre(y * Width + x).DistanceTo(at) <= radius) _treeTops[y * Width + x] = Math.Max(_treeTops[y * Width + x], top);
    }

    /// <summary>The bunkers and water beside the line of play, each connected piece on its own.</summary>
    (ushort[], List<HazardPiece>) FindHazards()
    {
        var ids = new ushort[_cells.Length];
        var found = new List<HazardPiece>();
        var stack = new Stack<int>(); var piece = new List<int>();
        var looked = new bool[_cells.Length];
        for (int start = 0; start < _cells.Length; start++)
        {
            var kind = (Seen)_cells[start];
            if (looked[start] || kind is not (Seen.Bunker or Seen.Water)) continue;
            piece.Clear(); looked[start] = true; stack.Push(start);
            double sl = 0, sa = 0, from = double.MaxValue; bool near = false;
            while (stack.Count > 0)
            {
                int i = stack.Pop(), x = i % Width, y = i / Width;
                piece.Add(i);
                var c = Centre(i); sl += c.Lat; sa += c.Along; from = Math.Min(from, c.Length);
                if (!near && (x & 3) == 0 && (y & 3) == 0) near = Polyline.Nearest(Hole.Route, c).Distance <= HazardReachYards;
                void Try(int j) { if (!looked[j] && _cells[j] == (byte)kind) { looked[j] = true; stack.Push(j); } }
                if (x > 0) Try(i - 1); if (x < Width - 1) Try(i + 1); if (y > 0) Try(i - Width); if (y < Height - 1) Try(i + Width);
            }
            int area = piece.Count / (Fine * Fine);
            var mid = new FramePoint(sl / piece.Count, sa / piece.Count);
            if (!near || area < MinHazardSquareYards || mid.Along < 0 || found.Count >= ushort.MaxValue - 1) continue;
            foreach (int i in piece) ids[i] = (ushort)(found.Count + 1);
            found.Add(new HazardPiece(found.Count + 1, kind, mid, from, mid.Length, area));
        }
        return (ids, found);
    }
}

/// <summary>Gaussian blurs.</summary>
static class Blur
{
    static float[] Kernel(double sigma)
    {
        int r = (int)Math.Ceiling(sigma * 3);
        var k = Enumerable.Range(-r, 2 * r + 1).Select(i => (float)Math.Exp(-i * i / (2 * sigma * sigma))).ToArray();
        float sum = k.Sum();
        return k.Select(v => v / sum).ToArray();
    }

    /// <summary>A raster, its edge cells carried on outside it.</summary>
    public static void InPlace(float[] v, int w, int h, double sigma)
    {
        var k = Kernel(sigma); int r = k.Length / 2;
        var t = new float[v.Length];
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                float s = 0;
                for (int i = -r; i <= r; i++) s += k[i + r] * v[y * w + Math.Clamp(x + i, 0, w - 1)];
                t[y * w + x] = s;
            }
        });
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                float s = 0;
                for (int i = -r; i <= r; i++) s += k[i + r] * t[Math.Clamp(y + i, 0, h - 1) * w + x];
                v[y * w + x] = s;
            }
        });
    }

    /// <summary>A row of values; <paramref name="wrap"/> for a closed ring.</summary>
    public static double[] Row(IReadOnlyList<double> v, double sigma, bool wrap = false)
    {
        var k = Kernel(sigma); int r = k.Length / 2, n = v.Count;
        var o = new double[n];
        for (int x = 0; x < n; x++)
            for (int i = -r; i <= r; i++) o[x] += k[i + r] * v[wrap ? ((x + i) % n + n) % n : Math.Clamp(x + i, 0, n - 1)];
        return o;
    }
}
