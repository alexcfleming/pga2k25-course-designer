using System.Globalization;
using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>The Hodge Map's page: the old paper and its faint washes as a picture, and every inked line over it.</summary>
public sealed partial class HodgeMapRenderer
{
    static readonly SKColor Ink = SKColor.Parse("#2E2719"), SoftInk = SKColor.Parse("#5B4E33"), Ochre = SKColor.Parse("#B48A3A"), OchreLight = SKColor.Parse("#D9B566"),
        Paper = SKColor.Parse("#E5D6AA"), PaperEdge = SKColor.Parse("#CDB67F"), Foxing = SKColor.Parse("#A07F45"), SeaWash = SKColor.Parse("#B9B39B"), GroundWash = SKColor.Parse("#F1E6C3"),
        FairwayWash = SKColor.Parse("#C6C58F"), Green = SKColor.Parse("#A9AE72"), Leaf = SKColor.Parse("#B9B684"), TeeFill = SKColor.Parse("#EFE3BE");

    const int W = (int)PageW, H = (int)PageH;

    static SKPaint Fill(SKColor c, byte alpha = 255) => new() { IsAntialias = true, Color = c.WithAlpha(alpha) };
    static SKPaint Pen(SKColor c, float width, byte alpha = 255, float[]? dash = null) => new()
    {
        IsAntialias = true, Color = c.WithAlpha(alpha), Style = SKPaintStyle.Stroke, StrokeWidth = width, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round,
        PathEffect = dash is null ? null : SKPathEffect.CreateDash(dash, 0),
    };

    static void Say(SKCanvas c, string text, float x, float y, SKTypeface face, float size, SKTextAlign align = SKTextAlign.Center, float track = 0, float most = 2000) =>
        LayeredWoodRenderer.Text(c, text, x, y, face, size, Ink, align, track / size, most);

    public void Draw(SKCanvas canvas, float pxPerUnit, bool jpegArt = false)
    {
        var box = SKRect.Create(PageW, PageH); var smooth = new SKSamplingOptions(SKCubicResampler.Mitchell);
        using (var ground = Ground(pxPerUnit > 1 ? 2 : 1))
            if (jpegArt)
            {
                // A lossless picture would make the PDF tens of MB.
                using var data = ground.Encode(SKEncodedImageFormat.Jpeg, 88); using var jpeg = SKImage.FromEncodedData(data); canvas.DrawImage(jpeg, box, smooth);
            }
            else canvas.DrawImage(ground, box, smooth);
        if (jpegArt) { DrawInk(canvas); return; }   // a PDF keeps its lines sharp
        // The ink is laid on its own sheet and pressed unevenly into the paper.
        using var press = Press();
        canvas.SaveLayer();
        DrawInk(canvas);
        using (var keep = new SKPaint { BlendMode = SKBlendMode.DstIn }) canvas.DrawImage(press, box, new SKSamplingOptions(SKFilterMode.Linear), keep);
        canvas.Restore();
    }

    void DrawInk(SKCanvas c)
    {
        var rnd = new Random(_seed + 5);
        c.Save(); c.ClipRect(NeatLine, antialias: true);
        DrawWater(c);
        Scallop(c, rnd, _ground, 11, 4.2f, 1.9f, 225, 3.3f);
        if (_o.ShowPaths) DrawTracks(c);
        Scallop(c, rnd, _hills, 10, 4.4f, 1.7f, 215, 2.9f);
        Scallop(c, rnd, _hillsInside, 10, 4, 1.5f, 185, 2.9f, part: 0.66f);
        DrawBunkers(c, rnd);
        using (var wash = Fill(Green, 120)) c.DrawPath(_greens, wash);
        using (var edge = Pen(Ink, 1.5f, 225)) c.DrawPath(_greens, edge);
        DrawPlay(c);
        DrawTrees(c, rnd);
        DrawBuildings(c);
        DrawNames(c);
        c.Restore();
        DrawCompass(c);
        DrawScroll(c);
        DrawTable(c, TableBox.Left, TableBox.Top);
        DrawScale(c);
        DrawFrame(c);
    }

    // ---- lines ----------------------------------------------------------------------------------------------------

