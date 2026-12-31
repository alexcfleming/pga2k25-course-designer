using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.GreensBook;

/// <summary>How the putting surface is coloured: by slope (the heat map's ramp) or by height within the green (blue low, red high).</summary>
public enum GreenColourMode { Slope, Elevation }

/// <summary>
/// Elevation colour ramp for the 3D green and the elevation heat map: blue at the green's lowest point, through green
/// and yellow, to red at its highest. Relative within each green, like a phone app's 3D green map.
/// </summary>
public static class ElevationPalette
{
    public static readonly SKColor[] Stops =
    [
        SKColor.Parse("#2b5cb5"), SKColor.Parse("#3aa5d3"), SKColor.Parse("#56b864"),
        SKColor.Parse("#e3d243"), SKColor.Parse("#ec8b35"), SKColor.Parse("#cf3a2c"),
    ];

    /// <summary>
    /// The yardage book's quieter ramp (4.5): deep green at the green's lowest point, through sage and straw, to the
    /// Clubhouse gold at its highest, so the 3D card sits with the page's own colours.
    /// </summary>
    public static readonly SKColor[] Clubhouse =
    [
        SKColor.Parse("#2f5a3d"), SKColor.Parse("#5f8c55"), SKColor.Parse("#a3bf7c"),
        SKColor.Parse("#ddd59a"), SKColor.Parse("#d2a957"), SKColor.Parse("#a8721f"),
    ];

    /// <summary>Colour at <paramref name="t"/> (0 = lowest, 1 = highest), clamped, on <paramref name="stops"/> (the blue-to-red ramp when null).</summary>
    public static SKColor Colour(double t, SKColor[]? stops = null)
    {
        var s = stops ?? Stops;
        if (!double.IsFinite(t)) t = 0.5;
        t = Math.Clamp(t, 0, 1) * (s.Length - 1);
        int i = Math.Min((int)t, s.Length - 2);
        double f = t - i;
        var (a, b) = (s[i], s[i + 1]);
        return new SKColor(L(a.Red, b.Red, f), L(a.Green, b.Green, f), L(a.Blue, b.Blue, f));
        static byte L(byte x, byte y, double f) => (byte)Math.Round(x + (y - x) * f);
    }
}

/// <summary>
/// The putting surface as a mesh in the green's own frame: u across (to the player's right), v along the approach
/// (away from the player), z up, all in metres with heights relative to the green anchor. The surface covers every
/// heightfield cell inside the outline (plus one cell round it, clipped on the page to the draped outline); the skirt
/// hangs from the outline to a flat base below the lowest point.
/// </summary>
public sealed class GreenMesh
{
    public readonly record struct Point3(double U, double V, double Z);

    /// <summary>Surface vertices on the heightfield's own grid, row by row; null where the cell is off the green.</summary>
    public required Point3?[,] Grid { get; init; }
    /// <summary>The outline, draped on the surface.</summary>
    public required IReadOnlyList<Point3> Outline { get; init; }
    /// <summary>Lowest and highest surface heights inside the outline (m, true scale).</summary>
    public required double Low { get; init; }
    public required double High { get; init; }

    public Vec2 Centre { get; private init; }
    public Vec2 Forward { get; private init; }
    public Vec2 Right { get; private init; }

    public double U(Vec2 p) => Dot(p - Centre, Right);
    public double V(Vec2 p) => Dot(p - Centre, Forward);
    static double Dot(Vec2 a, Vec2 b) => a.X * b.X + a.Z * b.Z;

    /// <summary>Height (m) relative to the anchor at a world point.</summary>
    public Func<Vec2, double> Height { get; private init; } = _ => 0;

