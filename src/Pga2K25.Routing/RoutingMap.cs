using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.Routing;

/// <summary>
/// The routing map: the course's fairways and greens faint, each hole's corridor (tee → aim points → green) in ink
/// with a dot at the green, dotted gold walks from each green to the next tee, out-of-play holes dashed grey with an
/// ordinal badge ("19th"), the routing's slot numbers in badges ringed by par colour, and the clubhouse marked with
/// where it came from. Turned to fit, as the scorecard maps are.
/// </summary>
public static class RoutingMap
{
    public static readonly SKColor Ink = SKColor.Parse("#1f1d1a"), Cream = SKColor.Parse("#F4F1EA"), Gold = SKColor.Parse("#B09766"),
        Par3 = SKColor.Parse("#5CC09E"), Par4 = SKColor.Parse("#E06A3A"), Par5 = SKColor.Parse("#A8A2E0"),
        FairwayTint = SKColor.Parse("#dfe3cf"), GreenTint = SKColor.Parse("#b9c79f"), Grey = SKColor.Parse("#9a968e");

    public static SKColor ParColour(int par) => par <= 3 ? Par3 : par == 4 ? Par4 : Par5;

    /// <summary>"19th", "10th", "1st".</summary>
    public static string Ordinal(int n) => n + (n % 100 is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

    public static MapProjection Fit(CourseLayers layers, HolePool pool, SKRect rect)
    {
        var pts = pool.Holes.SelectMany(h => h.Route.Concat(h.Tees)).ToList();
        if (pts.Count < 2) pts = [new Vec2(0, 0), new Vec2(1, 1)];
        double rot = MapProjection.BestRotation(pts, rect);
        return MapProjection.Fit(pts, rect, rot, 1.08);
    }

    public static readonly SKColor Red = SKColor.Parse("#C2362B"), Amber = SKColor.Parse("#C98400"), Sun = SKColor.Parse("#E39A00"),
        WindInto = SKColor.Parse("#C2362B"), WindDown = SKColor.Parse("#2D6A42"), WindAcross = SKColor.Parse("#2F6FA8");

    public static void Draw(SKCanvas canvas, SKRect rect, CourseLayers layers, HolePool pool, RoutingReport report, float textScale = 1, ExposureLayers? show = null)
    {
        show ??= ExposureLayers.None;
        var e = report.Exposure;
        var p = Fit(layers, pool, rect);
        using (var bg = new SKPaint { Color = Cream }) canvas.DrawRect(rect, bg);
        canvas.Save(); canvas.ClipRect(rect);
        using (var f = new SKPaint { Color = FairwayTint, IsAntialias = true })
            foreach (var fw in layers.Fairways.Where(x => x.Count >= 3)) { using var path = p.Path(fw, true); canvas.DrawPath(path, f); }
        using (var g = new SKPaint { Color = GreenTint, IsAntialias = true })
            foreach (var gr in layers.Greens.Where(x => x.Count >= 3)) { using var path = p.Path(gr, true); canvas.DrawPath(path, g); }

        var playing = report.Slots.Select(s => s.Hole.Id).ToHashSet();
        // Out-of-play holes: dashed grey corridors.
        using (var dash = Stroke(Grey, 1.4f * textScale))
        {
            dash.PathEffect = OutOfPlayDash(textScale);
            foreach (var h in pool.Holes.Where(h => !playing.Contains(h.Id))) { using var path = p.Path(h.Route, false); canvas.DrawPath(path, dash); }
        }
        // Walks: dotted gold, green to next tee.
        using (var walk = Stroke(Gold, 1.6f * textScale))
        {
            walk.PathEffect = WalkDots(textScale);
            for (int i = 0; i + 1 < report.Slots.Count; i++) canvas.DrawLine(p.Map(report.Slots[i].Hole.Green), p.Map(report.Slots[i + 1].Hole.BackTee), walk);
        }
        // Corridors in ink, greens as dots.
        using (var line = Stroke(Ink, 1.3f * textScale))
        using (var dot = new SKPaint { Color = Ink, IsAntialias = true })
            foreach (var s in report.Slots)
            {
                using var path = p.Path(s.Hole.Route, false);
                if (show.Wind && e?.Wind is { } w && s.Slot <= w.Count)
                {
                    line.Color = w[s.Slot - 1].Character switch { "Into the wind" => WindInto, "Downwind" => WindDown, "Crosswind" => WindAcross, _ => Ink };
                    line.StrokeWidth = 2.6f * textScale;
                }
                canvas.DrawPath(path, line);
                canvas.DrawCircle(p.Map(s.Hole.Green), 2.6f * textScale, dot);
            }
        if (e is not null) DrawExposure(canvas, rect, p, report, e, show, textScale);
        // Clubhouse.
        var club = p.Map(report.Clubhouse.At);
        House(canvas, club, 6 * textScale);
        Label(canvas, report.Clubhouse.Label, club.X + 9 * textScale, club.Y + 6 * textScale, 9 * textScale, Ink, SKTextAlign.Left, halo: true);
        // Badges: the routing's slot numbers, ringed by par; out-of-play holes by their club ordinal.
        foreach (var s in report.Slots) Badge(canvas, BadgeAt(p, s.Hole), s.Slot.ToString(), ParColour(s.Hole.Par), textScale, false);
        foreach (var h in pool.Holes.Where(h => !playing.Contains(h.Id))) Badge(canvas, BadgeAt(p, h), Ordinal(h.Id), Grey, textScale, true);
        canvas.Restore();
    }

    /// <summary>The exposure layers: sun marks by the tees, crossings, corridor buffers and the wind arrow.</summary>
    static void DrawExposure(SKCanvas canvas, SKRect rect, MapProjection p, RoutingReport report, ExposureReport e, ExposureLayers show, float k)
    {
        bool On(string key) => show.Highlight == key;
        if (show.Buffers)
            foreach (var b in e.Buffers)
            {
                var (a, c) = (p.Map(b.A), p.Map(b.B));
                var col = b.Overlap ? Red : Amber;
                bool on = On(ExposureLayers.Key(b));
                using var dash = Stroke(col, (on ? 3.2f : 1.8f) * k);
                dash.PathEffect = BufferDash(k);
                canvas.DrawLine(a, c, dash);
                Label(canvas, $"{b.Yards} yd", (a.X + c.X) / 2, (a.Y + c.Y) / 2 - 3 * k, (on ? 10 : 8.5f) * k, col, SKTextAlign.Center, bold: true, halo: true);
            }
        if (show.Crossings)
        {
            foreach (var c in e.Crossings) Cross(canvas, p.Map(c.At), Red, On(ExposureLayers.Key(c)) ? 9 * k : 6 * k, k);
            foreach (var c in e.WalkCrossings) Cross(canvas, p.Map(c.At), Amber, On(ExposureLayers.Key(c)) ? 9 * k : 6 * k, k);
        }
        if (show.Sun)
        {
            var hits = e.MorningSun.Select(h => (h, "am")).Concat(e.EveningSun.Select(h => (h, "pm"))).Concat(e.GameSunHits.Select(h => (h, "game")));
            foreach (var group in hits.GroupBy(x => x.h.Slot))
            {
                var hole = report.Slots[group.Key - 1].Hole;
                var tee = p.Map(hole.BackTee);
                var next = p.Map(hole.Route.Skip(1).FirstOrDefault(q => Vec2.Distance(q, hole.BackTee) >= 30, hole.Green));
                // Behind the tee, looking the way the shot plays: the sun the player faces is past the tee's far side, so mark it beside the tee.
                float dx = next.X - tee.X, dy = next.Y - tee.Y, l = MathF.Max(1, MathF.Sqrt(dx * dx + dy * dy));
                var at = new SKPoint(tee.X - dy / l * 16 * k, tee.Y + dx / l * 16 * k);
                bool on = group.Any(x => On(ExposureLayers.SunKey(x.h.Slot)));
                SunGlyph(canvas, at, (on ? 7 : 5) * k);
            }
        }
        if (show.Wind && e.WindFrom is { } from)
        {
            // An arrow in the top-right corner blowing the way the wind does, turned with the map.
            double rad = from * Math.PI / 180;
            var c0 = p.Map(new Vec2(0, 0));
            var c1 = p.Map(new Vec2(-Math.Sin(rad) * 100, -Math.Cos(rad) * 100));   // towards where the wind comes from
            float ux = c1.X - c0.X, uy = c1.Y - c0.Y, ul = MathF.Max(1e-3f, MathF.Sqrt(ux * ux + uy * uy));
            ux /= ul; uy /= ul;
            var centre = new SKPoint(rect.Right - 40 * k, rect.Top + 44 * k);
            using (var disc = new SKPaint { Color = SKColors.White.WithAlpha(230), IsAntialias = true }) canvas.DrawCircle(centre, 26 * k, disc);
            using var pen = Stroke(WindAcross, 2.6f * k);
            var tail = new SKPoint(centre.X + ux * 20 * k, centre.Y + uy * 20 * k);
            var head = new SKPoint(centre.X - ux * 18 * k, centre.Y - uy * 18 * k);
            canvas.DrawLine(tail, head, pen);
            using var tip = new SKPath();
            tip.MoveTo(head); tip.LineTo(head.X + (ux * 8 - uy * 5) * k, head.Y + (uy * 8 + ux * 5) * k); tip.LineTo(head.X + (ux * 8 + uy * 5) * k, head.Y + (uy * 8 - ux * 5) * k); tip.Close();
            using (var f = new SKPaint { Color = WindAcross, IsAntialias = true }) canvas.DrawPath(tip, f);
            Label(canvas, $"wind from {from}°", centre.X, centre.Y + 38 * k, 8.5f * k, WindAcross, SKTextAlign.Center, halo: true);
        }
    }

    static SKPathEffect OutOfPlayDash(float k) => SKPathEffect.CreateDash([5 * k, 4 * k], 0);
    static SKPathEffect WalkDots(float k) => SKPathEffect.CreateDash([1.5f * k, 3.5f * k], 0);
    static SKPathEffect BufferDash(float k) => SKPathEffect.CreateDash([6 * k, 4 * k], 0);

    /// <summary>One of the map's marks alone, for its key (<see cref="RoutingMapKey"/>): the same pens and glyphs as on the map.</summary>
    internal static void DrawMark(SKCanvas canvas, RoutingMark mark, SKRect box)
    {
        var mid = new SKPoint(box.MidX, box.MidY);
        void Line(SKColor colour, float width, SKPathEffect? dash)
        {
            using var pen = Stroke(colour, width);
            pen.PathEffect = dash;
            canvas.DrawLine(box.Left + 3, mid.Y, box.Right - 3, mid.Y, pen);
        }
        switch (mark)
        {
            case RoutingMark.Par3: Badge(canvas, mid, "", Par3, 1, false); break;
            case RoutingMark.Par4: Badge(canvas, mid, "", Par4, 1, false); break;
            case RoutingMark.Par5: Badge(canvas, mid, "", Par5, 1, false); break;
            case RoutingMark.OutOfPlay: Line(Grey, 1.4f, OutOfPlayDash(1)); break;
            case RoutingMark.Walk: Line(Gold, 1.6f, WalkDots(1)); break;
            case RoutingMark.Clubhouse: House(canvas, mid, 6); break;
            case RoutingMark.Sun: SunGlyph(canvas, mid, 5); break;
            case RoutingMark.PlayCrossing: Cross(canvas, mid, Red, 6, 1); break;
            case RoutingMark.WalkCrossing: Cross(canvas, mid, Amber, 6, 1); break;
            case RoutingMark.Overlap: Line(Red, 1.8f, BufferDash(1)); break;
            case RoutingMark.Tight: Line(Amber, 1.8f, BufferDash(1)); break;
            case RoutingMark.WindInto: Line(WindInto, 2.6f, null); break;
            case RoutingMark.WindDown: Line(WindDown, 2.6f, null); break;
            case RoutingMark.WindAcross: Line(WindAcross, 2.6f, null); break;
        }
    }

    static void House(SKCanvas canvas, SKPoint at, float r)
    {
        using var house = new SKPaint { Color = Ink, IsAntialias = true };
        using var glyph = new SKPath();
        glyph.MoveTo(at.X - r, at.Y); glyph.LineTo(at.X, at.Y - r); glyph.LineTo(at.X + r, at.Y);
        glyph.LineTo(at.X + r, at.Y + r); glyph.LineTo(at.X - r, at.Y + r); glyph.Close();
        canvas.DrawPath(glyph, house);
    }

    static void Cross(SKCanvas canvas, SKPoint at, SKColor col, float r, float k)
    {
        using (var halo = new SKPaint { Color = Cream.WithAlpha(220), IsAntialias = true }) canvas.DrawCircle(at, r + 3 * k, halo);
        using var pen = Stroke(col, 2.4f * k);
        canvas.DrawLine(at.X - r, at.Y - r, at.X + r, at.Y + r, pen);
        canvas.DrawLine(at.X + r, at.Y - r, at.X - r, at.Y + r, pen);
    }

    static void SunGlyph(SKCanvas canvas, SKPoint at, float r)
    {
        using (var f = new SKPaint { Color = Sun, IsAntialias = true }) canvas.DrawCircle(at, r, f);
        using var ray = Stroke(Sun, r * 0.35f);
        for (int i = 0; i < 8; i++)
        {
            double a = i * Math.PI / 4;
            canvas.DrawLine(at.X + (float)Math.Cos(a) * r * 1.35f, at.Y + (float)Math.Sin(a) * r * 1.35f, at.X + (float)Math.Cos(a) * r * 1.85f, at.Y + (float)Math.Sin(a) * r * 1.85f, ray);
        }
    }

    /// <summary>A hole's badge on the map: its slot in the routing (null when out of play), where it sits in pixels and its radius.</summary>
    public sealed record BadgeSpot(int HoleId, int? Slot, float X, float Y, float Radius);

    /// <summary>
    /// Where <see cref="RenderPng"/> draws each badge, in the PNG's pixels, so a click or drag on the map can be matched
    /// to a hole.
    /// </summary>
    public static IReadOnlyList<BadgeSpot> Badges(CourseLayers layers, HolePool pool, RoutingReport report, int width, int height)
    {
        float k = Math.Max(1, width / 900f);
        var p = Fit(layers, pool, new SKRect(0, 0, width, height));
        var spots = report.Slots.Select(s => (s.Hole, (int?)s.Slot)).ToList();
        var playing = report.Slots.Select(s => s.Hole.Id).ToHashSet();
        spots.AddRange(pool.Holes.Where(h => !playing.Contains(h.Id)).Select(h => (h, (int?)null)));
        return spots.Select(x =>
        {
            var at = BadgeAt(p, x.Item1);
            string text = x.Item2?.ToString() ?? Ordinal(x.Item1.Id);
            return new BadgeSpot(x.Item1.Id, x.Item2, at.X, at.Y, (text.Length > 2 ? 11 : 9) * k);
        }).ToList();
    }

    /// <summary>Halfway along the corridor by length.</summary>
    static SKPoint BadgeAt(MapProjection p, PoolHole h)
    {
        var pts = h.Route.Select(p.Map).ToList();
        float total = 0; for (int i = 1; i < pts.Count; i++) total += SKPoint.Distance(pts[i - 1], pts[i]);
        float want = total / 2;
        for (int i = 1; i < pts.Count; i++)
        {
            float seg = SKPoint.Distance(pts[i - 1], pts[i]);
            if (want <= seg) { float t = seg < 1e-4f ? 0 : want / seg; return new SKPoint(pts[i - 1].X + (pts[i].X - pts[i - 1].X) * t, pts[i - 1].Y + (pts[i].Y - pts[i - 1].Y) * t); }
            want -= seg;
        }
        return pts[^1];
    }

    static void Badge(SKCanvas canvas, SKPoint at, string text, SKColor ring, float k, bool dashed)
    {
        float r = (text.Length > 2 ? 11 : 9) * k;
        using (var f = new SKPaint { Color = SKColors.White, IsAntialias = true }) canvas.DrawCircle(at, r, f);
        using (var s = Stroke(ring, 2.2f * k)) { if (dashed) s.PathEffect = SKPathEffect.CreateDash([3 * k, 2 * k], 0); canvas.DrawCircle(at, r, s); }
        Label(canvas, text, at.X, at.Y + 3.6f * k, (text.Length > 2 ? 8 : 10) * k, Ink, SKTextAlign.Center, bold: true);
    }

    static SKPaint Stroke(SKColor c, float w) => new() { Color = c, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = w, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };

    /// <summary>How wide <see cref="Label"/> draws <paramref name="text"/>, in page units.</summary>
    internal static float Measure(string text, float size, bool bold = false)
    {
        using var face = SKTypeface.FromFamilyName("Segoe UI", bold ? SKFontStyle.Bold : SKFontStyle.Normal);
        using var font = new SKFont(face, size) { Subpixel = true };
        return font.MeasureText(text);
    }

    internal static void Label(SKCanvas canvas, string text, float x, float y, float size, SKColor colour, SKTextAlign align, bool bold = false, bool halo = false)
    {
        using var face = SKTypeface.FromFamilyName("Segoe UI", bold ? SKFontStyle.Bold : SKFontStyle.Normal);
        using var font = new SKFont(face, size) { Subpixel = true };
        if (halo) { using var h = new SKPaint { Color = Cream, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = size * 0.35f, StrokeJoin = SKStrokeJoin.Round }; canvas.DrawText(text, x, y, align, font, h); }
        using var paint = new SKPaint { Color = colour, IsAntialias = true };
        canvas.DrawText(text, x, y, align, font, paint);
    }

    /// <summary>The map as a PNG, <paramref name="width"/> × <paramref name="height"/> px.</summary>
    public static byte[] RenderPng(CourseLayers layers, HolePool pool, RoutingReport report, int width, int height, ExposureLayers? show = null)
    {
        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        float k = Math.Max(1, width / 900f);
        Draw(surface.Canvas, new SKRect(0, 0, width, height), layers, pool, report, k, show);
        using var img = surface.Snapshot();
        using var data = Pga2K25.GreensBook.PngFile.Encode(img);
        return data.ToArray();
    }
}

/// <summary>Which exposure layers the map draws, and the flagged item to pick out (<see cref="Key(PlayCrossing)"/> and friends).</summary>
public sealed record ExposureLayers(bool Sun, bool Wind, bool Crossings, bool Buffers, string? Highlight = null)
{
    public static readonly ExposureLayers None = new(false, false, false, false);
    /// <summary>Studio's start, and the routing card: sun, crossings and buffers; wind colours only when asked.</summary>
    public static readonly ExposureLayers Default = new(true, false, true, true);

    public static string SunKey(int slot) => $"sun{slot}";
    public static string Key(PlayCrossing c) => $"cross{c.SlotA}-{c.SlotB}";
    public static string Key(WalkCrossing c) => $"walk{c.AfterSlot}-{c.Slot}";
    public static string Key(CorridorBuffer b) => $"buffer{b.SlotA}-{b.SlotB}";
}