    /// <summary>A smooth line through the middle of each step between points.</summary>
    static SKPath Smooth(IReadOnlyList<SKPoint> p, bool closed)
    {
        using var b = new SKPathBuilder(); if (p.Count < 2) return b.Detach();
        static SKPoint Mid(SKPoint a, SKPoint z) => new((a.X + z.X) / 2, (a.Y + z.Y) / 2);
        if (closed)
        {
            b.MoveTo(Mid(p[^1], p[0]));
            for (int i = 0; i < p.Count; i++) b.QuadTo(p[i], Mid(p[i], p[(i + 1) % p.Count]));
            b.Close();
        }
        else
        {
            b.MoveTo(p[0]);
            for (int i = 1; i < p.Count - 1; i++) b.QuadTo(p[i], Mid(p[i], p[i + 1]));
            b.LineTo(p[^1]);
        }
        return b.Detach();
    }

    static SKPath Lines(IReadOnlyList<SKPoint> p) { using var b = new SKPathBuilder(); b.AddPoly([.. p], close: false); return b.Detach(); }

    static float Signed(List<SKPoint> ring) { float s = 0; for (int i = 0; i < ring.Count; i++) { SKPoint a = ring[i], z = ring[(i + 1) % ring.Count]; s += a.X * z.Y - z.X * a.Y; } return s / 2; }

    /// <summary>The engraver's wandering dotted edge: small uneven scallops round every outline, set out in dots.</summary>
    void Scallop(SKCanvas c, Random rnd, SKPath shape, float step, float deep, float width, byte alpha, float gap, float part = 1)
    {
        using var b = new SKPathBuilder();
        if (!shape.IsEmpty)
        {
            using var measure = new SKPathMeasure(shape, false);
            do
            {
                float length = measure.Length; if (length < 3 * step) continue;
                var at = new List<SKPoint>(); float start = part < 1 ? rnd.NextSingle() * length : 0;
                for (float t = 0; t < length * part; t += step * (0.65f + 0.91f * rnd.NextSingle())) at.Add(measure.GetPosition((start + t) % length));
                if (at.Count < 3) continue;
                float side = Signed(at) > 0 ? 1 : -1;
                bool open = true;
                for (int i = 0; i < at.Count - (part < 1 ? 1 : 0); i++)
                {
                    SKPoint u = at[i], v = at[(i + 1) % at.Count]; float ex = v.X - u.X, ey = v.Y - u.Y, l = MathF.Sqrt(ex * ex + ey * ey) + 1e-6f;
                    float far = deep * (0.5f + 1.2f * rnd.NextSingle()) * (rnd.NextSingle() > 0.13f ? 1 : -0.7f) * side;
                    if (Under(u, 4) || Under(v, 4)) { open = true; continue; }
                    if (open) { b.MoveTo(u); open = false; }
                    b.QuadTo(new SKPoint((u.X + v.X) / 2 + ey / l * far, (u.Y + v.Y) / 2 - ex / l * far), v);
                }
            } while (measure.NextContour());
        }
        using var path = b.Detach(); using var dots = Pen(SoftInk, width, alpha, [0.01f, gap]);
        c.DrawPath(path, dots);
    }

    /// <summary>The coast, where the file has one: past the plot's edge the water only fades on, unlined.</summary>
    void DrawWater(SKCanvas c)
    {
        using (var bank = Pen(Ink, 1.7f, 225)) c.DrawPath(_water, bank);
        using var coast = Pen(Ink, 3.1f, 235);
        foreach (var ring in Walk(_sea, 5))
        {
            bool On(SKPoint p) { var w = Projection.Unmap(p); return Math.Max(Math.Abs(w.X), Math.Abs(w.Z)) < PlotEdge && !Under(p, 4); }
            int first = ring.FindIndex(p => !On(p)); var run = new List<SKPoint>();
            if (first < 0) { using var whole = Smooth(ring, true); c.DrawPath(whole, coast); continue; }
            void End() { if (run.Count > 8) { using var line = Smooth(run, false); c.DrawPath(line, coast); } run.Clear(); }
            for (int i = 0; i < ring.Count; i++) { var p = ring[(first + i) % ring.Count]; if (On(p)) run.Add(p); else End(); }
            End();
        }
    }

