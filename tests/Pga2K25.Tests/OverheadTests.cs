using System.Text.Json;
using System.Text.RegularExpressions;
using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;
using Pga2K25.Overhead;
using Pga2K25.Studio.ViewModels;

namespace Pga2K25.Tests;

/// <summary>The overhead playthrough: the simulator's plays from above, the map they are drawn on, and the page.</summary>
[Trait("Area", "HoleSim")]
public class OverheadTests
{
    static PlaythroughPlan Plan(int par, double expected, double carry, double total, Ground on, double puttFeet = 20) => new(1, par, "T4", 400, 1, "Power", "calm",
        [new("Tee shot", "Driver", new(0, 0), new(0, -carry * 0.9144), new(0, -total * 0.9144), on, on, carry, total, 28, 6, 0, "")],
        [new([new(0, -total * 0.9144), new(0, -400 * 0.9144)], 0.1, true, puttFeet)], expected, []);

    static OverheadHole Hole(int par, params OverheadWay[] ways) => new(1, par, 400, new(0, 0), 1, ways);

    [Theory]
    [InlineData("6", new[] { 6 })]
    [InlineData("6-9", new[] { 6, 7, 8, 9 })]
    [InlineData("6, 8,12-13", new[] { 6, 8, 12, 13 })]
    public void Holes_read_as_one_a_run_or_a_list(string text, int[] holes) => Assert.Equal(holes, OverheadOptions.ParseHoles(text));

    [Theory, InlineData("9-6"), InlineData("six"), InlineData("1-2-3")]
    public void Holes_that_make_no_sense_are_refused(string text) => Assert.Throws<ArgumentException>(() => OverheadOptions.ParseHoles(text));

    [Fact]
    public void Holes_are_named_as_people_say_them()
    {
        Assert.Equal("hole 6", OverheadBuilder.HolesText([6]));
        Assert.Equal("holes 6-9", OverheadBuilder.HolesText([6, 7, 8, 9]));
        Assert.Equal("holes 6, 8, 12", OverheadBuilder.HolesText([6, 8, 12]));
    }

    [Fact]
    public void The_panel_says_what_the_shot_does_and_how_the_ways_compare()
    {
        var a = new OverheadWay("A", -10, 0, Plan(4, 4.574, 323, 362, Ground.Fairway));
        var b = new OverheadWay("B", 1, 0, Plan(4, 4.656, 326, 326, Ground.Bunker));
        var hole = Hole(4, a, b);
        Assert.Equal("Driver, left of the aim marker", OverheadWords.Title(hole, a));
        Assert.Equal("Driver, at the aim marker", OverheadWords.Title(hole, b));
        // 4.57 against 4.66: the gap is the printed figures' own, so the sentence adds up.
        Assert.Contains("4.57 strokes this way, 0.09 better than line B.", OverheadWords.Text(hole, a));
        Assert.StartsWith("The drive carries 326 yards and stops in a bunker", OverheadWords.Text(hole, b));
        Assert.Contains("0.09 worse than line A.", OverheadWords.Text(hole, b));
        // A drive that reaches the green but isn't putted from there says how far is left, not how long a later putt was.
        var driven = Plan(4, 4.1, 322, 364, Ground.Green, 2);
        driven = driven with { Shots = [.. driven.Shots, driven.Shots[0] with { Kind = "Approach", From = driven.Shots[0].Finish }] };
        Assert.StartsWith("The drive carries 322 yards and runs out to 364, on the green, leaving 36.", OverheadWords.Text(Hole(4, new OverheadWay("A", 0, 0, driven)), new OverheadWay("A", 0, 0, driven)));
        var three = new OverheadWay("A", 6, 0, Plan(3, 3.2, 160, 168, Ground.Green));
        Assert.Equal("Driver, right of the pin", OverheadWords.Title(Hole(3, three), three));
        Assert.Equal("The tee shot carries 160 yards and runs out to 168, on the green, 20 feet from the pin. The simulator expects 3.20 strokes this way.", OverheadWords.Text(Hole(3, three), three));
    }

