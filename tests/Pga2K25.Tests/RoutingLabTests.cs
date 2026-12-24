using Pga2K25.CourseFormat;
using Pga2K25.Routing;

namespace Pga2K25.Tests;

/// <summary>4.6: Routing Lab — the hole pool, routings, metrics, the clubhouse, saving and the suggester.</summary>
[Trait("Area", "Core")]
public class RoutingLabTests
{
    static CourseModel Cassimbo => Samples.Course("cassimbo.course");
    static string CassimboPath => Path.Combine(TestPaths.SamplesDir, "cassimbo.course");

    [Fact]
    public void Course_order_yardages_are_the_games_own_tee_set_lengths()
    {
        var course = Cassimbo; var pool = HolePool.From(course);
        Assert.Equal(18, pool.Holes.Count);
        Assert.Equal(18, pool.Plays);
        foreach (var h in course.Holes)
            for (int s = 0; s < pool.TeeSets; s++)
                Assert.Equal((int)Math.Round(h.TeeSetLength(s) / 0.9144), pool[h.Number].YardsAt(s));
        var r = RoutingMetrics.Report(course, pool, CourseRouting.CourseOrder(pool));
        Assert.Equal(72, r.Par);
        Assert.Equal(7218, r.YardsTotal[^1]);            // the back tees, as the scorecard maps show
        Assert.Empty(r.Routing.OutOfPlay);
        Assert.All(r.Slots, s => Assert.False(s.Moved));
    }

    [Fact]
    public void Reordering_moves_holes_between_slots_without_changing_their_yards()
    {
        var course = Cassimbo; var pool = HolePool.From(course);
        int[] order = [1, 3, 4, 5, 6, 7, 8, 2, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18];
        var routing = new CourseRouting { Name = "Swap", Order = [.. order] }.WithOutOfPlay(pool);
        Assert.Null(routing.Problem(pool));
        var r = RoutingMetrics.Report(course, pool, routing);
        Assert.Equal(pool[2].YardsAt(3), r.Slots[7].Hole.YardsAt(3));
        Assert.True(r.Slots[7].Moved);
        Assert.Equal(RoutingMetrics.Report(course, pool, CourseRouting.CourseOrder(pool)).YardsTotal, r.YardsTotal);
        // Walk after slot i: green of slot i to the back tee of slot i + 1, never tee to tee.
        Assert.Equal(HolePool.YardsBetween(pool[8].Green, pool[2].BackTee), r.Slots[6].WalkAfter);
        Assert.Null(r.Slots[^1].WalkAfter);
        Assert.Equal(r.Slots.Take(17).Sum(s => s.WalkAfter!.Value), r.TotalWalk);
        Assert.Equal(r.Slots[8].WalkAfter, r.TurnWalk);
    }

    [Fact]
    public void A_routing_with_duplicates_or_too_few_holes_cant_be_saved()
    {
        var pool = HolePool.From(Cassimbo);
        var dup = new CourseRouting { Name = "Dup", Order = [1, 1, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18] }.WithOutOfPlay(pool);
        Assert.Contains("twice", dup.Problem(pool));
        var shortRouting = new CourseRouting { Name = "Short", Order = [.. Enumerable.Range(1, 17)] }.WithOutOfPlay(pool);
        Assert.Contains("plays 18", shortRouting.Problem(pool));
        Assert.Equal([18], shortRouting.OutOfPlay.Select(o => o.Id));
        Assert.Equal("rested", shortRouting.OutOfPlay[0].Kind);
        var gone = new CourseRouting { Name = "Gone", Order = [.. Enumerable.Range(1, 17), 40] };
        Assert.Contains("isn't in the course", gone.Problem(pool));
    }

    [Fact]
    public void Same_par_runs_are_three_or_more_and_never_cross_the_turn()
    {
        var pool = new HolePool(Enumerable.Range(1, 18).Select(i => new PoolHole(i, i is >= 7 and <= 12 ? 4 : i % 2 == 0 ? 3 : 5,
            [new Vec2(i * 100, 0)], [new Vec2(i * 100, 0), new Vec2(i * 100, 300)], [300 + i])).ToList());
        var slots = pool.Holes.Select((h, i) => new SlotInfo(i + 1, h, false, null)).ToList();
        var runs = RoutingMetrics.Runs(slots, 0);
        // Holes 7–12 are all par 4, but the turn splits them into 7–9 and 10–12.
        Assert.Equal(2, runs.Count);
        Assert.Equal((7, 9, 4, 3), (runs[0].FromSlot, runs[0].ToSlot, runs[0].Par, runs[0].Count));
        Assert.Equal((10, 12), (runs[1].FromSlot, runs[1].ToSlot));
        Assert.Equal(2, runs[0].SpreadYards);            // 307–309 yds
    }