    public static GreenMesh Build(GreenAnalysis a)
    {
        var f = a.Field;
        var forward = a.Forward;
        var right = new Vec2(forward.Z, -forward.X);   // GreenView's own convention, so the 3D view and the heat map agree
        double minU = double.MaxValue, maxU = double.MinValue, minV = double.MaxValue, maxV = double.MinValue;
        foreach (var p in a.Outline)
        {
            double u = Dot(p, right), v = Dot(p, forward);
            minU = Math.Min(minU, u); maxU = Math.Max(maxU, u); minV = Math.Min(minV, v); maxV = Math.Max(maxV, v);
        }
        var centre = right * ((minU + maxU) / 2) + forward * ((minV + maxV) / 2);
        double H(Vec2 p) => f.Sample(p) - a.ReferenceMetres;

        var grid = new Point3?[f.Width, f.Height];
        double lo = double.MaxValue, hi = double.MinValue;
        for (int iz = 0; iz < f.Height; iz++)
            for (int ix = 0; ix < f.Width; ix++)
            {
                var c = f.CellCentre(ix, iz);
                bool inside = Geometry.Contains(a.Outline, c);
                if (!inside && Geometry.DistanceToEdge(a.Outline, c) > f.Cell * 1.5) continue;
                double z = f[ix, iz] - a.ReferenceMetres;
                var d = c - centre;
                grid[ix, iz] = new Point3(Dot(d, right), Dot(d, forward), z);
                if (inside) { lo = Math.Min(lo, z); hi = Math.Max(hi, z); }
            }
        if (lo > hi) { lo = 0; hi = 0; }
        var outline = a.Outline.Select(p => { var d = p - centre; return new Point3(Dot(d, right), Dot(d, forward), H(p)); }).ToList();
        return new GreenMesh
        {
            Grid = grid, Outline = outline, Low = lo, High = hi,
            Centre = centre, Forward = forward, Right = right, Height = H,
        };
    }
}

/// <summary>What the 3D green draws: how much the heights are stretched, its colours, and whether it is in colour at all.</summary>
public sealed record Green3DOptions
{
    /// <summary>Heights are multiplied by this (a green falls about 15–18 in. over 30 yds, so true scale reads as flat).</summary>
    public double Exaggeration { get; init; } = 5;
    public GreenColourMode Colour { get; init; } = GreenColourMode.Elevation;
    /// <summary>The slope colours, when it is coloured by slope.</summary>
    public SlopeColours SlopeColours { get; init; } = SlopeColours.GreenToRed;
    /// <summary>False draws it in greys with ink contours and arrows (the mono greens book).</summary>
    public bool InColour { get; init; } = true;
    /// <summary>Camera height above the green, degrees.</summary>
    public double ElevationDegrees { get; init; } = 33;
    public double SteepThresholdDegrees { get; init; } = 3.3;
    public double ArrowSpacingMetres { get; init; } = 3.5;

    /// <summary>Elevation colours, low to high; null is the greens book's blue-to-red (<see cref="ElevationPalette.Stops"/>).</summary>
    public SKColor[]? Palette { get; init; }

    /// <summary>The shortest a pin flag is drawn on the page (units), so it reads on a small green.</summary>
    public float MinFlag { get; init; } = 16;

    /// <summary>Multiplies the arrows', contours' and outline's line widths: below 1 for a small view such as the yardage card.</summary>
    public float LineScale { get; init; } = 1;

    /// <summary>The magnification stops offered: 1×, 3×, 5×, 8× and 12×.</summary>
    public static readonly double[] Stops = [1, 3, 5, 8, 12];
}

/// <summary>
/// The green as a solid slab seen from the approach side at about 33°, in perspective: the surface coloured by height
/// (or slope) and lit from the upper left, contours and slope arrows draped on it, a grey skirt down to a flat base,
/// a flag at each pin and FRONT / BACK at the ends of the approach line. Software-drawn with Skia: triangles sorted far
/// to near, per-vertex colour. Contours and arrows come from true heights and are only drawn on the stretched surface.
/// </summary>
public static class Green3DRenderer
{
    static readonly SKColor Ink = SKColor.Parse("#1f1d1a");
    static readonly SKColor Grey = SKColor.Parse("#6b665e");
    static readonly SKColor Wall = SKColor.Parse("#a8a49c");

    const double MetresToInches = 39.3700787;

