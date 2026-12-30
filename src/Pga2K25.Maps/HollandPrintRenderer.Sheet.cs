using System.Globalization;
using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>The Holland Print map's drawing: the line work, then the title, the scorecard, the logo and the double frame.</summary>
public sealed partial class HollandPrintRenderer
{
    static readonly SKColor Ground = SKColor.Parse("#223E27"), Cream = SKColor.Parse("#F6F8E0"), Hair = SKColor.Parse("#AEBBA0"),
        Check = SKColor.Parse("#71836B"), Shore = SKColor.Parse("#C9D2B8");

    const float CardSize = 19.5f, CardStep = 21.5f, CardWidth = 505, OneColumn = 243, HoleColumn = 236, SecondColumn = 262, LogoWidth = 170, LogoHeight = 120;

    /// <summary>A tee ring's half length and half width: a stand-in size, since the file has tee spots only.</summary>
    float TeeLong => Math.Max((float)U(7.5), 8.5f);
    float TeeWide => Math.Max((float)U(4.5), 5.4f);

    // ---- what the lettering says ----------------------------------------------------------------------------------

    string Title => (_course.Name ?? "").Trim();

    /// <summary>The lines under the title: the place, then the designer when there is a credit.</summary>
    List<string> Under()
    {
        var lines = new List<string>();
        string place = string.Join(", ", _o.PlaceLines.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l.Trim()));
        if (place.Length > 0) lines.Add(place);
        if (!string.IsNullOrWhiteSpace(_o.Credit)) lines.Add($"Designed by {_o.Credit.Trim()}");
        return lines;
    }

    /// <summary>One entry a hole: its number, par and yards from the longest tees.</summary>
    public IReadOnlyList<(int Number, int Par, int Yards)> TableRows()
    {
        int longest = TeeSets.Count(_course) - 1;
        return _holes.Select(h => (h.Number, h.Par, Yards(h, longest))).ToList();
    }

    static int Yards(Hole h, int set) => (int)Math.Round(h.TeeSetLength(Math.Max(0, set)) / 0.9144);

    /// <summary>How many holes the scorecard's first column holds: nine, or all of a course of nine or fewer.</summary>
    int FirstColumn => _holes.Count <= 9 ? _holes.Count : Math.Max(9, (_holes.Count + 1) / 2);

    /// <summary>The totals under the scorecard: out and in on more than nine holes, the total, and the shortest tees when there is more than one set.</summary>
    public IReadOnlyList<string> Totals()
    {
        var rows = TableRows(); var lines = new List<string>();
        if (rows.Count == 0) return lines;
        void Line(string head, IEnumerable<(int, int Par, int Yards)> of)
        {
            var part = of.ToList();
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"{head}: {part.Sum(r => r.Yards):N0} Yards Par {part.Sum(r => r.Par)}"));
        }
        if (rows.Count > 9) { Line("Out", rows.Take(FirstColumn)); Line("In", rows.Skip(FirstColumn)); }
        Line("Total", rows);
        if (TeeSets.Count(_course) > 1)
        {
            string name = TeeSets.Names(_course, _o.Holes?.Tees)[0].Trim();
            if (!name.EndsWith("tees", StringComparison.OrdinalIgnoreCase)) name += " Tees";
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"{name}: {_holes.Sum(h => Yards(h, 0)):N0} Yards"));
        }
        return lines;
    }

    // ---- where it stands ------------------------------------------------------------------------------------------

    float TitleSize(SKSize page) => Title.Length == 0 ? 66 : 66 * Math.Min(1, Math.Min(720, page.Width - 2 * Edge) / Wide(Title, _italic, 66));
    const float UnderSize = 29, UnderStep = 39;

    /// <summary>The corners the lettering can take: the usual ones first, as on the original (title left, scorecard right, logo at the foot).</summary>
    List<Corners> Arrangements(SKSize page)
    {
        float w = page.Width, h = page.Height; var under = Under();
        float tw = Math.Min(w - 2 * Edge, Math.Max(Title.Length == 0 ? 0 : Wide(Title, _italic, TitleSize(page)), under.Select(l => Wide(l, _italic, UnderSize)).DefaultIfEmpty(0).Max())), th = 66 + under.Count * UnderStep + (under.Count > 0 ? 6 : 0);
        float cw = _holes.Count > 9 ? CardWidth : OneColumn, ch = 66 + FirstColumn * CardStep + 17 + Totals().Count * CardStep;
        SKRect Name(float x) => tw <= 0 ? SKRect.Empty : SKRect.Create(x, 58, tw, th);
        SKRect Card(bool right, bool low) => _holes.Count == 0 ? SKRect.Empty : SKRect.Create(right ? w - Edge - cw : Edge, low ? h - Edge - ch - (right ? 0 : 26) : 58, cw, ch);
        SKRect Logo(bool right) => _logo is null ? SKRect.Empty : SKRect.Create(right ? w - Edge - LogoWidth : Edge, h - Edge - LogoHeight - (right ? 0 : 45), LogoWidth, LogoHeight);
        float centre = (w - tw) / 2, end = w - Edge - tw;
        List<Corners> all = page.Width < page.Height
            ? [new(Name(centre), Card(true, true), Logo(false), 1), new(Name(centre), Card(false, true), Logo(true), 1), new(Name(Edge), Card(true, true), Logo(false), Unusual)]
            : [new(Name(Edge), Card(true, false), Logo(true), 1), new(Name(Edge + 110), Card(true, false), Logo(true), NearlyUsual), new(Name(Edge + 190), Card(true, false), Logo(true), NearlyUsual),
               new(Name(Edge), Card(true, true), Logo(false), Unusual), new(Name(Edge), Card(true, false), Logo(false), Unusual),
               new(Name(end), Card(false, false), Logo(true), Unusual), new(Name(end), Card(false, true), Logo(true), Unusual)];
        // A very long name can reach the scorecard's corner; one arrangement always has them apart.
        var apart = all.Where(c => c.Title.Width <= 0 || c.Card.Width <= 0 || !SKRect.Inflate(c.Title, 20, 0).IntersectsWith(c.Card)).ToList();
        return apart.Count > 0 ? apart : all;
    }

    // ---- drawing --------------------------------------------------------------------------------------------------

    static SKPaint Fill(SKColor c) => new() { IsAntialias = true, Color = c };
    static SKPaint Pen(SKColor c, float width, SKStrokeJoin join = SKStrokeJoin.Round) => new()
    {
        IsAntialias = true, Color = c, Style = SKPaintStyle.Stroke, StrokeWidth = width, StrokeCap = SKStrokeCap.Round, StrokeJoin = join,
    };

    public void Draw(SKCanvas canvas)
    {
        canvas.Clear(Ground);
        using (var frame = Pen(Cream, 4, SKStrokeJoin.Miter)) canvas.DrawRect(new SKRect(20, 20, Page.Width - 20, Page.Height - 20), frame);
        using (var frame = Pen(Cream, 3.4f, SKStrokeJoin.Miter)) canvas.DrawRect(new SKRect(35, 35, Page.Width - 35, Page.Height - 35), frame);
        DrawCourse(canvas);
        DrawTitle(canvas);
        DrawCard(canvas);
        if (_logo is not null)
        {
            var box = Lettering.Logo; float s = Math.Min(box.Width / _logo.Width, box.Height / _logo.Height), w = _logo.Width * s, h = _logo.Height * s;
            canvas.DrawImage(_logo, SKRect.Create(box.Left > Page.Width / 2 ? box.Right - w : box.Left, box.Bottom - h, w, h), new SKSamplingOptions(SKCubicResampler.Mitchell));
        }
        Text(canvas, StyleCredit, 54, Page.Height - 66, _italic, 12.5f, Hair, SKTextAlign.Left);
        Text(canvas, Attribution.Text, 54, Page.Height - 50, _italic, 12.5f, Hair, SKTextAlign.Left);
    }

    /// <summary>The water's check: small squares, every other one, wherever there is water. Whole cells only, so the page's PDF stays small.</summary>
    SKPath Checks(PageMask water)
    {
        const float cell = 2;
        using var b = new SKPathBuilder();
        if (!water.IsEmpty)
            for (int y = 0; y < Page.Height / cell; y++)
                for (int x = y % 2; x < Page.Width / cell; x += 2)
                    if (water.Has(new SKPoint((x + 0.5f) * cell, (y + 0.5f) * cell))) b.AddRect(SKRect.Create(x * cell, y * cell, cell, cell));
        return b.Detach();
    }

    void DrawCourse(SKCanvas canvas)
    {
        using (var check = Fill(Check)) canvas.DrawPath(_checks, check);
        using (var shore = Pen(Shore, 1.1f)) canvas.DrawPath(_water, shore);
        using (var hair = Pen(Hair, 1.15f)) canvas.DrawPath(_sand, hair);
        using (var line = Pen(Cream, 2.7f)) canvas.DrawPath(_mown, line);
        using var cream = Fill(Cream); using var ground = Fill(Ground);
        canvas.DrawPath(_greens, cream);

        // Tee rings, joined where they touch: every ring's outside, then every ring's inside.
        const float line2 = 1.15f;
        foreach (var (grow, paint) in new[] { (line2, cream), (-line2, ground) })
            foreach (var (at, on) in _tees) { using var pad = Pad(at, on, TeeLong + grow, TeeWide + grow); canvas.DrawPath(pad, paint); }

        foreach (var dot in _dots) canvas.DrawCircle(dot, 2.25f, cream);
        using var ring = Pen(Cream, 1.7f);
        foreach (var (number, at) in _numbers)
        {
            canvas.DrawCircle(at, RingRadius, ground); canvas.DrawCircle(at, RingRadius, ring);
            bool wide = number > 9;
            using var font = new SKFont(_numeral, wide ? 18 : 20) { Subpixel = true, ScaleX = wide ? 0.88f : 1 };
            canvas.DrawText(number.ToString(CultureInfo.InvariantCulture), at.X, at.Y + (wide ? 6.5f : 7.2f), SKTextAlign.Center, font, cream);
        }
    }

    /// <summary>A rounded pad looking down the hole.</summary>
    static SKPath Pad(SKPoint at, SKPoint on, float a, float c)
    {
        static float Squarer(float v) => MathF.Sign(v) * MathF.Pow(MathF.Abs(v), 0.8f);
        using var b = new SKPathBuilder();
        b.AddPoly(Enumerable.Range(0, 40).Select(i =>
        {
            float x = a * Squarer(MathF.Cos(i * MathF.Tau / 40)), y = c * Squarer(MathF.Sin(i * MathF.Tau / 40));
            return new SKPoint(at.X + on.X * x - on.Y * y, at.Y + on.Y * x + on.X * y);
        }).ToArray(), close: true);
        return b.Detach();
    }

    void DrawTitle(SKCanvas canvas)
    {
        var box = Lettering.Title; if (box.Width <= 0) return;
        float y = box.Top + 56, most = Page.Width - 2 * Edge;
        Text(canvas, Title, box.MidX, y, _italic, TitleSize(Page), Cream, SKTextAlign.Center, most);
        y += 45;
        foreach (string line in Under()) { Text(canvas, line, box.MidX, y, _italic, UnderSize, Cream, SKTextAlign.Center, most); y += UnderStep; }
    }

    void DrawCard(SKCanvas canvas)
    {
        var box = Lettering.Card; if (box.Width <= 0) return;
        Text(canvas, "Scorecard", box.MidX, box.Top + 26, _italic, 30, Cream, SKTextAlign.Center);
        var rows = TableRows(); float top = box.Top + 66;
        for (int i = 0; i < rows.Count; i++)
        {
            bool second = i >= FirstColumn; float left = box.Left + (second ? SecondColumn : 0), right = second ? box.Right : box.Left + (rows.Count > 9 ? HoleColumn : OneColumn), y = top + (second ? i - FirstColumn : i) * CardStep;
            Text(canvas, $"Hole {rows[i].Number}", left, y, _roman, CardSize, Cream, SKTextAlign.Left);
            Text(canvas, $"{rows[i].Yards} Yards", right - 64, y, _roman, CardSize, Cream, SKTextAlign.Right);
            Text(canvas, $"Par {rows[i].Par}", right, y, _roman, CardSize, Cream, SKTextAlign.Right);
        }
        float foot = top + FirstColumn * CardStep + 17;
        foreach (string line in Totals()) { Text(canvas, line, box.Right, foot, _italic, CardSize + 1, Cream, SKTextAlign.Right, box.Width); foot += CardStep; }
    }

    static float Wide(string text, SKTypeface face, float size) { using var font = new SKFont(LayeredWoodRenderer.FaceFor(face, text), size); return font.MeasureText(text); }

    /// <summary>One line of lettering. Shrinks to fit <paramref name="most"/>.</summary>
    static void Text(SKCanvas canvas, string text, float x, float y, SKTypeface face, float size, SKColor colour, SKTextAlign align, float most = float.MaxValue)
    {
        if (text.Length == 0) return;
        size *= Math.Min(1, most / Wide(text, face, size));
        using var font = new SKFont(LayeredWoodRenderer.FaceFor(face, text), size) { Subpixel = true }; using var paint = Fill(colour);
        canvas.DrawText(text, x, y, align, font, paint);
    }
}
