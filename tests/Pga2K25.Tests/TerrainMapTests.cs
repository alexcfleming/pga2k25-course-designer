using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.TerrainMap;
using SkiaSharp;

namespace Pga2K25.Tests;

[Trait("Area", "Products")]
public class TerrainMapTests
{
    static readonly string SaganPath = Path.Combine(TestPaths.SamplesDir, "sagan-khushun.course");
    static readonly Lazy<CourseModel> Course = new(() => CourseFile.Load(SaganPath).ReadModel());

    // A coarse raster keeps these quick; the default settings are exercised by the build test.
    static TerrainSurvey Survey(TerrainMapOptions? o = null) =>
        TerrainSurvey.Build(Course.Value, o ?? new TerrainMapOptions { Terrain = new TerrainMapOptions().Terrain with { CellMetres = 2 } });

    [Theory]
    [InlineData(40, 60, 1)]
    [InlineData(100, 60, 2)]
    [InlineData(213, 60, 5)]
    [InlineData(751, 60, 20)]
    public void ChooseInterval_PicksSmallestNiceStepThatFits(double relief, int levels, double expected) =>
        Assert.Equal(expected, TerrainSurvey.ChooseInterval(relief, levels));

    [Trait("Speed", "Slow")]
    /// <summary>Studio's live map draws the sheet in two layers; laid together they are the printed sheet, dot for dot.</summary>
    [Fact]
    public void TheLiveMapsTwoLayers_MakeThePrintedSheet()
    {
        var options = new TerrainMapOptions { PixelsPerMetre = 0.5 };
        var survey = TerrainSurvey.Build(Course.Value, options);
        using var renderer = new TerrainMapRenderer(options);
        var size = renderer.PageSize(survey);
        byte[] Pixels(Action<SkiaSharp.SKCanvas> draw)
        {
            using var bitmap = new SkiaSharp.SKBitmap(size.Width, size.Height);
            using (var canvas = new SkiaSharp.SKCanvas(bitmap)) draw(canvas);
            return bitmap.Bytes;
        }
        var whole = Pixels(c => renderer.Draw(c, survey));
        Assert.Equal(whole, Pixels(c => { renderer.DrawGround(c, survey); renderer.DrawOverlay(c, survey); }));

        var ground = Pixels(c => renderer.DrawGround(c, survey));
        Assert.NotEqual(whole, ground);
        Pixels(c => renderer.DrawOverlay(c, survey, 180));
        Assert.Equal(whole, Pixels(c => renderer.Draw(c, survey)));   // a turned overlay leaves nothing behind in the renderer
    }

