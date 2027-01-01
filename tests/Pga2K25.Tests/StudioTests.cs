using Pga2K25.Maps;
using Pga2K25.Studio.Services;
using Pga2K25.Studio.ViewModels;

namespace Pga2K25.Tests;

[Trait("Area", "Core")]
public class StudioTests
{
    [Theory]
    [InlineData("+13'6\"", 13.5)]
    [InlineData("-0'7", -0.5833)]
    [InlineData("13 ft 6 in", 13.5)]
    [InlineData("-5.33", -5.33)]
    [InlineData("−2 ft 4 in", -2.3333)]
    [InlineData("9", 9)]
    public void TryParseFeet_ReadsTheMeasureToolAndTypedForms(string text, double feet)
    {
        Assert.True(Measurements.TryParseFeet(text, out double v));
        Assert.Equal(feet, v, 3);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("3'14\"")]
    public void TryParseFeet_RejectsNonsense(string text) => Assert.False(Measurements.TryParseFeet(text, out _));

    // 3.4: Archive hides a course from the library in Studio only. It follows the course's id through a rename or a
    // move; a copy saved as a new file (its own id) shows as usual; a file without an id is kept by its path.
    [Fact]
    public void Archive_FollowsTheCourseIdNotTheFile()
    {
        static CourseEntry E(string path, string name, string id) => new(path, name, CourseKind.Routed, 18, 72, 7000, new DateTime(2026, 11, 14), null, Id: id);
        var settings = new StudioSettings();
        var halvoy = E(@"C:\Courses\byvwcvzpqavk.course", "Halvoy", "offlineSavebyvwcvzpqavk");
        settings.Archive(halvoy, new DateTime(2026, 11, 14, 9, 0, 0));
        Assert.True(settings.IsArchived(halvoy));
        Assert.True(settings.IsArchived(E(@"D:\Moved\byvwcvzpqavk.course", "Halvoy Links", "offlineSavebyvwcvzpqavk")));   // renamed and moved
        Assert.False(settings.IsArchived(E(@"C:\Courses\Halvoy_plotstarter_copy.course", "Halvoy", "offlineSaveHalvoy_plotstarter_copy")));
        Assert.Equal("Halvoy", settings.ArchiveOf(halvoy)!.Name);
        settings.Archive(halvoy);   // archiving again keeps one entry
        Assert.Single(settings.Archived);
        settings.Restore(halvoy);
        Assert.False(settings.IsArchived(halvoy));

        var noId = E(@"C:\Courses\old.course", "Old", "");
        settings.Archive(noId);
        Assert.True(settings.IsArchived(noId));
        Assert.False(settings.IsArchived(E(@"C:\Courses\other.course", "Other", "")));

        // The list survives a save: settings.json round trip.
        var json = System.Text.Json.JsonSerializer.Serialize(settings);
        var back = System.Text.Json.JsonSerializer.Deserialize<StudioSettings>(json)!;
        Assert.True(back.IsArchived(noId));
        Assert.Equal(settings.Archived[0].Archived, back.Archived[0].Archived);
    }

    [Theory]
    [InlineData("All", "", "Routed", "Halvoy", false, true)]
    [InlineData("All", "", "Routed", "Halvoy", true, false)]            // archived: out of every view but Archived
    [InlineData("Routed", "", "Blank", "Halvoy", false, false)]
    [InlineData("Archived", "", "Routed", "Halvoy", true, true)]
    [InlineData("Archived", "", "Routed", "Halvoy", false, false)]
    [InlineData("Archived", "cary", "Blank", "Halvoy", true, false)]    // the search still applies
    [InlineData("All", "halv", "Blank", "Halvoy", false, true)]
    public void Library_ArchivedCoursesShowOnlyInTheArchivedView(string filter, string search, string kind, string name, bool archived, bool shows) =>
        Assert.Equal(shows, Pga2K25.Studio.ViewModels.LibraryViewModel.Shows(filter, search, kind, name, archived));

    // Murray Estate hole 1, pin 3 picked in the bar: the approach played to pin 1 because opening the step on a new
    // hole or tee reset its pin to 1.
    [Theory]
    [InlineData(3, 4, 4, true, 3, "drive")]
    [InlineData(2, 4, 3, false, 2, "tee")]
    [InlineData(4, 4, 5, false, 4, "yards")]
    [InlineData(4, 2, 4, true, 1, "drive")]
    public void HoleSim_ApproachStartsAtTheBarsPin(int barPin, int pins, int par, bool hasRun, int pin, string from)
    {
        var start = Pga2K25.Studio.ViewModels.HoleSimViewModel.ApproachStart(barPin, pins, par, hasRun);
        Assert.Equal(pin, start.Pin);
        Assert.Equal(from, start.From);
    }

    [Fact]
    public void Measurements_SaveThenLoad_KeepsEveryReading()
    {
        string path = Path.Combine(Path.GetTempPath(), $"studio-measure-{Guid.NewGuid():N}", "Measurements.csv");
        var legs = new List<MeasuredLeg> { new(3, false, 235, -4.08), new(1, true, 302, 3), new(3, false, 235, -3.5) };
        Measurements.Save(path, legs);
        var back = Measurements.Load(path);
        Assert.Equal(3, back.Count);
        Assert.Equal(new MeasuredLeg(1, true, 302, 3), back[0]);
        Assert.Contains(back, m => m.Hole == 3 && m.Feet == -4.08);
        // The same format as the repository's calibration files.
        var sample = Measurements.Load(Path.Combine(TestPaths.SamplesDir, "..", "calibration", "route-heights", "berwick-coast.csv"));
        Assert.Equal(36, sample.Count);
        Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
    }

