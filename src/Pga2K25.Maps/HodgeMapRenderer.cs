using System.Globalization;
using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>
/// Hodge Map: a Victorian engraved plan after the map of St Andrews Links in Robert Clark's "Golf: A Royal and Ancient Game"
/// (1875). Buff paper, paler playing ground inside a scalloped dotted edge, lines of play, ochre bunkers hatched on their
/// upper lip, dotted hillocks, names at the greens, a title scroll, a fleur-de-lis compass and the distances set as a
/// paragraph. 18 × 27 in, upright; page units are 1/100 in. Everything is drawn from the course file; none of the original
/// artwork is used. Laid out here, the lettering finds its places in HodgeMapRenderer.Places.cs, and the page is drawn in
/// HodgeMapRenderer.Sheet.cs and HodgeMapRenderer.Scroll.cs.
/// </summary>
public sealed partial class HodgeMapRenderer : IDisposable
{
    public const float PageW = 1800, PageH = 2700;
    public const string StyleCredit = "After the Hodge Map of St Andrews Links, W. & A. K. Johnston, Edinburgh, 1875";

    /// <summary>Gap (m) up to which bunker pieces join, unless the course's Bunker merge is smaller.</summary>
    const double BunkerMergeMetres = 4;
    /// <summary>The most page units to a metre, so a course of a few holes keeps its marks in proportion.</summary>
    const float LargestScale = 1.6f;
    /// <summary>Half the game's plot (m), just inside its edge.</summary>
    const double PlotEdge = 990;
    /// <summary>How far outlines are rounded, in the mask's half units.</summary>
    const double Soft = 3.5;
    /// <summary>How far the playing ground reaches past the golf (m), and the clear paper kept round the lettering (units).</summary>
    const double StripMetres = 28; const float Clear = 34;
    /// <summary>The scroll's size, the table's width, their distance from the neat line, and the strip at the foot kept for the scale.</summary>
    const float ScrollW = 560, ScrollH = 620, TableW = 540, Inset = 62, Foot = 64;

    readonly CourseModel _course;
    readonly CourseLayers _layers;
    readonly ScorecardMapOptions _o;
    readonly List<Hole> _holes;
    readonly SKTypeface _serif, _italic, _bold, _black, _fat;
    readonly List<SKPath> _kept = [];
    readonly int _seed;

    public SKSize Page { get; } = new(PageW, PageH);
    public MapProjection Projection { get; }
    /// <summary>The thin line round the map.</summary>
    public SKRect NeatLine { get; } = new(92, 92, PageW - 92, PageH - 112);
    /// <summary>Where the title scroll and the table of distances stand: two clear corners of the map. The table's is empty with no holes.</summary>
    public SKRect ScrollBox { get; }
    public SKRect TableBox { get; }
    /// <summary>Each hole's name, by its green, and its number, by its back tee.</summary>
    public IReadOnlyDictionary<int, SKRect> NameBoxes => _names;
    public IReadOnlyDictionary<int, SKRect> NumberBoxes => _numbers;
    public bool HasSea { get; }
    public bool HasWater { get; }
    public int HillockCount => _hillocks.Count;

    readonly SKPath _ground, _fairways, _greens, _sand, _water, _sea, _hills, _hillsInside;
    readonly PageMask _groundMask, _greenMask, _sandMask, _treeMask, _hillMask;
    readonly List<(int Number, List<SKPoint> Line)> _play;
    readonly List<(int Number, SKPoint[] Ring)> _greenOf;
    readonly List<List<Vec2>> _hillocks;
    readonly List<SKPoint> _trees;
    readonly SKPoint[]? _clubhouse;
    readonly List<(Vec2 At, double Yaw)> _shelters;

