using System.Globalization;
using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.HoleSim;
using Pga2K25.TerrainMap;

namespace Pga2K25.TeeView;

/// <summary>One thing that came out different from the drawing.</summary>
/// <param name="What">Which check found it, with whether it is about the drawing or the ground (see <see cref="SketchKept"/>).</param>
/// <param name="Where">Where on the hole, and by how much, for the list.</param>
/// <param name="At">Its middle, in world metres.</param>
public sealed record SketchDifference(string What, string Title, string Drawn, string Built, string Where, Vec2 At)
{
    /// <summary>A build note's text.</summary>
    public string Note => $"{Title}. Drawn: {Drawn}. Built: {Built}. {Where}.";

    /// <summary>The answer that takes it off the list: it is to stay as built.</summary>
    public SketchKept Keep(int hole) => new(hole, What, Math.Round(At.X, 2), Math.Round(At.Z, 2));
}

/// <summary>
/// A hole's sketch laid over the hole as it is built: bunkers matched up, the fairway's width all the way along, and the
/// green's size. Both are painted on the same 1-yard grid, so they are measured alike. Distances are yards from the back
/// tee along the line of play.
/// </summary>
public sealed record SketchComparison(bool IsBuilt, IReadOnlyList<SketchDifference> Differences, string Matches, int Kept)
{
    /// <summary>Bunkers count within this of the line of play (yards), and from this size (square yards).</summary>
    const double Reach = 60, LeastBunker = 25;
    /// <summary>A drawn bunker and a built one are the same one up to this far apart (yards), when neither is over three times the other's size.</summary>
    const double SameBunker = 30, SameSize = 3;
    /// <summary>… and it has moved from this far.</summary>
    const double Moved = 6;
    /// <summary>A fairway's width is different from this many yards, over a stretch this long; it is missing over one this long.</summary>
    const int WidthYards = 5, WidthStretch = 10, MissingStretch = 30, Step = 5;
    /// <summary>A green's size is different from this share of the drawn one.</summary>
    const double GreenShare = 0.1;

    sealed record Piece(FramePoint Middle, int SquareYards, double From, double To, int Side);

