using Pga2K25.CourseCard;
using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.Maps;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>The pocket yardage book: a folded 4.25 × 6.87 in booklet, each hole's map facing its green.</summary>
[Trait("Area", "Products")]
public class PocketBookTests
{
    static readonly string CassimboPath = Path.Combine(TestPaths.SamplesDir, "cassimbo.course");

    static HoleAnalysis Pocket(int hole)
    {
        var course = Samples.Cassimbo;
        var o = PocketBook.MapOptions(new YardageOptions());
        return HoleAnalysis.Analyze(course, CourseLayers.From(course), course.Holes.Single(h => h.Number == hole), o, PocketBook.MapAspect, Samples.Water("cassimbo.course", false, o.Terrain));
    }

    [Theory]
    [InlineData(18, 40)]
    [InlineData(9, 24)]    // 22 pages, with two of notes so the sheets fold
    [InlineData(12, 28)]
    [InlineData(1, 8)]
    public void The_pages_always_fold_and_each_holes_map_faces_its_green(int holes, int count)
    {
        var pages = PocketBook.Pages(holes);
        Assert.Equal(count, pages.Count);
        Assert.Equal(PocketPageKind.Cover, pages[0].Kind);
        Assert.Equal(PocketPageKind.Back, pages[^1].Kind);
        Assert.Single(pages, p => p.Kind == PocketPageKind.Scorecard);
        Assert.Single(pages, p => p.Kind == PocketPageKind.Key);
        for (int i = 0; i < holes; i++)
        {
            int at = pages.ToList().FindIndex(p => p.Kind == PocketPageKind.Map && p.Hole == i);
            Assert.Equal(1, at % 2);   // page 2, 4, 6…: a left-hand page
            Assert.Equal(new PocketPage(PocketPageKind.Green, i), pages[at + 1]);
        }
    }

    [Fact]
    public void Folded_and_nested_the_printed_sheets_read_in_order()
    {
        foreach (int pages in new[] { 8, 24, 40 })
        {
            var sides = PocketBook.PrintSides(pages);
            Assert.Equal(pages / 2, sides.Count);
            // Fold the stack as printed (first sheet outermost) and turn the pages.
            var read = new int[pages + 1];
            for (int s = 0; s < pages / 4; s++)
            {
                var front = sides[2 * s]; var back = sides[2 * s + 1];
                read[1 + 2 * s] = front.Right; read[2 + 2 * s] = back.Left;             // the sheet's first leaf
                read[pages - 1 - 2 * s] = back.Right; read[pages - 2 * s] = front.Left;   // its last leaf
            }
            Assert.Equal(Enumerable.Range(1, pages), read.Skip(1));
        }
    }

    [Fact]
    public void Plays_like_adds_a_yard_for_every_three_feet_of_climb()
    {
        Assert.Equal(ShotVariety.YardsPerFootOfRise, PocketBook.YardsPerFootOfRise);
        Assert.Equal(215, new PocketShot("from", 200, 45).PlaysLike);
        Assert.Equal(140, new PocketShot("from", 150, -30).PlaysLike);
        Assert.Equal("45 ft up", new PocketShot("from", 200, 45).Climb);
        Assert.Equal("30 ft down", new PocketShot("from", 150, -30).Climb);
        Assert.Equal("level", new PocketShot("from", 100, 0.3).Climb);
    }

