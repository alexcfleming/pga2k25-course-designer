using Pga2K25.CourseFormat;

namespace Pga2K25.YardageBook;

/// <summary>A height along the line of play: yards from the back tee, feet above (+) or below (−) the back tee.</summary>
public sealed record ProfilePoint(int Yards, double Feet);

/// <summary>A fairway width square to the line: its station from the back tee, yards across, and each edge's side of the line (− left, + right).</summary>
public sealed record WidthFact(int Yards, int Width, double LeftEdge, double RightEdge);

/// <summary>
/// A bunker or water hazard near the line, or a chain of them (pieces closer than <see cref="HoleFacts.ChainYards"/>):
/// its side looking from the tee, where it starts and ends along the line from the back tee, how close it comes to the line.
/// </summary>
public sealed record HazardFact(string Kind, string Side, int StartYards, int EndYards, bool CrossesLine, int Pieces, int NearestYards)
{
    public bool IsChain => Pieces > 1;
}

/// <summary>A carry from one tee: the yards to clear a hazard that crosses the line.</summary>
public sealed record CarryFact(string Kind, int StartYards, int CarryYards);

/// <summary>One tee set: its card yards, how far forward of the back tee it sits along the line, its climb to the green, its carries, and any hazard behind it.</summary>
public sealed record TeeFact(string Name, int Yards, int OffsetYards, double ClimbFeet, string Elevation, IReadOnlyList<CarryFact> Carries, IReadOnlyList<HazardFact> Behind);

/// <summary>The green: depth along the line of play, width across it, and the bunkers within <see cref="HoleFacts.GreenBunkerYards"/> of its edge.</summary>
public sealed record GreenFact(int DepthYards, int WidthYards, int Bunkers, IReadOnlyList<string> BunkerSides);

/// <summary>
/// Measurements of one hole worked out from its geometry, for the course book, the hole plates and Studio's checks.
/// Distances are yards along the line of play (back tee → aim points → green), heights feet. Nothing is filled in:
/// what can't be measured is null and listed in <see cref="Quality"/>.
/// </summary>
public sealed record HoleFacts
{
    /// <summary>A hazard counts within this many yards of the line.</summary>
    public const double HazardReachYards = 40;
    /// <summary>Hazards of one kind closer than this join into a chain.</summary>
    public const double ChainYards = 10;
    /// <summary>A bunker this close to the green's edge is one of the green's bunkers.</summary>
    public const double GreenBunkerYards = 10;
    /// <summary>A climb or fall smaller than this reads "level".</summary>
    public const double LevelFeet = 4;
    /// <summary>The profile's spacing.</summary>
    public const int ProfileStepYards = 2;
    /// <summary>The stations fairway widths are given at.</summary>
    public static readonly IReadOnlyList<int> WidthStations = [150, 200, 250, 300, 350];

    public required int Hole { get; init; }
    public required int Par { get; init; }
    public string? Name { get; init; }
    public required int Yards { get; init; }
    public required IReadOnlyList<TeeFact> Tees { get; init; }
    public required IReadOnlyList<ProfilePoint> Profile { get; init; }
    public ProfilePoint? Low { get; init; }
    public ProfilePoint? High { get; init; }
    public int? FairwayStartYards { get; init; }
    public required IReadOnlyList<WidthFact> Widths { get; init; }
    public WidthFact? Narrowest { get; init; }
    public WidthFact? Widest { get; init; }
    public required IReadOnlyList<HazardFact> Hazards { get; init; }
    public GreenFact? Green { get; init; }
    /// <summary>What couldn't be measured, or was measured a fallback way, and why.</summary>
    public required IReadOnlyList<string> Quality { get; init; }

    /// <summary>"climbs 20 feet", "falls 14 feet", or "level" under <see cref="LevelFeet"/>.</summary>
    public static string Phrase(double climbFeet) =>
        Math.Abs(climbFeet) < LevelFeet ? "level" : climbFeet > 0 ? $"climbs {Math.Round(climbFeet):0} feet" : $"falls {Math.Round(-climbFeet):0} feet";

