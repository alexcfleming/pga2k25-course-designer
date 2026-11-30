using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.Maps;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>4.5: the yardage book's 3D green card.</summary>
[Trait("Area", "Products")]
public class YardageGreen3DTests
{
    static readonly string CassimboPath = Path.Combine(TestPaths.SamplesDir, "cassimbo.course");

    [Fact]
    public void The_card_palette_runs_from_deep_green_to_gold()
    {
        Assert.Equal(ElevationPalette.Clubhouse[0], ElevationPalette.Colour(0, ElevationPalette.Clubhouse));
        Assert.Equal(ElevationPalette.Clubhouse[^1], ElevationPalette.Colour(1, ElevationPalette.Clubhouse));
        // Without a palette the greens book's blue-to-red is unchanged.
        Assert.Equal(ElevationPalette.Stops[0], ElevationPalette.Colour(0));
        Assert.False(new YardageOptions().Green3D, "the card is off unless ticked");
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void The_card_sits_in_a_map_corner_clear_of_the_holes_numbers()
    {
        var course = Samples.Course("cassimbo.course");
        var layers = CourseLayers.From(course);
        double aspect = YardagePageRenderer.MapRect.Width / YardagePageRenderer.MapRect.Height;
        var m = YardagePageRenderer.MapRect;
        foreach (int n in new[] { 3, 7, 12, 15 })
        {
            var a = HoleAnalysis.Analyze(course, layers, course.Holes.Single(h => h.Number == n), new YardageOptions(), aspect);
            var p = MapProjection.Fit(a.Window, m, a.RotationDegrees, padding: 1.0);
            var r = YardagePageRenderer.GreenCardRect(p, a);
            Assert.True(m.Contains(r), $"hole {n}: card outside the map");
            Assert.True(r.Left >= m.Left + 30 && r.Right <= m.Right - 30, $"hole {n}: card over the arc labels");
            bool top = Math.Abs(r.Top - m.Top) < 20, bottom = Math.Abs(r.Bottom - m.Bottom) < 20;
            Assert.True(top || bottom, $"hole {n}: card not in a corner");
            var marks = a.BunkerLabels.Select(l => l.Point).Concat(a.Widths.Select(w => w.Centre)).Concat(a.AimPoints.Select(x => x.Point)).Append(a.Green);
            Assert.DoesNotContain(marks.Select(p.Map), r.Contains);
        }
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Ticked_the_page_gets_the_card_and_the_rest_of_the_page_is_unchanged()
    {
        string dir = Path.Combine(Path.GetTempPath(), "pga2k25-yardage3d-" + Guid.NewGuid().ToString("N"));
        try
        {
            var plain = YardageBookBuilder.Build(CassimboPath, Path.Combine(dir, "plain"), new YardageOptions(), new YardageBookOutputs { Pdf = false, Pngs = true, PngScale = 1 }, [3]);
            var card = YardageBookBuilder.Build(CassimboPath, Path.Combine(dir, "card"), new YardageOptions { Green3D = true }, new YardageBookOutputs { Pdf = true, Pngs = true, PngScale = 1 }, [3]);
            Assert.Null(plain.Holes[0].Green3D);
            var g = card.Holes[0].Green3D;
            Assert.NotNull(g);
            Assert.True(g!.FallInches > 0);

            var a = card.Holes[0];
            var rect = YardagePageRenderer.GreenCardRect(MapProjection.Fit(a.Window, YardagePageRenderer.MapRect, a.RotationDegrees, padding: 1.0), a);
            using var before = SKBitmap.Decode(plain.PngPaths[0]);
            using var after = SKBitmap.Decode(card.PngPaths[0]);
            int inside = 0, outside = 0;
            for (int y = 0; y < before.Height; y += 2)
                for (int x = 0; x < before.Width; x += 2)
                {
                    if (before.GetPixel(x, y) == after.GetPixel(x, y)) continue;
                    // The card's soft shadow reaches 2 units past its edge.
                    if (SKRect.Inflate(rect, 3, 3).Contains(x, y)) inside++; else outside++;
                }
            Assert.True(inside > 2000, $"only {inside} pixels changed inside the card");
            Assert.Equal(0, outside);
            Assert.True(new FileInfo(card.PdfPath!).Length > 10_000);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}