    public HodgeMapRenderer(CourseModel course, CourseLayers layers, ScorecardMapOptions options)
    {
        _course = course; _layers = layers; _o = options; _seed = HurdzanStyleRenderer.StableSeed(course.Name ?? "");
        _holes = course.Holes.OrderBy(h => h.Number).ToList();
        SKTypeface Face(string family, string file, SKFontStyle style) => OcmPlanRenderer.Variable(family, file, 400, "Georgia", style);
        _serif = Face("sketches", "OldStandard-Regular.ttf", SKFontStyle.Normal);
        _italic = Face("sketches", "OldStandard-Italic.ttf", SKFontStyle.Italic);
        _bold = Face("sketches", "OldStandard-Bold.ttf", SKFontStyle.Bold);
        _black = Face("hodge", "ManufacturingConsent-Regular.ttf", SKFontStyle.Bold);
        _fat = Face("hodge", "BowlbyOneSC-Regular.ttf", SKFontStyle.Bold);

        // The whole plot's ground first: its hillocks, and the coast the lettering should keep off.
        var plot = MapProjection.Place(MapProjection.NorthUpRotation, new Vec2(0, 0), 1, new SKPoint(1000, 1000));
        var field = OcmPlanRenderer.Ground(course, plot, new SKSize(2000, 2000), out double[] heights);
        double level = TerrainReplay.DetectSeaLevel(course) + 0.05;
        _hillocks = Hillocks(field, heights, level);
        var coast = OcmPlanRenderer.SeaRings(field, heights, level).SelectMany(r => r).Where(p => Math.Max(Math.Abs(p.X), Math.Abs(p.Z)) < PlotEdge).ToList();

        float tall = DrawTable(null, 0, 0) + 12;
        (Projection, ScrollBox, TableBox) = Fit(Extent(), coast, tall);
        _play = layers.Holes.Where(h => h.Route.Count >= 2).OrderBy(h => h.Hole.Number).Select(LineOfPlay).ToList();

        var on = new PageShapes(layers, Projection, Page);
        var ends = layers.Holes.Where(h => h.Route.Count >= 2).Select(h => (h.Hole.Number, End: h.Route[^1])).ToList();
        // Practice greens are left off: a hole's green is the one its line of play ends on.
        List<Vec2>? GreenAt(Vec2 end) => layers.Greens.Where(g => g.Count >= 3).FirstOrDefault(g => Geometry.Contains(g, end)) ?? layers.Greens.Where(g => g.Count >= 3 && g.Any(p => Vec2.Distance(p, end) < 15)).MinBy(g => g.Min(p => Vec2.Distance(p, end)));
        var greenRings = ends.Select(e => (e.Number, Ring: GreenAt(e.End), e.End)).ToList();
        _greenOf = greenRings.Select(g => (g.Number, g.Ring?.Select(Projection.Map).ToArray() ?? [Projection.Map(g.End)])).ToList();
        _greenMask = on.MaskOf(ends.Count == 0 ? layers.Greens : greenRings.Where(g => g.Ring is not null).Select(g => g.Ring!).Distinct()).Smooth(U(0.6));
        var fairways = on.MaskOf(ShapeMerger.Merge(layers.Fairways.Where(f => on.Near(f, 40)).Select(f => (IReadOnlyList<Vec2>)f).ToList(), [], [], closeRadius: 0.3, smooth: 0.6, cell: 1), holes: true).Smooth(U(0.8));
        var rings = layers.MergedBunkers(options.MergeBunkers ? Math.Min(BunkerMergeMetres, options.BunkerMergeMetres) : 1).Where(r => on.Near(r, 60)).ToList();
        // A gap in a bunker is sand too, unless fairway or green shows there.
        var sand = on.MaskOf(rings, holes: true).Or(on.MaskOf(rings).Without(fairways)).Without(_greenMask);
        var ponds = on.Ponds(60, leastCreek: 3);
        HasWater = !ponds.IsEmpty;
        var lines = on.Bands(layers.Holes.Where(h => h.Route.Count >= 2).Select(h => new Ribbon([h.BackTee, .. h.Route.Skip(1)], 2)), 1);

        // The golfing ground: everything mown near play, run together and rounded.
        var mown = on.MaskOf(layers.Grass.Where(g => on.Near(g, 40))).And(lines.Grow(U(60)));
        var strip = fairways.Grow(U(14)).Or(_greenMask.Grow(U(20))).Or(lines.Grow(U(22))).Or(sand.Grow(U(10))).Or(mown).Grow(U(6)).Smooth(U(6));
        _ground = Keep(strip.Outline(Area(200), Area(6000), Soft));
        _groundMask = PageMask.Of(Page, _ground);
        _fairways = Keep(fairways.Outline(Area(60), 4, Soft));
        _greens = Keep(_greenMask.Outline(4, 4, Soft));
        _sand = Keep(sand.Outline(Math.Max(8, Area(12)), 4, 1.8));
        _water = Keep(ponds.Outline(6, 6, Soft));

        // Hillocks that would run off the map or under the lettering are left out whole.
        var shown = _hillocks.Where(r => r.Select(Projection.Map).All(p => Within(NeatLine, p, -10) && !Under(p, 16))).ToList();
        _hillMask = on.MaskOf(shown);
        _hills = Keep(_hillMask.Outline(0, 0, 2));
        _hillsInside = Keep(_hillMask.Shrink(7).Outline(60, 0, 2));

        _sea = Keep(SeaOnPage(on, field, heights, level, out bool sea)); HasSea = sea;
        _trees = Trees();
        _sandMask = PageMask.Of(Page, _sand); _treeMask = on.Discs(_trees.Select(t => (t, 6f)));
        _clubhouse = SitePlanRenderer.FindClubhouse(course, layers)?.Select(Projection.Map).ToArray();
        _shelters = course.PlacedObjects.Where(o => o.AssetPath[(o.AssetPath.LastIndexOf('/') + 1)..].Contains("Shelter", StringComparison.OrdinalIgnoreCase) && layers.DistanceToPlay(o.Position) < 120)
            .Select(o => (o.Position, o.Yaw)).Where(s => Projection.Map(s.Position) is var p && Within(NeatLine, p, -12) && !Under(p, 10)).ToList();

        PlaceLettering();
    }

