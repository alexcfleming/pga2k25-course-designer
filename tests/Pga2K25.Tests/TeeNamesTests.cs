using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;
using Pga2K25.YardageBook;

namespace Pga2K25.Tests;

/// <summary>With no names typed, every product calls a tee set by the colour the game gives it (7.8).</summary>
public class TeeNamesTests
{
    static readonly CourseModel Course = CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "cassimbo.course")).ReadModel();

    [Fact]
    public void Untyped_tees_take_the_games_colours()
    {
        Assert.Equal(["Red", "Green", "White", "Blue"], TeeSets.Known(Course, null));
        Assert.Equal(["Red", "Green", "White", "Blue"], TeeSets.Labels(Course, []));
    }

    [Fact]
    public void A_typed_name_wins_for_its_own_set_only()
        => Assert.Equal(["Red", "Members", "White", "Blue"], TeeSets.Known(Course, ["", "Members"]));

    [Fact]
    public void The_yardage_book_and_the_simulator_use_the_colours_too()
    {
        var a = HoleAnalysis.Analyze(Course, Maps.CourseLayers.From(Course), Course.Holes[0], new YardageOptions(), 0.6);
        Assert.Equal(["Red", "Green", "White", "Blue"], a.TeeSets.Select(t => t.Name));
        Assert.Equal(["Red", "Green", "White", "Blue"], Pga2K25.CourseCard.CourseBookBuilder.TeeChoices(Course, new CourseHoles()));
    }

    [Fact]
    public void A_sightline_answer_saved_as_T4_still_belongs_to_the_back_tee()
    {
        var live = new LiveChecks { Sightline = "All of it", SightlineTee = "T4" };
        Assert.Equal("All of it", live.SightlineFrom(new TeeInfo(3, "Blue", 400, default, 0)));
        Assert.Null(live.SightlineFrom(new TeeInfo(0, "Red", 300, default, 0)));
    }

    [Fact]
    public void Measure_lines_are_summed_up_in_one_sentence()
        => Assert.Equal("3 measure lines, 2 to 41 yd. The model is 0.5 ft off on average and 1.0 ft at most.",
            Pga2K25.Studio.ViewModels.WorkspaceViewModel.MeasureLineWords([(2, 1, 1), (41, -3, -3.5), (10, 6, 7)]));
}
