using Pga2K25.CourseFormat;
using Pga2K25.Studio.Services;
using Pga2K25.Studio.ViewModels;
using Pga2K25.TerrainMap;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>The one picture of the terrain with every sketch on it.</summary>
[Trait("Area", "Products")]
public class SharePictureTests
{
    static readonly Lazy<TerrainSurvey> Survey = new(() =>
        TerrainSurvey.Build(CourseFile.Load(Path.Combine(TestPaths.RepoRoot, "samples", "fixtures", "features.course")).ReadModel(), new TerrainMapOptions()));

    /// <summary>A bunker, a pen line and a boundary drawn beside the first two holes' routes, as an import leaves them.</summary>
    static string Sketches(string dir)
    {
        string folder = HoleSketches.FolderFor(dir, "Test");
        Directory.CreateDirectory(folder);
        var set = new HoleSketchSet();
        foreach (var h in Survey.Value.Holes.Take(2))
        {
            var a = h.Route[0]; var b = h.Route[^1];
            Vec2 mid = new((a.X + b.X) / 2, (a.Z + b.Z) / 2);
            double[] Box(double r) => [mid.X - r, mid.Z - r, mid.X + r, mid.Z - r, mid.X + r, mid.Z + r, mid.X - r, mid.Z + r];
            var lines = new SketchLines
            {
                Lines = [new SketchLine(false, [a.X, a.Z, b.X, b.Z]), new SketchLine(true, [a.X + 3, a.Z, b.X + 3, b.Z]), new SketchLine(false, [a.X + 20, a.Z, b.X + 20, b.Z], Boundary: true)],
                Shapes = [new SketchShape(SketchKinds.Bunker, Box(12), 600)],
            };
            string name = $"Hole_{h.Hole.Number:00} lines.json";
            File.WriteAllText(Path.Combine(folder, name), System.Text.Json.JsonSerializer.Serialize(lines, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));
            set.Sheets.Add(new HoleSketch { Hole = h.Hole.Number, Lines = name, Pencil = "none.png", Frame = [[a.X, a.Z], [b.X, a.Z], [b.X, b.Z], [a.X, b.Z]] });
        }
        HoleSketches.Save(folder, set);
        return folder;
    }

    static int Count(string path, string colour, int within)
    {
        using var bitmap = SKBitmap.Decode(path);
        var c = SKColor.Parse(colour);
        return bitmap.Pixels.Count(p => Math.Abs(p.Red - c.Red) <= within && Math.Abs(p.Green - c.Green) <= within && Math.Abs(p.Blue - c.Blue) <= within);
    }

    [Fact]
    public void ThePicture_FollowsTheMapsColours_AndReplacesTheLastOne()
    {
        string dir = Directory.CreateTempSubdirectory("share").FullName;
        try
        {
            string folder = Sketches(dir), path = SharePicture.PathFor(dir, "Test");
            var look = new SharePictureOptions { Opacity = 1 };
            var made = SharePicture.Write(Survey.Value, folder, path, look);
            Assert.Equal(2, made.Sketched);
            Assert.InRange(made.Bytes, 50_000, SharePicture.MostBytes);
            Assert.Equal(new FileInfo(path).Length, made.Bytes);
            using (var codec = SKCodec.Create(path))
            {
                Assert.Equal(SKEncodedImageFormat.Jpeg, codec.EncodedFormat);
                Assert.Equal(made.Size, codec.Info.Size);
            }
            int red = Count(path, "#C81E1E", 30);
            Assert.True(red > 500, $"{red} boundary pixels");

            // Plain: no fills and no red, in the same file.
            SharePicture.Write(Survey.Value, folder, path, look with { Ink = SketchInk.Plain });
            Assert.True(Count(path, "#C81E1E", 30) < red / 10);
            Assert.Equal([Path.GetFileName(path)], Directory.GetFiles(dir).Select(Path.GetFileName));   // nothing half-written left behind
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void WithNoSketches_ItSaysSo_AndKeepsTheLastPicture()
    {
        string dir = Directory.CreateTempSubdirectory("share").FullName;
        try
        {
            string path = SharePicture.PathFor(dir, "Test");
            File.WriteAllText(path, "last");
            var fault = Assert.Throws<InvalidOperationException>(() => SharePicture.Write(Survey.Value, Path.Combine(dir, "none"), path, new SharePictureOptions()));
            Assert.Contains("no sketches", fault.Message);
            Assert.Equal("last", File.ReadAllText(path));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ItsLook_ComesFromTheLiveMap()
    {
        var t = new TerrainSettings { Shading = "Slope", ShowSurfaces = false, SketchOpacity = 0.6, SketchConstruction = true, ShowPlanting = false };
        var look = WorkspaceViewModel.ShareLook(t, "");
        Assert.Equal((SketchInk.ByType, 0.6, true, false), (look.Ink, look.Opacity, look.ShotLines, look.RawPencil));
        Assert.Equal((ReliefShading.Slope, false, PlantingLayers.None), (look.Map.Shading, look.Map.ShowFeatures, look.Map.Planting));
        t.SketchColouring = TerrainSettings.ColourByHole;
        Assert.Equal(SketchInk.ByHole, WorkspaceViewModel.ShareLook(t, "").Ink);
        t.SketchColouring = TerrainSettings.ColourPlain;
        Assert.Equal(SketchInk.Plain, WorkspaceViewModel.ShareLook(t, "").Ink);
    }
}
