using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.Maps;

namespace Pga2K25.YardageBook;

public sealed record YardageOptions
{
    /// <summary>
    /// Tee set names (shortest → longest); otherwise the Holes card's, else T1…Tn. Yardages always come from the course file.
    /// </summary>
    public IReadOnlyList<string>? TeeNames { get; init; }

    /// <summary>The Studio's hole entries (Holes.json) for tee and hole names; null reads them from the output folder.</summary>
    public CourseHoles? Holes { get; init; }

    /// <summary>The course's logo set (Logos.json); null reads it from the output folder. Its colour mark leads each page header.</summary>
    public CourseLogoArt? Logos { get; init; }
    public double MetresBehindTee { get; init; } = 22;
    public double MetresBeyondGreen { get; init; } = 32;

    /// <summary>The colours slope is shown in on the pocket book's greens (the greens book's choice).</summary>
    public GreensBook.SlopeColours SlopeColours { get; init; } = GreensBook.SlopeColours.GreenToRed;

    /// <summary>Stretch the window when the green runs further than <see cref="MetresBeyondGreen"/>, to <see cref="PastGreenMetres"/> past its back edge.</summary>
    public bool WholeGreen { get; init; } = true;
    public const double PastGreenMetres = 6;
    /// <summary>
    /// Fairway widths are measured at these distances from the back tee (yards): the lay-up, then the design tee shot's
    /// short, middle and long distances (Principles §12, 300–350 yds). Studio takes them from the course's readiness limits.
    /// </summary>
    public IReadOnlyList<int> WidthStationsYards { get; init; } = [250, 300, 325, 350];

    /// <summary>The width stations for a design tee shot of <paramref name="min"/> to <paramref name="max"/> yds.</summary>
    public static IReadOnlyList<int> StationsFor(double min, double max) =>
        new[] { 250, min, (min + max) / 2, max }.Select(y => (int)Math.Round(y)).Distinct().OrderBy(y => y).ToList();
    public int SpotSpacingYards { get; init; } = 50;
    public double BunkerLabelReachMetres { get; init; } = 40;

    /// <summary>Hazards at least this long along the hole (yards) also get a front-edge number.</summary>
    public int FrontLabelMinLengthYards { get; init; } = 25;

    /// <summary>A gap this long (m, along the line of play) splits one hazard into separately labelled stretches.</summary>
    public double StretchGapMetres { get; init; } = 8;

    /// <summary>Hazard points this close to the line of play are "the crossing"; numbers use only those when any exist.</summary>
    public double CrossingReachMetres { get; init; } = 15;
    public double BunkerMergeMetres { get; init; } = 10;

    /// <summary>Bushes/trees closer than this fuse into one vegetation mass (same closing as bunkers).</summary>
    public double VegetationMergeMetres { get; init; } = 8;

    /// <summary>Canopy radius (m) assumed for a bush at scale 1; trees use 2.5×.</summary>
    public double BushRadiusMetres { get; init; } = 1.6;

    /// <summary>Vegetation masses smaller than this (m²) — roughly a lone bush — are dropped.</summary>
    public double MinVegetationArea { get; init; } = 12;

    /// <summary>Rocks closer than this fuse into one outcrop shape.</summary>
    public double RockMergeMetres { get; init; } = 6;

    /// <summary>In-fairway rocks/vegetation within this distance fuse into one hazard (e.g. a dividing outcrop).</summary>
    public double InPlayMergeMetres { get; init; } = 12;

    /// <summary>A piece with the hole's fairway within this distance (m) on both sides, across the line, divides it and is in play.</summary>
    public double DividerReachMetres { get; init; } = 35;

    /// <summary>In-play hazards smaller than this (m²) are drawn but not given carry numbers.</summary>
    public double MinLabelledHazardArea { get; init; } = 30;
    public TerrainModelOptions Terrain { get; init; } = new() { CellMetres = 0.5 };
    public string Credit { get; init; } = "";

    /// <summary>
    /// A small card on each page with the green as a 3D slab (the greens book's view from the approach, heights ×5) in
    /// the Clubhouse green-to-gold, placed in the corner of the map that keeps clearest of the hole (4.5, off by default).
    /// </summary>
    public bool Green3D { get; init; }

    /// <summary>
    /// Distance arcs from the pin in place of the full circles from the green centre: across the hole only, every 50
    /// yds from 100 to 300, labelled at the end (<see cref="PinArcs"/>; off by default).
    /// </summary>
    public bool PinArcs { get; init; }
}

