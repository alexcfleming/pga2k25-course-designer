using System.Globalization;
using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.TerrainMap;

/// <summary>How the sketches are coloured on the picture: the Studio map's three choices.</summary>
public enum SketchInk { ByType, ByHole, Plain }

/// <summary>What the picture shows, taken from how the live map is set.</summary>
public sealed record SharePictureOptions
{
    /// <summary>The map's own look. Its grid, hilltops and small routing labels are left off so the sketches read clearly.</summary>
    public TerrainMapOptions Map { get; init; } = new();
    public SketchInk Ink { get; init; } = SketchInk.ByType;
    public double Opacity { get; init; } = 0.9;
    /// <summary>Also the shot lines and aim points, dashed.</summary>
    public bool ShotLines { get; init; }
    /// <summary>The scanned pencil instead of the traced lines and fills.</summary>
    public bool RawPencil { get; init; }
    public DateTime Date { get; init; } = DateTime.Today;
}

public sealed record SharePictureResult(string Path, SKSizeI Size, long Bytes, int Sketched);

/// <summary>
/// One picture of the whole course with every hole's sketch on the terrain, to send to someone while the course is still
/// being drawn. A JPG kept small enough to email; making another replaces it.
/// </summary>
public static class SharePicture
{
    /// <summary>Mail and chat apps, and some shared drives, turn away larger pictures.</summary>
    public const long MostBytes = 6_000_000;

    public static string PathFor(string outputDir, string courseStem) => Path.Combine(outputDir, $"{courseStem} - Share Picture.jpg");

    public static SharePictureResult Write(TerrainSurvey survey, string sketchFolder, string path, SharePictureOptions options)
    {
        var set = HoleSketches.Load(sketchFolder);
        var sheets = set.Sheets.Where(m => m.Frame.Length == 4).OrderBy(m => m.Hole)
            .Select(m => new SharedSheet(m, m.Lines.Length > 0 ? HoleSketches.LoadLines(Path.Combine(sketchFolder, m.Lines)) : null, Path.Combine(sketchFolder, m.Pencil)))
            .Where(s => s.Lines is not null || File.Exists(s.PencilPath)).ToList();
        if (sheets.Count == 0) throw new InvalidOperationException("There are no sketches to put on the picture yet.");

        using var renderer = SharePictureRenderer.For(survey, sheets, set.Fairways, options);
        using var surface = SKSurface.Create(new SKImageInfo(renderer.Size.Width, renderer.Size.Height, SKColorType.Rgba8888, SKAlphaType.Premul))
            ?? throw new InvalidOperationException($"Could not allocate a {renderer.Size.Width} × {renderer.Size.Height} px picture.");
        renderer.Draw(surface.Canvas);
        using var image = surface.Snapshot();
        SKData? data = null;
        try
        {
            foreach (int quality in new[] { 88, 78, 65, 50 })
            {
                data?.Dispose();
                data = image.Encode(SKEncodedImageFormat.Jpeg, quality);
                if (data.Size <= MostBytes) break;
            }
            // Whole or not at all: a picture being replaced stays until the new one is written.
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            string fresh = path + ".new";
            try
            {
                using (var file = File.Create(fresh)) data!.SaveTo(file);
                File.Move(fresh, path, overwrite: true);
            }
            catch { File.Delete(fresh); throw; }
            return new SharePictureResult(path, renderer.Size, data!.Size, sheets.Count);
        }
        finally { data?.Dispose(); }
    }
}

internal sealed record SharedSheet(HoleSketch Sheet, SketchLines? Lines, string PencilPath);

/// <summary>Draws the picture: a title, the terrain with the sketches over it and a badge at each back tee, and the key.</summary>
internal sealed class SharePictureRenderer : TerrainInk
{
    /// <summary>The map's longer side, and the narrowest page the title and key fit on (px).</summary>
    const float LongSide = 4000, NarrowestPage = 1700;
    /// <summary>Ground kept round the holes and sketches (m).</summary>
    const double Around = 60;
    const float Side = 60, Top = 230, KeyRow = 52, BadgeWidth = 176, BadgeHeight = 54;
    static readonly SKColor Cream = SKColor.Parse("#F4F1EA"), Gold = SKColor.Parse("#B09766");