    public static HoleFacts From(HoleAnalysis a, string? name = null)
    {
        const double Yd = HoleAnalysis.Yard, Ft = HoleAnalysis.Foot;
        var quality = new List<string>();
        var frame = new RouteFrame(a.Route);
        double lineYards = frame.LengthMetres / Yd;
        if (a.Route.Count <= 2) quality.Add("Line of play runs straight from the back tee to the green: the hole has no aim points.");

        // Heights, against the back tee.
        var profile = new List<ProfilePoint>();
        ProfilePoint? low = null, high = null;
        if (a.Field is { } field)
        {
            double teeH = field.Sample(a.BackTee);
            for (int y = 0; y <= lineYards; y += ProfileStepYards)
                profile.Add(new ProfilePoint(y, Math.Round((field.Sample(frame.PointAt(y * Yd)) - teeH) / Ft, 1)));
            low = profile.MinBy(p => p.Feet);
            high = profile.MaxBy(p => p.Feet);
        }
        else quality.Add("No terrain model, so no heights.");

        // Hazards near the line, joined into chains.
        var pieces = new List<(string Kind, List<Vec2> Outline)>();
        pieces.AddRange(a.Bunkers.Where(b => b.Count >= 3 && !a.Foreign.Contains(b)).Select(b => ("bunker", b)));
        pieces.AddRange(a.Water.Where(w => w.Count >= 3 && !a.Foreign.Contains(w)).Select(w => ("water", w)));
        pieces.AddRange(a.WaterBodies.Where(b => b.Count > 0 && b[0].Count >= 3 && !a.Foreign.Contains(b[0])).Select(b => ("water", b[0])));
        var near = pieces.Select(p => (p.Kind, p.Outline, Frame: p.Outline.Select(frame.ToFrame).ToList()))
            .Where(p => p.Frame.Any(f => Math.Abs(f.Lat) <= HazardReachYards && f.Along >= -20 && f.Along <= lineYards + 30))
            .ToList();
        var groups = Chains(near.Select(p => (p.Kind, p.Outline)).ToList());
        var hazards = groups.Select(g =>
        {
            var pts = g.SelectMany(i => near[i].Frame).ToList();
            double latMin = pts.Min(f => f.Lat), latMax = pts.Max(f => f.Lat);
            bool crosses = latMin <= 0 && latMax >= 0;
            string side = crosses ? "crossing" : latMax < 0 ? "left" : "right";
            return new HazardFact(near[g[0]].Kind, side, (int)Math.Round(pts.Min(f => f.Along)), (int)Math.Round(pts.Max(f => f.Along)),
                crosses, g.Count, crosses ? 0 : (int)Math.Round(Math.Min(Math.Abs(latMin), Math.Abs(latMax))));
        }).OrderBy(h => h.StartYards).ToList();

        // Tee sets: where each sits along the line, its climb to the green, its carries and anything behind it.
        var tees = a.TeeSets.Select(t =>
        {
            int offset = (int)Math.Round(Math.Max(0, frame.ToFrame(t.Tee).Along));
            double climb = -t.ElevationFt;   // ElevationFt is the tee against the green
            var carries = hazards.Where(h => h.CrossesLine && h.StartYards > offset && h.EndYards - offset >= TeeNotes.MinYards
                                             && h.EndYards < lineYards - 10)
                .Select(h => new CarryFact(h.Kind, h.StartYards - offset, h.EndYards - offset)).ToList();
            var behind = hazards.Where(h => h.EndYards < offset + TeeNotes.MinYards).ToList();
            return new TeeFact(t.Name, t.Yards, offset, Math.Round(climb, 1), Phrase(climb), carries, behind);
        }).ToList();
        if (a.TeeSets.Count == 0) quality.Add("No tee sets.");

        // Fairway: where it starts along the line, widths at the stations, and the narrowest and widest.
        var ownFairways = a.Fairways.Where(f => f.Count >= 3 && !a.Foreign.Contains(f)).ToList();
        int? start = null;
        for (int y = 0; y <= lineYards && ownFairways.Count > 0; y += ProfileStepYards)
            if (ownFairways.Any(f => Geometry.Contains(f, frame.PointAt(y * Yd)))) { start = y; break; }
        WidthFact Fact(WidthLabel w)
        {
            double l = frame.ToFrame(w.Left).Lat, r = frame.ToFrame(w.Right).Lat;
            return new WidthFact(w.StationYards, w.Yards, Math.Round(Math.Min(l, r), 1), Math.Round(Math.Max(l, r), 1));
        }
        var widths = a.WidthsAtStations(WidthStations).Select(Fact).ToList();
        WidthFact? narrowest = null, widest = null;
        if (start is int s0)
        {
            var scan = a.WidthsAtStations(Enumerable.Range(0, 200).Select(i => Math.Max(100, s0) + i * 5).TakeWhile(y => y <= lineYards - 60)).Select(Fact).ToList();
            narrowest = scan.MinBy(w => w.Width);
            widest = scan.MaxBy(w => w.Width);
        }
        else if (a.Hole.Par >= 4) quality.Add("No fairway of this hole's own on the line of play, so no fairway start or widths.");

        // Green: depth along the approach, width across it, and its bunkers.
        GreenFact? green = null;
        if (a.GreenOutline is { Count: >= 3 } outline)
        {
            var into = (a.Route[^1] - a.Route[^2]).Normalized();
            var gf = new RouteFrame([a.Green - into, a.Green]);
            var across = outline.Select(gf.ToFrame).ToList();
            int width = (int)Math.Round(across.Max(f => f.Lat) - across.Min(f => f.Lat));
            var sides = new List<string>();
            foreach (var b in pieces.Where(p => p.Kind == "bunker").Select(p => p.Outline))
            {
                double gap = b.Min(v => Geometry.Contains(outline, v) ? 0 : Geometry.DistanceToEdge(outline, v)) / Yd;
                if (gap > GreenBunkerYards) continue;
                var c = gf.ToFrame(Centroid(b));
                double along = c.Along - gf.LengthMetres / Yd, lat = c.Lat;
                string ns = Math.Abs(along) > Math.Abs(lat) * 0.6 ? (along < 0 ? "front" : "back") : "";
                string ew = Math.Abs(lat) > Math.Abs(along) * 0.6 ? (lat < 0 ? "left" : "right") : "";
                sides.Add((ns + " " + ew).Trim());
            }
            green = new GreenFact(a.GreenDepthYards, width, sides.Count, sides.OrderBy(SideOrder).ToList());
        }
        else quality.Add("No green outline drawn for this hole, so no green depth, width or bunkers.");

        return new HoleFacts
        {
            Hole = a.Hole.Number, Par = a.Hole.Par, Name = name, Yards = a.LengthYards, Tees = tees,
            Profile = profile, Low = low, High = high, FairwayStartYards = start,
            Widths = widths, Narrowest = narrowest, Widest = widest, Hazards = hazards, Green = green, Quality = quality,
        };
    }