    /// <param name="hole">The hole as built, from its back tee.</param>
    /// <param name="drawn">The sheet's shapes and the course's fairways; bunkers from the sheets beside it may be among them.</param>
    /// <param name="others">The other holes' lines of play, in world metres: what is nearer to one of those is that hole's.</param>
    /// <param name="kept">What was left as built.</param>
    public static SketchComparison Of(HoleModel hole, IReadOnlyList<SketchShape> drawn, IReadOnlyList<IReadOnlyList<Vec2>>? others = null, IReadOnlyList<SketchKept>? kept = null)
    {
        var ground = hole.Grid;
        var beside = (others ?? []).Select(o => (IReadOnlyList<FramePoint>)o.Select(hole.Frame.ToFrame).ToList()).ToList();
        var sketch = Paint(hole, drawn);
        double Off(FramePoint p) => Polyline.Nearest(hole.Route, p).Distance;
        bool Mine(FramePoint p) => Off(p) is var d && d <= Reach && !beside.Any(o => Polyline.Nearest(o, p).Distance < d);

        var found = new List<SketchDifference>();
        var fairway = (Drawn: Fairway(sketch, ground, hole.Route), Built: Fairway(ground, sketch, hole.Route));
        var green = (Drawn: GreenOf(sketch, hole), Built: GreenOf(ground, hole));
        var bunkers = (Drawn: Pieces(sketch, hole.Route).Where(b => Mine(b.Middle)).ToList(), Built: Pieces(ground, hole.Route).Where(b => Mine(b.Middle)).ToList());
        if (green.Built is null && fairway.Built.All(w => w.Run is null) && bunkers.Built.Count == 0) return new(false, [], "", 0);

        // Bunkers: the closest pairs first.
        var pairs = (from d in bunkers.Drawn from b in bunkers.Built
                     let apart = d.Middle.DistanceTo(b.Middle)
                     where apart <= SameBunker && d.SquareYards < SameSize * b.SquareYards && b.SquareYards < SameSize * d.SquareYards
                     orderby apart select (d, b, apart)).ToList();
        var matched = new List<(Piece Drawn, Piece Built, double Apart)>();
        foreach (var p in pairs) if (!matched.Any(m => m.Drawn == p.d || m.Built == p.b)) matched.Add(p);
        var sand = new List<(double From, SketchDifference Is)>();
        string Place(Piece p) => $"{Side(p.Side)}, {p.From:0} to {p.To:0} yds";
        foreach (var d in bunkers.Drawn.Where(d => !matched.Any(m => m.Drawn == d)))
            sand.Add((d.From, new("bunker-drawn", "Bunker not built", Yards(d.SquareYards), "nothing", Place(d), hole.Frame.ToWorld(d.Middle))));
        foreach (var b in bunkers.Built.Where(b => !matched.Any(m => m.Built == b)))
            sand.Add((b.From, new("bunker-built", "Bunker not on the sketch", "nothing", Yards(b.SquareYards), Place(b), hole.Frame.ToWorld(b.Middle))));
        foreach (var (d, b, apart) in matched.Where(m => m.Apart >= Moved))
        {
            double along = Polyline.Nearest(hole.Route, b.Middle).Along - Polyline.Nearest(hole.Route, d.Middle).Along;
            double across = Math.Abs(b.Middle.Lat - d.Middle.Lat);
            string how = Math.Abs(along) >= across ? $"{Math.Abs(along):0} yds {(along < 0 ? "nearer the tee" : "nearer the green")}"
                : $"{apart:0} yds {(Off(b.Middle) < Off(d.Middle) ? "closer to" : "farther from")} the line of play";
            sand.Add((Math.Min(d.From, b.From), new("bunker-moved", "Bunker moved", $"{d.From:0} to {d.To:0} yds", $"{b.From:0} to {b.To:0} yds", $"{Side(b.Side)}. Built {how}", hole.Frame.ToWorld(b.Middle))));
        }
        found.AddRange(sand.OrderBy(s => s.From).Select(s => s.Is));
        found.AddRange(Widths(hole, fairway.Drawn, fairway.Built));
        found.AddRange(Greens(hole, green.Drawn, green.Built));

        var same = matched.Where(m => m.Apart < Moved).ToList();
        string matches = same.Count == 0 ? "" : $"{same.Count} bunker{(same.Count == 1 ? " matches" : "s match")} to within {(same.Max(m => m.Apart) <= 1 ? "a yard" : $"{Math.Ceiling(same.Max(m => m.Apart)):0} yards")}.";
        bool IsKept(SketchDifference d) => kept?.Any(k => k.Hole == hole.Number && k.What == d.What && Vec2.Distance(new(k.X, k.Z), d.At) < 8) == true;
        return new(true, found.Where(d => !IsKept(d)).ToList(), matches, found.Count(IsKept));
    }

    /// <summary>The same from a course's saved sketches; null for a hole that has no sketch with shapes in it.</summary>
    public static SketchComparison? Load(string folder, CourseModel course, System.Text.Json.Nodes.JsonObject? description, int hole, WaterMap? water = null)
    {
        var set = HoleSketches.Load(folder);
        if (SketchedHole.Load(folder, hole) is null) return null;
        // A neighbour's sheet shows its own bunkers better, but this hole's may be on it too; the same one twice is one.
        var shapes = set.Sheets.OrderBy(s => s.Hole == hole ? 0 : 1).Where(s => s.Lines.Length > 0).Select(s => (s.Hole, Lines: HoleSketches.LoadLines(Path.Combine(folder, s.Lines))))
            .SelectMany(s => s.Lines?.Shapes.Where(x => s.Hole == hole || x.Kind == SketchKinds.Bunker) ?? []).ToList();
        var drawn = new List<SketchShape>();
        foreach (var s in shapes)
            if (s.Kind != SketchKinds.Bunker || !drawn.Any(d => d.Kind == SketchKinds.Bunker && Vec2.Distance(d.Centre(), s.Centre()) < 8)) drawn.Add(s);
        drawn.AddRange(set.Fairways);
        var others = SketchReview.HolesOf(course).Where(h => h.Key != hole).Select(h => h.Value.Play).ToList();
        var built = HoleModelBuilder.Build(course, description, hole, new HoleModelOptions { Water = water });
        return Of(built, drawn, others, set.Kept);
    }

