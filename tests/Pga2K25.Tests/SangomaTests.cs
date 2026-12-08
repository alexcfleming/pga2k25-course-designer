using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.Maps;

namespace Pga2K25.Tests;

/// <summary>
/// Sangoma (a private sample, samples/private/sangoma.course, with in-game screenshots of its four ponds beside it):
/// five water planes over 103,803 height stamps, and 2,290 distance markers that carry the game's own ground height.
/// The markers caught a replay error the ponds made plain: 1000 m lower squares centred on the plot edge, which the
/// game doesn't apply, sank the ground 35–100 m and flooded hole 14's plane as a solid rectangle.
/// </summary>
[Trait("Area", "Water")]
public class SangomaTests
{
    public const string File = "sangoma.course";
    public static CourseModel Load() => CourseFile.Load(Path.Combine(TestPaths.PrivateDir, File)).ReadModel();

    // Shared across the run (Samples): read only. The not-water tests load their own copy to change.
    static readonly Lazy<CourseModel> Course = new(() => Samples.Course(File, privateDir: true));
    static readonly Lazy<WaterMap> Water = new(() => Samples.Water(File, true, new TerrainModelOptions { CellMetres = 0.5 }));

    /// <summary>Replay minus game height (m) at every distance marker.</summary>
    static List<double> MarkerErrors(TerrainModelOptions options, CourseModel? stamps = null)
    {
        var marks = Course.Value.DistanceMarkers;
        var pad = new Vec2(5, 5);
        var f = TerrainReplay.Build(stamps ?? Course.Value, new Vec2(marks.Min(m => m.Position.X), marks.Min(m => m.Position.Z)) - pad,
            new Vec2(marks.Max(m => m.Position.X), marks.Max(m => m.Position.Z)) + pad, options);
        return marks.Select(m => f.Sample(m.Position) - m.Height).OrderBy(e => e).ToList();
    }

    static double Rms(List<double> e) => Math.Sqrt(e.Average(x => x * x));

    [Trait("Speed", "Slow")]
    [PrivateSampleFact(File)]
    public void DistanceMarkers_CarryTheGamesGroundHeight()
    {
        var marks = Course.Value.DistanceMarkers;
        Assert.Equal(2290, marks.Count);
        Assert.All(marks, m => Assert.InRange(m.Height, 140, 200));
    }

    [Trait("Speed", "Slow")]
    [PrivateSampleFact(File)]
    public void Replay_MatchesTheDistanceMarkers()
    {
        var e = MarkerErrors(new TerrainModelOptions { CellMetres = 1 });
        Assert.InRange(e[e.Count / 2], -1, 1);                              // median −0.4 m
        Assert.True(Rms(e) < 2.6, $"RMS {Rms(e):0.00} m");                  // 2.3 m; the rest is spread over big soft brushes
    }

    [Trait("Speed", "Slow")]
    [PrivateSampleFact(File)]
    public void StretchedBrushes_FitTheMarkersBetterThanRound()
    {
        // About 14,000 of the stamps are stretched (scale.z ≠ scale.x); read as round they fit the markers worse.
        Assert.True(Course.Value.HeightStamps.Count(s => Math.Abs(s.ScaleZ - s.Scale) > 0.01) > 10000);
        var stretched = Rms(MarkerErrors(new TerrainModelOptions { CellMetres = 1 }));
        var round = Rms(MarkerErrors(new TerrainModelOptions { CellMetres = 1 }, Round(Course.Value)));
        Assert.True(stretched < round - 0.2, $"stretched {stretched:0.00} m, round {round:0.00} m");
    }

    static CourseModel Round(CourseModel c) => new()
    {
        Name = c.Name, Version = c.Version, SchemaVersion = c.SchemaVersion, Holes = [], PlacedObjects = [], SurfaceBrushes = [],
        SurfaceSplines = [], Bunkers = c.Bunkers, BlurHeight = c.BlurHeight,
        HeightStamps = c.HeightStamps.Select(s => s with { ScaleZ = s.Scale }).ToList(),
    };

