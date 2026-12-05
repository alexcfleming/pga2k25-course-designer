using Pga2K25.CourseFormat;
using Pga2K25.HoleIllustrations;
using Pga2K25.Maps;
using Pga2K25.YardageBook;

namespace Pga2K25.Tests;

/// <summary>
/// Which surfaces a hole's plates and pages treat as its own (HoleAnalysis.Foreign holds the rest): one green, the one
/// holding its pin, never a practice green by its tee; and nothing that is mostly another hole's, however near this
/// hole's line it passes.
/// </summary>
[Trait("Area", "Products")]
public class HoleOwnershipTests
{
    static readonly Lazy<CourseLayers> Layers = new(() => CourseLayers.From(Samples.Cassimbo));
    static readonly IllustrationOptions Options = new();

    static HoleAnalysis Analyze(int n) => HoleIllustrationBuilder.Analyze(Samples.Cassimbo, Layers.Value,
        Samples.Cassimbo.Holes.Single(h => h.Number == n), Options, HoleIllustrationBuilder.YardageFor(Options, new CourseHoles()));

    static IReadOnlyList<Vec2> Line(int n)
    {
        var h = Samples.Cassimbo.Holes.Single(x => x.Number == n);
        return [h.Tees.Count > 0 ? h.Tees[^1] : h.Route[0], .. h.Route.Skip(1)];
    }

    static double Distance(Vec2 p, IReadOnlyList<Vec2> line)
    {
        double best = double.MaxValue;
        for (int i = 0; i + 1 < line.Count; i++)
        {
            var d = line[i + 1] - line[i];
            double l2 = d.X * d.X + d.Z * d.Z;
            double t = l2 == 0 ? 0 : Math.Clamp(((p.X - line[i].X) * d.X + (p.Z - line[i].Z) * d.Z) / l2, 0, 1);
            best = Math.Min(best, Vec2.Distance(p, line[i] + d * t));
        }
        return best;
    }

    /// <summary>Cassimbo's practice greens sit 36 and 41 m from holes 10 and 11's back tees; neither is drawn with them.</summary>
    [Trait("Speed", "Slow")]
    [Theory]
    [InlineData(10)]
    [InlineData(11)]
    public void APracticeGreenByTheTeeIsNotTheHoles(int hole)
    {
        var a = Analyze(hole);
        var own = a.Greens.Where(g => !a.Foreign.Contains(g)).ToList();
        Assert.Single(own);
        Assert.True(Geometry.Contains(own[0], a.Green) || own[0].Min(p => Vec2.Distance(p, a.Green)) <= 10, "the own green holds the pin");
        var tee = Line(hole)[0];
        Assert.Contains(a.Greens, g => a.Foreign.Contains(g) && g.Min(p => Vec2.Distance(p, tee)) < 60);
    }

    /// <summary>
    /// Hole 4's fairways pass 12 m from par-3 hole 5's line, but 75-90% of their outline is nearest hole 4's line:
    /// they are hole 4's. Every fairway hole 5 keeps has at least a third of its outline nearer its own line.
    /// </summary>
    [Trait("Speed", "Slow")]
    [Fact]
    public void ANeighboursFairwayNearTheLineStaysTheNeighbours()
    {
        var a = Analyze(5);
        var five = Line(5);
        var four = Line(4);
        double ShareNearerFive(List<Vec2> f) => f.Count(p => Distance(p, five) <= Distance(p, four)) / (double)f.Count;
        var own = a.Fairways.Where(f => !a.Foreign.Contains(f)).ToList();
        Assert.NotEmpty(own);
        Assert.All(own, f => Assert.True(ShareNearerFive(f) >= 1.0 / 3, $"a kept fairway is {ShareNearerFive(f):P0} nearer hole 5"));
        Assert.Contains(a.Fairways, f => a.Foreign.Contains(f) && f.Min(p => Distance(p, five)) <= 15 && ShareNearerFive(f) < 1.0 / 3);
    }
}
