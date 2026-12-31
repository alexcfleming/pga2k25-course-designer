using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.Tests;

[Trait("Area", "Products")]
public class ScorecardMapTests
{
    const string SangomaScrabby = "sangoma-scrabby-2026-11-01.course";

    static CourseModel Cassimbo() => CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "cassimbo.course")).ReadModel();

    [Fact]
    public void Layers_TraceTheKeyFeatures()
    {
        var layers = CourseLayers.From(Cassimbo());

        Assert.Equal(18, layers.Holes.Count);
        Assert.True(layers.Greens.Count >= 18);
        Assert.NotEmpty(layers.Grass);
        Assert.NotEmpty(layers.BunkerBrushes);
        Assert.NotEmpty(layers.WasteBrushes);
        // Routes start at the back tee and end at the green anchor.
        Assert.All(layers.Holes, h =>
        {
            Assert.Equal(h.Hole.Tees[^1], h.Route[0]);
            Assert.Equal(h.Hole.GreenAnchor, h.Route[^1]);
        });
    }

    [Fact]
    public void Projection_RoundTripsRotationAndFitsTheRect()
    {
        var pts = new List<Vec2> { new(0, 0), new(1000, 0), new(1000, 100), new(0, 100) };   // long thin east-west strip
        var portrait = new SKRect(0, 0, 400, 1000);

        double rot = MapProjection.BestRotation(pts, portrait);
        Assert.InRange(Math.Abs(rot - MapProjection.NorthUpRotation), 60, 90);   // turned to run up (or diagonally across) the page
        Assert.True(MapProjection.FitScale(pts, portrait, rot) > 2.4 * MapProjection.FitScale(pts, portrait, 0));

        var proj = MapProjection.Fit(pts, portrait, rot);
        foreach (var p in pts.Select(proj.Map))
        {
            Assert.InRange(p.X, portrait.Left - 0.5f, portrait.Right + 0.5f);
            Assert.InRange(p.Y, portrait.Top - 0.5f, portrait.Bottom + 0.5f);
        }
    }

    [Fact]
    public void Projection_NorthUpKeepsCompassNorthAtTheTop()
    {
        // Game compass: north = -Z, east = -X (fitted from the Cassimbo designer's bearings).
        var pts = new List<Vec2> { new(0, 0), new(100, 200) };
        var proj = MapProjection.Fit(pts, new SKRect(0, 0, 500, 500), MapProjection.NorthUpRotation);
        var north = proj.MapDirection(MapProjection.North);
        var east = proj.MapDirection(new Vec2(-1, 0));
        Assert.Equal(0, north.X, 5);
        Assert.Equal(-1, north.Y, 5);                      // canvas Y points down
        Assert.Equal(1, east.X, 5);                         // east to the right
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void AutoRotation_KeepsNorthInTheUpperHalf()
    {
        var layers = CourseLayers.From(Cassimbo());
        var pts = layers.ExtentPoints().ToList();
        double rot = MapProjection.BestRotation(pts, new SKRect(0, 0, 800, 770));
        var proj = MapProjection.Fit(pts, new SKRect(0, 0, 800, 770), rot);
        Assert.True(proj.MapDirection(MapProjection.North).Y <= 0);
    }

    [Fact]
    public void Hole1_PlaysSouth_AsTheDesignerSheetSays()
    {
        var h = Cassimbo().Holes[0];
        var d = h.Route[1] - h.Tees[^1];
        double bearing = (Math.Atan2(-d.X, -d.Z) * 180 / Math.PI + 360) % 360;   // clockwise from north
        Assert.InRange(bearing, 175 - 20, 175 + 20);                              // sheet: tee bearing 175
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void HolesCard_RoundTripsAndNamesTheTable()
    {
        string dir = Path.Combine(Path.GetTempPath(), "pga2k25-maps-" + Guid.NewGuid().ToString("N"));
        try
        {
            var holes = new CourseHoles { TeeNames = ["Red", "Green", "White", "Blue"] };
            holes.Entry(3).Name = "  Fog Bank ";
            holes.Entry(1).Name = "Cacimbo";
            CourseHolesFile.Save(dir, holes);
            var back = CourseHolesFile.Load(dir);
            Assert.Equal(["Red", "Green", "White", "Blue"], back.Tees);
            Assert.Equal([1, 3], back.Holes.Select(h => h.Hole));
            Assert.Equal("Fog Bank", back.NameOf(3));
            Assert.Null(back.NameOf(2));
            Assert.True(back.HasNames);
            Assert.False(new CourseHoles { TeeNames = ["Red"] }.HasNames);

            // The Plan Sheet's table gains a Name column with names, and is unchanged without.
            string course = Path.Combine(TestPaths.SamplesDir, "cassimbo.course");
            byte[] Draw(CourseHoles h) => File.ReadAllBytes(ScorecardMapBuilder.Build(course, dir, new ScorecardMapOptions { Holes = h },
                [MapThemeKind.PlanSheet], scale: 1).Files[0]);
            var named = Draw(back);
            var plain = Draw(new CourseHoles { TeeNames = back.TeeNames });
            var plainAgain = Draw(new CourseHoles { TeeNames = back.TeeNames, Holes = [new HoleEntry { Hole = 1, GreenNotes = "not a name" }] });
            Assert.NotEqual(named, plain);
            Assert.Equal(plain, plainAgain);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void MergedBunkers_FuseDabsIntoFewerSmoothShapes()
    {
        var layers = CourseLayers.From(Cassimbo());
        var merged = layers.MergedBunkers();
        Assert.NotEmpty(merged);
        Assert.True(merged.Count < layers.BunkerBrushes.Count / 5, $"{merged.Count} shapes from {layers.BunkerBrushes.Count} dabs");
    }

    /// <summary>Its own class so it runs beside the rest of the class (see docs/testing.md).</summary>
    [Trait("Area", "Products")]
    public class BothThemes
    {
        [Trait("Speed", "Slow")]
        [Fact]
        public void Build_WritesBothThemes()
        {
            string dir = Path.Combine(Path.GetTempPath(), "pga2k25-maps-" + Guid.NewGuid().ToString("N"));
            try
            {
                var result = ScorecardMapBuilder.Build(Path.Combine(TestPaths.SamplesDir, "cassimbo.course"), dir,
                    new ScorecardMapOptions(), [MapThemeKind.Vintage, MapThemeKind.Modern], pdf: true, scale: 1);

                Assert.Equal(4, result.Files.Count);
                foreach (var png in result.Files.Where(f => f.EndsWith(".png")))
                {
                    using var bmp = SKBitmap.Decode(png);
                    Assert.Equal(result.Landscape ? (1100, 850) : (850, 1100), (bmp.Width, bmp.Height));
                }
                Assert.All(result.Files.Where(f => f.EndsWith(".pdf")),
                    f => Assert.Equal("%PDF-"u8.ToArray(), File.ReadAllBytes(f).Take(5).ToArray()));
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            }
        }
    }

    [Fact]
    public void Illustrated_IsVintageWithTheLandscape()
    {
        var (v, i) = (MapTheme.Vintage, MapTheme.Illustrated);
        Assert.True(i.Landscape);
        Assert.False(v.Landscape);
        Assert.Equal((v.Background, v.Ink, v.GrassFill, v.GreenFill, v.BunkerFill), (i.Background, i.Ink, i.GrassFill, i.GreenFill, i.BunkerFill));
        Assert.Same(i, MapTheme.For(MapThemeKind.Illustrated));
    }

    static Landscape LandscapeOf(string sample)
    {
        var course = CourseFile.Load(Path.Combine(TestPaths.SamplesDir, sample)).ReadModel();
        var layers = CourseLayers.From(course);
        var rect = new SKRect(40, 40, 794, 810);
        var proj = MapProjection.Fit(layers.ExtentPoints().ToList(), rect, MapProjection.NorthUpRotation);
        return Landscape.Build(course, proj, rect);
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Landscape_Cassimbo_HasSeaLinesBushStippleAndHillsButNoTrees()
    {
        using var l = LandscapeOf("cassimbo.course");
        Assert.NotEmpty(l.WaterLines);     // the sea off the west of the links
        Assert.True(l.Bushes.Count > 1000);
        Assert.Empty(l.Trees);
        Assert.True(l.HasHills);
        Assert.All(l.Hachures, h => Assert.InRange(h.Width, 0.18f, 0.55f));
    }

    [Fact]
    public void Landscape_InlandCourse_HasNoSeaLines()
    {
        // Murray Estate's ground never reaches the sea plane.
        using var l = LandscapeOf("murray-estate.course");
        Assert.Empty(l.WaterLines);
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Build_Illustrated_WritesItsOwnFilesWithTheLandscapeDrawn()
    {
        string dir = Path.Combine(Path.GetTempPath(), "pga2k25-maps-" + Guid.NewGuid().ToString("N"));
        try
        {
            string path = Path.Combine(TestPaths.SamplesDir, "cassimbo.course");
            var result = ScorecardMapBuilder.Build(path, dir, new ScorecardMapOptions(), [MapThemeKind.Vintage, MapThemeKind.Illustrated], pdf: true, scale: 1);
            Assert.Contains(result.Files, f => f.EndsWith("Scorecard Map (Illustrated).png"));
            Assert.Contains(result.Files, f => f.EndsWith("Scorecard Map (Illustrated).pdf"));
            // Same page, less bare parchment: the hachures, bushes and sea lines.
            static int Bare(string png)
            {
                var bg = MapTheme.Vintage.Background;
                using var bmp = SKBitmap.Decode(png);
                return bmp.Pixels.Count(c => Math.Abs(c.Red - bg.Red) + Math.Abs(c.Green - bg.Green) + Math.Abs(c.Blue - bg.Blue) < 6);
            }
            int vintage = Bare(result.Files.Single(f => f.EndsWith("(Vintage).png")));
            int illustrated = Bare(result.Files.Single(f => f.EndsWith("(Illustrated).png")));
            Assert.True(illustrated < vintage * 0.9, $"bare parchment: illustrated {illustrated:N0} px vs vintage {vintage:N0} px");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void BarScaleRatio_IsRealDistanceOverPrintedLength()
    {
        // 100 yd = 3,600 in; drawn 1 in long (100 page units) is 1 : 3,600.
        Assert.Equal(3600, ScorecardMapRenderer.BarScaleRatio(100));
        Assert.Equal(6400, ScorecardMapRenderer.BarScaleRatio(56.5f));
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Build_PlanSheet_IsAlwaysLandscapeWithRedFlights()
    {
        string dir = Path.Combine(Path.GetTempPath(), "pga2k25-maps-" + Guid.NewGuid().ToString("N"));
        try
        {
            string path = Path.Combine(TestPaths.SamplesDir, "cassimbo.course");
            var options = new ScorecardMapOptions { Orientation = PageOrientation.Portrait, Credit = "Test Designer", Location = "Somewhere, Far Away" };
            var result = ScorecardMapBuilder.Build(path, dir, options, [MapThemeKind.PlanSheet], pdf: true, scale: 1);
            Assert.True(result.Landscape);
            Assert.Contains(result.Files, f => f.EndsWith("Scorecard Map (RGD Style 1).pdf"));
            using var bmp = SKBitmap.Decode(result.Files.Single(f => f.EndsWith("Scorecard Map (RGD Style 1).png")));
            Assert.Equal(1100, bmp.Width);
            var red = MapTheme.PlanSheet.RouteColour;
            Assert.True(bmp.Pixels.Count(c => Math.Abs(c.Red - red.Red) + Math.Abs(c.Green - red.Green) + Math.Abs(c.Blue - red.Blue) < 40) > 200);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
    [Fact]
    public void ModernIllustrated_IsModernPaintedIn()
    {
        var (m, mi) = (MapTheme.Modern, MapTheme.ModernIllustrated);
        Assert.Same(mi, MapTheme.For(MapThemeKind.ModernIllustrated));
        Assert.Equal("Modern Illustrated", mi.Name);
        Assert.Equal((m.Ink, m.TitleFonts, m.BodyFonts), (mi.Ink, mi.TitleFonts, mi.BodyFonts));
        Assert.False(mi.Landscape);   // not the engraved landscape: it has its own scenery
    }

    [Fact]
    public void StripTeeSets_AreUpToFiveLongestFirst()
    {
        Assert.Equal([5, 4, 3, 2, 1], ScorecardMapRenderer.StripTeeSets(6));
        Assert.Equal([4, 3, 2, 1, 0], ScorecardMapRenderer.StripTeeSets(5));   // Devil's Perch has five
        Assert.Equal([3, 2, 1, 0], ScorecardMapRenderer.StripTeeSets(4));
        Assert.Equal([1, 0], ScorecardMapRenderer.StripTeeSets(2));
        Assert.Equal([0], ScorecardMapRenderer.StripTeeSets(1));
    }

    [Fact]
    public void Layers_Fairways_AreTheFairwayAreasOnly()
    {
        var course = Cassimbo();
        var layers = CourseLayers.From(course);
        Assert.NotEmpty(layers.Fairways);
        Assert.True(layers.Fairways.Count < layers.Grass.Count);
        Assert.All(layers.Fairways, f => Assert.Contains(f, layers.Grass));
        Assert.Equal(course.SurfaceSplines.Count(s => s.Closed && s.Surface == Surfaces.Fairway && s.Points.Count >= 2) + TurfLines.For(course).Fairway.Count + TurfLines.For(course).Slits.Count, layers.Fairways.Count);
    }

    [Fact]
    public void UnionPath_FillsWhereOppositelyWoundOutlinesOverlap()
    {
        // Two overlapping squares, one drawn round each way. In one path the overlap cancels to a hole, which is
        // how Modern Illustrated painted rough-coloured patches on Sangoma's fairways.
        List<Vec2> a = [new(0, 0), new(20, 0), new(20, 20), new(0, 20)];
        List<Vec2> b = [new(10, 10), new(10, 30), new(30, 30), new(30, 10)];
        var proj = MapProjection.Fit([.. a, .. b], new SKRect(0, 0, 300, 300), 0, padding: 1);
        var mid = proj.Map(new Vec2(15, 15));

        using var builder = new SKPathBuilder();
        proj.AddPolyline(builder, a, true);
        proj.AddPolyline(builder, b, true);
        using var single = builder.Detach();
        Assert.False(single.Contains(mid.X, mid.Y));

        using var union = ScorecardMapRenderer.UnionPath([a, b], proj);
        Assert.True(union.Contains(mid.X, mid.Y));
        Assert.True(union.Contains(proj.Map(new Vec2(5, 5)).X, proj.Map(new Vec2(5, 5)).Y));
        Assert.False(union.Contains(proj.Map(new Vec2(25, 5)).X, proj.Map(new Vec2(25, 5)).Y));
    }

    [PrivateSampleFact(SangomaScrabby)]
    public void ModernIllustrated_SangomaFairwayOverlaps_AreMownFairway()
    {
        var layers = CourseLayers.From(CourseFile.Load(Path.Combine(TestPaths.PrivateDir, SangomaScrabby)).ReadModel());
        var proj = MapProjection.Fit(layers.ExtentPoints().ToList(), new SKRect(0, 0, 3000, 2000), 0);
        using var union = ScorecardMapRenderer.UnionPath(layers.Fairways, proj);
        using var builder = new SKPathBuilder();
        foreach (var f in layers.Fairways) proj.AddPolyline(builder, f, true);
        using var single = builder.Detach();

        // Points inside two fairways at once: some fell in a hole of the one-path fill, none of the union's.
        var overlaps = new List<SKPoint>();
        for (int i = 0; i < layers.Fairways.Count; i++)
            for (int j = i + 1; j < layers.Fairways.Count; j++)
            {
                var (fi, fj) = (layers.Fairways[i], layers.Fairways[j]);
                var box = (MinX: Math.Max(fi.Min(p => p.X), fj.Min(p => p.X)), MaxX: Math.Min(fi.Max(p => p.X), fj.Max(p => p.X)),
                    MinZ: Math.Max(fi.Min(p => p.Z), fj.Min(p => p.Z)), MaxZ: Math.Min(fi.Max(p => p.Z), fj.Max(p => p.Z)));
                for (double x = box.MinX; x < box.MaxX; x += 2)
                    for (double z = box.MinZ; z < box.MaxZ; z += 2)
                        if (Geometry.Contains(fi, new Vec2(x, z)) && Geometry.Contains(fj, new Vec2(x, z))) overlaps.Add(proj.Map(new Vec2(x, z)));
            }
        Assert.NotEmpty(overlaps);
        Assert.Contains(overlaps, q => !single.Contains(q.X, q.Y));
        Assert.All(overlaps, q => Assert.True(union.Contains(q.X, q.Y)));
    }

    static Scenery SceneryOf(string sample)
    {
        var course = CourseFile.Load(Path.Combine(TestPaths.SamplesDir, sample)).ReadModel();
        var layers = CourseLayers.From(course);
        var rect = new SKRect(30, 30, 1070, 640);
        var proj = MapProjection.Fit(layers.ExtentPoints().ToList(), rect, MapProjection.NorthUpRotation);
        return Scenery.Build(course, proj, rect);
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Scenery_Cassimbo_HasTheSeaBushesAndGrassButNoTrees()
    {
        using var s = SceneryOf("cassimbo.course");
        Assert.True(s.HasSea);                // the sea off the west of the links
        Assert.True(s.Bushes.Count > 1000);   // 4,810 placed, plus scatter groups
        Assert.NotEmpty(s.Tufts);
        Assert.Empty(s.Trees);
        Assert.Equal(((int)Math.Ceiling(1040 * 1.5f), (int)Math.Ceiling(610 * 1.5f)), (s.Ground.Width, s.Ground.Height));
    }

    [Fact]
    public void Scenery_MurrayEstate_FillsItsPlantedAreasWithTreesInland()
    {
        // Murray Estate's 371 trees are all in four planted areas, and its ground never reaches the sea plane.
        using var s = SceneryOf("murray-estate.course");
        Assert.False(s.HasSea);
        Assert.InRange(s.Trees.Count, 100, 371);
        Assert.Equal(s.Trees.OrderBy(t => t.At.Y).Select(t => t.At), s.Trees.Select(t => t.At));   // back to front
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Build_ModernIllustrated_IsAlwaysLandscapeWithThePlantingDrawn()
    {
        string dir = Path.Combine(Path.GetTempPath(), "pga2k25-maps-" + Guid.NewGuid().ToString("N"));
        try
        {
            string path = Path.Combine(TestPaths.SamplesDir, "cassimbo.course");
            var options = new ScorecardMapOptions { Orientation = PageOrientation.Portrait, Credit = "Test Designer" };
            var result = ScorecardMapBuilder.Build(path, dir, options, [MapThemeKind.ModernIllustrated], pdf: true, scale: 1);
            Assert.True(result.Landscape);
            Assert.Contains(result.Files, f => f.EndsWith("Scorecard Map (Modern Illustrated).pdf"));
            using var bmp = SKBitmap.Decode(result.Files.Single(f => f.EndsWith("Scorecard Map (Modern Illustrated).png")));
            Assert.Equal((1100, 850), (bmp.Width, bmp.Height));
            static int Near(SKBitmap b, SKColor c) => b.Pixels.Count(p => Math.Abs(p.Red - c.Red) + Math.Abs(p.Green - c.Green) + Math.Abs(p.Blue - c.Blue) < 12);
            Assert.True(Near(bmp, Scenery.Bush) > 2000, "bushes drawn");
            Assert.True(Near(bmp, MapTheme.ModernIllustrated.GreenFill) > 2000, "greens and the table header drawn");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
    [Fact]
    public void RoutingPlan_IsItsOwnTheme()
    {
        var rp = MapTheme.RoutingPlan;
        Assert.Same(rp, MapTheme.For(MapThemeKind.RoutingPlan));
        Assert.Equal("Routing Plan", rp.Name);
        Assert.False(rp.Landscape);   // its own aerial, not the engraved landscape
        Assert.Contains(MapThemeKind.RoutingPlan, Enum.GetValues<MapThemeKind>());   // so the Studio builds it with the others
        Assert.Contains("Beau Welling Design", ScorecardMapRenderer.RoutingPlanStyleCredit);
    }

    [Fact]
    public void RoutedOnly_LeavesOutGolfNoHolePlays()
    {
        // One hole running east; a fairway along it, a green at its end, and a practice area 300 m off.
        var hole = new Hole(1, 4, [new(0, 0), new(300, 0)], [new(0, 0)], [new(300, 0)]);
        List<Vec2> Square(double x, double z, double r) => [new(x - r, z - r), new(x + r, z - r), new(x + r, z + r), new(x - r, z + r)];
        var fairway = Square(150, 0, 20);
        var range = Square(150, 300, 40);
        var layers = new CourseLayers
        {
            Grass = [fairway, range], Greens = [Square(300, 0, 12), Square(150, 320, 10)],
            BunkerAreas = [Square(200, 15, 4), Square(150, 340, 4)], BunkerRibbons = [], BunkerBrushes = [new Disc(new Vec2(250, 10), 2), new Disc(new Vec2(160, 300), 2)],
            WaterAreas = [], WaterRibbons = [], WasteAreas = [], WasteRibbons = [], WasteBrushes = [],
            Paths = [], Roads = [], Holes = [new HoleLayout(hole, hole.Route, hole.Tees[0], new Vec2(1, 0))],
        };
        layers.Fairways.AddRange([fairway, range]);

        var routed = layers.RoutedOnly(40);
        Assert.Equal([fairway], routed.Grass);
        Assert.Equal([fairway], routed.Fairways);
        Assert.Single(routed.Greens);
        Assert.Single(routed.BunkerAreas);
        Assert.Single(routed.BunkerBrushes);
        Assert.Same(layers.Holes, routed.Holes);
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Build_RoutingPlan_IsAlwaysLandscapeOnAGreyAerialWithEveryTeeSet()
    {
        string dir = Path.Combine(Path.GetTempPath(), "pga2k25-maps-" + Guid.NewGuid().ToString("N"));
        try
        {
            string path = Path.Combine(TestPaths.SamplesDir, "cassimbo.course");
            var options = new ScorecardMapOptions { Orientation = PageOrientation.Portrait, Credit = "Test Designer" };
            var result = ScorecardMapBuilder.Build(path, dir, options, [MapThemeKind.RoutingPlan], pdf: true, scale: 1);
            Assert.True(result.Landscape);
            Assert.Contains(result.Files, f => f.EndsWith("Scorecard Map (Routing Plan).pdf"));
            Assert.True(new FileInfo(result.Files.Single(f => f.EndsWith(".pdf"))).Length < 20_000_000, "the PDF stays a shareable size");
            using var bmp = SKBitmap.Decode(result.Files.Single(f => f.EndsWith("Scorecard Map (Routing Plan).png")));
            Assert.Equal((1100, 850), (bmp.Width, bmp.Height));
            static int Grey(SKBitmap b) => b.Pixels.Count(p => Math.Max(p.Red, Math.Max(p.Green, p.Blue)) - Math.Min(p.Red, Math.Min(p.Green, p.Blue)) < 8 && p.Red is > 120 and < 235);
            static int Near(SKBitmap b, SKColor c) => b.Pixels.Count(p => Math.Abs(p.Red - c.Red) + Math.Abs(p.Green - c.Green) + Math.Abs(p.Blue - c.Blue) < 14);
            Assert.True(Grey(bmp) > 100_000, "the land round the golf is a grey aerial");
            // Corridors: light green (the rough fill, and the fairways a touch lighter over it).
            Assert.True(bmp.Pixels.Count(p => p.Green > 200 && p.Green - p.Red is > 8 and < 40 && p.Green - p.Blue > 35) > 20_000, "corridors in light green");
            Assert.True(Near(bmp, MapTheme.RoutingPlan.GreenFill) > 300, "greens drawn");
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Theory]
    [InlineData(MapThemeKind.TravisSketch, "Travis Sketch", "WALTER J. TRAVIS")]
    [InlineData(MapThemeKind.MacKenzieSketch, "MacKenzie Sketch", "Alister MacKenzie")]
    [InlineData(MapThemeKind.HanseDesign, "Hanse Design", "Hanse Golf Course Design")]
    public void ArchitectPlans_AreThemesOfTheirOwnWithAStyleCredit(MapThemeKind kind, string name, string credit)
    {
        Assert.Equal(name, MapTheme.For(kind).Name);
        Assert.Equal(kind, MapTheme.For(kind).Kind);
        Assert.Contains(kind, Enum.GetValues<MapThemeKind>());   // so the Studio offers it with the others
        string styleCredit = kind switch
        {
            MapThemeKind.TravisSketch => ScorecardMapRenderer.TravisStyleCredit,
            MapThemeKind.MacKenzieSketch => ScorecardMapRenderer.MacKenzieStyleCredit,
            _ => ScorecardMapRenderer.HanseStyleCredit,
        };
        Assert.Contains(credit, styleCredit);
        Assert.StartsWith("in the style of", styleCredit, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ArchitectPlans_TheirFontsAreBundledBesideTheApp()
    {
        string dir = Path.Combine(AppContext.BaseDirectory, "fonts", "sketches");
        foreach (var file in new[] { "ArchitectsDaughter-Regular.ttf", "Caveat[wght].ttf", "OldStandard-Bold.ttf", "OldStandard-Regular.ttf", "OldStandard-Italic.ttf", "Macondo-Regular.ttf" })
        {
            Assert.True(File.Exists(Path.Combine(dir, file)), file);
            using var face = SKTypeface.FromFile(Path.Combine(dir, file));
            Assert.NotNull(face);
        }
        foreach (var licence in new[] { "architectsdaughter", "caveat", "oldstandardtt", "macondo" })
            Assert.True(File.Exists(Path.Combine(dir, $"OFL-{licence}.txt")), licence);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void HanseDesign_EveryTeeSetGetsACardThatFitsTheColumn(int sets)
    {
        var (slot, rowH, cardH) = ScorecardMapRenderer.HanseCards(sets);
        Assert.True(cardH + 26 <= slot + 0.5f, $"{sets} cards of {cardH:0} fit slots of {slot:0}");
        Assert.True(rowH >= 4.5f && rowH <= 10.2f);
        Assert.True(slot * sets <= ScorecardMapRenderer.ShortSide - 196 + 0.5f, "the stack stays above the scale");
    }

    /// <summary>The MacKenzie plan, the slowest of the three, in a class of its own so it runs beside them.</summary>
    [Trait("Area", "Products")]
    public class MacKenziePlan
    {
        [Trait("Speed", "Slow")]
        [Fact]
        public void Build_ArchitectPlans_AreLandscapePngAndPdf() => new ArchitectPlans().Build_ArchitectPlans_AreLandscapePngAndPdf(MapThemeKind.MacKenzieSketch);
    }

    /// <summary>Its own class so it runs beside the rest of the class (see docs/testing.md).</summary>
    [Trait("Area", "Products")]
    public class ArchitectPlans
    {
        [Trait("Speed", "Slow")]
        [Theory]
        [InlineData(MapThemeKind.TravisSketch)]
        [InlineData(MapThemeKind.HanseDesign)]
        public void Build_ArchitectPlans_AreLandscapePngAndPdf(MapThemeKind kind)
        {
            string dir = Path.Combine(Path.GetTempPath(), "pga2k25-maps-" + Guid.NewGuid().ToString("N"));
            try
            {
                string path = Path.Combine(TestPaths.SamplesDir, "cassimbo.course");
                var options = new ScorecardMapOptions { Orientation = PageOrientation.Portrait, Credit = "Test Designer" };
                var result = ScorecardMapBuilder.Build(path, dir, options, [kind], pdf: true, scale: 1);
                string name = MapTheme.For(kind).Name;
                Assert.True(result.Landscape);
                string pdf = result.Files.Single(f => f.EndsWith($"Scorecard Map ({name}).pdf"));
                Assert.True(new FileInfo(pdf).Length < 20_000_000, "the PDF stays a shareable size");
                using var bmp = SKBitmap.Decode(result.Files.Single(f => f.EndsWith($"Scorecard Map ({name}).png")));
                Assert.Equal((1100, 850), (bmp.Width, bmp.Height));
                int ink = bmp.Pixels.Count(p => p.Red < 80 && p.Green < 80 && p.Blue < 80);
                int lime = bmp.Pixels.Count(p => p.Green > 190 && p.Green - p.Blue > 70 && p.Red > 160);
                int salmon = bmp.Pixels.Count(p => p.Red > 215 && p.Red - p.Blue > 45 && p.Green is > 160 and < 215);
                if (kind == MapThemeKind.HanseDesign)
                {
                    Assert.True(lime > 40_000, $"painted fairways ({lime})");
                    Assert.True(salmon > 800, $"salmon bunkers ({salmon})");
                }
                else
                {
                    // Pen and ink: black lines on paper, and no colour.
                    Assert.True(ink > 2_500, $"ink drawn ({ink})");
                    Assert.Equal(0, lime);
                    Assert.True(bmp.Pixels.Count(p => Math.Max(p.Red, Math.Max(p.Green, p.Blue)) - Math.Min(p.Red, Math.Min(p.Green, p.Blue)) > 30) < 2_000, "monochrome");
                }
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            }
        }
    }

    /// <summary>
    /// The architect-plan styles fit the map round their title, card and legend boxes: no tee, line of play, green, grass,
    /// bunker or water outline lies under a box, and the property parcel and every bunker near play stay on the sheet.
    /// (Nodens Estate, 18 Nov 2026: boxes sat over holes 1, 2, 4, 5 and 7 and the parcel ran off the page.)
    /// </summary>
    [Theory]
    [InlineData(MapThemeKind.TravisSketch, "murray-estate.course")]
    [InlineData(MapThemeKind.MacKenzieSketch, "murray-estate.course")]
    [InlineData(MapThemeKind.HanseDesign, "murray-estate.course")]
    [InlineData(MapThemeKind.GrassingPlan, "murray-estate.course")]
    [InlineData(MapThemeKind.CuttenMap, "murray-estate.course")]
    [InlineData(MapThemeKind.Thompson, "murray-estate.course")]
    [InlineData(MapThemeKind.MacKenzieSketch, "cassimbo.course")]
    [InlineData(MapThemeKind.GrassingPlan, "cassimbo.course")]
    [InlineData(MapThemeKind.Thompson, "cassimbo.course")]
    public void ArchitectPlans_BoxesClearThePlay_AndTheCourseStaysOnTheSheet(MapThemeKind kind, string file)
    {
        var course = Samples.Course(file);
        var layers = CourseLayers.From(course);
        using var renderer = new ScorecardMapRenderer(new ScorecardMapOptions { Theme = kind, Credit = "Test Designer" });
        var (page, _, map, proj, boxes) = renderer.Layout(course.Name ?? "Test", layers);

        int expected = kind switch { MapThemeKind.TravisSketch => 0, MapThemeKind.HanseDesign => 1, MapThemeKind.Thompson => 2, MapThemeKind.CuttenMap => 5, _ => 3 };
        Assert.Equal(expected, boxes.Count);
        var play = ScorecardMapRenderer.PlayPoints(layers).Select(proj.Map).ToList();
        for (int i = 0; i < boxes.Count; i++)
        {
            var box = boxes[i];
            Assert.True(new SKRect(0, 0, page.Width, page.Height).Contains(box), $"box {i} on the page");
            int under = play.Count(box.Contains);
            Assert.True(under == 0, $"box {i} {box} covers {under} points of play");
            for (int j = i + 1; j < boxes.Count; j++) Assert.False(box.IntersectsWith(boxes[j]), $"boxes {i} and {j} overlap");
        }
        var outside = renderer.FitExtent(layers).Select(proj.Map).Count(q => !SKRect.Inflate(map, 0.5f, 0.5f).Contains(q));
        Assert.Equal(0, outside);
    }

    [Fact]
    public void Travis_TheLegendTitleAndCardSitUnderTheMap()
    {
        using var renderer = new ScorecardMapRenderer(new ScorecardMapOptions { Theme = MapThemeKind.TravisSketch });
        var layers = CourseLayers.From(Samples.Cassimbo);
        var (page, _, map, _, _) = renderer.Layout("Cassimbo", layers);
        Assert.True(map.Top < 40, $"the map starts at the top ({map.Top})");
        Assert.True(page.Height - map.Bottom >= 170, $"room for the band under the map ({page.Height - map.Bottom})");
    }

    [Fact]
    public void RgdStyles_PlanSheetIsRgdStyle1_AndTheGrassingPlanIsRgdStyle2()
    {
        Assert.Equal("RGD Style 1", MapTheme.For(MapThemeKind.PlanSheet).Name);
        Assert.Equal("RGD Style 2", MapTheme.For(MapThemeKind.GrassingPlan).Name);
        Assert.Equal(MapThemeKind.GrassingPlan, MapTheme.For(MapThemeKind.GrassingPlan).Kind);
        Assert.Equal("Inspired by RGD", ScorecardMapRenderer.GrassingStyleCredit);
    }

    /// <summary>Its own class so it runs beside the rest of the class (see docs/testing.md).</summary>
    [Trait("Area", "Products")]
    public class RgdStyle2
    {
        [Trait("Speed", "Slow")]
        [Theory]
        [InlineData(PageOrientation.Auto, true)]       // Cassimbo is wider than tall
        [InlineData(PageOrientation.Portrait, false)]
        public void Build_RgdStyle2_DrawsRoseContoursAndGreenFairwaysEitherWayRound(PageOrientation orientation, bool landscape)
        {
            string dir = Path.Combine(Path.GetTempPath(), "pga2k25-maps-" + Guid.NewGuid().ToString("N"));
            try
            {
                string path = Path.Combine(TestPaths.SamplesDir, "cassimbo.course");
                var options = new ScorecardMapOptions { Orientation = orientation, Credit = "Test Designer" };
                var result = ScorecardMapBuilder.Build(path, dir, options, [MapThemeKind.GrassingPlan], pdf: true, scale: 1);
                Assert.Equal(landscape, result.Landscape);
                string pdf = result.Files.Single(f => f.EndsWith("Scorecard Map (RGD Style 2).pdf"));
                Assert.True(new FileInfo(pdf).Length < 20_000_000, "the PDF stays a shareable size");
                using var bmp = SKBitmap.Decode(result.Files.Single(f => f.EndsWith("Scorecard Map (RGD Style 2).png")));
                Assert.Equal(landscape ? (1100, 850) : (850, 1100), (bmp.Width, bmp.Height));
                // Rose contours (red and blue above green), green fairways (green well above red and blue).
                int rose = bmp.Pixels.Count(p => p.Red - p.Green > 25 && p.Blue - p.Green > 10);
                int green = bmp.Pixels.Count(p => p.Green - p.Red > 25 && p.Green - p.Blue > 40);
                Assert.True(rose > 3_000, $"rose survey contours ({rose})");
                Assert.True(green > 20_000, $"green fairways ({green})");
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            }
        }
    }

    [Fact]
    public void CuttenAndThompson_AreThemesOfTheirOwnWithAStyleCredit()
    {
        Assert.Equal("Cutten Map", MapTheme.For(MapThemeKind.CuttenMap).Name);
        Assert.Equal("Thompson", MapTheme.For(MapThemeKind.Thompson).Name);
        Assert.Equal("IN THE STYLE OF KEITH CUTTEN", ScorecardMapRenderer.CuttenStyleCredit);
        Assert.Contains("STANLEY THOMPSON", ScorecardMapRenderer.ThompsonStyleCredit);
    }

    [Trait("Speed", "Slow")]
    [Theory]
    [InlineData(MapThemeKind.CuttenMap)]
    [InlineData(MapThemeKind.Thompson)]
    public void Build_CuttenAndThompson_DrawTheirPaper(MapThemeKind kind)
    {
        string dir = Path.Combine(Path.GetTempPath(), "pga2k25-maps-" + Guid.NewGuid().ToString("N"));
        try
        {
            string path = Path.Combine(TestPaths.SamplesDir, "cassimbo.course");
            var result = ScorecardMapBuilder.Build(path, dir, new ScorecardMapOptions { Credit = "Test Designer" }, [kind], pdf: true, scale: 1);
            string name = MapTheme.For(kind).Name;
            Assert.True(result.Landscape);   // Cassimbo is wider than tall
            Assert.True(new FileInfo(result.Files.Single(f => f.EndsWith($"Scorecard Map ({name}).pdf"))).Length < 20_000_000, "the PDF stays a shareable size");
            using var bmp = SKBitmap.Decode(result.Files.Single(f => f.EndsWith($"Scorecard Map ({name}).png")));
            Assert.Equal((1100, 850), (bmp.Width, bmp.Height));
            var px = bmp.Pixels;
            if (kind == MapThemeKind.Thompson)
            {
                // Blueprint: mostly deep blue, with chalk-white lines on it.
                Assert.True(px.Count(p => p.Blue > 120 && p.Blue - p.Red > 60) > px.Length / 2, "blueprint blue ground");
                int chalk = px.Count(p => p.Red > 150 && p.Green > 165 && p.Blue > 200);
                Assert.True(chalk > 1_500, $"chalk lines ({chalk})");
            }
            else
            {
                // Parchment: warm sepia everywhere (red over blue), with dark ink lines and the property's burnt edge.
                Assert.True(px.Count(p => p.Red - p.Blue > 25 && p.Red > 150) > px.Length / 2, "sepia paper");
                int ink = px.Count(p => p.Red < 130 && p.Green < 115);
                Assert.True(ink > 1_500, $"ink and the burnt edge ({ink})");
            }
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    static SKBitmap Render(MapThemeKind theme, ScorecardMapOptions options)
    {
        var course = Cassimbo();
        var layers = CourseLayers.From(course);
        using var renderer = new ScorecardMapRenderer(options with { Theme = theme, Holes = new CourseHoles() });
        var (page, _, _) = renderer.Plan(layers);
        var bmp = new SKBitmap((int)page.Width, (int)page.Height);
        using var canvas = new SKCanvas(bmp);
        renderer.Draw(canvas, course.Name, course, layers);
        return bmp;
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Strip_LandscapeMapsSpanThePageWithEveryTeeSetUnderneath()
    {
        // Cassimbo's four tee sets: the strip under a full-width map, a row each (Tee 4 … Tee 1) and Par.
        foreach (var theme in new[] { MapThemeKind.Vintage, MapThemeKind.Modern, MapThemeKind.Illustrated })
        {
            using var bmp = Render(theme, new ScorecardMapOptions { Orientation = PageOrientation.Landscape });
            Assert.Equal((1100, 850), (bmp.Width, bmp.Height));
            // The map reaches the right of the page (no side panel): grass colour near the right margin.
            var grass = MapTheme.For(theme).GrassFill;
            bool Near(SKColor c) => Math.Abs(c.Red - grass.Red) + Math.Abs(c.Green - grass.Green) + Math.Abs(c.Blue - grass.Blue) < 8;
            Assert.Contains(Enumerable.Range(40, 600).SelectMany(y => Enumerable.Range(900, 150).Select(x => bmp.GetPixel(x, y))), Near);
        }
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Strip_PortraitPageKeepsTheStripUnderTheMap()
    {
        using var bmp = Render(MapThemeKind.Vintage, new ScorecardMapOptions { Orientation = PageOrientation.Portrait });
        Assert.Equal((850, 1100), (bmp.Width, bmp.Height));
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Roses_WindRoseIsDrawnOnlyWhenTheCourseHasOne()
    {
        var wind = WindClimate.Generate("west", 270, null, 1, 1, 1);
        using var plain = Render(MapThemeKind.Modern, new ScorecardMapOptions { Orientation = PageOrientation.Landscape });
        using var windy = Render(MapThemeKind.Modern, new ScorecardMapOptions { Orientation = PageOrientation.Landscape, Wind = wind });
        int changed = 0;
        for (int y = 0; y < plain.Height; y++)
            for (int x = 0; x < plain.Width; x++)
                if (plain.GetPixel(x, y) != windy.GetPixel(x, y)) changed++;
        // The wind rose's 170 × 150 panel, and the compass rose moving to the next emptiest corner.
        Assert.InRange(changed, 5_000, 60_000);
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Build_TakesTheWindRoseFromThePlaceCard()
    {
        string dir = Path.Combine(Path.GetTempPath(), "pga2k25-maps-" + Guid.NewGuid().ToString("N"));
        try
        {
            string path = Path.Combine(TestPaths.SamplesDir, "cassimbo.course");
            byte[] Build(string sub)
            {
                var result = ScorecardMapBuilder.Build(path, Path.Combine(dir, sub), new ScorecardMapOptions(), [MapThemeKind.Vintage], scale: 1);
                return File.ReadAllBytes(result.Files[0]);
            }
            var before = Build("none");
            CoursePlaces.Save(Path.Combine(dir, "windy"), new CoursePlace { WindSource = "model", Climate = "west" });
            Assert.NotEqual(before, Build("windy"));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
