using System.Text.Json;
using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.View3D;
using SkiaSharp;

namespace Pga2K25.Tests;

/// <summary>The greens book's 3D green: the slab view, its page and sheet, and the interactive viewer's data.</summary>
[Trait("Area", "Products")]
public class Green3DTests
{
    static readonly Lazy<(CourseModel Course, GreenAnalysis Green)> Shinnecock1 = new(() =>
    {
        var course = CourseFile.Load(Path.Combine(TestPaths.SamplesDir, "shinnecockhills.course")).ReadModel();
        return (course, GreenAnalyzer.Analyze(course, course.Holes[0], new GreensBookOptions()));
    });

    [Fact]
    public void Options_ElevationOn3DPages_SlopeOtherwise_AndFiveStops()
    {
        Assert.Equal(GreenColourMode.Slope, new GreensBookOptions().EffectiveColour);
        Assert.Equal(GreenColourMode.Elevation, new GreensBookOptions { Show3D = true }.EffectiveColour);
        Assert.Equal(GreenColourMode.Slope, new GreensBookOptions { Show3D = true, ColourMode = GreenColourMode.Slope }.EffectiveColour);
        Assert.Equal([1.0, 3, 5, 8, 12], Green3DOptions.Stops);
        Assert.Equal(5, new GreensBookOptions().Exaggeration);
    }

    [Fact]
    public void ElevationPalette_RunsBlueLowToRedHigh()
    {
        var low = ElevationPalette.Colour(0); var high = ElevationPalette.Colour(1);
        Assert.True(low.Blue > low.Red, "low is blue");
        Assert.True(high.Red > high.Blue, "high is red");
        Assert.Equal(low, ElevationPalette.Colour(-3));   // clamps
        Assert.Equal(high, ElevationPalette.Colour(7));
    }

    /// <summary>
    /// Front at the bottom, as on the top-down study (this y-flip has gone wrong before): the mesh's v runs along the
    /// approach, so a point further along it sits higher on the top-down page.
    /// </summary>
    [Fact]
    public void Mesh_SharesTheStudyFrame_FrontAtTheBottom()
    {
        var a = Shinnecock1.Value.Green;
        var mesh = GreenMesh.Build(a);
        var view = new GreenView(a, new SKRect(0, 0, 400, 400));
        var c = new Vec2(a.Outline.Average(p => p.X), a.Outline.Average(p => p.Z));
        var ahead = c + a.Forward * 5;
        Assert.True(mesh.V(ahead) > mesh.V(c));
        Assert.True(view.Map(ahead).Y < view.Map(c).Y, "further along the approach is higher on the page");
        var right = c + new Vec2(a.Forward.Z, -a.Forward.X) * 5;
        Assert.True(mesh.U(right) > mesh.U(c) && view.Map(right).X > view.Map(c).X, "the player's right is to the right in both");
        Assert.InRange(mesh.High - mesh.Low, 0.05, 2);   // metres of fall on a drawn green
    }

    /// <summary>Every arrow the 3D view draws points downhill on the real ground.</summary>
    [Fact]
    public void Arrows_PointDownhill()
    {
        var a = Shinnecock1.Value.Green;
        foreach (var arrow in GreenAnalyzer.ArrowsAt(a, Math.Sqrt(a.AreaSquareMetres / 40), new GreensBookOptions()))
            Assert.True(a.Field.Sample(arrow.Position + arrow.Downhill * 0.5) < a.Field.Sample(arrow.Position - arrow.Downhill * 0.5));
    }