    static int SideOrder(string side) => Array.IndexOf(new[] { "front", "front left", "front right", "left", "right", "back left", "back right", "back" }, side) is var i and >= 0 ? i : 99;

    static Vec2 Centroid(IReadOnlyList<Vec2> poly) => new(poly.Average(p => p.X), poly.Average(p => p.Z));

    /// <summary>Pieces of one kind joined while any two are closer than <see cref="ChainYards"/>; each group lists piece indices.</summary>
    static List<List<int>> Chains(List<(string Kind, List<Vec2> Outline)> pieces)
    {
        int n = pieces.Count;
        var parent = Enumerable.Range(0, n).ToArray();
        int Find(int i) => parent[i] == i ? i : parent[i] = Find(parent[i]);
        double reach = ChainYards * HoleAnalysis.Yard;
        for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++)
                if (pieces[i].Kind == pieces[j].Kind && Gap(pieces[i].Outline, pieces[j].Outline) < reach)
                    parent[Find(i)] = Find(j);
        return Enumerable.Range(0, n).GroupBy(Find).Select(g => g.ToList()).ToList();
    }

    static double Gap(List<Vec2> a, List<Vec2> b)
    {
        if (a.Any(p => Geometry.Contains(b, p)) || b.Any(p => Geometry.Contains(a, p))) return 0;
        return Math.Min(a.Min(p => Geometry.DistanceToEdge(b, p)), b.Min(p => Geometry.DistanceToEdge(a, p)));
    }
}
