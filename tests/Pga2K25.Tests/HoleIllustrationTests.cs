using System.Text;
using Pga2K25.CourseFormat;
using Pga2K25.HoleIllustrations;
using Pga2K25.Maps;
using Pga2K25.Studio.Services;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.Tests;

[Trait("Area", "Products")]
public class HoleIllustrationTests
{
    static readonly string CassimboPath = Path.Combine(TestPaths.SamplesDir, "cassimbo.course");
    static readonly Lazy<CourseLayers> Layers = new(() => CourseLayers.From(Samples.Cassimbo));
    static readonly IllustrationOptions Options = new() { Credit = "Test Designer", Year = 2026 };
    static readonly Dictionary<int, Lazy<HoleAnalysis>> Analyses = new[] { 1, 5, 7 }.ToDictionary(n => n, n => new Lazy<HoleAnalysis>(() =>
        HoleIllustrationBuilder.Analyze(Samples.Cassimbo, Layers.Value, Samples.Cassimbo.Holes.Single(h => h.Number == n), Options,
            HoleIllustrationBuilder.YardageFor(Options, new CourseHoles()))));
    static readonly Lazy<Plate> Hole5 = new(() => { using var r = new HoleIllustrationRenderer(Options); return r.Render(Analyses[5].Value); });

    [Theory]
    [InlineData(218, 250)]   // Cassimbo H5
    [InlineData(374, 450)]   // H1
    [InlineData(629, 700)]   // H7
    [InlineData(420, 450)]
    [InlineData(421, 500)]
    public void RulerTop_IsBackTeeYardsPlus30RoundedUpToTheNext50(int yards, int top) =>
        Assert.Equal(top, PlateLayout.RulerTop(yards));

    [Theory]
    [InlineData(0, 0, true)]      // in the middle of the crown
    [InlineData(-60, 0, false)]   // well to one side
    [InlineData(-34, 0, true)]    // its right edge under the crown's side
    [InlineData(-33, -44, false)] // in the corner of the crown's box, which is empty
    public void Oblique_AYardageKnowsWhenATreeHidesIt(float x, float y, bool hidden) =>
        Assert.Equal(hidden, ObliquePlateRenderer.Hides(new SKRect(-20, -30, 20, 30), new SKRect(x - 16, y - 14, x + 16, y + 14)));

    [Fact]
    public void Studio_ListsHoleIllustrationsAfterTheYardageBook()
    {
        var names = Products.All.Select(p => p.Name).ToList();
        Assert.Equal(names.IndexOf("Yardage book") + 1, names.IndexOf("Hole illustrations"));
        var p = Products.All.Single(x => x.Name == "Hole illustrations");
        Assert.Equal(["{0} - Hole Illustrations/*.png", "{0} - Hole Illustrations (Coore & Crenshaw)/*.png", "{0} - Hole Illustrations (Fried Egg)/*.png", "{0} - Hole Illustrations (Charcoal)/*.png", "{0} - Hole Illustrations (Engraved)/*.png", "{0} - Hole Illustrations (Raynor)/*.png", "{0} - Hole Illustrations (Field Guide)/*.png", "{0} - Hole Illustrations (Oblique)/*.png", "{0} - Hole Illustrations (Trent Jones)/*.png", "{0} - Hole Illustrations (Stone Eagle)/*.png", "{0} - Hole Illustrations (Shackelford)/*.png", "{0} - Hole Illustrations (Hazards Book)/*.png"], p.Pages);
        Assert.Equal(["{0} - Hole Illustrations.pdf", "{0} - Hole Illustrations (Coore & Crenshaw).pdf", "{0} - Hole Illustrations (Fried Egg).pdf", "{0} - Hole Illustrations (Charcoal).pdf", "{0} - Hole Illustrations (Engraved).pdf", "{0} - Hole Illustrations (Raynor).pdf", "{0} - Hole Illustrations (Field Guide).pdf", "{0} - Hole Illustrations (Oblique).pdf", "{0} - Hole Illustrations (Trent Jones).pdf", "{0} - Hole Illustrations (Stone Eagle).pdf", "{0} - Hole Illustrations (Shackelford).pdf", "{0} - Hole Illustrations (Hazards Book).pdf"], p.Pdfs);
    }