    [Fact]
    public void The_clubhouse_is_a_building_else_the_routings_own_first_tee()
    {
        var course = Cassimbo; var pool = HolePool.From(course);
        var club = ClubhouseLocator.Locate(course, pool, CourseRouting.CourseOrder(pool));
        Assert.True(club.FromBuilding);
        Assert.Contains("Clubhouse", club.Asset);
        var routing = new CourseRouting { Name = "Start at 10", Order = [10, 11, 12, 13, 14, 15, 16, 17, 18, 1, 2, 3, 4, 5, 6, 7, 8, 9] }.WithOutOfPlay(pool);
        var fallback = ClubhouseLocator.Locate([], pool, routing);
        Assert.False(fallback.FromBuilding);
        Assert.Equal(pool[10].BackTee, fallback.At);
        Assert.Equal("1st tee (no clubhouse in file)", fallback.Label);
    }

    [Fact]
    public void Routings_save_beside_studio_and_a_changed_course_is_flagged_stale()
    {
        string folder = Path.Combine(Path.GetTempPath(), "pga2k25-routing-" + Guid.NewGuid().ToString("N"));
        string copy = Path.Combine(folder, "course.course");
        try
        {
            Directory.CreateDirectory(folder);
            File.Copy(CassimboPath, copy);
            var before = File.ReadAllBytes(copy); var when = File.GetLastWriteTimeUtc(copy);
            var pool = HolePool.From(Cassimbo);
            var file = RoutingStore.Load("Cassimbo", copy, pool, out bool stale, folder);
            Assert.False(stale);
            Assert.Single(file.Routings);                     // the fixed course order
            var swap = new CourseRouting { Name = "Swap", Tag = "Event", Order = [1, 3, 2, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18] }.WithOutOfPlay(pool);
            RoutingStore.Save(file with { Routings = [.. file.Routings, swap] }, copy, pool, folder);
            var again = RoutingStore.Load("Cassimbo", copy, pool, out stale, folder);
            Assert.False(stale);
            Assert.Equal(["Course order", "Swap"], again.Routings.Select(r => r.Name));
            Assert.Equal(swap.Order, again.Routings[1].Order);
            // The course file is never written.
            Assert.Equal(before, File.ReadAllBytes(copy));
            Assert.Equal(when, File.GetLastWriteTimeUtc(copy));
            // A different course file (here: one byte appended) makes the saved routings stale.
            File.AppendAllText(copy, " ");
            RoutingStore.Load("Cassimbo", copy, pool, out stale, folder);
            Assert.True(stale);
            Assert.Throws<InvalidOperationException>(() => RoutingStore.Save(again with { Routings = [.. again.Routings, swap with { Name = "Bad", Order = [1, 1] }] }, copy, pool, folder));
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    [Fact]
    public void The_suggester_is_deterministic_and_keeps_its_constraints()
    {
        var course = Cassimbo; var pool = HolePool.From(course);
        var o = new SuggestOptions { ParOut = 36, ParIn = 36, MaxParRun = 2, FirstHole = 1, LastHole = 18, MaxWalkYards = 350, Results = 5 };
        var a = SequenceSuggester.Suggest(course, pool, o);
        var b = SequenceSuggester.Suggest(course, pool, o);
        Assert.Equal(5, a.Count);
        Assert.Equal(a.Select(s => string.Join(",", s.Order)), b.Select(s => string.Join(",", s.Order)));
        Assert.All(a, s =>
        {
            Assert.Equal(1, s.Order[0]); Assert.Equal(18, s.Order[^1]);
            Assert.Equal((36, 36), (s.Report.ParOut, s.Report.ParIn));
            Assert.Empty(s.Report.Runs);
            Assert.True(s.Report.LongestWalk <= 350);
            Assert.Equal(18, s.Order.Distinct().Count());
        });
        Assert.True(a.Zip(a.Skip(1)).All(p => p.First.Score <= p.Second.Score));
        // Resting a hole on an 18-hole course leaves too few to play: no suggestions.
        Assert.Empty(SequenceSuggester.Suggest(course, pool, o with { MustRest = new HashSet<int> { 10 } }));
    }

    [Fact]
    public void A_long_check_value_wraps_under_its_label_instead_of_over_it()
    {
        static float Chars(string t) => t.Length;   // one unit a character
        // Fits beside the label: unchanged.
        Assert.Equal(["none"], RoutingCardExport.WrapValue("none", 10, 40, Chars));
        // Too long: breaks after commas, the first line in the room beside the label, the rest in the full width.
        string v = "10 & 12 (34), 2 & 8 (41), 12 & 14 (44), 13 & 16 (50), 13 & 17 (59)";
        var lines = RoutingCardExport.WrapValue(v, 26, 40, Chars);
        Assert.All(lines.Select((l, i) => (l, i)), x => Assert.True(Chars(x.l) <= (x.i == 0 ? 26 : 40), x.l));
        Assert.Equal(v, string.Join(" ", lines));
        // Not one item fits beside the label: the value starts on the next line.
        Assert.Equal("", RoutingCardExport.WrapValue(v, 5, 40, Chars)[0]);
        // Past three lines, the last says how many are left out, and nothing is lost from the count.
        var many = string.Join(", ", Enumerable.Range(1, 30).Select(n => $"{n} & {n + 1} ({60 + n})"));
        var cut = RoutingCardExport.WrapValue(many, 30, 40, Chars);
        Assert.Equal(3, cut.Count);
        Assert.All(cut, l => Assert.True(Chars(l) <= 40, l));
        int shown = cut.Sum(l => l.Split(", ").Count(x => x.Contains('&')));
        Assert.EndsWith($"… and {30 - shown} more", cut[^1]);
    }

    [Theory]
    // Dropped on the line above row "before": the hole lands there and the holes between shift one.
    [InlineData(5, 2, 2)]     // up: above row 2
    [InlineData(2, 6, 5)]     // down: above row 6, so it ends 5th once it has left slot 2
    [InlineData(3, 19, 18)]   // to the end, below the last row
    [InlineData(1, 1, 1)]     // its own line: no move
    [InlineData(4, 5, 4)]     // the line just below itself: no move
    public void A_drop_between_rows_lands_where_the_gold_line_was(int from, int before, int slot) =>
        Assert.Equal(slot, Pga2K25.Studio.ViewModels.RoutingLabViewModel.DropSlot(from, before));

    [Fact]
    public void Map_badges_are_where_the_map_draws_them_one_per_hole()
    {
        var course = Cassimbo; var pool = HolePool.From(course);
        var layers = Pga2K25.Maps.CourseLayers.From(course);
        var routing = new CourseRouting { Name = "Two out", Order = [.. Enumerable.Range(1, 18)] }.WithOutOfPlay(pool);
        var report = RoutingMetrics.Report(course, pool, routing);
        var badges = RoutingMap.Badges(layers, pool, report, 1300, 900);
        Assert.Equal(18, badges.Count(b => b.Slot is not null));
        Assert.Equal(pool.Holes.Count, badges.Count);
        Assert.Equal(Enumerable.Range(1, 18), badges.Where(b => b.Slot is not null).Select(b => b.Slot!.Value).Order());
        // Each badge is a white disc on the drawn map: most of the ground inside its ring, round the number, is white.
        using var bmp = SkiaSharp.SKBitmap.Decode(RoutingMap.RenderPng(layers, pool, report, 1300, 900));
        foreach (var b in badges)
        {
            int white = 0, all = 0;
            for (int dy = -(int)b.Radius; dy <= b.Radius; dy++)
                for (int dx = -(int)b.Radius; dx <= b.Radius; dx++)
                {
                    if (dx * dx + dy * dy > 0.6 * b.Radius * b.Radius) continue;
                    all++;
                    var c = bmp.GetPixel((int)Math.Round(b.X) + dx, (int)Math.Round(b.Y) + dy);
                    if (c.Red > 245 && c.Green > 245 && c.Blue > 245) white++;
                }
            Assert.True(white > all / 3, $"no badge at slot {b.Slot} (club {b.HoleId}): {white} of {all} white");
        }
    }

    [Theory]
    // A drag held near the page's top or bottom edge scrolls it, faster nearer the edge; nothing in between.
    [InlineData(0, -24)]
    [InlineData(28, -12)]
    [InlineData(56, 0)]
    [InlineData(400, 0)]
    [InlineData(744, 0)]
    [InlineData(772, 12)]
    [InlineData(800, 24)]
    [InlineData(-30, -24)]   // past the edge: full speed, no faster
    public void A_drag_near_the_page_edge_scrolls_it(double y, double step) =>
        Assert.Equal(step, Pga2K25.Studio.Views.RoutingLabView.EdgeScrollStep(y, 800), 6);

    [Trait("Area", "Core")]
    public class KeyAndComparison
    {
        [Fact]
        public void Checks_compare_only_once_there_is_another_routing()
        {
            string folder = Path.Combine(Path.GetTempPath(), $"routings-compare-{Guid.NewGuid():N}");
            try
            {
                var lab = new Pga2K25.Studio.ViewModels.RoutingLabViewModel(CassimboPath, "Cassimbo", folder, "", folder);
                Assert.False(lab.CanCompare);
                Assert.NotEmpty(lab.Checks);
                Assert.All(lab.Checks, c => Assert.Equal("", c.Theirs));

                lab.MoveSlot(5, 2);   // starts Routing 1, now open beside the course order
                Assert.True(lab.CanCompare);
                Assert.Equal(["Course order"], lab.CompareNames);
                Assert.Equal(("Routing 1", "Course order"), (lab.Checks[0].Mine, lab.Checks[0].Theirs));

                lab.RoutingPills[0].SelectCommand.Execute(null);   // the course order: compared with the other, not itself
                Assert.Equal(["Routing 1"], lab.CompareNames);
                Assert.Equal(("Course order", "Routing 1"), (lab.Checks[0].Mine, lab.Checks[0].Theirs));
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
        }

        [Fact]
        public void The_key_lists_the_marks_on_the_map_and_draws_each()
        {
            var all = RoutingMapKey.For(new ExposureLayers(true, true, true, true), anyOutOfPlay: true);
            Assert.Equal(Enum.GetValues<RoutingMark>().Order(), all.Select(k => k.Mark).Order());
            var bare = RoutingMapKey.For(ExposureLayers.None, anyOutOfPlay: false).Select(k => k.Mark);
            Assert.Equal([RoutingMark.Par3, RoutingMark.Par4, RoutingMark.Par5, RoutingMark.Walk, RoutingMark.Clubhouse], bare);
            var pictures = all.Select(k => Convert.ToBase64String(RoutingMapKey.RenderPng(k.Mark))).ToList();
            Assert.Equal(pictures.Count, pictures.Distinct().Count());   // none blank, no two alike
        }
    }

    [Trait("Area", "Core")]
    public class Undo
    {
        [Fact]
        public void Undo_steps_back_through_moves_and_the_routing_a_move_started()
        {
            string folder = Path.Combine(Path.GetTempPath(), $"routings-undo-{Guid.NewGuid():N}");
            try
            {
                var lab = new Pga2K25.Studio.ViewModels.RoutingLabViewModel(CassimboPath, "Cassimbo", folder, "", folder);
                Assert.False(lab.CanUndo);
                int[] Order() => [.. lab.Sequence.Select(s => int.Parse(s.From.Split(' ')[^1]))];

                lab.MoveSlot(5, 2);                    // course order is fixed: this starts Routing 1
                Assert.Equal([1, 5, 2, 3, 4], Order()[..5]);
                lab.SwapSlots(1, 2);
                Assert.Equal([5, 1, 2, 3, 4], Order()[..5]);
                lab.MoveSlot(3, 3);                    // no change: nothing to undo for it
                Assert.True(lab.CanUndo);
                Assert.Equal("Undo swapping slots 1 and 2 (Ctrl+Z)", lab.UndoTip);

                lab.UndoCommand.Execute(null);         // back to the move
                Assert.Equal([1, 5, 2, 3, 4], Order()[..5]);
                lab.UndoCommand.Execute(null);         // back to the course order, Routing 1 gone
                Assert.Equal(Enumerable.Range(1, 18), Order());
                Assert.False(lab.CanUndo);
                Assert.Single(lab.Routings);
                // Saved each time: a fresh lab on the same folder sees only the course order.
                Assert.Single(new Pga2K25.Studio.ViewModels.RoutingLabViewModel(CassimboPath, "Cassimbo", folder, "", folder).Routings);
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
        }
    }
}