    /// <summary>Paths as single lines and roads as double ones, kept out from under the lettering.</summary>
    void DrawTracks(SKCanvas c)
    {
        c.Save();
        foreach (var box in new[] { ScrollBox, TableBox }) if (!box.IsEmpty) { var b = box; b.Inflate(16, 16); c.ClipRect(b, SKClipOperation.Difference, true); }
        static float Long(List<SKPoint> l) { float t = 0; for (int i = 1; i < l.Count; i++) t += SKPoint.Distance(l[i - 1], l[i]); return t; }
        using (var pen = Pen(Ink, 1.35f, 190))
            foreach (var r in _layers.Paths) { var l = r.Points.Select(Projection.Map).ToList(); if (Long(l) < 20) continue; using var p = Smooth(l, false); c.DrawPath(p, pen); }
        using var b2 = new SKPathBuilder(); using (var wide = Pen(Ink, 6.8f))
        {
            wide.StrokeCap = SKStrokeCap.Butt;
            foreach (var r in _layers.Roads) { var l = r.Points.Select(Projection.Map).ToList(); if (Long(l) < 20) continue; using var p = Smooth(l, false); using var band = wide.GetFillPath(p); if (band is not null) b2.AddPath(band); }
        }
        using var bands = b2.Detach(); using var joined = bands.Simplify() ?? new SKPath(); using var sides = Pen(Ink, 1.4f, 210);
        c.DrawPath(joined, sides);
        c.Restore();
    }

    /// <summary>A touch of ochre, hatched in ink on the upper lip. The smallest bunkers are drawn as one round dot, so they still show.</summary>
    void DrawBunkers(SKCanvas c, Random rnd)
    {
        const float smallest = 60;
        using var b = new SKPathBuilder { FillType = SKPathFillType.EvenOdd }; var rings = new List<(List<SKPoint> Ring, float Area)>();
        foreach (var ring in Walk(_sand, 1.2f))
        {
            float area = Math.Abs(Signed(ring)); var mid = new SKPoint(ring.Average(p => p.X), ring.Average(p => p.Y));
            if (area < smallest && _sandMask.Has(mid)) { b.AddCircle(mid.X, mid.Y, 4.6f); rings.Add((Enumerable.Range(0, 24).Select(i => new SKPoint(mid.X + 4.6f * MathF.Cos(i * MathF.PI / 12), mid.Y + 4.6f * MathF.Sin(i * MathF.PI / 12))).ToList(), 66)); }
            else { b.AddPoly([.. ring], close: true); rings.Add((ring, area)); }
        }
        using var sand = b.Detach(); var all = PageMask.Of(Page, sand);
        using (var wash = Fill(Ochre, 205)) c.DrawPath(sand, wash);
        c.Save(); c.ClipPath(sand, antialias: true); c.Translate(2.4f, 3);
        using (var light = Fill(OchreLight, 150)) c.DrawPath(sand, light);
        c.Restore();
        using (var edge = Pen(Ink, 0.9f, 110)) c.DrawPath(sand, edge);
        using var h = new SKPathBuilder();
        foreach (var (ring, area) in rings)
        {
            float next = 0, gone = 0;
            for (int i = 0; i < ring.Count; i++)
            {
                SKPoint u = ring[i], v = ring[(i + 1) % ring.Count]; float l = SKPoint.Distance(u, v); gone += l; if (gone < next || l < 1e-4f) continue;
                next = gone + 2.1f + 1.1f * rnd.NextSingle();
                float nx = -(v.Y - u.Y) / l, ny = (v.X - u.X) / l;
                if (!all.Has(new SKPoint(u.X + nx * 1.5f, u.Y + ny * 1.5f))) { nx = -nx; ny = -ny; }
                float lit = nx * 0.55f + ny * 0.83f; if (lit <= 0.05f) continue;   // the lip that faces the upper left
                float far = Math.Min(Math.Min(9, 1.5f + 6 * lit), MathF.Sqrt(area) * 0.33f) * (0.6f + 0.55f * rnd.NextSingle());
                h.MoveTo(u); h.LineTo(u.X + nx * far, u.Y + ny * far);
            }
        }
        using var hatch = h.Detach(); using var pen = Pen(Ink, 1.15f, 200); c.DrawPath(hatch, pen);
    }

    /// <summary>Lines of play: dashed for the first nine, dotted for the rest, from an open ring at the tee to a dot at the green.</summary>
    void DrawPlay(SKCanvas c)
    {
        using var away = Pen(Ink, 2.1f, 235, [7, 5.2f]); using var home = Pen(Ink, 2.1f, 235, [0.01f, 5]); using var dot = Fill(Ink); using var tee = Fill(TeeFill); using var ring = Pen(Ink, 1.6f);
        foreach (var (number, points) in _play) { using var line = Lines(points); c.DrawPath(line, number <= 9 ? away : home); }
        foreach (var (_, points) in _play) { c.DrawCircle(points[^1], 3.5f, dot); c.DrawCircle(points[0], 4.2f, tee); c.DrawCircle(points[0], 4.2f, ring); }
    }