    public void Dispose()
    {
        foreach (var p in _kept) p.Dispose();
        _serif.Dispose(); _italic.Dispose(); _bold.Dispose(); _black.Dispose(); _fat.Dispose();
    }

    SKPath Keep(SKPath path) { _kept.Add(path); return path; }
    double U(double metres) => metres * Projection.PointsPerMetre;
    double Area(double squareMetres) => squareMetres * Projection.PointsPerMetre * Projection.PointsPerMetre;

    /// <summary>True inside a box grown by <paramref name="by"/> units.</summary>
    static bool Within(SKRect r, SKPoint p, float by) => p.X > r.Left - by && p.X < r.Right + by && p.Y > r.Top - by && p.Y < r.Bottom + by;
    /// <summary>True under the scroll or the table, or within <paramref name="by"/> units of them.</summary>
    bool Under(SKPoint p, float by) => Within(ScrollBox, p, by) || (!TableBox.IsEmpty && Within(TableBox, p, by));
    static float To(SKRect r, SKPoint p) { float x = Math.Max(0, Math.Max(r.Left - p.X, p.X - r.Right)), y = Math.Max(0, Math.Max(r.Top - p.Y, p.Y - r.Bottom)); return MathF.Sqrt(x * x + y * y); }

    /// <summary>Everything the page must leave clear of the lettering: the golf, and bunkers that stand well out from it.</summary>
    List<Vec2> Extent() => [.. OcmPlanRenderer.GolfPoints(_layers), .. _layers.MergedBunkers(1).Where(b => b.Count >= 3 && (_layers.Holes.Count == 0 || b.Any(p => _layers.DistanceToPlay(p) <= 60))).SelectMany(b => b.Where((_, i) => i % 4 == 0))];

    // ---- fitting the course between the scroll and the table ------------------------------------------------------

