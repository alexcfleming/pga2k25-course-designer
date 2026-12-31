using System.Globalization;
using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;
using Pga2K25.Maps;
using Pga2K25.StrategySheet;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>The strategy sheet (5.3, stage 2): its data, decisions and page.</summary>
[Trait("Area", "HoleSim")]
public class StrategySheetTests
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly RunSettings Quick = new() { SamplesPerAim = 300, AimMin = -40, AimMax = 40, AimStep = 10 };

    static StrategySheetInput FixtureInput(ShotContext c) => new()
    {
        CourseName = "Strategy fixture", HoleNumber = 0, TeeNames = ["Fixture"], Sheet = AssumptionSheet.Load(), Settings = Quick,
        HoleAt = _ => new StrategyHole { Model = c.Hole, Context = c, Sheet = AssumptionSheet.Load(), Ground = c.Ground },
    };

    [Fact]
    public void The_sheet_rows_ship_as_placeholders()
    {
        var sheet = AssumptionSheet.Load();
        var rows = sheet.Rows.Where(r => r.Group == "Sheet").ToList();
        Assert.Equal(["sheet.sideZoneMin", "sheet.sideZoneMerge", "sheet.decisionMin", "sheet.windShiftMin", "sheet.zoneMinSamples"], rows.Select(r => r.Id));
        Assert.All(rows, r => Assert.True(r.IsPlaceholder, r.Id));
        Assert.Equal(new SheetSettings(), sheet.Sheet());
        // D12: every line drawn keeps at least the fallback threshold's finishes.
        Assert.True(new RunSettings().KeepPoints >= sheet.Sheet().ZoneMinSamples);
    }

    [Fact]
    public void Pin_names_come_from_where_the_pin_sits()
    {
        PinInfo P(double back, double right) => new(1, new Vec2(0, 0), new FramePoint(0, 0), back, right);
        Assert.Equal("Centre", StrategySheetBuilder.PinName(P(1, -2)));
        Assert.Equal("Back right", StrategySheetBuilder.PinName(P(6, 4)));
        Assert.Equal("Front left", StrategySheetBuilder.PinName(P(-9, -5)));
        Assert.Equal("Front centre", StrategySheetBuilder.PinName(P(-9, 1)));
        Assert.Equal("Left", StrategySheetBuilder.PinName(P(0, -7)));
    }

    /// <summary>
    /// Blackwolf 10 (8.4.0): a strip of another hole's fairway behind the green played easiest of all, so the sheet called
    /// it "the place to be" and put its disc in the bunkers. Only the hole's own fairway, short of its green, counts.
    /// </summary>
    [Fact]
    public void Fairway_behind_the_green_or_on_the_next_hole_is_never_the_place_to_be()
    {
        // The hole's own fairway up the middle, the next hole's 40 yds to its right, and a third behind the green.
        static bool Own(double lat, double along) => Math.Abs(lat) <= 20 && along is >= 180 and <= 324;
        static bool Next(double lat, double along) => lat is >= 32 and <= 60 && along is >= 100 and <= 340;
        static bool Behind(double lat, double along) => lat >= 25 && along >= 360;
        var c = StrategyFixtures.Hole((lat, along) => lat * lat + (along - 340) * (along - 340) <= 361 ? Ground.Green
            : Own(lat, along) || Next(lat, along) || Behind(lat, along) ? Ground.Fairway : null, new FramePoint(0, 340), pins: [new(-17, 333)]);
        var from = ApproachMaps.Spots(c.Hole, 1, 260);
        Assert.Contains(from, p => Next(p.Lat, p.Along)); Assert.Contains(from, p => Behind(p.Lat, p.Along) && p.DistanceTo(new(-17, 333)) >= 60);
        ApproachHeatMap Heat(Func<FramePoint, double> e) => new(1, 5, from.Select(p => new HeatSpot(p, c.Grid.At(p), p.DistanceTo(new(-17, 333)), e(p), null, new(0, 0), 1)).ToList(), 0);
        IReadOnlyList<SideZone> Zones(ApproachHeatMap h) => StrategySheetBuilder.SideZones(new Dictionary<int, ApproachHeatMap> { [1] = StrategySheetBuilder.OnThisHole(h, c.Hole) }, new SheetSettings());

        // The other holes' fairways play 0.4 easier; the hole's own is all alike.
        Assert.Empty(Zones(Heat(p => Next(p.Lat, p.Along) || Behind(p.Lat, p.Along) ? 2.6 : 3.0)));
        // Nor is fairway a zone for beating the rough beside it: it is compared with fairway.
        Assert.Empty(Zones(Heat(p => c.Grid.At(p) == Ground.Fairway ? 2.6 : 3.0)));
        // Its own left edge does play easier: that is a zone, and only that.
        var zone = Assert.Single(Zones(Heat(p => Next(p.Lat, p.Along) || Behind(p.Lat, p.Along) ? 2.6 : Own(p.Lat, p.Along) && p.Lat < -10 ? 2.8 : 3.0)));
        Assert.All(zone.Spots, p => Assert.True(Own(p.Lat, p.Along), $"{p}"));
        Assert.Equal("left side of the fairway", zone.Where);
    }

    [Fact]
    public void Two_aims_that_score_the_same_give_the_one_that_finds_less_sand()
    {
        static LineCandidate C(string club, double aim, double sand)
        {
            var share = new double[Grounds.All.Count]; share[(int)Ground.Bunker] = sand; share[(int)Ground.Fairway] = 1 - sand;
            return new LineCandidate(club, new(aim, 0), new(aim, 300), 4, 0, share, []);
        }
        var right = C("Driver", 5, 0.22); var left = C("Driver", -5, 0.09); var far = C("Driver", -20, 0.02); var wood = C("3-wood", 0, 0);
        Assert.Same(left, StrategySheetBuilder.Safest(right, [(right, 3.983), (left, 3.984), (far, 4.02), (wood, 3.985)]));
        // A point or two of sand is not worth moving for, and a real difference in score always wins.
        Assert.Same(right, StrategySheetBuilder.Safest(right, [(right, 3.983), (C("Driver", -5, 0.19), 3.984)]));
        Assert.Same(right, StrategySheetBuilder.Safest(right, [(right, 3.983), (left, 4.00)]));
    }

    /// <summary>D9: more than four pins stops with a flag rather than shrinking the cards.</summary>
    [Fact]
    public void More_than_four_pins_stops()
    {
        var c = StrategyFixtures.Hole((lat, along) => (lat * lat + (along - 400) * (along - 400)) <= 256 ? Ground.Green : null, new FramePoint(0, 400),
            pins: [new(-6, 394), new(-6, 406), new(6, 394), new(6, 406), new(0, 400)]);
        var ex = Assert.Throws<InvalidOperationException>(() => StrategySheetBuilder.Build(FixtureInput(c)));
        Assert.Contains("5 pins", ex.Message);
    }

    /// <summary>Its own class so it runs beside the rest of the class (see docs/testing.md).</summary>
    [Trait("Area", "HoleSim")]
    public class LineOverBunker
    {
        [Fact]
        public void A_line_over_a_bunker_crosses_it_and_finds_its_far_edge()
        {
            var c = StrategyFixtures.DiagonalBunker();
            var run = StrategySheetBuilder.Crossed(c.Grid, new FramePoint(0, 0), new FramePoint(0, 320));
            Assert.NotNull(run);
            Assert.Equal(Ground.Bunker, run!.Value.Ground);
            Assert.InRange(run.Value.Far.Along, 277, 279);   // 262 + 0.4 × 40 at the centre line
            Assert.Null(StrategySheetBuilder.Crossed(c.Grid, new FramePoint(0, 0), new FramePoint(0, 200)));
            // A drive finishing in the sand hasn't crossed it, but it isn't a lay-up either.
            Assert.Null(StrategySheetBuilder.Crossed(c.Grid, new FramePoint(0, 0), new FramePoint(0, 265)));
            Assert.True(StrategySheetBuilder.Reaches(c.Grid, new FramePoint(0, 0), new FramePoint(0, 265)));
            Assert.False(StrategySheetBuilder.Reaches(c.Grid, new FramePoint(0, 0), new FramePoint(0, 200)));
        }
    }

    /// <summary>Its own class so it runs beside the rest of the class (see docs/testing.md).</summary>
    [Trait("Area", "HoleSim")]
    public class DiagonalBunker
    {
        /// <summary>
        /// §10 fixture: Power carries the diagonal bunker and that carry leads the sheet; Normal reaches the bunker's short
        /// left end, so it is told it takes the short end rather than that it can't carry; and fairway beside the bunker
        /// isn't called the place to be for not being sand. Built with the four-decision cap lifted, so the short end shows below the top four.
        /// </summary>
        [Trait("Speed", "Slow")]
        [Fact]
        public void The_diagonal_bunker_gives_a_carry_and_a_short_end_but_no_place_to_be()
        {
            // The fixture's bunker is drawn for a 270-yd carry that runs on 31 yds: long enough for the short end only.
            var c = StrategyFixtures.DiagonalBunker(); var sheet = AssumptionSheet.Load();
            foreach (var (id, value) in new[] { ("carry", "270"), ("carrySd", "12"), ("sideSd", "18"), ("short", "0.5"), ("roll", "31, 31, 31"), ("3wood", "245, 10, 15"), ("5iron", "200, 9, 11") })
                Assert.Null(sheet["player.normal." + id].TrySet(value, DateTime.UtcNow));
            var d = StrategySheetBuilder.Build(FixtureInput(c) with
            {
                MaxDecisions = 20, Sheet = sheet, HoleAt = _ => new StrategyHole { Model = c.Hole, Context = c, Sheet = sheet, Ground = c.Ground },
            });
            var why = string.Join(" | ", d.Decisions.Select(x => $"{x.Kind} {x.Stake:0.00}: {x.Text}"));
            var carry = d.Decisions.FirstOrDefault(x => x.Kind == DecisionKind.Carry);
            Assert.True(carry is not null && carry.Text.StartsWith("Power carries the bunker") && carry == d.Decisions[0], why);
            Assert.DoesNotContain(d.Decisions, x => x.Text.Contains("can’t carry"));
            Assert.Contains(d.Decisions, x => x.Kind == DecisionKind.CantCarry && x.Text.StartsWith("Normal takes the short end"));
            Assert.True(d.SideZones.Count == 0, why);
        }
    }

    /// <summary>§10 fixture: a flat open hole has no side zones and prints that no decision is worth anything off the tee.</summary>
    [Trait("Speed", "Slow")]
    [Fact]
    public void A_flat_open_hole_has_no_side_zones_and_says_so()
    {
        var d = StrategySheetBuilder.Build(FixtureInput(StrategyFixtures.OpenFourPins()));
        Assert.True(d.SideZones.Count == 0, string.Join(", ", d.SideZones.Select(z => z.Label + " " + z.Gain.ToString("0.00", Inv))));
        Assert.Empty(d.Decisions);
        Assert.Equal("No decision worth more than 0.10 off the tee", d.NoDecision);
    }

    // ───────── the page, on Cassimbo hole 3 ─────────

    static readonly Lazy<(StrategySheetData Data, HoleAnalysis Analysis)> Cassimbo3 = new(() =>
    {
        var file = CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "cassimbo.course"));
        var course = Samples.Cassimbo; var sheet = AssumptionSheet.Load();
        var baseline = TableBaseline.LoadShipped(sheet.BaselineId);
        double stimp = AssumptionSheet.Stimp(course.GreenSpeed) ?? 10;
        var holes = new Dictionary<int, StrategyHole>();
        StrategyHole At(int t)
        {
            if (holes.TryGetValue(t, out var h)) return h;
            var m = HoleModelBuilder.Build(course, file.Description, 3, new HoleModelOptions { TeeIndex = t });
            var green = GreenSurface.Build(m, ReplayTerrain.Smoothed(course, m, 8));
            var c = ApproachSetup.Build(m, green, null, sheet, baseline, stimp).Context;
            return holes[t] = new StrategyHole { Model = m, Context = c, Sheet = sheet, Ground = c.Ground };
        }
        var probe = HoleModelBuilder.Build(course, file.Description, 3);
        var data = StrategySheetBuilder.Build(new StrategySheetInput
        {
            CourseName = course.Name, HoleNumber = 3, TeeNames = probe.Tees.Select(t => t.Name).ToList(), HoleAt = At, Sheet = sheet, Settings = Quick,
            Warnings = ["Terrain: geometry only (flat ground)"],
        });
        var analysis = HoleAnalysis.Analyze(course, CourseLayers.From(course), course.Holes.First(x => x.Number == 3), new YardageOptions(), StrategySheetRenderer.MapAspect);
        return (data, analysis);
    });

    static readonly Lazy<StrategyStory> Story3 = new(() => StrategyStory.Build(Cassimbo3.Value.Data, Cassimbo3.Value.Analysis));

    /// <summary>Boxes that share a page: words may sit on the drawing they speak of, never on each other or outside it.</summary>
    static void NoOverlaps(IReadOnlyList<(string Kind, SKRect Box)> boxes, SKRect page, string drawing)
    {
        static bool Words(string kind) => kind.StartsWith("note ") || kind.StartsWith("plan ");
        for (int i = 0; i < boxes.Count; i++)
        {
            var (ki, bi) = boxes[i];
            Assert.True(page.Contains(bi), $"{ki} leaves the page: {bi}");
            for (int j = i + 1; j < boxes.Count; j++)
            {
                var (kj, bj) = boxes[j];
                if (ki == drawing && Words(kj) || kj == drawing && Words(ki)) continue;
                Assert.False(bi.IntersectsWith(bj), $"{ki} {bi} overlaps {kj} {bj}");
            }
        }
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Nothing_on_the_page_overlaps()
    {
        var a = Cassimbo3.Value.Analysis; var s = Story3.Value;
        using var surface = SKSurface.Create(new SKImageInfo(1100, 850));
        var boxes = StrategySheetRenderer.Draw(surface.Canvas, s, a, new YardageOptions()).Boxes;
        NoOverlaps(boxes, new SKRect(0, 0, 1100, 850), "map");
        foreach (var (kind, box) in boxes.Where(b => b.Kind.StartsWith("note ")))
            Assert.True(StrategySheetRenderer.MapRect.Contains(box), $"{kind} leaves the map: {box}");
        Assert.Contains(boxes, b => b.Kind == "plan A");
        Assert.Contains(boxes, b => b.Kind == "shots"); Assert.Contains(boxes, b => b.Kind == "green");
    }

    /// <summary>The story's numbers are the sheet data's own, and the plans run best first.</summary>
    [Trait("Speed", "Slow")]
    [Fact]
    public void The_plans_come_from_the_sheet_data_best_first()
    {
        var s = Story3.Value; var d = Cassimbo3.Value.Data;
        Assert.Equal(d.Pins.Count, s.Pins.Count);
        var a = s.Plan("A")!; Assert.Equal(0, a.Cost, 6);
        Assert.All(s.Plans.Where(p => p.Letter == "B"), b => Assert.InRange(b.Cost, 0, StrategyStory.SecondPlanMax));
        Assert.All(s.Rows, r => { Assert.InRange(r.Shares.Sum(), 0.97, 1.0001); Assert.True(r.Cost >= -1e-9, r.Label); });
        Assert.Contains(s.Rows, r => r.Player == "power" && r.Letter == "A" || r.Letter == "A");
        Assert.True(s.FlatGround);
    }

    /// <summary>The 3D set without a browser: which pictures a hole gets, and that no words overlap or run off them.</summary>
    [Trait("Speed", "Slow")]
    [Fact]
    public void The_picture_set_ends_from_above_and_keeps_its_words_apart()
    {
        var a = Cassimbo3.Value.Analysis; var s = Story3.Value;
        var pictures = StrategyPictures.Choose(s, a, _ => 10);
        Assert.InRange(pictures.Count, 2, 5);
        Assert.Equal("From above", pictures[^1].Title);
        Assert.Equal(pictures.Count, pictures.Select(p => p.Title).Distinct().Count());
        var page = new SKRect(0, 0, StrategyPictures.Width, StrategyPictures.Height);
        using var surface = SKSurface.Create(new SKImageInfo(StrategyPictures.Width, StrategyPictures.Height));
        foreach (var pic in pictures)
        {
            var boxes = StrategyPictures.Draw(surface.Canvas, pic, s, a, _ => 10, null).Boxes;
            for (int i = 0; i < boxes.Count; i++)
            {
                Assert.True(page.Contains(boxes[i].Box), $"{pic.Title}: {boxes[i].Kind} runs off");
                for (int j = i + 1; j < boxes.Count; j++) Assert.False(boxes[i].Box.IntersectsWith(boxes[j].Box), $"{pic.Title}: {boxes[i].Kind} over {boxes[j].Kind}");
            }
        }
        // The plan picture shows where the ball finishes.
        var plan = pictures.First(p => p.Plan is not null);
        Assert.True(page.Contains(plan.View.Project(Spot.At(plan.Plan!.End, 10))!.Value));
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void The_Fried_Egg_sheet_keeps_its_words_apart()
    {
        var course = Samples.Cassimbo; var s = Story3.Value;
        var o = new Pga2K25.HoleIllustrations.IllustrationOptions { Look = Pga2K25.HoleIllustrations.IllustrationLook.FriedEgg };
        var a = FriedEggSheetRenderer.Analyze(course, course.Holes.First(x => x.Number == 3), o);
        using var renderer = new Pga2K25.HoleIllustrations.FriedEggPlateRenderer(o); using var plate = renderer.Render(a, null);
        using var surface = SKSurface.Create(new SKImageInfo(1650, 1275));
        var boxes = FriedEggSheetRenderer.Draw(surface.Canvas, s, a, o, course.Name, plate).Boxes;
        var words = boxes.Where(b => b.Kind.StartsWith("note ")).ToList();
        for (int i = 0; i < words.Count; i++)
            for (int j = i + 1; j < words.Count; j++) Assert.False(words[i].Box.IntersectsWith(words[j].Box), $"{words[i].Kind} over {words[j].Kind}");
        Assert.InRange(words.Count, 0, 6);
    }

    /// <summary>Every number on the cards is formatted from the data field it came from, and the JSON dump carries the same values.</summary>
    [Trait("Speed", "Slow")]
    [Fact]
    public void The_printed_numbers_match_their_source()
    {
        var (d, _) = Cassimbo3.Value;
        var json = d.ToJson();
        var pins = json["pins"]!.AsArray();
        foreach (var p in d.Pins)
        {
            var jp = pins.Single(x => (int)x!["pin"]! == p.Number)!;
            Assert.Equal(p.Players, (string)jp["players"]!);
            if (p.NormalPenalty is { } pen)
            {
                Assert.EndsWith("Normal " + pen.ToString("+0.00;-0.00;0.00", Inv), p.Players);
                Assert.Equal(Math.Round(pen, 4), (double)jp["normalPenalty"]!, 6);
            }
            if (p.WrongSideCost is { } w) Assert.Contains("+" + w.ToString("0.00", Inv), p.WrongSide);
            foreach (var s in p.Spokes.Where(s => !s.Ideal)) Assert.Equal("+" + s.Cost.ToString("0.00", Inv), s.Label);
        }
        var decisions = json["decisions"]!.AsArray();
        Assert.Equal(d.Decisions.Select(x => x.Text), decisions.Select(x => (string)x!["text"]!));
        foreach (var z in d.SideZones.Where(z => d.Decisions.Any(x => x.Kind == DecisionKind.SideZone && x.Text.Contains(z.Gain.ToString("0.00", Inv)))))
            Assert.Contains(d.Decisions, x => x.Text.Contains($"pin{(z.Pins.Count == 1 ? "" : "s")} {StrategySheetBuilder.PinList(z.Pins)}"));
        Assert.All(d.Decisions, x => Assert.True(x.Stake >= d.Settings.DecisionMin));
        Assert.True(d.Decisions.Count <= 4);
    }

    /// <summary>Runs only where the hidden browser can: a computer with Microsoft Edge, as GitHub's Windows ones have, or one named by PGA2K25_BROWSER.</summary>
    public sealed class BrowserFactAttribute : FactAttribute
    {
        public BrowserFactAttribute() { if (Pga2K25.View3D.HiddenBrowser.Find() is null) Skip = "Needs Microsoft Edge"; }
    }

    /// <summary>The whole way through: the 3D view opened in the hidden browser, its stills drawn on, and the set written over an earlier one.</summary>
    [Trait("Area", "HoleSim")]
    public class RealPictures
    {
        [Trait("Speed", "Slow")]
        [BrowserFact]
        public async Task The_picture_set_is_made_in_the_hidden_browser()
        {
            var a = Cassimbo3.Value.Analysis; var s = Story3.Value;
            string dir = Path.Combine(Path.GetTempPath(), "strategy-pictures-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "9 An older picture.jpg"), "old"); File.WriteAllText(Path.Combine(dir, "my own.jpg"), "mine");
                var paths = await StrategyPictures.BuildAsync(Samples.Cassimbo, s, a, dir);
                Assert.InRange(paths.Count, 2, 5);
                Assert.Equal(paths.Select(Path.GetFileName).Append("my own.jpg").Order(), Directory.GetFiles(dir).Select(Path.GetFileName).Order());
                foreach (var path in paths)
                {
                    using var bitmap = SKBitmap.Decode(path);
                    Assert.Equal((StrategyPictures.Width, StrategyPictures.Height), (bitmap.Width, bitmap.Height));
                    // Ground, not an empty page: many different colours down the middle.
                    var colours = Enumerable.Range(0, bitmap.Height / 5).Select(y => bitmap.GetPixel(200, y * 5)).Distinct().Count();
                    Assert.True(colours > 60, $"{Path.GetFileName(path)}: {colours} colours");
                }
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }
    }

    /// <summary>Its own class so it runs beside the rest of the class (see docs/testing.md).</summary>
    [Trait("Area", "HoleSim")]
    public class SameBytes
    {
        [Trait("Speed", "Slow")]
        [Fact]
        public void The_same_sheet_writes_the_same_bytes()
        {
            var a = Cassimbo3.Value.Analysis; var d = Story3.Value;
            string dir = Path.Combine(Path.GetTempPath(), "strategy-sheet-" + Guid.NewGuid().ToString("N"));
            try
            {
                var when = new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);
                StrategySheetRenderer.WritePdf(Path.Combine(dir, "a.pdf"), d, a, new YardageOptions(), when);
                StrategySheetRenderer.WritePdf(Path.Combine(dir, "b.pdf"), d, a, new YardageOptions(), when);
                Assert.Equal(File.ReadAllBytes(Path.Combine(dir, "a.pdf")), File.ReadAllBytes(Path.Combine(dir, "b.pdf")));
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }
    }
}
