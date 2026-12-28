using Pga2K25.CourseFormat;
using Pga2K25.Studio.Services;
using Pga2K25.Studio.ViewModels;
using Pga2K25.TeeView;
using Pga2K25.TerrainMap;

namespace Pga2K25.Tests;

/// <summary>Studio's side of the 7.9.1 features: the courses set beside this one, comparing saves, and the two sketch cards.</summary>
public class StudioFiveFeaturesTests
{
    static CourseEntry Entry(string path, string name, string id = "", int day = 1) =>
        new(path, name, CourseKind.InProgress, 18, 72, 7000, new DateTime(2026, 12, day, 9, 5, 0), null, Id: id);

    static string Temp() => Directory.CreateTempSubdirectory("five").FullName;

    // ───────── course variety: the courses beside it ─────────

    [Fact]
    public void BesideCourses_AreRememberedForEveryCourse_AndACourseIsNeverSetBesideItself()
    {
        string dir = Temp();
        string Made(string n) { string p = Path.Combine(dir, n + ".course"); File.WriteAllText(p, "x"); return p; }
        string mine = Made("mine"), a = Made("a"), b = Made("b");
        var settings = new StudioSettings(); int saves = 0;
        var vm = new BesideCoursesViewModel(settings, mine, () => saves++);
        vm.ShowLibrary([Entry(mine, "Mine"), Entry(a, "Alpha"), Entry(b, "Beta")]);
        Assert.Equal(["Alpha", "Beta"], vm.Choices.Select(c => c.Name));
        vm.Add(a); vm.Add(a); vm.Add(mine);
        Assert.Equal([a], settings.VarietyCourses);
        Assert.Equal("Alpha", Assert.Single(vm.Picked).Name);
        Assert.Equal(["Beta"], vm.Choices.Select(c => c.Name));   // one already picked isn't offered again
        Assert.Equal([a], Products.VarietyOthers(settings, mine));
        Assert.Empty(Products.VarietyOthers(settings, a));
        vm.Picked[0].RemoveCommand.Execute(null);
        Assert.Empty(settings.VarietyCourses);
        Assert.Equal(2, saves);
        for (int i = 0; i < 9; i++) vm.Add(Made("c" + i));
        Assert.Equal(Pga2K25.CourseCard.CourseVarietyBuilder.MostOthers, vm.Picked.Count);
        Assert.False(vm.CanAdd);
        File.Delete(settings.VarietyCourses[0]);
        Assert.Equal(vm.Picked.Count - 1, Products.VarietyOthers(settings, mine).Count);   // gone from the disk: left out
        Directory.Delete(dir, true);
    }

    [Fact]
    public void ACourseSetBeside_ChangesOnlyTheVarietyPagesSignature()
    {
        string dir = Temp(), mine = Path.Combine(dir, "m.course"), other = Path.Combine(dir, "o.course");
        File.WriteAllText(mine, "m"); File.WriteAllText(other, "o");
        var context = new BuildContext(mine, dir, new StudioSettings(), new CourseExtras(), new Progress<string>());
        ProductDefinition variety = Products.All.Single(p => p.Name == Products.VarietyProduct), cards = Products.All.Single(p => p.Name == "Course cards");
        string? v0 = BuildInputs.Signature(context, variety), c0 = BuildInputs.Signature(context, cards);
        context.Settings.VarietyCourses.Add(other);
        string? v1 = BuildInputs.Signature(context, variety);
        Assert.NotEqual(v0, v1);
        Assert.Equal(c0, BuildInputs.Signature(context, cards));
        File.WriteAllText(other, "saved again");
        Assert.NotEqual(v1, BuildInputs.Signature(context, variety));
        Directory.Delete(dir, true);
    }

    // ───────── compare saves ─────────

    [Fact]
    public void CompareSaves_OffersThisCoursesSaves_NewestFirst_AndStartsOnTheOneBefore()
    {
        var vm = new CompareSavesViewModel("/x/now.course", "Alpha", "id1", "/x/out");
        vm.ShowLibrary([Entry("/x/now.course", "Alpha", "id1", 19), Entry("/x/old.course", "Alpha", "id2", 4), Entry("/x/older.course", "Renamed", "id1", 2),
            Entry("/x/other.course", "Beta", "id3", 18)]);
        Assert.Equal(["/x/now.course", "/x/old.course", "/x/older.course"], vm.Saves.Select(s => s.Path));
        Assert.Equal("/x/now.course", vm.Later?.Path);
        Assert.Equal("/x/old.course", vm.Earlier?.Path);
        Assert.StartsWith("19 Dec 2026", vm.Later!.Label);
        vm.AddSave(Entry("/y/pick.course", "Alpha", "", 11));   // a file picked by hand is the earlier save
        Assert.Equal("/y/pick.course", vm.Earlier?.Path);
        Assert.Equal(4, vm.Saves.Count);
    }