    [Fact]
    public void Draw_IsTheSameTwice_AndStaysInItsBox()
    {
        var a = Shinnecock1.Value.Green;
        byte[] Render()
        {
            using var surface = SKSurface.Create(new SKImageInfo(600, 500));
            surface.Canvas.Clear(SKColors.White);
            using var face = SKTypeface.FromFamilyName("Georgia");
            Green3DRenderer.Draw(surface.Canvas, a, new SKRect(100, 100, 500, 400), new Green3DOptions { Exaggeration = 12 }, face, labels: false);
            using var img = surface.Snapshot();
            using var bmp = SKBitmap.FromImage(img);
            // Nothing drawn outside the box (flags included).
            for (int y = 0; y < 500; y += 4)
                for (int x = 0; x < 600; x += 4)
                    if (x < 96 || x > 504 || y < 96 || y > 404) Assert.Equal(SKColors.White, bmp.GetPixel(x, y));
            Assert.True(bmp.Pixels.Count(p => p != SKColors.White) > 20_000, "the slab is drawn");
            using var data = img.Encode(SKEncodedImageFormat.Png, 100);
            return data.ToArray();
        }
        Assert.True(Render().AsSpan().SequenceEqual(Render()));
    }

    /// <summary>
    /// On a PDF page the slab keeps its colour. SkiaSharp's PDF writer fills vertex-coloured triangles with the
    /// paint's plain white, so the greens book's and yardage book's 3D greens printed white in every PDF since 4.4 while
    /// the pictures were coloured. The surface is now painted into a picture and placed on the page: the PDF carries one
    /// compact colour image (JPEG, so the book stays its old size), and that image shows the ramp's blues low and reds high.
    /// </summary>
    [Fact]
    public void Pdf_KeepsTheSurfaceColour()
    {
        var a = Shinnecock1.Value.Green;
        using var face = SKTypeface.FromFamilyName("Georgia");
        using var ms = new MemoryStream();
        using (var doc = SKDocument.CreatePdf(ms, new SKDocumentPdfMetadata { RasterDpi = 300 }))   // as the books write it
        {
            Green3DRenderer.Draw(doc.BeginPage(600, 500), a, new SKRect(100, 100, 500, 400), new Green3DOptions { Exaggeration = 5 }, face, labels: false);
            doc.EndPage();
            doc.Close();
        }
        var pdf = ms.ToArray();
        Assert.Contains("/DCTDecode", System.Text.Encoding.Latin1.GetString(pdf));
        Assert.True(pdf.Length < 400_000, $"PDF {pdf.Length:N0} bytes");
        var (w, h, rgb) = Assert.Single(PdfRgbImages(pdf));
        Assert.True(w >= 1000, $"surface printed at about 300 dpi, not {w} px wide");
        int blue = 0, red = 0;
        for (int i = 0; i + 2 < rgb.Length; i += 3)
        {
            int r = rgb[i], g = rgb[i + 1], b = rgb[i + 2];
            if (b > r + 60 && b > 120) blue++;
            if (r > b + 80 && r > 150) red++;
        }
        Assert.True(blue > w * h / 100, $"blue low ground in the PDF ({blue} px)");
        Assert.True(red > w * h / 100, $"red high ground in the PDF ({red} px)");
    }

