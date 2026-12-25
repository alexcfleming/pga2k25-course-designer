using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;
using Pga2K25.Studio.ViewModels;
using Pga2K25.TeeView;
using Pga2K25.TerrainMap;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>
/// The view from the tee: what the game's tee camera sees of a hole, sketched or built. Hole 1 of the features fixture is
/// a level par 4 whose four flags all show, so whatever a test adds is what changes the answer.
/// </summary>
[Trait("Area", "Products")]
public class TeeViewTests
{
    static readonly string FixturePath = Path.Combine(TestPaths.SamplesDir, "..", "fixtures", "features.course");
    static readonly Lazy<(CourseFile File, CourseModel Course)> Features = new(() => { var f = CourseFile.Load(FixturePath); return (f, f.ReadModel()); });
    static HoleModel Hole(int n) => HoleModelBuilder.Build(Features.Value.Course, Features.Value.File.Description, n);
    static readonly Lazy<HoleModel> One = new(() => Hole(1));

    static TeeViewResult Check(HoleModel hole, SketchedHole? sketch = null, TeeViewFile? settings = null) =>
        TeeViewCheck.Run(new TeeScene(Features.Value.Course, hole, sketch, settings ?? new TeeViewFile()));

    /// <summary>A rectangle drawn on the hole: yards right of the line of play, and along it.</summary>
    static SketchShape Drawn(string kind, double left, double right, double near, double far, HoleModel? hole = null)
    {
        var corners = new[] { new FramePoint(left, near), new FramePoint(right, near), new FramePoint(right, far), new FramePoint(left, far) }
            .Select((hole ?? One.Value).Frame.ToWorld);
        return new SketchShape(kind, corners.SelectMany(w => new[] { w.X, w.Z }).ToArray(), (right - left) * (far - near), Holes: [1]);
    }

    static SketchedHole Sketch(params SketchShape[] shapes) => SketchedHole.Of(1, new SketchLines { Shapes = [.. shapes] }, [])!;

    static string Row(TeeViewResult r, string name) => r.Rows.Single(x => x.Name == name) is var row ? $"{row.Value}. {row.Text}" : "";

    static string Temp() => Directory.CreateTempSubdirectory("teeview").FullName;

    // ───────── the marks ─────────

