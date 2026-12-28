using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.TerrainMap;
using Pga2K25.View3D;

namespace Pga2K25.Tests;

[Trait("Area", "Products")]
public class View3DTests
{
    const string Sagan = "sagan-khushun.course";

    // A coarse replay, a small grid and a small picture keep these quick; nothing here depends on resolution.
    static View3DOptions Coarse(int maxPlants = 60_000) => new()
    {
        Map = new View3DOptions().Map with { Terrain = new TerrainMapOptions().Terrain with { CellMetres = 4 } },
        MaxGrid = 160, MaxTexture = 256, MaxPlants = maxPlants,
    };

    static readonly Lazy<Scene3D> Scene = new(() => Scene3D.Build(Samples.Course(Sagan), Coarse()));

    [Fact]
    public void Scene_GridCoversTheSurveyWindowAndHoldsItsGround()
    {
        var s = Scene.Value;
        Assert.Equal(s.Survey.Min, s.Origin);
        Assert.InRange(Math.Max(s.Width, s.Depth), 150, 160);
        Assert.True(s.Cell >= s.Survey.Field.Cell);
        Assert.InRange(s.Survey.Max.X - s.Max.X, 0, s.Cell);
        Assert.InRange(s.Survey.Max.Z - s.Max.Z, 0, s.Cell);
        Assert.Equal(s.Width * s.Depth, s.Heights.Length);
        foreach (var (ix, iz) in new[] { (0, 0), (s.Width - 1, s.Depth - 1), (s.Width / 2, s.Depth / 3) })
        {
            var p = new Vec2(s.Origin.X + ix * s.Cell, s.Origin.Z + iz * s.Cell);
            Assert.Equal(s.Survey.Field.Sample(p), s.Heights[iz * s.Width + ix], 3);
        }
        Assert.Equal(s.Heights.Min(), s.Low, 6);
        Assert.Equal(s.Heights.Max(), s.High, 6);
    }

    [Fact]
    public void Scene_PlantsOnlyTreesAndBushesOnDryGroundInsideTheModel()
    {
        var s = Scene.Value;
        Assert.NotEmpty(s.Plants);
        Assert.True(s.Plants.Count <= s.PlantsInFile);
        Assert.All(s.Plants, p =>
        {
            Assert.InRange(p.At.X, s.Origin.X, s.Max.X);
            Assert.InRange(p.At.Z, s.Origin.Z, s.Max.Z);
            Assert.False(s.Survey.IsWater(s.Survey.Field.Sample(p.At)));
            Assert.InRange(p.Species, 0, s.Species.Count - 1);
        });
        // Every species sent is used, and none is a grass or a flower.
        Assert.Equal(s.Species.Count, s.Plants.Select(p => p.Species).Distinct().Count());
        var woody = s.Survey.Planting.Singles.Where(p => p.Species.Kind is PlantKind.Tree or PlantKind.Bush).Select(p => p.Species.Name).ToHashSet();
        Assert.All(s.Species, sp => Assert.Contains(sp.Name, woody.Concat(s.Survey.Planting.Groups.Select(g => g.Species.Name)).Concat(s.Survey.Planting.Areas.Select(a => a.Species.Name))));
    }

    [Fact]
    public void Scene_ThinsScatterToTheLimitButKeepsEveryTreePlacedByHand()
    {
        var all = Scene.Value;
        var thin = Scene3D.Build(Samples.Course(Sagan), Coarse(maxPlants: 1));
        int singles = all.Survey.Planting.Singles.Count(p => p.Species.Kind is PlantKind.Tree or PlantKind.Bush);
        Assert.Equal(all.PlantsInFile, thin.PlantsInFile);
        Assert.True(thin.Plants.Count <= singles);
        Assert.True(thin.Plants.Count <= all.Plants.Count);
    }