public sealed record TeeSet(string Name, int Yards, Vec2 Tee, double ElevationFt);
/// <param name="IsFront">True for the front edge of a long hazard (the lay-up number); false for the carry point.</param>
public sealed record BunkerLabel(Vec2 Point, int FromTeeYards, int ToGreenYards, bool IsFront = false);
public sealed record AimPoint(Vec2 Point, int FromTeeYards, int ToGreenYards);
public sealed record WidthLabel(Vec2 Centre, Vec2 Left, Vec2 Right, int Yards, int StationYards);
public sealed record SpotElevation(Vec2 Point, double Feet);

/// <summary>Everything a yardage page needs for one hole, in world coordinates.</summary>
public sealed class HoleAnalysis
{
    public const double Yard = 0.9144, Foot = 0.3048;

    public required Hole Hole { get; init; }
    public required IReadOnlyList<Vec2> Route { get; init; }          // back tee → aim points → green anchor

    /// <summary>The green's contours for the 3D card (<see cref="YardageOptions.Green3D"/>); null when the card is off.</summary>
    public GreenAnalysis? Green3D { get; set; }

    /// <summary>The height of the sea (m), for the looks that draw the coast; set by those that need it, else null.</summary>
    public double? SeaLevelMetres { get; set; }
    public required Vec2 BackTee { get; init; }
    public required Vec2 Green { get; init; }
    public required Vec2 Forward { get; init; }                        // unit, back tee → green
    public required double RotationDegrees { get; init; }              // MapProjection rotation that points Forward up the page
    public required IReadOnlyList<Vec2> Window { get; init; }          // 4 corners (world) of the page view
    public required IReadOnlyList<TeeSet> TeeSets { get; init; }
    public required IReadOnlyList<List<Vec2>> Fairways { get; init; }
    public required IReadOnlyList<List<Vec2>> Rough { get; init; }
    public required IReadOnlyList<List<Vec2>> Greens { get; init; }
    public required List<Vec2>? GreenOutline { get; init; }
    public required IReadOnlyList<List<Vec2>> Bunkers { get; init; }
    public required IReadOnlyList<List<Vec2>> Water { get; init; }

    /// <summary>Ponds and creeks from water planes and painted streams: each body's shores (outer first, then islands; fill even-odd).</summary>
    public required IReadOnlyList<IReadOnlyList<List<Vec2>>> WaterBodies { get; init; }

    /// <summary>Walls round walled water (bunker outlines holding water planes); each is also in <see cref="Water"/>.</summary>
    public IReadOnlyList<List<Vec2>> WaterWalls { get; init; } = [];

    /// <summary>For each of <see cref="WaterWalls"/>, the playing surfaces drawn after it that stay on top of its water.</summary>
    public IReadOnlyList<List<List<Vec2>>> WaterWallOver { get; init; } = [];
    public required IReadOnlyList<Ribbon> Paths { get; init; }
    public required IReadOnlyList<PlacedObject> Scrub { get; init; }
    public required IReadOnlyList<PlacedObject> Trees { get; init; }
    /// <summary>Scatter groups of trees and bushes reaching the page's view; the game picks each plant's spot itself.</summary>
    public IReadOnlyList<PlacedCluster> PlantGroups { get; init; } = [];

    /// <summary>Areas planted with trees or bushes reaching the page's view.</summary>
    public IReadOnlyList<PlacedArea> PlantedAreas { get; init; } = [];
    public required IReadOnlyList<PlacedObject> Rocks { get; init; }

    /// <summary>Bushes and trees fused into smooth vegetation masses (world outlines).</summary>
    public required IReadOnlyList<List<Vec2>> Vegetation { get; init; }

    /// <summary>The trees alone (placed trees, tree groups and planted tree areas) fused the same way, leaving out the bushes.</summary>
    public IReadOnlyList<List<Vec2>> Woods { get; init; } = [];

    /// <summary>Rocks fused into outcrop shapes (world outlines).</summary>
    public required IReadOnlyList<List<Vec2>> Outcrops { get; init; }

    /// <summary>Conifer canopies (placed trees), drawn darker inside the vegetation masses.</summary>
    public IReadOnlyList<Disc> Conifers { get; init; } = [];

    /// <summary>The terrain over the page window, for the relief shading; <see cref="GreenHeightMetres"/> is its 0 ft.</summary>
    public Heightfield? Field { get; init; }
    public double GreenHeightMetres { get; init; }

    /// <summary>Vegetation/outcrop masses that sit in this hole's fairway (drawn strongly, given carries).</summary>
    public required IReadOnlySet<List<Vec2>> InPlay { get; init; }

    /// <summary>Surfaces that belong to another hole's line of play (drawn faded).</summary>
    public required IReadOnlySet<List<Vec2>> Foreign { get; init; }

    /// <summary>Dogleg / lay-up aim points on the line of play.</summary>
    public required IReadOnlyList<AimPoint> AimPoints { get; init; }
    public required IReadOnlyList<BunkerLabel> BunkerLabels { get; init; }

