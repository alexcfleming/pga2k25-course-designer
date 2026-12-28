using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.HoleSim;
using Pga2K25.Studio.ViewModels;
using Pga2K25.TerrainMap;
using Pga2K25.View3D;

namespace Pga2K25.Tests;

/// <summary>The plant list: bushes the game files as trees, exceptions for one course, heights, and buried trees.</summary>
[Trait("Area", "Course")]
public class PlantBookTests
{
    const string Maple = "Assets/Foliage/SpeedTree8/Trees/Maple_Red/Prefabs/Maple_Red_904", Oak = "Assets/Foliage/SpeedTree8/Trees/Oak_White/Prefabs/Oak_White_904",
        Birch = "Assets/Foliage/SpeedTree8/Trees/Birch_River/Prefabs/Birch_River_004", Conifer = "Assets/Foliage/SpeedTree/Trees/Generic_Conifer/Prefabs/Generic_Conifer_01",
        Gorse = "Assets/Foliage/SpeedTree/Bushes/GorseBushes/Prefabs/GorseBush01";

    /// <summary>The tests read courses with the shipped list, whatever the designer has set on this computer.</summary>
    [ModuleInitializer]
    internal static void OwnList() => PlantBook.UserPath = Path.Combine(Path.GetTempPath(), $"plants-test-{Environment.ProcessId}", "plants.json");

    [Fact]
    public void Shipped_ABushFiledAsATreeIsABushOnEveryCourseAndAnExceptionHoldsForItsCourseOnly()
    {
        var book = PlantBook.Shipped;
        var maple = book.Of(Maple, "Any course")!;
        Assert.Equal((PlantKind.Bush, PlantLook.Rounded, 6.0), (maple.Kind, maple.Look, maple.HeightFt));
        Assert.Equal(PlantKind.Tree, book.Of(Maple.Replace("904", "903"))!.Kind);
        Assert.Equal(PlantKind.Bush, book.Of(Oak, "Pilolcura Analysis")!.Kind);
        Assert.Equal(PlantKind.Tree, book.Of(Oak, "Another course")!.Kind);
        Assert.Null(book.Of("Assets/CourseGen/Detail/Rocks/RockAPrefab"));
    }

    [Theory]
    [InlineData(Birch, PlantLook.Broadleaf, 36)]
    [InlineData(Conifer, PlantLook.Conifer, 43)]
    [InlineData(Gorse, PlantLook.Spiky, 6)]
    [InlineData("Assets/Foliage/SpeedTree/Bushes/AfghanBushes/Prefabs/AfghanBush03", PlantLook.Twiggy, 6)]
    [InlineData("Assets/Foliage/SpeedTree/Bushes/Elderberry/Prefabs/Elderberry_01", PlantLook.Rounded, 6)]
    public void Unmarked_ThePlantTakesItsShapeFromItsName(string path, PlantLook look, double feet)
    {
        var s = PlantBook.Shipped.Of(path)!;
        Assert.Equal((look, feet, 1.0), (s.Look, s.HeightFt, s.Size));
    }

    [Fact]
    public void Marks_TheCoursesOwnWinsThenTheShippedExceptionThenTheOneForEveryCourse()
    {
        var book = new PlantBook([new("Oak_White_904", PlantLook.Broadleaf, 50), new("Birch_River_004", PlantLook.Twiggy, 3), new("Birch_River_004", PlantLook.Conifer, 60) { CourseId = "x" }]);
        Assert.Equal(50, book.Of(Oak, "Elsewhere")!.HeightFt);
        Assert.Equal(PlantKind.Bush, book.Of(Oak, "Pilolcura")!.Kind);
        Assert.Equal(PlantKind.Tree, book.With(new("Oak_White_904", PlantLook.Broadleaf, 40) { CourseId = "p" }).Of(Oak, "Pilolcura", "p")!.Kind);
        Assert.Equal(PlantKind.Bush, book.Of(Birch, "", "y")!.Kind);
        Assert.Equal((PlantKind.Tree, TreeForm.Conifer), (book.Of(Birch, "", "x")!.Kind, book.Of(Birch, "", "x")!.Form));
        Assert.Equal(0.5, book.Of(Birch)!.Size);
        // One mark for an item on a course: the later replaces the earlier.
        Assert.Equal(3, book.With(new("birch_river_004", PlantLook.Rounded, 5)).Own.Count);
    }

    [Fact]
    public void Sunk_ABuriedTreeShowsItsTopAndCountsAsABushOnceThatIsAllItShows()
    {
        var tree = new PlacedObject(Conifer, default, 1, 0);
        Assert.Same(tree, BuriedPlants.Sunk(tree, 0.8));   // within the ground's own error
        Assert.Same(tree, BuriedPlants.Sunk(tree, -5));    // raised, not buried
        var part = BuriedPlants.Sunk(tree, 4);
        Assert.Equal((PlantKind.Tree, 4.0, 1.0), (part.Species!.Kind, part.Sunk!.Value.Metres, part.Scale));
        var top = BuriedPlants.Sunk(tree with { Scale = 2 }, 22.5);
        Assert.Equal((PlantKind.Bush, PlantLook.Conifer, 2.0), (top.Species!.Kind, top.Species.Look, top.Sunk!.Value.Scale));
        Assert.True(top.Scale < 2);
        // Deeper than it is thought to be tall: a bush's worth still shows.
        var deep = BuriedPlants.Sunk(tree, 40);
        Assert.Equal(43 * 0.3048 * 0.95 - BuriedPlants.LeastShowing, deep.Sunk!.Value.Metres, 6);
        // A small bush sunk a little has nothing to spare and stays where it is.
        Assert.Null(BuriedPlants.Sunk(new PlacedObject(Gorse, default, 0.9, 0), 1).Sunk);
    }