    [Fact, Trait("Speed", "Slow")]
    public void GreensJson_PutsEachGreensBookGreenWhereItIsInTheWorld()
    {
        var course = Samples.Course(Sagan);
        var options = new Pga2K25.GreensBook.GreensBookOptions();
        using var doc = JsonDocument.Parse(View3DBuilder.GreensJson(course, options, "Sagan-Khushun")!);
        Assert.Equal("elevation", doc.RootElement.GetProperty("colour").GetString());
        var greens = doc.RootElement.GetProperty("greens").EnumerateArray().ToList();
        Assert.Equal(course.Holes.Count, greens.Count);
        foreach (var g in greens)
        {
            var hole = course.Holes.Single(h => h.Number == g.GetProperty("hole").GetInt32());
            var pl = g.GetProperty("place");
            double D(string name) => pl.GetProperty(name).GetDouble();
            // Each pin, taken from the green's own frame back into the world, lands on that pin in the course file.
            foreach (var (pin, at) in hole.Pins.Zip(g.GetProperty("pins").EnumerateArray().Select(p => p.GetProperty("at"))))
            {
                double u = at[0].GetDouble(), v = at[1].GetDouble();
                Assert.Equal(pin.X, D("x") + u * D("rx") + v * D("fx"), 1);
                Assert.Equal(pin.Z, D("z") + u * D("rz") + v * D("fz"), 1);
            }
        }
        // And at the greens book's height for it (one hole is enough), and in its colour choice.
        var first = course.Holes.OrderBy(h => h.Number).First();
        var analysis = Pga2K25.GreensBook.GreenAnalyzer.Analyze(course, first, options);
        var pin1 = greens[0].GetProperty("pins")[0].GetProperty("at");
        Assert.Equal(analysis.Field.Sample(first.Pins[0]), pin1[2].GetDouble() + greens[0].GetProperty("place").GetProperty("reference").GetDouble(), 2);
        using var slope = JsonDocument.Parse(Greens3DViewerBuilder.Json([analysis], "S", options with { ColourMode = Pga2K25.GreensBook.GreenColourMode.Slope }));
        Assert.Equal("slope", slope.RootElement.GetProperty("colour").GetString());
    }

