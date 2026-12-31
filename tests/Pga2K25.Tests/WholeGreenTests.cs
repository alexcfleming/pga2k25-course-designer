using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using Pga2K25.YardageBook;

namespace Pga2K25.Tests;

/// <summary>The yardage map shows the whole green, however far it runs past its pin.</summary>
[Trait("Area", "Products")]
public class WholeGreenTests
{
    static HoleAnalysis Hole3(YardageOptions o)
    {
        var course = Samples.Cassimbo;
        return HoleAnalysis.Analyze(course, CourseLayers.From(course), course.Holes.Single(h => h.Number == 3), o, 0.45, Samples.Water("cassimbo.course", false, o.Terrain));
    }

    static double Along(HoleAnalysis a, Vec2 p) => (p.X - a.Green.X) * a.Forward.X + (p.Z - a.Green.Z) * a.Forward.Z;

    [Fact]
    public void The_map_reaches_past_the_back_of_a_green_that_runs_beyond_it()
    {
        // The green's own back edge is well past 4 m from the point the page is laid out from.
        var a = Hole3(new YardageOptions { MetresBeyondGreen = 4 });
        double back = a.GreenOutline!.Max(p => Along(a, p)), top = a.Window.Max(p => Along(a, p));
        Assert.True(back > 4, "this green doesn't test it");
        Assert.Equal(back + YardageOptions.PastGreenMetres, top, 3);
    }

    [Fact]
    public void A_green_that_already_fits_leaves_the_page_as_it_was()
    {
        var a = Hole3(new YardageOptions());
        Assert.Equal(32, a.Window.Max(p => Along(a, p)), 3);
    }
}