    [Fact]
    public void Thinning_a_line_keeps_its_ends_and_its_shape()
    {
        var line = Enumerable.Range(0, 200).Select(i => new Vec2(i, Math.Sin(i / 15.0) * 10)).ToList();
        var thin = OverheadMap.Thin(line, 0.2);
        Assert.Equal(line[0], thin[0]); Assert.Equal(line[^1], thin[^1]);
        Assert.True(thin.Count < line.Count / 3);
        double Off(Vec2 p) => Enumerable.Range(1, thin.Count - 1).Min(i =>
        {
            var d = thin[i] - thin[i - 1]; var e = p - thin[i - 1]; double t = Math.Clamp((e.X * d.X + e.Z * d.Z) / (d.X * d.X + d.Z * d.Z), 0, 1);
            return Vec2.Distance(p, thin[i - 1] + d * t);
        });
        Assert.All(line, p => Assert.True(Off(p) <= 0.2 + 1e-9));
        // A closed ring starts where it ends and must not fold away.
        var ring = Enumerable.Range(0, 73).Select(i => new Vec2(Math.Cos(i * Math.PI / 36) * 20, Math.Sin(i * Math.PI / 36) * 20)).ToList();
        ring[^1] = ring[0];
        Assert.InRange(OverheadMap.Thin(ring, 0.2).Count, 12, 72);
    }

    [Fact]
    public void Studio_picks_a_run_that_never_runs_backwards()
    {
        string folder = Path.Combine(Path.GetTempPath(), $"overhead-{Guid.NewGuid():N}");
        var vm = new OverheadViewModel(Path.Combine(TestPaths.SamplesDir, "cassimbo.course"), "Cassimbo", folder, "");
        Assert.True(vm.CanBuild); Assert.False(vm.CanSaveVideo);
        Assert.Equal((1, 1), (vm.FirstHole, vm.LastHole));
        vm.FirstHole = 6; Assert.Equal(6, vm.LastHole);
        vm.LastHole = 9; Assert.Equal([6, 7, 8, 9], vm.Options().Holes);
        vm.LastHole = 4; Assert.Equal((4, 4), (vm.FirstHole, vm.LastHole));
        // The back tee is each hole's own; the others count from the shortest.
        Assert.Equal(OverheadViewModel.BackTee, vm.Tees[0]); Assert.Null(vm.Options().TeeIndex);
        vm.Tee = vm.Tees[^1]; Assert.Equal(0, vm.Options().TeeIndex);
        Assert.Equal(Path.Combine(folder, "Overhead playthroughs", "Cassimbo - Holes 6-9 (Back tee, pin 1, Power Drive).mp4"), vm.VideoPath("holes 6-9 (Back tee, pin 1, Power Drive)"));
        vm.Way = OverheadViewModel.SecondWay; vm.Shape = OverheadViewModel.Phone;
        Assert.EndsWith("way B phone.mp4", vm.VideoPath("hole 6"));
        Assert.False(Directory.Exists(folder));   // nothing is written until something is built
    }

    [Fact]
    public void A_course_that_cannot_be_read_says_so()
    {
        var vm = new OverheadViewModel(Path.Combine(TestPaths.SamplesDir, "not-there.course"), "Nowhere", Path.GetTempPath(), "");
        Assert.False(vm.CanBuild);
        Assert.StartsWith("The course couldn't be read", vm.Status);
    }

    /// <summary>The whole way through on the feature fixture's par 4 and par 3 (a pond, bunkers): plays, map and page.</summary>
    [Trait("Speed", "Slow")]
    public class Page
    {
        static string Features => FeatureCourseTests.FeaturesPath;

        static readonly Lazy<(CourseModel Course, OverheadOptions Options, IReadOnlyList<OverheadHole> Holes, string Html)> Built = new(() =>
        {
            var file = CourseFile.Load(Features); var course = file.ReadModel();
            var names = new CourseHoles(); names.Entry(2).Name = "Pond </script> & \"Reeds\"";
            var options = new OverheadOptions { Holes = [1, 2], Names = names, Credit = "A. Designer", CellMetres = 2, Settings = new RunSettings { SamplesPerAim = 200 } };
            // The par 4 offers two ways with a long 3-wood: that is what this fixture is for, whatever the shipped club goes.
            var sheet = AssumptionSheet.Load(); Assert.Null(sheet["player.power.3wood"].TrySet("285, 9, 13", DateTime.UtcNow));
            var holes = OverheadPlans.Build(course, file.Description, FileStamp.Read(Features), sheet, options, out var skipped);
            Assert.Empty(skipped);
            return (course, options, holes, OverheadBuilder.Html(course, "Feature course", holes, options));
        });

        static JsonDocument Data(string html) => JsonDocument.Parse(Regex.Match(html, "<script id=\"data\" type=\"application/json\">(.*?)</script>", RegexOptions.Singleline).Groups[1].Value);

