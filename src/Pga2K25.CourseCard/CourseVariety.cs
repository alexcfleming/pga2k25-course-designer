using Pga2K25.CourseFormat;
using Pga2K25.TerrainMap;

namespace Pga2K25.CourseCard;

/// <summary>What a hole is compared on. <paramref name="GreenSquareFeet"/> is null where no green is built.</summary>
/// <param name="Bend">Degrees from the tee shot's line to the approach's, + right.</param>
/// <param name="RiseFeet">The green above the back tee.</param>
public sealed record VarietyHole(int Number, string Name, int Par, int Yards, int Bend, int Bearing, double? GreenSquareFeet, double? RiseFeet)
{
    public string BendText => Math.Abs(Bend) < CourseVariety.StraightDegrees ? "straight" : Bend > 0 ? "right" : "left";
}

public sealed record VarietyCourse(string Name, IReadOnlyList<VarietyHole> Holes)
{
    public IReadOnlyList<VarietyPair> Pairs { get; } = CourseVariety.Pairs(Holes);
    /// <summary>How many pairs of holes share a par, so could have been alike.</summary>
    public int SamePar => Holes.GroupBy(h => h.Par).Sum(g => g.Count() * (g.Count() - 1) / 2);
    public string Bends => string.Join(", ", new[] { "straight", "left", "right" }.Select(b => $"{Holes.Count(h => h.BendText == b)} {b}"));
}

/// <summary>One measure of a pair, as text for each hole, and whether the two are close on it.</summary>
public sealed record VarietyMeasure(string Name, string A, string B, bool Alike);

public sealed record VarietyPair(VarietyHole A, VarietyHole B, IReadOnlyList<VarietyMeasure> Measures)
{
    public int Alike => Measures.Count(m => m.Alike);
}

/// <summary>
/// Pairs of holes that feel alike. Two holes of one par are compared on five things, and four that match make a pair.
/// The limits are a first draft to judge by, not a rule from anywhere: they say nothing of bunkers, trees or views.
/// </summary>
public static class CourseVariety
{
    public const int YardsWithin = 25, StraightDegrees = 10, DirectionWithin = 45, RiseWithinFeet = 12, Needed = 4;
    public const double GreenWithin = 0.12;

    public static IReadOnlyList<VarietyPair> Pairs(IReadOnlyList<VarietyHole> holes) =>
        holes.SelectMany((a, i) => holes.Skip(i + 1).Where(b => b.Par == a.Par).Select(b => Compare(a, b))).Where(p => p.Alike >= Needed)
            .OrderByDescending(p => p.Alike).ThenBy(p => p.A.Number).ThenBy(p => p.B.Number).ToList();

    static VarietyPair Compare(VarietyHole a, VarietyHole b)
    {
        int turn = Math.Abs(((a.Bearing - b.Bearing) % 360 + 540) % 360 - 180);
        bool greens = a.GreenSquareFeet is { } ga && b.GreenSquareFeet is { } gb && Math.Abs(ga - gb) <= GreenWithin * Math.Max(ga, gb);
        bool rises = a.RiseFeet is { } ra && b.RiseFeet is { } rb && Math.Abs(ra - rb) <= RiseWithinFeet;
        return new VarietyPair(a, b,
        [
            new("Back tee", $"{a.Yards} yds", $"{b.Yards} yds", Math.Abs(a.Yards - b.Yards) <= YardsWithin),
            new("Bend", a.BendText, b.BendText, a.BendText == b.BendText),
            new("Direction", Bearing(a), Bearing(b), turn <= DirectionWithin),
            new("Green", Green(a), Green(b), greens),
            new("Tee to green", Rise(a), Rise(b), rises),
        ]);
        static string Bearing(VarietyHole h) => $"{(h.Bearing % 360 + 360) % 360}°";
        static string Green(VarietyHole h) => h.GreenSquareFeet is { } g ? $"{g:N0} sq ft" : "not built";
        static string Rise(VarietyHole h) => h.RiseFeet is not { } r ? "not known" : Math.Round(r) == 0 ? "level" : $"{Math.Abs(r):0} ft {(r > 0 ? "up" : "down")}";
    }

    /// <summary>Measures a course file. Hole names come from Holes.json in <paramref name="outputDir"/>.</summary>
    public static VarietyCourse Measure(string coursePath, string outputDir) => Measure(CourseFile.Load(coursePath).ReadModel(outputDir), CourseHolesFile.Load(outputDir));

    public static VarietyCourse Measure(CourseModel course, CourseHoles names)
    {
        if (course.Holes.Count == 0) throw new InvalidDataException("There are no holes on this course yet, so there is nothing to compare.");
        var card = CourseCardData.From(course, null, null, []);
        var survey = TerrainSurvey.Build(course, new TerrainMapOptions { Terrain = new() { CellMetres = 2, LargeBrushHardness = 0.3 }, ShowSummits = false, ShowWater = false });
        return new VarietyCourse(card.CourseName, card.Holes.Select(h => new VarietyHole(h.Number, names.NameOf(h.Number) ?? "", h.Par, h.Yards.Max(), h.Bend, h.TeeBearing,
            card.Greens.For(h.Number) is { Estimated: false } g ? g.SquareFeet : null,
            survey.Holes.FirstOrDefault(r => r.Hole.Number == h.Number)?.ChangeFeet)).ToList());
    }
}
