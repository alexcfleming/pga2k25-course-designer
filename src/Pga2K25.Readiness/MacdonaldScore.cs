using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.TerrainMap;

namespace Pga2K25.Readiness;

/// <summary>
/// One line of C.B. Macdonald's ideal course table: his weight, the points the course earns on it, what earned them and
/// how Studio measures it. <see cref="Points"/> is null for a line the game sets (soil and turf), which isn't scored.
/// </summary>
public sealed record MacdonaldLine(string Group, string Name, double Weight, double? Points, string Earned, string Rule)
{
    public bool Scored => Points is not null;
    /// <summary>Points over weight, 0–1; null when not scored.</summary>
    public double? Share => Points is { } p ? p / Weight : null;
}

/// <summary>
/// The course scored on C.B. Macdonald's ideal course table (<i>Golf Illustrated</i>, 1907): his weights, Studio's
/// measures. Only the lines the course file can show are scored (61 of his 100 points); the score scales them to 100.
/// </summary>
public sealed record MacdonaldScore(IReadOnlyList<MacdonaldLine> Lines)
{
    public const string Credit = "After C.B. Macdonald's ideal course table, Golf Illustrated, 1907";

    public double Measured => Lines.Where(l => l.Scored).Sum(l => l.Points!.Value);
    public double MeasurableWeight => Lines.Where(l => l.Scored).Sum(l => l.Weight);
    /// <summary>The measured points scaled to 100.</summary>
    public double Score => MeasurableWeight > 0 ? Measured / MeasurableWeight * 100 : 0;
    /// <summary>The three scored lines with the lowest share of their weight, lowest first.</summary>
    public IReadOnlyList<MacdonaldLine> Weakest => Lines.Where(l => l.Scored).OrderBy(l => l.Share).ThenByDescending(l => l.Weight).Take(3).ToList();
}

public static partial class ReadinessChecker
{
    /// <summary>Where Macdonald's 45–60 yd fair green is measured: the same driver stations as the width check.</summary>
    const double MacdonaldWidthMin = 45, MacdonaldWidthMax = 60;

    /// <summary>
    /// Share (0–1) of the undulation line's points for a course's typical ground relief: the median, over the holes, of
    /// the highest minus the lowest ground (ft) within 15 m of points along the line in the landing zone and the last
    /// 100 yds to the green.
    /// </summary>
    public static double UndulationShare(double reliefFeet)
    {
        // Full marks for 4–10 ft of movement; nothing for ground flatter than 1 ft, rising evenly to 4 ft. Above 10 ft
        // the share eases off gently (Macdonald liked bold ground) to half at 20 ft, and never drops below half.
        if (reliefFeet <= 4) return Math.Clamp((reliefFeet - 1) / 3, 0, 1);
        if (reliefFeet <= 10) return 1;
        return Math.Max(0.5, 1 - (reliefFeet - 10) / 20);
    }

    static string Holes(IEnumerable<int> holes) => string.Join(", ", holes);
    static double Clamp01(double v) => Math.Clamp(v, 0, 1);

    /// <summary>Highest minus lowest ground (ft) within <paramref name="radius"/> m of a point, on a 3 m grid.</summary>
    static double LocalRelief(TerrainSurvey survey, Vec2 p, double radius = 15)
    {
        double lo = double.MaxValue, hi = double.MinValue;
        for (double dx = -radius; dx <= radius; dx += 3)
            for (double dz = -radius; dz <= radius; dz += 3)
            {
                if (dx * dx + dz * dz > radius * radius) continue;
                double f = survey.Feet(p + new Vec2(dx, dz));
                lo = Math.Min(lo, f); hi = Math.Max(hi, f);
            }
        return hi - lo;
    }