    /// <summary>Why hazards near the hole were or weren't labelled (for tuning; printed with --verbose).</summary>
    public required IReadOnlyList<string> Diagnostics { get; init; }
    public required IReadOnlyList<WidthLabel> Widths { get; init; }
    public required IReadOnlyList<SpotElevation> Spots { get; init; }
    public required int GreenDepthYards { get; init; }
    public required int GreenFrontYards { get; init; }
    public required int GreenBackYards { get; init; }

    public int LengthYards => TeeSets.Count > 0 ? TeeSets[^1].Yards : (int)Math.Round(Hole.RouteLength / Yard);

    public static HoleAnalysis Analyze(CourseModel course, CourseLayers layers, Hole hole, YardageOptions o, double pageAspect,
        WaterMap? inlandWater = null)
    {
        inlandWater ??= course.HasWater ? WaterTracer.Trace(course, o.Terrain) : null;
        var back = hole.Tees.Count > 0 ? hole.Tees[^1] : hole.Route[0];
        var green = hole.GreenAnchor;
        var route = new List<Vec2> { back };
        route.AddRange(hole.Route.Skip(1));
        var fwd = (green - back).Normalized();
        var side = new Vec2(fwd.Z, -fwd.X);
        double rotation = Math.Atan2(fwd.X, fwd.Z) * 180 / Math.PI;   // MapProjection: v = x·sinθ + z·cosθ is "up"

        // View window: along the tee→green axis, widened to the page aspect; centred on the route's lateral spread.
        double along0 = -o.MetresBehindTee, along1 = Vec2.Distance(back, green) + o.MetresBeyondGreen;
        // A green drawn well past its pin would be cut off at the top of the map: the window reaches past its back edge.
        if (o.WholeGreen && course.SurfaceSplines.Where(s => s.Closed && s.Points.Count >= 3 && s.Surface == Surfaces.Green)
                .Select(s => Geometry.SampleSpline(s, 12)).Where(g => Geometry.Contains(g, green)).MinBy(Geometry.Area) is { } own)
            along1 = Math.Max(along1, own.Max(p => Dot(p - back, fwd)) + YardageOptions.PastGreenMetres);
        double halfWidth = (along1 - along0) * pageAspect / 2;
        double lateral = route.Average(p => Dot(p - back, side));
        var origin = back + side * lateral;
        var window = new List<Vec2>
        {
            origin + fwd * along0 - side * halfWidth, origin + fwd * along0 + side * halfWidth,
            origin + fwd * along1 + side * halfWidth, origin + fwd * along1 - side * halfWidth,
        };
        bool InView(Vec2 p, double pad = 10) =>
            Dot(p - origin, fwd) is var a && a >= along0 - pad && a <= along1 + pad &&
            Math.Abs(Dot(p - origin, side)) <= halfWidth + pad;
        bool AnyInView(IReadOnlyList<Vec2> poly) => poly.Any(p => InView(p));

        // Surfaces from the course file.
        List<List<Vec2>> Closed(params int[] surfaces) => course.SurfaceSplines
            .Where(s => s.Closed && s.Points.Count >= 3 && surfaces.Contains(s.Surface))
            .Select(s => Geometry.OneWayRound(Geometry.SampleSpline(s, 12))).Where(AnyInView).ToList();
        var lines = TurfLines.For(course);
        // Fairways keep their spline index for the shared width measure (FairwayArea).
        var fairwaySplines = FairwayArea.Splines(course, 12, Surfaces.Fairway).Where(x => AnyInView(x.Outline)).ToList();
        var fairways = fairwaySplines.Select(x => Geometry.OneWayRound(x.Outline)).Concat(lines.Fairway).Concat(lines.Slits).Where(AnyInView).ToList();
        var rough = lines.HeavyRough.Concat(lines.Rough).Where(AnyInView).Concat(Closed(Surfaces.Rough, Surfaces.HeavyRough)).ToList();
        var greens = Closed(Surfaces.Green);
        // Bunker outlines holding water are water (a carry, a penalty), drawn with their wall.
        var wallsInView = layers.WaterWalls.Select((w, i) => (w, i)).Where(x => AnyInView(x.w)).ToList();
        var walls = wallsInView.Select(x => x.w).ToList();
        var water = walls.ToList();
        var waterBodies = (inlandWater?.Bodies ?? []).Where(b => AnyInView(b.Outline)).ToList();
        var waterShapes = new HashSet<List<Vec2>>(water.Concat(waterBodies.Select(b => b.Outline)), ReferenceEqualityComparer.Instance);
        var greenOutline = greens.Where(g => Geometry.Contains(g, green)).OrderBy(Geometry.Area).FirstOrDefault();
        var bunkers = layers.MergedBunkers(o.BunkerMergeMetres).Where(AnyInView).ToList();
        var paths = layers.TrimToPlay(layers.Paths.Concat(layers.Roads), 45).Where(r => AnyInView(r.Points)).ToList();

        var objects = course.AsPlanted().Where(p => InView(p.Position, 30)).ToList();
        var trees = objects.Where(Landscape.IsTree).ToList();
        var scrub = objects.Where(Landscape.IsBush).ToList();
        var rocks = objects.Where(RockCatalogue.IsRock).ToList();

        // Vegetation: each plant is a canopy disc; nearby canopies fuse into masses, never across fairways/greens.
        // Scatter groups of trees and bushes join as their whole circle, and planted areas as their outline:
        // the game places those plants itself, so the mass is the honest summary.
        static bool Woody(PlantSpecies? plant) => plant?.Kind is PlantKind.Tree or PlantKind.Bush;
        var groups = course.PlacedClusters.Where(c => Woody(c.Species) && InView(c.Centre, 30 + c.Radius)).ToList();
        var plantedAreas = course.PlacedAreas.Where(a => Woody(a.Species) && AnyInView(a.Outline)).ToList();
        var areas = plantedAreas.Select(a => a.Outline).ToList();
        var canopies = scrub.Select(s => new Disc(s.Position, o.BushRadiusMetres * Math.Max(0.5, s.Scale)))
            .Concat(trees.Select(t => new Disc(t.Position, 2.5 * o.BushRadiusMetres * Math.Max(0.5, t.Scale))))
            .Concat(groups.Select(g => new Disc(g.Centre, Math.Max(g.Radius, o.BushRadiusMetres)))).ToList();
        var conifers = trees.Where(t => t.Species?.Form == TreeForm.Conifer)
            .Select(t => new Disc(t.Position, 2.5 * o.BushRadiusMetres * Math.Max(0.5, t.Scale))).ToList();
        var vegetation = canopies.Count == 0 && areas.Count == 0 ? [] : ShapeMerger.Merge(areas, [], canopies,
            closeRadius: o.VegetationMergeMetres / 2, smooth: 1.0,
            keepOut: fairways.Concat(greens).Select(g => (IReadOnlyList<Vec2>)g).ToList(), keepOutReach: 2.5)
            .Where(v => Geometry.Area(v) >= o.MinVegetationArea).ToList();

        static bool IsTree(PlantSpecies? plant) => plant?.Kind == PlantKind.Tree;
        var treeDiscs = trees.Select(t => new Disc(t.Position, 2.5 * o.BushRadiusMetres * Math.Max(0.5, t.Scale)))
            .Concat(groups.Where(g => IsTree(g.Species)).Select(g => new Disc(g.Centre, Math.Max(g.Radius, o.BushRadiusMetres)))).ToList();
        var treeAreas = course.PlacedAreas.Where(a => IsTree(a.Species) && AnyInView(a.Outline)).Select(a => (IReadOnlyList<Vec2>)a.Outline).ToList();
        var woods = treeDiscs.Count == 0 && treeAreas.Count == 0 ? [] : ShapeMerger.Merge(treeAreas, [], treeDiscs,
            closeRadius: o.VegetationMergeMetres / 2, smooth: 1.0,
            keepOut: fairways.Concat(greens).Select(g => (IReadOnlyList<Vec2>)g).ToList(), keepOutReach: 2.5)
            .Where(v => Geometry.Area(v) >= o.MinVegetationArea).ToList();

        // Rocks: each as it shows above the ground (measured shapes, see RockOutlines), merged into outcrop shapes (no keep-out,
        // so an outcrop inside a fairway stays whole). Rocks sunk out of sight are left out.
        var rockShapes = RockOutlines.For(course).Where(r => InView(r.Rock.Position, 30)).Select(r => r.Outline).ToList();
        var outcrops = rockShapes.Count == 0 ? [] : ShapeMerger.Merge(rockShapes, [], [],
            closeRadius: o.RockMergeMetres / 2, smooth: 0.8).Where(v => Geometry.Area(v) >= 4).ToList();

        // Ownership: each surface belongs to the hole whose line of play most of its outline is nearest to.
        var allRoutes = course.Holes.Select(h =>
        {
            var r = new List<Vec2> { h.Tees.Count > 0 ? h.Tees[^1] : h.Route[0] };
            r.AddRange(h.Route.Skip(1));
            return (h.Number, Route: (IReadOnlyList<Vec2>)r);
        }).ToList();
        // Each sampled outline point votes for the hole whose line it is nearest: the winner, and this hole's share.
        (int Winner, double Share) Vote(IReadOnlyList<Vec2> poly)
        {
            int stride = Math.Max(1, poly.Count / 24), total = 0;
            var votes = new Dictionary<int, int>();
            for (int i = 0; i < poly.Count; i += stride, total++)
            {
                var p = poly[i];
                int best = allRoutes.MinBy(r => DistanceToPolyline(p, r.Route)).Number;
                votes[best] = votes.GetValueOrDefault(best) + 1;
            }
            return (votes.MaxBy(v => v.Value).Key, votes.GetValueOrDefault(hole.Number) / (double)Math.Max(1, total));
        }
        // A shape the line of play runs through is always ours, even if it is one big polygon shared with neighbours.
        // One within 15 m of the line is ours unless two thirds of its outline is nearer another hole's line: Cassimbo
        // hole 4's fairways pass 12 m from hole 5's line but are hole 4's. Shapes away from play are put to the vote.
        bool OnOwnLine(List<Vec2> shape)
        {
            for (double d = 0, len = RouteLength(route); d <= len; d += 5)
                if (Geometry.Contains(shape, PointAtDistance(route, d).Point)) return true;
            return false;
        }
        bool NearOwnLine(List<Vec2> shape)
        {
            int stride = Math.Max(1, shape.Count / 60);
            for (int i = 0; i < shape.Count; i += stride)
                if (DistanceToPolyline(shape[i], route) <= 15) return true;
            return false;
        }
        // A hole has one green: the one holding its pin (or within 10 m of it). Any other green is a neighbour's or a
        // practice green, however near this hole's line (Nodens hole 1's practice green, 30 m from its tee line).
        bool OwnGreen(List<Vec2> g) => Geometry.Contains(g, green) || g.Min(p => Vec2.Distance(p, green)) <= 10;
        var greenSet = new HashSet<List<Vec2>>(greens, ReferenceEqualityComparer.Instance);
        var otherGreens = greens.Where(g => !OwnGreen(g)).ToList();
        var ownGreens = greens.Where(OwnGreen).ToList();
        static double Gap(IReadOnlyList<Vec2> shape, IReadOnlyList<Vec2> g) =>
            Geometry.Contains(g, shape[0]) || Geometry.Contains(shape, g[0]) ? 0 : shape.Where((p, i) => i % 4 == 0).Min(p => g.Min(q => Vec2.Distance(p, q)));
        // A shape within 10 m of another green, and nearer it than this hole's green, goes with that green: its apron
        // and bunkers (Nodens hole 1's practice green's fairway and bunker).
        bool WithOtherGreen(List<Vec2> shape)
        {
            var near = otherGreens.Select(g => Gap(shape, g)).DefaultIfEmpty(double.MaxValue).Min();
            if (near > 10) return false;
            return near < ownGreens.Select(g => Gap(shape, g)).DefaultIfEmpty(double.MaxValue).Min();
        }
        bool Ours(List<Vec2> shape)
        {
            if (greenSet.Contains(shape)) return OwnGreen(shape);
            if (OnOwnLine(shape)) return true;
            if (WithOtherGreen(shape)) return false;
            var (winner, share) = Vote(shape);
            return NearOwnLine(shape) ? share > 1.0 / 3 : winner == hole.Number;
        }
        var foreign = new HashSet<List<Vec2>>(ReferenceEqualityComparer.Instance);
        foreach (var shape in fairways.Concat(rough).Concat(greens).Concat(bunkers).Concat(waterShapes))
            if (!Ours(shape)) foreign.Add(shape);
        var ownFairways = fairways.Where(f => !foreign.Contains(f)).ToList();

        // In-play masses: vegetation/outcrops mostly inside this hole's fairway. Scattered pieces are
        // re-merged with a wider closing so a field of rocks and bushes reads as one hazard (a divider).
        bool MostlyInFairway(List<Vec2> m)
        {
            int stride = Math.Max(1, m.Count / 24), inside = 0, total = 0;
            for (int i = 0; i < m.Count; i += stride, total++)
                if (ownFairways.Any(f => Geometry.Contains(f, m[i]))) inside++;
            return total > 0 && inside * 2 >= total;
        }
        // A divider splits the fairway rather than sitting in it: Cassimbo hole 4's island lies between two fairway
        // lobes, and was only "inside" while its weathering apron counted as fairway. So a piece with this hole's
        // fairway on both sides, across the line of play, for most of its outline is in play too.
        bool Divides(List<Vec2> m)
        {
            bool Reaches(Vec2 p, Vec2 dir)
            {
                for (double t = 1; t <= o.DividerReachMetres; t += 1)
                    if (ownFairways.Any(f => Geometry.Contains(f, p + dir * t))) return true;
                return false;
            }
            int stride = Math.Max(1, m.Count / 24), between = 0, total = 0;
            for (int i = 0; i < m.Count; i += stride, total++)
            {
                var along = PointAtDistance(route, ProjectOnto(route, m[i])).Direction;
                var side = new Vec2(-along.Z, along.X);
                if (Reaches(m[i], side) && Reaches(m[i], side * -1)) between++;
            }
            return total > 0 && between * 2 >= total;
        }
        var inPlayPieces = vegetation.Concat(outcrops).Where(m => MostlyInFairway(m) || Divides(m)).ToList();
        vegetation = vegetation.Where(v => !inPlayPieces.Contains(v)).ToList();
        outcrops = outcrops.Where(v => !inPlayPieces.Contains(v)).ToList();
        var hazards = inPlayPieces.Count == 0 ? [] : ShapeMerger.Merge(inPlayPieces.Select(p => (IReadOnlyList<Vec2>)p).ToList(), [], [],
            closeRadius: o.InPlayMergeMetres / 2, smooth: 1.0);
        var inPlay = new HashSet<List<Vec2>>(hazards, ReferenceEqualityComparer.Instance);
        outcrops.AddRange(hazards);   // drawn with the outcrop style; InPlay marks them as strong

        // Terrain over the window (calibrated brush replay), green centre = 0.
        var min = new Vec2(window.Min(p => p.X), window.Min(p => p.Z));
        var max = new Vec2(window.Max(p => p.X), window.Max(p => p.Z));
        var field = TerrainReplay.Build(course, min, max, o.Terrain);
        double greenH = field.Sample(green);
        double Feet(Vec2 p) => (field.Sample(p) - greenH) / Foot;

        // Tee sets: yardage by the game's rule; elevation of each tee relative to the green.
        int sets = Math.Max(1, hole.Tees.Count);
        var teeNames = CourseFormat.TeeSets.Known(course, o.TeeNames ?? o.Holes?.Tees);
        var teeSets = Enumerable.Range(0, sets).Select(i =>
        {
            var tee = hole.Tees.Count > 0 ? hole.Tees[Math.Min(i, hole.Tees.Count - 1)] : back;
            string name = teeNames.ElementAtOrDefault(i) ?? $"T{i + 1}";
            return new TeeSet(name, (int)Math.Round(hole.TeeSetLength(i) / Yard), tee, Feet(tee));
        }).ToList();
        double holeYards = teeSets[^1].Yards;

        // Fairway hazards (own bunkers, water, in-play vegetation/outcrops): label the carry point
        // (farthest from the back tee) with from-tee / to-green yards.
        var labels = new List<BunkerLabel>();
        var diagnostics = new List<string>();
        foreach (var b in bunkers.Concat(waterShapes).Concat(inPlay.Where(h => Geometry.Area(h) >= o.MinLabelledHazardArea)))
        {
            bool isWater = waterShapes.Contains(b);
            string what = inPlay.Contains(b) ? "in-play hazard" : isWater ? "water" : "bunker";
            // A forced carry over water off the tee always gets its numbers; bunkers that close are forward-tee clutter.
            int minCarry = isWater ? 0 : 120, minFront = isWater ? 0 : 100;
            // On a par 3 the tee shot is the approach: water in front of the green keeps its carry number
            // (Sangoma's hole 11 clears its pond 39 yds short of the green).
            int minCarryToGreen = isWater && hole.Par == 3 ? 0 : 40;
            // Only the part of the hazard near the line of play counts (a waste area can sprawl far off-line)...
            // Prefer the part that actually crosses (or hugs) the line of play; fall back to the wider reach.
            var near = b.Where(p => DistanceToPolyline(p, route) <= o.CrossingReachMetres).ToList();
            if (near.Count == 0) near = b.Where(p => DistanceToPolyline(p, route) <= o.BunkerLabelReachMetres).ToList();
            var along = near.Select(p => (Point: p, S: ProjectOnto(route, p))).OrderBy(t => t.S).ToList();
            if (near.Count == 0) continue;
            if (foreign.Contains(b)) { diagnostics.Add($"{what} {Geometry.Area(b):0} m² near play: skipped (belongs to another hole)"); continue; }

            // ...and a hazard that meets the line of play in several places (e.g. a cross-bunker that wraps up
            // to the green) is split into separate stretches along the hole, each with its own numbers.
            var stretches = new List<List<Vec2>> { new() { along[0].Point } };
            for (int i = 1; i < along.Count; i++)
            {
                if (along[i].S - along[i - 1].S > o.StretchGapMetres) stretches.Add([]);
                stretches[^1].Add(along[i].Point);
            }
            // In-play islands are compact: label the whole island once rather than per stretch.
            if (inPlay.Contains(b)) stretches = [b];
            // Water is one sheet between its banks: the near and far shores are one crossing, not two stretches.
            if (isWater) stretches = [along.Select(t => t.Point).ToList()];
            foreach (var part in stretches)
            {
                var carry = part.MaxBy(p => Vec2.Distance(p, back));
                int fromTee = (int)Math.Round(Vec2.Distance(carry, back) / Yard);
                int toGreen = (int)Math.Round(Vec2.Distance(carry, green) / Yard);
                var frontPt = part.MinBy(p => Vec2.Distance(p, back));
                int frontTee = (int)Math.Round(Vec2.Distance(frontPt, back) / Yard);
                int frontGreen = (int)Math.Round(Vec2.Distance(frontPt, green) / Yard);
                bool isLong = fromTee - frontTee >= o.FrontLabelMinLengthYards;

                // Carry: skip forward-tee clutter, greenside stretches, and anything past the green.
                if (fromTee < minCarry || toGreen < minCarryToGreen || fromTee > holeYards - 25)
                    diagnostics.Add($"{what} {Geometry.Area(b):0} m² stretch: carry {fromTee}/{toGreen} filtered (needs tee ≥{minCarry}, green ≥{minCarryToGreen}, tee ≤ {holeYards - 25})");
                else
                {
                    diagnostics.Add($"{what} {Geometry.Area(b):0} m² stretch: carry {fromTee}/{toGreen} labelled");
                    labels.Add(new BunkerLabel(carry, fromTee, toGreen));
                }

                // Long stretches: also the front edge (how far is safe short of it). Kept even when the carry
                // runs up to the green, since the lay-up number is still what a golfer needs.
                if (isLong && frontTee >= minFront && frontGreen >= 40 && frontTee <= holeYards - 25)
                {
                    diagnostics.Add($"{what} {Geometry.Area(b):0} m² stretch: front {frontTee}/{frontGreen} labelled");
                    labels.Add(new BunkerLabel(frontPt, frontTee, frontGreen, IsFront: true));
                }
            }
        }

        // Fairway widths at fixed straight-line distances from the back tee (where that yardage's arc crosses the line
        // of play), edge to edge and square to the line there, the way they're measured in game; bunkers inside the
        // fairway don't cut them short (FairwayArea, shared with Publish readiness and the Hole Data Card). Fairways
        // are grown to the game's edge, about a metre past the drawn spline.
        var widthArea = new FairwayArea(fairwaySplines.Where(x => !foreign.Contains(x.Outline)), [], FairwayArea.GameEdgeMetres);
        var widths = MeasureWidths(widthArea, route, o.WidthStationsYards, holeYards);

        // Spot elevations along the route.
        var spots = new List<SpotElevation>();
        // Offset half a spacing from the width stations so the two label sets don't collide.
        for (int y = 125; y <= holeYards - 40; y += o.SpotSpacingYards)
        {
            var (pt, _) = PointAtDistance(route, y * Yard);
            spots.Add(new SpotElevation(pt, Feet(pt)));
        }

        // Aim points: every intermediate route waypoint (dogleg corner / lay-up target).
        var aims = route.Skip(1).Take(route.Count - 2)
            .Select(p => new AimPoint(p, (int)Math.Round(Vec2.Distance(back, p) / Yard), (int)Math.Round(Vec2.Distance(p, green) / Yard)))
            .ToList();

        // Green front/back along the line of play (last route segment).
        int depth = 0, front = (int)Math.Round(holeYards), backYards = front;
        if (greenOutline is not null)
        {
            var approach = (green - route[^2]).Normalized();
            double lo = greenOutline.Min(p => Dot(p - green, approach)), hi = greenOutline.Max(p => Dot(p - green, approach));
            depth = (int)Math.Round((hi - lo) / Yard);
            front = (int)Math.Round(holeYards + lo / Yard);
            backYards = (int)Math.Round(holeYards + hi / Yard);
        }

        return new HoleAnalysis
        {
            Hole = hole, Route = route, BackTee = back, Green = green, Forward = fwd, RotationDegrees = rotation,
            Window = window, TeeSets = teeSets, Fairways = fairways, Rough = rough, Greens = greens,
            GreenOutline = greenOutline, Bunkers = bunkers, Water = water, Paths = paths,
            WaterBodies = waterBodies.Select(b => b.Shores).ToList(), WaterWalls = walls, WaterWallOver = wallsInView.Select(x => layers.WaterWallOver[x.i]).ToList(),
            Scrub = scrub, Trees = trees, PlantGroups = groups, PlantedAreas = plantedAreas, Rocks = rocks, Vegetation = vegetation, Outcrops = outcrops,
            InPlay = inPlay, Foreign = foreign, AimPoints = aims, BunkerLabels = labels, Diagnostics = diagnostics, Widths = widths, Spots = spots,
            GreenDepthYards = depth, GreenFrontYards = front, GreenBackYards = backYards,
            Conifers = conifers, Woods = woods, Field = field, GreenHeightMetres = greenH,
            WidthArea = widthArea, WidthStationsYards = o.WidthStationsYards,
        };
    }