    /// <summary>The colour images in a PDF that SkiaSharp wrote (JPEG or deflated RGB): width, height and RGB bytes.</summary>
    static List<(int W, int H, byte[] Rgb)> PdfRgbImages(byte[] pdf)
    {
        var text = System.Text.Encoding.Latin1.GetString(pdf);
        var found = new List<(int, int, byte[])>();
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text,
                     @"<<(?<d>[^<>]*?/Subtype /Image[^<>]*?)>>\s*stream\r?\n"))
        {
            string d = m.Groups["d"].Value;
            if (d.Contains("/DeviceGray")) continue;   // the alpha mask
            int Num(string key) => int.Parse(System.Text.RegularExpressions.Regex.Match(d, key + @"\s+(\d+)").Groups[1].Value);
            var raw = pdf.AsSpan(m.Index + m.Length, Num("/Length")).ToArray();
            if (d.Contains("/DCTDecode"))
            {
                using var bmp = SKBitmap.Decode(raw);
                found.Add((bmp.Width, bmp.Height, bmp.Pixels.SelectMany(p => new[] { p.Red, p.Green, p.Blue }).ToArray()));
            }
            else if (d.Contains("/FlateDecode"))
            {
                using var z = new System.IO.Compression.ZLibStream(new MemoryStream(raw), System.IO.Compression.CompressionMode.Decompress);
                using var outp = new MemoryStream();
                z.CopyTo(outp);
                found.Add((Num("/Width"), Num("/Height"), outp.ToArray()));
            }
        }
        return found;
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Build_With3D_WritesSideBySideStudiesThe3DSheetAndAPdf()
    {
        string dir = Path.Combine(Path.GetTempPath(), "pga2k25-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            var result = GreensBookBuilder.Build(Path.Combine(TestPaths.SamplesDir, "shinnecockhills.course"), dir,
                new GreensBookOptions { Show3D = true, Exaggeration = 8 },
                new GreensBookOutputs { GreenStudies = true, Pdf = true, Sheet3DPng = true, SheetScale = 1 }, holeNumbers: [1, 3]);
            string sheet3d = Path.Combine(dir, "Shinnecock Ridge - Greens Book 3D.png");
            Assert.True(File.Exists(sheet3d));
            using (var s = SKBitmap.Decode(sheet3d)) Assert.Equal(((int)GreensBookRenderer.SheetWidth, (int)GreensBookRenderer.SheetHeight), (s.Width, s.Height));
            Assert.Equal(2, result.StudyPaths.Count);
            Assert.Equal("%PDF-"u8.ToArray(), File.ReadAllBytes(result.PdfPath!).Take(5).ToArray());
            // Hole 3's green is game-generated: still drawn, never presented as trustworthy.
            Assert.True(result.Greens.Single(g => g.Hole.Number == 3).OutlineEstimated);
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
    }

    /// <summary>The viewer's data: one entry per green, triangles that index real vertices, contours inside the outline.</summary>
    [Fact]
    public void ViewerJson_HasValidMeshesAndContoursInsideTheGreen()
    {
        var a = Shinnecock1.Value.Green;
        using var doc = JsonDocument.Parse(Greens3DViewerBuilder.Json([a], "Shinnecock Ridge", new GreensBookOptions()));
        var g = Assert.Single(doc.RootElement.GetProperty("greens").EnumerateArray());
        int verts = g.GetProperty("verts").GetArrayLength() / 4;
        var tris = g.GetProperty("tris").EnumerateArray().Select(t => t.GetInt32()).ToList();
        Assert.True(verts > 100 && tris.Count > 100 && tris.Count % 3 == 0);
        Assert.All(tris, t => Assert.InRange(t, 0, verts - 1));
        Assert.Equal([1.0, 3, 5, 8, 12], doc.RootElement.GetProperty("stops").EnumerateArray().Select(s => s.GetDouble()));
        var mesh = GreenMesh.Build(a);
        double reach = mesh.Outline.Max(p => Math.Sqrt(p.U * p.U + p.V * p.V));
        foreach (var c in g.GetProperty("contours").EnumerateArray())
            foreach (var p in c.GetProperty("p").EnumerateArray())
                Assert.True(Math.Sqrt(Math.Pow(p[0].GetDouble(), 2) + Math.Pow(p[1].GetDouble(), 2)) <= reach + 0.01);
        Assert.Equal(4, g.GetProperty("pins").GetArrayLength());
    }

    [Trait("Speed", "Slow")]
    [Fact]
    public void Viewer_IsOneSelfContainedPage()
    {
        string dir = Path.Combine(Path.GetTempPath(), "pga2k25-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            var result = Greens3DViewerBuilder.Build(Path.Combine(TestPaths.SamplesDir, "shinnecockhills.course"), dir, new GreensBookOptions(), [1, 18]);
            string html = File.ReadAllText(result.HtmlPath);
            Assert.Equal(2, result.Greens);
            Assert.EndsWith("Shinnecock Ridge - Greens 3D.html", result.HtmlPath);
            Assert.Contains("THREE.WebGLRenderer", html);                  // three.js used from the inlined copy
            Assert.DoesNotContain("<script src=", html);                   // no network: nothing loaded from outside
            Assert.DoesNotContain("/*{{DATA}}*/", html);
            Assert.InRange(result.Bytes, 600_000, 4_000_000);
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
    }
}
