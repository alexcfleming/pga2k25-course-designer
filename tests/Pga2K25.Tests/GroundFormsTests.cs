using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.HoleIllustrations;
using Pga2K25.Maps;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>Watson's symbols: mounds, hollows and green swales read from ground built to a known shape.</summary>
[Trait("Area", "Products")]
public class GroundFormsTests
{
    static List<Vec2> Box(double x0, double z0, double x1, double z1) => [new(x0, z0), new(x1, z0), new(x1, z1), new(x0, z1)];
    static List<Vec2> Circle(Vec2 c, double r) => Enumerable.Range(0, 48).Select(i => c + new Vec2(Math.Cos(i * Math.PI / 24), Math.Sin(i * Math.PI / 24)) * r).ToList();

    /// <summary>A straight hole in yards: fairway from 100 to 300, green at 320.</summary>
    static readonly GroundShapes Straight = new()
    {
        Turf = [Box(-15, 100, 15, 300), Circle(new(0, 320), 12)], Greens = [Circle(new(0, 320), 12)], Route = [new(0, 0), new(0, 320)], Tees = [new(0, 0)],
    };

    /// <summary>A smooth bump (or, with a negative height, a bowl) of this many feet, nothing beyond its radius.</summary>
    static double Bump(Vec2 p, Vec2 at, double feet, double radius) => Vec2.Distance(p, at) is var d && d < radius ? feet * (1 + Math.Cos(Math.PI * d / radius)) / 2 : 0;

    static readonly Vec2 Beside = new(28, 200);

    [Theory]
    [InlineData(0)]
    [InlineData(0.05)]   // on ground that climbs 5% up the hole
    public void RoundedRise_BesideTheFairway_IsAMound(double climb)
    {
        var m = Assert.Single(GroundForms.Find(p => p.Z * 3 * climb + Bump(p, Beside, 8, 14), Straight));
        Assert.True(m.Mound);
        Assert.InRange(Vec2.Distance(m.At, Beside), 0, 3);
        Assert.InRange(m.Feet, 4, 8);
        Assert.InRange(m.Long, 12, 30);
        Assert.NotEmpty(m.Ring);
        Assert.All(m.Ring, p => Assert.InRange(Vec2.Distance(p, Beside), 1, 14));
    }

    [Fact]
    public void Bowl_BesideTheFairway_IsAHollowThatDeep()
    {
        var h = Assert.Single(GroundForms.Find(p => Bump(p, Beside, -8, 14), Straight));
        Assert.False(h.Mound);
        Assert.InRange(h.Feet, 6.5, 8);
        Assert.True(Geometry.Contains(h.Ring, Beside));
        Assert.All(h.Ring, p => Assert.InRange(Vec2.Distance(p, Beside), 7, 15));
    }

    public static TheoryData<string> NotAForm => ["level", "tilt", "bank", "slight", "tiny", "ridge", "valley", "bump on a steep hill", "far away", "plateau"];

    [Theory]
    [MemberData(nameof(NotAForm))]
    public void GroundThatFallsOnlyOneWay_OrIsSlight_Long_OrFarAway_IsNeither(string ground)
    {
        Func<Vec2, double> feet = ground switch
        {
            "level" => _ => 0,
            "tilt" => p => p.Z * 0.3 + p.X * 0.1,
            "bank" => p => 10 * Math.Clamp((p.X - 20) / 10, 0, 1),
            "slight" => p => Bump(p, Beside, 2.5, 14),
            "tiny" => p => Bump(p, Beside, 6, 4),
            "ridge" => p => 6 * Math.Max(0, 1 - Math.Abs(p.X - 28) / 8) * Math.Clamp((60 - Math.Abs(p.Z - 200)) / 10, 0, 1),
            "valley" => p => -6 * Math.Max(0, 1 - Math.Abs(p.X - 28) / 8) * Math.Clamp((60 - Math.Abs(p.Z - 200)) / 10, 0, 1),
            "bump on a steep hill" => p => p.X * 1.8 + Bump(p, Beside, 6, 14),
            "far away" => p => Bump(p, new(75, 200), 8, 14),
            "plateau" => p => 12 * Math.Clamp((50 - Vec2.Distance(p, new(0, 200))) / 8, 0, 1),
            _ => throw new ArgumentException(ground),
        };
        Assert.Empty(GroundForms.Find(feet, Straight));
    }

    [Fact]
    public void Bowls_ThatAreBunkersOrPonds_AreNotGrassyHollows()
    {
        double Ground(Vec2 p) => Bump(p, Beside, -8, 14);
        Assert.Empty(GroundForms.Find(Ground, Straight with { Bunkers = [Circle(Beside, 9)] }));
        Assert.Empty(GroundForms.Find(Ground, Straight with { Water = [Circle(Beside, 8)] }));
    }

