using Pga2K25.CourseFormat;
using Pga2K25.Routing;
using Pga2K25.TerrainMap;

namespace Pga2K25.Tests;

/// <summary>5.0: the Routing Lab's exposure checks — low sun, wind, crossing lines and walks, crowded corridors.</summary>
[Trait("Area", "Core")]
public class RoutingExposureTests
{
    /// <summary>A hole from <paramref name="tee"/> on a compass <paramref name="bearing"/> (north is −Z, east is −X).</summary>
    static PoolHole Hole(int id, Vec2 tee, int bearing, double metres = 300)
    {
        double r = bearing * Math.PI / 180;
        var green = new Vec2(tee.X - Math.Sin(r) * metres, tee.Z - Math.Cos(r) * metres);
        return new PoolHole(id, 4, [tee], [tee, green], [(int)Math.Round(metres / HolePool.Yard)]);
    }

    static CourseRouting Order(params int[] order) => new() { Name = "Test", Order = [.. order] };

    /// <summary>18 holes side by side, 400 m apart, all playing north, except the bearings given.</summary>
    static HolePool Eighteen(Dictionary<int, int> bearings) =>
        new(Enumerable.Range(1, 18).Select(i => Hole(i, new Vec2(-400 * (i - 1), 0), bearings.GetValueOrDefault(i, 0))).ToList());

    static readonly HolePool SunPool = Eighteen(new() { [1] = 90, [8] = 270, [10] = 90, [18] = 270 });

    [Fact]
    public void Sunrise_arc_widens_with_latitude()
    {
        var (a, b) = RoutingExposure.SunriseArc(40);
        Assert.Equal(58.7, a, 1); Assert.Equal(121.3, b, 1);
        var (e1, e2) = RoutingExposure.SunriseArc(0);
        Assert.Equal(66.6, e1, 1); Assert.Equal(113.4, e2, 1);
        Assert.Equal(RoutingExposure.SunriseArc(40), RoutingExposure.SunriseArc(-40));   // south mirrors north
        Assert.True(RoutingExposure.IntoLowSun(90, 40, morning: true));
        Assert.True(RoutingExposure.IntoLowSun(270, 40, morning: false));
        Assert.False(RoutingExposure.IntoLowSun(180, 40, morning: true));
        Assert.False(RoutingExposure.IntoLowSun(0, 40, morning: false));
        Assert.False(RoutingExposure.IntoLowSun(90, 40, morning: false));
    }

    [Fact]
    public void Sun_checks_go_by_slot_and_a_two_tee_start_adds_the_turn()
    {
        Assert.Equal(90, RoutingExposure.TeeShotBearing(SunPool[1]));
        Assert.Equal(270, RoutingExposure.TeeShotBearing(SunPool[8]));

        var one = RoutingExposure.For(SunPool, Order([.. Enumerable.Range(1, 18)]), ExposureInputs.None);
        Assert.Equal([1], one.MorningSun.Select(h => h.Slot));
        Assert.Equal([18], one.EveningSun.Select(h => h.Slot));
        Assert.True(one.LatitudeAssumed);
        Assert.Contains("40° N is assumed", RoutingExposure.SunNote(one));

        var two = RoutingExposure.For(SunPool, Order([.. Enumerable.Range(1, 18)]) with { TwoTeeStart = true }, ExposureInputs.None);
        Assert.Equal([1, 10], two.MorningSun.Select(h => h.Slot));
        Assert.Equal([8, 18], two.EveningSun.Select(h => h.Slot));
        var rows = RoutingExposure.Rows(two).ToDictionary(r => r.Label, r => r.Value);
        Assert.Equal("slots 1, 10", rows["Into the morning sun, slots 1–3, 10–12"]);
        Assert.Equal("no lighting in the file", rows["Into the course file's sun"]);

        // Played backwards, the same holes land in slots that miss the low sun.
        var back = RoutingExposure.For(SunPool, Order([.. Enumerable.Range(1, 18).Reverse()]) with { TwoTeeStart = true },
            new ExposureInputs(-33.9, null, null));
        Assert.Empty(back.MorningSun); Assert.Empty(back.EveningSun);
        Assert.Equal("Sunrise and sunset at 33.9° S, from the Place card.", RoutingExposure.SunNote(back));
    }

    [Fact]
    public void Wind_counts_holes_into_and_down_and_finds_runs_within_a_nine()
    {
        var rose = new WindRose { Sectors = [.. Enumerable.Range(0, 16).Select(i => new List<double> { 0.01, i == 0 ? 0.5 : 0, 0, 0, 0 })] };
        var e = RoutingExposure.For(SunPool, Order([.. Enumerable.Range(1, 18)]), new ExposureInputs(40, rose, null));
        Assert.Equal(0, e.WindFrom);                          // from the north, so every north-playing hole is into it
        Assert.Equal((7, 7), e.Into);
        Assert.Equal((0, 0), e.Down);
        Assert.Equal([(2, 7), (11, 17)], e.WindRuns.Select(r => (r.FromSlot, r.ToSlot)));
        Assert.Equal("2–7 into the wind; 11–17 into the wind", RoutingExposure.Rows(e).Single(r => r.Label == "Same wind 3+ holes running").Value);
        Assert.Equal("No wind rose on the Place card", RoutingExposure.Rows(RoutingExposure.For(SunPool, Order([.. Enumerable.Range(1, 18)]), ExposureInputs.None))
            .Single(r => r.Label == "Wind").Value);
    }