    void DrawTrees(SKCanvas c, Random rnd)
    {
        const float r = 5; using var tufts = new SKPathBuilder(); using var shade = new SKPathBuilder();
        foreach (var t in _trees)
        {
            float Uneven() => 0.8f + 0.45f * rnd.NextSingle();
            var ring = Enumerable.Range(0, 6).Select(i => i * MathF.PI / 3).Select(a => new SKPoint(t.X + r * MathF.Cos(a) * Uneven(), t.Y + r * 0.85f * MathF.Sin(a) * Uneven())).ToList();
            using var tuft = Smooth(ring, true); tufts.AddPath(tuft);
            foreach (float a in new[] { 0.25f, 0.95f, 1.65f }) { float x = MathF.Cos(a), y = MathF.Sin(a); shade.MoveTo(t.X + r * 0.25f * x, t.Y + r * 0.25f * y); shade.LineTo(t.X + r * 1.05f * x, t.Y + r * y); }
        }
        using var all = tufts.Detach(); using var dark = shade.Detach();
        using var leaf = Fill(Leaf, 200); using var edge = Pen(Ink, 0.9f, 170); using var strokes = Pen(Ink, 1.3f, 200);
        c.DrawPath(all, leaf); c.DrawPath(all, edge); c.DrawPath(dark, strokes);
    }

    void DrawBuildings(SKCanvas c)
    {
        using var ink = Fill(Ink);
        if (_clubhouse is { } house && !Under(new SKPoint(house.Average(p => p.X), house.Average(p => p.Y)), 10))
        {
            using var b = new SKPathBuilder(); b.AddPoly(house, close: true); using var path = b.Detach();
            using var fill = Fill(SoftInk, 230); using var edge = Pen(Ink, 2); c.DrawPath(path, fill); c.DrawPath(path, edge);
        }
        foreach (var (at, yaw) in _shelters)
        {
            var p = Projection.Map(at); double a = yaw * Math.PI / 180; var way = Projection.MapDirection(new Vec2(Math.Sin(a), Math.Cos(a)));
            c.Save(); c.Translate(p.X, p.Y); c.RotateDegrees(MathF.Atan2(way.Y, way.X) * 180 / MathF.PI); c.DrawRect(-4, -5, 8, 10, ink); c.Restore();
        }
    }

    void DrawNames(SKCanvas c)
    {
        foreach (var (number, box) in _numbers) Say(c, number.ToString(CultureInfo.InvariantCulture), box.MidX, box.MidY + 8.6f, _bold, NumberSize);
        foreach (var (number, box) in _names) Say(c, NameOf(number), box.MidX, box.MidY + 10, _serif, NameSize, track: 0.9f);
        if (_clubName is { } club) Say(c, ClubText, club.MidX, club.MidY + 7.8f, _bold, ClubSize, track: 2.2f);
        foreach (var box in _shelterNames) Say(c, ShelterText, box.MidX, box.MidY + 6, _italic, ShelterSize);
        if (_seaName is not { } sea) return;
        foreach (var (letter, along) in new[] { ("S", -0.5f), ("E", 0), ("A", 0.5f) })
        {
            float a = sea.Angle * MathF.PI / 180; c.Save(); c.Translate(sea.At.X + MathF.Cos(a) * sea.Long * along, sea.At.Y + MathF.Sin(a) * sea.Long * along); c.RotateDegrees(sea.Angle);
            Say(c, letter, 0, 15, _serif, 46); c.Restore();
        }
    }

    // ---- the paper and its washes ---------------------------------------------------------------------------------

    static float Step(float a, float b, float x) { x = Math.Clamp((x - a) / (b - a), 0, 1); return x * x * (3 - 2 * x); }