    [Fact]
    public void RaisedTeesAndGreens_AreNotMounds()
    {
        Assert.Empty(GroundForms.Find(p => Bump(p, new(0, 0), 8, 14), Straight));
        Assert.Empty(GroundForms.Find(p => Bump(p, new(0, 320), 8, 16), Straight));
    }

    // ── the swale: metres, as the greens book keeps a green ──

    static readonly List<Vec2> Green = Circle(new(0, 0), 12);

    static Heightfield Surface(Func<Vec2, double> inches)
    {
        var f = new Heightfield(new(-16, -16), 0.25, 128, 128);
        for (int z = 0; z < 128; z++) for (int x = 0; x < 128; x++) f[x, z] = inches(f.CellCentre(x, z)) * 0.0254;
        return f;
    }

    /// <summary>A trough up the green, this many inches deep and about 5 m across.</summary>
    static double Trough(Vec2 p, double deep) => -deep * Math.Exp(-p.X * p.X / (2 * 1.1 * 1.1));

    [Fact]
    public void TroughThroughAGreen_IsASwale_HighEndFirst()
    {
        var s = GroundForms.Swale(Surface(p => p.Z * 1.0 + Trough(p, 9)), Green);
        Assert.NotNull(s);
        Assert.InRange(s.Inches, 5, 9);
        Assert.InRange(s.Feet, 40, 80);
        Assert.InRange(s.FallInches, 10, 24);
        Assert.True(s.Line[0].Z > s.Line[^1].Z, "water runs from the first point to the last");
        Assert.All(s.Line, p => Assert.InRange(p.X, -1, 1));
    }

    [Fact]
    public void Swale_StopsWhereTheChannelClimbsAgain()
    {
        // Falls from the back to 3 m from the front edge, then climbs.
        var s = GroundForms.Swale(Surface(p => Math.Abs(p.Z + 6) * 1.0 + Trough(p, 9)), Green);
        Assert.NotNull(s);
        Assert.InRange(s.Line[^1].Z, -7.5, -4.5);
    }

    [Theory]
    [InlineData("level")]
    [InlineData("tilt")]
    [InlineData("crown")]
    [InlineData("slight")]
    [InlineData("dimple")]
    [InlineData("gully")]
    public void GreensWithoutAChannel_HaveNoSwale(string shape) => Assert.Null(GroundForms.Swale(Surface(shape switch
    {
        "level" => _ => 0,
        "tilt" => p => p.Z * 1.2,
        "crown" => p => -0.1 * (p.X * p.X + p.Z * p.Z),
        "slight" => p => Trough(p, 2),
        "gully" => p => p.Z + Trough(p, 110),
        _ => p => -9 * Math.Exp(-(p.X * p.X + p.Z * p.Z) / (2 * 1.1 * 1.1)),
    }), Green));

    // ── on the sheets ──

    /// <summary>A hole of its own, so its ground can be reshaped without touching the shared samples.</summary>
    static HoleAnalysis Hole(IllustrationOptions o)
    {
        var course = CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", "features.course")).ReadModel();
        return HoleIllustrationBuilder.Analyze(course, CourseLayers.From(course), course.Holes.Single(h => h.Number == 1), o, HoleIllustrationBuilder.YardageFor(o, new CourseHoles()));
    }

    static Vec2 World(HoleAnalysis a, double right, double along)
    {
        var up = (a.Green - a.BackTee).Normalized();
        return a.BackTee + new Vec2(up.Z, -up.X) * (right * HoleAnalysis.Yard) + up * (along * HoleAnalysis.Yard);
    }

    /// <summary>Levels the ground for 30 yards round a spot, then puts a bump or a bowl there.</summary>
    static void Shape(HoleAnalysis a, Vec2 at, double feet, double radius = 14)
    {
        var f = a.Field!; double level = f.Sample(at);
        for (int z = 0; z < f.Height; z++)
            for (int x = 0; x < f.Width; x++)
            {
                var p = f.CellCentre(x, z); double yards = Vec2.Distance(p, at) / HoleAnalysis.Yard;
                if (yards < 30) f[x, z] = level + Bump(p, at, feet, radius * HoleAnalysis.Yard) * HoleAnalysis.Foot;
            }
    }

    static readonly IllustrationOptions Jones = new() { Look = IllustrationLook.TrentJones }, Sheet = new() { Look = IllustrationLook.Shackelford };