    [Fact]
    public void Crossing_lines_and_walks_are_found_and_crossed_pairs_are_not_also_buffers()
    {
        // Hole 3 plays east straight across hole 1; the walk from hole 2's green to hole 3's tee crosses hole 1 too.
        var pool = new HolePool([Hole(1, new(0, 0), 0), Hole(2, new(-1000, 0), 0), Hole(3, new(150, -150), 90)]);
        var e = RoutingExposure.For(pool, Order(1, 2, 3), ExposureInputs.None);
        var c = Assert.Single(e.Crossings);
        Assert.Equal((1, 3), (c.SlotA, c.SlotB));
        Assert.Equal(0, c.At.X, 6); Assert.Equal(-150, c.At.Z, 6);
        var w = Assert.Single(e.WalkCrossings);
        Assert.Equal((2, 1), (w.AfterSlot, w.Slot));
        Assert.Empty(e.Buffers);
        Assert.Equal("after 2 × 1", RoutingExposure.Rows(e).Single(r => r.Label == "Walks across a line of play").Value);
        // Lines that only meet end to end don't cross.
        Assert.Null(RoutingExposure.Crossing([new(0, 0), new(0, -100)], [new(0, -100), new(100, -100)]));
    }

    [Fact]
    public void Corridors_close_at_the_green_and_next_tee_only_count_when_the_holes_are_not_back_to_back()
    {
        // Hole 2's tee is 40 m from hole 1's green; hole 3 is far off.
        var pool = new HolePool([Hole(1, new(0, 0), 0), Hole(2, new(-40, -300), 90), Hole(3, new(-2000, -1000), 0)]);
        Assert.Empty(RoutingExposure.For(pool, Order(1, 2, 3), ExposureInputs.None).Buffers);

        var apart = RoutingExposure.For(pool, Order(1, 3, 2), ExposureInputs.None);
        var b = Assert.Single(apart.Buffers);
        Assert.Equal((1, 3, 44), (b.SlotA, b.SlotB, b.Yards));
        Assert.True(b.Overlap);
        Assert.Equal("1 & 3 (44)", RoutingExposure.Rows(apart).Single(r => r.Label.StartsWith("Corridors overlapping")).Value);
        Assert.Empty(apart.Tight);
    }

    [Fact]
    public void Corridor_sizes_match_the_routing_test()
    {
        Assert.Equal(RoutingCorridors.WidthYards, RoutingExposure.CorridorYards);
        Assert.Equal(RoutingCorridors.WidthYards + RoutingCorridors.ClearanceYards, RoutingExposure.TightYards);
        Assert.Equal(RoutingCorridors.BackToBackYards, RoutingExposure.BackToBackYards);
    }

    [Fact]
    public void Cassimbo_course_order_reports_every_row()
    {
        var course = Samples.Course("cassimbo.course"); var pool = HolePool.From(course);
        var r = RoutingMetrics.Report(course, pool, CourseRouting.CourseOrder(pool), exposure: new ExposureInputs(null, null, course.Atmosphere));
        var e = Assert.IsType<ExposureReport>(r.Exposure);
        Assert.True(e.LatitudeAssumed);
        Assert.Null(e.Wind);
        Assert.Empty(e.Crossings);
        Assert.All(e.Buffers, x => Assert.True(x.Yards < RoutingExposure.TightYards));
        Assert.Equal(8, RoutingExposure.Rows(e).Count());   // three sun rows, one wind row, four crossing and corridor rows
    }

    [Fact]
    public void The_suggester_charges_an_opening_tee_shot_into_the_rising_sun()
    {
        // A 140° tee shot is clear of the sunrise at 40° N but into it at 60° N, where the arc reaches 143°.
        Assert.False(RoutingExposure.IntoLowSun(140, 40, true));
        Assert.True(RoutingExposure.IntoLowSun(140, 60, true));
        var course = Samples.Course("cassimbo.course");
        var pool = Eighteen(new() { [1] = 140 });
        var o = new SuggestOptions { Results = 1, FirstHole = 1, LastHole = 18 };
        var south = Assert.Single(SequenceSuggester.Suggest(course, pool, o));
        var north = Assert.Single(SequenceSuggester.Suggest(course, pool, o with { Latitude = 60 }));
        Assert.Equal(south.Order, north.Order);
        Assert.Equal(250, north.Score - south.Score, 6);
    }
}