    /// <summary>Draws the green fitted into <paramref name="rect"/> (page units).</summary>
    /// <param name="labels">Pin numbers and FRONT / BACK; off for the small views on the 3D sheet.</param>
    public static void Draw(SKCanvas canvas, GreenAnalysis a, SKRect rect, Green3DOptions o, SKTypeface label, bool labels = true)
    {
        var mesh = GreenMesh.Build(a);
        double e = o.Exaggeration;
        double span = Math.Max(1, mesh.Outline.Max(p => Math.Sqrt(p.U * p.U + p.V * p.V)));
        double baseZ = mesh.Low * e - Math.Max(0.6, span * 0.05);

        // Camera on the approach side, looking at the centre from above.
        double th = o.ElevationDegrees * Math.PI / 180, dist = span * 3.2;
        var cam = (U: 0.0, V: -dist * Math.Cos(th), Z: dist * Math.Sin(th));
        var fwd = (U: 0.0, V: Math.Cos(th), Z: -Math.Sin(th));
        var up = (U: 0.0, V: Math.Sin(th), Z: Math.Cos(th));
        (float X, float Y, double D) Raw(double u, double v, double z)
        {
            double ru = u - cam.U, rv = v - cam.V, rz = z - cam.Z;
            double d = ru * fwd.U + rv * fwd.V + rz * fwd.Z;
            double y = ru * up.U + rv * up.V + rz * up.Z;
            return ((float)(ru / d), (float)(-y / d), d);
        }

        // Fit: the projected surface and base into the rectangle.
        float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
        void Extend(double u, double v, double z) { var p = Raw(u, v, z); minX = Math.Min(minX, p.X); maxX = Math.Max(maxX, p.X); minY = Math.Min(minY, p.Y); maxY = Math.Max(maxY, p.Y); }
        foreach (var p in mesh.Outline) { Extend(p.U, p.V, p.Z * e); Extend(p.U, p.V, baseZ); }
        foreach (var p in mesh.Outline) Extend(p.U, p.V, p.Z * e + 2.2);   // flags stand above the surface
        float k = Math.Min(rect.Width / (maxX - minX), rect.Height / (maxY - minY)) * 0.94f;
        float ox = rect.MidX - (minX + maxX) / 2 * k, oy = rect.MidY - (minY + maxY) / 2 * k;
        SKPoint P(double u, double v, double z) { var r = Raw(u, v, z); return new SKPoint(ox + r.X * k, oy + r.Y * k); }
        double Depth(double u, double v, double z) => Raw(u, v, z).D;
        SKPoint PW(Vec2 w, double lift = 0) => P(mesh.U(w), mesh.V(w), mesh.Height(w) * e + lift);

        // Light from the upper left of the page and a little toward the viewer.
        var light = Normalize(-0.6, -0.35, 0.75);
        var lo = mesh.Low; var hi = mesh.High;

        // 1. The skirt: walls that face the camera, far to near, below the surface.
        var outline = mesh.Outline;
        var walls = new List<(double D, SKPoint[] Quad, float Shade)>();
        double area = 0;
        for (int i = 0; i < outline.Count; i++) { var (p, q) = (outline[i], outline[(i + 1) % outline.Count]); area += p.U * q.V - q.U * p.V; }
        double turn = area > 0 ? 1 : -1;   // outward normal side for this winding
        for (int i = 0; i < outline.Count; i++)
        {
            var (p, q) = (outline[i], outline[(i + 1) % outline.Count]);
            double nu = (q.V - p.V) * turn, nv = -(q.U - p.U) * turn, nl = Math.Sqrt(nu * nu + nv * nv);
            if (nl < 1e-9) continue;
            nu /= nl; nv /= nl;
            if (nv > 0.05) continue;   // faces away from the camera
            float shade = (float)(0.75 + 0.25 * Math.Max(0, -nu * 0.8 - nv * 0.6));
            walls.Add((Depth((p.U + q.U) / 2, (p.V + q.V) / 2, baseZ),
                [P(p.U, p.V, p.Z * e), P(q.U, q.V, q.Z * e), P(q.U, q.V, baseZ), P(p.U, p.V, baseZ)], shade));
        }
        using (var wall = new SKPaint { IsAntialias = true })
        using (var seam = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 0.6f })
            foreach (var w in walls.OrderByDescending(w => w.D))
            {
                var c = o.InColour ? Wall : SKColor.Parse("#b8b5ae");
                var col = new SKColor((byte)(c.Red * w.Shade), (byte)(c.Green * w.Shade), (byte)(c.Blue * w.Shade));
                wall.Color = col; seam.Color = col;
                using var path = new SKPath();
                path.AddPoly(w.Quad, true);
                canvas.DrawPath(path, wall);
                canvas.DrawPath(path, seam);
            }

