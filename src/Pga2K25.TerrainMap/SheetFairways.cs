using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.TerrainMap;

/// <summary>
/// The fairways drawn on each hole's own sheet, all their pieces, and the ground they take in round greens and up to the
/// lines drawn round them. A piece is ground the ink closes in along the hole's play: first as drawn, then with loose ends
/// led on to one another across ever wider gaps, and with ever larger balls rolled about inside for the gaps left.
/// </summary>
sealed class SheetFairways
{
    const double YardsPerMetre = TerrainSurvey.YardsPerMetre;
    /// <summary>Metres a cell, and the square yards in one.</summary>
    const double Cell = 0.5, CellYards = Cell * Cell * YardsPerMetre * YardsPerMetre;
    /// <summary>Gaps between loose ends joined (metres), and the balls' radii.</summary>
    static readonly double[] Gaps = [0, 8, 16, 28], Balls = [0.6, 1.5, 2.5, 4, 6, 8];
    /// <summary>A line shorter than this is a letter, a tick or an arrow, not an edge; finer work on the green detail (metres).</summary>
    const double Edge = 9, FineEdge = 6;
    /// <summary>Smallest and largest piece (square yards), and the size from which one off the line of play counts.</summary>
    const double Smallest = 150, Largest = 30000, OffPlay = 1500;
    /// <summary>What stands on its own and is smaller than this is a leftover between lines (square yards).</summary>
    const double Sliver = 100;
    /// <summary>All but a twentieth of a piece is within this of the play (yards).</summary>
    const double FurthestYards = 55;
    /// <summary>How much of its edge must be ink for a piece to stand for the smaller ones found inside it.</summary>
    const double WellDrawn = 0.75;
    /// <summary>A shape read as trees this large (square yards) may be a fairway drawn with a wavy edge.</summary>
    public const double LargeTrees = 650;

    readonly IReadOnlyDictionary<int, SketchLines> _sheets;
    readonly IReadOnlyDictionary<int, IReadOnlyList<Vec2>> _play;
    readonly double _x0, _z0;
    readonly Area _all;

    public SheetFairways(IReadOnlyDictionary<int, SketchLines> sheets, IReadOnlyDictionary<int, IReadOnlyList<Vec2>> play)
    {
        _sheets = sheets.Where(s => s.Value.Shapes.Count > 0 && play.ContainsKey(s.Key)).ToDictionary(s => s.Key, s => s.Value);
        _play = play;
        var every = _sheets.SelectMany(s => s.Value.Lines.SelectMany(l => OutOfBounds.Points(l.Xz)).Concat(play[s.Key])).DefaultIfEmpty().ToList();
        _x0 = every.Min(p => p.X) - 60;
        _z0 = every.Min(p => p.Z) - 60;
        _all = Over(every, 20);
    }

    // ───────────────────────────── the raster ─────────────────────────────

    /// <summary>A rectangle of the ground's raster; masks over it are arrays of its size.</summary>
    readonly record struct Area(int X, int Z, int W, int H)
    {
        public bool[] Mask() => new bool[W * H];
        public bool AtRim(int i) => i % W == 0 || i % W == W - 1 || i / W == 0 || i / W == H - 1;
    }

    /// <summary>A piece of ground, and the holes it serves.</summary>
    sealed record Piece(Area In, bool[] Mask, HashSet<int> Holes)
    {
        public double Yards { get; } = Mask.Count(m => m) * CellYards;
    }

    Area Over(IEnumerable<Vec2> points, double margin)
    {
        double x0 = double.MaxValue, z0 = x0, x1 = double.MinValue, z1 = x1;
        foreach (var p in points) { x0 = Math.Min(x0, p.X); x1 = Math.Max(x1, p.X); z0 = Math.Min(z0, p.Z); z1 = Math.Max(z1, p.Z); }
        int left = (int)Math.Floor((x0 - margin - _x0) / Cell), top = (int)Math.Floor((z0 - margin - _z0) / Cell);
        return new Area(left, top, (int)Math.Ceiling((x1 + margin - _x0) / Cell) - left + 1, (int)Math.Ceiling((z1 + margin - _z0) / Cell) - top + 1);
    }

    SKPointI At(Area a, Vec2 p) => new((int)Math.Round((p.X - _x0) / Cell) - a.X, (int)Math.Round((p.Z - _z0) / Cell) - a.Z);

