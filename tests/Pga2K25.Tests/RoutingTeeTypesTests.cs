using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;
using Pga2K25.Maps;
using Pga2K25.Routing;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>D6, routing part: the hole simulator's tee-shot tags and same-type runs in the Routing Lab.</summary>
[Trait("Area", "Core")]
public class RoutingTeeTypesTests
{
    static CourseModel Cassimbo => Samples.Course("cassimbo.course");

    static HoleTypeTag Tag(params string[] shared) => new(shared.Length == 0 ? "··" : string.Concat(shared.Select(s => char.ToUpperInvariant(s[0]))), shared);

    [Fact]
    public void Type_runs_follow_each_type_and_stop_at_the_turn()
    {
        var pool = new HolePool(Enumerable.Range(1, 18).Select(i => new PoolHole(i, 4,
            [new Vec2(i * 100, 0)], [new Vec2(i * 100, 0), new Vec2(i * 100, 300)], [300])).ToList());
        var slots = pool.Holes.Select((h, i) => new SlotInfo(i + 1, h, false, null)).ToList();
        var tags = new Dictionary<int, HoleTypeTag>
        {
            [1] = Tag("heroic"), [2] = Tag("heroic"), [3] = Tag("heroic"), [4] = Tag("detour", "heroic"),
            [5] = Tag("detour"), [6] = Tag("detour"), [7] = Tag(),                       // 7: the pins share no type
            [8] = Tag("penal"), [9] = Tag("penal"), [10] = Tag("penal"), [11] = Tag("penal"),   // split by the turn
            [12] = Tag("detour", "heroic"), [13] = Tag("detour", "heroic"), [14] = Tag("detour", "heroic"),
            [16] = Tag("open"), [17] = Tag("open"), [18] = Tag("open"),                  // 15 isn't analysed
        };
        var runs = RoutingMetrics.TypeRuns(slots, id => tags.GetValueOrDefault(id));
        Assert.Equal(
            [(1, 4, "heroic", 4), (4, 6, "detour", 3), (12, 14, "detour + heroic", 3), (16, 18, "open", 3)],
            runs.Select(r => (r.FromSlot, r.ToSlot, r.Types, r.Count)));
    }

    [Fact]
    public void A_tag_follows_its_hole_to_another_slot_and_the_check_reports_or_judges()
    {
        var course = Cassimbo; var pool = HolePool.From(course);
        var order = CourseRouting.CourseOrder(pool);
        // Holes 1-3 heroic, the rest of the front nine detour or penal in turn, the back nine open and penal: all analysed.
        var tags = pool.Holes.ToDictionary(h => h.Id, h => h.Id <= 3 ? Tag("heroic") : h.Id <= 9 ? Tag(h.Id % 2 == 0 ? "detour" : "penal") : Tag(h.Id % 2 == 0 ? "open" : "penal"));
        HoleTypeTag? Of(int id) => tags.GetValueOrDefault(id);

        var r = RoutingMetrics.Report(course, pool, order, teeTypes: Of);
        Assert.Equal(18, r.TypesAnalysed);
        Assert.Equal("1–3: heroic", RoutingCardExport.TypeRunsText(r));

        // Swap holes 3 and 4: the run is broken, and slot 4's tag is hole 3's.
        var swapped = order with { Name = "Swap", Order = [1, 2, 4, 3, .. order.Order.Skip(4)] };
        var s = RoutingMetrics.Report(course, pool, swapped, teeTypes: Of);
        Assert.Equal("none", RoutingCardExport.TypeRunsText(s));
        Assert.Equal("H", RoutingCardExport.TypeLetters(s, s.Slots[3].Hole.Id));
        Assert.Equal("D", RoutingCardExport.TypeLetters(s, s.Slots[2].Hole.Id));

        // Under half analysed: reported, not judged. No tags at all: every hole "—" and nothing else changes.
        var few = RoutingMetrics.Report(course, pool, order, teeTypes: id => id <= 8 ? Of(id) : null);
        Assert.Equal("8 of 18 holes analysed", RoutingCardExport.TypeRunsText(few));
        var none = RoutingMetrics.Report(course, pool, order);
        Assert.Equal("0 of 18 holes analysed", RoutingCardExport.TypeRunsText(none));
        Assert.Equal("—", RoutingCardExport.TypeLetters(none, 1));
        Assert.Empty(none.TypeRuns);
        Assert.Equal(RoutingCardExport.Checks(r).Select(c => c.Label), RoutingCardExport.Checks(none).Select(c => c.Label));
        // Studio shows every check but the last in its grid, and the same-par runs under it: that must stay last.
        Assert.Equal("Same-par runs to review", RoutingCardExport.Checks(r).Last().Label);
        Assert.Equal("Same tee-shot runs (Power, back tee)", RoutingCardExport.Checks(r).SkipLast(1).Last().Label);
    }

    [Fact]
    public void The_simulators_types_become_the_tag()
    {
        var t = new HoleShotTypes(5, [
            new PinShotTypes(1, [ShotType.Detour, ShotType.Heroic], null),
            new PinShotTypes(2, [ShotType.Heroic, ShotType.Detour], null),
            new PinShotTypes(3, [ShotType.Heroic], null)]);
        Assert.Equal("DHH", HoleShotTypes.Letters(t));
        Assert.Equal(["heroic"], t.SharedNames);
        Assert.Equal("—", HoleShotTypes.Letters(null));
    }

    [Fact]
    public void The_routing_card_draws_the_type_column_with_every_tee()
    {
        var course = Cassimbo; var pool = HolePool.From(course);
        var r = RoutingMetrics.Report(course, pool, CourseRouting.CourseOrder(pool), teeTypes: id => Tag("heroic"));
        using var bmp = new SKBitmap(1100, 850);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(SKColors.White);
        RoutingCardExport.Draw(canvas, "Cassimbo", CourseLayers.From(course), pool, r, ["Red", "White", "Blue", "Black", "Gold"], "");
        Assert.Equal("1–9: heroic; 10–18: heroic", RoutingCardExport.TypeRunsText(r));
    }
}