    /// <summary>One tree 10 m under the ground, one standing on it and one maple, on a real course's ground.</summary>
    static CourseModel Planted(out Vec2 at)
    {
        var source = CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "murray-estate.course"));
        var desc = (JsonObject)source.Description.DeepClone();
        var hole = Samples.Course("murray-estate.course").Holes[0];
        var (a, b) = (hole.Tees[^1], hole.Pins[0]);
        at = new Vec2((a.X + b.X) / 2, (a.Z + b.Z) / 2);
        double ground = TerrainReplay.Build(Samples.Course("murray-estate.course"), at - new Vec2(5, 5), at + new Vec2(5, 5), new TerrainModelOptions { CellMetres = 1, LargeBrushHardness = 0.3 }).Sample(at);
        JsonNode Item(double x, double z, JsonNode y) => new JsonObject
        {
            ["position"] = new JsonObject { ["x"] = x, ["y"] = y, ["z"] = z }, ["scale"] = new JsonObject { ["x"] = 1.0 }, ["rotation"] = new JsonObject { ["y"] = 0.0 },
        };
        JsonNode Group(string path, params JsonNode[] items) => new JsonObject { ["Key"] = new JsonObject { ["path"] = path }, ["Value"] = new JsonObject { ["items"] = new JsonArray(items) } };
        desc["placedObjects4"] = new JsonArray(
            Group(Conifer, Item(at.X, at.Z, ground - 10), Item(at.X + 3, at.Z, "-Infinity")), Group(Maple, Item(at.X, at.Z + 3, "-Infinity")));
        return CourseModel.From(desc);
    }

    [Fact]
    public void ABuriedTreeAndABushFiledAsOneStopNoShotAndCountAsBushesEverywhere()
    {
        var course = Planted(out var at);
        var plants = course.AsPlanted();
        Assert.Equal([PlantKind.Bush, PlantKind.Tree, PlantKind.Bush], plants.Select(p => p.Species!.Kind));
        Assert.Equal(10, plants[0].Sunk!.Value.Metres, 1);
        Assert.Equal(at, plants[0].Position);
        Assert.Same(plants, course.AsPlanted());

        var spots = PlantSpots.Of(course);
        Assert.Equal([10, 0, 0], spots.Select(s => Math.Round(s.SunkMetres, 1)));
        Assert.Equal((1, 0), Planting.From(course).Count(PlantKind.Tree));
        Assert.Equal((2, 0), Planting.From(course).Count(PlantKind.Bush));
        Assert.Contains(("Bushes", 1), ObjectInventory.Count(course));   // by the list alone: the inventory doesn't replay the ground


        var scene = Scene3D.Build(course, new View3DOptions { MaxGrid = 200, Map = new TerrainMapOptions { Terrain = new TerrainModelOptions { CellMetres = 8 } } });
        Assert.Contains(scene.Species, s => s is { Name: "Maple Red", Shape: PlantLook.Rounded });
        Assert.Equal(1, scene.Plants.Count(p => p.SunkMetres > 9));
    }

    [Fact]
    public void SimTree_ABuriedOneStandsLower()
    {
        var full = new SimTree(new FramePoint(0, 0), true, 1);
        var sunk = full with { SunkFt = 12 };
        Assert.Equal(full.TopFt - 12, sunk.TopFt, 9);
        Assert.Equal(full.ReachAt(30), sunk.ReachAt(18), 9);
        Assert.Equal(full.RadiusYards, sunk.RadiusYards);
    }

    [Fact]
    public void Editor_SavesReadsBackAndPutsBack()
    {
        var course = Planted(out _);
        int read = 0;
        try
        {
            var list = new PlantListViewModel(course, () => read++);
            Assert.Equal(["Generic_Conifer_01", "Maple_Red_904"], list.Items.Select(i => i.Item));
            list.Selected = list.Items[1];
            Assert.Equal((PlantListViewModel.LargeBush, "Rounded", "6", false, false), (list.Kind, list.Shape, list.Height, list.ThisCourseOnly, list.CanPutBack));
            list.Selected = list.Items[0];
            Assert.Equal((PlantListViewModel.Tree, "Conifer"), (list.Kind, list.Shape));
            list.Kind = PlantListViewModel.SmallBush;
            Assert.Equal(("Rounded", "3"), (list.Shape, list.Height));
            list.Height = "tall";
            list.SaveCommand.Execute(null);
            Assert.True(list.HasError);
            Assert.Equal(0, read);
            list.Height = (2.5).ToString(); list.ThisCourseOnly = true;
            list.SaveCommand.Execute(null);
            Assert.Equal(1, read);

            var mark = Assert.Single(PlantBook.Current.Own);
            Assert.Equal((PlantLook.Rounded, 2.5, course.Id), (mark.Look, mark.HeightFt, mark.CourseId));
            Assert.Equal(PlantKind.Bush, PlantBook.Current.Of(Conifer, course.Name, course.Id)!.Kind);
            Assert.Equal(PlantKind.Tree, PlantBook.Current.Of(Conifer, "Another", "another")!.Kind);

            list = new PlantListViewModel(course, () => read++);
            list.Selected = list.Items[0];
            Assert.True(list.CanPutBack);
            list.PutBackCommand.Execute(null);
            Assert.Empty(PlantBook.Current.Own);
            Assert.False(File.Exists(PlantBook.UserPath));
        }
        finally { if (Directory.Exists(Path.GetDirectoryName(PlantBook.UserPath))) Directory.Delete(Path.GetDirectoryName(PlantBook.UserPath)!, true); }
    }
}