    void Draw(bool[] m, Area a, IReadOnlyList<Vec2> line, bool round = false)
    {
        for (int i = 1; i < line.Count; i++) PenSheet.Stroke(m, a.W, a.H, At(a, line[i - 1]), At(a, line[i]), 0);
        if (round) PenSheet.Stroke(m, a.W, a.H, At(a, line[^1]), At(a, line[0]), 0);
    }

    /// <summary>Marks the inside of an outline.</summary>
    void Paint(bool[] m, Area a, double[] xz, bool value = true)
    {
        var p = OutOfBounds.Points(xz).Select(q => (X: (q.X - _x0) / Cell - a.X, Z: (q.Z - _z0) / Cell - a.Z)).ToList();
        if (p.Count < 3) return;
        var cuts = new List<double>();
        for (int z = Math.Max(0, (int)Math.Ceiling(p.Min(q => q.Z))); z <= Math.Min(a.H - 1, (int)p.Max(q => q.Z)); z++)
        {
            cuts.Clear();
            for (int i = 0, j = p.Count - 1; i < p.Count; j = i++)
                if (p[i].Z > z != p[j].Z > z) cuts.Add((p[j].X - p[i].X) * (z - p[i].Z) / (p[j].Z - p[i].Z) + p[i].X);
            cuts.Sort();
            for (int c = 0; c + 1 < cuts.Count; c += 2)
                for (int x = Math.Max(0, (int)Math.Ceiling(cuts[c])); x <= Math.Min(a.W - 1, (int)Math.Floor(cuts[c + 1])); x++) m[z * a.W + x] = value;
        }
    }

    /// <summary>A patch grown back out by the ball that found it, and filled: a piece in an area of its own.</summary>
    static (Area In, bool[] Mask) Grown(List<int> patch, Area a, double by, bool fill)
    {
        int m = (int)Math.Ceiling(by / Cell) + 3;
        int x0 = patch.Min(i => i % a.W) - m, x1 = patch.Max(i => i % a.W) + m, z0 = patch.Min(i => i / a.W) - m, z1 = patch.Max(i => i / a.W) + m;
        var on = new Area(a.X + x0, a.Z + z0, x1 - x0 + 1, z1 - z0 + 1);
        var core = on.Mask();
        foreach (int i in patch) core[(i / a.W - z0) * on.W + i % a.W - x0] = true;
        var away = SketchFairways.Clearance(core, on.W, on.H);
        var full = on.Mask();
        for (int i = 0; i < full.Length; i++) full[i] = away[i] * Cell <= by + 0.3;
        return (on, fill ? PenSheet.Fill(full, on.W, on.H) : full);
    }

    /// <summary>A mask read over another area; outside its own it is false.</summary>
    static bool[] Read(bool[] m, Area from, Area to)
    {
        var read = to.Mask();
        for (int z = 0; z < to.H; z++)
        for (int x = 0; x < to.W; x++)
        {
            int fx = x + to.X - from.X, fz = z + to.Z - from.Z;
            if (fx >= 0 && fz >= 0 && fx < from.W && fz < from.H) read[z * to.W + x] = m[fz * from.W + fx];
        }
        return read;
    }

    static double Widest(bool[] m, Area a)
    {
        var not = new bool[m.Length];
        for (int i = 0; i < m.Length; i++) not[i] = !m[i];
        return 2 * SketchFairways.Clearance(not, a.W, a.H).Where((_, i) => m[i]).DefaultIfEmpty(0).Max() * Cell * YardsPerMetre;
    }

    static double Share(bool[] of, bool[] on) { int all = 0, n = 0; for (int i = 0; i < of.Length; i++) if (of[i]) { all++; if (on[i]) n++; } return all == 0 ? 0 : (double)n / all; }
    static int Count(bool[] a, bool[] b) { int n = 0; for (int i = 0; i < a.Length; i++) if (a[i] && b[i]) n++; return n; }
    static bool[] But(bool[] m, bool[] not) { var r = new bool[m.Length]; for (int i = 0; i < r.Length; i++) r[i] = m[i] && !not[i]; return r; }

    /// <summary>The mask's own outermost cells.</summary>
    static bool[] Rim(bool[] m, Area a)
    {
        var rim = a.Mask();
        for (int i = 0; i < m.Length; i++) rim[i] = m[i] && (a.AtRim(i) || !m[i - 1] || !m[i + 1] || !m[i - a.W] || !m[i + a.W]);
        return rim;
    }