    [Fact]
    public void A_par_3_reads_from_its_tees_and_longer_holes_from_200_150_and_100()
    {
        var course = Samples.Cassimbo;
        var three = Pocket(course.Holes.First(h => h.Par == 3).Number);
        Assert.Equal(three.TeeSets.Select(t => (t.Name, t.Yards)), PocketBook.Shots(three).Select(s => (s.From, s.Yards)));
        Assert.Equal(-three.TeeSets[0].ElevationFt, PocketBook.Shots(three)[0].Feet, 6);
        var four = Pocket(course.Holes.First(h => h.Par == 4).Number);
        Assert.Equal([200, 150, 100], PocketBook.Shots(four).Select(s => s.Yards));
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void On_the_small_map_no_number_sits_on_another()
    {
        using var r = new YardagePageRenderer(PocketBook.MapOptions(new YardageOptions()));
        int hazards = 0, widths = 0;
        foreach (int n in new[] { 1, 3, 4, 7, 9, 12, 15, 18 })
        {
            var a = Pocket(n);
            var labels = r.LayCompactLabels(MapProjection.Fit(a.Window, PocketBook.MapRect, a.RotationDegrees, padding: 1.0), a, PocketBook.MapRect);
            for (int i = 0; i < labels.Count; i++)
                for (int j = 0; j < i; j++)
                    Assert.False(labels[i].Box.IntersectsWith(labels[j].Box), $"hole {n}: {labels[i].Kind} {labels[i].Index} on {labels[j].Kind} {labels[j].Index}");
            Assert.DoesNotContain(labels, l => l.Kind == CompactLabelKind.Aim && a.AimPoints[l.Index].ToGreenYards < 20);
            hazards += labels.Count(l => l.Kind == CompactLabelKind.Hazard);
            widths += labels.Count(l => l.Kind == CompactLabelKind.Width);
        }
        Assert.True(hazards >= 5 && widths >= 5, $"only {hazards} hazards and {widths} widths are left");
    }

    [Fact]
    public void The_back_tees_label_stays_on_the_map_under_a_stack_of_tees()
    {
        var a = Pocket(3);
        var sets = Enumerable.Range(0, 5).Select(i => new TeeSet($"T{i}", 400 + i, a.BackTee + a.Forward * (5.0 - i), 0)).ToList();
        var stacked = new[] { 100f, float.MaxValue }.Select(floor => YardagePageRenderer.TeeLabelPlaces(
            MapProjection.Fit(a.Window, PocketBook.MapRect, a.RotationDegrees, padding: 1.0), sets, floor)).ToList();
        Assert.Equal(100, stacked[0].Max(q => q.At.Y), 0.01);
        Assert.True(stacked[1].Max(q => q.At.Y) > PocketBook.MapRect.Bottom - 40);
        for (int i = 1; i < 5; i++) Assert.True(stacked[0][i].At.Y - stacked[0][i - 1].At.Y > 5);
    }

    [Fact]
    public void A_pins_label_moves_off_the_arrows_and_off_other_pins()
    {
        // An arrow runs through the usual place, up and to the right of the pin.
        var pin = new SKPoint(100, 100);
        var arrow = (new SKPoint(106, 92), new SKPoint(126, 92));
        var clear = GreensBookRenderer.PlacePinLabels([(pin, 24f)], [], new SKRect(0, 0, 300, 300));
        var moved = GreensBookRenderer.PlacePinLabels([(pin, 24f)], [arrow], new SKRect(0, 0, 300, 300));
        Assert.True(clear[0].Left > pin.X && clear[0].Bottom < pin.Y, "alone, a label keeps its usual place");
        Assert.False(moved[0].Contains(116, 92));
        // Two pins close together keep apart, and a label never leaves the box.
        var two = GreensBookRenderer.PlacePinLabels([(pin, 24f), (new SKPoint(108, 97), 24f)], [], new SKRect(0, 0, 300, 300));
        Assert.False(two[0].IntersectsWith(two[1]));
        var edge = GreensBookRenderer.PlacePinLabels([(new SKPoint(295, 100), 24f)], [], new SKRect(0, 0, 300, 300));
        Assert.True(edge[0].Right <= 300);
    }

    [Fact]
    public void Studio_shows_it_after_the_holes_and_offers_the_file_to_print()
    {
        string dir = Path.Combine(Path.GetTempPath(), "pga2k25-pocketvm-" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.False(new Pga2K25.Studio.Services.CourseExtras().YardagePocket, "the pocket book is off unless ticked");
            var product = Pga2K25.Studio.Services.Products.All.Single(p => p.Name == "Yardage book");
            var place = new Pga2K25.Studio.Services.ProductPlace(dir, "C");
            void Write(string rel) { string f = Path.Combine(dir, rel); Directory.CreateDirectory(Path.GetDirectoryName(f)!); File.WriteAllText(f, "x"); }
            Write("C - Yardage Book.pdf"); Write("C - Yardage Book/Hole_01.png");
            Pga2K25.Studio.ViewModels.ProductViewerViewModel Viewer() => new(product, place, () => Task.CompletedTask);
            Assert.False(Viewer().HasPrintPdf);

            foreach (var p in new[] { "01_Cover", "02_Hole_1", "03_Scorecard" }) Write($"C - Pocket Yardage Book/Pocket_{p}.png");
            Write("C - Pocket Yardage Book.pdf"); Write("C - Pocket Yardage Book (print).pdf");
            var vm = Viewer();
            Assert.Equal(["Hole 1", "Pocket cover", "Pocket hole 1", "Pocket scorecard"], vm.Pages.Select(p => p.Title));
            Assert.True(vm.HasPrintPdf);
            Assert.Equal("Open pocket book to print", vm.PrintPdfLabel);
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Built_beside_the_yardage_book_it_leaves_those_pages_alone()
    {
        string dir = Path.Combine(Path.GetTempPath(), "pga2k25-pocket-" + Guid.NewGuid().ToString("N"));
        try
        {
            var plain = YardageBookBuilder.Build(CassimboPath, Path.Combine(dir, "plain"), new YardageOptions(), new YardageBookOutputs { Pdf = false, Pngs = true, PngScale = 1 }, [3]);
            var both = YardageBookBuilder.Build(CassimboPath, Path.Combine(dir, "both"), new YardageOptions { Credit = "A Designer" }, new YardageBookOutputs { Pngs = true, PngScale = 1, Pocket = true }, [3]);
            Assert.Null(plain.Pocket);
            Assert.Empty(Directory.GetFiles(Path.Combine(dir, "plain"), "*Pocket*"));
            Assert.NotNull(both.Pocket);
            Assert.EndsWith(" - Pocket Yardage Book.pdf", both.Pocket!.ReadPdf);
            Assert.EndsWith(" - Pocket Yardage Book (print).pdf", both.Pocket.PrintPdf);
            Assert.All([both.Pocket.ReadPdf, both.Pocket.PrintPdf], f => Assert.True(new FileInfo(f).Length > 10_000));
            // One hole: cover, its spread, scorecard and key, two notes pages, back.
            Assert.Equal(["Pocket_01_Cover", "Pocket_02_Hole_3", "Pocket_03_Scorecard", "Pocket_04_Notes", "Pocket_05_Back_cover"], both.Pocket.PngPaths.Select(p => Path.GetFileNameWithoutExtension(p)!));
            using (var cover = SKBitmap.Decode(both.Pocket.PngPaths[0])) Assert.Equal((425, 687), (cover.Width, cover.Height));
            using (var spread = SKBitmap.Decode(both.Pocket.PngPaths[1])) Assert.Equal((850, 687), (spread.Width, spread.Height));
            // Building again clears pocket pictures left from a longer book.
            string folder = Path.GetDirectoryName(both.Pocket.PngPaths[0])!;
            string left = Path.Combine(folder, "Pocket_44_Hole_18.png"), mine = Path.Combine(folder, "my notes.png");
            File.WriteAllText(left, "old"); File.WriteAllText(mine, "keep");
            YardageBookBuilder.Build(CassimboPath, Path.Combine(dir, "both"), new YardageOptions(), new YardageBookOutputs { Pdf = false, Pngs = true, PngScale = 1, Pocket = true }, [3]);
            Assert.False(File.Exists(left));
            Assert.True(File.Exists(mine));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }
}
