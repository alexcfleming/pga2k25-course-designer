using System.Globalization;
using Pga2K25.CourseFormat;
using SkiaSharp;

namespace Pga2K25.Maps;

/// <summary>RGD Style 3's lettering: the north arrow, the title, the scorecard and the credits, down one side of the sheet.</summary>
public sealed partial class SitePlanRenderer
{
    const string CalloutText = "Clubhouse";
    const float CalloutSize = 24, Margin = 43, TitleSize = 33, FactSize = 16.7f, RowSize = 13.7f, RowStep = 16.4f, LongestTitle = 460;
    const float HoleWide = 38, ParWide = 38, YardsWide = 48, BlockGap = 33;
    const float FootLine = 1067, PlanLine = 1041, TotalLine = 988;

    static readonly SKRect NorthBox = new(0, 0, 178, 212);

    /// <summary>The tee sets on the card, front to back: all of them up to three, else the shortest and the longest.</summary>
    public IReadOnlyList<(string Name, int Set)> CardTees()
    {
        var names = TeeSets.Names(_course, _o.Holes?.Tees).Select((name, i) => (name, i)).ToList();
        return names.Count <= 3 ? names : [names[0], names[^1]];
    }

    static int Yards(Hole h, int set) => (int)Math.Round(h.TeeSetLength(set) / 0.9144);

    /// <summary>A nine's rows and its sum. The sums add the printed yards, so the card adds up.</summary>
    public IReadOnlyList<(string Hole, int Par, IReadOnlyList<int> Yards)> CardRows(bool back)
    {
        var nine = back ? _holes.Skip(9).ToList() : _holes.Take(9).ToList();
        var tees = CardTees();
        var rows = nine.Select(h => (h.Number.ToString(CultureInfo.InvariantCulture), h.Par, (IReadOnlyList<int>)tees.Select(t => Yards(h, t.Set)).ToList())).ToList();
        if (nine.Count > 0) rows.Add((back ? "in" : _holes.Count > 9 ? "out" : "total", nine.Sum(h => h.Par), tees.Select(t => nine.Sum(h => Yards(h, t.Set))).ToList()));
        return rows;
    }

    /// <summary>The line under the title: par, and how much the land shown rises.</summary>
    public string Facts => _holes.Count == 0 ? $"{ReliefFeet} ft. from low ground to high" : $"par {_holes.Sum(h => h.Par)}   ·   {ReliefFeet} ft. from low ground to high";

    string PlaceLine => _o.PlaceLines.Count > 0 ? string.Join(", ", _o.PlaceLines) : "";
    string Credits => string.IsNullOrWhiteSpace(_o.Credit) ? StyleCredit : $"Designed by {_o.Credit.Trim()}   ·   {StyleCredit}";

    int TeeSetsShown => Math.Min(3, _holes.Count == 0 ? 0 : TeeSets.Count(_course) > 3 ? 2 : TeeSets.Count(_course));
    float BlockWide => HoleWide + ParWide + YardsWide * TeeSetsShown;
    int Blocks => _holes.Count == 0 ? 0 : _holes.Count > 9 ? 2 : 1;
    /// <summary>Rows under the heading: the longer nine and its sum.</summary>
    int Rows => _holes.Count == 0 ? 0 : (_holes.Count > 9 ? Math.Max(9, _holes.Count - 9) : _holes.Count) + 1;
    float CardTop => _holes.Count == 0 ? PlanLine - 48 : (_holes.Count > 9 ? TotalLine - 41 : TotalLine) - (Rows - 1) * RowStep - 25;
    float FactsLine => CardTop - 24;
    float PlaceLineAt => FactsLine - 21;
    float TitleLine => PlaceLine.Length > 0 ? PlaceLineAt - 25 : FactsLine - 25;

    /// <summary>The corner the title, card and credits take, on the left-hand side.</summary>
    SKRect TitleBox
    {
        get
        {
            float W(string s, float size) => LayeredWoodRenderer.Width(s, _face, size, 0, LongestTitle);
            float wide = new[] { W(_course.Name, TitleSize), W(PlaceLine, FactSize), 340, W(Credits, 14.7f), Blocks * BlockWide + (Blocks - 1) * BlockGap }.Max();
            return new SKRect(0, TitleLine - 45, Margin + wide + 22, PageH);
        }
    }

    void Say(SKCanvas canvas, string text, float x, float y, float size, SKTextAlign align = SKTextAlign.Left, float most = 2000) =>
        LayeredWoodRenderer.Text(canvas, text, x, y, _face, size, Ink, align, most: most);