    [Fact]
    public void Marks_AreSavedByHole_AndAMarkPutDownAgainMoves()
    {
        string dir = Temp();
        try
        {
            Assert.Empty(TeeViewFile.Load(dir).Marks);   // nothing saved yet
            var f = new TeeViewFile { TreeFeet = 40 }.Place(new(7, "A", 10, 20)).Place(new(7, "1", 1, 2)).Place(new(8, "A", 5, 5)).Place(new(7, "A", 11, 21));
            f.Save(dir);
            var back = TeeViewFile.Load(dir);
            Assert.Equal(40, back.TreeFeet);
            Assert.Equal([new TeeMark(7, "1", 1, 2), new TeeMark(7, "A", 11, 21)], back.On(7));
            Assert.Equal([new TeeMark(8, "A", 5, 5)], back.Remove(7, "A").Remove(7, "1").Marks);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void AMarksFileThatCantBeRead_GivesTheDefaults()
    {
        string dir = Temp();
        try
        {
            File.WriteAllText(TeeViewFile.PathIn(dir), "{ not json");
            var f = TeeViewFile.Load(dir);
            Assert.Empty(f.Marks);
            Assert.Equal((6, 10, 25), (f.CameraFeet, f.BackFeet, f.TreeFeet));   // Alex's estimates of the game's camera, and the assumed tree
        }
        finally { Directory.Delete(dir, true); }
    }

    // ───────── the check ─────────

    [Fact]
    public void TheCamera_StandsBehindTheMarker_LookingAtTheAimPoint()
    {
        var hole = One.Value;
        var (at, toward) = new TeeScene(Features.Value.Course, hole, null, new TeeViewFile { BackFeet = 30 }).CameraFor(default);
        Assert.Equal(10, at.Length, 6);
        Assert.Equal(0, (at + toward * 10).Length, 6);
        Assert.True(toward.Lat * hole.AimFrame.Lat + toward.Along * hole.AimFrame.Along > 0.999 * hole.AimFrame.Length);
    }

    [Fact]
    public void AnOpenHole_ShowsItsFlagsGreenAndFairway_WithNothingToOpenUp()
    {
        var r = Check(One.Value);
        Assert.False(r.Scene.FromSketch);
        Assert.StartsWith("4 of 4", Row(r, "Flags"));
        Assert.StartsWith("all", Row(r, "Green"));
        Assert.StartsWith("all", Row(r, "Fairway"));
        Assert.Empty(r.Fixes);
    }

    [Fact]
    public void DrawnTreesAcrossTheLine_HideTheFlags_AndSayHowTallIsTooTall()
    {
        var trees = Sketch(Drawn(SketchKinds.Tree, -40, 40, 200, 215));
        var tall = Check(One.Value, trees);
        Assert.True(tall.Scene.FromSketch);
        Assert.StartsWith("0 of 4. Hidden by the trees", Row(tall, "Flags"));
        Assert.Contains("ft tall is in the way", Row(tall, "Flags"));
        Assert.Contains(tall.Fixes, f => f.StartsWith("Leave out the trees in the way: all 4 flags show"));

        // The same trees as low bushes are seen over.
        Assert.StartsWith("4 of 4", Row(Check(One.Value, trees, new TeeViewFile { TreeFeet = 1 }), "Flags"));
    }

    [Fact]
    public void ANarrowClump_IsCuredByMovingTheMarker_OnlyAsFarAsTheDrawnTee()
    {
        // The pin is on the line of play, with a clump 6 yds wide on that line close to the tee.
        var hole = One.Value;
        var settings = new TeeViewFile().Place(new TeeMark(1, "1", hole.Green.X, hole.Green.Z));
        var clump = Drawn(SketchKinds.Tree, -3, 3, 60, 66);
        var roomy = Check(hole, Sketch(clump, Drawn(SketchKinds.Tee, -9, 9, -6, 6)), settings);
        Assert.StartsWith("0 of 1", Row(roomy, "Flags"));
        Assert.Contains(roomy.Fixes, f => f.StartsWith("Move the marker") && f.Contains("still on the drawn tee") && f.Contains("flag 1 shows"));
        Assert.DoesNotContain(Check(hole, Sketch(clump, Drawn(SketchKinds.Tee, -1, 1, -6, 6)), settings).Fixes, f => f.StartsWith("Move the marker"));
    }

    [Fact]
    public void KeyPositions_AreCheckedByName_AndPlacedPinsReplaceTheFiles()
    {
        var hole = One.Value;
        Vec2 a = hole.Frame.ToWorld(new(0, 260)), b = hole.Frame.ToWorld(new(35, 240));
        var settings = new TeeViewFile().Place(new(1, "A", a.X, a.Z)).Place(new(1, "B", b.X, b.Z)).Place(new(1, "2", hole.Green.X, hole.Green.Z)).Place(new(2, "C", 0, 0));
        var r = Check(hole, Sketch(Drawn(SketchKinds.Tree, -8, 8, 200, 215)), settings);
        Assert.True(r.Scene.PinsPlaced);
        Assert.Equal(["2"], r.Flags.Select(f => f.Target.Name));
        Assert.Equal(["A", "B"], r.Letters.Select(l => l.Target.Name));   // C belongs to another hole
        Assert.Contains(r.Rows, x => x.Name.StartsWith("A, 260 yds") && x.Value == "hidden");
        Assert.Contains(r.Rows, x => x.Name.StartsWith("B, ") && x.Value == "seen");
    }

    [Fact]
    public void ASketch_ReplacesOnlyTheKindsItDraws()
    {
        var built = Check(One.Value).Scene;
        var scene = Check(One.Value, Sketch(Drawn(SketchKinds.Bunker, 10, 25, 150, 165))).Scene;
        Assert.Equal(Seen.Bunker, scene.At(new(17, 157)));
        Assert.Single(scene.Hazards, h => h.Kind == Seen.Bunker);
        Assert.True(built.Hazards.Count(h => h.Kind == Seen.Bunker) > 1);
        Assert.Equal(Seen.Green, scene.At(One.Value.GreenFrame));   // no green drawn, so the course's stays
    }

    [Fact]
    public void Water_IsSeenAtItsLevel_NotAtTheBedUnderIt()
    {
        var hole = Hole(2);
        var scene = Check(hole).Scene;
        var pond = scene.Hazards.First(h => h.Kind == Seen.Water);
        var field = ReplayTerrain.Build(Features.Value.Course, hole);
        var deep = Enumerable.Range(0, scene.Width * scene.Height).Where(i => scene.PieceOf(i) == pond.Id).Select(scene.Centre).MinBy(field.HeightFt);
        Assert.True(scene.HeightFt(deep, 0) > field.HeightFt(deep) + 0.5, "the pond's surface stands over its bed");
    }

    [Fact]
    public void AShapelessSketch_CountsAsNone()
    {
        Assert.Null(SketchedHole.Of(1, null, []));
        Assert.Null(SketchedHole.Of(1, new SketchLines(), []));
        Assert.Null(SketchedHole.Load(Path.Combine(Path.GetTempPath(), "no such folder"), 1));
    }

    [Theory]
    [InlineData(0, 1, null)]
    [InlineData(1, 2, "back tee")]
    [InlineData(0, 2, "front tee")]
    [InlineData(1, 3, "tee 2 of 3")]
    public void Tees_AreNamedByTheirPlace_UntilTheHolesCardNamesThem(int index, int count, string? text)
    {
        Assert.Equal(text, TeeViewSheet.TeeText(index, count));
        Assert.Equal(count < 2 ? null : new[] { "Red tee", "White tee" }.ElementAtOrDefault(index), TeeViewSheet.TeeText(index, count, ["Red", "White"]));
    }

    // ───────── the drawing ─────────

    [Fact, Trait("Speed", "Slow")]
    public void TheSheetAndTheDrawing_AreWritten_TheSameEveryTime_AndTheCourseIsLeftAlone()
    {
        string dir = Temp();
        try
        {
            byte[] before = File.ReadAllBytes(FixturePath);
            string Build(string folder) => TeeViews.Build(Features.Value.Course, Features.Value.File.Description, 1, dir, new TeeViewFile(), Path.Combine(dir, folder)).Sheet;
            string a = Build("a"), b = Build("b");
            Assert.Equal("Hole_01 tee view (back tee).png", Path.GetFileName(a));
            Assert.Equal(File.ReadAllBytes(a), File.ReadAllBytes(b));
            using var pencil = SKBitmap.Decode(TeeViewSheet.PencilPath(Path.Combine(dir, "a"), 1, "back tee"));
            Assert.Equal((TeeViewPencil.Width, TeeViewPencil.Height), (pencil.Width, pencil.Height));
            // Soft green for the fairway in the lower part, and red for the flags: colour under the pencil.
            int green = 0, red = 0;
            for (int y = 0; y < pencil.Height; y += 2)
                for (int x = 0; x < pencil.Width; x += 2)
                {
                    var c = pencil.GetPixel(x, y);
                    if (c.Green > c.Red + 12 && c.Green > c.Blue + 20) green++;
                    if (c.Red > 150 && c.Red > c.Green + 70) red++;
                }
            Assert.True(green > 1500, $"green {green}");
            Assert.True(red > 50, $"red {red}");
            Assert.Equal(before, File.ReadAllBytes(FixturePath));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ItsLetteringShipsWithTheApp() => Assert.Contains(Directory.GetFiles(AppContext.BaseDirectory, "Lora*", SearchOption.AllDirectories), f => f.EndsWith(".ttf"));

    // ───────── the card in Studio ─────────

    [Fact]
    public void AMarksButton_SaysWhetherItIsOnTheMap_AndPicksItself()
    {
        string? picked = null;
        var pin = new TeeMarkViewModel("3", n => picked = n);
        Assert.Equal("Pin 3, not placed", pin.State);
        pin.IsPlaced = true;
        Assert.Equal("Pin 3, placed", pin.State);
        pin.PickCommand.Execute(null);
        Assert.Equal("3", picked);
        Assert.StartsWith("Position B", new TeeMarkViewModel("B", _ => { }).State);
    }
}