    [Trait("Speed", "Slow")]
    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(7)]
    public void Plate_PutsTheBackTeeOnZeroAndTheGreenAtItsRulerYards(int hole)
    {
        var a = Analyses[hole].Value;
        int top = PlateLayout.RulerTop(a.LengthYards);
        float upy = PlateLayout.UnitsPerYard(top);
        var proj = new PlateProjection(a.RotationDegrees, a.Route, upy);
        Assert.InRange(proj.Page(a.BackTee).Y, PlateLayout.ZeroY - 2, PlateLayout.ZeroY + 2);
        // Ticks measure straight up the page from the back tee: the green sits at its up-page distance.
        double upPage = ((a.Green - a.BackTee).X * a.Forward.X + (a.Green - a.BackTee).Z * a.Forward.Z) / HoleAnalysis.Yard;
        double onRuler = (PlateLayout.ZeroY - proj.Page(a.Green).Y) / upy;
        Assert.InRange(onRuler, upPage - 3, upPage + 3);
        // The green is inside the art zone, and below the top tick.
        Assert.InRange(proj.Page(a.Green).Y, PlateLayout.TopTickY, PlateLayout.ZeroY);
        Assert.InRange(proj.Page(a.Green).X, PlateLayout.ArtZone.Left, PlateLayout.ArtZone.Right);
    }

    /// <summary>Its own class so it runs beside the rest of the class (see docs/testing.md).</summary>
    [Trait("Area", "Products")]
    public class PlateYardage
    {
        [Trait("Speed", "Slow")]
        [Fact]
        public void Plate_Hole5GreenSitsAtItsStraightLineYardsFromTheBackTee()
        {
            // 218 yds along the line of play, which bends at an aim point; 207 yds straight up the page.
            var p = Hole5.Value;
            Assert.Equal(250, p.RulerTop);
            Assert.Equal(218, p.Analysis.LengthYards);
            double straight = Vec2.Distance(p.Analysis.BackTee, p.Analysis.Green) / HoleAnalysis.Yard;
            double onRuler = (PlateLayout.ZeroY - p.Green.Y) / p.UnitsPerYard;
            Assert.InRange(onRuler, straight - 3, straight + 3);
            Assert.InRange(onRuler, 204, 210);
        }
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Plate_ArtFadesToPaperAtTheZoneEdges()
    {
        var p = Hole5.Value;
        int w = p.Art.Width, h = p.Art.Height;
        float worst = 0;
        for (int x = 0; x < w; x++) worst = Math.Max(worst, Math.Max(p.Darkness(x, 0), p.Darkness(x, h - 1)));
        for (int y = 0; y < h; y++) worst = Math.Max(worst, Math.Max(p.Darkness(0, y), p.Darkness(w - 1, y)));
        Assert.True(worst < 0.02f, $"art reaches the zone edge at {worst:P1} darkness");
        // ...and there is art inside it.
        Assert.True(p.Darkness(w / 2, (int)((p.Green.Y - PlateLayout.ArtZone.Top) * PlateLayout.RasterScale)) > 0.05f);
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Plate_RendersTheSamePixelsTwice()
    {
        using var r = new HoleIllustrationRenderer(Options);
        using var again = r.Render(Analyses[5].Value);
        using var a = Hole5.Value.Art.Encode(SKEncodedImageFormat.Png, 100);
        using var b = again.Art.Encode(SKEncodedImageFormat.Png, 100);
        Assert.True(a.ToArray().AsSpan().SequenceEqual(b.ToArray()), "two renders of hole 5 differ");
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Page_PrintsTheHoleNameOnlyWhenOneIsGiven()
    {
        using var r = new HoleIllustrationRenderer(Options);
        var p = Hole5.Value;
        SKBitmap Draw(string? name)
        {
            var plate = new Plate
            {
                Analysis = p.Analysis, Projection = p.Projection, RulerTop = p.RulerTop, UnitsPerYard = p.UnitsPerYard,
                HoleName = name, Art = p.Art, Darkness = p.Darkness,
            };
            var bmp = new SKBitmap(850, 1100);
            using var c = new SKCanvas(bmp);
            r.DrawPage(c, "Cassimbo", plate);
            return bmp;
        }
        static int Inked(SKBitmap b)
        {
            int n = 0;
            for (int y = 106; y < 130; y++) for (int x = 64; x < 140; x++) if (b.GetPixel(x, y).Red < 200) n++;
            return n;
        }
        using var none = Draw(null);
        using var empty = Draw("   ");
        using var named = Draw("Shaman Rock");
        Assert.Equal(0, Inked(none));
        Assert.Equal(0, Inked(empty));
        Assert.True(Inked(named) > 20);
    }

    [Fact]
    public void IllustrationStyles_AreTickedPerCourse_NoneToStart()
    {
        var extras = new CourseExtras();
        Assert.Empty(extras.IllustrationLookKinds());
        extras.SetIllustrationLook(IllustrationLook.CooreCrenshaw, true);
        extras.SetIllustrationLook(IllustrationLook.Watercolour, true);
        Assert.Equal([IllustrationLook.Watercolour, IllustrationLook.CooreCrenshaw], extras.IllustrationLookKinds());   // menu order
        var back = System.Text.Json.JsonSerializer.Deserialize<CourseExtras>(System.Text.Json.JsonSerializer.Serialize(extras))!;
        Assert.Equal([IllustrationLook.Watercolour, IllustrationLook.CooreCrenshaw], back.IllustrationLookKinds());
        back.SetIllustrationLook(IllustrationLook.Watercolour, false);
        back.SetIllustrationLook(IllustrationLook.CooreCrenshaw, false);
        Assert.Empty(back.IllustrationLookKinds());
        Assert.Null(back.IllustrationLooks);
        Assert.Empty(new CourseExtras { IllustrationLooks = ["Retired"] }.IllustrationLookKinds());
        Assert.StartsWith("IN THE STYLE OF COORE & CRENSHAW", SketchPlateRenderer.StyleCredit);
        // The two looks write their own files, so a course can have both.
        var cc = new IllustrationOptions { Look = IllustrationLook.CooreCrenshaw };
        Assert.Equal("Hole Illustrations (Coore & Crenshaw)", cc.ProductName);
        Assert.Equal("Hole_05 (Coore & Crenshaw)", cc.PngName(5));
        Assert.Equal(("Hole Illustrations", "Hole_05"), (new IllustrationOptions().ProductName, new IllustrationOptions().PngName(5)));
        var fe = new IllustrationOptions { Look = IllustrationLook.FriedEgg };
        Assert.Equal(("Hole Illustrations (Fried Egg)", "Hole_05 (Fried Egg)"), (fe.ProductName, fe.PngName(5)));
        Assert.Equal("Inspired by Fried Egg Golf", FriedEggPlateRenderer.StyleCredit);
        var ch = new IllustrationOptions { Look = IllustrationLook.Charcoal };
        Assert.Equal(("Hole Illustrations (Charcoal)", "Hole_05 (Charcoal)"), (ch.ProductName, ch.PngName(5)));
        Assert.Equal("Illustration style inspired by Charcoal Golf (@charcoalgolf)", CharcoalPlateRenderer.StyleCredit);
        var en = new IllustrationOptions { Look = IllustrationLook.Engraved };
        Assert.Equal(("Hole Illustrations (Engraved)", "Hole_05 (Engraved)"), (en.ProductName, en.PngName(5)));
        Assert.Equal("Inspired by engraved hole maps", EngravedPlateRenderer.StyleCredit);
        var ry = new IllustrationOptions { Look = IllustrationLook.Raynor };
        Assert.Equal(("Hole Illustrations (Raynor)", "Hole_05 (Raynor)"), (ry.ProductName, ry.PngName(5)));
        Assert.Equal("Inspired by Seth Raynor drawings", RaynorPlateRenderer.StyleCredit);
        var fg = new IllustrationOptions { Look = IllustrationLook.FieldGuide };
        Assert.Equal(("Hole Illustrations (Field Guide)", "Hole_05 (Field Guide)"), (fg.ProductName, fg.PngName(5)));
        var ob = new IllustrationOptions { Look = IllustrationLook.Oblique };
        Assert.Equal(("Hole Illustrations (Oblique)", "Hole_05 (Oblique)"), (ob.ProductName, ob.PngName(5)));
        Assert.Equal("Inspired by GroundWorthKnowing", FieldGuidePlateRenderer.StyleCredit);
        var tj = new IllustrationOptions { Look = IllustrationLook.TrentJones };
        Assert.Equal(("Hole Illustrations (Trent Jones)", "Hole_05 (Trent Jones)"), (tj.ProductName, tj.PngName(5)));
        Assert.Equal("Style inspired by a 1938 brochure sketch by Robert Trent Jones Sr.", TrentJonesPlateRenderer.StyleCredit);
        var se = new IllustrationOptions { Look = IllustrationLook.StoneEagle };
        Assert.Equal(("Hole Illustrations (Stone Eagle)", "Hole_05 (Stone Eagle)"), (se.ProductName, se.PngName(5)));
        Assert.Equal("Inspired by the hole illustrations of Stone Eagle Golf Club", StoneEaglePlateRenderer.StyleCredit);
        var sh = new IllustrationOptions { Look = IllustrationLook.Shackelford };
        Assert.Equal(("Hole Illustrations (Shackelford)", "Hole_05 (Shackelford)"), (sh.ProductName, sh.PngName(5)));
        Assert.Equal("Style inspired by Geoff Shackelford's Grounds for Golf, illustrated by Gil Hanse", ShackelfordPlateRenderer.StyleCredit);
        var hb = new IllustrationOptions { Look = IllustrationLook.HazardsBook };
        Assert.Equal(("Hole Illustrations (Hazards Book)", "Hole_05 (Hazards Book)"), (hb.ProductName, hb.PngName(5)));
        Assert.Equal("Inspired by the drawings in Bunkers, Pits & Other Hazards, by Forrest Richardson and Mark Fine", HazardsBookPlateRenderer.StyleCredit);
    }

    sealed class LogLines : IProgress<string>
    {
        public List<string> Lines { get; } = [];
        public void Report(string value) => Lines.Add(value);
    }

    [Fact]
    public void HoleIllustrations_WithNoStyleTicked_BuildsNothingAndSaysWhy()
    {
        var product = Products.All.Single(p => p.Name == "Hole illustrations");
        var log = new LogLines();
        string dir = Path.Combine(Path.GetTempPath(), $"illustrations-noticks-{Guid.NewGuid():N}");
        Assert.Null(product.Build(new BuildContext(Path.Combine(dir, "missing.course"), dir, new StudioSettings(), new CourseExtras(), log)));
        Assert.Equal([Products.NoIllustrationStyles], log.Lines);
        Assert.False(Directory.Exists(dir));
    }

    /// <summary>Its own class so it runs beside the rest of the class (see docs/testing.md).</summary>
    [Trait("Area", "Products")]
    public class GreenOverFairway
    {
        /// <summary>
        /// The green is drawn over everything, so nothing drawn before it shows through: on Cassimbo hole 7 the fairway's
        /// outline runs well inside the green, and neither look may draw that line there. (The pencil look shaded the green
        /// with translucent strokes only, so the fairway's heavy line showed across it; found on Nodens hole 6, 21 Nov 2026.)
        /// </summary>
        [Trait("Speed", "Slow")]
        [Theory]
        [InlineData(IllustrationLook.Watercolour)]
        [InlineData(IllustrationLook.CooreCrenshaw)]
        [InlineData(IllustrationLook.FriedEgg)]
        [InlineData(IllustrationLook.Charcoal)]
        [InlineData(IllustrationLook.Engraved)]
        [InlineData(IllustrationLook.Raynor)]
        [InlineData(IllustrationLook.FieldGuide)]
        [InlineData(IllustrationLook.Oblique)]
        [InlineData(IllustrationLook.TrentJones)]
        [InlineData(IllustrationLook.StoneEagle)]
        [InlineData(IllustrationLook.Shackelford)]
        [InlineData(IllustrationLook.HazardsBook)]
        public void Green_CoversTheFairwayOutlineUnderIt(IllustrationLook look)
        {
            var a = Analyses[7].Value;
            IPlateRenderer r = look switch
            {
                IllustrationLook.CooreCrenshaw => new SketchPlateRenderer(Options with { Look = look }),
                IllustrationLook.FriedEgg => new FriedEggPlateRenderer(Options with { Look = look }),
                IllustrationLook.Charcoal => new CharcoalPlateRenderer(Options with { Look = look }),
                IllustrationLook.Engraved => new EngravedPlateRenderer(Options with { Look = look }),
                IllustrationLook.Raynor => new RaynorPlateRenderer(Options with { Look = look, LongestHoleYards = 600 }),
                IllustrationLook.FieldGuide => new FieldGuidePlateRenderer(Options with { Look = look }),
                IllustrationLook.Oblique => new ObliquePlateRenderer(Options with { Look = look }),
                IllustrationLook.TrentJones => new TrentJonesPlateRenderer(Options with { Look = look }),
                IllustrationLook.StoneEagle => new StoneEaglePlateRenderer(Options with { Look = look }),
                IllustrationLook.Shackelford => new ShackelfordPlateRenderer(Options with { Look = look }),
                IllustrationLook.HazardsBook => new HazardsBookPlateRenderer(Options with { Look = look }),
                _ => new HoleIllustrationRenderer(Options),
            };
            using var plate = r.Render(a);
            r.Dispose();
            var green = a.Greens.Where(g => !a.Foreign.Contains(g) && g.Count >= 3).OrderBy(g => Vec2.Distance(new Vec2(g.Average(p => p.X), g.Average(p => p.Z)), a.Green)).First();
            static double Edge(Vec2 p, List<Vec2> ring) => ring.Select((s, i) =>
            {
                var e = ring[(i + 1) % ring.Count]; double dx = e.X - s.X, dz = e.Z - s.Z, l = dx * dx + dz * dz;
                double t = l == 0 ? 0 : Math.Clamp(((p.X - s.X) * dx + (p.Z - s.Z) * dz) / l, 0, 1);
                return Vec2.Distance(p, new Vec2(s.X + t * dx, s.Z + t * dz));
            }).Min();
            // Points on the fairway's outline at least 3 m inside the green, walked every 0.5 m.
            var under = new List<Vec2>();
            foreach (var fw in a.Fairways)
                for (int i = 0; i < fw.Count; i++)
                {
                    var (s, e) = (fw[i], fw[(i + 1) % fw.Count]);
                    int n = Math.Max(1, (int)(Vec2.Distance(s, e) / 0.5));
                    for (int k = 0; k < n; k++)
                    {
                        var p = s + (e - s) * ((double)k / n);
                        if (Geometry.Contains(green, p) && Edge(p, green) > 3) under.Add(p);
                    }
                }
            Assert.True(under.Count >= 20, $"hole 7's fairway runs inside its green ({under.Count} points)");
            int w = plate.Art.Width, h = plate.Art.Height;
            float At(Vec2 p) { var px = plate.Projection.Pixel(p); return plate.Darkness(Math.Clamp((int)px.X, 0, w - 1), Math.Clamp((int)px.Y, 0, h - 1)); }
            // The green's own shading, sampled on a grid inside it away from the fairway line.
            var inside = new List<float>();
            double minX = green.Min(p => p.X), maxX = green.Max(p => p.X), minZ = green.Min(p => p.Z), maxZ = green.Max(p => p.Z);
            for (double x = minX; x <= maxX; x += 0.7)
                for (double z = minZ; z <= maxZ; z += 0.7)
                {
                    var p = new Vec2(x, z);
                    if (Geometry.Contains(green, p) && Edge(p, green) > 3 && under.All(q => Vec2.Distance(q, p) > 2)) inside.Add(At(p));
                }
            inside.Sort();
            float typical = inside[inside.Count / 2], loud = inside[(int)(inside.Count * 0.9)];
            double onLine = under.Select(At).OrderBy(d => d).ElementAt(under.Count / 2);
            Assert.True(onLine <= loud + 0.08, $"{look}: the fairway line shows through the green (darkness {onLine:0.00} on the line, green {typical:0.00}, its 90th percentile {loud:0.00})");
        }
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void CooreCrenshaw_PencilPlate_IsGraphiteOnCreamAndTheSameTwice()
    {
        var o = Options with { Look = IllustrationLook.CooreCrenshaw };
        using var r = new SketchPlateRenderer(o);
        using var plate = r.Render(Analyses[5].Value);
        using var again = r.Render(Analyses[5].Value);
        using (var a = plate.Art.Encode(SKEncodedImageFormat.Png, 100))
        using (var b = again.Art.Encode(SKEncodedImageFormat.Png, 100))
            Assert.True(a.ToArray().AsSpan().SequenceEqual(b.ToArray()), "two pencil renders of hole 5 differ");
        // No colour anywhere: pencil and cream paper only; and the hole is drawn (dark outline pixels).
        using var bmp = SKBitmap.FromImage(plate.Art);
        var px = bmp.Pixels;
        Assert.True(px.All(p => Math.Abs(p.Red - p.Blue) < 24 && Math.Abs(p.Green - p.Blue) < 20), "pencil on cream only");
        Assert.True(px.Count(p => p.Red < 90) > 5_000, "pencil lines drawn");
        Assert.Equal(px[0], new SKColor(0xf2, 0xed, 0xe1));   // paper in the corner
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Build_CooreCrenshaw_WritesItsOwnFilesInPencil()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"illustrations-{Guid.NewGuid():N}");
        try
        {
            var result = HoleIllustrationBuilder.Build(CassimboPath, dir, Options with { Look = IllustrationLook.CooreCrenshaw }, new IllustrationOutputs { Pngs = true }, [5]);
            var png = Assert.Single(result.PngPaths);
            Assert.EndsWith(Path.Combine("Cassimbo - Hole Illustrations (Coore & Crenshaw)", "Hole_05 (Coore & Crenshaw).png"), png);
            Assert.EndsWith("Cassimbo - Hole Illustrations (Coore & Crenshaw).pdf", result.PdfPath);
            using (var img = SKBitmap.Decode(png)) Assert.Equal((2550, 3300), (img.Width, img.Height));
            Assert.InRange(new FileInfo(result.PdfPath!).Length, 100_000, 8_000_000);
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Build_WritesAPdfInLoraWithTheJimRyanCreditAndAPngPerHole()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"illustrations-{Guid.NewGuid():N}");
        try
        {
            var result = HoleIllustrationBuilder.Build(CassimboPath, dir, Options, new IllustrationOutputs { Pngs = true }, [5]);
            Assert.NotNull(result.PdfPath);
            var png = Assert.Single(result.PngPaths);
            Assert.EndsWith(Path.Combine("Cassimbo - Hole Illustrations", "Hole_05.png"), png);
            using (var img = SKBitmap.Decode(png)) Assert.Equal((2550, 3300), (img.Width, img.Height));
            var pdf = Encoding.Latin1.GetString(File.ReadAllBytes(result.PdfPath!));
            Assert.Contains("Lora", pdf);
            Assert.StartsWith("%PDF", pdf);
            Assert.Contains("JIM RYAN", HoleIllustrationRenderer.StyleCredit);
            Assert.Contains("TYLER J. RAE", HoleIllustrationRenderer.StyleCredit);
            Assert.InRange(new FileInfo(result.PdfPath!).Length, 100_000, 8_000_000);
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    /// <summary>The Fried Egg look turns the hole a quarter turn: play runs left to right, the back tee left of the green.</summary>
    [Trait("Speed", "Slow")]
    /// <summary>6.4.0: off to the side between the tees and the landing fairway the paper shows, not a blob of rough.</summary>
    [Fact]
    public void FriedEgg_TeesFloat_WithNoRoughBesideTheWalkToTheFairway()
    {
        var a = Analyses[1].Value;
        using var r = new FriedEggPlateRenderer(Options with { Look = IllustrationLook.FriedEgg });
        using var plate = r.Render(a);
        var proj = (FriedEggPlateRenderer.LandscapeProjection)plate.Projection;
        using var bmp = SKBitmap.FromImage(plate.Art);
        var side = new Vec2(a.Forward.Z, -a.Forward.X);
        var paper = SKColor.Parse("#f8e9b3");
        foreach (int along in new[] { 60, 90 })
            foreach (int lat in new[] { -25, 25 })
            {
                var px = proj.Pixel(a.BackTee + a.Forward * (along * HoleAnalysis.Yard) + side * (lat * HoleAnalysis.Yard));
                // The median over a small patch, so a fescue tuft drawn on the paper doesn't count as rough.
                var reds = new List<int>();
                for (int dx = -6; dx <= 6; dx += 2) for (int dy = -6; dy <= 6; dy += 2) reds.Add(bmp.GetPixel((int)px.X + dx, (int)px.Y + dy).Red);
                reds.Sort();
                Assert.True(Math.Abs(reds[reds.Count / 2] - paper.Red) < 20, $"{along} yds out, {lat} yds aside: red {reds[reds.Count / 2]}, paper {paper.Red}");
            }
    }

    [Theory]
    [InlineData(5)]
    [InlineData(7)]
    public void FriedEgg_PlaysLeftToRightAndRendersTheSameTwice(int hole)
    {
        var a = Analyses[hole].Value;
        using var r = new FriedEggPlateRenderer(Options with { Look = IllustrationLook.FriedEgg });
        using var plate = r.Render(a);
        var tee = plate.Projection.Page(a.BackTee);
        var green = plate.Projection.Page(a.Green);
        Assert.True(green.X - tee.X > 600, $"hole {hole}: tee at {tee.X:0}, green at {green.X:0}");
        Assert.True(Math.Abs(green.Y - tee.Y) < 300, "the hole runs across the page");
        Assert.True(FriedEggPlateRenderer.ArtZone.Contains(tee) && FriedEggPlateRenderer.ArtZone.Contains(green), "tee and green inside the art");
        using var again = r.Render(a);
        using (var x = plate.Art.Encode(SKEncodedImageFormat.Png, 100))
        using (var y = again.Art.Encode(SKEncodedImageFormat.Png, 100))
            Assert.True(x.ToArray().AsSpan().SequenceEqual(y.ToArray()), $"two Fried Egg renders of hole {hole} differ");
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Build_FriedEgg_WritesItsOwnLandscapeFiles()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"illustrations-{Guid.NewGuid():N}");
        try
        {
            var result = HoleIllustrationBuilder.Build(CassimboPath, dir, Options with { Look = IllustrationLook.FriedEgg }, new IllustrationOutputs { Pngs = true }, [5]);
            var png = Assert.Single(result.PngPaths);
            Assert.EndsWith(Path.Combine("Cassimbo - Hole Illustrations (Fried Egg)", "Hole_05 (Fried Egg).png"), png);
            Assert.EndsWith("Cassimbo - Hole Illustrations (Fried Egg).pdf", result.PdfPath);
            using (var img = SKBitmap.Decode(png))
            {
                Assert.Equal((4500, 3000), (img.Width, img.Height));   // 15 × 10 in, landscape
                Assert.Equal(new SKColor(0xf8, 0xe9, 0xb3), img.GetPixel(10, 10));   // yellow paper
            }
            var pdf = Encoding.Latin1.GetString(File.ReadAllBytes(result.PdfPath!));
            Assert.Contains("/MediaBox [0 0 1080 720]", pdf);
            Assert.InRange(new FileInfo(result.PdfPath!).Length, 100_000, 10_000_000);
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    static bool SamePixels(SKImage a, SKImage b)
    {
        using var pa = a.PeekPixels() ?? SKBitmap.FromImage(a).PeekPixels();
        using var pb = b.PeekPixels() ?? SKBitmap.FromImage(b).PeekPixels();
        return pa.GetPixelSpan().SequenceEqual(pb.GetPixelSpan());
    }

    /// <summary>
    /// The Charcoal plate's pale rough band runs from the tees up the line of play to where the fairway starts, and is
    /// left out where water or a green comes first (a carry, or a par 3 with no fairway).
    /// </summary>
    [Fact]
    public void Charcoal_TeeBand_RunsFromTheTeesToTheFairway_NotOverACarry()
    {
        SKPath Rect(float top, float bottom) { var p = new SKPath(); p.AddRect(new SKRect(-30, top, 30, bottom)); return p; }
        var route = new List<SKPoint> { new(0, 1000), new(0, 0) };
        var tees = new List<SKPoint> { new(0, 1000) };
        using var fairway = Rect(0, 500);
        using var none = new SKPath();
        using var band = CharcoalPlateRenderer.TeeBand(route, tees, [fairway], [none], 6, 20, 1, new Random(1));
        Assert.False(band.IsEmpty);
        var b = band.Bounds;
        Assert.InRange(b.Bottom, 995, 1020);                 // from the tee
        Assert.InRange(b.Top, 490, 515);                     // to the fairway's start, overlapping it a little
        Assert.InRange(b.Width, 14, 30);                     // about the band's width, wobbling
        using var water = Rect(700, 750);
        using var overWater = CharcoalPlateRenderer.TeeBand(route, tees, [fairway], [water], 6, 20, 1, new Random(1));
        Assert.True(overWater.IsEmpty, "a band across a carry");
        using var green = Rect(0, 100);
        using var toGreen = CharcoalPlateRenderer.TeeBand(route, tees, [none], [green], 6, 20, 1, new Random(1));
        Assert.True(toGreen.IsEmpty, "a band with no fairway to reach");
    }

    /// <summary>Its own class so it runs beside the rest of the class (see docs/testing.md).</summary>
    [Trait("Area", "Products")]
    public class CharcoalShapes
    {
        /// <summary>
        /// The Charcoal plate draws each of the hole's fairways and greens as its spline outlines it: nothing is cut off
        /// (a cut showed as a straight edge), and nothing is added (a band along the line of play used to be drawn and mown
        /// as fairway where the line cut the corner of a curving fairway, and between the tees and the fairway), and rough rings
        /// them. Cassimbo
        /// hole 7's fairways reach up to 20% of their outline past 75 yds from play, and hole 5 has another hole's fairway by it.
        /// </summary>
        [Trait("Speed", "Slow")]
        [Theory]
        [InlineData(1)]
        [InlineData(5)]
        [InlineData(7)]
        public void Charcoal_FairwaysAndGreensAreTheirTrueShapes(int hole)
        {
            var a = Analyses[hole].Value;
            using var r = new CharcoalPlateRenderer(Options with { Look = IllustrationLook.Charcoal });
            var shapes = new Dictionary<string, SKPath>();
            r.OnShape = (name, path) => shapes[name] = new SKPath(path);
            using var plate = r.Render(a);
            var proj = (CharcoalPlateRenderer.PortraitProjection)plate.Projection;
            foreach (var (name, outlines) in new[] { ("fairway", a.Fairways), ("green", a.Greens) })
            {
                var own = outlines.Where(s => !a.Foreign.Contains(s) && s.Count >= 3 && (name == "green" || CharcoalPlateRenderer.ShowsFairway(s, a.Route))).ToList();
                Assert.NotEmpty(own);
                var drawn = shapes[name];
                // Every point of each outline is inside what is drawn (a point exactly on the edge may test either way).
                foreach (var s in own)
                    foreach (var p in s.Select(proj.Pixel))
                        Assert.True(drawn.Contains(p.X, p.Y) || Enumerable.Range(0, 8).Any(k => drawn.Contains(p.X + 2 * MathF.Cos(k * MathF.PI / 4), p.Y + 2 * MathF.Sin(k * MathF.PI / 4))),
                            $"hole {hole}: a {name} point at ({p.X:0}, {p.Y:0}) is not drawn");
                // And nothing reaches past the outlines.
                var outline = own.SelectMany(s => s.Select(proj.Pixel)).ToList();
                var box = new SKRect(outline.Min(p => p.X) - 2, outline.Min(p => p.Y) - 2, outline.Max(p => p.X) + 2, outline.Max(p => p.Y) + 2);
                Assert.True(box.Contains(drawn.Bounds), $"hole {hole}: the drawn {name} {drawn.Bounds} reaches past its outlines {box}");
            }
            // The turf mass is those shapes and the rough near play, its small gaps closed (4 yds): no band of its own.
            float yard = SKPoint.Distance(proj.Pixel(a.Green), proj.Pixel(a.Green + new Vec2(HoleAnalysis.Yard, 0)));
            // Each part is tested on its own: merging them can fail on the rough's many-sided outline.
            var parts = new[] { "fairway", "green", "rough" }.Select(n => shapes[n]).ToList();
            var rings = parts.Select(p =>
            {
                var ring = new SKPath();
                using var stroke = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 2 * (5 * yard), StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round };
                stroke.GetFillPath(p, ring);
                return ring;
            }).ToList();
            var turf = shapes["turf"];
            var b = turf.Bounds;
            int outside = 0;
            for (float y = b.Top; y < b.Bottom; y += yard)
                for (float x = b.Left; x < b.Right; x += yard)
                    if (turf.Contains(x, y) && !parts.Any(p => p.Contains(x, y)) && !rings.Any(q => q.Contains(x, y))) outside++;
            Assert.True(outside == 0, $"hole {hole}: {outside} sq yd of turf lie over 5 yds from any fairway, green or rough");
            // Rough rings the fairway and green, as on the Charcoal Golf plates, even where the course draws none:
            // nearly all the ground 4 to 8 yds out from them is rough (Cassimbo has no water by these holes).
            var playing = new[] { shapes["fairway"], shapes["green"] };
            SKPath Grown(SKPath p, float yds)
            {
                var g = new SKPath();
                using var stroke = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 2 * (yds * yard), StrokeJoin = SKStrokeJoin.Round };
                stroke.GetFillPath(p, g);
                return g;
            }
            var near = playing.Select(p => Grown(p, 8)).ToList();
            var close = playing.Select(p => Grown(p, 4)).ToList();
            var rough = shapes["rough"];
            int band = 0, inRough = 0;
            var nb = near.Select(p => p.Bounds).Aggregate(SKRect.Union);
            for (float y = nb.Top; y < nb.Bottom; y += yard)
                for (float x = nb.Left; x < nb.Right; x += yard)
                    if (near.Any(p => p.Contains(x, y)) && !close.Any(p => p.Contains(x, y)) && !playing.Any(p => p.Contains(x, y))) { band++; if (rough.Contains(x, y)) inRough++; }
            Assert.True(inRough >= band * 0.9, $"hole {hole}: only {inRough} of {band} sq yd round the fairway and green are rough");
            foreach (var g in rings.Concat(near).Concat(close)) g.Dispose();
            foreach (var path in shapes.Values) path.Dispose();
        }
    }

    /// <summary>Its own class so it runs beside the rest of the class (see docs/testing.md).</summary>
    [Trait("Area", "Products")]
    public class CharcoalRepeat
    {
        /// <summary>
        /// The Charcoal look on a portrait page with the green at the top; every chance it takes is seeded from the hole,
        /// so a render is identical each time and the reroll offset changes it; the title sits inside the margins on the
        /// open side, and every tee set has its ruler.
        /// </summary>
        [Trait("Speed", "Slow")]
        [Fact]
        public void Charcoal_GreenOnTop_SameTwice_RerollChangesIt()
        {
            var a = Analyses[5].Value;
            var o = Options with { Look = IllustrationLook.Charcoal };
            using var r = new CharcoalPlateRenderer(o);
            using var plate = r.Render(a);
            Assert.True(plate.Green.Y < plate.BackTee.Y - 300, $"green at y {plate.Green.Y:0}, back tee at y {plate.BackTee.Y:0}");
            var layout = ((CharcoalPlateRenderer.PortraitProjection)plate.Projection).Layout!;
            Assert.True(layout.Title.Left >= 0 && layout.Title.Right <= CharcoalPlateRenderer.PageWidth && layout.Title.Bottom <= CharcoalPlateRenderer.PageHeight);
            Assert.Equal(a.TeeSets.Select(t => t.Yards).Distinct().Count(), layout.Rulers.Count);
            using var again = r.Render(a);
            Assert.True(SamePixels(plate.Art, again.Art), "two Charcoal renders of hole 5 differ");
            using var other = new CharcoalPlateRenderer(o with { SeedOffset = 1 });
            using var rerolled = other.Render(a);
            Assert.False(SamePixels(plate.Art, rerolled.Art), "the reroll offset changed nothing");
        }
    }

    /// <summary>Its own class so it runs beside the rest of the class (see docs/testing.md).</summary>
    [Trait("Area", "Products")]
    public class CharcoalBuild
    {
        [Trait("Speed", "Slow")]
        [Fact]
        public void Build_Charcoal_WritesItsOwnPortraitFilesAndALayerSheet()
        {
            string dir = Path.Combine(Path.GetTempPath(), $"illustrations-{Guid.NewGuid():N}");
            try
            {
                var result = HoleIllustrationBuilder.Build(CassimboPath, dir, Options with { Look = IllustrationLook.Charcoal },
                    new IllustrationOutputs { Pngs = true, LayerSheets = true }, [5]);
                var png = Assert.Single(result.PngPaths);
                Assert.EndsWith(Path.Combine("Cassimbo - Hole Illustrations (Charcoal)", "Hole_05 (Charcoal).png"), png);
                Assert.EndsWith("Cassimbo - Hole Illustrations (Charcoal).pdf", result.PdfPath);
                using (var img = SKBitmap.Decode(png)) Assert.Equal((5400, 7200), (img.Width, img.Height));   // 18 × 24 in at 300 dpi
                Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(png)!, "Hole_05 (Charcoal) - layers.png")), "layer contact sheet written");
                var pdf = Encoding.Latin1.GetString(File.ReadAllBytes(result.PdfPath!));
                Assert.Contains("/MediaBox [0 0 1296 1728]", pdf);
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }
    }

    /// <summary>The Engraved look: green at the top of a portrait page, and every chance seeded from the hole, so a render is identical each time.</summary>
    [Trait("Speed", "Slow")]
    [Fact]
    public void Engraved_GreenOnTop_AndTheSameTwice()
    {
        var a = Analyses[5].Value;
        using var r = new EngravedPlateRenderer(Options with { Look = IllustrationLook.Engraved });
        using var plate = r.Render(a);
        Assert.True(plate.Green.Y < plate.BackTee.Y - 200, $"green at y {plate.Green.Y:0}, back tee at y {plate.BackTee.Y:0}");
        using var again = r.Render(a);
        Assert.True(SamePixels(plate.Art, again.Art), "two Engraved renders of hole 5 differ");
    }

    /// <summary>
    /// The Engraved plate, to the 4.9 Charcoal standard: each of the hole's fairways and greens drawn as its spline
    /// outlines it, nothing cut off and nothing reaching past; rough the course draws under a tee kept, so the tee pad
    /// sits on it (cutting rough back from the tees lost a long neck of real rough on a tester's course); a pad per tee spot.
    /// </summary>
    [Trait("Speed", "Slow")]
    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(7)]
    public void Engraved_TrueShapes_RoughKeptRoundTheTees(int hole)
    {
        var a = Analyses[hole].Value;
        using var r = new EngravedPlateRenderer(Options with { Look = IllustrationLook.Engraved });
        var shapes = new Dictionary<string, SKPath>();
        r.OnShape = (name, path) => shapes[name] = new SKPath(path);
        using var plate = r.Render(a);
        var proj = (EngravedPlateRenderer.PortraitFit)plate.Projection;
        bool Own(List<Vec2> s) => !a.Foreign.Contains(s) && s.Count >= 3;
        foreach (var (name, outlines) in new[] { ("fairway", a.Fairways), ("green", a.Greens) })
        {
            var own = outlines.Where(s => Own(s) && (name == "green" || CharcoalPlateRenderer.ShowsFairway(s, a.Route))).ToList();
            Assert.NotEmpty(own);
            var drawn = shapes[name];
            foreach (var s in own)
                foreach (var p in s.Select(proj.Pixel))
                    Assert.True(drawn.Contains(p.X, p.Y) || Enumerable.Range(0, 8).Any(k => drawn.Contains(p.X + 2 * MathF.Cos(k * MathF.PI / 4), p.Y + 2 * MathF.Sin(k * MathF.PI / 4))),
                        $"hole {hole}: a {name} point at ({p.X:0}, {p.Y:0}) is not drawn");
            var outline = own.SelectMany(s => s.Select(proj.Pixel)).ToList();
            var box = new SKRect(outline.Min(p => p.X) - 2, outline.Min(p => p.Y) - 2, outline.Max(p => p.X) + 2, outline.Max(p => p.Y) + 2);
            Assert.True(box.Contains(drawn.Bounds), $"hole {hole}: the drawn {name} {drawn.Bounds} reaches past its outlines {box}");
        }
        var spots = new List<Vec2>();
        foreach (var t in a.TeeSets.Select(t => t.Tee))
            if (spots.All(s => Vec2.Distance(s, t) > 4)) spots.Add(t);
        foreach (var tee in spots)
        {
            var p = proj.Pixel(tee);
            Assert.True(shapes["tee pads"].Contains(p.X, p.Y), $"hole {hole}: no tee pad at ({p.X:0}, {p.Y:0})");
            // A tee at least 3 m inside the course's rough (clear of the drawing's 2.5-yd sliver trim) sits on drawn rough.
            bool inRough = a.Rough.Where(Own).Any(s => Geometry.Contains(s, tee) && Enumerable.Range(0, 8).All(k =>
                Geometry.Contains(s, tee + new Vec2(3 * Math.Cos(k * Math.PI / 4), 3 * Math.Sin(k * Math.PI / 4)))));
            if (inRough) Assert.True(shapes["rough"].Contains(p.X, p.Y), $"hole {hole}: the rough under the tee at ({p.X:0}, {p.Y:0}) is not drawn");
        }
        foreach (var path in shapes.Values) path.Dispose();
    }

    /// <summary>
    /// A hole the course file draws no turf for (the Berwick Coast sample has six surface outlines, none on hole 7) still
    /// gets a plate with something on it: its tee pad, its line of play dashed in ink and a ring at the pin. It used to be
    /// a blank page with a cartouche.
    /// </summary>
    [Trait("Speed", "Slow")]
    [Fact]
    public void Engraved_HoleWithNoTurf_DrawsItsTeeAndLineOfPlay()
    {
        var course = Samples.Course("berwick-coast.course");
        var layers = CourseLayers.From(course);
        var a = HoleIllustrationBuilder.Analyze(course, layers, course.Holes.Single(h => h.Number == 7), Options, HoleIllustrationBuilder.YardageFor(Options, new CourseHoles()));
        using var r = new EngravedPlateRenderer(Options with { Look = IllustrationLook.Engraved });
        var shapes = new Dictionary<string, SKPath>();
        r.OnShape = (name, path) => shapes[name] = new SKPath(path);
        using var plate = r.Render(a);
        Assert.True(shapes["turf"].IsEmpty, "this hole was meant to have no turf in the file");
        Assert.False(shapes["tee pads"].IsEmpty);
        var proj = (EngravedPlateRenderer.PortraitFit)plate.Projection;
        using var bmp = SKBitmap.FromImage(plate.Art);
        // Along the line of play, some pixels near each point are dark ink (the dash), far darker than the sandy paper.
        var route = a.Route.Select(proj.Pixel).ToList();
        int inked = 0, tried = 0;
        for (int i = 0; i + 1 < route.Count; i++)
            for (float f = 0.1f; f < 1; f += 0.1f)
            {
                var q = new SKPoint(route[i].X + (route[i + 1].X - route[i].X) * f, route[i].Y + (route[i + 1].Y - route[i].Y) * f);
                tried++;
                bool dark = false;
                for (int d = -40; d <= 40 && !dark; d += 2)
                    for (int e = -3; e <= 3 && !dark; e++)
                    {
                        int x = (int)q.X + e, y = (int)q.Y + d;
                        if (x < 0 || y < 0 || x >= bmp.Width || y >= bmp.Height) continue;
                        var c = bmp.GetPixel(x, y);
                        dark = c.Red + c.Green + c.Blue < 300;
                    }
                if (dark) inked++;
            }
        Assert.True(inked >= tried * 0.8, $"only {inked} of {tried} points on the line of play have ink by them");
        foreach (var path in shapes.Values) path.Dispose();
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Build_Engraved_WritesItsOwnPortraitFiles()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"illustrations-{Guid.NewGuid():N}");
        try
        {
            var result = HoleIllustrationBuilder.Build(CassimboPath, dir, Options with { Look = IllustrationLook.Engraved }, new IllustrationOutputs { Pngs = true }, [5]);
            var png = Assert.Single(result.PngPaths);
            Assert.EndsWith(Path.Combine("Cassimbo - Hole Illustrations (Engraved)", "Hole_05 (Engraved).png"), png);
            Assert.EndsWith("Cassimbo - Hole Illustrations (Engraved).pdf", result.PdfPath);
            using (var img = SKBitmap.Decode(png)) Assert.Equal((3300, 4200), (img.Width, img.Height));   // 11 × 14 in at 300 dpi
            var pdf = Encoding.Latin1.GetString(File.ReadAllBytes(result.PdfPath!));
            Assert.Contains("/MediaBox [0 0 792 1008]", pdf);
            Assert.Contains("Lora", pdf);
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    // ───────── Raynor (5.5) ─────────

    /// <summary>
    /// The Raynor plate: the back tee to the pin runs straight up the centre of the page; every hole on a course shares one
    /// scale (the longest hole's), so the 30-yd squares mean the same on every plate; and a plate redraws the same.
    /// </summary>
    [Trait("Speed", "Slow")]
    [Fact]
    public void Raynor_LineRunsUpTheCentre_OneScaleForTheCourse_SameTwice()
    {
        var opts = Options with { Look = IllustrationLook.Raynor, LongestHoleYards = 600 };
        using var r = new RaynorPlateRenderer(opts);
        var plates = new[] { 1, 5 }.Select(n => r.Render(Analyses[n].Value)).ToList();
        try
        {
            foreach (var plate in plates)
            {
                var a = plate.Analysis;
                var tee = plate.Projection.Page(a.BackTee);
                var pin = plate.Projection.Page(a.Hole.Pins.Count > 0 ? a.Hole.Pins[0] : a.Green);
                Assert.Equal(PlateLayout.PageWidth / 2, tee.X, 0.01f);
                Assert.Equal(PlateLayout.PageWidth / 2, pin.X, 0.01f);
                Assert.True(pin.Y < tee.Y - 50, $"hole {a.Hole.Number}: pin at y {pin.Y:0}, tee at y {tee.Y:0}");
                // The page's yards: tee to pin on the page is their distance at the course's scale.
                double yards = Vec2.Distance(a.BackTee, a.Hole.Pins.Count > 0 ? a.Hole.Pins[0] : a.Green) / HoleAnalysis.Yard;
                Assert.Equal(yards * RaynorPlateRenderer.UnitsPerYard(600), tee.Y - pin.Y, 0.5);
            }
            Assert.Equal(plates[0].UnitsPerYard, plates[1].UnitsPerYard);
            using var again = r.Render(Analyses[5].Value);
            Assert.True(SamePixels(plates[1].Art, again.Art), "two Raynor renders of hole 5 differ");
        }
        finally { foreach (var p in plates) p.Dispose(); }
    }

    /// <summary>
    /// 6.3.0: the Holes card's name goes under "No. N" on a Raynor plate. A blank name prints nothing and leaves the page
    /// as a plate with no name; a name changes only the lettering round the number, above the green.
    /// </summary>
    [Trait("Speed", "Slow")]
    [Fact]
    public void Raynor_HoleNameSitsUnderTheNumber_BlankPrintsNothing()
    {
        using var r = new RaynorPlateRenderer(Options with { Look = IllustrationLook.Raynor, LongestHoleYards = 600 });
        SKBitmap Page(string? name)
        {
            using var plate = r.Render(Analyses[5].Value, name);
            var bmp = new SKBitmap((int)PlateLayout.PageWidth, (int)PlateLayout.PageHeight);
            using var canvas = new SKCanvas(bmp);
            r.DrawPage(canvas, "Cassimbo", plate);
            return bmp;
        }
        using var none = Page(null);
        using var blank = Page("   ");
        using var named = Page("Long Ridge");
        using (var a = SKImage.FromBitmap(none)) using (var b = SKImage.FromBitmap(blank))
            Assert.True(SamePixels(a, b), "a blank hole name changed the Raynor plate");

        // Every changed pixel lies round the number: above the pin, within the name's width of the line.
        using var probe = r.Render(Analyses[5].Value);
        var pin = probe.Projection.Page(probe.Analysis.Hole.Pins.Count > 0 ? probe.Analysis.Hole.Pins[0] : probe.Analysis.Green);
        int changed = 0;
        for (int y = 0; y < none.Height; y++)
            for (int x = 0; x < none.Width; x++)
            {
                if (none.GetPixel(x, y) == named.GetPixel(x, y)) continue;
                changed++;
                Assert.True(y < pin.Y + 4 && Math.Abs(x - pin.X) < 140, $"the hole name changed the page at ({x}, {y}), pin at ({pin.X:0}, {pin.Y:0})");
            }
        Assert.True(changed > 50, "the hole name wasn't drawn");
    }

    [Fact]
    public void Raynor_ScaleFitsTheLongestHole_AndTemplatesComeFromTheHolesCard()
    {
        // The longest hole, its room past the green and the margins fill the page height; a longer course draws smaller.
        Assert.True(RaynorPlateRenderer.UnitsPerYard(650) < RaynorPlateRenderer.UnitsPerYard(450));
        Assert.True(650 * RaynorPlateRenderer.UnitsPerYard(650) < PlateLayout.PageHeight * 0.8);

        var holes = new CourseHoles();
        holes.Entry(3).Template = "  Redan ";
        holes.Entry(4).Name = "Long";
        using var r = new RaynorPlateRenderer(Options with { Look = IllustrationLook.Raynor, Holes = holes, TemplateNames = new Dictionary<int, string> { [7] = "Eden" } });
        Assert.Equal("Redan", r.TemplateOf(3));
        Assert.Null(r.TemplateOf(4));
        Assert.Equal("Eden", r.TemplateOf(7));

        // Holes.json keeps the template beside the name.
        string dir = Path.Combine(Path.GetTempPath(), $"holes-template-{Guid.NewGuid():N}");
        try
        {
            CourseHolesFile.Save(dir, holes);
            Assert.Equal("Redan", CourseHolesFile.Load(dir).TemplateOf(3));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    /// <summary>Its own class so it runs beside the rest of the class (see docs/testing.md).</summary>
    [Trait("Area", "Products")]
    public class RaynorBuild
    {
        [Trait("Speed", "Slow")]
        [Fact]
        public void Build_Raynor_WritesItsOwnFiles_ScaledToTheCoursesLongestHole()
        {
            string dir = Path.Combine(Path.GetTempPath(), $"illustrations-raynor-{Guid.NewGuid():N}");
            try
            {
                var log = new LogLines();
                var result = HoleIllustrationBuilder.Build(CassimboPath, dir, Options with { Look = IllustrationLook.Raynor },
                    new IllustrationOutputs { Pdf = true, Pngs = true }, [5], log);
                Assert.EndsWith("Hole Illustrations (Raynor).pdf", result.PdfPath);
                Assert.EndsWith("Hole_05 (Raynor).png", Assert.Single(result.PngPaths));
                int longest = Samples.Cassimbo.Holes.Max(h => (int)Math.Round(h.TeeSetLength(Math.Max(0, h.Tees.Count - 1)) / HoleAnalysis.Yard));
                Assert.Contains(log.Lines, l => l.Contains($"ruler to {longest} yds"));
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }
    }

    /// <summary>
    /// Every look draws the hole the right way round: a point on the player's right lands right of the line on the
    /// Raynor, Field Guide, Trent Jones, Stone Eagle, Shackelford and Hazards Book plates, as on the watercolour plate (5.5.0 Raynor plates were mirrored).
    /// </summary>
    [Trait("Speed", "Slow")]
    [Fact]
    public void OwnProjections_KeepThePlayersRightOnTheRight()
    {
        var a = Analyses[5].Value;
        var water = (PlateProjection)Hole5.Value.Projection;
        var mid = a.BackTee + (a.Green - a.BackTee) * 0.5;
        var fwd = (a.Green - a.BackTee).Normalized();
        var side = new Vec2(fwd.Z, -fwd.X) * 30;
        // Which side is the player's right, as the watercolour plate draws it.
        var right = water.Page(mid + side).X > water.Page(mid).X ? side : side * -1;
        using var raynor = new RaynorPlateRenderer(Options with { Look = IllustrationLook.Raynor, LongestHoleYards = 600 });
        using var guide = new FieldGuidePlateRenderer(Options with { Look = IllustrationLook.FieldGuide });
        using var jones = new TrentJonesPlateRenderer(Options with { Look = IllustrationLook.TrentJones });
        using var eagle = new StoneEaglePlateRenderer(Options with { Look = IllustrationLook.StoneEagle });
        using var sheet = new ShackelfordPlateRenderer(Options with { Look = IllustrationLook.Shackelford });
        using var pen = new HazardsBookPlateRenderer(Options with { Look = IllustrationLook.HazardsBook });
        foreach (IPlateRenderer r in new IPlateRenderer[] { raynor, guide, jones, eagle, sheet, pen })
        {
            using var plate = r.Render(a);
            Assert.True(plate.Projection.Page(mid + right).X > plate.Projection.Page(mid).X, $"{r.GetType().Name} draws the hole mirrored");
        }
    }

    // ───────── Field Guide (5.5) ─────────

    /// <summary>
    /// The Field Guide plate: play straight up the page with the pin above the back tee, the hole fitted inside the map
    /// above the title panel, contours drawn, and the same pixels twice.
    /// </summary>
    [Trait("Speed", "Slow")]
    [Fact]
    public void FieldGuide_PlayRunsUpTheMap_ContoursDrawn_SameTwice()
    {
        var a = Analyses[5].Value;
        using var r = new FieldGuidePlateRenderer(Options with { Look = IllustrationLook.FieldGuide });
        using var plate = r.Render(a);
        var tee = plate.Projection.Page(a.BackTee);
        var pin = plate.Projection.Page(a.Hole.Pins.Count > 0 ? a.Hole.Pins[0] : a.Green);
        Assert.Equal(tee.X, pin.X, 0.01f);
        Assert.True(pin.Y < tee.Y - 200, $"pin at y {pin.Y:0}, tee at y {tee.Y:0}");
        Assert.True(tee.Y < FieldGuidePlateRenderer.MapBottom && pin.Y > 0, "the hole runs off the map");
        // Contour tan shows somewhere off the hole.
        int tan = 0;
        using (var bmp = SKBitmap.FromImage(plate.Art))
            for (int y = 0; y < (int)(FieldGuidePlateRenderer.MapBottom * 3); y += 4)
                for (int x = 0; x < bmp.Width; x += 4)
                {
                    var col = bmp.GetPixel(x, y);
                    if (col.Red > col.Blue + 40 && col.Red < 225) tan++;
                }
        Assert.True(tan > 500, $"only {tan} contour pixels");
        using var again = r.Render(a);
        Assert.True(SamePixels(plate.Art, again.Art), "two Field Guide renders of hole 5 differ");
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Build_FieldGuide_WritesItsOwnFiles()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"illustrations-fieldguide-{Guid.NewGuid():N}");
        try
        {
            var result = HoleIllustrationBuilder.Build(CassimboPath, dir, Options with { Look = IllustrationLook.FieldGuide },
                new IllustrationOutputs { Pdf = true, Pngs = true }, [5]);
            Assert.EndsWith("Hole Illustrations (Field Guide).pdf", result.PdfPath);
            Assert.EndsWith("Hole_05 (Field Guide).png", Assert.Single(result.PngPaths));
            Assert.True(new FileInfo(result.PdfPath!).Length > 10_000);
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    // ───────── Oblique ─────────

    /// <summary>Its own class so it runs beside the rest (see docs/testing.md).</summary>
    [Trait("Area", "Products")]
    public class ObliqueLook
    {
        static readonly IllustrationOptions Oblique = Options with { Look = IllustrationLook.Oblique };

        /// <summary>
        /// The hole runs up the page from a corner by the tee, on the page, with the player's right on the right; the green
        /// is painted pale where the projection says it is, off the paper's colour, and a second render has the same pixels.
        /// </summary>
        [Trait("Speed", "Slow")]
        [Fact]
        public void Hole_RunsUpThePage_RightWayRound_SameTwice()
        {
            var a = Analyses[5].Value;
            using var r = new ObliquePlateRenderer(Oblique);
            using var plate = r.Render(a);
            var tee = plate.BackTee; var green = plate.Green;
            Assert.True(green.Y < tee.Y - 200, $"green at y {green.Y:0}, tee at y {tee.Y:0}");
            var page = new SKRect(0, 0, ObliquePlateRenderer.PageWidth, ObliquePlateRenderer.PageHeight);
            Assert.True(page.Contains(tee) && page.Contains(green), "the hole runs off the page");
            bool fromLeft = ((ObliquePlateRenderer.ObliqueProjection)plate.Projection).Scene.FromLeft;
            Assert.Equal(fromLeft, green.X < tee.X);   // looking across the line from the left, the far end leans left

            var mid = a.BackTee + (a.Green - a.BackTee) * 0.5;
            var right = new Vec2(a.Forward.Z, -a.Forward.X) * 30;
            Assert.True(plate.Projection.Page(mid + right).X > plate.Projection.Page(mid).X, "the hole is drawn mirrored");

            var px = plate.Projection.Pixel(a.Green);
            using (var bmp = SKBitmap.FromImage(plate.Art))
            {
                var c = bmp.GetPixel((int)px.X + 12, (int)px.Y + 12);
                Assert.True(c.Green > c.Blue + 25, $"no green at the green: {c}");
            }
            using var again = r.Render(a);
            Assert.True(SamePixels(plate.Art, again.Art), "two oblique renders of hole 5 differ");
        }
    }

    [Trait("Area", "Products")]
    public class ObliqueBuild
    {
        /// <summary>The build writes the look's own files; the PDF's words are type, with the hazard carries, tee yards and credits on it.</summary>
        [Trait("Speed", "Slow")]
        [Fact]
        public void Build_Oblique_WritesItsOwnFiles_WithTheNumbersAsType()
        {
            string dir = Path.Combine(Path.GetTempPath(), $"illustrations-oblique-{Guid.NewGuid():N}");
            try
            {
                var result = HoleIllustrationBuilder.Build(CassimboPath, dir, Options with { Look = IllustrationLook.Oblique },
                    new IllustrationOutputs { Pdf = true, Pngs = true }, [1]);
                Assert.EndsWith("Hole Illustrations (Oblique).pdf", result.PdfPath);
                var png = SKBitmap.DecodeBounds(Assert.Single(result.PngPaths));
                Assert.Equal((4500, 3000), (png.Width, png.Height));
                Assert.EndsWith("Hole_01 (Oblique).png", result.PngPaths[0]);
                using var pdf = UglyToad.PdfPig.PdfDocument.Open(result.PdfPath!);
                string text = string.Concat(pdf.GetPage(1).Text.Where(c => !char.IsWhiteSpace(c)));
                // The tees, the fairway bunkers' carry from the back tee (272), the green, the designer and the studio's note.
                foreach (string s in new[] { "374", "365", "361", "360", "272", "front355", "Par4", "DesignedbyTestDesigner", "AlexFleming" })
                    Assert.Contains(s, text);
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        /// <summary>A par 3 over a pond: the water lies flat, whatever the ground under it does.</summary>
        [Trait("Speed", "Slow")]
        [Fact]
        public void Water_LiesFlat_AtItsShore()
        {
            var course = CourseFile.Load(Path.Combine(TestPaths.RepoRoot, "samples", "fixtures", "features.course")).ReadModel();
            var options = Options with { Look = IllustrationLook.Oblique };
            var a = HoleIllustrationBuilder.Analyze(course, CourseLayers.From(course), course.Holes.Single(h => h.Number == 2), options,
                HoleIllustrationBuilder.YardageFor(options, new CourseHoles()));
            var scene = new ObliqueScene(a, null, new SKRect(50, 54, 1450, 946));
            var heights = new List<float>();
            for (double v = 0; v < scene.Green.V; v += 1)
                // Clear of the banks, where the level eases into the ground.
                if (new[] { -3, 0, 3 }.All(d => scene.SurfaceAt(0, v + d) == Ground.Water)) heights.Add(scene.HeightAt(0, v));
            Assert.True(heights.Count > 10, "the line of play crosses the pond");
            Assert.InRange(heights.Max() - heights.Min(), 0, 0.01);
        }
    }

    // ───────── Trent Jones ─────────

    /// <summary>Its own class so it runs beside the rest of the class (see docs/testing.md).</summary>
    [Trait("Area", "Products")]
    public class TrentJones
    {
        static readonly IllustrationOptions Jones = Options with { Look = IllustrationLook.TrentJones };

        /// <summary>
        /// The tone is the drawing: charcoal against the turf, a grey fairway, a bare-paper green and tee; the hole stands
        /// straight up the strip, and a plate renders the same twice.
        /// </summary>
        [Trait("Speed", "Slow")]
        [Fact]
        public void Plate_IsCharcoalRoundGreyTurfAndBarePaper_SameTwice()
        {
            var a = Analyses[1].Value;
            using var r = new TrentJonesPlateRenderer(Jones);
            using var plate = r.Render(a);
            var proj = (TrentJonesPlateRenderer.StripProjection)plate.Projection;
            Assert.Equal((proj.Width, proj.Height), (plate.Art.Width, plate.Art.Height));
            var tee = proj.Page(a.BackTee); var green = proj.Page(a.Green);
            Assert.Equal(tee.X, green.X, 0.01f);
            Assert.True(TrentJonesPlateRenderer.Strip.Contains(tee) && TrentJonesPlateRenderer.Strip.Contains(green) && green.Y < tee.Y, "the hole runs up the strip");

            // Median darkness of the ground at least 2 m inside or 4 to 10 m outside an outline.
            double Median(IEnumerable<Vec2> points)
            {
                var d = points.Select(p => proj.Pixel(p)).Where(p => p.X >= 0 && p.Y >= 0 && p.X < proj.Width && p.Y < proj.Height)
                    .Select(p => (double)plate.Darkness((int)p.X, (int)p.Y)).Order().ToList();
                Assert.True(d.Count > 50, $"only {d.Count} points");
                return d[d.Count / 2];
            }
            List<Vec2> Grid(List<Vec2> ring, double pad)
            {
                var pts = new List<Vec2>();
                for (double x = ring.Min(p => p.X) - pad; x <= ring.Max(p => p.X) + pad; x += 1)
                    for (double z = ring.Min(p => p.Z) - pad; z <= ring.Max(p => p.Z) + pad; z += 1) pts.Add(new Vec2(x, z));
                return pts;
            }
            var fairway = a.Fairways.Where(f => !a.Foreign.Contains(f)).MaxBy(Geometry.Area)!;
            bool Bare(Vec2 p) => a.Fairways.Concat(a.Greens).Concat(a.Bunkers).Concat(a.Outcrops).All(s => !Geometry.Contains(s, p));
            var others = a.Greens.Concat(a.Bunkers).Concat(a.Outcrops).ToList();
            double paper = Median(Grid(a.GreenOutline!, 0).Where(p => Geometry.Contains(a.GreenOutline!, p)));
            double turf = Median(Grid(fairway, 0).Where(p => Geometry.Contains(fairway, p) && others.All(s => !Geometry.Contains(s, p))));
            double rough = Median(Grid(fairway, 10).Where(p => Bare(p) && fairway.Min(q => Vec2.Distance(p, q)) is > 4 and < 10));
            Assert.True(paper < turf - 0.15 && turf < rough - 0.15, $"green {paper:0.00}, fairway {turf:0.00}, rough {rough:0.00}");

            using var again = r.Render(a);
            Assert.True(SamePixels(plate.Art, again.Art), "two Trent Jones renders of hole 1 differ");
        }

        /// <summary>Water is a pale wash with ripples, not charcoal: hole 2 of the features course carries a pond.</summary>
        [Trait("Speed", "Slow")]
        [Fact]
        public void Water_IsPalerThanTheCharcoalRoundIt()
        {
            var course = CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", "features.course")).ReadModel();
            var hole = course.Holes.Single(h => h.Number == 2);
            var a = HoleIllustrationBuilder.Analyze(course, CourseLayers.From(course), hole, Jones, HoleIllustrationBuilder.YardageFor(Jones, new CourseHoles()));
            using var r = new TrentJonesPlateRenderer(Jones);
            using var plate = r.Render(a);
            var shore = Assert.Single(a.WaterBodies)[0];
            var centre = new Vec2(shore.Average(p => p.X), shore.Average(p => p.Z));
            double At(IEnumerable<Vec2> ps) => ps.Select(plate.Projection.Pixel).Average(p => plate.Darkness((int)p.X, (int)p.Y));
            double pond = At(shore.Select(p => centre + (p - centre) * 0.6)), bank = At(shore.Select(p => centre + (p - centre) * 1.12));
            Assert.True(pond < bank - 0.2, $"pond {pond:0.00}, bank {bank:0.00}");
        }

        /// <summary>The scale's top number is the straight distance its line sits at, so it agrees with the 50-yard marks.</summary>
        [Fact]
        public void ScaleYards_IsTheStraightDistanceUpTheStrip()
        {
            var a = Analyses[5].Value;
            var pin = a.Hole.Pins.Count > 0 ? a.Hole.Pins[0] : a.Green;
            var proj = new TrentJonesPlateRenderer.StripProjection(a.BackTee, a.Green, a.Route);
            double up = (proj.Pixel(a.BackTee).Y - proj.Pixel(pin).Y) / proj.PixelsPerYard;
            Assert.InRange(TrentJonesPlateRenderer.ScaleYards(a), up - 0.6, up + 0.6);
        }

        /// <summary>
        /// On a plain 60-yard-wide fairway: "A" drives nearest the pin, "C" as far to the side, "B" shorter with a lay-up; all
        /// land on the fairway. A par 3, or a hole with no fairway, is one line to the pin.
        /// </summary>
        [Fact]
        public void LinesOfPlay_OffersThreeWaysOnAWideFairway()
        {
            static double Wide(double u, double v) => v is < 150 or > 390 ? 0 : Math.Max(0, 30 - Math.Abs(u));
            var lines = TrentJonesPlateRenderer.LinesOfPlay(4, (0, 420), -40, 40, Wide);
            Assert.Equal(["A", "C", "B"], lines.Select(l => l.Letter));
            Assert.All(lines, l =>
            {
                Assert.Equal((0, 0), l.Stops[0]); Assert.Equal((0, 420), l.Stops[^1]);
                Assert.All(l.Stops.Skip(1).SkipLast(1), s => Assert.True(Wide(s.U, s.V) >= 7));
            });
            double Drive(int i) => Math.Sqrt(Math.Pow(lines[i].Stops[1].U, 2) + Math.Pow(lines[i].Stops[1].V, 2));
            Assert.InRange(Drive(0), 278, TrentJonesPlateRenderer.DriveYards);
            Assert.True(Drive(2) <= TrentJonesPlateRenderer.DriveYards - 48);
            Assert.True(Math.Abs(lines[1].Stops[1].U - lines[0].Stops[1].U) > 15, "C is played to another side");
            Assert.Equal(4, lines[2].Stops.Count);   // tee, drive, lay-up, pin
            Assert.Equal(2, Assert.Single(TrentJonesPlateRenderer.LinesOfPlay(3, (0, 180), -40, 40, Wide)).Stops.Count);
            Assert.Equal("", Assert.Single(TrentJonesPlateRenderer.LinesOfPlay(4, (0, 420), -40, 40, (_, _) => 0)).Letter);
        }

        [Trait("Speed", "Slow")]
        [Fact]
        public void Build_WritesItsOwnTallPages()
        {
            string dir = Path.Combine(Path.GetTempPath(), $"illustrations-trentjones-{Guid.NewGuid():N}");
            try
            {
                var result = HoleIllustrationBuilder.Build(CassimboPath, dir, Jones, new IllustrationOutputs { Pdf = true, Pngs = true }, [5]);
                Assert.EndsWith("Hole Illustrations (Trent Jones).pdf", result.PdfPath);
                var png = Assert.Single(result.PngPaths);
                Assert.EndsWith("Hole_05 (Trent Jones).png", png);
                using (var img = SKBitmap.Decode(png)) Assert.Equal((1650, 3300), (img.Width, img.Height));
                Assert.InRange(new FileInfo(result.PdfPath!).Length, 100_000, 8_000_000);
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }
    }

    // ───────── Shackelford ─────────

    /// <summary>Its own class so it runs beside the rest of the class (see docs/testing.md).</summary>
    [Trait("Area", "Products")]
    public class Shackelford
    {
        static readonly IllustrationOptions Sheet = Options with { Look = IllustrationLook.Shackelford };

        static HoleAnalysis Feature(int hole)
        {
            var course = CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", "features.course")).ReadModel();
            return HoleIllustrationBuilder.Analyze(course, CourseLayers.From(course), course.Holes.Single(h => h.Number == hole), Sheet, HoleIllustrationBuilder.YardageFor(Sheet, new CourseHoles()));
        }

        /// <summary>The hole runs up the squares with its green's plan beside it, or above it on a par 3; the same pixels twice.</summary>
        [Trait("Speed", "Slow")]
        [Theory]
        [InlineData(1, false)]
        [InlineData(2, true)]
        [InlineData(3, false)]
        public void Sheet_PutsThePlanClearOfTheHole_SameTwice(int hole, bool above)
        {
            var a = Feature(hole);
            using var r = new ShackelfordPlateRenderer(Sheet);
            using var plate = r.Render(a);
            var layout = Assert.IsType<ShackelfordLayout>(plate.Projection);
            var (tee, green) = (layout.Page(a.BackTee), layout.Page(a.Green));
            Assert.Equal(above, layout.PlanAbove);
            Assert.True(layout.Grid.Contains(tee) && layout.Grid.Contains(green) && green.Y < tee.Y, $"tee {tee}, green {green}");
            // Ten yards to a square.
            Assert.Equal(Vec2.Distance(a.BackTee, a.Green) / HoleAnalysis.Yard / 10 * layout.Square, tee.Y - green.Y, 1f);
            var ring = a.GreenOutline!.Select(layout.Page).ToList();
            Assert.All(ring, p => Assert.False(layout.Plan.Contains(p)));
            Assert.True(above ? layout.Plan.Bottom < ring.Min(p => p.Y) : layout.Plan.Left > ring.Max(p => p.X), $"plan {layout.Plan}");
            Assert.All(layout.Words, w => Assert.InRange(w.X, 0, ShackelfordPlateRenderer.PageW));
            using var again = r.Render(a);
            Assert.True(SamePixels(plate.Art, again.Art), $"two Shackelford renders of hole {hole} differ");
        }

        /// <summary>The pins' yards on a par 3 are measured from each tee to the hole location in the course file.</summary>
        [Trait("Speed", "Slow")]
        [Fact]
        public void Par3_GivesEachPinsYardsFromTheTees()
        {
            var a = Feature(2);
            using var r = new ShackelfordPlateRenderer(Sheet);
            using var plate = r.Render(a);
            var words = ((ShackelfordLayout)plate.Projection).Words;
            var back = a.TeeSets[^1];
            foreach (var pin in a.Hole.Pins)
                Assert.Contains(words, w => w.Text.StartsWith($"{Math.Round(Vec2.Distance(back.Tee, pin) / HoleAnalysis.Yard)} yds from {back.Name}"));
        }

        /// <summary>The designer's own A to D replace the worked-out points, each at its true yardage; other holes keep theirs.</summary>
        [Trait("Speed", "Slow")]
        [Fact]
        public void PlacedPoints_ReplaceTheWorkedOutOnes()
        {
            var a = Feature(1);
            var fwd = (a.Green - a.BackTee).Normalized();
            var mark = new KeyMark("B", a.BackTee + fwd * (250 * HoleAnalysis.Yard));
            List<Word> Words(IReadOnlyDictionary<int, IReadOnlyList<KeyMark>> marks)
            {
                using var r = new ShackelfordPlateRenderer(Sheet with { KeyPoints = marks });
                using var plate = r.Render(a);
                return ((ShackelfordLayout)plate.Projection).Words.ToList();
            }
            var placed = Words(new Dictionary<int, IReadOnlyList<KeyMark>> { [1] = [mark] });
            Assert.Contains(placed, w => w.Text.StartsWith("250 yds from the tee, leaves 170"));
            Assert.Contains(placed, w => w.Text == "B");
            Assert.DoesNotContain(placed, w => w.Text == "A" || w.Text.StartsWith("Points worked out"));

            var other = Words(new Dictionary<int, IReadOnlyList<KeyMark>> { [3] = [mark] });
            Assert.Contains(other, w => w.Text == "A");
            Assert.Contains(other, w => w.Text.StartsWith("Points worked out"));
        }

        /// <summary>The marks are the ones saved with View from the tee, without its pins.</summary>
        [Fact]
        public void PlacedKeyPoints_AreTheTeeViewsLetters()
        {
            string dir = Path.Combine(Path.GetTempPath(), $"illustrations-marks-{Guid.NewGuid():N}");
            try
            {
                Assert.Empty(HoleIllustrationBuilder.PlacedKeyPoints(dir));
                new TeeView.TeeViewFile { Marks = [new(4, "B", 3, 4), new(4, "1", 9, 9), new(4, "A", 1, 2), new(7, "2", 5, 5)] }.Save(dir);
                var marks = Assert.Single(HoleIllustrationBuilder.PlacedKeyPoints(dir));
                Assert.Equal(4, marks.Key);
                Assert.Equal([new KeyMark("A", new Vec2(1, 2)), new KeyMark("B", new Vec2(3, 4))], marks.Value);
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        [Trait("Speed", "Slow")]
        [Fact]
        public void Build_WritesItsOwnFiles()
        {
            string dir = Path.Combine(Path.GetTempPath(), $"illustrations-shackelford-{Guid.NewGuid():N}");
            try
            {
                var result = HoleIllustrationBuilder.Build(CassimboPath, dir, Sheet, new IllustrationOutputs { Pdf = true, Pngs = true }, [5]);
                Assert.EndsWith("Hole Illustrations (Shackelford).pdf", result.PdfPath);
                string png = Assert.Single(result.PngPaths);
                Assert.EndsWith("Hole_05 (Shackelford).png", png);
                using (var img = SKBitmap.Decode(png)) Assert.Equal((3300, 5100), (img.Width, img.Height));
                Assert.InRange(new FileInfo(result.PdfPath!).Length, 100_000, 8_000_000);
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }
    }

    // ───────── Stone Eagle ─────────

    /// <summary>Its own class so it runs beside the rest of the class (see docs/testing.md).</summary>
    [Trait("Area", "Products")]
    public class StoneEagle
    {
        static readonly IllustrationOptions Eagle = Options with { Look = IllustrationLook.StoneEagle };

        static HoleAnalysis Feature(int hole)
        {
            var course = CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", "features.course")).ReadModel();
            return HoleIllustrationBuilder.Analyze(course, CourseLayers.From(course), course.Holes.Single(h => h.Number == hole), Eagle, HoleIllustrationBuilder.YardageFor(Eagle, new CourseHoles()));
        }

        /// <summary>The median colour at world points that land on the art.</summary>
        static (double R, double G, double B) Colour(SKBitmap art, Plate plate, IEnumerable<Vec2> points)
        {
            var px = points.Select(plate.Projection.Pixel).Where(p => p.X >= 0 && p.Y >= 0 && p.X < art.Width && p.Y < art.Height).Select(p => art.GetPixel((int)p.X, (int)p.Y)).ToList();
            Assert.True(px.Count > 30, $"only {px.Count} points");
            double Mid(Func<SKColor, byte> part) => px.Select(p => (double)part(p)).Order().ElementAt(px.Count / 2);
            return (Mid(p => p.Red), Mid(p => p.Green), Mid(p => p.Blue));
        }

        static List<Vec2> Inside(List<Vec2> ring, double step = 1)
        {
            var pts = new List<Vec2>();
            for (double x = ring.Min(p => p.X); x <= ring.Max(p => p.X); x += step)
                for (double z = ring.Min(p => p.Z); z <= ring.Max(p => p.Z); z += step)
                    if (Geometry.Contains(ring, new Vec2(x, z))) pts.Add(new Vec2(x, z));
            return pts;
        }

        /// <summary>
        /// The hole stands up the page above the caption: a green fairway, a yellower green than that, paper at the edges,
        /// and the same pixels twice.
        /// </summary>
        [Trait("Speed", "Slow")]
        [Fact]
        public void Plate_IsAGreenHoleOnPaper_SameTwice()
        {
            var a = Analyses[1].Value;
            using var r = new StoneEaglePlateRenderer(Eagle);
            using var plate = r.Render(a);
            var tee = plate.BackTee; var green = plate.Green;
            Assert.Equal(tee.X, green.X, 0.01f);
            Assert.True(green.Y > 0 && green.Y < tee.Y && tee.Y < StoneEaglePlateRenderer.ArtHeight, "the hole runs up the art");

            using var art = SKBitmap.FromImage(plate.Art);
            var others = a.Greens.Concat(a.Bunkers).Concat(a.Outcrops).ToList();
            var fairway = a.Fairways.Where(f => !a.Foreign.Contains(f)).MaxBy(Geometry.Area)!;
            var turf = Colour(art, plate, Inside(fairway).Where(p => others.All(s => !Geometry.Contains(s, p))));
            var putting = Colour(art, plate, Inside(a.GreenOutline!));
            Assert.True(turf.G > turf.R + 20 && turf.G > turf.B + 20, $"fairway {turf}");
            Assert.True(putting.R - putting.G > turf.R - turf.G + 12 && putting.B < turf.B - 50, $"green {putting}, fairway {turf}");
            foreach (var (x, y) in new[] { (4, 4), (art.Width - 5, 4), (4, art.Height - 5), (art.Width - 5, art.Height - 5) })
            {
                var c = art.GetPixel(x, y);
                Assert.True(c.Red > 248 && c.Green > 245 && c.Blue is > 225 and < 243, $"paper at {x}, {y}: {c}");
            }

            using var again = r.Render(a);
            Assert.True(SamePixels(plate.Art, again.Art), "two Stone Eagle renders of hole 1 differ");
        }

        /// <summary>The rough is painted paler and yellower than the fairway cut out of it (Alex's choice, 25 Dec 2026).</summary>
        [Trait("Speed", "Slow")]
        [Fact]
        public void Rough_IsPalerThanTheFairway()
        {
            // A 30 m fairway in 90 m of rough, on hole 1 of the features course.
            var a = Feature(1);
            var fwd = (a.Green - a.BackTee).Normalized(); var side = new Vec2(fwd.Z, -fwd.X);
            double length = Vec2.Distance(a.BackTee, a.Green);
            List<Vec2> Strip(double half, double from, double to) =>
                [a.BackTee + fwd * from - side * half, a.BackTee + fwd * from + side * half, a.BackTee + fwd * to + side * half, a.BackTee + fwd * to - side * half];
            var b = With(a, fairways: [Strip(15, 90, length - 40)], rough: [Strip(45, 20, length - 30)]);
            using var r = new StoneEaglePlateRenderer(Eagle);
            using var plate = r.Render(b);
            using var art = SKBitmap.FromImage(plate.Art);
            IEnumerable<Vec2> Along(double near, double far) =>
                from v in Enumerable.Range(0, (int)(length - 160)) from u in new[] { -1, 1 } from w in new[] { near, (near + far) / 2, far } select a.BackTee + fwd * (105 + v) + side * (u * w);
            bool Clear(Vec2 p) => a.Bunkers.All(s => !Geometry.Contains(s, p));
            var turf = Colour(art, plate, Along(1, 8).Where(Clear)); var rough = Colour(art, plate, Along(20, 26).Where(Clear));
            Assert.True(rough.R > turf.R + 12, $"rough {rough}, fairway {turf}");
        }

        internal static HoleAnalysis With(HoleAnalysis a, IReadOnlyList<List<Vec2>> fairways, IReadOnlyList<List<Vec2>> rough, IReadOnlyList<List<Vec2>>? bunkers = null) => new()
        {
            Hole = a.Hole, Route = a.Route, BackTee = a.BackTee, Green = a.Green, Forward = a.Forward, RotationDegrees = a.RotationDegrees, Window = a.Window, TeeSets = a.TeeSets,
            Fairways = fairways, Rough = rough, Greens = a.Greens, GreenOutline = a.GreenOutline, Bunkers = bunkers ?? a.Bunkers, Water = a.Water, WaterBodies = a.WaterBodies, Paths = a.Paths,
            Scrub = a.Scrub, Trees = a.Trees, Rocks = a.Rocks, Vegetation = a.Vegetation, Outcrops = a.Outcrops, Field = a.Field, GreenHeightMetres = a.GreenHeightMetres,
            InPlay = a.InPlay, Foreign = a.Foreign, AimPoints = a.AimPoints, BunkerLabels = a.BunkerLabels, Diagnostics = a.Diagnostics, Widths = a.Widths, Spots = a.Spots,
            GreenDepthYards = a.GreenDepthYards, GreenFrontYards = a.GreenFrontYards, GreenBackYards = a.GreenBackYards,
        };

        /// <summary>The pond short of hole 2's green is blue, though the course the look was drawn on has no water.</summary>
        [Trait("Speed", "Slow")]
        [Fact]
        public void Water_IsBlue()
        {
            var a = Feature(2);
            using var r = new StoneEaglePlateRenderer(Eagle);
            using var plate = r.Render(a);
            using var art = SKBitmap.FromImage(plate.Art);
            var pond = Colour(art, plate, Inside(Assert.Single(a.WaterBodies)[0], 0.5));
            Assert.True(pond.B > pond.R + 20, $"pond {pond}");
        }

        /// <summary>Only rocks that show are drawn: an outcrop with no placed rock on it (scrub in the fairway) brings no boulders.</summary>
        [Fact]
        public void ShowingRocks_LeavesOutSunkRocksAndScrub()
        {
            var a = Analyses[5].Value;
            var (rocks, outcrops) = StoneEaglePlateRenderer.ShowingRocks(a);
            Assert.All(rocks, r => Assert.Contains(r, a.Rocks));
            Assert.All(outcrops, o => Assert.Contains(rocks, r => Geometry.Contains(o, r.Position) || o.Min(p => Vec2.Distance(p, r.Position)) < 6));
            Assert.All(a.Rocks.Except(rocks), r => Assert.DoesNotContain(a.Outcrops, o => Geometry.Contains(o, r.Position)));
        }

        [Trait("Speed", "Slow")]
        [Fact]
        public void Build_WritesItsOwnFiles()
        {
            string dir = Path.Combine(Path.GetTempPath(), $"illustrations-stoneeagle-{Guid.NewGuid():N}");
            try
            {
                var result = HoleIllustrationBuilder.Build(CassimboPath, dir, Eagle, new IllustrationOutputs { Pdf = true, Pngs = true }, [5]);
                Assert.EndsWith("Hole Illustrations (Stone Eagle).pdf", result.PdfPath);
                var png = Assert.Single(result.PngPaths);
                Assert.EndsWith("Hole_05 (Stone Eagle).png", png);
                using (var img = SKBitmap.Decode(png)) Assert.Equal((2550, 3300), (img.Width, img.Height));
                Assert.InRange(new FileInfo(result.PdfPath!).Length, 100_000, 8_000_000);
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }
    }

    // ───────── Hazards Book ─────────

    /// <summary>Its own class so it runs beside the rest of the class (see docs/testing.md).</summary>
    [Trait("Area", "Products")]
    public class HazardsBook
    {
        static readonly IllustrationOptions Pen = Options with { Look = IllustrationLook.HazardsBook };

        static HoleAnalysis Feature(int hole)
        {
            var course = CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "..", "fixtures", "features.course")).ReadModel();
            return HoleIllustrationBuilder.Analyze(course, CourseLayers.From(course), course.Holes.Single(h => h.Number == hole), Pen, HoleIllustrationBuilder.YardageFor(Pen, new CourseHoles()));
        }

        /// <summary>The share of the art that is ink, over the pixels under the given world points and 2 px either side.</summary>
        static double Inked(Plate plate, IEnumerable<Vec2> points)
        {
            int on = 0, n = 0;
            foreach (var p in points.Select(plate.Projection.Pixel))
                for (int dy = -2; dy <= 2; dy++)
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        int x = (int)p.X + dx, y = (int)p.Y + dy;
                        if (x < 0 || y < 0 || x >= plate.Art.Width || y >= plate.Art.Height) continue;
                        n++; if (plate.Darkness(x, y) > 0.5f) on++;
                    }
            Assert.True(n > 500, $"only {n} pixels");
            return (double)on / n;
        }

        /// <summary>A straight hole with a 30-yard fairway: points so far up it and so far to each side, in yards.</summary>
        static (HoleAnalysis Hole, Func<double, double, Vec2> At, double Length) Straight(params (double U0, double U1, double V0, double V1)[] bunkers)
        {
            var a = Feature(1);
            var up = (a.Green - a.BackTee).Normalized(); var right = new Vec2(up.Z, -up.X);
            Vec2 At(double u, double v) => a.BackTee + right * (u * HoleAnalysis.Yard) + up * (v * HoleAnalysis.Yard);
            double length = Vec2.Distance(a.BackTee, a.Green) / HoleAnalysis.Yard;
            List<Vec2> Box(double u0, double u1, double v0, double v1) => [At(u0, v0), At(u1, v0), At(u1, v1), At(u0, v1)];
            return (StoneEagle.With(a, [Box(-15, 15, 90, length - 30)], [], bunkers.Select(b => Box(b.U0, b.U1, b.V0, b.V1)).ToList()), At, length);
        }

        /// <summary>The rough is stippled, thickest by the mown grass; the fairway is bare paper; two drawings are the same.</summary>
        [Trait("Speed", "Slow")]
        [Fact]
        public void Plate_IsStippledRoughRoundABareFairway_SameTwice()
        {
            var (a, at, length) = Straight();
            using var r = new HazardsBookPlateRenderer(Pen);
            using var plate = r.Render(a);
            IEnumerable<Vec2> Band(double near, double far) =>
                from v in Enumerable.Range(100, (int)length - 150) from u in new[] { near, (near + far) / 2, far } from side in new[] { -1, 1 } select at(u * side, v);
            double fairway = Inked(plate, Band(6, 11)), edge = Inked(plate, Band(17, 24)), far = Inked(plate, Band(50, 60));
            Assert.Equal(0, fairway);
            Assert.True(edge > 0.05 && edge > far * 2, $"stipple {edge:0.000} by the fairway, {far:0.000} far out");
            Assert.True(plate.Green.Y < plate.BackTee.Y && plate.Green.Y > HazardsBookPlateRenderer.Frame.Top && plate.BackTee.Y < HazardsBookPlateRenderer.ArtBottom, "the hole runs up the frame");
            using var again = r.Render(a);
            Assert.True(SamePixels(plate.Art, again.Art), "two Hazards Book renders of one hole differ");
        }

        /// <summary>The biggest bunker in play gets the distances: to reach it from the back tee, its depth, and on to the green.</summary>
        [Fact]
        public void Measures_TheBiggestBunkerInPlay()
        {
            var (a, _, _) = Straight((-5, 5, 110, 118), (-10, 12, 150, 185), (200, 260, 150, 230));   // the last is another part of the ground
            var m = HazardsBookSheet.Measure(a)!;
            Assert.False(m.IsGreen);
            Assert.Equal((150, 35), (m.FromTee, m.Depth));
            double front = a.Greens.Where(g => Geometry.Contains(g, a.Green)).SelectMany(g => g).Min(p => Vec2.Distance(p, a.BackTee)) / HoleAnalysis.Yard;
            Assert.InRange(m.ToGreen!.Value, front - 185 - 4, front - 185 + 4);
        }

        /// <summary>With no bunker in the way of a par 4 or 5 there is nothing to measure; a par 3 measures its green, edge to edge.</summary>
        [Fact]
        public void Measures_TheGreenOnlyOnAPar3()
        {
            Assert.Null(HazardsBookSheet.Measure(Straight().Hole));
            var par3 = Analyses[5].Value;
            var m = HazardsBookSheet.Measure(par3)!;
            Assert.True(m.IsGreen);
            Assert.Null(m.ToGreen);
            Assert.Equal(par3.GreenOutline!.Min(p => Vec2.Distance(p, par3.BackTee)) / HoleAnalysis.Yard, m.FromTee, 1.0);
            var up = (par3.Green - par3.BackTee).Normalized();
            var along = par3.GreenOutline!.Select(p => (p - par3.BackTee).X * up.X + (p - par3.BackTee).Z * up.Z).ToList();
            Assert.Equal((along.Max() - along.Min()) / HoleAnalysis.Yard, m.Depth, 1.0);
        }

        /// <summary>What is lettered stays inside the frame, clear of the other words, and off the fairway and green.</summary>
        [Trait("Speed", "Slow")]
        [Theory]
        [InlineData(1)]
        [InlineData(5)]
        [InlineData(7)]
        public void Words_StayClear(int hole)
        {
            var a = Analyses[hole].Value;
            using var r = new HazardsBookPlateRenderer(Pen);
            using var plate = r.Render(a);
            var words = ((HazardsBookLayout)plate.Projection).Words;
            Assert.NotEmpty(words);
            for (int i = 0; i < words.Count; i++)
            {
                Assert.True(HazardsBookPlateRenderer.Frame.Contains(words[i].Box), $"{words[i].Text} leaves the frame");
                for (int j = i + 1; j < words.Count; j++) Assert.False(words[i].Box.IntersectsWith(words[j].Box), $"{words[i].Text} runs into {words[j].Text}");
                foreach (var turf in a.Fairways.Concat(a.Greens).Where(f => !a.Foreign.Contains(f)))
                    Assert.DoesNotContain(turf, p => words[i].Box.Contains(plate.Projection.Page(p)));
            }
        }

        /// <summary>Water is broken level lines inside an inked shore.</summary>
        [Trait("Speed", "Slow")]
        [Fact]
        public void Water_IsRuledWithBrokenLines()
        {
            var a = Feature(2);
            using var r = new HazardsBookPlateRenderer(Pen);
            using var plate = r.Render(a);
            var pond = Assert.Single(a.WaterBodies)[0];
            var inside = new List<Vec2>();
            for (double x = pond.Min(p => p.X); x <= pond.Max(p => p.X); x += 0.5)
                for (double z = pond.Min(p => p.Z); z <= pond.Max(p => p.Z); z += 0.5)
                    if (Geometry.Contains(pond, new Vec2(x, z)) && Geometry.DistanceToEdge(pond, new Vec2(x, z)) > 2) inside.Add(new Vec2(x, z));
            Assert.InRange(Inked(plate, inside), 0.04, 0.4);
            Assert.True(Inked(plate, pond) > 0.3, "the shore is inked");
        }

        [Trait("Speed", "Slow")]
        [Fact]
        public void Build_WritesItsOwnFiles()
        {
            string dir = Path.Combine(Path.GetTempPath(), $"illustrations-hazardsbook-{Guid.NewGuid():N}");
            try
            {
                var result = HoleIllustrationBuilder.Build(CassimboPath, dir, Pen, new IllustrationOutputs { Pdf = true, Pngs = true }, [5]);
                Assert.EndsWith("Hole Illustrations (Hazards Book).pdf", result.PdfPath);
                var png = Assert.Single(result.PngPaths);
                Assert.EndsWith("Hole_05 (Hazards Book).png", png);
                using (var img = SKBitmap.Decode(png)) Assert.Equal((2550, 3300), (img.Width, img.Height));
                Assert.InRange(new FileInfo(result.PdfPath!).Length, 100_000, 8_000_000);
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }
    }
}