    [Trait("Speed", "Slow")]
    [PrivateSampleFact(File)]
    public void EdgeCentredStamps_AreLeftOut()
    {
        // Two −46.65 m lowers at z = −1000 and four −32.73 m at z = +1000, 1000 m long but stretched to 1 m deep: strips
        // along the edge. Read as 1000 m squares they sank the routing 35–100 m, which is why edge stamps were first
        // left out; read stretched they reach nothing, so leaving them out or keeping them gives the same ground.
        var edge = Course.Value.HeightStamps.Where(s => TerrainReplay.IsOnPlotEdge(s) && s.Tool == 1 && s.Scale >= 1000).ToList();
        Assert.Equal(6, edge.Count);
        Assert.All(edge, s => Assert.Equal(1, s.ScaleZ, 1));
        var with = MarkerErrors(new TerrainModelOptions { CellMetres = 1, SkipEdgeStamps = false });
        var without = MarkerErrors(new TerrainModelOptions { CellMetres = 1 });
        Assert.Equal(Rms(without), Rms(with), 2);                            // 0.87 m both ways
    }

    [Trait("Speed", "Slow")]
    [PrivateSampleFact(File)]
    public void Hole14Pond_IsAPond_NotItsRectangle()
    {
        // Plane 2 is 128 × 147 m (18,760 m²); in game a small pond with rounded banks.
        var plane = Course.Value.Water[2];
        var body = Assert.Single(Water.Value.Bodies, b => plane.Contains(b.LabelPoint));
        // About 1,800 m² since stretched brushes are read: a small pond, as the game shows (11,200 m² before, read round).
        Assert.InRange(body.AreaM2, 1000, 4000);
        Assert.InRange(body.MaxDepthMetres, 1, 11.5);                       // 2.3 m deep (8 m read round)

        // The rectangle was the six edge lowers read as 1000 m squares; they are 1 m deep strips (stretched brushes),
        // so keeping them no longer floods it.
        var kept = WaterTracer.Trace(Course.Value, new TerrainModelOptions { CellMetres = 1, SkipEdgeStamps = false });
        Assert.DoesNotContain(kept.Bodies, b => plane.Contains(b.LabelPoint) && b.AreaM2 > 15000);
    }

    [Trait("Speed", "Slow")]
    [PrivateSampleFact(File)]
    public void FourPonds_FromFivePlanes()
    {
        // Plane 3, a 294 × 1116 m strip at 137.4 m, has ground above its level everywhere under it: it shows nothing.
        var m = Water.Value;
        Assert.Equal(4, m.Bodies.Count);
        Assert.DoesNotContain(m.Bodies, b => Math.Abs(b.Level - Course.Value.Water[3].Level) < 0.01);
        Assert.All(m.Bodies, b => Assert.InRange(b.MaxDepthMetres, 1, 11.5));   // up to 10.7 m with the measured brushes
    }

    [Trait("Speed", "Slow")]
    [PrivateSampleFact(File)]
    public void Hole11Pond_IsOneOval()
    {
        var plane = Course.Value.Water[1];
        var body = Water.Value.Bodies[Water.Value.BodyAt(plane.Position)];
        // Known loss with the measured brushes (2026-11-10): the pond reads about 4,650 m², half the icon model's 9,300,
        // and its front 50 yds from the tee (the screenshot shows nearer 20–45). Sangoma's 5,857 in-game heights still fit
        // far better (2.7 → 1.5 ft and 7.6 → 5.3 ft), so the measured model stays; this pond is the place to watch.
        Assert.InRange(body.AreaM2, 4000, 11000);
        Assert.Single(body.Shores);                                          // no island, as in game
    }

    [Trait("Speed", "Slow")]
    [PrivateSampleFact(File)]
    public void DistanceMarkers_StayOutOfTheWater()
    {
        // The markers sit on dry ground in game; only two, on the hole 4 pond's bank, land in the model's water, and
        // they stand less than half a metre above its level.
        var m = Water.Value;
        var wet = Course.Value.DistanceMarkers.Where(d => m.IsWet(d.Position)).ToList();
        Assert.True(wet.Count <= 2, $"{wet.Count} markers in the water");
        Assert.All(wet, d => Assert.InRange(d.Height - m.Bodies[m.BodyAt(d.Position)].Level, -0.5, 0.5));
    }