    /// <summary>
    /// The turn (north never more than 90° from up), the two corners for the lettering and the place that draw the course
    /// largest with both corners clear. A smaller turn, and lettering that keeps off the coast, win a near thing.
    /// </summary>
    (MapProjection, SKRect, SKRect) Fit(List<Vec2> golf, List<Vec2> coast, float tall)
    {
        SKRect In(bool left, bool top, float w, float h) => SKRect.Create(left ? NeatLine.Left + Inset : NeatLine.Right - Inset - w, top ? NeatLine.Top + Inset : NeatLine.Bottom - Inset - h, w, h);
        bool table = _holes.Count > 0;
        // Scroll top right and table bottom left is the original's own arrangement, so it is tried first.
        var layouts = new[] { (1, 2), (0, 3), (1, 3), (0, 2), (2, 1), (3, 0) }
            .Select(l => (Scroll: In(l.Item1 % 2 == 0, l.Item1 < 2, ScrollW, ScrollH), Table: table ? In(l.Item2 % 2 == 0, l.Item2 < 2, TableW, tall) : SKRect.Empty)).ToList();
        var room = new SKRect(NeatLine.Left + 12, NeatLine.Top + 12, NeatLine.Right - 12, NeatLine.Bottom - Foot);
        var turns = _o.AutoRotate ? Enumerable.Range(-9, 19).Select(i => i * 10.0).OrderBy(Math.Abs).ToArray() : [0.0];
        var found = layouts.SelectMany((l, i) => turns.Select(t => (l.Scroll, l.Table, First: i == 0, Turn: t))).AsParallel().AsOrdered().Select(c =>
        {
            var full = CourseFit.Capped(MapProjection.Fit(golf, room, MapProjection.NorthUpRotation + c.Turn, 1.0), new SKPoint(room.MidX, room.MidY), LargestScale);
            var centre = full.Unmap(new SKPoint(room.MidX, room.MidY));
            for (float s = 1; s > 0.2f; s *= 0.98f)
            {
                var at = MapProjection.Place(full.RotationDegrees, centre, full.PointsPerMetre * s, new SKPoint(0, 0));
                if (Shift(golf.Select(at.Map).ToArray(), room, c.Scroll, c.Table, (float)(StripMetres * at.PointsPerMetre)) is not { } shift) continue;
                var placed = MapProjection.Place(full.RotationDegrees, centre, at.PointsPerMetre, shift);
                // Coast running under the lettering is hard to read past: about 2 m of it to a point.
                double under = coast.Select(placed.Map).Count(p => Within(c.Scroll, p, 20) || (table && Within(c.Table, p, 20))) * 2 * placed.PointsPerMetre;
                return (Score: placed.PointsPerMetre * (1 - 0.0012 * Math.Abs(c.Turn)) * (c.First ? 1.03 : 1) * (1 - Math.Min(0.3, under / 2500)), At: placed, c.Scroll, c.Table);
            }
            return (Score: 0, At: full, c.Scroll, c.Table);
        }).ToList().MaxBy(f => f.Score);
        return (found.At, found.Scroll, found.Table);
    }

    /// <summary>The move that leaves the most clear paper round the golf, or null when it can't clear the lettering at this size.</summary>
    static SKPoint? Shift(SKPoint[] golf, SKRect room, SKRect scroll, SKRect table, float strip)
    {
        float left = room.Left + strip - golf.Min(p => p.X), right = room.Right - strip - golf.Max(p => p.X), top = room.Top + strip - golf.Min(p => p.Y), bottom = room.Bottom - strip - golf.Max(p => p.Y);
        if (left > right || top > bottom) return null;
        float most = 0; SKPoint? best = null; const int step = 20;
        for (float dx = left; dx <= right; dx += step)
            for (float dy = top; dy <= bottom; dy += step)
            {
                float edge = Math.Min(Math.Min(dx - left, right - dx), Math.Min(dy - top, bottom - dy)) + 1, clear = edge;
                foreach (var p in golf)
                {
                    var q = new SKPoint(p.X + dx, p.Y + dy);
                    clear = Math.Min(clear, To(scroll, q) - strip - Clear);
                    if (!table.IsEmpty) clear = Math.Min(clear, To(table, q) - strip - Clear);
                    if (clear <= most) break;
                }
                if (clear > most) (most, best) = (clear, new SKPoint(dx, dy));
            }
        return best;
    }

    /// <summary>From the back tee by the turns to the green.</summary>
    (int, List<SKPoint>) LineOfPlay(HoleLayout h)
    {
        var end = h.Route[^1];
        return (h.Hole.Number, h.Route.Skip(1).SkipLast(1).Where(p => h.Hole.Par > 3 && Vec2.Distance(p, end) > 30).Prepend(h.BackTee).Append(end).Select(Projection.Map).ToList());
    }

    // ---- the ground -----------------------------------------------------------------------------------------------

