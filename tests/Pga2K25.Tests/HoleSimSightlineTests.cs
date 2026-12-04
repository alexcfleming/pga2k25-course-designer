using Pga2K25.HoleSim;

namespace Pga2K25.Tests;

/// <summary>Sightlines from the tee (4.7): what ground near the line of play the tee can see.</summary>
[Trait("Area", "HoleSim")]
public class HoleSimSightlineTests
{
    static string Cassimbo => Path.Combine(TestPaths.SamplesDir, "cassimbo.course");
    static readonly Lazy<(Pga2K25.CourseFormat.CourseModel Course, HoleModel Hole)> Hole3 = new(() =>
    {
        var file = Pga2K25.CourseFormat.CourseFile.Load(Cassimbo);
        var course = file.ReadModel();
        return (course, HoleModelBuilder.Build(course, file.Description, 3));
    });

    /// <summary>Flat ground with a ridge of <paramref name="heightFt"/> between 100 and 103 yds out from the tee.</summary>
    sealed class Ridge(double heightFt) : ITerrainModel
    {
        public string Id => "ridge";
        public string Name => "test ridge";
        public double HeightFt(FramePoint p) => p.Along is >= 100 and <= 103 ? heightFt : 0;
        public FramePoint Slope(FramePoint p) => new(0, 0);
    }

    [Theory]
    [InlineData(1.0, "All")] [InlineData(0.9, "All")] [InlineData(0.89, "Most")] [InlineData(0.6, "Most")]
    [InlineData(0.59, "Some")] [InlineData(0.1, "Some")] [InlineData(0.09, "None")] [InlineData(0, "None")]
    public void Shares_read_as_the_live_checks_answers(double share, string word) => Assert.Equal(word, Sightlines.Word(share));

    [Fact]
    public void Answers_are_compared_in_steps()
    {
        Assert.Equal(1, Sightlines.StepsApart("Most", "Some"));
        Assert.Equal(3, Sightlines.StepsApart("All", "None"));
        Assert.Equal(0, Sightlines.StepsApart("Some", "Some"));
        Assert.Null(Sightlines.StepsApart(null, "Some"));
    }

    [Fact]
    public void On_flat_ground_everything_is_in_view()
    {
        var m = Hole3.Value.Hole;
        var r = Sightlines.FromTee(m, FlatTerrain.Instance);
        Assert.Equal(1, r.LandingShare);
        Assert.Equal(1, r.GreenShare);
        Assert.Equal("All", r.Answer);
        Assert.Null(r.LineHiddenFrom);
        Assert.Empty(r.Hidden);
        Assert.All(r.Pins, p => Assert.True(p.Cup && p.Flag));
    }

    [Fact]
    public void A_low_ridge_hides_the_ground_just_past_it_and_a_taller_eye_sees_over()
    {
        var m = Hole3.Value.Hole;   // par 5, green about 528 yds out
        // Eye 5.5 ft over a 4 ft ridge at 100 yds: ground is hidden until 100 / (1 − 4/5.5) ≈ 367 yds.
        var low = Sightlines.FromTee(m, new Ridge(4));
        Assert.Equal("None", low.Answer);
        Assert.Equal(0, low.LandingShare);
        Assert.Equal(1, low.GreenShare);
        Assert.InRange(low.LineHiddenFrom!.Value, 100, 108);
        Assert.All(low.Hidden.Concat(low.HiddenLanding), p => Assert.InRange(p.Along, 100, 370));

        // Eye 10 ft: hidden only until 100 / (1 − 0.4) ≈ 167 yds, so the 300–350 fairway is in view.
        var tall = Sightlines.FromTee(m, new Ridge(4), new SightlineSettings { EyeFeet = 10 });
        Assert.Equal("All", tall.Answer);
        Assert.All(tall.Hidden, p => Assert.InRange(p.Along, 100, 170));
    }

    [Fact]
    public void A_wall_hides_everything_beyond_it_flags_included()
    {
        var m = Hole3.Value.Hole;
        var r = Sightlines.FromTee(m, new Ridge(30));
        Assert.Equal(0, r.GreenShare);
        Assert.Equal("None", r.Answer);
        Assert.All(r.Pins, p => Assert.False(p.Cup || p.Flag));
        Assert.Equal(0, r.FlagsSeen);
    }

    [Fact]
    public void Every_tee_gets_its_own_answer_and_the_chosen_tee_matches_its_own_run()
    {
        var m = Hole3.Value.Hole;
        var all = Sightlines.FromEveryTee(m, new Ridge(4));
        Assert.Equal(m.Tees.Select(t => t.Name), all.Select(r => r.Tee));
        var mine = all[m.TeeIndex];
        var direct = Sightlines.FromTee(m, new Ridge(4));
        Assert.Equal(direct.LandingShare, mine.LandingShare);
        Assert.Equal(direct.LineHiddenFrom, mine.LineHiddenFrom);
        // A forward tee stands closer to the ridge, so the ground it hides runs out sooner.
        var front = all.OrderBy(r => r.Eye.Along).Last();
        Assert.True(front.Eye.Along > 0);
        Assert.True(front.Hidden.Concat(front.HiddenLanding).Max(p => p.Along) < mine.Hidden.Concat(mine.HiddenLanding).Max(p => p.Along));
    }

    [Fact]
    public void The_assumption_sheet_carries_the_eye_and_flag_rows()
    {
        var sheet = AssumptionSheet.Load();
        var s = sheet.Sightline();
        Assert.Equal(5.5, s.EyeFeet);
        Assert.Equal(7, s.FlagFeet);
        Assert.True(sheet["sight.eye"].IsPlaceholder);
        Assert.DoesNotContain(sheet.PlaceholdersFor("power", terrain: true, wind: true), r => r.Group == "Sightlines");
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Cassimbo_hole_3_from_the_back_tee_sees_some_of_the_landing_area_and_one_flag()
    {
        var (course, m) = Hole3.Value;
        var terrain = ReplayTerrain.Smoothed(course, m, 8);
        var r = Sightlines.FromTee(m, terrain);
        Assert.Equal("Some", r.Answer);
        Assert.InRange(r.LandingShare!.Value, 0.35, 0.6);   // 49 % when built
        Assert.InRange(r.LineHiddenFrom!.Value, 290, 350);  // 321 yds when built
        Assert.Equal(new[] { 3 }, r.Pins.Where(p => p.Flag).Select(p => p.Pin));
        var png = Sightlines.RenderPng(m, r, 1);
        Assert.True(png.Length > 1000);
    }
}