    readonly TerrainSurvey _s;
    readonly IReadOnlyList<SharedSheet> _sheets;
    readonly IReadOnlyList<SketchShape> _fairways;
    readonly SharePictureOptions _look;
    readonly SKRect _map;
    readonly MapProjection _p;
    readonly SKTypeface _title, _text, _slant;
    readonly List<List<KeyEntry>> _key;

    sealed record KeyEntry(string Name, SKColor Colour, bool Line, float Width);

    public SKSizeI Size { get; }

    public static SharePictureRenderer For(TerrainSurvey s, IReadOnlyList<SharedSheet> sheets, IReadOnlyList<SketchShape> fairways, SharePictureOptions look)
    {
        var (min, max) = Window(s, sheets, look.RawPencil);
        double ppm = LongSide / Math.Max(max.X - min.X, max.Z - min.Z);
        var map = look.Map with { PixelsPerMetre = ppm, GridYards = 0, ShowSummits = false };
        return new SharePictureRenderer(s, sheets, fairways, look, map, min, max);
    }

    SharePictureRenderer(TerrainSurvey s, IReadOnlyList<SharedSheet> sheets, IReadOnlyList<SketchShape> fairways, SharePictureOptions look, TerrainMapOptions map, Vec2 min, Vec2 max)
        : base(map, (float)(map.PixelsPerMetre * 0.87))
    {
        (_s, _sheets, _fairways, _look) = (s, sheets, fairways, look);
        _title = Lora("Lora[wght].ttf", 700, SKFontStyle.Bold);
        _text = Lora("Lora[wght].ttf", 450, SKFontStyle.Normal);
        _slant = Lora("Lora-Italic[wght].ttf", 450, SKFontStyle.Italic);
        float w = (float)((max.X - min.X) * map.PixelsPerMetre), h = (float)((max.Z - min.Z) * map.PixelsPerMetre);
        float page = Math.Max(w + 2 * Side, NarrowestPage);
        _map = SKRect.Create((page - w) / 2, Top, w, h);
        _p = MapProjection.Fit([min, max, new Vec2(min.X, max.Z), new Vec2(max.X, min.Z)], _map, MapProjection.NorthUpRotation, padding: 1.0);
        _key = KeyRows(page - 2 * Side - ScaleWidth - 170);
        Size = new SKSizeI((int)Math.Ceiling(page), (int)Math.Ceiling(_map.Bottom + 62 + KeyRow * _key.Count + 60));
    }