    /// <summary>The rises near play that stand highest above the ground round them, as outlines at 1.5 m above it: at most 46, well apart, off the greens and fairways.</summary>
    List<List<Vec2>> Hillocks(Heightfield field, double[] heights, double sea)
    {
        const double rise = 1.5; const int most = 46;
        int w = field.Width, h = field.Height;
        var ground = Array.ConvertAll(heights, z => (float)Math.Max(z, sea));
        float[] fine = HurdzanStyleRenderer.Blur(ground, w, h, 2), broad = HurdzanStyleRenderer.Blur(ground, w, h, 16);
        var above = new double[w * h]; var all = new bool[w * h]; Array.Fill(all, true);
        for (int i = 0; i < above.Length; i++) above[i] = fine[i] - broad[i];
        var found = new List<(double Peak, List<Vec2> Ring)>();
        foreach (var ring in MarchingSquares.Trace(field, above, all, rise))
        {
            if (ring.Count < 8 || Vec2.Distance(ring[0], ring[^1]) > 3 * field.Cell) continue;
            double area = Math.Abs(Geometry.Area(ring)); if (area is < 280 or > 6000) continue;
            double x0 = ring.Min(p => p.X), x1 = ring.Max(p => p.X), z0 = ring.Min(p => p.Z), z1 = ring.Max(p => p.Z), peak = 0; int cells = 0, high = 0;
            for (double x = x0; x <= x1; x += field.Cell)
                for (double z = z0; z <= z1; z += field.Cell)
                {
                    var p = new Vec2(x, z); if (!Geometry.Contains(ring, p)) continue;
                    double v = above[Math.Clamp((int)((z - field.Origin.Z) / field.Cell), 0, h - 1) * w + Math.Clamp((int)((x - field.Origin.X) / field.Cell), 0, w - 1)];
                    cells++; if (v > rise) high++; peak = Math.Max(peak, v);
                }
            if (high * 2 > cells && ring.All(p => Math.Max(Math.Abs(p.X), Math.Abs(p.Z)) < PlotEdge)) found.Add((peak, ring));
        }
        var kept = new List<List<Vec2>>();
        var turf = _layers.Greens.Concat(_layers.Fairways).Where(r => r.Count >= 3).Select(r => (Ring: r, X0: r.Min(p => p.X), X1: r.Max(p => p.X), Z0: r.Min(p => p.Z), Z1: r.Max(p => p.Z))).ToList();
        foreach (var (_, ring) in found.OrderByDescending(f => f.Peak))
        {
            if (kept.Count == most) break;
            if (!ring.Any(p => _layers.DistanceToPlay(p) <= 62) || kept.Any(k => k.Any(a => ring.Any(b => Vec2.Distance(a, b) < 14)))) continue;
            int onTurf = ring.Count(p => turf.Any(t => p.X >= t.X0 && p.X <= t.X1 && p.Z >= t.Z0 && p.Z <= t.Z1 && Geometry.Contains(t.Ring, p)));
            if (onTurf * 4 <= ring.Count) kept.Add(ring);
        }
        return kept;
    }

    /// <summary>The sea on the map. Past the plot's edge the file has no ground, so the water carries on as it left it.</summary>
    SKPath SeaOnPage(PageShapes on, Heightfield plot, double[] heights, double level, out bool any)
    {
        const double smallest = 12000;
        any = false; var none = new SKPath();
        if (OcmPlanRenderer.SeaRings(plot, heights, level).Count == 0) return none;
        var field = OcmPlanRenderer.Ground(_course, Projection, Page, out double[] here);
        var sea = on.MaskOf(OcmPlanRenderer.SeaRings(field, here, level), holes: true).Smooth(1.5);
        // Only water that shows on the plot itself counts. A low spot at the plot's edge would otherwise run on across the page as a channel.
        using var plotEdge = on.Rings([new List<Vec2> { new(-PlotEdge, -PlotEdge), new(PlotEdge, -PlotEdge), new(PlotEdge, PlotEdge), new(-PlotEdge, PlotEdge) }]);
        using var shown = sea.And(on.Boxes(NeatLine)).And(PageMask.Of(Page, plotEdge)).Outline(smallest);
        if (shown.IsEmpty) return none;
        using var whole = sea.Outline(smallest, smallest / 4); var real = Walk(shown, 20).SelectMany(r => r).ToList(); var rings = Walk(whole, 4).ToList();
        float outer = Signed(rings.MaxBy(r => Math.Abs(Signed(r)))!);
        foreach (var ring in rings.Where(r => Signed(r) > 0 == outer > 0))
        {
            using var b = new SKPathBuilder(); b.AddPoly([.. ring], close: true); using var piece = b.Detach();
            if (real.Count(p => piece.Contains(p.X, p.Y)) * 20 < 100) sea = sea.Without(PageMask.Of(Page, piece).Grow(3));
        }
        any = true;
        return sea.Outline(smallest, smallest / 4, 5);
    }

