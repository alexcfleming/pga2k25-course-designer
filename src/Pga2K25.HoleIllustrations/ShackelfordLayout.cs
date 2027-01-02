using Pga2K25.CourseFormat;
using Pga2K25.YardageBook;
using SkiaSharp;

namespace Pga2K25.HoleIllustrations;

/// <summary>
/// Where things go on a Shackelford sheet: how large a 10-yard square prints, which square the back tee stands on, and
/// where the plan of the green sits. World → yards right of (U) and along (V) the line from the back tee to the green,
/// straight up the page.
/// </summary>
public sealed class ShackelfordLayout : IPlateProjection
{
    const double Yd = HoleAnalysis.Yard;

    /// <summary>Yards of ground kept below the back tee and past the end of the hole.</summary>
    public const double BelowTee = 20, PastEnd = 28;

    /// <summary>The scales the green plan may take: how many hole squares one of its 10-foot squares covers, largest first.</summary>
    static readonly double[] Scales = [3, 2.5, 2, 1.75, 1.5, 1.25, 1];

    /// <summary>The most of the grid's height the green plan may take beside the hole.</summary>
    const double TallestPlan = 0.62;

    /// <summary>The largest a 10-foot square of the green plan prints (page units).</summary>
    const double LargestGreenSquare = 66;

    readonly Vec2 _tee, _up, _right;

    /// <summary>Page units per 10-yard square.</summary>
    public float Square { get; }

    /// <summary>Hole squares per 10-foot square of the green plan.</summary>
    public double GreenScale { get; }
    public int Columns { get; }
    public int Rows { get; }
    public SKRect Grid { get; }

    /// <summary>The plan of the green, on the grid's lines.</summary>
    public SKRect Plan { get; }

    /// <summary>True when the plan sits above the hole (a par 3), false when it sits beside it.</summary>
    public bool PlanAbove { get; }

    /// <summary>Where the back tee stands on the page.</summary>
    public SKPoint Tee { get; }

    /// <summary>Yards straight up the page from the back tee to the green, and to the farthest turf.</summary>
    public double Length { get; }
    public double End { get; }

    /// <summary>The sheet's lettering, printed as vectors over the drawing.</summary>
    public List<Word> Words { get; } = [];

    /// <summary>The hollows drawn beside the hole, in yards.</summary>
    public IReadOnlyList<GroundForm> Hollows { get; internal set; } = [];

    /// <summary>The swale marked on the plan of the green; null when the green has none.</summary>
    public GreenSwale? Swale { get; internal set; }

    /// <param name="ground">The hole's turf and bunkers, which must fit on the grid.</param>
    /// <param name="green">The green's outline.</param>
    public ShackelfordLayout(HoleAnalysis a, IReadOnlyList<Vec2> ground, IReadOnlyList<Vec2> green)
    {
        _tee = a.BackTee;
        _up = (a.Green - a.BackTee).Normalized();
        _right = new Vec2(_up.Z, -_up.X);
        Length = Yards(a.Green).Z;
        var pts = ground.Select(Yards).ToList();
        End = Math.Max(Length + 6, pts.Select(p => p.Z).DefaultIfEmpty(0).Max());
        double behind = Math.Max(BelowTee, BelowTee - 8 - pts.Select(p => p.Z).DefaultIfEmpty(0).Min());
        int below = (int)Math.Ceiling(behind / 10);
        double lo = Math.Min(pts.Select(p => p.X).DefaultIfEmpty(0).Min(), 0) - 16, hi = Math.Max(pts.Select(p => p.X).DefaultIfEmpty(0).Max(), 0) + 16;
        var rim = green.Select(Yards).ToList();
        int wide = Squares(rim.Max(p => p.X) - rim.Min(p => p.X)), tall = Squares(rim.Max(p => p.Z) - rim.Min(p => p.Z));
        int holeRows = below + (int)Math.Ceiling((End + PastEnd - 6) / 10), holeColumns = (int)Math.Ceiling((hi - lo) / 10);

        var zone = ShackelfordPlateRenderer.GridZone;
        PlanAbove = a.Hole.Par <= 3 && holeRows <= 32;
        double k;
        if (PlanAbove)
        {
            // The plan at the left with its notes to its right, and the hole under it.
            k = 1.5;
            for (Rows = holeRows + 2 + (int)Math.Ceiling(tall * k); ; Rows++)
                if (Fits(Rows, (int)Math.Ceiling(wide * k) + 2, 355) && Fits(Rows, holeColumns + 1, 0)) break;
        }
        else
        {
            // The hole at the left, the plan at the right as large as the space between allows.
            k = 0;
            for (Rows = holeRows; k == 0; Rows++)
            {
                double sq = zone.Height / Rows; int columns = (int)(zone.Width / sq);
                k = Scales.FirstOrDefault(s => Math.Ceiling(wide * s) + holeColumns + 2 <= columns && tall * s <= Rows * TallestPlan && s * sq <= LargestGreenSquare);
            }
            Rows--;
        }
        GreenScale = k;
        Square = zone.Height / Rows;
        Columns = (int)(zone.Width / Square);
        Grid = new SKRect(zone.Left, zone.Top, zone.Left + Columns * Square, zone.Bottom);
        int planColumns = (int)Math.Ceiling(wide * k), planRows = (int)Math.Ceiling(tall * k);
        int planLeft = PlanAbove ? 1 : Columns - planColumns - 1, planTop = PlanAbove ? 1 : 2;
        int teeColumn = (int)Math.Ceiling(-lo / 10);
        if (PlanAbove) teeColumn = Math.Clamp(1 + planColumns / 2, teeColumn, Math.Max(teeColumn, Columns - (int)Math.Ceiling(hi / 10)));
        Tee = new SKPoint(Grid.Left + teeColumn * Square, Grid.Bottom - below * Square);
        Plan = SKRect.Create(Grid.Left + planLeft * Square, Grid.Top + planTop * Square, planColumns * Square, planRows * Square);

        bool Fits(int rows, int columns, float beside) => columns * zone.Height / rows + beside <= zone.Width;
        static int Squares(double yards) => (int)Math.Ceiling((yards * 3 + 18) / 10);
    }

    /// <summary>Yards right of the line (X) and along it (Z) from the back tee.</summary>
    public Vec2 Yards(Vec2 w)
    {
        var d = w - _tee;
        return new Vec2((d.X * _right.X + d.Z * _right.Z) / Yd, (d.X * _up.X + d.Z * _up.Z) / Yd);
    }

    public Vec2 World(Vec2 yards) => _tee + _right * (yards.X * Yd) + _up * (yards.Z * Yd);

    /// <summary>The page position of a point given in yards.</summary>
    public SKPoint At(Vec2 yards) => new(Tee.X + (float)(yards.X * Square / 10), Tee.Y - (float)(yards.Z * Square / 10));

    /// <summary>The yards at a page position.</summary>
    public Vec2 YardsAt(float x, float y) => new((x - Tee.X) / Square * 10, (Tee.Y - y) / Square * 10);

    public SKPoint Page(Vec2 w) => At(Yards(w));
    public SKPoint Pixel(Vec2 w) { var p = Page(w); return new SKPoint(p.X * PlateLayout.RasterScale, p.Y * PlateLayout.RasterScale); }
}
