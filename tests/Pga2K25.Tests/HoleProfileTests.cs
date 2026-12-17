using Pga2K25.CourseFormat;
using Pga2K25.HoleIllustrations;
using Pga2K25.Maps;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>7.0: the hole profile graph on yardage book pages, Fried Egg and Field Guide plates.</summary>
[Trait("Area", "Products")]
public class HoleProfileTests
{
    static readonly Lazy<CourseModel> Course = new(() => CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "cassimbo.course")).ReadModel());
    static readonly Lazy<CourseLayers> Layers = new(() => CourseLayers.From(Course.Value));

    static HoleAnalysis Analyze(int number) =>
        HoleAnalysis.Analyze(Course.Value, Layers.Value, Course.Value.Holes.Single(h => h.Number == number), new YardageOptions(),
            YardagePageRenderer.MapRect.Width / YardagePageRenderer.MapRect.Height);

    [Fact]
    public void A_nearly_flat_hole_spans_at_least_the_minimum_so_ripples_stay_small()
    {
        var flat = new[] { new ProfilePoint(0, 0), new ProfilePoint(2, 1.5), new ProfilePoint(4, -0.5) };
        var (lo, hi) = HoleProfile.Span(flat);
        Assert.Equal(HoleProfile.MinSpanFeet, hi - lo, 6);
        Assert.Equal(0.5, (lo + hi) / 2, 6);                 // widened evenly about the middle of its real range
        var steep = new[] { new ProfilePoint(0, 0), new ProfilePoint(2, -40) };
        Assert.Equal((-40.0, 0.0), HoleProfile.Span(steep));  // a real range bigger than the minimum is kept as it is
    }

    [Fact]
    public void Points_run_tee_left_to_green_right_and_low_to_high_up_the_box()
    {
        var profile = new[] { new ProfilePoint(0, 0), new ProfilePoint(100, -30), new ProfilePoint(200, 10) };
        var box = new SKRect(10, 100, 210, 140);
        var pts = HoleProfile.Points(profile, box, HoleProfile.Span(profile));
        Assert.Equal(new SKPoint(10, 110), pts[0]);      // 0 ft is three quarters of the way up a −30…+10 box
        Assert.Equal(new SKPoint(110, 140), pts[1]);     // the low point on the floor
        Assert.Equal(new SKPoint(210, 100), pts[2]);     // the high point on the top
    }

    [Fact]
    public void Each_graph_has_its_own_room_on_its_page()
    {
        // Yardage book: a band between the map and the footer, inside the page.
        Assert.True(YardagePageRenderer.ProfileRect.Top > YardagePageRenderer.MapRect.Bottom + 10);
        Assert.True(YardagePageRenderer.ProfileRect.Bottom < YardagePageRenderer.MapRect.Bottom + YardagePageRenderer.ProfileBandHeight);
        Assert.True(YardagePageRenderer.ProfileRect.Right <= YardagePageRenderer.PageWidth);
        // Fried Egg: under the art, above the year and credits at the foot.
        Assert.True(FriedEggPlateRenderer.ProfileBox.Top > FriedEggPlateRenderer.ArtZone.Bottom);
        Assert.True(FriedEggPlateRenderer.ProfileBox.Bottom + 34 < 925);
        // Field Guide: in the panel under the map, right of the big number and name.
        Assert.True(FieldGuidePlateRenderer.ProfileBox.Top > FieldGuidePlateRenderer.MapBottom + 20);
        Assert.True(FieldGuidePlateRenderer.ProfileBox.Left > PlateLayout.PageWidth / 2);
        Assert.True(FieldGuidePlateRenderer.ProfileBox.Right < PlateLayout.PageWidth);
    }

    /// <summary>Its own class so it runs beside the rest (see docs/testing.md).</summary>
    [Trait("Area", "Products")]
    public class OnCassimbo
    {
        [Trait("Speed", "Slow")]
        [Fact]
        public void The_graphs_use_the_hole_facts_heights_and_the_yardage_page_draws_its_band()
        {
            var a = Analyze(3);
            var profile = HoleProfile.Of(a);
            Assert.Equal(HoleFacts.From(a).Profile, profile);   // one set of heights for the file and all three graphs
            Assert.True(profile.Count > 100);

            const float scale = 2;
            var info = new SKImageInfo((int)(YardagePageRenderer.PageWidth * scale), (int)(YardagePageRenderer.PageHeight * scale));
            using var surface = SKSurface.Create(info);
            surface.Canvas.Scale(scale);
            using (var r = new YardagePageRenderer(new YardageOptions())) r.Draw(surface.Canvas, "Cassimbo", a);
            using var img = surface.Snapshot();
            using var bmp = SKBitmap.FromImage(img);
            // The line is the page's deep green: count its pixels in the band, column by column across the graph.
            var box = YardagePageRenderer.ProfileRect;
            int columns = 0;
            for (int x = (int)(box.Left * scale) + 2; x < (int)(box.Right * scale) - 2; x += 4)
            {
                bool hit = false;
                for (int y = (int)(box.Top * scale) - 4; y <= (int)(box.Bottom * scale) + 2 && !hit; y++)
                {
                    var c = bmp.GetPixel(x, y);
                    hit = c.Red < 70 && c.Green < 95 && c.Blue < 80;
                }
                if (hit) columns++;
            }
            int all = ((int)(box.Right * scale) - 4 - (int)(box.Left * scale)) / 4;
            Assert.True(columns > all * 0.9, $"profile line found in {columns} of {all} columns");
        }
    }
}