    /// <summary>Single trees near the golfing ground. Where they crowd, one stands for its neighbours, so the marks stay open.</summary>
    List<SKPoint> Trees()
    {
        const float apart = 11; float reach = (float)U(95); var kept = new List<SKPoint>(); var cells = new Dictionary<(int, int), List<SKPoint>>();
        foreach (var (_, p, _) in PlantSpots.On(_course, Projection, _seed + 75, PlantKind.Tree))
        {
            if (!Within(NeatLine, p, -14) || Under(p, 16) || _groundMask.DistanceTo(p) > reach || _greenMask.Has(p)) continue;
            int cx = (int)(p.X / apart), cy = (int)(p.Y / apart);
            bool near = false;
            for (int y = cy - 1; y <= cy + 1 && !near; y++) for (int x = cx - 1; x <= cx + 1 && !near; x++) near = cells.TryGetValue((x, y), out var l) && l.Any(q => SKPoint.Distance(p, q) < apart);
            if (near) continue;
            kept.Add(p); if (!cells.TryGetValue((cx, cy), out var cell)) cells[(cx, cy)] = cell = []; cell.Add(p);
        }
        return kept;
    }

    // ---- what the lettering says ----------------------------------------------------------------------------------

    static readonly string[] Ordinals = ["First", "Second", "Third", "Fourth", "Fifth", "Sixth", "Seventh", "Eighth", "Ninth", "Tenth", "Eleventh", "Twelfth", "Thirteenth", "Fourteenth", "Fifteenth", "Sixteenth", "Seventeenth", "Eighteenth"];

    /// <summary>The hole's name from the Holes card, or "Third Hole" when it has none, as the original calls some of its own.</summary>
    string NameOf(int number) => _o.Holes?.NameOf(number) ?? (number >= 1 && number <= Ordinals.Length ? $"{Ordinals[number - 1]} Hole" : $"Hole {number}");

    public sealed record Distance(int Number, string Name, int Par, int Yards);

    /// <summary>Every hole's name, par and length from the longest tees.</summary>
    public IReadOnlyList<Distance> Table()
    {
        int longest = Math.Max(0, TeeSets.Count(_course) - 1);
        return _holes.Select(h => new Distance(h.Number, NameOf(h.Number), h.Par, (int)Math.Round(h.TeeSetLength(longest) / 0.9144))).ToList();
    }

    /// <summary>A length in miles and yards: "4 miles 633 yards".</summary>
    public static string Miles(int yards)
    {
        static string Count(int n, string one) => $"{n.ToString(CultureInfo.InvariantCulture)} {one}{(n == 1 ? "" : "s")}";
        int miles = yards / 1760, rest = yards % 1760;
        return miles == 0 ? Count(rest, "yard") : rest == 0 ? Count(miles, "mile") : $"{Count(miles, "mile")} {Count(rest, "yard")}";
    }

    string KeyNote() => string.Join(" ", new[]
    {
        _hillocks.Count > 0 ? "The more prominent hillocks are indicated by curved dotted lines." : "",
        _holes.Count > 9 ? "The lines of play are dashed going out and dotted coming home." : "The lines of play are dashed.",
    }.Where(s => s.Length > 0));

    public string DistancesNote()
    {
        int sets = TeeSets.Count(_course); string tees = "";
        if (sets > 1) { tees = TeeSets.Names(_course, _o.Holes?.Tees)[^1].Trim(); tees = $", from the {(tees.EndsWith("tees", StringComparison.OrdinalIgnoreCase) ? tees : tees + " tees")},"; }
        return $"The distances of the holes{tees} are as follows:—";
    }

    public string Closing()
    {
        if (_holes.Count == 0) return "";
        var t = Table();
        return $"which, taken together, gives a {(_holes.Count == 18 ? "full round" : "round")} of {Miles(t.Sum(r => r.Yards))}, par {t.Sum(r => r.Par)}.";
    }

    /// <summary>The small lines at the foot of the scroll: the designer, when there is a credit, and the place.</summary>
    public IReadOnlyList<string> SmallTitles()
    {
        var said = new List<string>();
        if (!string.IsNullOrWhiteSpace(_o.Credit)) said.Add($"Laid out by {_o.Credit.Trim()}");
        string place = string.Join(", ", _o.PlaceLines.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l.Trim()));
        if (place.Length > 0) said.Add(place);
        return said;
    }
}