    // ───────────────────────────── one sheet ─────────────────────────────

    static bool IsOther(SketchShape s) => s.Kind is SketchKinds.Green or SketchKinds.Bunker or SketchKinds.Tee or SketchKinds.Water
        || s.Kind == SketchKinds.Tree && (s.Picked || s.SquareYards < LargeTrees);

    /// <summary>A sheet's ink that can be an edge, and the ground its other shapes take up.</summary>
    sealed class Drawing
    {
        public Area In;
        public bool[] Ink = [], Near = [], Other = [];
        public List<(Vec2 At, Vec2 Way)> Ends = [];
        readonly Dictionary<double, (bool[] Walls, float[] Clear)> _joined = [];

        /// <summary>The ink with loose ends led on to one another, nearest and straightest first, across gaps up to this (metres).</summary>
        public (bool[] Walls, float[] Clear) Joined(double gap, Func<Vec2, SKPointI> at)
        {
            if (_joined.TryGetValue(gap, out var made)) return made;
            var walls = (bool[])Ink.Clone();
            var pairs = new List<(double Cost, int A, int B)>();
            for (int a = 0; a < Ends.Count && gap > 0; a++)
            for (int b = 0; b < a; b++)
            {
                var across = Ends[b].At - Ends[a].At;
                double far = across.Length;
                if (far <= 0.1 || far >= gap) continue;
                double straight = Math.Min(Dot(Ends[a].Way, across), -Dot(Ends[b].Way, across)) / far;
                if (straight > (far < 6 ? -0.2 : 0.3)) pairs.Add((far * (2 - straight), a, b));
            }
            var used = new HashSet<int>();
            foreach (var (_, a, b) in pairs.OrderBy(p => p.Cost))
            {
                if (used.Contains(a) || used.Contains(b)) continue;
                used.Add(a); used.Add(b);
                PenSheet.Stroke(walls, In.W, In.H, at(Ends[a].At), at(Ends[b].At), 0);
            }
            return _joined[gap] = (walls, SketchFairways.Clearance(walls, In.W, In.H));
        }

        static double Dot(Vec2 a, Vec2 b) => a.X * b.X + a.Z * b.Z;
    }

    Drawing Read(SketchLines sheet, IReadOnlyList<Vec2> play, bool boundaries)
    {
        var walls = sheet.Lines.Where(l => !l.Construction && (boundaries || !l.Boundary)).Select(l => (Line: OutOfBounds.Points(l.Xz), l.Fine))
            .Where(l => l.Line.Count > 1 && OutOfBounds.Length(l.Line) > (l.Fine ? FineEdge : Edge)).Select(l => l.Line).ToList();
        var others = sheet.Shapes.Where(IsOther).ToList();
        var d = new Drawing { In = Over(walls.SelectMany(l => l).Concat(others.SelectMany(s => s.Points())).Concat(play), 40) };
        d.Ink = d.In.Mask(); d.Other = d.In.Mask();
        foreach (var line in walls)
        {
            Draw(d.Ink, d.In, line);
            if (Vec2.Distance(line[0], line[^1]) < 2) continue;
            foreach (var l in new[] { line, Enumerable.Reverse(line).ToList() })
            {
                int back = l.FindIndex(p => Vec2.Distance(p, l[0]) > 5);
                d.Ends.Add((l[0], (l[0] - l[back < 0 ? l.Count - 1 : back]).Normalized()));
            }
        }
        foreach (var s in others) { Draw(d.Ink, d.In, s.Points().ToList(), round: true); Paint(d.Other, d.In, s.Xz); }
        d.Near = PenSheet.Dilate(d.Ink, d.In.W, d.In.H, 4);
        return d;
    }