    /// <summary>6.0: the drone playthrough page is the 3D view's page for one hole, with the plan and that hole's green inside.</summary>
    [Fact, Trait("Speed", "Slow")]
    public void Playthrough_BuildsOneHoleWithThePlanAndItsGreenInside()
    {
        var course = Samples.Course(Sagan);
        var hole = course.Holes.OrderBy(h => h.Number).First();
        var shot = new Vec2(hole.Pins[0].X + 60, hole.Pins[0].Z - 60);   // a shot well off the line must still be in the model
        const string plan = "{\"shots\":[{\"kind\":\"Tee shot\",\"note\":\"</script> stays inside\"}],\"putts\":[]}";
        var options = new PlaythroughOptions { CellMetres = 4, MaxGrid = 160, MaxTexture = 256, MaxPixelsPerMetre = 1, MarginMetres = 20 };
        string html = PlaythroughBuilder.Html(course, hole.Number, plan, [shot], "Sagan-Khushun", options);

        Assert.DoesNotContain("{{", html[..html.IndexOf("<script>", StringComparison.Ordinal)]);
        Assert.Contains("function startPlaythrough", html);
        Assert.DoesNotMatch(@"/\*\{\{\w+\}\}\*/", html);
        Assert.Contains("$('tFinish').checked = false", html);   // 7.3: the clip keeps its own light
        // The four recorded sounds travel inside the page, each a whole WAV, with the cup recording's credit.
        foreach (var name in new[] { "driver", "iron", "putt", "cup" })
        {
            var b64 = Regex.Match(html, $"{name}: 'data:audio/wav;base64,([A-Za-z0-9+/=]+)'").Groups[1].Value;
            var wav = Convert.FromBase64String(b64);
            Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(wav, 0, 4));
            Assert.Equal(wav.Length - 8, BitConverter.ToInt32(wav, 4));
        }
        Assert.Contains("by AGFX, freesound.org, CC BY 4.0", html);
        string Block(string id) => Regex.Match(html, $"<script id=\"{id}\"[^>]*>(.*?)</script>", RegexOptions.Singleline).Groups[1].Value;
        using (var play = JsonDocument.Parse(Block("play")))
            Assert.Equal("</script> stays inside", play.RootElement.GetProperty("shots")[0].GetProperty("note").GetString());
        using var greens = JsonDocument.Parse(Block("greens"));
        Assert.Equal(hole.Number, greens.RootElement.GetProperty("greens").EnumerateArray().Single().GetProperty("hole").GetInt32());
        using var scene = JsonDocument.Parse(Block("scene"));
        var g = scene.RootElement.GetProperty("grid");
        double minX = g.GetProperty("minX").GetDouble(), minZ = g.GetProperty("minZ").GetDouble(), cell = g.GetProperty("cell").GetDouble();
        double maxX = minX + (g.GetProperty("nx").GetInt32() - 1) * cell, maxZ = minZ + (g.GetProperty("nz").GetInt32() - 1) * cell;
        foreach (var p in hole.Tees.Concat(hole.Pins).Append(shot))
        {
            Assert.InRange(p.X, minX, maxX);
            Assert.InRange(p.Z, minZ, maxZ);
        }
        // One hole, not the course: the model is far smaller than the routing's.
        Assert.True(maxX - minX < Scene.Value.Max.X - Scene.Value.Origin.X);
    }

    /// <summary>7.1: made-up spots depend on the course alone, so every page and the hole simulator agree on them.</summary>
    [Fact]
    public void PlantSpots_AreTheSameEveryTimeAndKeepPlacedPlantsWhereTheFileHasThem()
    {
        var course = Samples.Course("murray-estate.course");
        var spots = PlantSpots.Of(course, PlantSpots.Limit);
        Assert.Equal(spots, PlantSpots.Of(course, PlantSpots.Limit));
        Assert.Contains(spots, p => p.Species.Kind == PlantKind.Tree);
        var placed = course.PlacedObjects.Where(o => PlantSpecies.Of(o.AssetPath) is { Kind: PlantKind.Tree or PlantKind.Bush }).Select(o => o.Position);
        Assert.Equal(placed, spots.Where(p => p.Placed).Select(p => p.At));
        Assert.InRange(spots.Count, 1, PlantSpots.InFile(course));
        // Asked for fewer, the scattered ones are thinned and the placed ones kept.
        int singles = spots.Count(p => p.Placed);
        Assert.InRange(PlantSpots.Of(course, singles + 20).Count, singles, singles + 40);
    }

    [Fact]
    public void Html_NamesTheTeesAsTheHolesCardDoesAndColoursThemAsTheGameSaved()
    {
        var scene = Scene3D.Build(Samples.Course("cassimbo.course"), Coarse());
        List<(string?, string?)> Tees(IReadOnlyList<string>? names)
        {
            string html = View3DBuilder.Html(scene, "Cassimbo", Coarse(), teeNames: names);
            using var doc = JsonDocument.Parse(Regex.Match(html, "<script id=\"scene\"[^>]*>(.*?)</script>", RegexOptions.Singleline).Groups[1].Value);
            return doc.RootElement.GetProperty("teeSets").EnumerateArray().Select(t => (t.GetProperty("name").GetString(), t.GetProperty("colour").GetString())).ToList();
        }
        Assert.Equal([("Red", "#c63d32"), ("Green", "#3f8f52"), ("White", "#f2f2f2"), ("Blue", "#2f62b5")], Tees(null));
        Assert.Equal([("Front", "#c63d32"), ("Club", "#3f8f52"), ("Medal", "#f2f2f2"), ("Tips", "#2f62b5")], Tees(["Front", "Club", "Medal", "Tips"]));
        // Names for some of the sets can't be matched to them, so the colours stand.
        Assert.Equal("Red", Tees(["Front", "Back"])[0].Item1);
    }

    /// <summary>Heavy rough is long grass, not mown: it has its own mark in the surface picture, under rough and fairway.</summary>
    [Fact]
    public void HeavyRough_IsLongGrass_NotMown()
    {
        var scene = Scene3D.Build(Samples.Course("cassimbo.course"), Coarse());
        var picture = GroundPicture.Build(scene, Coarse() with { MaxTexture = 1024 });
        using var kinds = SkiaSharp.SKBitmap.Decode(picture.Kinds);
        double x = (scene.Width - 1) * scene.Cell / kinds.Width, z = (scene.Depth - 1) * scene.Cell / kinds.Height;
        var l = scene.Survey.Layers;
        var above = l.Grass.Except(l.HeavyRough).Concat(l.Greens).Concat(l.WasteAreas).Concat(l.PathAreas).Concat(l.WaterAreas).Concat(l.MergedBunkers()).ToList();
        Assert.NotEmpty(l.HeavyRough);
        int longGrass = 0, looked = 0, mown = 0;
        for (int py = 0; py < kinds.Height; py += 4)
            for (int px = 0; px < kinds.Width; px += 4)
            {
                var at = new Vec2(scene.Origin.X + (px + 0.5) * x, scene.Origin.Z + (py + 0.5) * z);
                if (l.Fairways.Any(f => Geometry.Contains(f, at)) && kinds.GetPixel(px, py) is { Red: 0, Green: 255, Blue: 0 }) mown++;
                if (!l.HeavyRough.Any(h => Geometry.Contains(h, at)) || above.Any(a => Geometry.Contains(a, at))) continue;
                looked++;
                if (kinds.GetPixel(px, py) is { Red: 0, Green: > 74 and < 106, Blue: 0 }) longGrass++;
            }
        Assert.True(looked > 50 && mown > 50, $"{looked} heavy rough spots, {mown} fairway spots");
        Assert.True(longGrass > 0.8 * looked, $"{longGrass} of {looked} heavy rough spots are marked as long grass");   // the rest is edges, paths and rocks
    }

    [Fact, Trait("Speed", "Slow")]
    public void Build_WritesOneSelfContainedPageWithTheGroundPackedInside()
    {
        string dir = Path.Combine(Path.GetTempPath(), "pga2k25-view3d-" + Guid.NewGuid().ToString("N"));
        try
        {
            var result = View3DBuilder.Build(Path.Combine(TestPaths.SamplesDir, Sagan), dir, Coarse());
            Assert.Equal("Sagan-Khushun - 3D View.html", Path.GetFileName(result.HtmlPath));
            string html = File.ReadAllText(result.HtmlPath);
            Assert.Equal(result.Bytes, new FileInfo(result.HtmlPath).Length);

            // Nothing left to fill in, and nothing fetched: no script, style sheet or image from anywhere else.
            Assert.DoesNotContain("{{", html[..html.IndexOf("<script>", StringComparison.Ordinal)]);
            Assert.DoesNotMatch(@"/\*\{\{\w+\}\}\*/", html);
            Assert.DoesNotContain("<script src", html);
            Assert.DoesNotContain("<link", html);
            Assert.Contains("Three.js Authors", html);
            // 7.3: the finished light and the wind and sea sound are both inside, each with its box in the panel.
            Assert.Contains("const finish = (() =>", html);
            Assert.Contains("const air = (() =>", html);
            Assert.Contains("id=\"tFinish\" checked", html);
            Assert.Contains("id=\"tAir\" checked", html);
            // three.js without its deprecation warning, still one expression (a bare "function(…)" would not parse).
            Assert.DoesNotContain("console.warn('Scripts \"build/three.js\"", html);
            Assert.Contains("<script>0,/**", html);

            string Block(string id) => Regex.Match(html, $"<script id=\"{id}\"[^>]*>(.*?)</script>", RegexOptions.Singleline).Groups[1].Value;
            Assert.Equal("null", Block("play"));
            Assert.DoesNotContain("const SOUNDS", html);
            using var scene = JsonDocument.Parse(Block("scene"));
            var grid = scene.RootElement.GetProperty("grid");
            int nx = grid.GetProperty("nx").GetInt32(), nz = grid.GetProperty("nz").GetInt32();
            Assert.Equal((result.Scene.Width, result.Scene.Depth), (nx, nz));
            Assert.Equal(result.Scene.Survey.Holes.Count, scene.RootElement.GetProperty("holes").GetArrayLength());
            Assert.Equal(result.Scene.Plants.Count * 4, scene.RootElement.GetProperty("plants").GetArrayLength());

            // The data card's tee sets, front to back: one for each set the course has, all named.
            var tees = scene.RootElement.GetProperty("teeSets");
            Assert.Equal(result.Scene.Survey.Holes.Max(h => h.Hole.Tees.Count), tees.GetArrayLength());
            Assert.All(tees.EnumerateArray(), t => Assert.NotEqual("", t.GetProperty("name").GetString()));

            // Heights: gzipped 16-bit steps between the lowest and highest ground, one per grid point.
            using var unpacked = new MemoryStream();
            using (var gzip = new GZipStream(new MemoryStream(Convert.FromBase64String(Block("heights"))), CompressionMode.Decompress)) gzip.CopyTo(unpacked);
            var raw = unpacked.ToArray();
            Assert.Equal(nx * nz * 2, raw.Length);
            double lo = grid.GetProperty("lo").GetDouble(), hi = grid.GetProperty("hi").GetDouble();
            int k = (nz / 2) * nx + nx / 2;
            double height = lo + (raw[2 * k] | raw[2 * k + 1] << 8) / 65535.0 * (hi - lo);
            Assert.Equal(result.Scene.Heights[k], height, 2);

            var jpeg = Convert.FromBase64String(Block("picture"));
            Assert.Equal((0xFF, 0xD8), (jpeg[0], jpeg[1]));

            // 7.1: the surface picture beside it says what each spot is: green mown at every painted green's pin, red in sand and waste, blue sea.
            Assert.Contains("function groundDetail", html);
            using var kinds = SkiaSharp.SKBitmap.Decode(Convert.FromBase64String(Block("kinds")));
            var painted = result.Scene.Survey.Course.Holes.SelectMany(h => h.Pins).Where(p => result.Scene.Survey.Layers.Greens.Any(o => Geometry.Contains(o, p))).ToList();
            Assert.NotEmpty(painted);
            foreach (var pin in painted)
            {
                var at = kinds.GetPixel((int)((pin.X - result.Scene.Origin.X) / (result.Scene.Max.X - result.Scene.Origin.X) * kinds.Width),
                    (int)((pin.Z - result.Scene.Origin.Z) / (result.Scene.Max.Z - result.Scene.Origin.Z) * kinds.Height));
                Assert.True(at.Green > 40 && at.Red == 0, $"pin at {pin} reads {at}");
            }
            // This picture is so coarse that the course's few small bunkers and waste areas only tint a pixel.
            Assert.Contains(kinds.Pixels, p => p.Red > 20);
            Assert.Contains(kinds.Pixels, p => p is { Red: 0, Green: 0, Blue: 255 });

            // The greens book's greens ride along for the close-up, one per hole with a green.
            using var greens = JsonDocument.Parse(Block("greens"));
            Assert.Equal(result.Scene.Survey.Holes.Count, greens.RootElement.GetProperty("greens").GetArrayLength());
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
