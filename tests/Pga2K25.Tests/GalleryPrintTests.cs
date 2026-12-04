using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>4.6: the Gallery Print scorecard map — hole islands on bare paper.</summary>
[Trait("Area", "Products")]
public class GalleryPrintTests
{
    static SKPath IslandPath(IEnumerable<List<Vec2>> rings)
    {
        var p = new SKPath { FillType = SKPathFillType.EvenOdd };
        foreach (var r in rings) { p.MoveTo((float)r[0].X, (float)r[0].Z); foreach (var v in r.Skip(1)) p.LineTo((float)v.X, (float)v.Z); p.Close(); }
        return p;
    }

    [Fact]
    public void Gallery_print_is_a_style_with_its_credit_and_the_back_tee_length()
    {
        Assert.Equal("Gallery Print", MapTheme.For(MapThemeKind.Gallery).Name);
        Assert.Contains(MapThemeKind.Gallery, Enum.GetValues<MapThemeKind>());   // so Studio offers a tick for it
        Assert.Equal("IN THE STYLE OF GREEN SIDE GALLERY", GalleryRenderer.StyleCredit);
        var course = Samples.Course("cassimbo.course");
        // The longest tee set, hole by hole in whole yards, as the scorecard maps' championship row.
        Assert.Equal(7218, GalleryRenderer.LengthYards(course));
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Every_tee_and_green_sits_on_an_island_and_every_hole_joins_the_union()
    {
        var course = Samples.Course("cassimbo.course");
        var layers = CourseLayers.From(course);
        var islands = GalleryRenderer.BuildIslands(layers);
        Assert.Equal(0, GalleryRenderer.FailedUnions);
        using var path = IslandPath(islands);
        foreach (var h in layers.Holes)
        {
            Assert.True(path.Contains((float)h.Route[^1].X, (float)h.Route[^1].Z), $"hole {h.Hole.Number}: green off the islands");
            foreach (var t in h.Hole.Tees) Assert.True(path.Contains((float)t.X, (float)t.Z), $"hole {h.Hole.Number}: a tee off the islands");
        }
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void A_page_is_portrait_16_by_20_with_its_type_and_renders_the_same_twice()
    {
        var course = Samples.Course("cassimbo.course");
        var layers = CourseLayers.From(course);
        using var r = new GalleryRenderer(course, layers, new ScorecardMapOptions());
        Assert.Equal(new SKSize(1600, 2000), r.Page);
        Assert.Equal("PAR 72 · LENGTH 7,218 YARDS", r.Subline);
        using var withPlace = new GalleryRenderer(course, layers, new ScorecardMapOptions { PlaceLines = ["Olkhon Island", "Lake Baikal"] });
        Assert.StartsWith("OLKHON ISLAND, LAKE BAIKAL · PAR 72", withPlace.Subline);

        byte[] Render()
        {
            using var surface = SKSurface.Create(new SKImageInfo(400, 500));
            surface.Canvas.Scale(0.25f);
            r.Draw(surface.Canvas);
            using var img = surface.Snapshot();
            return img.Encode(SKEncodedImageFormat.Png, 100).ToArray();
        }
        Assert.Equal(Render(), Render());
    }

    [Trait("Speed", "Slow")]
    [PrivateSampleFact("sangoma-scrabby-2026-11-13.course")]
    public void Ponds_cut_the_islands_back()
    {
        var course = CourseFile.Load(Path.Combine(TestPaths.PrivateDir, "sangoma-scrabby-2026-11-13.course")).ReadModel();
        var layers = CourseLayers.From(course);
        layers.AddInlandWater(Pga2K25.GreensBook.WaterTracer.Trace(course, new Pga2K25.GreensBook.TerrainModelOptions { CellMetres = 0.5 }));
        using var islands = IslandPath(GalleryRenderer.BuildIslands(layers));
        // Sample inside every pond: no island covers open water (3 m in from the shore, past the clearance).
        int inside = 0, covered = 0;
        foreach (var pond in layers.WaterAreas.Concat(layers.WaterWalls).Concat(layers.WaterBodies.SelectMany(b => b.Take(1))).Where(p => p.Count >= 3))
        {
            using var pp = IslandPath([pond.ToList()]);
            var b = pp.Bounds;
            for (float x = b.Left; x < b.Right; x += 4)
                for (float z = b.Top; z < b.Bottom; z += 4)
                    if (pp.Contains(x, z) && pp.Contains(x + 4, z) && pp.Contains(x - 4, z) && pp.Contains(x, z + 4) && pp.Contains(x, z - 4))
                    { inside++; if (islands.Contains(x, z)) covered++; }
        }
        Assert.True(inside > 50, $"only {inside} pond samples");
        Assert.True(covered <= inside / 50, $"{covered} of {inside} pond samples under an island");
    }
}