    static SKTypeface Lora(string file, float weight, SKFontStyle style)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fonts", "lora", file);
        return ScorecardMapRenderer.Weight(File.Exists(path) ? SKTypeface.FromFile(path) : null, weight) ?? SKTypeface.FromFamilyName("Georgia", style);
    }

    /// <summary>The ground to show: the routing and everything drawn, with some round it, inside what was surveyed.</summary>
    static (Vec2 Min, Vec2 Max) Window(TerrainSurvey s, IReadOnlyList<SharedSheet> sheets, bool raw)
    {
        var points = s.Holes.SelectMany(h => h.Route).ToList();
        foreach (var sheet in sheets)
        {
            if (raw || sheet.Lines is null) { points.AddRange(sheet.Sheet.FrameCorners()); continue; }
            foreach (var line in sheet.Lines.Lines.Where(l => !l.Construction)) points.AddRange(Along(line.Xz));
            foreach (var shape in sheet.Lines.Shapes) points.AddRange(shape.Points());
        }
        points.RemoveAll(p => p.X < s.Min.X || p.X > s.Max.X || p.Z < s.Min.Z || p.Z > s.Max.Z);
        if (points.Count == 0) return (s.Min, s.Max);
        return (new Vec2(Math.Max(s.Min.X, points.Min(p => p.X) - Around), Math.Max(s.Min.Z, points.Min(p => p.Z) - Around)),
            new Vec2(Math.Min(s.Max.X, points.Max(p => p.X) + Around), Math.Min(s.Max.Z, points.Max(p => p.Z) + Around)));
    }

    static IEnumerable<Vec2> Along(double[] xz) { for (int i = 0; i + 1 < xz.Length; i += 2) yield return new Vec2(xz[i], xz[i + 1]); }

    public void Draw(SKCanvas canvas)
    {
        canvas.Clear(Cream);
        canvas.Save();
        canvas.ClipRect(_map);
        DrawGround(canvas);
        if (Filled) DrawFills(canvas);
        foreach (var h in _s.Holes) DrawRoute(canvas, h);
        foreach (var sheet in _sheets) if (Traced(sheet)) DrawLines(canvas, sheet); else DrawPencil(canvas, sheet);
        DrawBadges(canvas);
        canvas.Restore();
        using (var frame = Stroke(Ink, 2.5f)) canvas.DrawRect(_map, frame);
        DrawTitle(canvas);
        DrawKey(canvas);
    }

    void DrawGround(SKCanvas canvas)
    {
        using (var paper = Fill(Paper)) canvas.DrawRect(_map, paper);
        if (_o.Shading != ReliefShading.None || _s.SeaLevelMetres is not null) DrawShading(canvas, _s, _p);
        if (_o.ShowFeatures) DrawFeatures(canvas, _s, _p);
        DrawShoreline(canvas, _s, _p);
        var routes = _s.Holes.Select(h => h.Route.Select(_p.Map).ToArray()).ToList();
        var obstacles = new List<SKRect>();
        DrawContours(canvas, _s, _p, _map, routes, obstacles);
        DrawPaintedWater(canvas, _s, _p);
        DrawPlanting(canvas, _s, _p, _map, _o.Planting);
        DrawLandmarks(canvas, _s, _p, routes, obstacles);
    }

    // ───────────────────────────── the sketches ─────────────────────────────

    bool Traced(SharedSheet s) => s.Lines is not null && !_look.RawPencil;
    bool Filled => _look.Ink == SketchInk.ByType && !_look.RawPencil;
    byte Alpha(double solid) => (byte)Math.Round(255 * Math.Clamp(solid * _look.Opacity, 0, 1));

    /// <summary>As on the live map: by type, a sheet with no shapes keeps its hole's colour.</summary>
    SKColor PenOf(SharedSheet s) =>
        _look.Ink == SketchInk.ByHole || _look.Ink == SketchInk.ByType && s.Lines is not { Shapes.Count: > 0 } ? SketchColours.OfHole(s.Sheet.Hole) : SketchColours.Pen;

    IEnumerable<SketchShape> Shapes => _fairways.Concat(_sheets.Where(Traced).SelectMany(s => s.Lines!.Shapes));

    SKPath PathOf(SketchShape shape)
    {
        using var b = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
        foreach (var ring in new[] { shape.Xz }.Concat(shape.Islands ?? [])) b.AddPoly(Along(ring).Select(_p.Map).ToArray(), true);
        return b.Detach();
    }

    /// <summary>One fill a kind, so shapes drawn on two sheets don't darken where they overlap.</summary>
    void DrawFills(SKCanvas canvas)
    {
        foreach (var (kind, _, colour, solid) in SketchColours.Fills)
        {
            var all = new SKPath();
            foreach (var shape in Shapes.Where(s => s.Kind == kind))
            {
                using var path = PathOf(shape);
                if (all.Op(path, SKPathOp.Union) is not { } both) continue;
                all.Dispose();
                all = both;
            }
            using var fill = Fill(colour.WithAlpha(Alpha(solid)));
            canvas.DrawPath(all, fill);
            all.Dispose();
        }
    }

    void DrawRoute(SKCanvas canvas, HoleRouting h)
    {
        using var paint = Stroke(Ink.WithAlpha(110), 2.2f);
        using var dash = SKPathEffect.CreateDash([12, 9], 0);
        paint.PathEffect = dash;
        using var path = _p.Path(h.Route, false);
        canvas.DrawPath(path, paint);
    }

    void DrawLines(SKCanvas canvas, SharedSheet sheet)
    {
        var pen = PenOf(sheet);
        using var dash = SKPathEffect.CreateDash([10, 8], 0);
        foreach (var line in sheet.Lines!.Lines)
        {
            if (line.Xz.Length < 4 || line.Construction && !_look.ShotLines) continue;
            using var b = new SKPathBuilder();
            b.AddPoly(Along(line.Xz).Select(_p.Map).ToArray(), false);
            using var path = b.Detach();
            var colour = line.Boundary && _look.Ink != SketchInk.Plain ? SketchColours.OutOfBounds : pen;
            using var paint = Stroke(colour.WithAlpha(Alpha(1)), line.Construction ? 2 : line.Fine ? 1.7f : 3.4f);
            paint.StrokeCap = SKStrokeCap.Round;
            paint.StrokeJoin = SKStrokeJoin.Round;
            if (line.Construction) paint.PathEffect = dash;
            canvas.DrawPath(path, paint);
        }
    }

    /// <summary>The scanned pencil itself, laid on its frame, in the sheet's colour.</summary>
    void DrawPencil(SKCanvas canvas, SharedSheet sheet)
    {
        if (!File.Exists(sheet.PencilPath)) return;
        using var bitmap = SKBitmap.Decode(sheet.PencilPath);
        if (bitmap is null) return;
        var c = sheet.Sheet.FrameCorners();
        SKPoint p0 = _p.Map(c[0]), p1 = _p.Map(c[1]), p3 = _p.Map(c[3]);
        float w = bitmap.Width, h = bitmap.Height;
        canvas.Save();
        canvas.Concat(new SKMatrix((p1.X - p0.X) / w, (p3.X - p0.X) / h, p0.X, (p1.Y - p0.Y) / w, (p3.Y - p0.Y) / h, p0.Y, 0, 0, 1));
        using var image = SKImage.FromBitmap(bitmap);
        using var tint = SKColorFilter.CreateBlendMode(PenOf(sheet).WithAlpha(Alpha(1)), SKBlendMode.SrcIn);
        using var paint = new SKPaint { ColorFilter = tint };
        canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
        canvas.Restore();
    }

    // ───────────────────────────── hole badges ─────────────────────────────

    const int Coarse = 4;

    /// <summary>Everything drawn, at a quarter size: where a badge would cover a sketch.</summary>
    SKBitmap Busy()
    {
        var busy = new SKBitmap(Size.Width / Coarse + 1, Size.Height / Coarse + 1);
        using var canvas = new SKCanvas(busy);
        canvas.Clear(SKColors.Transparent);
        canvas.Scale(1f / Coarse);
        using var fill = Fill(SKColors.Black);
        using var stroke = Stroke(SKColors.Black, 8);
        foreach (var shape in Shapes) { using var path = PathOf(shape); canvas.DrawPath(path, fill); }
        foreach (var line in _sheets.Where(Traced).SelectMany(s => s.Lines!.Lines).Where(l => l.Xz.Length >= 4 && (!l.Construction || _look.ShotLines)))
        {
            using var b = new SKPathBuilder();
            b.AddPoly(Along(line.Xz).Select(_p.Map).ToArray(), false);
            using var path = b.Detach();
            canvas.DrawPath(path, stroke);
        }
        foreach (var sheet in _sheets) if (!Traced(sheet)) DrawPencil(canvas, sheet);
        if (_s.InlandWater is { } water)
            foreach (var line in water.Outlines) { using var pond = _p.Path(line, true); canvas.DrawPath(pond, fill); }
        foreach (var mark in _s.Landmarks.Where(l => !l.Minor))
        {
            var at = _p.Map(mark.Position);
            canvas.DrawRect(SKRect.Create(at.X - 15, at.Y - 20, 30 + 5 * _u * mark.Label.Length, 40), fill);
        }
        return busy;
    }

    /// <summary>Each hole's number, par and yards by its back tee, where it covers the least of the sketches no other badge, and nearer to that tee than to another.</summary>
    void DrawBadges(SKCanvas canvas)
    {
        using var busy = Busy();
        var taken = new List<SKRect>();
        foreach (var h in _s.Holes.Where(h => h.Route.Count > 0))
        {
            var box = BadgeBox(h, busy, taken);
            taken.Add(box);
            using var paper = Fill(Cream.WithAlpha(238));
            using var edge = Stroke(Ink, 1.6f);
            using var disc = Fill(_look.Ink == SketchInk.ByHole ? SketchColours.OfHole(h.Hole.Number) : Ink);
            canvas.DrawRoundRect(box, BadgeHeight / 2, BadgeHeight / 2, paper);
            canvas.DrawRoundRect(box, BadgeHeight / 2, BadgeHeight / 2, edge);
            canvas.DrawCircle(box.Left + BadgeHeight / 2, box.MidY, 24, disc);
            Text(canvas, h.Hole.Number.ToString(CultureInfo.InvariantCulture), box.Left + BadgeHeight / 2, box.MidY + 10, 29, _title, SKColors.White, SKTextAlign.Center);
            Text(canvas, $"Par {h.Hole.Par}", box.Left + 59, box.MidY - 3, 21, _title, Ink);
            Text(canvas, $"{h.Yards} yds", box.Left + 59, box.MidY + 19, 20, _text, Ink);
        }
    }

    SKRect BadgeBox(HoleRouting h, SKBitmap busy, List<SKRect> taken)
    {
        var tee = _p.Map(h.Route[0]);
        var next = _p.Map(h.Route[Math.Min(1, h.Route.Count - 1)]);
        var back = new SKPoint(tee.X - next.X, tee.Y - next.Y);   // away from the hole
        float length = Math.Max(1, back.Length);
        var best = SKRect.Create(tee.X - BadgeWidth / 2, tee.Y - BadgeHeight / 2, BadgeWidth, BadgeHeight);
        float least = float.MaxValue;
        var others = _s.Holes.Where(o => o != h && o.Route.Count > 0).Select(o => _p.Map(o.Route[0])).ToList();
        for (int ring = 0; ring < 10; ring++)
            for (int turn = 0; turn < 24; turn++)
            {
                double angle = turn * Math.PI / 12;
                float x = (float)Math.Cos(angle), y = (float)Math.Sin(angle), far = 52 + 16 * ring;
                var box = SKRect.Create(tee.X + x * (far + Math.Abs(x) * 62) - BadgeWidth / 2, tee.Y + y * far - BadgeHeight / 2, BadgeWidth, BadgeHeight);
                if (!_map.Contains(box) || taken.Any(t => t.IntersectsWith(SKRect.Inflate(box, 8, 8)))) continue;
                int covers = 0;
                for (float px = box.Left - 4; px <= box.Right + 4; px += 8)
                    for (float py = box.Top - 4; py <= box.Bottom + 4; py += 8)
                        if (busy.GetPixel((int)(px / Coarse), (int)(py / Coarse)).Alpha > 0) covers++;
                float cost = covers * 6 + far - 20 * (x * back.X + y * back.Y) / length;
                // Beside another hole's tee it would be read as that hole's.
                float own = Away(box, tee), near = others.Count == 0 ? float.MaxValue : others.Min(o => Away(box, o));
                if (near < 1.5f * own + 20) cost += 150;
                if (cost < least) (least, best) = (cost, box);
            }
        return best;
    }

    /// <summary>How far a point is from the nearest edge of a box; 0 inside it.</summary>
    static float Away(SKRect box, SKPoint p) =>
        new SKPoint(Math.Max(0, Math.Max(box.Left - p.X, p.X - box.Right)), Math.Max(0, Math.Max(box.Top - p.Y, p.Y - box.Bottom))).Length;

    // ───────────────────────────── title and key ─────────────────────────────

    void DrawTitle(SKCanvas canvas)
    {
        float right = Size.Width - Side;
        string state = "Work in progress", date = _look.Date.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
        string name = string.IsNullOrWhiteSpace(_s.Course.Name) ? "Untitled course" : _s.Course.Name.Trim();
        float room = right - Side - Measure(state, _slant, 44) - 50, size = 82;
        size = Math.Max(30, Math.Min(size, size * room / Measure(name, _title, size)));
        Text(canvas, name, Side, 122, size, _title, Ink);
        Text(canvas, $"Hole sketches over the terrain, {_sheets.Select(s => s.Sheet.Hole).Distinct().Count()} of {_s.Holes.Count} holes", Side, 182, 40, _text, Grey);
        Text(canvas, state, right, 122, 44, _slant, Gold, SKTextAlign.Right);
        Text(canvas, date, right, 182, 36, _text, Grey, SKTextAlign.Right);
    }

    static float Measure(string text, SKTypeface face, float size)
    {
        using var font = new SKFont(face, size);
        return Math.Max(1, font.MeasureText(text));
    }

    /// <summary>200 yds on the map, or 100 or 50 where the holes are drawn large.</summary>
    int ScaleYards => new[] { 200, 100, 50 }.FirstOrDefault(y => y * PerYard <= 700, 50);
    float PerYard => (float)(_o.PixelsPerMetre / TerrainSurvey.YardsPerMetre);
    float ScaleWidth => ScaleYards * PerYard;

    List<List<KeyEntry>> KeyRows(float width)
    {
        var entries = new List<(string Name, SKColor Colour, bool Line)>();
        if (Filled) entries.AddRange(SketchColours.Fills.Where(f => f.Name.Length > 0 && Shapes.Any(s => s.Kind == f.Kind)).Select(f => (f.Name, f.Colour, false)));
        else if (_look.Ink != SketchInk.ByHole) entries.Add((_look.RawPencil ? "Pencil" : "Pen line", SketchColours.Pen, true));
        if (_look.Ink != SketchInk.Plain && _sheets.Where(Traced).Any(s => s.Lines!.Lines.Any(l => l.Boundary))) entries.Add(("Out of bounds", SketchColours.OutOfBounds, true));
        if (_o.Shading == ReliefShading.Slope) entries.AddRange(SlopeClasses.Select(c => (c.Label.Replace("  ", " "), c.C, false)));
        var rows = new List<List<KeyEntry>> { new() };
        float used = 0;
        foreach (var (name, colour, line) in entries)
        {
            float wide = (line ? 56 : 44) + Measure(name, _text, 32) + 42;
            if (used > 0 && used + wide > width) { rows.Add([]); used = 0; }
            rows[^1].Add(new KeyEntry(name, colour, line, wide));
            used += wide;
        }
        return rows;
    }

    void DrawKey(SKCanvas canvas)
    {
        float first = _map.Bottom + 62, y = first;
        foreach (var row in _key)
        {
            float x = Side;
            foreach (var entry in row)
            {
                if (entry.Line) { using var pen = Stroke(entry.Colour, 4.5f); canvas.DrawLine(x, y - 9, x + 44, y - 9, pen); }
                else
                {
                    using var fill = Fill(entry.Colour);
                    canvas.DrawRoundRect(SKRect.Create(x, y - 25, 32, 32), 6, 6, fill);
                }
                Text(canvas, entry.Name, x + (entry.Line ? 56 : 44), y + 2, 32, _text, Ink);
                x += entry.Width;
            }
            y += KeyRow;
        }
        Text(canvas, $"Contours every {_s.IntervalFeet.ToString("0.##", CultureInfo.InvariantCulture)} ft. Created using Alex Fleming's Course Designer Studio.", Side, y + 10, 28, _text, Grey);

        float right = Size.Width - Side, left = right - ScaleWidth;
        using (var bar = Stroke(Ink, 4))
        {
            canvas.DrawLine(left, first - 4, right, first - 4, bar);
            foreach (float at in new[] { left, (left + right) / 2, right }) canvas.DrawLine(at, first - 16, at, first + 4, bar);
        }
        Text(canvas, "0", left, first + 42, 28, _text, Ink);
        Text(canvas, $"{ScaleYards} yds", right, first + 42, 28, _text, Ink, SKTextAlign.Right);
        float north = left - 80;
        using var b = new SKPathBuilder();
        b.AddPoly([new SKPoint(north, first - 40), new SKPoint(north + 18, first + 8), new SKPoint(north, first - 4), new SKPoint(north - 18, first + 8)], true);
        using var arrow = b.Detach();
        using var ink = Fill(Ink);
        canvas.DrawPath(arrow, ink);
        Text(canvas, "N", north, first + 42, 28, _title, Ink, SKTextAlign.Center);
    }
}