    /// <summary>Clear rough beside hole 1's fairway: no sand, water, rock or trees within 20 yards.</summary>
    static Vec2 ClearSpot(HoleAnalysis a, Func<Vec2, bool>? shown = null)
    {
        var rings = a.Fairways.Concat(a.Greens).Concat(a.Bunkers).Concat(a.Water).Concat(a.Outcrops).Concat(a.Vegetation).Where(r => r.Count > 2).ToList();
        for (double v = 150; v < 380; v += 10)
            foreach (double u in new double[] { -40, 40, -45, 45, -50, 50, -35, 35, -30, 30 })
            {
                var p = World(a, u, v);
                if (shown?.Invoke(p) != false && rings.All(r => !Geometry.Contains(r, p) && Geometry.DistanceToEdge(r, p) > 15 * HoleAnalysis.Yard) && a.Fairways.Any(r => Geometry.DistanceToEdge(r, p) < 25 * HoleAnalysis.Yard)) return p;
            }
        throw new InvalidOperationException("no clear spot beside hole 1");
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void TrentJones_DrawsAMoundInItsPlace_AndTheSameTwice()
    {
        var a = Hole(Jones); var at = ClearSpot(a);
        using var r = new TrentJonesPlateRenderer(Jones);
        bool HasMound(Plate p) => ((TrentJonesPlateRenderer.StripProjection)p.Projection).Mounds.Any(m => Vec2.Distance(World(a, m.At.X, m.At.Z), at) < 4);
        using var before = r.Render(a);
        Assert.False(HasMound(before));
        Shape(a, at, 8);
        using var plate = r.Render(a); using var again = r.Render(a);
        Assert.True(HasMound(plate));
        using SKBitmap was = SKBitmap.FromImage(before.Art), now = SKBitmap.FromImage(plate.Art), twice = SKBitmap.FromImage(again.Art);
        Assert.True(now.GetPixelSpan().SequenceEqual(twice.GetPixelSpan()), "two renders differ");
        // New marks ring the mound, and its top stays as it was.
        int Changed(double from, double to) => Enumerable.Range(0, 720).Count(i =>
        {
            var p = plate.Projection.Pixel(at + new Vec2(Math.Cos(i), Math.Sin(i)) * ((from + (to - from) * (i % 40) / 40) * HoleAnalysis.Yard));
            return was.GetPixel((int)p.X, (int)p.Y) != now.GetPixel((int)p.X, (int)p.Y);
        });
        Assert.True(Changed(5, 11) > 60, $"{Changed(5, 11)} of 720 points changed round the mound");
        Assert.InRange(Changed(0, 2), 0, 20);
    }

    /// <summary>Mounds beside the hole need the ground there; with the narrow page window its heights stopped at the strip's edge.</summary>
    [Fact]
    public void TrentJones_KnowsTheGroundAsFarOutAsTheShackelfordSheet()
    {
        var (jones, sheet) = (Hole(Jones).Field!, Hole(Sheet).Field!);
        Assert.Equal((sheet.Width * sheet.Cell, sheet.Height * sheet.Cell), (jones.Width * jones.Cell, jones.Height * jones.Cell));
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Shackelford_LettersAHollowsDepth()
    {
        var a = Hole(Sheet); Vec2 at;
        using var r = new ShackelfordPlateRenderer(Sheet);
        using (var before = r.Render(a))
        {
            var bare = (ShackelfordLayout)before.Projection; float room = bare.Square * 2.1f;
            Assert.DoesNotContain(bare.Words, w => w.Text == "HOLLOW");
            at = ClearSpot(a, p => SKRect.Inflate(bare.Grid, -room, -room).Contains(bare.Page(p)) && !SKRect.Inflate(bare.Plan, room, room).Contains(bare.Page(p)));
        }
        Shape(a, at, -9, 20);   // wide enough for its words
        using var plate = r.Render(a);
        var layout = (ShackelfordLayout)plate.Projection;
        var h = Assert.Single(layout.Hollows);
        var word = Assert.Single(layout.Words, w => w.Text == "HOLLOW");
        Assert.InRange(SKPoint.Distance(new(word.X, word.Y), layout.Page(at)), 0, 60);
        Assert.Contains(layout.Words, w => w.Text == $"{Math.Round(h.Feet)} FT DEEP");
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Shackelford_PlanShowsASwaleAndItsDepth()
    {
        var a = Hole(Sheet); var g = a.Green3D!; var mid = new Vec2(g.Outline.Average(p => p.X), g.Outline.Average(p => p.Z));
        using var r = new ShackelfordPlateRenderer(Sheet);
        using (var before = r.Render(a)) Assert.DoesNotContain(((ShackelfordLayout)before.Projection).Words, w => w.Text.StartsWith("SWALE"));
        for (int z = 0; z < g.Field.Height; z++)
            for (int x = 0; x < g.Field.Width; x++) { var p = g.Field.CellCentre(x, z) - mid; g.Field[x, z] += (p.Z + Trough(p, 9)) * 0.0254; }
        using var plate = r.Render(a);
        var layout = (ShackelfordLayout)plate.Projection;
        Assert.NotNull(layout.Swale);
        var word = Assert.Single(layout.Words, w => w.Text == $"SWALE {Math.Round(layout.Swale.Inches)} IN");
        Assert.True(layout.Plan.Contains(word.X, word.Y));
    }
}