    [Fact]
    public void NotWaterMarks_SaveThenLoad()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"studio-notwater-{Guid.NewGuid():N}");
        Assert.Empty(Pga2K25.CourseFormat.NotWaterMarks.Load(dir));
        Pga2K25.CourseFormat.NotWaterMarks.Save(dir, [new() { X = -697, Z = 594, Note = "path, dry in game" }, new() { X = 10.5, Z = -3 }]);
        var back = Pga2K25.CourseFormat.NotWaterMarks.Points(dir);
        Assert.Equal([new Pga2K25.CourseFormat.Vec2(-697, 594), new Pga2K25.CourseFormat.Vec2(10.5, -3)], back);
        Assert.Equal("path, dry in game", Pga2K25.CourseFormat.NotWaterMarks.Load(dir)[0].Note);
        Directory.Delete(dir, recursive: true);
    }

    [Fact]
    public void CourseLibrary_ReadsACourseWithoutChangingIt()
    {
        string path = Path.Combine(TestPaths.SamplesDir, "berwick-coast.course");
        var before = File.GetLastWriteTimeUtc(path);
        var entry = CourseLibrary.Read(path);
        Assert.Null(entry.Error);
        Assert.Equal("Berwick Coast", entry.Name);
        Assert.Equal(18, entry.Holes);
        Assert.Equal(72, entry.Par);
        Assert.Equal(7035, entry.Yards);
        Assert.NotNull(entry.Thumbnail);
        Assert.Equal(before, File.GetLastWriteTimeUtc(path));
    }

    [Fact]
    public void Products_FindTheirPagesAndPdfsInReadingOrder()
    {
        string root = Path.Combine(Path.GetTempPath(), $"studio-products-{Guid.NewGuid():N}");
        var settings = new StudioSettings { OutputRoot = root };
        string dir = Products.OutputDir(settings, "Test Course");
        Directory.CreateDirectory(Path.Combine(dir, "Test Course - Green Studies"));
        foreach (var f in new[] { "Test Course - Greens Book.png", "Test Course - Greens Book.pdf",
                                  "Test Course - Green Studies/Hole_10.png", "Test Course - Green Studies/Hole_02.png" })
            File.WriteAllBytes(Path.Combine(dir, f), [0]);
        var greens = Products.All.Single(p => p.Name == "Greens book");

        var pages = Products.PagesOf(greens, settings, "Test Course");
        Assert.Equal(["Greens Book", "Hole 2", "Hole 10"], pages.Select(p => p.Title));
        Assert.Single(Products.PdfsOf(greens, settings, "Test Course"));
        Assert.Empty(Products.PagesOf(Products.All.Single(p => p.Name == "Course cards"), settings, "Test Course"));
        Directory.Delete(root, recursive: true);
    }

    [Fact]
    public void ScorecardStyles_NoneTickedToStart_BuildOnlyTheTickedOnes()
    {
        var extras = new CourseExtras();
        Assert.Empty(extras.ScorecardThemeKinds());   // default: none, so nothing builds until a style is ticked

        extras.SetScorecardTheme(MapThemeKind.RoutingPlan, true);
        extras.SetScorecardTheme(MapThemeKind.Vintage, true);
        extras.SetScorecardTheme(MapThemeKind.Vintage, true);   // ticking twice changes nothing
        Assert.Equal([MapThemeKind.Vintage, MapThemeKind.RoutingPlan], extras.ScorecardThemeKinds());   // menu order

        // Saved by name, and survives a settings round trip.
        var json = System.Text.Json.JsonSerializer.Serialize(extras);
        var back = System.Text.Json.JsonSerializer.Deserialize<CourseExtras>(json)!;
        Assert.Equal([MapThemeKind.Vintage, MapThemeKind.RoutingPlan], back.ScorecardThemeKinds());

        // The last one can be unticked too: back to none.
        back.SetScorecardTheme(MapThemeKind.Vintage, false);
        back.SetScorecardTheme(MapThemeKind.RoutingPlan, false);
        Assert.Empty(back.ScorecardThemeKinds());
        Assert.Null(back.ScorecardThemes);

        // A style added in a later release isn't ticked for a course that ticked the others; unknown names are ignored.
        var all = new CourseExtras();
        foreach (var k in Enum.GetValues<MapThemeKind>()) all.SetScorecardTheme(k, true);
        Assert.Equal(Enum.GetValues<MapThemeKind>(), all.ScorecardThemeKinds());
        Assert.NotNull(all.ScorecardThemes);
        Assert.Empty(new CourseExtras { ScorecardThemes = ["Retired"] }.ScorecardThemeKinds());
    }

    sealed class LogLines : IProgress<string>
    {
        public List<string> Lines { get; } = [];
        public void Report(string value) => Lines.Add(value);
    }

    [Fact]
    public void ScorecardMap_WithNoStyleTicked_BuildsNothingAndSaysWhy()
    {
        var product = Products.All.Single(p => p.Name == "Scorecard map");
        var log = new LogLines();
        string dir = Path.Combine(Path.GetTempPath(), $"studio-noticks-{Guid.NewGuid():N}");
        // The course file isn't even read: with nothing ticked the build stops first.
        var result = product.Build(new BuildContext(Path.Combine(dir, "missing.course"), dir, new StudioSettings(), new CourseExtras(), log));
        Assert.Null(result);
        Assert.Equal([Products.NoScorecardStyles], log.Lines);
        Assert.False(Directory.Exists(dir));
    }

    [Fact]
    public void ProductState_IsBuiltOlderThanTheSaveOrNotBuilt()
    {
        string root = Path.Combine(Path.GetTempPath(), $"studio-state-{Guid.NewGuid():N}");
        var settings = new StudioSettings { OutputRoot = root };
        var greens = Products.All.Single(p => p.Name == "Greens book");
        var saved = new DateTime(2026, 11, 10, 12, 0, 0);
        Assert.Equal(ProductState.NotBuilt, Products.StateOf(greens, settings, "Test Course", saved));

        string dir = Products.OutputDir(settings, "Test Course");
        Directory.CreateDirectory(dir);
        string sheet = Path.Combine(dir, "Test Course - Greens Book.png");
        File.WriteAllBytes(sheet, [0]);
        File.SetLastWriteTime(sheet, saved.AddHours(-1));
        Assert.Equal(ProductState.OlderThanSave, Products.StateOf(greens, settings, "Test Course", saved));
        File.SetLastWriteTime(sheet, saved.AddMinutes(5));
        Assert.Equal(ProductState.Built, Products.StateOf(greens, settings, "Test Course", saved));
        Directory.Delete(root, recursive: true);
    }

    [Fact]
    public void Menu_HasThirteenEntries_WithEveryProductAndToolOnExactlyOne()
    {
        var pages = WorkspaceMenu.Pages.ToList();
        Assert.Equal(["Home", "Design", "Check", "Produce", "Setup"], WorkspaceMenu.Groups.Select(g => g.Title));
        Assert.Equal(13, pages.Count);
        Assert.Equal(13, pages.Select(p => p.Icon).Distinct().Count());
        var sections = pages.SelectMany(p => p.Tabs).Select(t => t.Section).ToList();
        Assert.Equal(sections.Count, sections.Distinct().Count());
        // The printed terrain map is on the map's own page; every other product is found by its name.
        foreach (var name in Products.All.Select(p => p.Name).Concat([WorkspaceViewModel.HoleSimSection, WorkspaceViewModel.OverheadSection, WorkspaceViewModel.RoutingLabSection,
                     WorkspaceViewModel.MeasurementsSection, WorkspaceViewModel.ReadinessSection, WorkspaceViewModel.SettingsSection, WorkspaceViewModel.EstimateInputsSection, WorkspaceViewModel.CompareSection, WorkspaceViewModel.HomeSection]))
            Assert.Contains(name, sections);
        Assert.Equal("Books", WorkspaceMenu.PageOf("Yardage book").Title);
        Assert.Equal("Cards and estimate", WorkspaceMenu.PageOf(Products.VarietyProduct).Title);
        Assert.Contains(WorkspaceMenu.PageOf(WorkspaceViewModel.CompareSection), WorkspaceMenu.Groups.Single(g => g.Title == "Check").Pages);
        Assert.False(new StudioSettings().MenuCollapsed);
    }

    [Fact]
    public void Menu_APagesDotIsTheMostPressingOfItsProducts()
    {
        var books = WorkspaceMenu.PageOf("Yardage book");
        ProductState? With(ProductState yardage) => WorkspaceMenu.StateOf(books, s => s == "Yardage book" ? yardage : ProductState.Built);
        Assert.Equal(ProductState.OlderThanSave, With(ProductState.OlderThanSave));
        Assert.Equal(ProductState.Unfinished, With(ProductState.Unfinished));
        Assert.Equal(ProductState.Built, With(ProductState.NotBuilt));
        Assert.Equal(ProductState.NotBuilt, WorkspaceMenu.StateOf(books, _ => ProductState.NotBuilt));
        Assert.Null(WorkspaceMenu.StateOf(WorkspaceMenu.PageOf(WorkspaceViewModel.MeasurementsSection), _ => null));
    }

    static NextStepInputs Home(CourseExtras extras, int holes = 18, int? open = 0, params (string Name, ProductState State)[] states) =>
        new(Products.All.ToDictionary(p => p.Name, p => states.FirstOrDefault(s => s.Name == p.Name) is { Name: not null } s ? s.State : ProductState.Built),
            holes, extras, new DateTime(2026, 12, 20, 9, 30, 0), open, "39 of 46 checks from the course file pass.");

    [Fact]
    public void Home_ListsWhatIsBehindFirst_AndAFinishedCourseHearsOnlyThat()
    {
        var steps = NextStep.For(Home(new CourseExtras(), open: 7, states: [("Hole sheets", ProductState.OlderThanSave), ("Greens book", ProductState.Unfinished), ("Yardage book", ProductState.NotBuilt)]));
        Assert.Equal(["Hole sheets", "Greens book"], steps[0].Build);
        Assert.Equal("Build these 2", steps[0].Action);
        Assert.Equal(WorkspaceViewModel.ReadinessSection, steps[1].Section);
        Assert.StartsWith("7 checks", steps[1].Title);
        Assert.Contains(steps, s => s.Build.SequenceEqual(["Yardage book"]));
        // No style is ticked, so neither artwork product can be built: it is offered as a choice, never a build.
        Assert.DoesNotContain(steps, s => s.Build.Contains("Scorecard map") || s.Build.Contains("Hole illustrations"));

        var finished = new CourseExtras { Stage = CourseStage.FromLabel(CourseStage.Labels[1]) };
        var few = NextStep.For(Home(finished, open: 7, states: [("Hole sheets", ProductState.OlderThanSave), ("Yardage book", ProductState.NotBuilt)]));
        Assert.Equal(["Hole sheets"], Assert.Single(few).Build);
        Assert.Empty(NextStep.For(Home(finished, open: 7)));
    }

    [Fact]
    public void Home_AnEmptyPlotIsPointedAtTheRoutingLab()
    {
        var step = Assert.Single(NextStep.For(Home(new CourseExtras(), holes: 0, open: null)));
        Assert.Equal(WorkspaceViewModel.RoutingLabSection, step.Section);
    }

    [Fact]
    public void Home_TheRowsStayPutWhileTheChecksRunAndWhateverTheyFind()
    {
        List<NextStep> With(int? open, bool failed = false) =>
            NextStep.For(Home(new CourseExtras(), open: open, states: [("Hole sheets", ProductState.OlderThanSave), ("Yardage book", ProductState.NotBuilt)]) with { ChecksFailed = failed });
        var waiting = With(null);
        Assert.Equal("Checking the course…", waiting[1].Title);
        Assert.False(waiting[1].Ready);
        foreach (var after in new[] { With(7), With(1), With(0), With(null, failed: true) })
        {
            Assert.Equal(waiting.Count, after.Count);
            Assert.All(waiting.Zip(after).Where((_, i) => i != 1), t => Assert.Equal(t.First.Title, t.Second.Title));
            Assert.True(after[1].Ready);
            Assert.Equal(WorkspaceViewModel.ReadinessSection, after[1].Section);
        }
        Assert.Equal("Review 7 checks", With(7)[1].Action);
        Assert.Equal("Review 1 check", With(1)[1].Action);
    }

    [Fact]
    public void Home_ArtworkWithNothingPickedIsOneRow()
    {
        (string, ProductState)[] none = [("Scorecard map", ProductState.NotBuilt), ("Hole illustrations", ProductState.NotBuilt)];
        var row = NextStep.For(Home(new CourseExtras(), states: none))[^1];
        Assert.Equal("No scorecard map or hole illustration styles picked", row.Title);
        Assert.Equal($"{Products.All.Single(p => p.Name == "Scorecard map").StyleTiles.Count} map styles and {Products.IllustrationNames.Count} illustration styles to choose from.", row.Detail);
        Assert.Equal("Scorecard map", row.Section);
        var one = NextStep.For(Home(new CourseExtras(), states: none[1]))[^1];
        Assert.Equal("No hole illustration styles picked", one.Title);
        Assert.Equal($"{Products.IllustrationNames.Count} styles to choose from.", one.Detail);
    }

    [Theory]
    [InlineData(ProductState.Built, "18 pages", "18 pages")]
    [InlineData(ProductState.OlderThanSave, "18 pages", "Older than save")]
    [InlineData(ProductState.Unfinished, "", "Not finished")]
    [InlineData(ProductState.NotBuilt, "", "Not built")]
    [InlineData(ProductState.NotBuilt, "takes a few minutes", "Not built, takes a few minutes")]
    public void Home_ATileSaysHowMuchIsBuiltOrWhyItIsNot(ProductState state, string detail, string line)
    {
        var tile = new ProductTileViewModel(Products.All[1], state, detail, () => { });
        Assert.Equal(line, tile.Line);
        Assert.Equal(state == ProductState.NotBuilt, tile.IsSample);
    }

    [Fact]
    public void EveryProductHasASamplePicture_AndThoseWithOneLookSayWhatTheyAreFor()
    {
        string assets = Path.Combine(TestPaths.RepoRoot, "src", "Pga2K25.Studio", "Assets");
        foreach (var p in Products.All)
        {
            string file = Path.Combine(assets, ProductSample.FileOf(p));
            Assert.True(File.Exists(file), file);
            Assert.Equal(p.StyleNames.Count == 0, ProductSample.For(p) is not null);
        }
        Assert.Equal(Products.All.Count(p => p.StyleNames.Count == 0), Directory.GetFiles(Path.Combine(assets, "Products")).Length);
    }

    [Fact]
    public void AGreyedSampleHasNoColourLeft()
    {
        using var colour = File.OpenRead(Path.Combine(TestPaths.RepoRoot, "src", "Pga2K25.Studio", "Assets", "Products", "greens-book.jpg"));
        using var grey = SkiaSharp.SKBitmap.Decode(ProductPictures.Greyed(colour));
        for (int y = 0; y < grey.Height; y += 7)
            for (int x = 0; x < grey.Width; x += 7)
            {
                var c = grey.GetPixel(x, y);
                Assert.True(Math.Abs(c.Red - c.Green) <= 1 && Math.Abs(c.Green - c.Blue) <= 1, $"{x},{y}: {c}");
                Assert.True(c.Green >= 100, "washed towards white");
            }
    }

    [Theory]
    [InlineData("[INFO] Drawn as DRAFT cards: 1 error(s) found.", "Drawn as DRAFT cards: 1 error found.")]
    [InlineData("Hole sheet PDF (18 Letter page(s)): C:\\out\\Cassimbo\\Cassimbo - Hole Sheets.pdf", "Hole sheet PDF (18 Letter pages): Cassimbo - Hole Sheets.pdf")]
    [InlineData("Read 3 page(s) of C:\\out\\Cassimbo", "Read 3 pages of the output folder")]
    [InlineData("    layer contact sheet", "layer contact sheet")]
    [InlineData("Hole 7: terrain and features", "Hole 7: terrain and features")]
    public void BuildWords_ReadAsWordsAndNotAsALog(string line, string plain) => Assert.Equal(plain, BuildWords.Plain(line, "C:\\out\\Cassimbo"));

    [Theory]
    [InlineData("All", " links ", "No course has “links” in its name")]
    [InlineData("In progress", "links", "No in progress course has “links” in its name")]
    [InlineData("Blank", "", "No blank courses")]
    public void Library_SaysWhatFoundNothing(string filter, string search, string words) => Assert.Equal(words, LibraryViewModel.NothingWords(filter, search));

    [Fact]
    public void Drives_RunOnEstimatesAndSaySo_ButNotWhenTheHoleCantBePlayed()
    {
        var fresh = DriveGate.For(loaded: true, holeChecked: false, unconfirmed: 83, newSave: false, par3: false);
        Assert.Equal("", fresh.Blockers);
        Assert.True(fresh.IsEstimate);
        Assert.Equal("83 assumptions haven't been confirmed yet.", fresh.Title);
        Assert.Equal(("Run drives with estimates", "Review 83 assumptions"), (fresh.RunLabel, fresh.ReviewLabel));
        Assert.Equal("Estimated: 83 assumptions not confirmed, hole not checked in the game", fresh.Badge);

        var hole = DriveGate.For(true, false, 0, false, false);
        Assert.Equal(("Run drives", "Check the hole"), (hole.RunLabel, hole.ReviewLabel));
        Assert.Contains("hole not checked", hole.Badge);
        Assert.StartsWith("1 assumption hasn't", DriveGate.For(true, true, 1, false, false).Title);

        var done = DriveGate.For(true, true, 0, false, false);
        Assert.False(done.IsEstimate);
        Assert.Equal("", done.Badge + done.Blockers + done.Title);
        Assert.NotEqual("", DriveGate.For(false, true, 0, false, false).Blockers);
        Assert.NotEqual("", DriveGate.For(true, true, 0, true, false).Blockers);
        Assert.NotEqual("", DriveGate.For(true, true, 0, false, true).Blockers);
    }

    [Fact]
    public void Simulator_NamesTeesAndSurfacesInWords()
    {
        Assert.Equal("Tee 4, 374 yds", HoleSimViewModel.TeeWords("T4", 374));
        Assert.Equal("Blue, 374 yds", HoleSimViewModel.TeeWords("Blue", 374));
        Assert.Equal("Waste area near the line", UnknownSurfaceViewModel.Words(new(Pga2K25.CourseFormat.Surfaces.Waste, "Waste", 25, 3)));
        Assert.Equal("Surface 17 near the line", UnknownSurfaceViewModel.Words(new(17, "Unknown surface", 1, 0)));
    }

    [Fact]
    public void CourseStage_IsKeptWithTheCourse_AndStartsInProgress()
    {
        Assert.Equal("", new CourseExtras().Stage);
        foreach (var label in CourseStage.Labels) Assert.Equal(label, CourseStage.Label(CourseStage.FromLabel(label)));
        var back = System.Text.Json.JsonSerializer.Deserialize<CourseExtras>(System.Text.Json.JsonSerializer.Serialize(new CourseExtras { Stage = CourseStage.FromLabel("Published") }))!;
        Assert.Equal("Published", CourseStage.Label(back.Stage));
    }

    [Fact]
    public void Gallery_HasASamplePictureForEveryStyle()
    {
        string folder = Path.Combine(TestPaths.RepoRoot, "src", "Pga2K25.Studio", "Assets", "Styles");
        var wanted = Products.All.SelectMany(p => p.StyleNames.Select(s => StyleTileViewModel.SampleName(p, s))).Order().ToList();
        Assert.Equal(wanted, Directory.GetFiles(folder).Select(f => Path.GetFileName(f)!).Order());
        Assert.Equal(Enum.GetValues<Pga2K25.HoleIllustrations.IllustrationLook>().Length, Products.IllustrationNames.Count);
    }

    [Fact]
    public void StylesToBuild_LeavesOutTheOnesThatMatchTheSave()
    {
        var (root, place, product) = IllustrationStyles();
        try
        {
            string[] ticked = ["Charcoal", "Raynor"];
            Assert.Equal(["Raynor"], Products.StylesToBuild(product, place, DateTime.Now.AddDays(-400), ticked));
            Assert.Equal(ticked, Products.StylesToBuild(product, place, DateTime.Now.AddDays(1), ticked));
            BuildRecords.Start(root, product.Name);           // stopped part way: its pages may be from two builds
            Assert.Equal(ticked, Products.StylesToBuild(product, place, DateTime.Now.AddDays(-400), ticked));
        }
        finally { DeleteWhenFree(root); }
    }

    [Fact]
    public void SaveSoon_SavesAtOnceWhenFlushed_AndOnlyWhenSomethingChanged()
    {
        int saves = 0;
        var soon = new SaveSoon(() => saves++);
        soon.Flush();
        Assert.Equal(0, saves);
        soon.Touch(); soon.Touch(); soon.Flush(); soon.Flush();
        Assert.Equal(1, saves);
    }

    [Fact]
    public void Panel_OpensTheHole_AToolJumpsToTheTop_AndTheHoleReturnsWhenItStops()
    {
        bool hole = false, routing = false, planting = false;
        bool Shows(string k) => k switch { "hole" => hole, "routing" => routing, "planting" => planting, _ => true };
        var panel = new Pga2K25.Studio.ViewModels.PanelStack(["hole", "sketches", "notes", "map"], Shows);

        // No hole yet: the next card shows; once a hole is picked it takes over, since nothing was chosen by hand.
        panel.Settle();
        Assert.Equal("sketches", panel.Open);
        hole = true; panel.Settle();
        Assert.Equal("hole", panel.Open);

        // A tool switched on goes to the top, open; a second one goes above it.
        routing = true; panel.Work("routing");
        Assert.Equal(["routing", "hole", "sketches", "notes", "map"], panel.Order);
        Assert.Equal("routing", panel.Open);
        planting = true; panel.Work("planting");
        Assert.Equal(["planting", "routing", "hole", "sketches", "notes", "map"], panel.Order);

        // Switched off, in turn: the next one up opens, then the hole.
        planting = false; panel.Stop("planting");
        Assert.Equal("routing", panel.Open);
        routing = false; panel.Stop("routing");
        Assert.Equal("hole", panel.Open);
        Assert.Equal(["hole", "sketches", "notes", "map"], panel.Order);

        // A card clicked opens where it is and stays open; clicked again, everything folds.
        panel.Toggle("notes");
        Assert.Equal("notes", panel.Open);
        panel.Settle();
        Assert.Equal("notes", panel.Open);
        panel.Toggle("notes");
        panel.Settle();
        Assert.Null(panel.Open);
    }

    [Fact]
    public void CourseSettings_FoldedSectionsSayWhatIsSet()
    {
        Assert.Equal("No place set", Pga2K25.Studio.ViewModels.WorkspaceViewModel.PlaceSummary(["", " ", ""], null, false));
        Assert.Equal("Olkhon Island, Lake Baikal · generated region · wind rose",
            Pga2K25.Studio.ViewModels.WorkspaceViewModel.PlaceSummary([" Olkhon Island", "Lake Baikal", ""], "generated region", true));
        Assert.Equal("Tee names not set", Pga2K25.Studio.ViewModels.WorkspaceViewModel.HolesSummary("", 0));
        Assert.Equal("Tees: Red, White · 1 hole named", Pga2K25.Studio.ViewModels.WorkspaceViewModel.HolesSummary("Red, White ", 1));
        Assert.Equal("No logo", Pga2K25.Studio.ViewModels.WorkspaceViewModel.LogoSummary(0, 9));
        Assert.Equal("3 of 9 versions", Pga2K25.Studio.ViewModels.WorkspaceViewModel.LogoSummary(3, 9));
    }

    [Fact]
    public void ScorecardMap_CountsAsBuiltWithoutTheVintageStyle()
    {
        string root = Path.Combine(Path.GetTempPath(), $"studio-scorecard-{Guid.NewGuid():N}");
        var settings = new StudioSettings { OutputRoot = root };
        var map = Products.All.Single(p => p.Name == "Scorecard map");
        Assert.Null(Products.BuiltFile(map, settings, "Test Course"));
        string dir = Products.OutputDir(settings, "Test Course");
        Directory.CreateDirectory(dir);
        string routing = Path.Combine(dir, "Test Course - Scorecard Map (Routing Plan).png");
        File.WriteAllBytes(routing, [0]);
        Assert.Equal(routing, Products.BuiltFile(map, settings, "Test Course"));
        Directory.Delete(root, recursive: true);
    }

    [Fact]
    public void ScorecardMap_ShowsEveryStyleItBuilds()
    {
        // Night, Gallery Print and Course Record were built but missing from the Scorecard map page.
        var map = Products.All.Single(p => p.Name == "Scorecard map");
        foreach (var kind in Enum.GetValues<MapThemeKind>())
        {
            string name = MapTheme.For(kind).Name;
            Assert.Contains($"{{0}} - Scorecard Map ({name}).png", map.Pages);
            Assert.Contains($"{{0}} - Scorecard Map ({name}).pdf", map.Pdfs);
        }

        string root = Path.Combine(Path.GetTempPath(), $"studio-scorecard-{Guid.NewGuid():N}");
        var settings = new StudioSettings { OutputRoot = root };
        string dir = Products.OutputDir(settings, "Test Course");
        Directory.CreateDirectory(dir);
        foreach (var name in new[] { "Thompson", "Night", "Gallery Print", "Course Record" })
            File.WriteAllBytes(Path.Combine(dir, $"Test Course - Scorecard Map ({name}).png"), [0]);
        Assert.Equal(4, Products.PagesOf(map, settings, "Test Course").Count);
        Directory.Delete(root, recursive: true);
    }

    /// <summary>
    /// Deletes a test's products folder once nothing has its files open. The product viewer decodes thumbnails and
    /// pages on a background thread, which on a busy machine can still be reading when the test ends, and Windows
    /// refuses to delete an open file; so try for up to five seconds rather than fail the test in its clean-up.
    /// </summary>
    static void DeleteWhenFree(string root)
    {
        for (int i = 0; ; i++)
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); return; }
            catch (Exception e) when ((e is IOException or UnauthorizedAccessException) && i < 50) { Thread.Sleep(100); }
        }
    }

    /// <summary>A products folder with three hole illustration styles built at different times (Watercolour oldest, Charcoal newest, Engraved without its PDF).</summary>
    static (string Root, ProductPlace Place, ProductDefinition Product) IllustrationStyles()
    {
        string root = Path.Combine(Path.GetTempPath(), $"studio-styles-{Guid.NewGuid():N}");
        var place = new ProductPlace(root, "Test Course");
        var now = DateTime.Now;
        void Style(string suffix, string pageSuffix, bool pdf, double hoursAgo)
        {
            string folder = Path.Combine(root, $"Test Course - Hole Illustrations{suffix}");
            Directory.CreateDirectory(folder);
            var files = new[] { 1, 2 }.Select(h => Path.Combine(folder, $"Hole_{h:00}{pageSuffix}.png")).ToList();
            if (pdf) files.Add(Path.Combine(root, $"Test Course - Hole Illustrations{suffix}.pdf"));
            foreach (var f in files) { File.WriteAllBytes(f, [0]); File.SetLastWriteTime(f, now.AddHours(-hoursAgo)); }
        }
        Style("", "", true, 2);
        Style(" (Charcoal)", " (Charcoal)", true, 0);
        Style(" (Engraved)", " (Engraved)", false, 1);
        return (root, place, Products.All.Single(p => p.Name == "Hole illustrations"));
    }

    [Fact]
    public void ProductStyles_AreNewestFirst_EachWithItsOwnPdf()
    {
        var (root, place, product) = IllustrationStyles();
        try
        {
            var styles = Products.StylesOf(product, place);
            Assert.Equal(["Charcoal", "Engraved", "Watercolour"], styles.Select(s => s.Name));
            Assert.EndsWith("Test Course - Hole Illustrations (Charcoal).pdf", styles[0].Pdf);
            Assert.Null(styles[1].Pdf);
            Assert.EndsWith("Test Course - Hole Illustrations.pdf", styles[2].Pdf);
            Assert.All(styles, s => Assert.Equal(["Hole 1", "Hole 2"], s.Pages.Select(p => p.Title)));
            // Every product with styles names one per page pattern and PDF; the rest have none.
            Assert.All(Products.All, p => Assert.True(p.StyleNames.Count == 0 || (p.StyleNames.Count == p.Pages.Count && p.Pages.Count == p.Pdfs.Count), p.Name));
            Assert.Empty(Products.StylesOf(Products.All.Single(p => p.Name == "Greens book"), place));
        }
        finally { DeleteWhenFree(root); }
    }

    [Fact]
    public void ProductViewer_OpensOnTheGallery_AndKeepsTheHoleWhenSwitchingStyle()
    {
        var (root, place, product) = IllustrationStyles();
        try
        {
            var vm = new Pga2K25.Studio.ViewModels.ProductViewerViewModel(product, place, () => Task.CompletedTask);
            Assert.True(vm.ShowGallery);
            Assert.False(vm.HasPdf);
            Assert.Equal(["Charcoal", "Engraved", "Watercolour"], vm.Groups.Select(g => g.Name));
            Assert.Equal([true, false, false], vm.Groups.Select(g => g.IsNewest));
            Assert.Equal(product.StyleNames, vm.Tiles.Select(t => t.Name));   // every style, built or not
            Assert.Equal(3, vm.Tiles.Count(t => t.IsBuilt));
            Assert.StartsWith("Built", vm.Tiles.Single(t => t.Name == "Charcoal").NoteText);

            vm.Groups[0].OpenCommand.Execute(null);
            Assert.False(vm.ShowGallery);
            Assert.Equal(["Hole 1", "Hole 2"], vm.Pages.Select(p => p.Title));
            Assert.Equal(["1", "2"], vm.Pages.Select(p => p.Number));
            Assert.Equal("Open Charcoal PDF", vm.OpenPdfLabel);
            Assert.True(vm.HasPdf);
            Assert.False(vm.HasPrevGroup);
            Assert.Equal("Engraved ›", vm.NextGroupLabel);

            vm.Pages[1].PickCommand.Execute(null);
            Assert.Equal("Hole 2", vm.SelectedPage?.Title);
            Assert.True(vm.Pages[1].IsCurrent);
            Assert.Equal(["Engraved", "Watercolour"], vm.OtherStyles.Select(o => o.Name));

            vm.OtherStyles[0].OpenCommand.Execute(null);       // Engraved, still on hole 2
            Assert.Equal("Engraved", vm.OpenGroup?.Name);
            Assert.Equal("Hole 2", vm.SelectedPage?.Title);
            Assert.False(vm.HasPdf);                            // Engraved's PDF isn't there
            vm.StepBackCommand.Execute(null);
            Assert.Equal("Hole 1", vm.SelectedPage?.Title);

            vm.ShowAllStylesCommand.Execute(null);
            Assert.True(vm.ShowGallery);
            Assert.Empty(vm.Pages);
        }
        finally { DeleteWhenFree(root); }
    }

    [Fact]
    public void MergedScorecardStyles_ShareATile_AndKeepTheirOwnTicksAndFiles()
    {
        string root = Path.Combine(Path.GetTempPath(), $"studio-merged-{Guid.NewGuid():N}");
        var place = new ProductPlace(root, "Test Course");
        Directory.CreateDirectory(root);
        var product = Products.All.Single(p => p.Name == "Scorecard map");
        // Every style is on just one tile, and the five merged ones are on two.
        Assert.Equal(product.StyleNames.Order(), product.StyleTiles.SelectMany(t => t.Versions.Select(v => v.Style)).Order());
        Assert.Equal(product.StyleNames.Count - 3, product.StyleTiles.Count);
        // Maps built and ticks saved by an earlier Studio.
        foreach (var f in new[] { "Modern Illustrated", "Night" }) File.WriteAllBytes(Path.Combine(root, $"Test Course - Scorecard Map ({f}).png"), [0]);
        var extras = System.Text.Json.JsonSerializer.Deserialize<CourseExtras>("""{ "ScorecardThemes": ["Illustrated", "Night"] }""")!;
        try
        {
            var kinds = Enum.GetValues<Pga2K25.Maps.MapThemeKind>();
            var choices = kinds.Select(k => new Pga2K25.Studio.ViewModels.StyleChoiceViewModel(Pga2K25.Maps.MapTheme.For(k).Name, extras.ScorecardThemeKinds().Contains(k),
                on => { extras.SetScorecardTheme(k, on); return true; })).ToList();
            var vm = new Pga2K25.Studio.ViewModels.ProductViewerViewModel(product, place, () => Task.CompletedTask, choices);
            var vintage = vm.Tiles.Single(t => t.Name == "Vintage");
            var modern = vm.Tiles.Single(t => t.Name == "Modern");
            Assert.DoesNotContain(vm.Tiles, t => t.Name is "Illustrated" or "Night" or "Modern Illustrated");
            Assert.Equal(["Plain", "With land", "Night"], modern.Versions.Select(v => v.Label));
            Assert.True(vintage.IsTicked && modern.IsTicked);
            Assert.Equal("With land", vintage.Shown.Label);
            Assert.Equal("Night", modern.Shown.Label);          // ticked and built
            Assert.Equal("With land ticked, not built", vintage.NoteText);

            modern.Versions[0].Choice!.IsChecked = true;        // the picture follows the last choice
            Assert.Equal("Plain", modern.Shown.Label);
            Assert.False(modern.ShowsOwn);
            Assert.Equal(["Modern", "Illustrated", "Night"], extras.ScorecardThemes);
            Assert.Equal("3 ticked", vm.TickedText);

            modern.IsTicked = false;                            // unticking the style clears its versions
            Assert.Equal(["Illustrated"], extras.ScorecardThemes);
            vintage.Versions[1].Choice!.IsChecked = false;
            Assert.False(vintage.IsTicked);
            vintage.IsTicked = true;                            // ticking it takes the version in the picture
            Assert.Equal(["Illustrated"], extras.ScorecardThemes);

            modern.OpenCommand.Execute(null);                   // a built version opens, with the other one beside it
            Assert.Equal("Modern", vm.OpenGroup?.TileName);
            Assert.True(vm.ShowVersions);
            Assert.Equal(["With land", "Night"], vm.Versions.Select(v => v.Label));
            vm.Versions.Single(v => !v.IsCurrent).OpenCommand.Execute(null);
            Assert.True(vm.ShowVersions);
            Assert.Single(vm.Versions, v => v.IsCurrent);
            vm.ShowAllStylesCommand.Execute(null);
            Assert.False(vm.ShowVersions);
        }
        finally { DeleteWhenFree(root); }
    }

    [Fact]
    public void ProductViewer_WithOneStyleBuilt_StillShowsTheRest_AndOneLookProductsKeepTheirPages()
    {
        string root = Path.Combine(Path.GetTempPath(), $"studio-onestyle-{Guid.NewGuid():N}");
        var place = new ProductPlace(root, "Test Course");
        Directory.CreateDirectory(Path.Combine(root, "Test Course - Green Studies"));
        foreach (var f in new[] { "Test Course - Scorecard Map (Night).png", "Test Course - Greens Book.png", "Test Course - Green Studies/Hole_01.png" })
            File.WriteAllBytes(Path.Combine(root, f), [0]);
        try
        {
            var map = new Pga2K25.Studio.ViewModels.ProductViewerViewModel(Products.All.Single(p => p.Name == "Scorecard map"), place, () => Task.CompletedTask);
            Assert.True(map.ShowGallery);
            map.Tiles.Single(t => t.IsBuilt).OpenCommand.Execute(null);
            Assert.Equal("Scorecard map · Modern, night", map.Heading);
            Assert.False(map.ShowNumbers);                      // one page: no page buttons

            var greens = new Pga2K25.Studio.ViewModels.ProductViewerViewModel(Products.All.Single(p => p.Name == "Greens book"), place, () => Task.CompletedTask);
            Assert.False(greens.IsGrouped);
            Assert.False(greens.ShowGallery);
            Assert.Equal(["Greens Book", "Hole 1"], greens.Pages.Select(p => p.Title));
            Assert.Equal("Greens Book", greens.Heading);
        }
        finally { DeleteWhenFree(root); }
    }

    [Fact]
    public void TerrainSettings_MapOntoTheTerrainMapOptions()
    {
        var t = new TerrainSettings
        {
            Area = TerrainSettings.Buildable, MarginMetres = 90, IntervalFeet = 5, IndexEvery = 4, GridYards = 50,
            Shading = "Slope", ShowSurfaces = false, ShowGrid = true, ShowHilltops = false, ShowWater = false, PrintPixelsPerMetre = 3,
        };
        var o = t.ToOptions("CREDIT");
        Assert.Equal(Pga2K25.TerrainMap.MapExtent.Buildable, o.Extent);
        Assert.Equal(90, o.MarginMetres);
        Assert.Equal(5, o.ContourIntervalFeet);
        Assert.Equal(4, o.IndexEvery);
        Assert.Equal(50, o.GridYards);
        Assert.Equal(Pga2K25.TerrainMap.ReliefShading.Slope, o.Shading);
        Assert.False(o.ShowFeatures);
        Assert.False(o.ShowSummits);
        Assert.False(o.ShowWater);
        Assert.Equal(3, o.PixelsPerMetre);
        Assert.Equal("CREDIT", o.Credit);
        Assert.Equal(2, t.ToOptions("", pixelsPerMetre: 2).PixelsPerMetre);   // the live view's resolution
        t.ShowGrid = false;
        Assert.Equal(0, t.ToOptions("").GridYards);                              // grid off draws no grid
        Assert.False(t.ToOptions("").ShowWaterFootprints);                       // plane outlines are off by default
        t.ShowWaterFootprints = true;
        Assert.True(t.ToOptions("").ShowWaterFootprints);
        Assert.Equal(new TerrainSettings().SurveyKey, new TerrainSettings { ShowWaterFootprints = true }.SurveyKey);   // a redraw, not a resurvey

        // Defaults match the command line's.
        var d = new TerrainSettings().ToOptions("");
        var cli = new Pga2K25.TerrainMap.TerrainMapOptions();
        Assert.Equal((cli.Extent, cli.MarginMetres, cli.ContourIntervalFeet, cli.IndexEvery, cli.GridYards, cli.Shading, cli.PixelsPerMetre),
                     (d.Extent, d.MarginMetres, d.ContourIntervalFeet, d.IndexEvery, d.GridYards, d.Shading, d.PixelsPerMetre));
    }

    [Fact]
    public void BunkerMerge_IsPerCourse_AndOlderSettingsKeepTen()
    {
        var s = new StudioSettings();
        s.ExtrasFor("sangoma.course").BunkerMergeMetres = 4;
        var back = System.Text.Json.JsonSerializer.Deserialize<StudioSettings>(System.Text.Json.JsonSerializer.Serialize(s))!;
        Assert.Equal(4, back.ExtrasFor("sangoma.course").BunkerMergeMetres);
        Assert.Equal(10, back.ExtrasFor("cassimbo.course").BunkerMergeMetres);

        // A settings file from 2.3.0 has no BunkerMergeMetres: the scorecard maps merge at 10 m as before.
        var old = System.Text.Json.JsonSerializer.Deserialize<StudioSettings>("""{ "Courses": { "a.course": { "Terrain": {} } } }""")!;
        Assert.Equal(10, old.ExtrasFor("a.course").BunkerMergeMetres);
        Assert.Equal(CourseExtras.DefaultBunkerMerge, new ScorecardMapOptions().BunkerMergeMetres);
    }

    [Fact]
    public void TerrainSettings_SurviveASaveThroughJson()
    {
        var s = new StudioSettings();
        s.ExtrasFor("a.course").Terrain.Area = TerrainSettings.WholePlot;
        s.ExtrasFor("a.course").Terrain.IntervalFeet = 10;
        var back = System.Text.Json.JsonSerializer.Deserialize<StudioSettings>(System.Text.Json.JsonSerializer.Serialize(s))!;
        Assert.Equal(TerrainSettings.WholePlot, back.ExtrasFor("a.course").Terrain.Area);
        Assert.Equal(10, back.ExtrasFor("a.course").Terrain.IntervalFeet);
        Assert.Null(back.ExtrasFor("b.course").Terrain.IntervalFeet);
    }

    [Fact]
    public void Settings_RecentKeepsTheNewestSix()
    {
        var s = new StudioSettings();
        for (int i = 0; i < 8; i++) s.Touch($"c{i}.course");
        s.Touch("c3.course");
        Assert.Equal(StudioSettings.MaxRecent, s.Recent.Count);
        Assert.Equal("c3.course", s.Recent[0]);
        Assert.Equal("c7.course", s.Recent[1]);
    }

    [Fact]
    public void ShellOpen_ReportsAMissingFileInsteadOfThrowing()
    {
        string missing = Path.Combine(Path.GetTempPath(), $"no-such-{Guid.NewGuid():N}.pdf");
        Assert.Contains("isn't there any more", ShellOpen.Open(missing));
    }
}