        // 2. The surface: two triangles per grid square, far to near, clipped to the draped outline.
        using var drape = new SKPath();
        drape.AddPoly(outline.Select(p => P(p.U, p.V, p.Z * e)).ToArray(), true);
        var g = mesh.Grid;
        int gw = g.GetLength(0), gh = g.GetLength(1);
        var tris = new List<(double D, int A, int B, int C)>();
        var pos = new List<SKPoint>();
        var col3 = new List<SKColor>();
        var index = new int[gw, gh];
        double cell = a.Field.Cell;
        for (int iz = 0; iz < gh; iz++)
            for (int ix = 0; ix < gw; ix++)
            {
                index[ix, iz] = -1;
                if (g[ix, iz] is not { } v) continue;
                index[ix, iz] = pos.Count;
                pos.Add(P(v.U, v.V, v.Z * e));
                // Normal from the stretched heights, for the light.
                double zl = (g[Math.Max(ix - 1, 0), iz] ?? v).Z, zr = (g[Math.Min(ix + 1, gw - 1), iz] ?? v).Z;
                double zd = (g[ix, Math.Max(iz - 1, 0)] ?? v).Z, zu = (g[ix, Math.Min(iz + 1, gh - 1)] ?? v).Z;
                double gx = (zr - zl) / (2 * cell) * e, gz = (zu - zd) / (2 * cell) * e;   // world x / z gradients
                var world = a.Field.CellCentre(ix, iz);
                // Gradient in the green frame (u right, v forward).
                double gu = gx * mesh.Right.X + gz * mesh.Right.Z, gv = gx * mesh.Forward.X + gz * mesh.Forward.Z;
                var n = Normalize(-gu, -gv, 1);
                double lambert = Math.Max(0, n.U * light.U + n.V * light.V + n.Z * light.Z);
                double shade = 0.62 + 0.45 * lambert;
                SKColor baseColour;
                if (!o.InColour) baseColour = SKColor.Parse("#d9d6cf");
                else if (o.Colour == GreenColourMode.Elevation) baseColour = ElevationPalette.Colour((v.Z - lo) / Math.Max(1e-6, hi - lo), o.Palette);
                else baseColour = SlopePalette.Colour(Math.Sqrt(Sq((zr - zl) / (2 * cell)) + Sq((zu - zd) / (2 * cell))) * 100, o.SlopeColours);
                col3.Add(new SKColor(Clip(baseColour.Red * shade), Clip(baseColour.Green * shade), Clip(baseColour.Blue * shade)));
                _ = world;
            }
        for (int iz = 0; iz + 1 < gh; iz++)
            for (int ix = 0; ix + 1 < gw; ix++)
            {
                int i00 = index[ix, iz], i10 = index[ix + 1, iz], i01 = index[ix, iz + 1], i11 = index[ix + 1, iz + 1];
                if (i00 < 0 || i10 < 0 || i01 < 0 || i11 < 0) continue;
                var v00 = g[ix, iz]!.Value; var v11 = g[ix + 1, iz + 1]!.Value;
                double d = Depth((v00.U + v11.U) / 2, (v00.V + v11.V) / 2, (v00.Z + v11.Z) / 2 * e);
                tris.Add((d, i00, i10, i11));
                tris.Add((d, i00, i11, i01));
            }
        tris.Sort((x, y) => y.D.CompareTo(x.D));
        var tp = new SKPoint[tris.Count * 3];
        var tc = new SKColor[tris.Count * 3];
        for (int t = 0; t < tris.Count; t++)
        {
            tp[3 * t] = pos[tris[t].A]; tp[3 * t + 1] = pos[tris[t].B]; tp[3 * t + 2] = pos[tris[t].C];
            tc[3 * t] = col3[tris[t].A]; tc[3 * t + 1] = col3[tris[t].B]; tc[3 * t + 2] = col3[tris[t].C];
        }
        canvas.Save();
        canvas.ClipPath(drape, antialias: true);
        if (tp.Length > 0) DrawSurface(canvas, tp, tc, drape);