    [Fact]
    public void CompareSaves_WithOneSave_SaysHowToGetAnother()
    {
        var vm = new CompareSavesViewModel("/x/now.course", "Alpha", "id1", "/x/out");
        vm.ShowLibrary([Entry("/x/now.course", "Alpha", "id1", 19)]);
        Assert.Null(vm.Earlier);
        Assert.False(vm.CanCompare);
        Assert.Contains("only one save", vm.Status);
    }

    [Fact]
    public async Task CompareSaves_ListsTheHoles_AndOpensOne()
    {
        string dir = Temp(), course = Path.Combine(TestPaths.RepoRoot, "samples", "fixtures", "short-par5.course");
        string before = Path.Combine(dir, "before.course"); File.Copy(course, before);
        var vm = new CompareSavesViewModel(course, CourseLibrary.Read(course).Name, "", dir);
        vm.ShowLibrary([CourseLibrary.Read(course), CourseLibrary.Read(before)]);
        vm.Earlier = vm.Saves.Single(s => s.Path == before); vm.Later = vm.Saves.Single(s => s.Path == course);
        await vm.CompareAsync();
        Assert.True(vm.HasResult, vm.Status);
        Assert.Equal(CourseLibrary.Read(course).Holes, vm.Rows.Count);
        Assert.All(vm.Rows, r => Assert.Equal(0, r.BarWidth));   // the same file twice: nothing moved
        vm.Rows[0].SelectCommand.Execute(null);
        Assert.True(vm.Rows[0].IsSelected);
        Assert.True(vm.HasHole);
        Assert.Contains($"hole {vm.Rows[0].Number}", vm.HoleTitle, StringComparison.OrdinalIgnoreCase);
        Directory.Delete(dir, true);
    }

    [Fact]
    public void KeptAsBuilt_CanBePutBack_HoleByHole()
    {
        string dir = Temp();
        HoleSketches.Keep(dir, new(1, "bunker-moved", 10, 20));
        HoleSketches.Keep(dir, new(2, "green-smaller", 30, 40));
        HoleSketches.PutBack(dir, 1);
        Assert.Equal(2, Assert.Single(HoleSketches.Load(dir).Kept).Hole);
        Directory.Delete(dir, true);
    }

    // ───────── check the sketches ─────────

    static SketchShape Shape(string kind, double yards, double at = 0) => new(kind, [at, 0, at + 10, 0, at + 10, 10, at, 10], yards);
    static SketchQuestion Ask(int hole, string kind, double yards, double at = 0) => new(hole, [Shape(kind, yards, at)], $"Hole {hole}: what is this shape?", "Why.", $"{kind}, {yards}?");
    static SketchReviewList List(params SketchQuestion[] q) => new(50, 5, 1, false, q);

    [Fact]
    public void Review_AsksOneAtATime_AndCountsOn()
    {
        var answers = new List<(int, string)>();
        var vm = new SketchReviewViewModel((q, k) => answers.Add((q.Hole, k)), _ => { }, _ => { }, _ => { });
        SketchQuestion one = Ask(9, SketchKinds.Bunker, 1181), two = Ask(12, SketchKinds.Bunker, 550), three = Ask(10, SketchKinds.Fairway, 523);
        vm.Show(List(one, two, three));
        Assert.Equal("Question 1 of 3, largest first", vm.ProgressText);
        Assert.Equal("Keep as bunker", vm.KeepLabel);
        Assert.Equal("50 shapes read. 45 are clear. The other 5, and 1 thing not found, make 3 questions.", vm.Summary);
        Assert.Equal([12, 10], vm.Next.Select(n => n.Hole));
        Assert.Equal("Bunker (read)", vm.Kinds.Single(k => k.IsRead).Label);
        vm.KeepCommand.Execute(null);
        Assert.Equal([(9, SketchKinds.Bunker)], answers);
        Assert.Equal(12, vm.Question!.Hole);
        vm.Show(List(two, three));   // read again once the answer is saved
        Assert.Equal("Question 2 of 3, largest first", vm.ProgressText);
        vm.LaterCommand.Execute(null);
        Assert.Equal(10, vm.Question!.Hole);
        vm.Kinds.Single(k => k.Name == "Trees").PickCommand.Execute(null);
        Assert.Equal((10, SketchKinds.Tree), answers[^1]);
        vm.Show(List(two));
        Assert.Equal(12, vm.Question!.Hole);   // the one put off comes round again
        Assert.Equal(1, vm.Count);
        vm.KeepCommand.Execute(null);
        vm.Show(List());
        Assert.False(vm.HasQuestion);
        Assert.Equal(0, vm.Count);
    }

