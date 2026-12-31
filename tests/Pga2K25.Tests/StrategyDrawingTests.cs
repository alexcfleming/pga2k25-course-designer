using Pga2K25.CourseFormat;
using Pga2K25.StrategySheet;
using SkiaSharp;
using Xunit;

namespace Pga2K25.Tests;

/// <summary>Where the 3D pictures are taken from, and where handwritten notes are put.</summary>
[Trait("Area", "HoleSim")]
public class StrategyDrawingTests
{
    [Fact]
    public void A_point_lands_on_the_picture_where_the_camera_sees_it()
    {
        var view = new StillView(new(0, 10, 0), new(0, 10, 100), 60, 1000, 1000);   // level, looking up +Z
        var mid = view.Project(new(0, 10, 50))!.Value;
        Assert.Equal(500, mid.X, 2); Assert.Equal(500, mid.Y, 2);
        Assert.True(view.Project(new(5, 10, 50))!.Value.X > 500);    // +X is to the right
        Assert.True(view.Project(new(0, 15, 50))!.Value.Y < 500);    // higher is up the page
        // Half the height of view, 30 degrees, reaches the top edge.
        Assert.Equal(0, view.Project(new(0, 10 + 50 * Math.Tan(Math.PI / 6), 50))!.Value.Y, 1);
        Assert.Null(view.Project(new(0, 10, -5)));                   // behind the eye
    }

    [Fact]
    public void A_fitted_view_holds_every_point_inside_its_box()
    {
        Spot[] points = [new(-20, 0, 150), new(30, 2, 180), new(0, 5, 260), new(10, 0, 210)];
        var box = new SKRect(110, 400, 970, 830);
        var view = StillView.Fit(new(5, 40, -20), points, box, 1080, 1350);
        Assert.All(points, p => { var q = view.Project(p)!.Value; Assert.InRange(q.X, box.Left - 3, box.Right + 3); Assert.InRange(q.Y, box.Top - 3, box.Bottom + 3); });
    }

    [Fact]
    public void From_above_the_way_of_play_runs_up_the_page()
    {
        Vec2[] ring = [new(100, 100), new(120, 100), new(120, 130), new(100, 130)]; var east = new Vec2(1, 0);
        var box = new SKRect(150, 330, 930, 1110);
        var view = StillView.Above(ring, east, 5, 130, box, 1080, 1350);
        var near = view.Project(Spot.At(new(100, 115), 5))!.Value; var far = view.Project(Spot.At(new(120, 115), 5))!.Value;
        Assert.True(far.Y < near.Y - 100); Assert.Equal(near.X, far.X, 0);
        Assert.All(ring, p => { var q = view.Project(Spot.At(p, 5))!.Value; Assert.InRange(q.X, box.Left - 8, box.Right + 8); Assert.InRange(q.Y, box.Top - 8, box.Bottom + 8); });
    }

    [Theory]
    [InlineData("Bunker left,\n260 to 400 yds.\nA finds it 10% of the time.", "Bunker left,\n260 to 400 yds")]
    [InlineData("Five bunkers short right.\nAim right and they catch 22%.", "Five bunkers short right")]
    [InlineData("Bunker behind the green", "Bunker behind the green")]
    public void A_bunker_note_on_another_plans_picture_says_only_where_it_is(string text, string want) => Assert.Equal(want, StrategyPictures.PlaceOnly(text));

    [Fact]
    public void Notes_keep_clear_of_each_other_and_of_what_matters()
    {
        var area = new SKRect(0, 0, 600, 400); var room = new NotePlacer(area);
        var green = new[] { new SKPoint(250, 150), new SKPoint(350, 150), new SKPoint(350, 250), new SKPoint(250, 250) };
        room.Shape(green, 5);
        StoryNote N(string kind, double x, double z) => new(kind, "Ground falls\naway 6 ft", new Vec2(x, z), 50);
        var placed = room.Place([N("runoff", 250, 200), N("bank", 350, 200), N("bunkers", 300, 250)], n => new SKPoint((float)n.At.X, (float)n.At.Z), t => t.Length * 7f, 16, 6);
        Assert.Equal(3, placed.Count);
        var keep = new SKRect(255, 155, 345, 245);
        for (int i = 0; i < placed.Count; i++)
        {
            Assert.True(area.Contains(placed[i].Box)); Assert.False(placed[i].Box.IntersectsWith(keep), placed[i].Kind);
            for (int j = i + 1; j < placed.Count; j++) Assert.False(placed[i].Box.IntersectsWith(placed[j].Box));
        }
        Assert.Equal(2, new NotePlacer(area).Place([N("a", 100, 100), N("b", 400, 100), N("c", 300, 300)], n => new SKPoint((float)n.At.X, (float)n.At.Z), t => t.Length * 7f, 16, 2).Count);
    }
}
