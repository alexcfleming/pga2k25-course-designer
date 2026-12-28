using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.CompareSaves;

/// <summary>
/// The comparison drawn: the whole course from above with raised ground red and lowered ground blue, one hole laid left
/// to right, and the ground under its line before and after. Sizes are in points; <c>scale</c> gives more pixels to each.
/// </summary>
public static class SavePictures
{
    public static readonly SKColor Raised = SKColor.Parse("#B2452B"), Lowered = SKColor.Parse("#2166AC");
    static readonly SKColor Ink = SKColor.Parse("#18211C"), Quiet = SKColor.Parse("#56605A"), Dashed = SKColor.Parse("#6B756E"), Rule = SKColor.Parse("#E3E7E0"), Sheet = SKColor.Parse("#F2F3EE");
    /// <summary>Ground moved this much is drawn at full strength.</summary>
    public const double FullFeet = 8;

    static readonly Lazy<SKTypeface> Regular = new(() => Load(400)), Semibold = new(() => Load(600));
    static SKTypeface Load(float weight)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fonts", "homeprint", "Inter[opsz,wght].ttf");
        if (!File.Exists(path) || SKTypeface.FromFile(path) is not { } face) return SKTypeface.Default;
        var tag = SKFourByteTag.Parse("wght");
        return face.VariationDesignParameters.Any(a => a.Tag == tag) ? face.Clone([new SKFontVariationPositionCoordinate { Axis = tag, Value = weight }]) ?? face : face;
    }

    /// <summary>
    /// Writes the comparison's pictures: the map, and for each of <paramref name="holes"/> the hole from above and along its
    /// line. Returns their paths.
    /// </summary>
    public static IReadOnlyList<string> Write(SaveComparison c, string folder, IReadOnlyList<int> holes)
    {
        Directory.CreateDirectory(folder);
        string stem = string.Concat(c.After.Course.Name.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch)).Trim() is { Length: > 0 } n ? n : "Course";
        var files = new List<string>();
        void Save(string name, SKBitmap picture)
        {
            string path = Path.Combine(folder, $"{stem} - Compared saves{name}.png");
            using (picture) using (var image = SKImage.FromBitmap(picture)) using (var png = PngFile.Encode(image)) using (var f = File.Create(path)) png.SaveTo(f);
            files.Add(path);
        }
        // As tall as the ground is for its width, so no margins are left.
        double w = c.After.Max.X - c.After.Min.X, h = c.After.Max.Z - c.After.Min.Z;
        Save("", Map(c, 1200, (int)Math.Round(1200 * h / w), scale: 2));
        foreach (int hole in holes.Where(n => c.LineOf(n).Count > 1))
        {
            Save($", hole {hole} from above", FromAbove(c, hole, 752, 330, 2));
            Save($", hole {hole} along the line", AlongTheLine(c, hole, 752, 330, 2));
        }
        return files;
    }

    static SKBitmap Page(int width, int height, float scale, SKColor paper, Action<SKCanvas> draw)
    {
        var page = new SKBitmap((int)(width * scale), (int)(height * scale));
        using var canvas = new SKCanvas(page);
        canvas.Clear(paper); canvas.Scale(scale);
        draw(canvas);
        return page;
    }

    /// <summary>The whole course, north up.</summary>
    public static SKBitmap Map(SaveComparison c, int width, int height, int? selected = null, float scale = 1) => Page(width, height, scale, Sheet, canvas =>
    {
        var s = c.After;
        var p = MapProjection.Fit([s.Min, s.Max], new SKRect(0, 0, width, height), MapProjection.NorthUpRotation, 1);
        DrawGround(canvas, c, p, 0.5f);
        foreach (var h in s.Layers.Holes) Line(canvas, p, h.Route, h.Hole.Number == selected ? 3 : 1.6f);
        using var white = Fill(SKColors.White); using var ink = Fill(Ink); using var edge = Stroke(Ink, 1.5f);
        using var font = new SKFont(Semibold.Value, 13) { Subpixel = true };
        foreach (var h in s.Layers.Holes) { var g = p.Map(h.Route[^1]); canvas.DrawCircle(g, 3.5f, white); canvas.DrawCircle(g, 3.5f, edge); }
        foreach (var h in s.Layers.Holes)
        {
            // Just behind the tee, so the number leaves the start of the line clear.
            SKPoint tee = p.Map(h.Route[0]), next = p.Map(h.Route[1]);
            float dx = tee.X - next.X, dy = tee.Y - next.Y, d = Math.Max(1, MathF.Sqrt(dx * dx + dy * dy));
            var at = new SKPoint(tee.X + dx / d * 12, tee.Y + dy / d * 12);
            canvas.DrawCircle(at, 12, ink);
            canvas.DrawText(h.Hole.Number.ToString(), at.X, at.Y + 4.7f, SKTextAlign.Center, font, white);
        }
    });

    /// <summary>One hole from above, laid left to right, with the most it was raised or lowered marked.</summary>
    public static SKBitmap FromAbove(SaveComparison c, int hole, int width, int height, float scale = 1) => Page(width, height, scale, Sheet, canvas =>
    {
        var line = c.LineOf(hole);
        if (line.Count < 2) return;
        var along = line[^1] - line[0];
        // The rotation that lays tee to green along the page.
        double turn = -Math.Atan2(along.Z, along.X) * 180 / Math.PI;
        var room = new Vec2(-along.Normalized().Z, along.Normalized().X) * (SaveComparison.ReachYards * 0.9144);
        var p = MapProjection.Fit(line.SelectMany(q => new[] { q, q + room, q - room }).ToList(), new SKRect(24, 0, width - 24, height), turn, 1.06);
        DrawGround(canvas, c, p, 1);
        Line(canvas, p, line, 2.2f);
        var h = c.Holes.First(x => x.Number == hole);
        using var small = new SKFont(Regular.Value, 14) { Subpixel = true }; using var label = new SKFont(Semibold.Value, 15) { Subpixel = true };
        SKPoint tee = p.Map(line[0]), green = p.Map(line[^1]);
        Halo(canvas, $"{hole} tee", tee.X, tee.Y + 24, SKTextAlign.Center, small);
        Halo(canvas, $"{hole} green", green.X, green.Y + 30, SKTextAlign.Center, small);
        if (!h.Changed) return;
        bool up = h.RaisedFeet > h.LoweredFeet;
        var at = p.Map(up ? h.RaisedAt : h.LoweredAt);
        using var ring = Stroke(Ink, 2.5f);
        canvas.DrawCircle(at, 7, ring);
        string text = up ? $"raised {h.RaisedFeet:0.0} ft" : $"lowered {h.LoweredFeet:0.0} ft";
        bool left = at.X > label.MeasureText(text) + 24;
        Halo(canvas, text, at.X + (left ? -14 : 14), at.Y + 5, left ? SKTextAlign.Right : SKTextAlign.Left, label);
    });

    /// <summary>The ground under the line of play: the earlier save dashed, the later one solid, what moved between them filled.</summary>
    public static SKBitmap AlongTheLine(SaveComparison c, int hole, int width, int height, float scale = 1) => Page(width, height, scale, SKColors.White, canvas =>
    {
        var g = c.Profile(hole);
        if (g.Count < 2) return;
        float x0 = 52, x1 = width - 17, y0 = height - 48, y1 = 52;
        double low = Math.Floor(g.Min(q => Math.Min(q.BeforeFeet, q.AfterFeet)) / 10) * 10, span = g.Max(q => Math.Max(q.BeforeFeet, q.AfterFeet)) - low, end = g[^1].Yards;
        double step = span <= 50 ? 10 : span <= 120 ? 20 : 50, top = Math.Max(step, Math.Ceiling(span / step) * step);
        float X(double yards) => x0 + (float)(yards / end) * (x1 - x0);
        float Y(double feet) => y0 - (float)((feet - low) / top) * (y0 - y1);
        using var font = new SKFont(Regular.Value, 13) { Subpixel = true };
        using var quiet = Fill(Quiet); using var rule = Stroke(Rule, 1); using var ink = Fill(Ink);
        for (double k = 0; k <= top + 0.1; k += step) { canvas.DrawLine(x0, Y(low + k), x1, Y(low + k), rule); canvas.DrawText($"{k:0}", x0 - 8, Y(low + k) + 4.5f, SKTextAlign.Right, font, quiet); }
        for (int k = 0; k < end; k += 100) canvas.DrawText($"{k}", X(k), y0 + 20, SKTextAlign.Center, font, quiet);
        canvas.DrawText("Height, ft", x0, 20, SKTextAlign.Left, font, quiet);
        canvas.DrawText("Yards from the back tee", x1, y0 + 40, SKTextAlign.Right, font, quiet);

        using var up = Fill(Raised.WithAlpha(72)); using var down = Fill(Lowered.WithAlpha(72));
        for (int i = 1; i < g.Count; i++)
        {
            GroundPoint a = g[i - 1], b = g[i];
            double d = a.AfterFeet - a.BeforeFeet + b.AfterFeet - b.BeforeFeet;
            if (Math.Abs(d) < 0.1) continue;
            using var shape = new SKPathBuilder();
            shape.AddPoly([new(X(a.Yards), Y(a.BeforeFeet)), new(X(b.Yards), Y(b.BeforeFeet)), new(X(b.Yards), Y(b.AfterFeet)), new(X(a.Yards), Y(a.AfterFeet))], true);
            using var path = shape.Detach();
            var paint = d > 0 ? up : down; paint.IsAntialias = false;   // neighbours share an edge: smoothing would leave a seam
            canvas.DrawPath(path, paint);
        }
        void Curve(Func<GroundPoint, double> feet, SKPaint paint)
        {
            using var b = new SKPathBuilder(); b.AddPoly(g.Select(q => new SKPoint(X(q.Yards), Y(feet(q)))).ToArray(), false);
            using var path = b.Detach(); canvas.DrawPath(path, paint);
        }
        using var was = Stroke(Dashed, 2); using var dash = SKPathEffect.CreateDash([6, 4], 0); was.PathEffect = dash;
        using var now = Stroke(Ink, 2.5f);
        Curve(q => q.BeforeFeet, was); Curve(q => q.AfterFeet, now);
        canvas.DrawLine(width - 252, 16, width - 226, 16, was); canvas.DrawText("Earlier save", width - 220, 20, SKTextAlign.Left, font, ink);
        canvas.DrawLine(width - 116, 16, width - 90, 16, now); canvas.DrawText("Later save", width - 84, 20, SKTextAlign.Left, font, ink);
    });

    /// <summary>Hillshade, water, contours and the designer's surfaces, quiet, with what moved laid over them.</summary>
    static void DrawGround(SKCanvas canvas, SaveComparison c, MapProjection p, float weight)
    {
        var s = c.After;
        Raster(canvas, s.Field, p, (ix, iz) => Shade(s, ix, iz));
        using (var minor = Stroke(SKColor.Parse("#A98B6A").WithAlpha(70), 0.6f * weight)) using (var major = Stroke(SKColor.Parse("#8A5A2B").WithAlpha(110), 1.2f * weight))
            foreach (var line in s.Contours) if (line.Index || weight >= 1) Shape(canvas, p, line.Points, false, line.Index ? major : minor);
        using (var fairway = Fill(SKColor.Parse("#8FBF86").WithAlpha(90))) using (var green = Fill(SKColor.Parse("#5FA85C").WithAlpha(170)))
        using (var sand = Fill(SKColor.Parse("#E9D9A8").WithAlpha(220))) using (var edge = Stroke(SKColor.Parse("#4F7F3F").WithAlpha(150), 0.8f * weight))
        {
            foreach (var o in s.Layers.Fairways) { Shape(canvas, p, o, true, fairway); Shape(canvas, p, o, true, edge); }
            foreach (var o in s.Layers.Greens) { Shape(canvas, p, o, true, green); Shape(canvas, p, o, true, edge); }
            foreach (var o in s.Layers.BunkerAreas) Shape(canvas, p, o, true, sand);
        }
        int w = s.Field.Width;
        Raster(canvas, s.Field, p, (ix, iz) =>
        {
            double d = c.ChangeFeet[iz * w + ix], t = Math.Min(1, Math.Abs(d) / FullFeet);
            return Math.Abs(d) < SaveComparison.LeastFeet ? SKColors.Transparent : (d > 0 ? Raised : Lowered).WithAlpha((byte)(255 * (0.28 + 0.6 * t)));
        });
    }

    static SKColor Shade(TerrainMap.TerrainSurvey s, int ix, int iz)
    {
        var f = s.Field;
        int x0 = Math.Max(0, ix - 1), x1 = Math.Min(f.Width - 1, ix + 1), z0 = Math.Max(0, iz - 1), z1 = Math.Min(f.Height - 1, iz + 1);
        double dx = (f[x1, iz] - f[x0, iz]) / Math.Max(1e-9, (x1 - x0) * f.Cell), dz = (f[ix, z1] - f[ix, z0]) / Math.Max(1e-9, (z1 - z0) * f.Cell);
        // Lit from the north-west, which is +X and −Z in the game's world, 45° up.
        double light = Math.Clamp((-dx * 0.5 + dz * 0.5 + Math.Sqrt(0.5)) / Math.Sqrt(1 + dx * dx + dz * dz), 0, 1);
        if (s.IsWet(f.CellCentre(ix, iz))) return new SKColor(0xB9, 0xD3, 0xDD);
        double k = 0.72 + 0.4 * light;
        return new SKColor(Tone(240 * k), Tone(243 * k), Tone(230 * k));
        static byte Tone(double v) => (byte)Math.Clamp(v, 0, 255);
    }

    /// <summary>One colour a ground cell, laid under the projection as an image.</summary>
    static void Raster(SKCanvas canvas, Heightfield f, MapProjection p, Func<int, int, SKColor> colour)
    {
        var pixels = new SKColor[f.Width * f.Height];
        Parallel.For(0, f.Height, iz => { for (int ix = 0; ix < f.Width; ix++) pixels[iz * f.Width + ix] = colour(ix, iz); });
        using var cells = new SKBitmap(new SKImageInfo(f.Width, f.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul)) { Pixels = pixels };
        using var image = SKImage.FromBitmap(cells);
        SKPoint o = p.Map(f.Origin), x = p.Map(f.Origin + new Vec2(f.Cell, 0)), z = p.Map(f.Origin + new Vec2(0, f.Cell));
        canvas.Save();
        canvas.Concat(new SKMatrix(x.X - o.X, z.X - o.X, o.X, x.Y - o.Y, z.Y - o.Y, o.Y, 0, 0, 1));
        canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        canvas.Restore();
    }

    static void Shape(SKCanvas canvas, MapProjection p, IReadOnlyList<Vec2> points, bool close, SKPaint paint) { using var path = p.Path(points, close); canvas.DrawPath(path, paint); }

    static void Line(SKCanvas canvas, MapProjection p, IReadOnlyList<Vec2> route, float width)
    {
        using var ink = Stroke(Ink, width);
        Shape(canvas, p, route, false, ink);
    }

    static void Halo(SKCanvas canvas, string text, float x, float y, SKTextAlign align, SKFont font)
    {
        using var halo = Stroke(SKColors.White, 4); using var ink = Fill(Ink);
        canvas.DrawText(text, x, y, align, font, halo); canvas.DrawText(text, x, y, align, font, ink);
    }

    static SKPaint Fill(SKColor colour) => new() { Color = colour, IsAntialias = true };
    static SKPaint Stroke(SKColor colour, float width) => new() { Color = colour, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = width, StrokeJoin = SKStrokeJoin.Round, StrokeCap = SKStrokeCap.Round };
}
