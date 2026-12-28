using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.Maps;
using Pga2K25.TerrainMap;

namespace Pga2K25.CompareSaves;

/// <summary>The most a hole's ground was raised and lowered within <see cref="SaveComparison.ReachYards"/> of its line, and how much of it changed.</summary>
public sealed record SaveHole(int Number, double RaisedFeet, double LoweredFeet, double SquareYards)
{
    public Vec2 RaisedAt { get; init; }
    public Vec2 LoweredAt { get; init; }
    public bool Changed => SquareYards > 0;
}

/// <summary>The ground under the line of play in both saves, <paramref name="Yards"/> from the back tee.</summary>
public sealed record GroundPoint(double Yards, double BeforeFeet, double AfterFeet);

/// <summary>
/// Two saves of one course: the ground raised and lowered between them in feet, hole by hole, and what else was
/// changed, in words. Both are rebuilt the same way on the same cells, so ground nobody touched comes out the same to
/// the last digit. Heights are Studio's model, not readings from the game.
/// </summary>
public sealed class SaveComparison
{
    /// <summary>Changes smaller than this aren't counted or drawn.</summary>
    public const double LeastFeet = 0.5;
    /// <summary>How far from the line of play still belongs to the hole.</summary>
    public const double ReachYards = 40;
    const double MarginMetres = 120, Yard = 0.9144, Feet = TerrainSurvey.FeetPerMetre, SquareYardsPerSquareMetre = 1.0936133 * 1.0936133;

    /// <summary>Same ground cells as the terrain map, 2 m across.</summary>
    static readonly TerrainMapOptions Ground = new() { Terrain = new() { CellMetres = 2, LargeBrushHardness = 0.3 }, ShowSummits = false, PixelsPerMetre = 1 };

    /// <summary>The later save's ground, water and contours over the window both saves share.</summary>
    public required TerrainSurvey After { get; init; }
    public required CourseModel Before { get; init; }
    /// <summary>The earlier save's ground, on the same cells as <see cref="TerrainSurvey.Field"/>.</summary>
    public required Heightfield BeforeField { get; init; }
    /// <summary>Later minus earlier, in feet, cell by cell. Above zero is raised.</summary>
    public required float[] ChangeFeet { get; init; }
    public required IReadOnlyList<SaveHole> Holes { get; init; }
    /// <summary>Everything that changed, in words: ground, holes, surfaces, water, then planting and objects.</summary>
    public required IReadOnlyList<string> Lines { get; init; }
    public required bool Any { get; init; }

    /// <summary>Compares the earlier save with the later one.</summary>
    public static SaveComparison Of(CourseModel before, CourseModel after)
    {
        CourseLayers layers = CourseLayers.From(after), old = CourseLayers.From(before);
        var (min, max) = Window(layers.Holes.Concat(old.Holes).SelectMany(h => h.Route).ToList());
        var survey = TerrainSurvey.Build(after, Ground, layers, min, max, p => layers.DistanceToPlay(p) <= Ground.CorridorMetres, null);
        double pad = 4 * Ground.Terrain.CellMetres;
        var earlier = TerrainReplay.Build(before, min - new Vec2(pad, pad), max + new Vec2(pad, pad), Ground.Terrain);
        var field = survey.Field;
        var change = new float[field.Values.Length];
        for (int i = 0; i < change.Length; i++) change[i] = (float)((field.Values[i] - earlier.Values[i]) * Feet);

        double cellYards = field.Cell * field.Cell * SquareYardsPerSquareMetre;
        var claimed = new bool[change.Length];
        var holes = layers.Holes.OrderBy(h => h.Hole.Number).Select(h => Measure(h, field, change, claimed, cellYards)).ToList();
        double away = 0;
        for (int i = 0; i < change.Length; i++) if (!claimed[i] && Math.Abs(change[i]) >= LeastFeet) away += cellYards;

        var lines = new List<string>();
        var moved = holes.Where(h => h.Changed).Select(h => h.Number).ToList();
        string elsewhere = away >= 1 ? $"{Round(away):N0} sq yds away from the holes" : "";
        if (moved.Count > 0)
            lines.Add($"The ground changed on {(moved.Count == holes.Count && moved.Count > 2 ? $"all {moved.Count} holes" : HoleList(moved))}{(elsewhere.Length > 0 ? $", and on {elsewhere}" : "")}");
        else if (elsewhere.Length > 0) lines.Add($"The ground changed only on {elsewhere}");
        lines.AddRange(SaveChanges.Holes(before, after));
        lines.AddRange(SaveChanges.Surfaces(before, after, layers, old));
        lines.AddRange(SaveChanges.Water(before, after));
        lines.AddRange(SaveChanges.Objects(before, after));
        bool any = lines.Count > 0;
        if (!any) lines.Add("Nothing changed between these two saves.");
        return new SaveComparison { Before = before, After = survey, BeforeField = earlier, ChangeFeet = change, Holes = holes, Lines = lines, Any = any };
    }