    /// <summary>The not-water marks, each tracing the whole course again with its own mark. A nested class runs in parallel with the rest of SangomaTests.</summary>
    [Trait("Area", "Water")]
    public class NotWaterMarks
    {
        [Trait("Speed", "Slow")]
        [PrivateSampleFact(File)]
        public void NotWaterMark_DropsTheStripBesideHole11sPond()
        {
            // In game the shallow strip west of the pond, along the path, is dry. The icon brush model flooded it 0.6–1.8 m
            // deep and joined it to the pond with a channel, so it needed a not-water mark; the measured brushes
            // (2026-11-10) leave it dry. On the icon model the mark still drops the strip and the channel.
            var plane = Course.Value.Water[1];
            var strip = new Vec2(-697, 594);
            Assert.False(Water.Value.IsWet(strip));

            // The two whole-course traces (about a minute and a half each) run side by side.
            var icon = new TerrainModelOptions { CellMetres = 0.5, MeasuredBrushes = false };
            var course = Load();
            course.NotWater = [strip];
            var traces = new[] { Load(), course }.AsParallel().AsOrdered().Select(c => WaterTracer.Trace(c, icon)).ToArray();
            var (plain, marked) = (traces[0], traces[1]);
            var before = plain.Bodies[plain.BodyAt(plane.Position)];
            Assert.True(before.ChannelMetres > 0);
            Assert.True(plain.IsWet(strip));
            Assert.False(marked.IsWet(strip));
            var pond = marked.Bodies[marked.BodyAt(plane.Position)];
            Assert.Equal(0, pond.ChannelMetres);
            Assert.InRange(pond.AreaM2, 6500, 8500);
            Assert.Equal(plain.Bodies.Count, marked.Bodies.Count);                                // the other ponds stay
            Assert.Equal(plain.Bodies.Where(b => b != before).Sum(b => b.AreaM2), marked.Bodies.Where(b => b != pond).Sum(b => b.AreaM2), 0);
        }
    }

    /// <summary>A mark on dry ground, in a class of its own so its trace runs alongside the others.</summary>
    [Trait("Area", "Water")]
    public class NotWaterOnDryGround
    {
        [Trait("Speed", "Slow")]
        [PrivateSampleFact(File)]
        public void NotWaterMark_OnDryGround_ChangesNothing()
        {
            var course = Load();
            course.NotWater = [Course.Value.Holes[0].Tees[^1]];
            var m = WaterTracer.Trace(course, new TerrainModelOptions { CellMetres = 0.5 });
            Assert.Equal(Water.Value.Bodies.Select(b => Math.Round(b.AreaM2)), m.Bodies.Select(b => Math.Round(b.AreaM2)));
        }
    }
}

/// <summary>Sangoma's ponds in play: the hole inspector's list and the yardage book.</summary>
[Trait("Area", "Water")]
public class SangomaWaterInPlayTests
{
    static readonly Lazy<CourseModel> Course = new(() => Samples.Course(SangomaTests.File, privateDir: true));

    static readonly Lazy<TerrainMap.TerrainSurvey> Survey = new(() => TerrainMap.TerrainSurvey.Build(
        Course.Value, new TerrainMap.TerrainMapOptions { Terrain = new TerrainMap.TerrainMapOptions().Terrain with { CellMetres = 1 } }));

    static List<TerrainMap.HoleWaterRow> Along(int hole) =>
        TerrainMap.HoleWater.Along(Survey.Value, Survey.Value.Holes.Single(h => h.Hole.Number == hole));

    [Trait("Speed", "Slow")]
    [PrivateSampleFact(SangomaTests.File)]
    public void Hole11_CarriesThePond()
    {
        // A par 3 over the pond from the tee to the green's front ("hole 11 pond 3" screenshot). The measured brushes put
        // the front at 50 yds (the icon model 31), and 63 since stretched brushes are read: the pond reads smaller than
        // the screenshot, the known loss noted in Hole11Pond_IsOneOval.
        var pond = Assert.Single(Along(11), r => r.Crosses);
        Assert.InRange(pond.FrontYards, 20, 70);
        Assert.InRange(pond.CarryYards, 125, 155);
    }