    /// <summary>How much of each page unit a shape covers, softened.</summary>
    static float[] Cover(float blur, SKPath shape)
    {
        using var map = new SKBitmap(new SKImageInfo(W, H, SKColorType.Alpha8, SKAlphaType.Premul));
        using (var c = new SKCanvas(map)) { c.Clear(); using var p = Fill(SKColors.White); c.DrawPath(shape, p); }
        var f = new float[W * H]; var px = map.GetPixelSpan(); int row = map.RowBytes;
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) f[y * W + x] = px[y * row + x] / 255f;
        return blur > 0 ? HurdzanStyleRenderer.Blur(f, W, H, blur) : f;
    }

    /// <summary>Slow mottling about zero, mostly within ±1.</summary>
    float[] Cloud(float size, int salt) { var n = HurdzanStyleRenderer.Noise(W, H, size, size, 2, _seed + salt); for (int i = 0; i < n.Length; i++) n[i] = (n[i] - 0.5f) * 5; return n; }

    SKImage Ground(int scale)
    {
        float[] sea = Cover(0, _sea), ponds = Cover(0, _water), ground = Cover(1.2f, _ground), fairway = Cover(1.6f, _fairways), broad = Cloud(190, 1), fine = Cloud(44, 2), worn = Cloud(140, 3), patchy = Cloud(60, 4), fibre = Cloud(3.2f, 5);
        float[] red = new float[W * H], green = new float[W * H], blue = new float[W * H];
        Parallel.For(0, H, y =>
        {
            for (int x = 0; x < W; x++)
            {
                int i = y * W + x; float mottle = broad[i] * 2.2f + fine[i] * 0.8f, r = Paper.Red + mottle, g = Paper.Green + mottle, b = Paper.Blue + mottle * 1.25f;
                void Mix(SKColor c, float t) { r += (c.Red - r) * t; g += (c.Green - g) * t; b += (c.Blue - b) * t; }
                Mix(PaperEdge, (1 - Step(0, 330, Math.Min(Math.Min(x, W - x), Math.Min(y, H - y)) + worn[i] * 26)) * 0.42f);
                if (NeatLine.Contains(x, y))
                {
                    Mix(SeaWash, sea[i] * 0.62f);
                    Mix(GroundWash, ground[i] * 0.62f);
                    Mix(FairwayWash, fairway[i] * (1 + 0.1f * Math.Clamp(patchy[i], -2, 2)) * 0.5f);
                    Mix(SeaWash, ponds[i] * 0.85f);
                }
                red[i] = r + fibre[i] * 1.5f; green[i] = g + fibre[i] * 1.5f; blue[i] = b + fibre[i] * 1.5f;
            }
        });

        int pw = W * scale, ph = H * scale; var px = new byte[pw * ph * 4];
        Parallel.For(0, ph, y =>
        {
            var rnd = new Random(_seed * 31 + y);
            for (int x = 0; x < pw; x++)
            {
                float ux = (x + 0.5f) / scale - 0.5f, uy = (y + 0.5f) / scale - 0.5f, grain = (float)(rnd.NextDouble() + rnd.NextDouble() + rnd.NextDouble() - 1.5) * 3.4f;
                int x0 = Math.Clamp((int)ux, 0, W - 2), y0 = Math.Clamp((int)uy, 0, H - 2), q = y0 * W + x0; float tx = Math.Clamp(ux - x0, 0, 1), ty = Math.Clamp(uy - y0, 0, 1);
                byte Tone(float[] f) { float t = f[q] + (f[q + 1] - f[q]) * tx, b = f[q + W] + (f[q + W + 1] - f[q + W]) * tx; return (byte)Math.Clamp(t + (b - t) * ty + grain, 0, 255); }
                int o = (y * pw + x) * 4; px[o] = Tone(red); px[o + 1] = Tone(green); px[o + 2] = Tone(blue); px[o + 3] = 255;
            }
        });
        var info = new SKImageInfo(pw, ph, SKColorType.Rgba8888, SKAlphaType.Opaque);
        using var surface = SKSurface.Create(info); var canvas = surface.Canvas;
        using (var data = SKData.CreateCopy(px)) using (var paper = SKImage.FromPixels(info, data, pw * 4)) canvas.DrawImage(paper, 0, 0, SKSamplingOptions.Default);
        canvas.Scale(scale);
        // A little foxing.
        var spots = new Random(_seed + 9);
        for (int i = 0; i < 46; i++)
        {
            float r = 0.8f + 1.8f * spots.NextSingle(); var at = new SKPoint(spots.NextSingle() * W, spots.NextSingle() * H);
            using var spot = new SKPaint { IsAntialias = true, Color = Foxing.WithAlpha((byte)(40 + 90 * spots.NextSingle())), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, r * 0.6f) };
            canvas.DrawCircle(at, r, spot);
        }
        return surface.Snapshot();
    }

    /// <summary>How heavily the ink took: uneven, never faint.</summary>
    SKImage Press()
    {
        const int w = W / 2, h = H / 2; var noise = HurdzanStyleRenderer.Noise(w, h, 9, 9, 3, _seed + 6); var px = new byte[w * h];
        for (int i = 0; i < px.Length; i++) px[i] = (byte)(255 * Math.Clamp(0.9f + (noise[i] - 0.5f) * 0.45f, 0.66f, 1));
        using var data = SKData.CreateCopy(px); return SKImage.FromPixels(new SKImageInfo(w, h, SKColorType.Alpha8, SKAlphaType.Premul), data, w);
    }
}
