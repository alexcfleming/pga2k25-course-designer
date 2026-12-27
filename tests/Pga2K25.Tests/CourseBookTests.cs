using System.Text.Json;
using Pga2K25.CourseCard;
using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using Pga2K25.Readiness;
using Severity = Pga2K25.Readiness.Severity;
using Pga2K25.YardageBook;

namespace Pga2K25.Tests;

/// <summary>5.6: tee-relative hole notes, hole facts, the course book and its two readiness checks.</summary>
[Trait("Area", "Products")]
public class CourseBookTests
{
    static readonly string CassimboPath = Path.Combine(TestPaths.SamplesDir, "cassimbo.course");
    static readonly Lazy<CourseModel> Course = new(() => CourseFile.Load(CassimboPath).ReadModel());
    static readonly Lazy<CourseLayers> Layers = new(() => CourseLayers.From(Course.Value));

    static HoleAnalysis Analyze(int number) =>
        HoleAnalysis.Analyze(Course.Value, Layers.Value, Course.Value.Holes.Single(h => h.Number == number), new YardageOptions(),
            YardagePageRenderer.MapRect.Width / YardagePageRenderer.MapRect.Height);

    // ───────── Tee-relative notes ─────────

    [Fact]
    public void Notes_ReadFromEachTee_RoundedToFive()
    {
        const string notes = "The bunker on the right is {t:255} to carry. The green is two-tiered.";
        Assert.Equal("The bunker on the right is 255 to carry. The green is two-tiered.", TeeNotes.Render(notes, 0).Text);
        Assert.Equal("The bunker on the right is 220 to carry. The green is two-tiered.", TeeNotes.Render(notes, 33).Text);   // 222 → 220
        Assert.Empty(TeeNotes.Render(notes, 33).Dropped);
    }

    [Fact]
    public void Notes_DropASentenceWhoseDistanceFallsUnder10YardsFromTheTee_AndListIt()
    {
        const string notes = "A creek crosses at {t:60}. Drive between the bunkers at {t:250} and {t:270}.";
        var r = TeeNotes.Render(notes, 55);   // the creek is 5 yds from this tee
        Assert.Equal("Drive between the bunkers at 195 and 215.", r.Text);
        Assert.Equal(["A creek crosses at {t:60}."], r.Dropped);
        // Behind the tee drops too.
        Assert.Equal(["A creek crosses at {t:60}."], TeeNotes.Render(notes, 80).Dropped);
    }

    [Fact]
    public void Notes_FromATokenBehindTheTee_ReadsFromTheTee()
    {
        const string notes = "Heather runs from {t:40} to {t:180} on the left.";
        Assert.Equal("Heather runs from 40 to 180 on the left.", TeeNotes.Render(notes, 0).Text);
        var r = TeeNotes.Render(notes, 60);
        Assert.Equal("Heather runs from the tee to 120 on the left.", r.Text);
        Assert.Empty(r.Dropped);
    }

    [Fact]
    public void Notes_KeepDecimalsAndParagraphs_AndListUnreadableTokens()
    {
        const string notes = "The green falls 2.5 ft to the front. Pin {t:x} is tough.\nSecond paragraph at {t:300}.";
        var r = TeeNotes.Render(notes, 0);
        Assert.Equal("The green falls 2.5 ft to the front. Pin {t:x} is tough.\nSecond paragraph at 300.", r.Text);
        Assert.Equal(["{t:x}"], r.Unreadable);
        Assert.Equal("", TeeNotes.Render("  ", 0).Text);
    }

    [Theory]
    [InlineData(222, 220)]
    [InlineData(223, 225)]
    [InlineData(7, 5)]
    [InlineData(-3, -5)]
    public void Round5_GoesToTheNearestFive(double yards, int rounded) => Assert.Equal(rounded, TeeNotes.Round5(yards));

    // ───────── The hole frame along a bending line ─────────

    [Fact]
    public void RouteFrame_RightIsRight_AndRoundTrips()
    {
        // Facing north (−Z), east (−X) is the player's right.
        var frame = new RouteFrame([new Vec2(0, 0), new Vec2(0, -100)]);
        var (lat, along) = frame.ToFrame(new Vec2(-10, -50));
        Assert.Equal(10 / 0.9144, lat, 3);
        Assert.Equal(50 / 0.9144, along, 3);

        // A dogleg: back to the world and into the frame again.
        var dogleg = new RouteFrame([new Vec2(0, 0), new Vec2(0, -200), new Vec2(-150, -300)]);
        foreach (var (l, a) in new[] { (-12.0, 60.0), (20.0, 230.0), (5.0, 300.0) })
        {
            var back = dogleg.ToFrame(dogleg.ToWorld(l, a));
            Assert.Equal(l, back.Lat, 3);
            Assert.Equal(a, back.Along, 3);
        }
    }