    /// <summary>
    /// The course on Macdonald's table. Reads the measures and checks the report already made, plus the terrain survey
    /// (ground relief, tee pads) and the greens book analyses (which way each green falls).
    /// </summary>
    internal static MacdonaldScore Macdonald(Inputs inputs, List<HoleMeasures> m, List<TeeSetTotal> sets, List<ReadinessCheck> checks, ReadinessLimits L)
    {
        var lines = new List<MacdonaldLine>();
        var holes = inputs.Holes;
        var survey = inputs.Survey;
        var playing = m.Where(x => x.Par >= 4).ToList();
        double Y(double yards) => yards / YardsPerMetre;

        // 1. Course.
        const string course = "1. Course";
        lines.Add(new(course, "Nature of the soil", 23, null, "Not scored: how the ground plays is set by the game.", ""));
        var relief = new List<(int Hole, double Feet)>();
        foreach (var h in holes)
        {
            var line = new List<Vec2> { BackTee(h) };
            line.AddRange(h.Route.Skip(1));
            double length = line.Zip(line.Skip(1), Vec2.Distance).Sum();
            var at = new List<double>();
            if (h.Par >= 4)
                for (double y = L.LandingHazardFromYards; y <= L.LandingHazardToYards && Y(y) < length; y += 10) at.Add(Y(y));
            for (double d = Math.Max(0, length - Y(100)); d <= length; d += Y(10)) at.Add(d);
            if (at.Count == 0) continue;
            relief.Add((h.Number, Median(at.Select(d => LocalRelief(survey, Along(line, d).Point)))));
        }
        double medRelief = Median(relief.Select(r => r.Feet));
        var flat = relief.Where(r => UndulationShare(r.Feet) < 0.5).Select(r => r.Hole).ToList();
        lines.Add(new(course, "Undulation and hillocks", 22, relief.Count == 0 ? 0 : 22 * UndulationShare(medRelief),
            $"Median ground relief {medRelief:0.0} ft in the landing zones and the last 100 yds to each green" +
                (flat.Count > 0 ? $"; little movement on {Holes(flat)}." : "."),
            "Highest minus lowest ground within 15 m of the line, landing zone and approach, terrain model."));

        // 2. Putting greens.
        const string greens = "2. Putting greens";
        lines.Add(new(greens, "Quality of turf", 10, null, "Not scored: set by the game.", ""));
        var read = m.Where(x => x.GreenReliefFeet is not null).ToList();
        int inRange = read.Count(x => x.GreenReliefFeet >= L.GreenReliefMinFeet && x.GreenReliefFeet <= L.GreenReliefMaxFeet);
        lines.Add(new(greens, "Nature of undulation", 5, read.Count == 0 ? 0 : 5.0 * inRange / read.Count,
            $"{inRange} of {read.Count} greens have {L.GreenReliefMinFeet:0.#}–{L.GreenReliefMaxFeet:0.#} ft of relief.",
            "Share of greens inside the green-relief check's range."));

        var sizes = m.Where(x => !x.GreenEstimated && x.GreenSquareFeet > 0).Select(x => x.GreenSquareFeet).OrderBy(x => x).ToList();
        double spread = sizes.Count < 2 ? 1 : Percentile(sizes, 0.9) / Math.Max(1, Percentile(sizes, 0.1));
        var falls = new HashSet<string>();
        foreach (var a in inputs.Analyses.Values.OfType<GreenAnalysis>())
        {
            var sum = new Vec2(0, 0);
            foreach (var arrow in a.Arrows) sum += arrow.Downhill.Normalized() * arrow.SlopePct;
            if (a.Arrows.Count == 0 || sum.Length / a.Arrows.Count < 0.5) continue;   // under 0.5 % overall: no fall to speak of
            var fall = sum.Normalized();
            double ahead = fall.X * a.Forward.X + fall.Z * a.Forward.Z, side = fall.X * a.Forward.Z - fall.Z * a.Forward.X;
            falls.Add(Math.Abs(ahead) >= Math.Abs(side) ? (ahead > 0 ? "away" : "toward the player") : (side > 0 ? "left" : "right"));
        }
        lines.Add(new(greens, "Variety", 3, 1.5 * Clamp01(spread - 1) + 1.5 * falls.Count / 4.0,
            $"Sizes spread {spread:0.0}× (90th over 10th percentile); greens fall {(falls.Count == 0 ? "no clear way" : string.Join(", ", falls.Order()))}.",
            "Half for size spread (full at 2×), half for how many of the four ways the greens fall."));

        // 3. Bunkers and other hazards.
        const string hazards = "3. Bunkers and other hazards";
        var bunkers = inputs.Hazards.Where(z => z.Kind == "bunker").ToList();
        double greensideM = Y(45), wasteM2 = 1500 / (YardsPerMetre * YardsPerMetre);
        int both = 0;
        foreach (var h in holes.Where(h => h.Par >= 4))
        {
            var line = new List<Vec2> { BackTee(h) };
            line.AddRange(h.Route.Skip(1));
            bool greenside = bunkers.Any(b => b.BoxDistance(h.GreenAnchor) <= greensideM && Geometry.DistanceToEdge(b.Outline, h.GreenAnchor) <= greensideM);
            bool fairway = bunkers.Any(b => b.BoxDistance(h.GreenAnchor) > greensideM && Clearance(line, b.Outline) <= Y(L.LandingHazardReachYards));
            if (greenside && fairway) both++;
        }
        var areas = bunkers.Select(b => Geometry.Area(b.Outline)).Where(a => a > 0).OrderBy(a => a).ToList();
        double bunkerSpread = areas.Count < 2 ? 1 : Percentile(areas, 0.9) / Math.Max(1, Percentile(areas, 0.1));
        bool other = inputs.Hazards.Any(z => z.Kind == "water") || areas.Any(a => a >= wasteM2);
        int fours = holes.Count(h => h.Par >= 4);
        lines.Add(new(hazards, "Nature, size and variety", 4,
            (fours == 0 ? 0 : 2.0 * both / fours) + 1.5 * Clamp01((bunkerSpread - 1) / 5) + (other ? 0.5 : 0),
            $"Greenside and fairway sand on {both} of {fours} par 4s and 5s; bunker sizes spread {bunkerSpread:0.0}×; {(other ? "water or waste in play" : "no water or waste")}.",
            "Half for holes with both greenside and fairway sand, the rest for size spread (full at 6×) and any water or waste."));
        int placed = playing.Count(x => x.LandingHazards.Count > 0);
        lines.Add(new(hazards, "Proper placing", 9, playing.Count == 0 ? 0 : 9.0 * placed / playing.Count,
            $"{placed} of {playing.Count} par 4s and 5s have a hazard within {L.LandingHazardReachYards:0} yds of the line at {L.LandingHazardFromYards:0}–{L.LandingHazardToYards:0} yds.",
            "Share of par 4s and 5s with a hazard in the landing zone."));

        // 4. Length of hole.
        const string lengthGroup = "4. Length of hole";
        int back = sets.Count > 0 ? sets[^1].Total : m.Sum(x => x.Yards);
        double totalPts = back >= L.BackTeeMinYards && back <= L.BackTeeMaxYards ? 2
            : 2 * Clamp01(1 - Math.Min(Math.Abs(back - L.BackTeeMinYards), Math.Abs(back - L.BackTeeMaxYards)) / 500);
        var par4s = m.Where(x => x.Par == 4).ToList();
        double med4 = Median(par4s.Select(x => (double)x.Yards));
        double med4Pts = par4s.Count == 0 ? 2 : 2 * Clamp01((med4 - (L.MedianPar4MinYards - 100)) / 100);
        int short4 = par4s.Count(x => x.Yards < L.ShortPar4Yards);
        double short4Pts = Math.Max(0, 2 - 0.5 * Math.Max(0, short4 - L.MaxShortPar4s));
        var par5s = m.Where(x => x.Par == 5).ToList();
        int min5 = par5s.Count == 0 ? 0 : par5s.Min(x => x.Yards);
        double min5Pts = par5s.Count == 0 ? 2 : 2 * Clamp01((min5 - (L.ShortestPar5MinYards - 100)) / 100);
        lines.Add(new(lengthGroup, "Best length of holes", 8, totalPts + med4Pts + short4Pts + min5Pts,
            $"Total {back:N0} yds ({L.BackTeeMinYards:N0}–{L.BackTeeMaxYards:N0}); median par 4 {med4:0} ({L.MedianPar4MinYards:0}+); " +
                $"{short4} par 4s under {L.ShortPar4Yards:0} (at most {L.MaxShortPar4s}); shortest par 5 {min5} ({L.ShortestPar5MinYards:0}+).",
            "Two points for each of the four length checks, part marks by how close."));
        static double Half(Severity? s) => s switch { null or Severity.Pass or Severity.Info => 2.5, Severity.Warning => 1.25, _ => 0 };
        var range = checks.FirstOrDefault(c => c.Id == "same-par-range");
        var runs = checks.FirstOrDefault(c => c.Id == "same-par");
        lines.Add(new(lengthGroup, "Variety and arrangement of length", 5, Half(range?.Severity) + Half(runs?.Severity),
            $"Same-par range {(range is null || Half(range.Severity) == 2.5 ? "passes" : "needs a look")}; same-par runs {(runs is null || Half(runs.Severity) == 2.5 ? "pass" : "need a look")}.",
            "The same-par range and same-par run checks, half each."));

        // 5–7. Fair green and teeing grounds.
        const string fair = "5–7. Fair green and teeing grounds";
        lines.Add(new(fair, "Quality of turf of fair green", 6, null, "Not scored: set by the game.", ""));
        var widths = playing.Where(x => x.FairwayBuilt)
            .Select(x => (x.Number, Width: x.Stations.Where(s => s.WidthYards is not null).Select(s => s.WidthYards!.Value).ToList()))
            .Where(x => x.Width.Count > 0).ToList();
        var wide = widths.Where(x => Median(x.Width) >= MacdonaldWidthMin && Median(x.Width) <= MacdonaldWidthMax).Select(x => x.Number).ToList();
        lines.Add(new(fair, "Width of fair green, 45–60 yds", 3, widths.Count == 0 ? 0 : 3.0 * wide.Count / widths.Count,
            $"{wide.Count} of {widths.Count} holes are 45–60 yds wide at driver distance{(wide.Count > 0 ? $": {Holes(wide)}" : "")}. The readiness width check keeps its own range ({L.DriverWidthMinYards:0}–{L.DriverWidthMaxYards:0}).",
            $"Share of holes whose median width at {L.DesignDriveMinYards:0}–{L.DesignDriveMaxYards:0} yds is 45–60 yds."));

        var tees = holes.SelectMany(h => h.Tees).ToList();
        int flatTees = tees.Count(t => LocalRelief(survey, t, 4) <= 1.0);
        var walks = new List<double>();
        for (int i = 0; i + 1 < holes.Count; i++)
            if (holes[i + 1].Tees.Count > 0)
                walks.Add(holes[i + 1].Tees.Min(t => Vec2.Distance(holes[i].GreenAnchor, t)) * YardsPerMetre);
        double walk = Median(walks);
        lines.Add(new(fair, "Teeing grounds, close to greens", 2,
            (tees.Count == 0 ? 0 : 1.0 * flatTees / tees.Count) + (walks.Count == 0 ? 0 : Clamp01((150 - walk) / 90)),
            $"{flatTees} of {tees.Count} tees sit on ground within 1 ft over 4 m; median walk from green to next tee {walk:0} yds.",
            "Half for tees on flat ground, half for a median walk under 60 yds (none at 150)."));

        return new MacdonaldScore(lines);
    }

    static ReadinessCheck MacdonaldCheck(MacdonaldScore s) => new("macdonald", "Macdonald score", Severity.Info,
        $"{s.Score:0} of 100: {s.Measured:0.0} of the {s.MeasurableWeight:0} points the course file can show, scaled to 100 (soil and turf are set by the game). " +
            $"Weakest: {string.Join(", ", s.Weakest.Select(l => $"{l.Name.ToLowerInvariant()} {l.Share * 100:0}%"))}.",
        MacdonaldScore.Credit + " · his weights, Studio's measures", []);
}