    /// <summary>The holes of both saves with room round them; the whole plot when neither has any.</summary>
    static (Vec2 Min, Vec2 Max) Window(List<Vec2> play)
    {
        double half = Ground.Terrain.PlotHalfMetres;
        if (play.Count == 0) return (new(-half, -half), new(half, half));
        double Low(IEnumerable<double> v) => Math.Max(-half, v.Min() - MarginMetres);
        double High(IEnumerable<double> v) => Math.Min(half, v.Max() + MarginMetres);
        return (new(Low(play.Select(p => p.X)), Low(play.Select(p => p.Z))), new(High(play.Select(p => p.X)), High(play.Select(p => p.Z))));
    }

    static SaveHole Measure(HoleLayout hole, Heightfield field, float[] change, bool[] claimed, double cellYards)
    {
        const double reach = ReachYards * Yard;
        var line = hole.Route;
        int Column(double x) => Math.Clamp((int)((x - field.Origin.X) / field.Cell), 0, field.Width - 1);
        int Row(double z) => Math.Clamp((int)((z - field.Origin.Z) / field.Cell), 0, field.Height - 1);
        int x0 = Column(line.Min(p => p.X) - reach), x1 = Column(line.Max(p => p.X) + reach), z0 = Row(line.Min(p => p.Z) - reach), z1 = Row(line.Max(p => p.Z) + reach);
        double up = 0, down = 0, area = 0;
        Vec2 upAt = default, downAt = default;
        for (int iz = z0; iz <= z1; iz++)
            for (int ix = x0; ix <= x1; ix++)
            {
                int i = iz * field.Width + ix;
                float d = change[i];
                if (Math.Abs(d) < LeastFeet) continue;
                var at = field.CellCentre(ix, iz);
                if (SaveChanges.DistanceTo(line, at) > reach) continue;
                claimed[i] = true;
                area += cellYards;
                if (d > up) { up = d; upAt = at; }
                if (-d > down) { down = -d; downAt = at; }
            }
        return new SaveHole(hole.Hole.Number, up, down, area) { RaisedAt = upAt, LoweredAt = downAt };
    }

    /// <summary>The hole's line in the later save: back tee, aim points, green.</summary>
    public IReadOnlyList<Vec2> LineOf(int hole) => After.Layers.Holes.FirstOrDefault(h => h.Hole.Number == hole)?.Route ?? [];

    /// <summary>The ground under the hole's line in both saves, every two yards.</summary>
    public IReadOnlyList<GroundPoint> Profile(int hole)
    {
        var line = LineOf(hole);
        if (line.Count < 2) return [];
        var points = new List<GroundPoint>();
        void Add(Vec2 at, double metres) => points.Add(new(metres / Yard, (BeforeField.Sample(at) - After.DatumMetres) * Feet, After.Feet(at)));
        double run = 0, next = 0;
        for (int i = 1; i < line.Count; i++)
        {
            double leg = Vec2.Distance(line[i - 1], line[i]);
            for (; next < run + leg; next += 2 * Yard) Add(line[i - 1] + (line[i] - line[i - 1]).Normalized() * (next - run), next);
            run += leg;
        }
        Add(line[^1], run);
        return points;
    }

    /// <summary>Areas over 1,000 to the nearest 100, smaller ones to the nearest 10, tiny ones as they are.</summary>
    public static double Round(double squareYards) => squareYards >= 1000 ? Math.Round(squareYards / 100) * 100 : squareYards >= 100 ? Math.Round(squareYards / 10) * 10 : Math.Round(squareYards);

    /// <summary>"hole 7", "holes 11 and 12", "holes 1, 3 and 5".</summary>
    internal static string HoleList(IReadOnlyList<int> holes) => holes.Count switch
    {
        0 => "ground away from the holes",
        1 => $"hole {holes[0]}",
        _ => $"holes {string.Join(", ", holes.Take(holes.Count - 1))} and {holes[^1]}",
    };
}