        // 3. Contours on true heights, drawn on the stretched surface: white on colour, ink in mono.
        var contourInk = o.InColour ? SKColors.White : Ink;
        using (var hair = Stroke(contourInk.WithAlpha((byte)(o.InColour ? 95 : 100)), 0.3f * o.LineScale))
        using (var heavy = Stroke(contourInk.WithAlpha((byte)(o.InColour ? 200 : 210)), 0.6f * o.LineScale))
            foreach (var c in a.Contours)
            {
                if (c.Points.Count < 2) continue;
                double z = c.LevelInches / MetresToInches * e;
                using var path = new SKPath();
                path.AddPoly(c.Points.Select(p => P(mesh.U(p), mesh.V(p), z)).ToArray(), false);
                canvas.DrawPath(path, c.Heavy ? heavy : hair);
            }

        // 4. Slope arrows lying on the surface, so they foreshorten with it; steep ones heavier.
        // About 40 on a green, on a lattice no tighter than the study's, like a phone app's 3D green map.
        double spacing = Math.Max(o.ArrowSpacingMetres, Math.Sqrt(a.AreaSquareMetres / 40));
        var arrows = GreenAnalyzer.ArrowsAt(a, spacing, new GreensBookOptions { ArrowSpacingMetres = o.ArrowSpacingMetres, SteepThresholdDegrees = o.SteepThresholdDegrees });
        foreach (var arrow in arrows) DrawArrow(canvas, arrow, PW, o with { ArrowSpacingMetres = spacing }, k, halo: o.InColour);
        canvas.Restore();

        // The outline: solid for a drawn green, dashed for an estimated one.
        using (var edge = Stroke(Ink, 1.1f * o.LineScale))
        {
            if (a.OutlineEstimated) edge.PathEffect = SKPathEffect.CreateDash([4f, 3f], 0);
            canvas.DrawPath(drape, edge);
        }
        using (var baseEdge = Stroke(Ink.WithAlpha(120), 0.6f))
            foreach (var w in walls) { canvas.DrawLine(w.Quad[2], w.Quad[3], baseEdge); }

        // 5. Flags at the pins, upright on the page.
        foreach (var pin in a.Pins)
        {
            var foot = PW(pin.Position);
            var top = PW(pin.Position, 2.2);
            if (foot.Y - top.Y < o.MinFlag) top = new SKPoint(foot.X, foot.Y - o.MinFlag);   // a readable flag on a small green
            using var pole = Stroke(Ink, 1.0f * Math.Max(0.6f, o.LineScale));
            canvas.DrawLine(foot, top, pole);
            using var flag = new SKPath();
            float fl = (top.Y - foot.Y) * -0.42f;
            flag.MoveTo(top); flag.LineTo(top.X + fl, top.Y + fl * 0.3f); flag.LineTo(top.X, top.Y + fl * 0.6f); flag.Close();
            using var red = new SKPaint { IsAntialias = true, Color = SKColor.Parse("#c8302a") };
            canvas.DrawPath(flag, red);
            using var dot = new SKPaint { IsAntialias = true, Color = Ink };
            canvas.DrawCircle(foot, 1.6f, dot);
            if (labels) Label(canvas, $"P{pin.Number}", top.X + fl + 2, top.Y + fl * 0.45f, 7, label, Ink, SKTextAlign.Left);
        }
        if (!labels) return;

