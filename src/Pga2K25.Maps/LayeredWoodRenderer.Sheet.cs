using System.Globalization;
using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>The Layered Wood map's lettering, north arrow, facts, scorecard and frame.</summary>
public sealed partial class LayeredWoodRenderer
{
    const float TitleSize = 59, PlaceSize = 23, FactSize = 16.7f, FactStep = 22.5f, FactsRight = PageW - 70, FactsTop = 213, LongestTitle = 1010, LongestFact = 330;
    static readonly SKPoint NorthAt = new(PageW - 100, 130);

    string PlaceLine => _o.PlaceLines.Count > 0 ? string.Join(", ", _o.PlaceLines) : _o.Subtitle;

    /// <summary>The block under the north arrow. The game's file has no rating or slope, so none is printed.</summary>
    public IReadOnlyList<string> Facts()
    {
        var facts = new List<string>();
        if (CardColumns() is { Count: > 0 } card)
        {
            facts.Add($"LENGTH: {card[^1].Yards.ToString("N0", CultureInfo.InvariantCulture)}");
            facts.Add($"PAR: {card[^1].Par.ToString(CultureInfo.InvariantCulture)}");
        }
        if (!string.IsNullOrWhiteSpace(_o.Credit)) facts.Add($"DESIGNER: {_o.Credit.Trim().ToUpperInvariant()}");
        return facts;
    }

    public IReadOnlyList<(string Hole, int Yards, int Par, bool Total)> CardColumns() => StrantzPlanRenderer.CardColumns(_holes);

    /// <summary>The room the title and the arrow-and-facts corner take, which the course and its trees keep clear of.</summary>
    (SKRect Title, SKRect Facts) Furniture()
    {
        float title = Math.Max(Width(_course.Name.ToUpperInvariant(), _light, TitleSize, 0.05f, LongestTitle), Width(PlaceLine.ToUpperInvariant(), _light, PlaceSize, 0.05f, LongestTitle));
        var facts = Facts();
        float wide = Math.Max(90, facts.Select(f => Width(f, _medium, FactSize, 0.02f, LongestFact)).DefaultIfEmpty(0).Max());
        return (new SKRect((PageW - title) / 2 - 16, 0, (PageW + title) / 2 + 16, 172),
                new SKRect(FactsRight - wide - 16, 0, PageW, facts.Count == 0 ? 192 : FactsTop + (facts.Count - 1) * FactStep + 16));
    }

    internal static float Width(string text, SKTypeface face, float size, float track, float most)
    {
        using var font = new SKFont(face, size);
        return Math.Min(most, font.MeasureText(text) + track * size * Math.Max(0, text.Length - 1));
    }

    /// <summary>A line of letter-spaced capitals, shrunk to fit <paramref name="most"/>.</summary>
    internal static void Text(SKCanvas canvas, string text, float x, float y, SKTypeface face, float size, SKColor colour, SKTextAlign align = SKTextAlign.Center, float track = 0, float most = 2000)
    {
        if (text.Length == 0) return;
        using var font = new SKFont(FaceFor(face, text), size) { Subpixel = true };
        float Wide() => font.MeasureText(text) + track * font.Size * (text.Length - 1);
        if (Wide() is var w && w > most) font.Size = size * most / w;
        using var ink = Fill(colour);
        if (track == 0) { canvas.DrawText(text, x, y, align, font, ink); return; }
        float at = align switch { SKTextAlign.Center => x - Wide() / 2, SKTextAlign.Right => x - Wide(), _ => x };
        for (int i = 0; i < text.Length; i += char.IsSurrogatePair(text, i) ? 2 : 1)
        {
            string letter = char.IsSurrogatePair(text, i) ? text.Substring(i, 2) : text[i].ToString();
            canvas.DrawText(letter, at, y, SKTextAlign.Left, font, ink);
            at += font.MeasureText(letter) + track * font.Size;
        }
    }

    /// <summary>The style's own face, or a system one that has the letters when it doesn't (a Cyrillic or Japanese name).</summary>
    internal static SKTypeface FaceFor(SKTypeface face, string text)
    {
        using var font = new SKFont(face);
        foreach (var rune in text.EnumerateRunes())
            if (!System.Text.Rune.IsWhiteSpace(rune) && font.GetGlyph(rune.Value) == 0) return SKFontManager.Default.MatchCharacter(rune.Value) ?? face;
        return face;
    }