    /// <summary>The fairway the widths are measured on (this hole's own, other holes' left out).</summary>
    public FairwayArea? WidthArea { get; init; }
    public IReadOnlyList<int> WidthStationsYards { get; init; } = [];

    /// <summary>
    /// The same widths taken from another tee: each station at that straight-line distance from <paramref name="tee"/>,
    /// as the game's measure tool reads from there. <see cref="Widths"/> are from the back tee, as the book prints them.
    /// </summary>
    public IReadOnlyList<WidthLabel> WidthsFrom(Vec2 tee, double teeYards)
    {
        if (WidthArea is null) return Widths;
        var line = new List<Vec2> { tee };
        line.AddRange(Route.Skip(1));
        return MeasureWidths(WidthArea, line, WidthStationsYards, teeYards);
    }

    /// <summary>Widths at any stations from the back tee, measured as <see cref="Widths"/> are (empty without a fairway).</summary>
    public IReadOnlyList<WidthLabel> WidthsAtStations(IEnumerable<int> stations) =>
        WidthArea is null ? [] : MeasureWidths(WidthArea, Route, stations, LengthYards);

    /// <summary>
    /// Edge-to-edge widths square to the line of play, at stations a straight-line distance from the line's first point
    /// (the tee), on holes long enough to land 60 yds short of the green; a run more than 15 yds off the line is no width.
    /// </summary>
    static List<WidthLabel> MeasureWidths(FairwayArea area, IReadOnlyList<Vec2> line, IEnumerable<int> stations, double lineYards)
    {
        var widths = new List<WidthLabel>();
        foreach (int station in stations)
        {
            if (station > lineYards - 60) continue;
            if (area.WidthAt(line, station * Yard) is { } w && w.Gap <= WidthNearLineMetres)
                widths.Add(new WidthLabel((w.Left + w.Right) * 0.5, w.Left, w.Right, (int)Math.Round(Vec2.Distance(w.Left, w.Right) / Yard), station));
        }
        return widths;
    }