    [Fact]
    public void Phrase_SaysLevelUnder4Feet()
    {
        Assert.Equal("level", HoleFacts.Phrase(3.9));
        Assert.Equal("climbs 20 feet", HoleFacts.Phrase(20.3));
        Assert.Equal("falls 14 feet", HoleFacts.Phrase(-14));
    }

    // ───────── Hole facts ─────────

    /// <summary>Its own class so it runs beside the rest of the class (see docs/testing.md).</summary>
    [Trait("Area", "Products")]
    public class Hole3Facts
    {
        [Trait("Speed", "Slow")]
        [Fact]
        public void Facts_ForCassimboHole3_AreMeasuredAndConsistent()
        {
            var a = Analyze(3);
            var f = HoleFacts.From(a, "Test");
            Assert.Equal(a.LengthYards, f.Yards);

            // Tees: forward tees sit ahead of the back tee, which is at 0; climbs match the yardage book's tee heights.
            Assert.Equal(0, f.Tees[^1].OffsetYards);
            Assert.True(f.Tees.Zip(f.Tees.Skip(1)).All(p => p.First.OffsetYards >= p.Second.OffsetYards), "offsets shrink toward the back tee");
            for (int i = 0; i < f.Tees.Count; i++) Assert.Equal(-a.TeeSets[i].ElevationFt, f.Tees[i].ClimbFeet, 1);

            // Profile every 2 yds from the back tee, starting at 0 ft.
            Assert.Equal(0, f.Profile[0].Yards);
            Assert.Equal(0, f.Profile[0].Feet, 1);
            Assert.All(f.Profile.Zip(f.Profile.Skip(1)), p => Assert.Equal(HoleFacts.ProfileStepYards, p.Second.Yards - p.First.Yards));
            Assert.Equal(f.Profile.Min(p => p.Feet), f.Low!.Feet);
            Assert.Equal(f.Profile.Max(p => p.Feet), f.High!.Feet);

            // Fairway: starts somewhere, widths only at the stations, the narrowest no wider than the widest.
            Assert.NotNull(f.FairwayStartYards);
            Assert.All(f.Widths, w => Assert.Contains(w.Yards, HoleFacts.WidthStations));
            Assert.All(f.Widths, w => Assert.True(w.LeftEdge < w.RightEdge));
            Assert.True(f.Narrowest!.Width <= f.Widest!.Width);

            // Hazards: in order along the line, each with a side that matches whether it crosses.
            Assert.NotEmpty(f.Hazards);
            Assert.All(f.Hazards, h => Assert.True(h.StartYards <= h.EndYards));
            Assert.All(f.Hazards, h => Assert.Equal(h.CrossesLine, h.Side == "crossing"));
            Assert.All(f.Hazards, h => Assert.True(h.NearestYards <= HoleFacts.HazardReachYards));
            Assert.Equal(f.Hazards.OrderBy(h => h.StartYards).ToList(), f.Hazards);

            Assert.NotNull(f.Green);
            Assert.Equal(a.GreenDepthYards, f.Green!.DepthYards);
            Assert.True(f.Green.WidthYards > 5);
            Assert.Equal(f.Green.Bunkers, f.Green.BunkerSides.Count);
        }
    }

    // ───────── The course book ─────────

    /// <summary>Its own class so it runs beside the rest of the class (see docs/testing.md).</summary>
    [Trait("Area", "Products")]
    public class WholeBook
    {
        [Trait("Speed", "Slow")]
        [Fact]
        public void CourseBook_WritesTheBookAndFacts_WithNotesForTheTeeAndDroppedSentencesListed()
        {
            string dir = Path.Combine(Path.GetTempPath(), "coursebook-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var holes = new CourseHoles { TeeNames = ["Red", "White", "Blue", "Black"] };
                var e = holes.Entry(3);
                e.Name = "Long Walk";
                e.Notes = "A ditch crosses at {t:20}. Lay up short of {t:400}.";
                CourseHolesFile.Save(dir, holes);

                var result = CourseBookBuilder.Build(CassimboPath, dir, new CourseBookOptions { Credit = "A. Designer" });
                string md = File.ReadAllText(result.MarkdownPath);
                Assert.StartsWith("# ", md);
                Assert.Contains("Designed by A. Designer", md);
                Assert.Contains("## Scorecard", md);
                Assert.Contains("| Black |", md);
                Assert.Contains("### 3 · Long Walk", md);
                Assert.Contains("**Notes (Black tee):** A ditch crosses at 20. Lay up short of 400.", md);
                Assert.Contains("## Data-quality notes", md);
                // The ditch is behind every forward tee on hole 3 (499 to 537 yds), so it is left out there and listed.
                Assert.Contains(result.Quality, q => q.StartsWith("Hole 3 notes, Red tee: left out \"A ditch crosses at {t:20}.\""));
                Assert.Contains("**Strategy:** not analysed on this save.", md);

                // 7.0: Studio's "Notes for" pick reaches the book: the White tee (index 1) writes them out from there.
                string white = File.ReadAllText(CourseBookBuilder.Build(CassimboPath, dir, new CourseBookOptions { NotesTee = 1 }).MarkdownPath);
                Assert.Contains("Notes are written out for the White tee.", white);
                Assert.Contains("**Notes (White tee):** Lay up short of", white);

                using var json = JsonDocument.Parse(File.ReadAllText(result.JsonPath));
                Assert.Equal(Course.Value.Holes.Count, json.RootElement.GetProperty("holes").GetArrayLength());
                Assert.Equal("Long Walk", json.RootElement.GetProperty("holes")[2].GetProperty("name").GetString());
            }
            finally { Directory.Delete(dir, true); }
        }
    }