    void DrawSheet(SKCanvas canvas)
    {
        var ink = Alpha(Engraved, 0.94);
        Text(canvas, _course.Name.ToUpperInvariant(), PageW / 2, 119, _light, TitleSize, ink, track: 0.05f, most: LongestTitle);
        Text(canvas, PlaceLine.ToUpperInvariant(), PageW / 2, 155, _light, PlaceSize, ink, track: 0.05f, most: LongestTitle);
        DrawNorth(canvas, ink);
        float y = FactsTop;
        foreach (string fact in Facts()) { Text(canvas, fact, FactsRight, y, _medium, FactSize, ink, SKTextAlign.Right, 0.02f, LongestFact); y += FactStep; }

        foreach (var (number, at) in _numberSpots)
        {
            var colour = _turfMask.Has(at) ? OnTurf : Engraved;
            using (var ring = Pen(Alpha(colour, 0.85), 0.9f)) canvas.DrawCircle(at, NumberRadius, ring);
            Text(canvas, number.ToString(CultureInfo.InvariantCulture), at.X, at.Y + 4.2f, _bold, 11.8f, colour);
        }
        if (Clubhouse() is { } house)
            Text(canvas, "CLUBHOUSE", house.X, house.Y + (Clear(house, 20) || !Clear(house, -20) ? 23 : -17), _medium, 9.4f, ink, track: 0.04f);
        DrawCard(canvas, ink);
        Text(canvas, StyleCredit.ToUpperInvariant(), 105, 1052, _medium, 9.4f, ink, SKTextAlign.Left, 0.05f);
        Text(canvas, Attribution.Text.ToUpperInvariant(), PageW - 105, 1052, _medium, 9.4f, ink, SKTextAlign.Right, 0.05f);
    }

    /// <summary>True when a label this far below (or above) the clubhouse misses the turf.</summary>
    bool Clear(SKPoint house, float down) => new[] { -28f, -14, 0, 14, 28 }.All(x => _turfMask.DistanceTo(new SKPoint(house.X + x, house.Y + down)) > 5);

    /// <summary>A plain arrow through the letter N, turned to the game's north.</summary>
    void DrawNorth(SKCanvas canvas, SKColor ink)
    {
        var north = Projection.MapDirection(MapProjection.North);
        SKPoint At(float up, float aside = 0) => new(NorthAt.X + north.X * up - north.Y * aside, NorthAt.Y + north.Y * up + north.X * aside);
        using (var pen = Pen(ink, 1.5f)) { canvas.DrawLine(At(20), At(6), pen); canvas.DrawLine(At(-24), At(-40), pen); }
        using (var b = new SKPathBuilder())
        {
            b.AddPoly([At(47), At(16, 8), At(21), At(16, -8)], close: true);
            using var head = b.Detach(); using var fill = Fill(ink);
            canvas.DrawPath(head, fill);
        }
        var letter = At(-9);
        Text(canvas, "N", letter.X, letter.Y + 7.7f, _medium, 22, ink);
    }

    /// <summary>A simple roof plan, not the real building's outline: only where it stands comes from the course.</summary>
    void DrawClubhouse(SKCanvas canvas)
    {
        if (Clubhouse() is not { } c) return;
        using var wall = Pen(Alpha(Engraved, 0.9), 0.9f); using var ridge = Pen(Alpha(Engraved, 0.65), 0.45f);
        foreach (var (l, t, r, b) in new[] { (-14.7f, -5.6f, 14.7f, 5.6f), (-14.7f, 5.6f, -5.2f, 13f), (5.2f, -13f, 14.7f, -5.6f) })
        {
            var box = new SKRect(c.X + l, c.Y + t, c.X + r, c.Y + b);
            float half = box.Height / 2;
            canvas.DrawRect(box, wall);
            canvas.DrawLine(box.Left + half, box.MidY, box.Right - half, box.MidY, ridge);
            foreach (float y in new[] { box.Top, box.Bottom }) { canvas.DrawLine(box.Left, y, box.Left + half, box.MidY, ridge); canvas.DrawLine(box.Right, y, box.Right - half, box.MidY, ridge); }
        }
    }

