using System.Text;
using System.Text.Json;
using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;

namespace Pga2K25.View3D;

public sealed record Greens3DViewerResult(string HtmlPath, long Bytes, int Greens);

/// <summary>
/// Writes "&lt;course&gt; - Greens 3D.html": one self-contained page (three.js inlined, no network) with every green as a
/// 3D slab: pick a hole, drag to turn it, pinch or scroll to zoom, a five-stop magnification slider, elevation or slope
/// colours, and a top-down heat map view. The meshes are the greens book's own (same outline, contours, arrows and pins
/// as the printed pages), sampled every 0.5 m to keep the page small.
/// </summary>
public static class Greens3DViewerBuilder
{
    public static Greens3DViewerResult Build(string coursePath, string outputDir, GreensBookOptions options, IEnumerable<int>? holeNumbers = null, IProgress<string>? log = null)
    {
        var course = CourseFile.Load(coursePath).ReadModel(outputDir);
        var selected = holeNumbers?.ToHashSet();
        var greens = course.Holes.Where(h => selected is null || selected.Contains(h.Number)).OrderBy(h => h.Number)
            .Select(h => GreenAnalyzer.Analyze(course, h, options)).ToList();
        if (greens.Count == 0) throw new InvalidOperationException("No matching holes found in the course.");
        string name = string.IsNullOrWhiteSpace(course.Name) ? Path.GetFileNameWithoutExtension(coursePath) : course.Name;
        string html = Html(greens, name, options);
        Directory.CreateDirectory(outputDir);
        string baseName = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
        string path = Path.Combine(outputDir, $"{baseName} - Greens 3D.html");
        File.WriteAllText(path, html, new UTF8Encoding(false));
        long bytes = new FileInfo(path).Length;
        log?.Report($"Greens 3D viewer ({greens.Count} greens, {bytes / 1024.0 / 1024.0:0.0} MB): {path}");
        return new Greens3DViewerResult(path, bytes, greens.Count);
    }

    public static string Html(IReadOnlyList<GreenAnalysis> greens, string courseName, GreensBookOptions options) =>
        View3DBuilder.Resource("greens3d.html")
            .Replace("{{TITLE}}", System.Net.WebUtility.HtmlEncode(courseName))
            .Replace("/*{{DATA}}*/null", Json(greens, courseName, options))
            .Replace("/*{{THREE}}*/", View3DBuilder.ThreeJs());

    static double R(double v) => Math.Round(v, 3);

    /// <summary>The closest point on a closed outline to <paramref name="p"/>.</summary>
    static Vec2 Nearest(IReadOnlyList<Vec2> ring, Vec2 p)
    {
        Vec2 best = ring[0]; double bestD = double.MaxValue;
        for (int i = 0; i < ring.Count; i++)
        {
            var (s, e) = (ring[i], ring[(i + 1) % ring.Count]);
            double dx = e.X - s.X, dz = e.Z - s.Z, l2 = dx * dx + dz * dz;
            double t = l2 == 0 ? 0 : Math.Clamp(((p.X - s.X) * dx + (p.Z - s.Z) * dz) / l2, 0, 1);
            var q = new Vec2(s.X + t * dx, s.Z + t * dz);
            double d = Vec2.Distance(p, q);
            if (d < bestD) { bestD = d; best = q; }
        }
        return best;
    }

    /// <summary>The stretches of a polyline that lie inside the outline (at least two points each).</summary>
    static IEnumerable<List<Vec2>> Inside(IReadOnlyList<Vec2> line, IReadOnlyList<Vec2> ring)
    {
        var run = new List<Vec2>();
        foreach (var p in line)
        {
            if (Geometry.Contains(ring, p)) { run.Add(p); continue; }
            if (run.Count >= 2) yield return run;
            run = [];
        }
        if (run.Count >= 2) yield return run;
    }