        [Fact]
        public void Each_way_is_its_own_line_and_the_best_comes_first()
        {
            var holes = Built.Value.Holes;
            Assert.Equal([1, 2], holes.Select(h => h.Number));
            Assert.All(holes, h =>
            {
                Assert.InRange(h.Ways.Count, 1, 2);
                Assert.Equal("A", h.Ways[0].Letter);
                Assert.True(h.Ways[0].Plan.Expected <= h.Ways[^1].Plan.Expected + 1e-9);
                Assert.All(h.Ways, w => Assert.Equal(h.Tee, w.Plan.Shots[0].From));
            });
            // Two ways are two different tee shots.
            Assert.Contains(holes, h => h.Ways.Count == 2 && h.Ways[0].Plan.Shots[0].Finish != h.Ways[1].Plan.Shots[0].Finish);
        }

        [Fact]
        public void The_page_is_one_file_with_the_map_plays_and_credits_inside()
        {
            var (_, _, holes, html) = Built.Value;
            Assert.DoesNotContain("{{", Regex.Replace(html, "base64,[A-Za-z0-9+/=]+", ""));
            Assert.DoesNotMatch("(src|href)=[\"']?https?:", html);
            Assert.Contains(OverheadBuilder.ClipObject, html);
            foreach (var credit in new[] { "Inspired by GroundWorthKnowing", "by AGFX, freesound.org, CC BY 4.0", "Course design by A. Designer" }) Assert.Contains(credit, html);
            Assert.Contains(System.Net.WebUtility.HtmlEncode(Attribution.Text), html);
            using var data = Data(html); var root = data.RootElement;
            Assert.Equal("Feature course", root.GetProperty("holes")[0].GetProperty("name").GetString());
            Assert.Equal("Pond </script> & \"Reeds\"", root.GetProperty("holes")[1].GetProperty("name").GetString());
            var kinds = root.GetProperty("shapes").EnumerateArray().Select(s => s.GetProperty("k").GetString()).ToHashSet();
            Assert.Superset(new HashSet<string?> { "fairway", "green", "bunker", "water" }, kinds);
            Assert.Equal(holes[0].Ways.Count, root.GetProperty("holes")[0].GetProperty("ways").GetArrayLength());
            Assert.NotEqual(0, root.GetProperty("contours").GetArrayLength());
        }

        [Fact]
        public void The_map_holds_every_shot_and_its_picture_lines_up_with_the_ground()
        {
            var (course, _, holes, html) = Built.Value;
            using var data = Data(html); var root = data.RootElement;
            double w = root.GetProperty("w").GetDouble(), h = root.GetProperty("h").GetDouble();
            foreach (var hole in root.GetProperty("holes").EnumerateArray())
                foreach (var way in hole.GetProperty("ways").EnumerateArray())
                    foreach (var shot in way.GetProperty("shots").EnumerateArray())
                        foreach (var end in new[] { "from", "land", "finish" })
                        {
                            Assert.InRange(shot.GetProperty(end)[0].GetDouble(), 300, w - 300);
                            Assert.InRange(shot.GetProperty(end)[1].GetDouble(), 300, h - 300);
                        }
            // The replayed ground reaches past the window on every side, by the same few metres.
            var p = root.GetProperty("picture").EnumerateArray().Select(x => x.GetDouble()).ToArray();
            Assert.InRange(p[0], -30, 0); Assert.InRange(p[1], -30, 0);
            Assert.InRange(p[0] + p[2], w, w + 30); Assert.InRange(p[1] + p[3], h, h + 30);
            // North up, east right: game north is -Z and east is -X.
            var tee = holes[0].Tee; var pin = course.Holes.First(x => x.Number == 1).Pins[0]; var first = root.GetProperty("holes")[0];
            Assert.Equal(tee.X - pin.X, first.GetProperty("pin")[0].GetDouble() - first.GetProperty("tee")[0].GetDouble(), 1);
            Assert.Equal(pin.Z - tee.Z, first.GetProperty("pin")[1].GetDouble() - first.GetProperty("tee")[1].GetDouble(), 1);
        }
    }

    [Fact]
    public void A_hole_the_simulator_cannot_play_is_named()
    {
        string path = Path.Combine(TestPaths.SamplesDir, "berwick-coast.course");   // a routing with no greens built
        var file = CourseFile.Load(path); var course = file.ReadModel(); int bad = course.Holes[0].Number;
        var error = Assert.Throws<InvalidOperationException>(() => OverheadPlans.Build(course, file.Description, FileStamp.Read(path), AssumptionSheet.Load(), new OverheadOptions { Holes = [bad] }, out _));
        Assert.Contains($"hole {bad}", error.Message);
        Assert.Throws<ArgumentException>(() => OverheadPlans.Build(course, file.Description, FileStamp.Read(path), AssumptionSheet.Load(), new OverheadOptions { Holes = [40] }, out _));
    }
}