    // ───────── The tee the notes are for (7.0) ─────────

    [Fact]
    public void TeeChoices_AreTheBooksTeeNames_ShortestFirst()
    {
        Assert.Equal(["Red", "White", "Blue", "Black"],
            CourseBookBuilder.TeeChoices(Course.Value, new CourseHoles { TeeNames = ["Red", "White", "Blue", "Black"] }));
        Assert.Equal(["Red", "Green", "White", "Blue"], CourseBookBuilder.TeeChoices(Course.Value, new CourseHoles()));
    }

    [Fact]
    public void TeeChoice_StartsOnTheBackTee_AndSavesItAsNull()
    {
        int? saved = -1;
        var pick = new Pga2K25.Studio.ViewModels.TeeChoiceViewModel("Notes for", ["Red", "White", "Blue", "Black"], null, i => saved = i);
        Assert.Equal("Black", pick.Selected);
        pick.Selected = "White";
        Assert.Equal(1, saved);
        pick.Selected = "Black";
        Assert.Null(saved);                    // the back tee follows a tee set added later
        // A saved index past the tee sets (one was taken away) falls back to the back tee.
        Assert.Equal("Black", new Pga2K25.Studio.ViewModels.TeeChoiceViewModel("Notes for", ["Red", "White", "Blue", "Black"], 7, _ => { }).Selected);
    }

    // ───────── Readiness ─────────

    [Trait("Speed", "Slow")]
    [Trait("Area", "Readiness")]
    [Fact]
    public void Readiness_FlagsParOverlapsAndHazardsBehindATee_WithoutFailing()
    {
        var r = ReadinessTests.Report.Value;
        foreach (string id in new[] { "par-overlap", "hazard-behind-tee" })
        {
            var c = r.Check(id);
            Assert.NotNull(c);
            Assert.True(c!.Passed, id);
            Assert.Contains(c.Severity, new[] { Severity.Pass, Severity.Info });
            Assert.Equal(c.Severity == Severity.Info, c.Holes.Count > 0);
        }
    }

    // ───────── Studio ─────────

    [Fact]
    public void Studio_ShowsTheCourseBookAsText_WithAnOpenButtonNamedForIt()
    {
        string root = Path.Combine(Path.GetTempPath(), $"studio-coursebook-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var product = Pga2K25.Studio.Services.Products.All.Single(p => p.Name == "Course book");
            Assert.Equal("course book", product.DocumentLabel);
            var place = new Pga2K25.Studio.Services.ProductPlace(root, "Test Course");

            var empty = new Pga2K25.Studio.ViewModels.ProductViewerViewModel(product, place, () => Task.CompletedTask);
            Assert.True(empty.NotBuilt);
            Assert.False(empty.HasDocument);

            File.WriteAllText(Path.Combine(root, "Test Course - Course Book.md"), "# Test Course\n");
            var vm = new Pga2K25.Studio.ViewModels.ProductViewerViewModel(product, place, () => Task.CompletedTask);
            Assert.True(vm.Built);
            Assert.True(vm.HasDocument);
            Assert.False(vm.ShowPage);
            Assert.Equal("# Test Course\n", vm.DocumentText);
            Assert.Equal("Open course book", vm.OpenPdfLabel);
            Assert.Equal("Course book", vm.Heading);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void HolesCard_KeepsTheNotes()
    {
        var row = new Pga2K25.Studio.ViewModels.HoleEntryViewModel(4, new HoleEntry { Hole = 4, Notes = "Carry {t:230}." }, () => { });
        Assert.Equal("Carry {t:230}.", row.Notes);
        row.Notes = "  Lay up at {t:250}.  ";
        var entry = new HoleEntry { Hole = 4 };
        row.WriteTo(entry);
        Assert.Equal("Lay up at {t:250}.", entry.Notes);
    }
}