        // 6. FRONT and BACK where the approach line crosses the outline.
        var front = outline.Where(p => p.V < 0).OrderBy(p => Math.Abs(p.U)).ThenBy(p => p.V).FirstOrDefault();
        var back = outline.Where(p => p.V > 0).OrderBy(p => Math.Abs(p.U)).ThenByDescending(p => p.V).FirstOrDefault();
        var fp = P(front.U, front.V, baseZ);
        var bp = P(back.U, back.V, back.Z * e);
        Label(canvas, "FRONT", fp.X, fp.Y + 12, 8, label, Ink, SKTextAlign.Center);
        Label(canvas, "BACK", bp.X, bp.Y - 6, 8, label, Ink, SKTextAlign.Center);
    }

    static void DrawArrow(SKCanvas canvas, SlopeArrow arrow, Func<Vec2, double, SKPoint> pw, Green3DOptions o, float k, bool halo)
    {
        double lengthM = o.ArrowSpacingMetres * Math.Clamp(0.4 + arrow.SlopePct / 12.0, 0.4, 0.85);
        var d = arrow.Downhill;
        var n = new Vec2(-d.Z, d.X);
        double headM = arrow.Steep ? 0.75 : 0.6;
        var tailW = arrow.Position - d * (lengthM / 2);
        var tipW = arrow.Position + d * (lengthM / 2);
        var baseW = tipW - d * headM;
        var tail = pw(tailW, 0.02); var tip = pw(tipW, 0.02); var bse = pw(baseW, 0.02);
        var l = pw(baseW + n * (headM * 0.5), 0.02); var r = pw(baseW - n * (headM * 0.5), 0.02);
        float shaft = (arrow.Steep ? 1.9f : 1.1f) * o.LineScale;
        using var head = new SKPath();
        head.MoveTo(tip); head.LineTo(l); head.LineTo(r); head.Close();
        if (halo)
        {
            using var white = new SKPaint { IsAntialias = true, Color = SKColors.White.WithAlpha(210), Style = SKPaintStyle.Stroke, StrokeWidth = shaft + 2f * o.LineScale, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
            canvas.DrawLine(tail, bse, white);
            white.StrokeWidth = 2f * o.LineScale;
            canvas.DrawPath(head, white);
        }
        using var ink = new SKPaint { IsAntialias = true, Color = Ink, Style = SKPaintStyle.Stroke, StrokeWidth = shaft };
        canvas.DrawLine(tail, bse, ink);
        ink.Style = SKPaintStyle.Fill;
        canvas.DrawPath(head, ink);
        _ = k;
    }

    /// <summary>
    /// Pixels per device pixel for the coloured surface. A PDF page's canvas already carries the book's 300 dpi raster
    /// setting in its matrix, and a picture's canvas its own scale, so 1 paints the surface at the page's own resolution.
    /// </summary>
    internal const float SurfaceOversample = 1f;
    const int SurfaceMaxPixels = 16_000_000;
    const int SurfaceJpegQuality = 90;

    /// <summary>
    /// The coloured surface, painted into a picture first and then placed on the page. A PDF page drops per-vertex colours
    /// (SkiaSharp's PDF writer fills the triangles with the paint's plain white), so drawing the vertices straight onto a PDF
    /// left the greens book's and yardage book's 3D greens white. Painting them into a picture keeps the colour everywhere.
    /// </summary>
    internal static void DrawSurface(SKCanvas canvas, SKPoint[] tp, SKColor[] tc, SKPath edge)
    {
        var bounds = edge.Bounds;
        bounds.Inflate(1, 1);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        var m = canvas.TotalMatrix;
        float device = (float)Math.Sqrt(Math.Abs(m.ScaleX * m.ScaleY - m.SkewX * m.SkewY));
        float s = Math.Max(1f, device) * SurfaceOversample;
        float px = bounds.Width * s, py = bounds.Height * s;
        if (px * py > SurfaceMaxPixels) s *= (float)Math.Sqrt(SurfaceMaxPixels / (px * py));
        int w = Math.Max(1, (int)Math.Ceiling(bounds.Width * s)), h = Math.Max(1, (int)Math.Ceiling(bounds.Height * s));
        using var surface = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
        if (surface is null) return;
        var c = surface.Canvas;
        c.Clear(SKColors.Transparent);
        c.Scale(s);
        c.Translate(-bounds.Left, -bounds.Top);
        using (var vertices = SKVertices.CreateCopy(SKVertexMode.Triangles, tp, null, tc))
        using (var paint = new SKPaint { IsAntialias = true, Color = SKColors.White })
            c.DrawVertices(vertices, SKBlendMode.Modulate, paint);
        // Opaque and JPEG-encoded, so a PDF stores it compactly (lossless pictures made the greens book several times larger).
        // The thin strip the triangles leave inside the outline takes the surface's average colour, not the page's white.
        using var layer = surface.Snapshot();
        using var flat = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
        if (flat is null) return;
        flat.Canvas.Clear(SKColors.White);
        flat.Canvas.Save();
        flat.Canvas.Scale(s);
        flat.Canvas.Translate(-bounds.Left, -bounds.Top);
        using (var under = new SKPaint { IsAntialias = true, Color = Mean(tc) })
            flat.Canvas.DrawPath(edge, under);
        flat.Canvas.Restore();
        flat.Canvas.DrawImage(layer, 0, 0);
        using var opaque = flat.Snapshot();
        using var jpeg = opaque.Encode(SKEncodedImageFormat.Jpeg, SurfaceJpegQuality);
        using var image = SKImage.FromEncodedData(jpeg);
        if (image is null) return;
        using var place = new SKPaint { IsAntialias = true };
        canvas.DrawImage(image, SKRect.Create(bounds.Left, bounds.Top, w / s, h / s), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), place);
    }

    static SKColor Mean(SKColor[] c)
    {
        long r = 0, g = 0, b = 0;
        foreach (var x in c) { r += x.Red; g += x.Green; b += x.Blue; }
        int n = Math.Max(1, c.Length);
        return new SKColor((byte)(r / n), (byte)(g / n), (byte)(b / n));
    }

    static void Label(SKCanvas canvas, string text, float x, float y, float size, SKTypeface face, SKColor colour, SKTextAlign align)
    {
        using var font = new SKFont(face, size) { Subpixel = true };
        using var halo = new SKPaint { IsAntialias = true, Color = SKColors.White, Style = SKPaintStyle.Stroke, StrokeWidth = size * 0.35f, StrokeJoin = SKStrokeJoin.Round };
        canvas.DrawText(text, x, y, align, font, halo);
        using var paint = new SKPaint { IsAntialias = true, Color = colour };
        canvas.DrawText(text, x, y, align, font, paint);
    }

    static SKPaint Stroke(SKColor colour, float width) => new()
    {
        IsAntialias = true, Style = SKPaintStyle.Stroke, Color = colour, StrokeWidth = width,
        StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round,
    };

    static (double U, double V, double Z) Normalize(double u, double v, double z)
    {
        double l = Math.Sqrt(u * u + v * v + z * z);
        return (u / l, v / l, z / l);
    }

    static double Sq(double x) => x * x;
    static byte Clip(double v) => (byte)Math.Clamp(Math.Round(v), 0, 255);

    /// <summary>The legend for the elevation colours: a blue-to-red bar labelled with the green's low and high, and the stretch.</summary>
    public static void DrawElevationLegend(SKCanvas canvas, GreenAnalysis a, SKRect bar, double exaggeration, SKTypeface face)
    {
        using (var shader = SKShader.CreateLinearGradient(new SKPoint(bar.Left, 0), new SKPoint(bar.Right, 0), ElevationPalette.Stops, SKShaderTileMode.Clamp))
        using (var fill = new SKPaint { Shader = shader, IsAntialias = true })
            canvas.DrawRect(bar, fill);
        using var font = new SKFont(face, 7.5f) { Subpixel = true };
        using var ink = new SKPaint { IsAntialias = true, Color = Ink };
        using var grey = new SKPaint { IsAntialias = true, Color = Grey };
        canvas.DrawText($"Low {GreenAnalyzer.FormatFeetInches(a.LowInches)}", bar.Left, bar.Top - 3, SKTextAlign.Left, font, ink);
        canvas.DrawText($"High {GreenAnalyzer.FormatFeetInches(a.HighInches)}", bar.Right, bar.Top - 3, SKTextAlign.Right, font, ink);
        canvas.DrawText($"height on the green, vs centre  ·  vertical ×{exaggeration:0}", bar.MidX, bar.Bottom + 9, SKTextAlign.Center, font, grey);
    }
}