    /// <summary>Every piece of a hole's fairway on its own sheet.</summary>
    List<Piece> Pieces(int hole, bool boundaries)
    {
        var play = _play[hole];
        var d = Read(_sheets[hole], play, boundaries);
        var a = d.In;
        var line = a.Mask();
        Draw(line, a, play);
        var fromPlay = SketchFairways.Clearance(line, a.W, a.H);
        double yards = Cell * YardsPerMetre;
        var tee = At(a, play[0]);
        var got = a.Mask();
        var pieces = new List<Piece>();
        foreach (double gap in Gaps)
        {
            var (_, clear) = d.Joined(gap, p => At(a, p));
            foreach (double ball in Balls)
            {
                var room = a.Mask();
                for (int i = 0; i < room.Length; i++) room[i] = clear[i] * Cell > ball;
                foreach (var patch in PenSheet.Blobs(room, a.W, a.H, corners: false))
                {
                    if (patch.Count * CellYards < 60 || patch.Count * CellYards > Largest || patch.Any(a.AtRim)) continue;
                    var (at, full) = Grown(patch, a, ball, fill: true);
                    double size = full.Count(f => f) * CellYards;
                    if (size is <= Smallest or >= Largest || full[(tee.Y + a.Z - at.Z) is var tz && (tee.X + a.X - at.X) is var tx && tx >= 0 && tz >= 0 && tx < at.W && tz < at.H ? tz * at.W + tx : 0]) continue;
                    // Ground already found, unless this is the whole of what was found in part before, and well drawn round.
                    var within = pieces.Where(p => Share(p.Mask, Read(full, at, p.In)) > 0.85).ToList();
                    bool whole = (within.Count > 1 || within.Count == 1 && within[0].Yards < 0.85 * size) && Share(Rim(full, at), Read(d.Near, a, at)) > WellDrawn;
                    if (!whole && Share(full, Read(got, a, at)) > 0.25) continue;
                    var free = But(full, Read(d.Other, a, at));
                    double freeYards = free.Count(f => f) * CellYards;
                    if (freeYards < 0.45 * size && size < 2500 && freeYards < 250) continue;
                    int far = 0, all = 0;
                    bool onPlay = false;
                    for (int i = 0; i < full.Length; i++)
                    {
                        if (!full[i]) continue;
                        int x = i % at.W + at.X - a.X, z = i / at.W + at.Z - a.Z;
                        if (x < 0 || z < 0 || x >= a.W || z >= a.H) continue;
                        double off = fromPlay[z * a.W + x] * yards;
                        all++;
                        if (off > FurthestYards) far++;
                        if (off < 3) onPlay = true;
                    }
                    if (far > 0.05 * all || !onPlay && size < OffPlay) continue;
                    if (Share(Rim(full, at), Read(d.Near, a, at)) < (size > 600 ? 0.62 : 0.8) || Widest(full, at) < 9) continue;
                    for (int i = 0; i < full.Length; i++)
                        if (full[i] && i % at.W + at.X - a.X is >= 0 and var x && x < a.W && i / at.W + at.Z - a.Z is >= 0 and var z && z < a.H) got[z * a.W + x] = true;
                    pieces.RemoveAll(within.Contains);
                    pieces.Add(new Piece(at, free, [hole]));
                }
            }
        }
        return pieces;
    }

    /// <summary>
    /// The ground the ink on one sheet closes in round a point, however large, gaps joined as little as will do; null when
    /// it isn't closed in. The way a person's click finds a fairway the import left open.
    /// </summary>
    public static SketchShape? Round(SketchLines sheet, Vec2 at)
    {
        // Nowhere near what is drawn there.
        var drawn = sheet.Lines.Where(l => l is { Construction: false, Boundary: false }).SelectMany(l => OutOfBounds.Points(l.Xz)).ToList();
        if (!(drawn.Any(p => p.X < at.X) && drawn.Any(p => p.X > at.X) && drawn.Any(p => p.Z < at.Z) && drawn.Any(p => p.Z > at.Z))) return null;
        var own = new SheetFairways(new Dictionary<int, SketchLines> { [0] = sheet with { Shapes = sheet.Shapes.Count > 0 ? sheet.Shapes : [new SketchShape(SketchKinds.Other, [], 0)] } },
            new Dictionary<int, IReadOnlyList<Vec2>> { [0] = [at] });
        var d = own.Read(sheet, [at], boundaries: false);
        var a = d.In;
        var p = own.At(a, at);
        foreach (double gap in Gaps)
        {
            var (_, clear) = d.Joined(gap, q => own.At(a, q));
            foreach (double ball in Balls)
            {
                // The ball may have to start a little way from the click, off a line.
                int reach = (int)(ball / Cell) + 3, start = -1;
                double best = double.MaxValue;
                for (int z = Math.Max(0, p.Y - reach); z <= Math.Min(a.H - 1, p.Y + reach); z++)
                for (int x = Math.Max(0, p.X - reach); x <= Math.Min(a.W - 1, p.X + reach); x++)
                    if (clear[z * a.W + x] * Cell > ball && Math.Pow(x - p.X, 2) + Math.Pow(z - p.Y, 2) is var far && far < best) { best = far; start = z * a.W + x; }
                if (start < 0) continue;
                var patch = new List<int> { start };
                var seen = a.Mask();
                seen[start] = true;
                bool shut = true;
                for (int i = 0; i < patch.Count && shut; i++)
                {
                    if (a.AtRim(patch[i]) || patch.Count * CellYards > Largest) { shut = false; break; }
                    foreach (int j in new[] { patch[i] - 1, patch[i] + 1, patch[i] - a.W, patch[i] + a.W })
                        if (!seen[j] && clear[j] * Cell > ball) { seen[j] = true; patch.Add(j); }
                }
                if (!shut) continue;
                var (on, full) = Grown(patch, a, ball, fill: true);
                double size = full.Count(f => f) * CellYards;
                if (size is < Smallest or > Largest || Share(Rim(full, on), Read(d.Near, a, on)) < 0.6) continue;
                var shape = own.ToShapes(new Piece(on, But(full, Read(d.Other, a, on)), [])).FirstOrDefault(s => s.Contains(at) || size < 2 * s.SquareYards);
                if (shape is not null) return shape with { Kind = SketchKinds.Other, Holes = null, Added = true };
            }
        }
        return null;
    }

