using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;

namespace Pga2K25.Tests;

/// <summary>
/// Links Lowland (a private sample, samples/private/links-lowland-2026-12-08.course): a low links plot whose sea is set by
/// 9 big squares and 49 soft-round flattens of 300–950 m, many dragged along the plot edge, with 75 measure points laid
/// along its shores and at its tees. Every tee and green is on dry ground in game; replaying the big flattens to their
/// full value put seven of them in the sea.
/// </summary>
[Trait("Area", "Water")]
public class LinksLowlandTests
{
    const string File = "links-lowland-2026-12-08.course";
    static readonly Lazy<CourseModel> Course = new(() => Samples.Course(File, privateDir: true));

    /// <summary>Replay minus game height (ft) at every measure point.</summary>
    static List<double> Errors(TerrainModelOptions options)
    {
        var marks = Course.Value.DistanceMarkers;
        var pad = new Vec2(5, 5);
        var f = TerrainReplay.Build(Course.Value, new Vec2(marks.Min(m => m.Position.X), marks.Min(m => m.Position.Z)) - pad,
            new Vec2(marks.Max(m => m.Position.X), marks.Max(m => m.Position.Z)) + pad, options);
        return marks.Select(m => (f.Sample(m.Position) - m.Height) * 3.28084).ToList();
    }

    static double Rms(List<double> e) => Math.Sqrt(e.Average(x => x * x));

    [Trait("Speed", "Slow")]
    [PrivateSampleFact(File)]
    public void Replay_MatchesTheShoreMeasurePoints()
    {
        var e = Errors(new TerrainModelOptions { CellMetres = 1 });
        Assert.True(Rms(e) < 1.2, $"RMS {Rms(e):0.00} ft");                            // 0.79 ft
        Assert.InRange(e.Average(), -1, 1);                                             // +0.5 ft
        var full = Errors(new TerrainModelOptions { CellMetres = 1, FlattenReachMaxScale = null });
        Assert.True(Rms(full) > 5, $"RMS {Rms(full):0.00} ft with every flatten reaching its value");   // 6.7 ft, 6.2 ft low
    }

    [Trait("Speed", "Slow")]
    [PrivateSampleFact(File)]
    public void EveryTeeAndGreen_IsAboveTheSea()
    {
        var f = TerrainReplay.Build(Course.Value, new Vec2(-1000, -1000), new Vec2(1000, 1000), new TerrainModelOptions { CellMetres = 2 });
        double sea = TerrainReplay.DetectSeaLevel(Course.Value);
        var wet = Course.Value.Holes.SelectMany(h => new[] { ($"{h.Number} tee", h.Route[0]), ($"{h.Number} green", h.Route[^1]) })
            .Where(p => f.Sample(p.Item2) <= sea + 0.3).Select(p => p.Item1).ToList();
        Assert.Empty(wet);   // seven were at or under the sea, on holes 3, 5, 6, 7 and 17
    }
}