    [Fact]
    public void ZeroMargin_StillKeepsEveryGreenSiteAndTeeOnTheSheet()
    {
        // Scrabby's Sangoma map at a margin of 0 cut green sites in half at the sheet's edge.
        var o = new TerrainMapOptions { MarginMetres = 0, Terrain = new TerrainMapOptions().Terrain with { CellMetres = 4 } };
        var s = Survey(o);
        double r = o.GreenSiteRadiusMetres + o.MinMarginMetres - 4;   // less a cell for the raster's snapping
        foreach (var h in Course.Value.Holes)
        {
            var g = h.Route[^1];
            Assert.True(g.X - r >= s.Min.X && g.X + r <= s.Max.X && g.Z - r >= s.Min.Z && g.Z + r <= s.Max.Z, $"hole {h.Number} green site");
            Assert.All(h.Tees, t => Assert.True(t.X - o.MinMarginMetres + 4 >= s.Min.X && t.X + o.MinMarginMetres - 4 <= s.Max.X));
        }

        // The default margin already holds them: the sheet is the routing plus 150 m, as before.
        var d = Survey(o with { MarginMetres = 150 });
        var pts = Course.Value.Holes.SelectMany(h => h.Route.Concat(h.Tees)).ToList();
        Assert.Equal(pts.Min(p => p.X) - 150, d.Min.X, 4.0);
        Assert.Equal(pts.Max(p => p.Z) + 150, d.Max.Z, 4.0);
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Survey_RoutesEveryHoleWithScorecardYards()
    {
        var s = Survey();
        Assert.Equal(18, s.Holes.Count);
        foreach (var h in s.Holes)
        {
            Assert.Equal((int)Math.Round(h.Hole.TeeSetLength(h.Hole.Tees.Count - 1) * TerrainSurvey.YardsPerMetre), h.Yards);
            Assert.Equal(h.Route.Count - 1, h.LegYards.Count);
            Assert.InRange(h.TeeFeet, 0, s.MaxFeet);
            Assert.InRange(h.GreenFeet, 0, s.MaxFeet);
        }
        Assert.Equal(7266, s.Holes.Sum(h => h.Yards));
        Assert.True(s.MaxFeet > 100);
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Contours_AreIntervalMultiplesWithEveryFifthAnIndex()
    {
        var s = Survey();
        Assert.NotEmpty(s.Contours);
        foreach (var c in s.Contours)
        {
            double k = c.Feet / s.IntervalFeet;
            Assert.Equal(Math.Round(k), k, 6);
            Assert.Equal(Math.Round(k) % s.IndexEvery == 0, c.Index);
        }
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void LargeBrushSoftening_FlattensGreenSites_InTheDiscFallback()
    {
        // The old round-disc model: with the greens-book hardness on every brush, big stamps make circular cliffs.
        var hard = Survey(new TerrainMapOptions { Terrain = new() { CellMetres = 2, BrushShapes = false }, ContourIntervalFeet = 5 });
        var soft = Survey(new TerrainMapOptions { Terrain = new() { CellMetres = 2, BrushShapes = false, LargeBrushHardness = 0.3 }, ContourIntervalFeet = 5 });
        Assert.True(soft.Holes.Average(h => h.GreenSiteSlopePct) < hard.Holes.Average(h => h.GreenSiteSlopePct));
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Sea_IsDetectedFromOceanPropsAndNothingBelowItIsContoured()
    {
        Assert.Equal(0, TerrainSurvey.OceanPropLevel(Course.Value)!.Value, 3);
        var s = Survey();
        Assert.NotNull(s.SeaLevelMetres);
        Assert.Equal(s.SeaLevelMetres!.Value, s.DatumMetres, 6);          // elevations are above sea level
        Assert.NotEmpty(s.Shoreline);
        Assert.All(s.Contours, c => Assert.True(c.Feet > 0));
        Assert.All(s.Holes, h => Assert.False(s.IsWater(s.Field.Sample(h.Route[0]))));   // every tee is dry

        var dry = Survey(new TerrainMapOptions { Terrain = new() { CellMetres = 2, LargeBrushHardness = 0.3 }, ShowWater = false });
        Assert.Null(dry.SeaLevelMetres);
        Assert.Empty(dry.Shoreline);
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Build_WritesOnePngWithMapAndPanel()
    {
        string dir = Path.Combine(Path.GetTempPath(), "pga2k25-terrain-" + Guid.NewGuid().ToString("N"));
        try
        {
            var result = TerrainMapBuilder.Build(SaganPath, dir, new TerrainMapOptions { PixelsPerMetre = 1 });
            Assert.True(File.Exists(result.PngPath));
            using var bitmap = SKBitmap.Decode(result.PngPath);
            Assert.Equal(result.Size.Width, bitmap.Width);
            Assert.True(bitmap.Width > result.Survey.Max.X - result.Survey.Min.X);   // map plus side panel
            Assert.Null(result.PdfPath);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Build_WithPdf_WritesTheSameSheetAsAPdfBesideThePng()
    {
        string dir = Path.Combine(Path.GetTempPath(), "pga2k25-terrain-" + Guid.NewGuid().ToString("N"));
        try
        {
            var result = TerrainMapBuilder.Build(SaganPath, dir, new TerrainMapOptions { PixelsPerMetre = 1, Pdf = true, PrintDpi = 100 });
            Assert.True(File.Exists(result.PngPath));
            Assert.Equal(Path.ChangeExtension(result.PngPath, ".pdf"), result.PdfPath);
            byte[] pdf = File.ReadAllBytes(result.PdfPath!);
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
            // One page, the PNG's pixels at 100 dpi in points.
            string text = System.Text.Encoding.Latin1.GetString(pdf);
            var box = System.Text.RegularExpressions.Regex.Match(text, @"/MediaBox \[0 0 ([\d.]+) ([\d.]+)\]");
            Assert.True(box.Success);
            Assert.Equal(result.Size.Width * 0.72, double.Parse(box.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), 0);
            Assert.Equal(result.Size.Height * 0.72, double.Parse(box.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture), 0);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}

[Trait("Area", "HoleSim")]
public class BlankPlotTests
{
    [Trait("Speed", "Slow")]
    [Fact]
    public void BlankPlot_MapsTheWholePlotWithLandmarksAndAPlateauInterval()
    {
        var course = CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "falcons-nest.course")).ReadModel();
        Assert.Empty(course.Holes);
        var s = TerrainSurvey.Build(course, new TerrainMapOptions { Terrain = new TerrainMapOptions().Terrain with { CellMetres = 2 } });
        Assert.Empty(s.Holes);
        Assert.True(s.Max.X - s.Min.X > 1900);                              // the whole 2 km plot
        Assert.Contains(s.Landmarks, l => l.Name == "Clubhouse");
        Assert.Contains(s.Landmarks, l => l.Name == "Driving range");
        Assert.Contains(s.Landmarks, l => l.Name == "Range marker" && l.Label == "150");
        // The plateau around the clubhouse sets the interval, not the 800 ft of cliffs around it.
        Assert.True(s.IntervalFeet <= 5, $"interval {s.IntervalFeet}");
        Assert.True(s.MaxFeet / (s.IntervalFeet * s.IndexEvery) <= 120);
    }
}

[Trait("Area", "Water")]
public class WaterAndGreenSiteTests
{
    static TerrainSurvey Survey(string file) =>
        TerrainSurvey.Build(CourseFile.Load(Path.Combine(TestPaths.SamplesDir, file)).ReadModel(),
            new TerrainMapOptions { Terrain = new TerrainMapOptions().Terrain with { CellMetres = 2 } });

    static readonly Lazy<TerrainSurvey> Berwick = new(() => Survey("berwick-coast.course"));

    [Trait("Speed", "Slow")]
    [Fact]
    public void PaintedWaterInABunkerWall_IsDrawnAsTheWall()
    {
        var s = Berwick.Value;
        Assert.Equal(55, s.Course.WaterBrushes.Count);                     // a 700 m stream at 8.5 m
        Assert.Equal(0, s.SeaLevelMetres);                                   // no ocean props: the game's sea plane
        // The dabs fill a bunker wall, so the map draws the wall's outline as water (WalledWaterTests), not the stroke.
        Assert.Empty(s.PaintedWaterEdges);
        Assert.Single(s.Layers.WaterWalls);
    }

    [Trait("Speed", "Slow")]
    [PrivateSampleFact(WaterTests.LukeFile)]
    public void WaterPlanes_AreClippedToTheGround_OnTheTerrainMap()
    {
        var s = TerrainSurvey.Build(WaterTests.LoadLuke(),
            new TerrainMapOptions { Terrain = new TerrainMapOptions().Terrain with { CellMetres = 1 } });
        var water = Assert.IsType<WaterMap>(s.InlandWater);
        Assert.All(water.Strokes, k => Assert.Equal(WaterKind.Plane, k.Kind));
        Assert.Equal(7, water.Bodies.Count);
        Assert.Equal(water.BodyAt(new Vec2(400, -497)), water.BodyAt(new Vec2(338, -479)));   // the hole 1 creek, joined up
        Assert.False(s.IsWet(s.Course.Water[0].Position));                     // the ring pond's island
        // Inland water doesn't set the datum. With the measured brushes, soft lowers near the east edge (X 950–998) dip
        // about 3 m below the sea plane over 4,500 m² out past play, so the sea plane (0 m) becomes the datum; nothing in
        // game says yet whether that ground is under water.
        Assert.True(s.SeaLevelMetres is null or 0, $"datum {s.SeaLevelMetres}");
        Assert.Empty(s.Layers.WaterRibbons);                                   // the narrow blue lines are paths
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void GreenSite_SeparatesTiltFromLumpiness()
    {
        // Murray Estate 8 is nearly level overall but uneven; Murray 4 is an even slope.
        var s = Survey("murray-estate.course");
        var h8 = s.Holes.Single(h => h.Hole.Number == 8);
        var h4 = s.Holes.Single(h => h.Hole.Number == 4);
        Assert.True(h8.GreenSiteGradePct < 4 && h8.GreenSiteReliefFeet > 3, $"{h8.GreenSiteGradePct} / {h8.GreenSiteReliefFeet}");
        Assert.True(h4.GreenSiteGradePct > 12 && h4.GreenSiteReliefFeet < 3, $"{h4.GreenSiteGradePct} / {h4.GreenSiteReliefFeet}");
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void GreenSite_UsesADrawnGreenAtTheAnchor()
    {
        // Murray Estate 1's route ends 11 m off its drawn green's centre, beside raised pads.
        var s = Survey("murray-estate.course");
        var h1 = s.Holes.Single(h => h.Hole.Number == 1);
        Assert.True(h1.GreenSiteIsDrawn);
        Assert.True(Vec2.Distance(h1.GreenSiteCentre, h1.Hole.GreenAnchor) > 5);
        Assert.Contains(s.Layers.Greens, g => Geometry.Contains(g, h1.GreenSiteCentre));
        Assert.True(h1.GreenSiteGradePct < 5, $"{h1.GreenSiteGradePct}");
        Assert.All(s.Holes.Where(h => !h.GreenSiteIsDrawn), h => Assert.Equal(h.Hole.GreenAnchor, h.GreenSiteCentre));
    }
}

[Trait("Area", "Readiness")]
public class HoleSheetTests
{
    static readonly string SaganPath = Path.Combine(TestPaths.SamplesDir, "sagan-khushun.course");
    static readonly Lazy<CourseModel> Course = new(() => CourseFile.Load(SaganPath).ReadModel());

    static HoleSheet Sheet(int hole, HoleSheetOptions? o = null)
    {
        var course = Course.Value;
        return HoleSheet.Build(course, Pga2K25.Maps.CourseLayers.From(course), course.Holes.Single(h => h.Number == hole),
            o ?? new HoleSheetOptions { CellMetres = 1 }, datumMetres: 0);
    }

    /// <summary>
    /// 2.9: 45, 35 and 25 yd bars at the top of the strip, to the sheet's own scale, centred on the C line (the line
    /// of play through the back tee), widest on top, and drawn in ink on the printed sheet.
    /// </summary>
    [Trait("Speed", "Slow")]
    [Fact]
    public void WidthMarker_Shows45_35_25YardsToScale()
    {
        var o = new HoleSheetOptions { CellMetres = 1, Dpi = 150 };
        var sheet = Sheet(7, o);
        using var renderer = new HoleSheetRenderer(o);
        float u = (float)(o.Dpi / 72);
        var bars = renderer.WidthMarker(sheet);

        Assert.Equal([45, 35, 25], bars.Select(b => b.Yards));
        // The ruler's own scale: the C line and the line 50 yds to the side.
        var p = sheet.Projection(new SKRect(HoleSheet.MapRectPoints.Left * u, HoleSheet.MapRectPoints.Top * u,
            HoleSheet.MapRectPoints.Right * u, HoleSheet.MapRectPoints.Bottom * u));
        float c = p.Map(sheet.At(0, 0)).X, fifty = Math.Abs(p.Map(sheet.At(0, 50 / TerrainSurvey.YardsPerMetre)).X - c);
        foreach (var b in bars)
        {
            Assert.Equal(b.Yards / 50.0, (b.X1 - b.X0) / fifty, 3);
            Assert.Equal(c, (b.X0 + b.X1) / 2, 1);
        }
        Assert.True(bars.Zip(bars.Skip(1)).All(pair => pair.First.Y < pair.Second.Y));
        var strip = sheet.StripPoints;
        Assert.InRange(bars[0].Y, strip.Top * u, strip.Top * u + 12 * u);
        Assert.True(bars.All(b => b.X0 > strip.Left * u && b.X1 < strip.Right * u));

        using var surface = SKSurface.Create(new SKImageInfo(renderer.PixelSize.Width, renderer.PixelSize.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        renderer.Draw(surface.Canvas, "Sagan-Khushun", sheet);
        using var page = SKBitmap.FromImage(surface.Snapshot());
        foreach (var b in bars)
            foreach (float f in new[] { 0.2f, 0.4f, 0.6f, 0.8f })
            {
                // The stroke is about 2 px at 150 dpi, so it may straddle two rows: take the darkest of the three.
                int x = (int)(b.X0 + (b.X1 - b.X0) * f), y = (int)Math.Round(b.Y);
                int darkest = Enumerable.Range(y - 1, 3).Select(r => page.GetPixel(x, r)).Min(px => px.Red + px.Green + px.Blue);
                Assert.True(darkest < 200, $"{b.Yards} yd bar at {f:P0}: {darkest}");
            }
    }

    [Trait("Speed", "Slow")]
    [Theory]
    [InlineData(2)]
    [InlineData(7)]
    [InlineData(12)]
    public void Orientation_MatchesTheYardageBook(int hole)
    {
        var course = Course.Value;
        var analysis = Pga2K25.YardageBook.HoleAnalysis.Analyze(course, Pga2K25.Maps.CourseLayers.From(course),
            course.Holes.Single(h => h.Number == hole), new Pga2K25.YardageBook.YardageOptions(), 0.4);
        var sheet = Sheet(hole);
        Assert.Equal(analysis.RotationDegrees, sheet.RotationDegrees, 6);

        // Back tee at the bottom of the map, green near the top.
        var p = sheet.Projection(HoleSheet.MapRectPoints);
        var tee = p.Map(sheet.BackTee);
        var green = p.Map(sheet.Routing.Hole.GreenAnchor);
        Assert.True(green.Y < tee.Y);
        Assert.InRange(green.X - tee.X, -1, 1);
    }

    /// <summary>
    /// 2.5: each side of the window is 75 yd past the route's widest point on that side (tees, aim points, green),
    /// or past the tee→green line where the route never crosses to that side. The whole hole fills the frame's
    /// height in a strip down its left, with the notes column beside it.
    /// </summary>
    [Trait("Speed", "Slow")]
    [Theory]
    [InlineData(2)]
    [InlineData(7)]
    [InlineData(12)]
    public void Window_Is75YardsPastTheRoutesWidestPoint(int hole)
    {
        var o = new HoleSheetOptions { CellMetres = 1 };
        var sheet = Sheet(hole, o);
        var h = sheet.Routing.Hole;
        double Off(Vec2 p) => (p - sheet.BackTee).X * sheet.Side.X + (p - sheet.BackTee).Z * sheet.Side.Z;
        var offs = sheet.Routing.Route.Concat(h.Tees).Select(Off).ToList();
        double side = 75 / TerrainSurvey.YardsPerMetre;
        Assert.Equal(Math.Min(0, offs.Min()) - side, sheet.Across.From, 6);
        Assert.Equal(Math.Max(0, offs.Max()) + side, sheet.Across.To, 6);
        Assert.True(sheet.Along.From <= -o.MetresBehindTee + 1e-6);
        foreach (var pt in sheet.Routing.Route) Assert.True(sheet.Contains(pt));

        // The strip: at the frame's left, the hole's length down its height (or, for a short wide hole, as wide as
        // the notes column allows, centred top to bottom), the window filling it.
        var frame = HoleSheet.MapRectPoints;
        var strip = sheet.StripPoints;
        Assert.Equal(HoleSheetLayout.Strip, sheet.Kind);
        Assert.Equal(frame.Left, strip.Left, 3);
        Assert.True(Math.Abs(frame.Height - strip.Height) < 0.01 || Math.Abs(frame.Width - o.NotesMinWidthPoints - strip.Width) < 0.01,
            $"strip {strip.Width:0.#} x {strip.Height:0.#}");
        Assert.Equal(frame.MidY, strip.MidY, 2);
        Assert.Equal((sheet.Across.To - sheet.Across.From) / (sheet.Along.To - sheet.Along.From), strip.Width / strip.Height, 4);
        Assert.True(sheet.NotesPoints.Width >= o.NotesMinWidthPoints - HoleSheet.NotesGutterPoints - 0.01);
        var p = sheet.Projection(frame);
        var window = sheet.Window.Select(p.Map).ToList();
        Assert.Equal(strip.Left, window.Min(q => q.X), 1);
        Assert.Equal(strip.Right, window.Max(q => q.X), 1);
        Assert.True(sheet.Survey.IntervalFeet <= 2);    // finer than the plot map's 5 ft
    }

    /// <summary>
    /// 3.2: the green detail at the top of the notes column: a 50-yd square centred on the green, turned like the
    /// sheet (green up the page), on a 0.25 m raster contoured every foot, on the sheet's datum. The notes start
    /// under it; with the inset off they take the whole column, as before.
    /// </summary>
    [Trait("Speed", "Slow")]
    [Fact]
    public void GreenInset_IsA50YardSquareOnTheGreenContouredEveryFoot()
    {
        var o = new HoleSheetOptions { CellMetres = 1, Dpi = 150 };
        var sheet = Sheet(7, o);
        var g = Assert.IsType<GreenInset>(sheet.Green);

        // On the page: a square at the top of the column, inside it, with the notes below.
        var column = sheet.ColumnPoints;
        Assert.Equal(g.Points.Width, g.Points.Height, 3);
        Assert.Equal(column.Top + HoleSheet.InsetHeadPoints, g.Points.Top, 3);
        Assert.True(g.Points.Left >= column.Left && g.Points.Right <= column.Right);
        Assert.True(column.Right - g.Points.Right >= HoleSheet.InsetFrameClearPoints - 0.01);   // clear of the frame line scans are found by
        Assert.Equal(g.Points.Bottom + HoleSheet.InsetFootPoints, sheet.NotesPoints.Top, 3);
        Assert.Equal(column.Bottom, sheet.NotesPoints.Bottom, 3);

        // On the ground: 50 yds a side round the green's centre, its sides along and across the hole.
        double side = 50 / TerrainSurvey.YardsPerMetre;
        var w = g.Window;
        for (int i = 0; i < 4; i++) Assert.Equal(side, Vec2.Distance(w[i], w[(i + 1) % 4]), 6);
        Assert.True(Vec2.Distance(sheet.Routing.GreenSiteCentre, g.Centre) < 1e-9);
        Assert.True(Vec2.Distance((w[0] + w[2]) * 0.5, g.Centre) < 1e-6);
        var up = (w[3] - w[0]).Normalized();
        Assert.Equal(1, up.X * sheet.Forward.X + up.Z * sheet.Forward.Z, 6);

        // Contoured every foot (index every 5) on a finer raster, with heights that read as the strip's.
        Assert.Equal(1, g.Survey.IntervalFeet);
        Assert.Equal(5, g.Survey.IndexEvery);
        Assert.Equal(0.25, g.Survey.Field.Cell, 6);
        Assert.NotEmpty(g.Survey.Contours);
        Assert.Equal(sheet.Survey.DatumMetres, g.Survey.DatumMetres, 6);
        Assert.InRange(g.Survey.Feet(g.Centre) - sheet.Survey.Feet(g.Centre), -1, 1);

        // Drawn: the square's frame is inked.
        using var renderer = new HoleSheetRenderer(o);
        using var surface = SKSurface.Create(new SKImageInfo(renderer.PixelSize.Width, renderer.PixelSize.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        renderer.Draw(surface.Canvas, "Sagan-Khushun", sheet);
        using var page = SKBitmap.FromImage(surface.Snapshot());
        float u = (float)(o.Dpi / 72);
        int x = (int)(g.Points.MidX * u), y = (int)Math.Round(g.Points.Top * u);
        Assert.True(Enumerable.Range(y - 1, 3).Select(r => page.GetPixel(x, r)).Min(px => px.Red + px.Green + px.Blue) < 200, "inset frame not drawn");

        // Off: no inset, and the notes take the whole column.
        var plain = Sheet(7, o with { GreenInsetYards = 0 });
        Assert.Null(plain.Green);
        Assert.Equal(plain.ColumnPoints, plain.NotesPoints);
    }

    [Fact]
    public void Window_FullWidthLayoutIsThePre25Sheet()
    {
        var o = new HoleSheetOptions { CellMetres = 1, Layout = HoleSheetLayout.FullWidth };
        var sheet = Sheet(12, o);
        foreach (var pt in sheet.Routing.Route) Assert.True(sheet.Contains(pt));
        Assert.Equal(HoleSheet.MapRectPoints, sheet.StripPoints);
        Assert.Equal(SKRect.Empty, sheet.NotesPoints);
        Assert.Null(sheet.Green);   // the inset belongs to the strip layout
        Assert.Equal(HoleSheet.MapRectPoints.Width / HoleSheet.MapRectPoints.Height,
            (sheet.Across.To - sheet.Across.From) / (sheet.Along.To - sheet.Along.From), 6);
    }

    /// <summary>The notes column: the design notes asked of the hole by par, what's written, and the hole's own note.</summary>
    [Fact]
    public void Notes_AreTheHoleDesignNotesAskedOfEachHole()
    {
        var course = Course.Value;
        var par3 = course.Holes.First(h => h.Par == 3);
        var par4 = course.Holes.First(h => h.Par == 4);
        var par5 = course.Holes.First(h => h.Par == 5);
        var state = new Pga2K25.Readiness.ReadinessState();
        state.Holes[par4.Number] = new Pga2K25.Readiness.HoleState
        {
            Note = "Tee moved back 10 yd",
            Notes = { ["miss"] = "Left is dead.", ["width"] = "The right half opens the green." },
        };
        var notes = Pga2K25.Readiness.SheetNotes.For(state, course.Holes);

        Assert.Empty(notes[par3.Number]);
        Assert.Equal(["Miss cost", "Hazards", "Why wide", "Hole note"], notes[par4.Number].Select(n => n.Label));
        Assert.Equal("Left is dead.", notes[par4.Number][0].Text);
        Assert.Equal("", notes[par4.Number][1].Text);
        Assert.Equal("Tee moved back 10 yd", notes[par4.Number][3].Text);
        // Unwritten "Why wide" isn't shown: whether it's asked needs the landing-zone widths.
        Assert.Equal(["Miss cost", "Hazards", "Second shot"], notes[par5.Number].Select(n => n.Label));
        Assert.All(notes[par5.Number], n => Assert.True(n.Prompt.Length > 0 && n.Text.Length == 0));
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Build_WritesLetterPngAndPdf()
    {
        string dir = Path.Combine(Path.GetTempPath(), "pga2k25-sheets-" + Guid.NewGuid().ToString("N"));
        try
        {
            var result = HoleSheetBuilder.Build(SaganPath, dir, new HoleSheetOptions { Dpi = 100, CellMetres = 1 }, [2]);
            using var bitmap = SKBitmap.Decode(result.PngPaths.Single());
            Assert.Equal((850, 1100), (bitmap.Width, bitmap.Height));
            // Letter in points (Skia writes e.g. 792.00006).
            var pdf = System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(result.PdfPath!));
            var box = System.Text.RegularExpressions.Regex.Match(pdf, @"/MediaBox \[0 0 ([\d.]+) ([\d.]+)\]");
            Assert.True(box.Success);
            Assert.Equal(612, double.Parse(box.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), 2);
            Assert.Equal(792, double.Parse(box.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture), 2);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}

[Trait("Area", "HoleSim")]
public class BrushShapeTests
{
    [Theory]
    [InlineData(8, 0)]      // hard circle, top-left of page 1
    [InlineData(37, 29)]
    [InlineData(39, 30)]    // rock speckle: type 38 isn't in the palette
    [InlineData(54, 45)]    // the soft round
    [InlineData(72, 63)]    // the square that flattens a blank plot
    [InlineData(77, 68)]
    public void Type_MapsToPaletteSlot(int type, int slot) => Assert.Equal(slot, Pga2K25.GreensBook.BrushShape.Slot(type));

    [Fact]
    public void Type_OutsideThePalette_HasNoShape()
    {
        Assert.Null(Pga2K25.GreensBook.BrushShape.Slot(38));
        Assert.Null(Pga2K25.GreensBook.BrushShape.Slot(7));
        Assert.Null(Pga2K25.GreensBook.BrushShape.Slot(78));
        Assert.NotNull(Pga2K25.GreensBook.BrushShape.ForType(54));
    }

    [Fact]
    public void TestPlot_RaisedDabsAreTheBrushSize_OnFlatGround()
    {
        // One raise dab of each brush at +50 ft ("100 yd" in the designer, stored as scale 17.81) on a plot
        // flattened by 1000 m squares. The hard circle (type 73) spans about ±0.9 × scale: ~32 m across, as in game.
        var course = CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "brush-test-plot.course")).ReadModel();
        var circle = course.HeightStamps.Single(s => s.Type == 73);
        var f = Pga2K25.GreensBook.TerrainReplay.Build(course, circle.Position - new Vec2(40, 40), circle.Position + new Vec2(40, 40),
            new Pga2K25.GreensBook.TerrainModelOptions { CellMetres = 0.5 });
        double ground = f.Sample(circle.Position + new Vec2(35, 0)), top = f.Sample(circle.Position);
        Assert.Equal(1.33, ground, 2);                                      // the last base square's level
        Assert.InRange(top - ground, 0.9 * circle.Value, 1.0 * circle.Value);
        double Rise(double r) => f.Sample(circle.Position + new Vec2(r, 0)) - ground;
        Assert.True(Rise(12) > 0.8 * circle.Value && Rise(19) < 0.2 * circle.Value, $"{Rise(12):0.0} / {Rise(19):0.0}");
    }
}

[Trait("Area", "HoleSim")]
public class RouteHeightTests
{
    /// <summary>
    /// Height change along each route leg measured in game (samples/calibration/route-heights) against the model:
    /// the check that the terrain away from greens is right.
    /// </summary>
    static (double Rms, int Count) Score(string course, string legs)
    {
        var model = CourseFile.Load(Path.Combine(TestPaths.SamplesDir, course)).ReadModel();
        var rows = File.ReadAllLines(Path.Combine(TestPaths.SamplesDir, "..", "calibration", "route-heights", legs))
            .Where(l => l.Length > 0 && char.IsDigit(l[0])).Select(l => l.Split(',')).ToList();
        var pts = model.Holes.SelectMany(h => h.Route).ToList();
        var pad = new Vec2(5, 5);
        var f = Pga2K25.GreensBook.TerrainReplay.Build(model, new Vec2(pts.Min(p => p.X), pts.Min(p => p.Z)) - pad,
            new Vec2(pts.Max(p => p.X), pts.Max(p => p.Z)) + pad, new Pga2K25.GreensBook.TerrainModelOptions { CellMetres = 1 });
        double sum = 0;
        foreach (var r in rows)
        {
            var route = model.Holes.Single(h => h.Number == int.Parse(r[0])).Route;
            var (a, b) = r[1] == "tee-aim" ? (route[0], route[1]) : (route[^2], route[^1]);
            double err = (f.Sample(b) - f.Sample(a)) * 3.2808399 - double.Parse(r[3], System.Globalization.CultureInfo.InvariantCulture);
            sum += err * err;
        }
        return (Math.Sqrt(sum / rows.Count), rows.Count);
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void BerwickCoast_MatchesInGameRouteHeights()
    {
        var (rms, n) = Score("berwick-coast.course", "berwick-coast.csv");
        Assert.Equal(36, n);
        Assert.True(rms < 3.5, $"RMS {rms:0.0} ft (the old round-disc model was 22 ft)");
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void MurrayEstate_MatchesInGameRouteHeights()
    {
        var (rms, n) = Score("murray-estate.course", "murray-estate.csv");
        Assert.Equal(8, n);   // hole 3 aim → green measured twice: its green is built with textured raise brushes
        // 10.5 ft since big soft-round flattens use their measured shape (9.5 before, 2026-12-08): 8 typed legs, against Links
        // Lowland's 75 measure points that went from 6.7 to 0.8 ft (LinksLowlandTests).
        Assert.True(rms < 11, $"RMS {rms:0.0} ft (the old round-disc model was 15 ft)");
    }
}

[Trait("Area", "HoleSim")]
public class MapReadBackTests
{
    [Fact]
    public void Projection_UnmapIsTheInverseOfMap()
    {
        var p = Pga2K25.Maps.MapProjection.Fit([new Vec2(-300, -200), new Vec2(400, 500)], SkiaSharp.SKRect.Create(10, 20, 800, 600),
            Pga2K25.Maps.MapProjection.NorthUpRotation, padding: 1.0);
        foreach (var w in new[] { new Vec2(0, 0), new Vec2(-250.5, 130.25), new Vec2(399, -199) })
        {
            var back = p.Unmap(p.Map(w));
            Assert.Equal(w.X, back.X, 3);
            Assert.Equal(w.Z, back.Z, 3);
        }
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Renderer_ReportsTheMapFrameAndGridSquares()
    {
        var course = CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "sagan-khushun.course")).ReadModel();
        var o = new TerrainMapOptions { PixelsPerMetre = 1, Terrain = new TerrainMapOptions().Terrain with { CellMetres = 4 } };
        var s = TerrainSurvey.Build(course, o);
        using var r = new TerrainMapRenderer(o);
        var (map, projection) = r.MapFrame(s);
        Assert.Equal("A1", r.GridReference(s, new SkiaSharp.SKPoint(map.Left + 1, map.Top + 1)));
        Assert.Null(r.GridReference(s, new SkiaSharp.SKPoint(map.Left - 5, map.Top - 5)));
        // The first hole's tee maps onto the map and reads back to the same ground.
        var tee = s.Holes[0].Route[0];
        var px = projection.Map(tee);
        Assert.True(map.Contains(px));
        Assert.Equal(s.Feet(tee), s.Feet(projection.Unmap(px)), 1);
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void DrawnGreenSites_CanBeHidden()
    {
        // Murray Estate 1 has a drawn green; the rest are still circles. Hiding drawn sites changes the map only there.
        var course = CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "murray-estate.course")).ReadModel();
        var shown = new TerrainMapOptions { PixelsPerMetre = 1, Terrain = new TerrainMapOptions().Terrain with { CellMetres = 4 } };
        var hidden = shown with { ShowDrawnGreenSites = false };
        var s = TerrainSurvey.Build(course, shown);
        Assert.Contains(s.Holes, h => h.GreenSiteIsDrawn);
        Assert.Contains(s.Holes, h => !h.GreenSiteIsDrawn);

        SKBitmap Draw(TerrainMapOptions o)
        {
            using var r = new TerrainMapRenderer(o);
            var size = r.PageSize(s);
            var bmp = new SKBitmap(size.Width, size.Height);
            using var canvas = new SKCanvas(bmp);
            r.Draw(canvas, s);
            return bmp;
        }
        using var a = Draw(shown);
        using var b = Draw(hidden);
        using var r0 = new TerrainMapRenderer(shown);
        var (_, projection) = r0.MapFrame(s);
        float reach = (float)(shown.GreenSiteRadiusMetres * projection.PointsPerMetre) + 6;
        var drawnSites = s.Holes.Where(h => h.GreenSiteIsDrawn).Select(h => projection.Map(h.GreenSiteCentre)).ToList();

        int changed = 0;
        for (int y = 0; y < a.Height; y++)
            for (int x = 0; x < a.Width; x++)
            {
                if (a.GetPixel(x, y) == b.GetPixel(x, y)) continue;
                changed++;
                Assert.Contains(drawnSites, c => SKPoint.Distance(c, new SKPoint(x, y)) <= reach);
            }
        Assert.True(changed > 0);
    }
}