    // ───────────────────────────── all together ─────────────────────────────

    /// <param name="shared">Fairways found from every sheet's lines at once, for the holes these don't settle.</param>
    public List<SketchShape> Find(Func<List<SketchShape>> shared)
    {
        if (_sheets.Count == 0) return [];
        var each = new Dictionary<int, List<Piece>>();
        Parallel.ForEach(_sheets.Keys, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount, 1, 4) }, hole =>
        {
            var pieces = Pieces(hole, boundaries: false);
            // Nothing much without the boundary: then perhaps the fairway does run along it.
            if (!pieces.Any(p => p.Yards > OffPlay) && _sheets[hole].Lines.Any(l => l.Boundary)) pieces = Pieces(hole, boundaries: true);
            lock (each) each[hole] = pieces;
        });

        // The same fairway drawn on two sheets counts once, for the hole that plays along it.
        var found = new List<Piece>();
        foreach (var piece in each.OrderBy(e => e.Key).SelectMany(e => e.Value).OrderByDescending(p => p.Yards))
        {
            if (found.FirstOrDefault(f => Share(piece.Mask, Read(f.Mask, f.In, piece.In)) > 0.6) is { } same) same.Holes.UnionWith(piece.Holes);
            else found.Add(piece);
        }
        foreach (var piece in found.Where(p => p.Holes.Count > 0))
        {
            var along = _sheets.Keys.Select(h => (Hole: h, Yards: PlayIn(piece, h))).Where(h => h.Yards >= 50 || piece.Holes.Contains(h.Hole) && h.Yards > 5).Select(h => h.Hole).ToList();
            if (along.Count > 0) { piece.Holes.Clear(); piece.Holes.UnionWith(along); }
        }

        var settled = found.Where(p => p.Yards > OffPlay).SelectMany(p => p.Holes).ToHashSet();
        var whole = _sheets.Keys.All(settled.Contains) ? [] : shared().Where(f => f.SquareYards < 2 * Largest && f.Holes?.Any(settled.Contains) != true).ToList();
        // A small piece already in one of those.
        found.RemoveAll(p => p.Yards <= OffPlay && whole.Any(f => { var m = p.In.Mask(); Paint(m, p.In, f.Xz); return Share(p.Mask, m) > 0.6; }));

        found.AddRange(RoundGreens(found, whole));
        foreach (var pocket in Pockets(found, whole))
        {
            var next = found.Where(f => f.Holes.Count > 0).Select((f, i) => (Piece: f, Touching: Touching(pocket, f))).Where(f => f.Touching > 0).OrderByDescending(f => f.Touching).FirstOrDefault().Piece;
            if (next is not null) { found.Remove(next); found.Add(Joined(next, pocket)); }
            else if (whole.FirstOrDefault(f => { var m = pocket.In.Mask(); Paint(m, pocket.In, f.Xz); return Count(PenSheet.Dilate(m, pocket.In.W, pocket.In.H, 3), pocket.Mask) > 0; }) is { } by)
                found.Add(pocket with { Holes = [.. by.Holes!] });
        }
        return found.SelectMany(ToShapes).Concat(whole).OrderByDescending(f => f.SquareYards).ToList();
    }

    /// <summary>Yards of a hole's play inside a piece.</summary>
    double PlayIn(Piece piece, int hole)
    {
        double n = 0;
        foreach (var p in OutOfBounds.Along(_play[hole].ToList(), 1))
        {
            var q = At(piece.In, p);
            if (q.X >= 0 && q.Y >= 0 && q.X < piece.In.W && q.Y < piece.In.H && piece.Mask[q.Y * piece.In.W + q.X]) n += YardsPerMetre;
        }
        return n;
    }

    static int Touching(Piece a, Piece b) => Count(PenSheet.Dilate(a.Mask, a.In.W, a.In.H, 4), Read(b.Mask, b.In, a.In));

    /// <summary>Two pieces side by side as one, the line between them taken in.</summary>
    static Piece Joined(Piece a, Piece b)
    {
        int x0 = Math.Min(a.In.X, b.In.X), z0 = Math.Min(a.In.Z, b.In.Z);
        var on = new Area(x0, z0, Math.Max(a.In.X + a.In.W, b.In.X + b.In.W) - x0, Math.Max(a.In.Z + a.In.H, b.In.Z + b.In.H) - z0);
        var ma = Read(a.Mask, a.In, on);
        var mb = Read(b.Mask, b.In, on);
        var na = PenSheet.Dilate(ma, on.W, on.H, 3);
        var nb = PenSheet.Dilate(mb, on.W, on.H, 3);
        for (int i = 0; i < ma.Length; i++) ma[i] = ma[i] || mb[i] || na[i] && nb[i];
        return new Piece(on, ma, [.. a.Holes, .. b.Holes]);
    }

    /// <summary>
    /// Ground closed in between a green and what is drawn round it (a line, the fairway, bunkers): the fairway cut behind
    /// and beside a green, or a short hole's approach.
    /// </summary>
    List<Piece> RoundGreens(List<Piece> fairways, List<SketchShape> whole)
    {
        var round = new List<Piece>();
        foreach (var (hole, sheet) in _sheets)
        {
            if (sheet.Shapes.Where(s => s.Kind == SketchKinds.Green).MinBy(s => Vec2.Distance(s.Centre(), _play[hole][^1])) is not { } green) continue;
            var middle = green.Centre();
            bool Near(IEnumerable<Vec2> p) => p.Any(q => Vec2.Distance(q, middle) < 45);
            var a = Over(green.Points().SelectMany(p => new[] { p - new Vec2(30, 30), p + new Vec2(30, 30) }), 25);
            bool[] putting = a.Mask(), solid = a.Mask(), other = a.Mask(), fairway = a.Mask();
            Paint(putting, a, green.Xz);
            foreach (var l in sheet.Lines.Where(l => !l.Construction && !l.Boundary).Select(l => OutOfBounds.Points(l.Xz)))
                if (l.Count > 1 && Near(l) && OutOfBounds.Length(l) > 7) Draw(solid, a, l);
            foreach (var s in _sheets.Values.SelectMany(s => s.Shapes).Where(s => s != green && IsOther(s) && (s.SquareYards < LargeTrees || s.Kind == SketchKinds.Green) && Near(s.Points())))
                Paint(other, a, s.Xz);
            foreach (var f in fairways) { var m = Read(f.Mask, f.In, a); for (int i = 0; i < m.Length; i++) fairway[i] |= m[i]; }
            foreach (var f in whole) Paint(fairway, a, f.Xz);
            for (int i = 0; i < solid.Length; i++) { other[i] |= putting[i]; solid[i] |= other[i] || fairway[i]; }
            var taken = a.Mask();
            var rim = Rim(putting, a);
            int about = rim.Count(r => r);
            foreach (double gap in new[] { 0.0, 2, 4, 7 })
            {
                var clear = SketchFairways.Clearance(solid, a.W, a.H);
                var room = a.Mask();
                for (int i = 0; i < room.Length; i++) room[i] = clear[i] * Cell > gap / 2;
                foreach (var patch in PenSheet.Blobs(room, a.W, a.H, corners: false))
                {
                    if (patch.Any(a.AtRim)) continue;
                    var (at, grown) = Grown(patch, a, gap / 2 + 0.3, fill: false);
                    var full = But(But(grown, Read(other, a, at)), Read(fairway, a, at));
                    if (full.Count(f => f) * CellYards is not (> 60 and < 3500)) continue;
                    // It has a good part of the green's edge, and isn't just the space between two lines.
                    if (Count(PenSheet.Dilate(full, at.W, at.H, 4), Read(rim, a, at)) < 0.12 * about || Widest(full, at) < 4 || Count(full, Read(taken, a, at)) > 0) continue;
                    for (int i = 0; i < full.Length; i++)
                        if (full[i]) taken[(i / at.W + at.Z - a.Z) * a.W + i % at.W + at.X - a.X] = true;
                    round.Add(new Piece(at, full, [hole]));
                }
            }
        }
        return round;
    }

    /// <summary>What is left between a found fairway and the line drawn round it.</summary>
    List<Piece> Pockets(List<Piece> fairways, List<SketchShape> whole)
    {
        var a = _all;
        bool[] ink = a.Mask(), other = a.Mask(), fairway = a.Mask(), tees = a.Mask(), taken = a.Mask();
        foreach (var (hole, sheet) in _sheets)
        {
            foreach (var l in sheet.Lines.Where(l => !l.Construction && !l.Boundary).Select(l => OutOfBounds.Points(l.Xz)))
                if (OutOfBounds.Length(l) > Edge) Draw(ink, a, l);
            foreach (var s in sheet.Shapes.Where(IsOther)) Paint(other, a, s.Xz);
            var tee = At(a, _play[hole][0]);
            tees[tee.Y * a.W + tee.X] = true;
        }
        foreach (var f in whole)
        {
            Paint(fairway, a, f.Xz);
            foreach (var island in f.Islands ?? []) Paint(fairway, a, island, false);
        }
        foreach (var f in fairways)
            for (int i = 0; i < f.Mask.Length; i++)
                if (f.Mask[i] && i % f.In.W + f.In.X - a.X is >= 0 and var x && x < a.W && i / f.In.W + f.In.Z - a.Z is >= 0 and var z && z < a.H) fairway[z * a.W + x] = true;
        var solid = a.Mask();
        for (int i = 0; i < solid.Length; i++) solid[i] = ink[i] || other[i] || fairway[i];
        var clear = SketchFairways.Clearance(solid, a.W, a.H);
        var found = new List<Piece>();
        foreach (double gap in new[] { 0.0, 2, 4, 7, 10 })
        {
            var room = a.Mask();
            for (int i = 0; i < room.Length; i++) room[i] = clear[i] * Cell > gap / 2;
            foreach (var patch in PenSheet.Blobs(room, a.W, a.H, corners: false))
            {
                double size = patch.Count * CellYards;
                if (size is not (> 25 and < 3500) || patch.Any(i => taken[i] || tees[i] || a.AtRim(i))) continue;
                var (at, grown) = Grown(patch, a, gap / 2 + 0.3, fill: false);
                var by = Read(fairway, a, at);
                var no = Read(other, a, at);
                var full = But(But(grown, by), no);
                if (!full.Contains(true)) continue;
                var near = PenSheet.Dilate(Read(ink, a, at), at.W, at.H, 3);
                var ring = But(PenSheet.Dilate(full, at.W, at.H, 3), full);
                var rim = But(But(But(PenSheet.Dilate(full, at.W, at.H, 1), full), by), no);
                int touching = 0;
                for (int i = 0; i < ring.Length; i++) if (ring[i] && by[i] && !near[i]) touching++;
                double contact = (double)touching / Math.Max(1, ring.Count(r => r));
                if (touching / 3.0 * Cell < 7 || rim.Contains(true) && Share(rim, near) < 0.6 || contact < (size > 250 ? 0.2 : 0.1)) continue;
                for (int i = 0; i < full.Length; i++)
                    if (full[i] && i % at.W + at.X - a.X is >= 0 and var x && x < a.W && i / at.W + at.Z - a.Z is >= 0 and var z && z < a.H) taken[z * a.W + x] = true;
                found.Add(new Piece(at, full, []));
            }
        }
        return found;
    }

    /// <summary>A piece's parts as shapes on the ground: greens, bunkers and rough inside them left out.</summary>
    IEnumerable<SketchShape> ToShapes(Piece piece)
    {
        const int margin = 3;
        var a = new Area(piece.In.X - margin, piece.In.Z - margin, piece.In.W + 2 * margin, piece.In.H + 2 * margin);
        var mask = Read(piece.Mask, piece.In, a);
        foreach (var part in PenSheet.Blobs(mask, a.W, a.H, corners: false).Where(b => b.Count * CellYards >= Sliver))
        {
            var only = a.Mask();
            foreach (int i in part) only[i] = true;
            double[] Ring(List<(float X, float Y)> edge) => PenSheet.Simplify(edge, 1.2)
                .SelectMany(p => new[] { Math.Round(_x0 + (p.X + a.X) * Cell, 2), Math.Round(_z0 + (p.Y + a.Z) * Cell, 2) }).ToArray();
            var not = only.Select(o => !o).ToArray();
            var islands = PenSheet.Blobs(not, a.W, a.H, corners: false).Where(b => b.Count * CellYards >= 60 && !b.Any(a.AtRim)).Select(b =>
            {
                var hole = a.Mask();
                foreach (int i in b) hole[i] = true;
                return Ring(PenSheet.Outline(hole, a.W, a.H));
            }).ToArray();
            yield return new SketchShape(SketchKinds.Fairway, Ring(PenSheet.Outline(only, a.W, a.H)), Math.Round(part.Count * CellYards),
                Holes: piece.Holes.Order().ToArray(), Islands: islands.Length > 0 ? islands : null);
        }
    }

    // ───────────────────────────── greens ─────────────────────────────

    /// <summary>The parts a line drawn right across it cuts a shape into, each at least <paramref name="least"/> square yards.</summary>
    public static List<double[]> Parts(SketchLines sheet, SketchShape shape, double least)
    {
        var own = new SheetFairways(new Dictionary<int, SketchLines> { [0] = new SketchLines { Shapes = [shape] } }, new Dictionary<int, IReadOnlyList<Vec2>> { [0] = shape.Points().ToList() });
        var a = own._all;
        bool[] inside = a.Mask(), ink = a.Mask();
        own.Paint(inside, a, shape.Xz);
        own.Draw(ink, a, shape.Points().ToList(), round: true);
        var lines = sheet.Lines.Where(l => !l.Construction && !l.Boundary).Select(l => OutOfBounds.Points(l.Xz)).Where(l => l.Count > 1).ToList();
        foreach (var l in lines) own.Draw(ink, a, l);
        // The line across may stop short of the edge: it is carried on to the nearest ink ahead.
        const double carry = 8, across = 12;
        var drawn = (bool[])ink.Clone();
        foreach (var l in lines.Where(l => OutOfBounds.Length(l) >= across).SelectMany(l => new[] { l, Enumerable.Reverse(l).ToList() }))
        {
            if (!shape.Contains(l[0]) || l.FindIndex(p => Vec2.Distance(p, l[0]) >= 5) is not (> 0 and var back)) continue;
            var ahead = (l[0] - l[back]).Normalized();
            (double Far, Vec2 At)? best = null;
            for (double turn = -40; turn <= 40; turn += 5)
            {
                double c = Math.Cos(turn * Math.PI / 180), s = Math.Sin(turn * Math.PI / 180);
                var way = new Vec2(ahead.X * c - ahead.Z * s, ahead.X * s + ahead.Z * c);
                for (double r = 1.5; r < carry && (best is null || r < best.Value.Far); r += Cell / 2)
                    if (own.At(a, l[0] + way * r) is var q && drawn[q.Y * a.W + q.X]) { best = (r, l[0] + way * r); break; }
            }
            if (best is { } to) own.Draw(ink, a, [l[0], to.At]);
        }
        var parts = new List<List<int>>();
        int by = 0;
        while (parts.Count < 2 && ++by <= 3)
            parts = PenSheet.Blobs(But(inside, PenSheet.Dilate(ink, a.W, a.H, by)), a.W, a.H, corners: false).Where(b => b.Count * CellYards >= least).ToList();
        if (parts.Count < 2) return [];
        return parts.Select(p =>
        {
            var (at, grown) = Grown(p, a, by * Cell + 0.3, fill: true);
            return own.ToShapes(new Piece(at, grown, [])).First().Xz;
        }).ToList();
    }

    public static double YardsOf(double[] xz) => DrawnShape.Make(OutOfBounds.Points(xz))?.SquareYards ?? 0;
}