    /// <summary>The drawing on the ground's own grid.</summary>
    static SurfaceGrid Paint(HoleModel hole, IReadOnlyList<SketchShape> drawn)
    {
        var g = hole.Grid;
        Ground? As(string kind) => kind switch { SketchKinds.Fairway => Ground.Fairway, SketchKinds.Bunker => Ground.Bunker, SketchKinds.Green => Ground.Green, _ => null };
        var shapes = drawn.Where(s => As(s.Kind) is not null && s.Xz.Length >= 6).ToList();
        var painted = SurfaceGrid.Build(g.Frame, g.LatMin, g.LatMax, g.AlongMin, g.AlongMax, shapes.Select(s => new PaintPolygon(As(s.Kind)!.Value, s.Points().ToList())));
        var holed = shapes.Where(s => s is { Kind: SketchKinds.Fairway, Islands.Length: > 0 }).ToList();
        if (holed.Count == 0) return painted;
        // A patch left out of one fairway stays out unless another covers it.
        return painted.With((x, y, was) => was == Ground.Fairway && g.Frame.ToWorld(painted.CellCentre(x, y)) is var at
            && holed.Any(s => new SketchShape(s.Kind, s.Xz, 0).Contains(at)) && !shapes.Any(s => s.Kind == SketchKinds.Fairway && s.Contains(at)) ? Ground.Native : was);
    }

    // ───────────────────────────── bunkers ─────────────────────────────

    static List<Piece> Pieces(SurfaceGrid g, IReadOnlyList<FramePoint> route) => Connected(g, Ground.Bunker).Where(c => c.Count >= LeastBunker).Select(cells =>
    {
        var at = cells.Select(k => g.CellCentre(k % g.Width, k / g.Width)).ToList();
        var middle = new FramePoint(at.Average(p => p.Lat), at.Average(p => p.Along));
        var along = at.Select(p => Polyline.Nearest(route, p).Along).ToList();
        return new Piece(middle, cells.Count, Math.Round(along.Min() - 0.5), Math.Round(along.Max() + 0.5), Polyline.Nearest(route, middle).Side);
    }).ToList();