    void DrawSheet(SKCanvas canvas)
    {
        foreach (var (number, at) in _numberSpots)
            LayeredWoodRenderer.Text(canvas, number.ToString(CultureInfo.InvariantCulture), at.X, at.Y + NumberSize * 0.34f, _face, NumberSize, SKColor.Parse("#16160E"));
        if (_callout is { } c)
        {
            using (var pen = Pen(Ink, 1.3f)) canvas.DrawLine(c.From, c.To, pen);
            Say(canvas, CalloutText, c.At.X, c.At.Y, CalloutSize, c.Align);
        }
        DrawNorth(canvas);

        float x = LetteringOnRight ? PageW - (TitleBox.Right - 22) : Margin;
        Say(canvas, _course.Name, x, TitleLine, TitleSize, most: LongestTitle);
        Say(canvas, PlaceLine, x, PlaceLineAt, FactSize, most: LongestTitle);
        Say(canvas, Facts, x, FactsLine, FactSize);
        for (int i = 0; i < Blocks; i++) DrawNine(canvas, x + i * (BlockWide + BlockGap), CardRows(back: i == 1));
        if (Blocks == 2)
            Say(canvas, $"total    par {_holes.Sum(h => h.Par)}   " + string.Join("   ", CardTees().Select(t => $"{t.Name} {_holes.Sum(h => Yards(h, t.Set)).ToString("N0", CultureInfo.InvariantCulture)}")) + " yards",
                x, TotalLine, RowSize, most: 2 * BlockWide + BlockGap);
        Say(canvas, "OVERALL SITE PLAN", x, PlanLine, 32);
        Say(canvas, Credits, x, FootLine, 14.7f, most: LongestTitle);
        if (LetteringOnRight) Say(canvas, Attribution.Text, 37, FootLine + 5, 11.3f);
        else Say(canvas, Attribution.Text, PageW - 37, FootLine + 5, 11.3f, SKTextAlign.Right);
    }

    void DrawNine(SKCanvas canvas, float x, IReadOnlyList<(string Hole, int Par, IReadOnlyList<int> Yards)> rows)
    {
        var tees = CardTees();
        float hole = x + HoleWide * 0.3f, par = x + HoleWide + ParWide * 0.32f;
        float Tee(int i) => x + HoleWide + ParWide + YardsWide * (i + 0.42f);
        Say(canvas, "hole", hole, CardTop, 11, SKTextAlign.Center);
        Say(canvas, "par", par, CardTop, 11, SKTextAlign.Center);
        for (int i = 0; i < tees.Count; i++) Say(canvas, tees[i].Name, Tee(i), CardTop, 11, SKTextAlign.Center, YardsWide - 3);
        using var rule = Pen(Ink, 0.9f); using var thin = Pen(Ink, 0.6f);
        canvas.DrawLine(x, CardTop + 5, x + BlockWide, CardTop + 5, rule);
        for (int r = 0; r < rows.Count; r++)
        {
            bool sum = r == rows.Count - 1;
            float y = CardTop + 21 + r * RowStep + (sum ? 4 : 0);
            if (sum) canvas.DrawLine(x, y - RowStep + 2, x + BlockWide, y - RowStep + 2, thin);
            Say(canvas, rows[r].Hole, hole, y, RowSize, SKTextAlign.Center);
            Say(canvas, rows[r].Par.ToString(CultureInfo.InvariantCulture), par, y, RowSize, SKTextAlign.Center);
            for (int i = 0; i < tees.Count; i++) Say(canvas, rows[r].Yards[i].ToString("N0", CultureInfo.InvariantCulture), Tee(i), y, RowSize, SKTextAlign.Center);
        }
    }

    /// <summary>A long arrow over the word, turned with the map.</summary>
    void DrawNorth(SKCanvas canvas)
    {
        var at = new SKPoint(LetteringOnRight ? PageW - 100 : 100, 107);
        var north = Projection.MapDirection(MapProjection.North);
        SKPoint P(float up, float aside) => new(at.X + north.X * up - north.Y * aside, at.Y + north.Y * up + north.X * aside);
        using var ink = Fill(Ink);
        foreach (var shape in new SKPoint[][] { [P(50, 0), P(12, 10.7f), P(19, 0), P(12, -10.7f)], [P(22, -2.3f), P(22, 2.3f), P(-50, 2.3f), P(-50, -2.3f)] })
        {
            using var b = new SKPathBuilder(); b.AddPoly(shape, close: true); using var p = b.Detach();
            canvas.DrawPath(p, ink);
        }
        Say(canvas, "NORTH", at.X, 188, 30.7f, SKTextAlign.Center);
    }
}