    static double Dot(Vec2 a, Vec2 b) => a.X * b.X + a.Z * b.Z;

    /// <summary>Arc-length position along a polyline of the point on it nearest to <paramref name="p"/>.</summary>
    static double ProjectOnto(IReadOnlyList<Vec2> line, Vec2 p)
    {
        double bestD = double.MaxValue, bestS = 0, run = 0;
        for (int i = 1; i < line.Count; i++)
        {
            var a = line[i - 1];
            var ab = line[i] - a;
            double len2 = Dot(ab, ab), len = Math.Sqrt(len2);
            double t = len2 < 1e-12 ? 0 : Math.Clamp(Dot(p - a, ab) / len2, 0, 1);
            double d = Vec2.Distance(p, a + ab * t);
            if (d < bestD) { bestD = d; bestS = run + t * len; }
            run += len;
        }
        return bestS;
    }

    static double RouteLength(IReadOnlyList<Vec2> line)
    {
        double s = 0;
        for (int i = 1; i < line.Count; i++) s += Vec2.Distance(line[i - 1], line[i]);
        return s;
    }

    static (Vec2 Point, Vec2 Direction) PointAtDistance(IReadOnlyList<Vec2> line, double d)
    {
        for (int i = 1; i < line.Count; i++)
        {
            double seg = Vec2.Distance(line[i - 1], line[i]);
            var dir = (line[i] - line[i - 1]).Normalized();
            if (d <= seg || i == line.Count - 1) return (line[i - 1] + dir * Math.Min(d, seg), dir);
            d -= seg;
        }
        return (line[^1], new Vec2(0, 1));
    }

    static double DistanceToPolyline(Vec2 p, IReadOnlyList<Vec2> line)
    {
        double best = double.MaxValue;
        for (int i = 1; i < line.Count; i++)
        {
            var a = line[i - 1];
            var ab = line[i] - a;
            double len2 = Dot(ab, ab);
            double t = len2 < 1e-12 ? 0 : Math.Clamp(Dot(p - a, ab) / len2, 0, 1);
            best = Math.Min(best, Vec2.Distance(p, a + ab * t));
        }
        return best;
    }

    /// <summary>A width is printed only for a fairway within this of the line of play (15 yds, as Publish readiness).</summary>
    const double WidthNearLineMetres = 15 * Yard;
}
