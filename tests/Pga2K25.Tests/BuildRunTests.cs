using Pga2K25.HoleSim;
using Pga2K25.Studio.Services;
using Xunit;

namespace Pga2K25.Tests;

/// <summary>What Studio says about a build (7.0): what was built, what wasn't and why, and nothing called finished that isn't.</summary>
[Trait("Area", "Core")]
public sealed class BuildRunTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "build-run-" + Guid.NewGuid().ToString("N"));
    sealed class Lines : IProgress<string>, IProgress<BuildStep>
    {
        public readonly List<string> Log = []; public readonly List<BuildStep> Steps = [];
        public void Report(string value) => Log.Add(value);
        public void Report(BuildStep value) => Steps.Add(value);
    }

    public BuildRunTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, true);

    BuildContext Context(Lines log, CancellationToken cancel = default) =>
        new("x.course", _dir, new StudioSettings(), new CourseExtras(), log) { Cancel = cancel };

    static ProductDefinition Product(string name, Action<BuildContext> build) =>
        new(name, $" - {name}.png", c => { build(c); return "ok"; }) { Pages = [$"{{0}} - {name}.png"] };

    ProductDefinition Writes(string name) => Product(name, c => { c.Log.Report($"drawing {name}"); File.WriteAllText(Path.Combine(_dir, $"Course - {name}.png"), ""); });

    [Fact]
    public void AFailureIsNamedWithItsReason_AndTheRestStillBuild()
    {
        var log = new Lines();
        var s = BuildRun.Run([Writes("A"), Product("B", _ => throw new InvalidDataException("no green on hole 4")), Writes("C")], Context(log), log);
        Assert.Equal("2 built, 1 failed", s.Headline);
        Assert.False(s.Clean);
        var problem = Assert.Single(s.Problems);
        Assert.Equal(("B", "no green on hole 4"), (problem.Product, problem.Detail));
        Assert.Contains(log.Steps, x => x is { Number: 3, Total: 3, Product: "C", Line: "drawing C" });
    }

    [Fact]
    public void WithNoStyleTicked_NothingIsBuilt_AndItSaysSo()
    {
        var log = new Lines();
        var map = Products.All.Single(p => p.Name == "Scorecard map");
        var one = BuildRun.Run([map], Context(log), log);
        Assert.Equal("Scorecard map: nothing was built", one.Headline);
        Assert.Equal(Products.NoScorecardStyles, Assert.Single(one.Problems).Detail);
        Assert.Empty(BuildRecords.Load(_dir));
        var two = BuildRun.Run([Writes("A"), map, Products.All.Single(p => p.Name == "Hole illustrations")], Context(log), log);
        Assert.Equal("1 built, 2 skipped", two.Headline);
    }

    [Fact]
    public void Cancel_StopsAtTheNextLine_AndTheHalfBuiltProductIsNotShownAsBuilt()
    {
        var log = new Lines();
        using var cancel = new CancellationTokenSource();
        var place = new ProductPlace(_dir, "Course");
        var half = Product("B", c =>
        {
            File.WriteAllText(Path.Combine(_dir, "Course - B.png"), "");
            cancel.Cancel();
            c.Log.Report("page 2");
            Assert.Fail("the build carried on after Cancel");
        });
        var a = Writes("A"); var last = Writes("C"); var d = Writes("D");
        var s = BuildRun.Run([a, half, last, d], Context(log, cancel.Token), log);
        Assert.Equal("1 built, 3 cancelled", s.Headline);
        Assert.True(s.Cancelled);
        Assert.Equal(["B", "Not started:"], s.Problems.Select(p => p.Product));
        Assert.Equal("C, D", s.Problems[1].Detail);
        var saved = DateTime.Now.AddHours(-1);
        Assert.Equal(ProductState.Built, Products.StateOf(a, place, saved));
        Assert.Equal(ProductState.Unfinished, Products.StateOf(half, place, saved));
        Assert.Equal(ProductState.NotBuilt, Products.StateOf(last, place, saved));

        BuildRun.Run([Writes("B")], Context(log), log);   // built again to the end
        Assert.Equal(ProductState.Built, Products.StateOf(half, place, saved));
    }

    [Fact]
    public void ACourseSavedDuringABuild_LeavesThatProductOlderThanTheSave()
    {
        var saved = DateTime.MinValue;
        var p = Product("A", _ =>
        {
            Thread.Sleep(30); saved = DateTime.Now; Thread.Sleep(30);
            File.WriteAllText(Path.Combine(_dir, "Course - A.png"), "");
        });
        BuildRun.Run([p], Context(new Lines()));
        var place = new ProductPlace(_dir, "Course");
        Assert.Equal(ProductState.OlderThanSave, Products.StateOf(p, place, saved));
        // Built later by the command line, which keeps no record: its files are newer, so they count.
        File.SetLastWriteTime(Path.Combine(_dir, "Course - A.png"), DateTime.Now.AddMinutes(1));
        Assert.Equal(ProductState.Built, Products.StateOf(p, place, saved));
    }

    [Fact]
    public void Headlines_ReadPlainly()
    {
        BuildResult Ok(string n, double s) => new(n, BuildOutcome.Built, "", s);
        Assert.Equal("Yardage book built in 13 s", new BuildSummary([Ok("Yardage book", 13.2)], 13.2).Headline);
        Assert.Equal("All 2 products built in 2 min 5 s", new BuildSummary([Ok("A", 60), Ok("B", 65)], 125.4).Headline);
        Assert.Contains("open in another program", BuildRun.Explain(new IOException("x", unchecked((int)0x80070020))));
    }

    // ───────────────────────── settings ─────────────────────────

    [Fact]
    public void Settings_ADamagedFileFallsBackToTheBackup_AndDoesNotReplaceIt()
    {
        string path = Path.Combine(_dir, "app", "settings.json");
        var s = new StudioSettings { Credit = "first" };
        s.Save(path);
        s.Credit = "second";
        s.Save(path);
        Assert.Equal("second", StudioSettings.Load(path).Credit);
        Assert.Equal("first", StudioSettings.Load(SafeFile.BackupOf(path)).Credit);

        File.WriteAllText(path, "{ \"Credit\": \"sec");   // cut off part way
        var back = StudioSettings.Load(path);
        Assert.Equal("first", back.Credit);
        back.Credit = "third";
        back.Save(path);
        Assert.Equal("third", StudioSettings.Load(path).Credit);
        Assert.Equal("first", StudioSettings.Load(SafeFile.BackupOf(path)).Credit);
        Assert.Equal(["settings.json", "settings.json.bak"], Directory.GetFiles(Path.GetDirectoryName(path)!).Select(Path.GetFileName).Order());
    }

    [Fact]
    public void Settings_ACoursesChoicesFollowItsFile_ButNotToADifferentCourse()
    {
        string old = Path.Combine(_dir, "a.course"), moved = Path.Combine(_dir, "b.course");
        File.WriteAllText(old, "");
        var s = new StudioSettings();
        s.ExtrasFor(old).BunkerMergeMetres = 4;             // saved before 7.0: no id yet
        Assert.Equal(4, s.ExtrasFor(old, "id-1").BunkerMergeMetres);
        Assert.Equal(10, s.ExtrasFor(moved, "id-1").BunkerMergeMetres);   // a copy beside the original: its own choices
        s.Courses.Remove(moved);
        File.Move(old, moved);
        Assert.Equal(4, s.ExtrasFor(moved, "id-1").BunkerMergeMetres);
        Assert.Equal(10, s.ExtrasFor(moved, "id-2").BunkerMergeMetres);   // another course saved at the same path
        Assert.Equal(4, s.ExtrasFor(old, "id-1").BunkerMergeMetres);      // and the first one turns up again
    }

    // ───────────────────────── course difficulty kept per save ─────────────────────────

    [Fact]
    public void ADifficultyResultIsKeptForItsSaveOnly()
    {
        var stamp = new FileStamp("x.course", new DateTime(2026, 12, 23, 9, 0, 0, DateTimeKind.Utc), 10, "abc");
        HoleSummary Play(string who) => new(1, who, 4, 600, 400, 4.1, 4.32, 0.05, new PhaseSg(0.1, -0.2, 0, 0.05), 0.6, 0.55, double.NaN, 0.02, 0.15, 0.6, 0.4, 3, "Driver")
        { Scores = [4, 5] };
        var result = new CourseDifficultyResult("Course", [new HoleDifficulty(1, 4, 410, "Back", [Play("power")], [Play("normal")], 0.1)], 600, "base", stamp.ModifiedUtc, 61)
        { Skipped = [new SkippedHole(2, 3, 180, "no pins")] };
        CourseDifficultyStore.Save(stamp, result, _dir);
        var back = CourseDifficultyStore.Load(stamp, 600, _dir)!;
        Assert.Equal(result.Power.Score, back.Power.Score);
        Assert.Equal(result.Holes[0].ToPar, back.Holes[0].ToPar);
        Assert.True(double.IsNaN(back.Holes[0].Power[0].Scrambling));
        Assert.Equal(result.Skipped, back.Skipped);
        Assert.Null(CourseDifficultyStore.Load(stamp with { Sha256 = "abd" }, 600, _dir));
        Assert.Null(CourseDifficultyStore.Load(stamp, 300, _dir));
        File.WriteAllText(CourseDifficultyStore.PathFor(stamp, 600, _dir), "{");
        Assert.Null(CourseDifficultyStore.Load(stamp, 600, _dir));
    }
}