    /// <summary>The scorecard engraved along the foot, in columns no wider than a full course's.</summary>
    void DrawCard(SKCanvas canvas, SKColor ink)
    {
        var columns = CardColumns();
        if (columns.Count == 0) return;
        float Share(int i) => i == columns.Count - 1 ? 1.4f : columns[i].Total ? 1.25f : 1;
        const float label = 1.7f;
        float units = label + Enumerable.Range(0, columns.Count).Sum(Share), unit = Math.Min((PageW - 200) / units, 78), width = unit * units, x = (PageW - width) / 2;
        using (var rule = Pen(Alpha(Engraved, 0.7), 0.8f)) canvas.DrawLine(x, 988, x + width, 988, rule);
        void Column(string hole, string yards, string par, float w, bool heavy)
        {
            var face = heavy ? _bold : _medium;
            Text(canvas, hole, x + w / 2, 982, _bold, 14, ink, most: w);
            Text(canvas, yards, x + w / 2, 1004.5f, face, 12.7f, ink, most: w);
            Text(canvas, par, x + w / 2, 1025.5f, face, 12.7f, ink, most: w);
            x += w;
        }
        Column("HOLE", "YARDS", "PAR", label * unit, heavy: false);
        for (int i = 0; i < columns.Count; i++)
            Column(columns[i].Hole, columns[i].Yards.ToString(CultureInfo.InvariantCulture), columns[i].Par.ToString(CultureInfo.InvariantCulture), Share(i) * unit, columns[i].Total);
    }

    /// <summary>Grey stained wood, mitred at the corners, standing a little above the board.</summary>
    void DrawFrame(SKCanvas canvas)
    {
        var inside = new SKRect(Frame, Frame, PageW - Frame, PageH - Frame);
        canvas.Save();
        canvas.ClipRect(inside);
        using (var b = new SKPathBuilder { FillType = SKPathFillType.EvenOdd })
        {
            b.AddRect(new SKRect(-60, -60, PageW + 60, PageH + 60)); b.AddRect(inside);
            using var rails = b.Detach(); using var shade = Fill(Alpha(SKColors.Black, 0.5)); shade.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 5);
            canvas.Translate(1.5f, 2); canvas.DrawPath(rails, shade);
        }
        canvas.Restore();

        const float f = Frame;
        foreach (var (upright, corners, across) in new (bool, SKPoint[], SKPoint)[]
        {
            (false, [new(0, 0), new(PageW, 0), new(PageW - f, f), new(f, f)], new(0, f)),
            (false, [new(0, PageH), new(PageW, PageH), new(PageW - f, PageH - f), new(f, PageH - f)], new(0, -f)),
            (true, [new(0, 0), new(0, PageH), new(f, PageH - f), new(f, f)], new(f, 0)),
            (true, [new(PageW, 0), new(PageW, PageH), new(PageW - f, PageH - f), new(PageW - f, f)], new(-f, 0)),
        })
        {
            using var b = new SKPathBuilder(); b.AddPoly(corners, close: true); using var rail = b.Detach();
            canvas.Save();
            canvas.ClipPath(rail, antialias: false);
            Lay(canvas, Timber.Frame, upright);
            using var bevel = SKShader.CreateLinearGradient(corners[0], new SKPoint(corners[0].X + across.X, corners[0].Y + across.Y),
                [SKColors.White.WithAlpha(34), SKColors.Transparent, SKColors.Black.WithAlpha(40), SKColors.Black.WithAlpha(120)], [0, 0.45f, 0.86f, 1], SKShaderTileMode.Clamp);
            using var paint = new SKPaint { Shader = bevel };
            canvas.DrawRect(0, 0, PageW, PageH, paint);
            canvas.Restore();
        }
        using var mitre = Pen(Alpha(SKColors.Black, 0.35), 0.7f);
        foreach (var (a, z) in new (SKPoint, SKPoint)[] { (new(0, 0), new(f, f)), (new(PageW, 0), new(PageW - f, f)), (new(0, PageH), new(f, PageH - f)), (new(PageW, PageH), new(PageW - f, PageH - f)) })
            canvas.DrawLine(a, z, mitre);
    }
}