    [Fact]
    public void Review_SomethingMissingIsDrawnOrLeft_AndATreeGroupCanBeTakenApart()
    {
        SketchQuestion? settled = null, drawn = null;
        var vm = new SketchReviewViewModel((_, _) => { }, q => settled = q, q => drawn = q, _ => { });
        var missing = new SketchQuestion(17, [], "Hole 17: no green found", "", "no green found") { Missing = new(17, SketchAnswer.NoGreen) };
        var trees = new SketchQuestion(4, [Shape(SketchKinds.Tree, 200), Shape(SketchKinds.Tree, 100, 50)], "Hole 4: are these 2 shapes trees?", "", "2 tree shapes?");
        vm.Show(List(trees, missing));
        Assert.EndsWith("Trees are asked about once per hole.", vm.Summary);
        Assert.True(vm.CanTakeApart);
        vm.TakeApartCommand.Execute(null);
        Assert.Equal(3, vm.Count);
        Assert.Single(vm.Question!.Shapes);
        vm.Show(List(missing));
        Assert.True(vm.IsMissing);
        Assert.Equal("Draw the green", vm.DrawLabel);
        vm.DrawCommand.Execute(null);
        Assert.Same(missing, drawn);
        vm.LeaveCommand.Execute(null);
        Assert.Same(missing, settled);
    }

    [Theory]
    [InlineData(SketchKinds.Bunker, "Is this sand?")]
    [InlineData(SketchKinds.Tree, "Are these trees?")]
    [InlineData(SketchKinds.Fairway, "Is this fairway?")]
    [InlineData(SketchKinds.Other, "What is this?")]
    public void Review_TheMapsLabelAsksInAFewWords(string kind, string label) => Assert.Equal(label, SketchReviewViewModel.LabelOf(Ask(1, kind, 10)));

    // ───────── sketch against built ─────────

    [Fact]
    public void AgainstBuilt_NumbersTheDifferences_PinsThemOnce_AndKeepsThePickedOne()
    {
        var pinned = new List<SketchDifference>(); SketchDifference? kept = null, shown = null;
        var vm = new SketchBuiltViewModel(d => pinned.AddRange(d), d => kept = d, d => shown = d);
        SketchDifference a = new("bunker-missing", "Bunker not built", "176 sq yds", "nothing", "Right, 251 to 273 yds", new(0, 0)),
            b = new("green", "Green smaller", "8,350 sq ft", "6,640 sq ft", "20% smaller all round", new(5, 5));
        vm.Show(1, new SketchComparison(true, [a, b], "2 bunkers match to within a yard.", 0));
        Assert.Equal("Hole 1. 2 differences. 2 bunkers match to within a yard.", vm.Summary);
        Assert.Equal([1, 2], vm.Rows.Select(r => r.Number));
        Assert.False(vm.CanKeep);
        vm.Rows[1].PickCommand.Execute(null);
        Assert.Same(b, shown);
        Assert.True(vm.Rows[1].IsPicked);
        vm.KeepCommand.Execute(null);
        Assert.Same(b, kept);
        vm.PinCommand.Execute(null);
        Assert.Equal([a, b], pinned);
        Assert.False(vm.CanPin);   // pinned already
        vm.Show(1, new SketchComparison(true, [a], "", 1));
        Assert.Equal("Hole 1. 1 difference. 1 left as built.", vm.Summary);
        vm.Show(2, new SketchComparison(false, [], "", 0));
        Assert.StartsWith("Hole 2 isn't built yet", vm.Summary);
        vm.Show(3, new SketchComparison(true, [], "", 0));
        Assert.Equal("Hole 3. Built as you drew it.", vm.Summary);
    }
}