    /// <summary>The page's data: per green, the surface (vertices u, v, z, slope % and triangles), outline, contours, arrows and pins.</summary>
    public static string Json(IReadOnlyList<GreenAnalysis> greens, string courseName, GreensBookOptions options)
    {
        const double MetresToInches = 39.3700787;
        // Each green is independent, so they are worked out side by side; the list keeps hole order.
        var list = new object[greens.Count];
        Parallel.For(0, greens.Count, gi =>
        {
            var a = greens[gi];
            var mesh = GreenMesh.Build(a);
            var f = a.Field;
            int gw = f.Width, gh = f.Height;
            const int stride = 2;   // 0.5 m on the greens book's 0.25 m raster
            double reach = f.Cell * stride * 1.6;
            var index = new Dictionary<(int, int), int>();
            var verts = new List<double>();
            for (int iz = 0; iz < gh; iz += stride)
                for (int ix = 0; ix < gw; ix += stride)
                {
                    var w = f.CellCentre(ix, iz);
                    bool inside = Geometry.Contains(a.Outline, w);
                    if (!inside && Geometry.DistanceToEdge(a.Outline, w) > reach) continue;
                    // A vertex just outside the green moves onto its outline, so the surface ends on the edge, not in steps.
                    if (!inside) w = Nearest(a.Outline, w);
                    index[(ix, iz)] = verts.Count / 4;
                    double slope = f.Gradient(w).Length * 100;
                    verts.AddRange([R(mesh.U(w)), R(mesh.V(w)), R(mesh.Height(w)), Math.Round(slope, 1)]);
                }
            var tris = new List<int>();
            for (int iz = 0; iz + stride < gh; iz += stride)
                for (int ix = 0; ix + stride < gw; ix += stride)
                    if (index.TryGetValue((ix, iz), out int i00) && index.TryGetValue((ix + stride, iz), out int i10)
                        && index.TryGetValue((ix, iz + stride), out int i01) && index.TryGetValue((ix + stride, iz + stride), out int i11))
                        tris.AddRange([i00, i10, i11, i00, i11, i01]);

            double[] Pt(Vec2 w) => [R(mesh.U(w)), R(mesh.V(w)), R(mesh.Height(w))];
            double spacing = Math.Max(options.ArrowSpacingMetres, Math.Sqrt(a.AreaSquareMetres / 40));
            var arrows = GreenAnalyzer.ArrowsAt(a, spacing, options).Select(ar =>
            {
                double len = spacing * Math.Clamp(0.4 + ar.SlopePct / 12.0, 0.4, 0.85), head = ar.Steep ? 0.75 : 0.6;
                var d = ar.Downhill; var n = new Vec2(-d.Z, d.X);
                var tip = ar.Position + d * (len / 2); var bse = tip - d * head;
                return new
                {
                    steep = ar.Steep,
                    p = new[] { Pt(ar.Position - d * (len / 2)), Pt(bse), Pt(tip), Pt(bse + n * (head / 2)), Pt(bse - n * (head / 2)) },
                };
            }).ToList();
            list[gi] = new
            {
                hole = a.Hole.Number, par = a.Hole.Par,
                sqft = Math.Round(a.AreaSquareMetres * GreenSizes.SquareFeetPerSquareMetre),
                fall = Math.Round(a.FallInches), median = Math.Round(a.MedianSlopePct, 1),
                low = GreenAnalyzer.FormatFeetInches(a.LowInches), high = GreenAnalyzer.FormatFeetInches(a.HighInches),
                lowM = R(a.LowInches / MetresToInches), highM = R(a.HighInches / MetresToInches),
                estimated = a.OutlineEstimated,
                warnings = a.Warnings,
                verts, tris,
                outline = a.Outline.Select(Pt),
                // Contours stop at the outline (the study's run a little into the collar, which its page clips).
                contours = a.Contours.SelectMany(c => Inside(c.Points, a.Outline).Select(run => new
                {
                    heavy = c.Heavy, z = R(c.LevelInches / MetresToInches),
                    p = run.Select(q => new[] { R(mesh.U(q)), R(mesh.V(q)) }),
                })),
                arrows,
                pins = a.Pins.Select(p => new { n = p.Number, at = Pt(p.Position), label = GreenAnalyzer.FormatFeetInches(p.Inches) }),
                // Where the green's own frame sits in the world, so the course's 3D view can put it in place:
                // world X/Z = centre + u × right + v × forward, world height = z + reference.
                place = new
                {
                    x = R(mesh.Centre.X), z = R(mesh.Centre.Z), rx = R(mesh.Right.X), rz = R(mesh.Right.Z),
                    fx = R(mesh.Forward.X), fz = R(mesh.Forward.Z), reference = R(a.ReferenceMetres),
                },
            };
        });
        string colour = options.ColourMode == GreenColourMode.Slope ? "slope" : "elevation";
        var slopes = SlopePalette.StopsOf(options.SlopeColours).Select(s => new object[] { s.Pct, $"#{s.Colour.Red:x2}{s.Colour.Green:x2}{s.Colour.Blue:x2}" });
        return JsonSerializer.Serialize(new { course = courseName, credit = options.Credit, steep = options.SteepThresholdDegrees, stops = Green3DOptions.Stops, colour, slopes, greens = list });
    }
}