    static List<List<int>> Connected(SurfaceGrid g, Ground ground)
    {
        var seen = new bool[g.Width * g.Height];
        var pieces = new List<List<int>>();
        for (int start = 0; start < seen.Length; start++)
        {
            if (seen[start] || g[start % g.Width, start / g.Width] != ground) continue;
            var piece = new List<int> { start };
            seen[start] = true;
            for (int i = 0; i < piece.Count; i++)
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = piece[i] % g.Width + dx, y = piece[i] / g.Width + dy, k = y * g.Width + x;
                    if (x < 0 || y < 0 || x >= g.Width || y >= g.Height || seen[k] || g[x, y] != ground) continue;
                    seen[k] = true;
                    piece.Add(k);
                }
            pieces.Add(piece);
        }
        return pieces;
    }

    // ───────────────────────────── the fairway ─────────────────────────────

    /// <summary>The fairway square across the line of play at a station: from left to right of it in yards, or null where there is none by the line.</summary>
    readonly record struct Station(double Yards, FramePoint At, FramePoint Right, (double Left, double Right)? Run)
    {
        public double Width => Run is { } r ? r.Right - r.Left : 0;
    }

    /// <param name="other">The other of the two, drawn or built. Sand on one lying in the other's fairway counts as fairway: the bunker is a difference of its own.</param>
    static List<Station> Fairway(SurfaceGrid g, SurfaceGrid other, IReadOnlyList<FramePoint> route)
    {
        const double wide = 70, near = 15, step = 0.5;
        var stations = new List<Station>();
        double before = 0, next = 0;
        for (int i = 0; i + 1 < route.Count; i++)
        {
            double length = route[i].DistanceTo(route[i + 1]);
            if (length < 1e-6) continue;
            var d = (route[i + 1] - route[i]) * (1 / length);
            var right = new FramePoint(d.Along, -d.Lat);
            for (; next <= before + length; next += Step)
            {
                var at = route[i] + d * (next - before);
                bool On(double lat) => at + right * lat is var p && g.At(p) is var here && (here == Ground.Fairway || here == Ground.Bunker && other.At(p) == Ground.Fairway);
                double? start = null;
                for (double off = 0; off <= near && start is null; off += step) start = On(off) ? off : On(-off) ? -off : null;
                if (start is not { } s) { stations.Add(new(next, at, right, null)); continue; }
                double lo = s, hi = s;
                while (lo > -wide && On(lo - step)) lo -= step;
                while (hi < wide && On(hi + step)) hi += step;
                stations.Add(new(next, at, right, (lo - step / 2, hi + step / 2)));
            }
            before += length;
        }
        return stations;
    }

    static IEnumerable<SketchDifference> Widths(HoleModel hole, List<Station> drawn, List<Station> built)
    {
        if (hole.Par <= 3 || !drawn.Any(d => d.Run is not null)) yield break;
        double Total(int i) => drawn[i].Yards;
        int Sign(int i) => (drawn[i].Run, built[i].Run) switch
        {
            (null, null) => 0,
            (not null, null) => 2,
            (null, not null) => -2,
            _ => Math.Abs(built[i].Width - drawn[i].Width) < WidthYards ? 0 : built[i].Width < drawn[i].Width ? 1 : -1,
        };
        for (int i = 0; i < drawn.Count; i++)
        {
            int sign = Sign(i), from = i;
            if (sign == 0) continue;
            while (i + 1 < drawn.Count && Sign(i + 1) == sign) i++;
            double length = Total(i) - Total(from);
            var middle = hole.Frame.ToWorld(drawn[(from + i) / 2].At);
            if (Math.Abs(sign) == 2)
            {
                if (length + Step < MissingStretch) continue;
                // The stretch ends at the first station that has fairway again.
                double a = Total(from), b = Total(Math.Min(i + 1, drawn.Count - 1));
                yield return new(sign > 0 ? "fairway-drawn" : "fairway-built", sign > 0 ? "Fairway not built" : "Fairway not on the sketch", sign > 0 ? "fairway" : "no fairway", sign > 0 ? "no fairway" : "fairway", $"{a:0} to {b:0} yds", middle);
                continue;
            }
            if (length < WidthStretch) continue;
            int at = Enumerable.Range(from, i - from + 1).MaxBy(k => (Math.Round(Math.Abs(built[k].Width - drawn[k].Width)), -Math.Abs(k - (from + i) / 2.0)));
            var (d, u) = (drawn[at].Run!.Value, built[at].Run!.Value);
            double left = Math.Abs(u.Left - d.Left), right = Math.Abs(u.Right - d.Right);
            string side = left > 2 * right ? "on the left side" : right > 2 * left ? "on the right side" : "on both sides";
            double edge = left > right ? (u.Left + d.Left) / 2 : (u.Right + d.Right) / 2;
            yield return new(sign > 0 ? "fairway-narrower" : "fairway-wider", sign > 0 ? "Fairway narrower" : "Fairway wider", $"{drawn[at].Width:0} yds", $"{built[at].Width:0} yds",
                $"At {Total(at):0} yds, {side}", hole.Frame.ToWorld(drawn[at].At + drawn[at].Right * edge));
        }
    }

    // ───────────────────────────── the green ─────────────────────────────

    /// <summary>The green under the hole's green centre, or the nearest within 25 yards.</summary>
    static (int SquareYards, FramePoint Middle)? GreenOf(SurfaceGrid g, HoleModel hole)
    {
        double Away(List<int> cells) => cells.Min(k => g.CellCentre(k % g.Width, k / g.Width).DistanceTo(hole.GreenFrame));
        var green = Connected(g, Ground.Green).Where(c => c.Count >= 50 && Away(c) < 25).MinBy(Away);
        return green is null ? null : (green.Count, new(green.Average(k => g.CellCentre(k % g.Width, 0).Lat), green.Average(k => g.CellCentre(0, k / g.Width).Along)));
    }

    static IEnumerable<SketchDifference> Greens(HoleModel hole, (int SquareYards, FramePoint Middle)? drawn, (int SquareYards, FramePoint Middle)? built)
    {
        if (drawn is not { } d) yield break;
        string Feet(int squareYards) => (Math.Round(squareYards * 9 / 10.0) * 10).ToString("#,0", CultureInfo.InvariantCulture) + " sq ft";
        if (built is not { } b) { yield return new("green-drawn", "Green not built", Feet(d.SquareYards), "nothing", "At the green", hole.Frame.ToWorld(d.Middle)); yield break; }
        double share = (double)b.SquareYards / d.SquareYards - 1;
        if (Math.Abs(share) >= GreenShare)
            yield return new(share < 0 ? "green-smaller" : "green-larger", share < 0 ? "Green smaller" : "Green larger", Feet(d.SquareYards), Feet(b.SquareYards), $"{Math.Abs(share):0%} {(share < 0 ? "smaller" : "larger")}", hole.Frame.ToWorld(b.Middle));
        if (d.Middle.DistanceTo(b.Middle) is >= Moved and var apart)
            yield return new("green-moved", "Green moved", "at the pen line", $"{apart:0} yds away", "Middle to middle", hole.Frame.ToWorld(b.Middle));
    }

    static string Side(int side) => side < 0 ? "Left" : side > 0 ? "Right" : "On the line";
    static string Yards(int v) => v.ToString("#,0", CultureInfo.InvariantCulture) + " sq yds";
}