    [Trait("Speed", "Slow")]
    [PrivateSampleFact(SangomaTests.File)]
    public void Hole2_PondOnTheLeft()
    {
        var pond = Assert.Single(Along(2));
        Assert.False(pond.Crosses);
        Assert.Equal("left", pond.Side);
    }

    [Trait("Speed", "Slow")]
    [PrivateSampleFact(SangomaTests.File)]
    public void Hole14_PondIsOutOfPlay()
    {
        // The pond sits well left of the line; before the edge fix its rectangle reached the fairway.
        Assert.Empty(Along(14));
    }

    /// <summary>The yardage page's water, traced with the yardage book's own terrain settings. A nested class runs in parallel with the rest of SangomaWaterInPlayTests.</summary>
    [Trait("Area", "Water")]
    public class YardagePage
    {
        [Trait("Speed", "Slow")]
        [PrivateSampleFact(SangomaTests.File)]
        public void Hole11_YardagePage_NumbersTheCarry()   // par 3: the carry 39 yds short of the green still counts
        {
            var c = Course.Value;
            var water = Samples.Water(SangomaTests.File, true, new YardageBook.YardageOptions().Terrain);
            var a = YardageBook.HoleAnalysis.Analyze(c, CourseLayers.From(c), c.Holes.Single(h => h.Number == 11),
                new YardageBook.YardageOptions(), YardageBook.YardagePageRenderer.MapRect.Width / YardageBook.YardagePageRenderer.MapRect.Height,
                inlandWater: water);
            Assert.NotEmpty(a.WaterBodies);
            Assert.Contains(a.BunkerLabels, l => !l.IsFront && l.FromTeeYards is >= 125 and <= 155);
        }
    }
}

/// <summary>
/// Sangoma re-sculpted (13 Nov 2026, a private sample): hole 14's pond, a small banked pond in game ("hole 14" screenshot,
/// about 40 × 45 m with an outlet east). The measured soft round, stretched over the course's ten 720 m lowers, sank the
/// ground there and ran the water to the plane's edges; above <see cref="TerrainModelOptions.SoftRoundMeasuredMaxScale"/>
/// those stamps use the icon model.
/// </summary>
[Trait("Area", "Water")]
public class SangomaResculptedTests
{
    const string File = "sangoma-scrabby-2026-11-13.course";
    static readonly Lazy<CourseModel> Course = new(() => Samples.Course(File, privateDir: true));

    static double PondArea(int plane, TerrainModelOptions options)
    {
        var w = Course.Value.Water[plane];
        var pad = new Vec2(w.Reach + 10, w.Reach + 10);
        var m = WaterTracer.Trace(Course.Value, TerrainReplay.Build(Course.Value, w.Position - pad, w.Position + pad, options));
        return m.Bodies.Where(b => w.Contains(b.LabelPoint)).Sum(b => b.AreaM2);
    }

    [Trait("Speed", "Slow")]
    [PrivateSampleFact(File)]
    public void Hole14Pond_IsSmallAndBanked()
    {
        Assert.Equal(173.91, Course.Value.Water[2].Level, 2);
        // 1,250 m² since stretched brushes are read (2,100 before); the game's pond is small, sized only from a screenshot.
        Assert.InRange(PondArea(2, new TerrainModelOptions { CellMetres = 1 }), 1000, 3000);
        // Without the limit on big soft-round lowers the pond spreads: 1,660 m² (3,400 before big measured flattens stopped
        // reaching their value, 2026-12-08).
        Assert.True(PondArea(2, new TerrainModelOptions { CellMetres = 1, SoftRoundMeasuredMaxScale = null }) > 1500);
    }

    [Trait("Speed", "Slow")]
    [PrivateSampleFact(File)]
    public void Hole11Pond_KeepsItsSize()
    {
        // About 3,000–5,000 m² by the boat in the "hole 11" screenshot; 5,150 m² modelled (4,570 without the limit).
        Assert.InRange(PondArea(1, new TerrainModelOptions { CellMetres = 1 }), 4000, 6000);
    }
}
