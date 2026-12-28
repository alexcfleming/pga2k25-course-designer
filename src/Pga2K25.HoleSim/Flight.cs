using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;

namespace Pga2K25.HoleSim;

/// <summary>
/// The flight rows of the assumption sheet (all PLACEHOLDER until measured in the game).
/// </summary>
/// <param name="Trees">Trees stop shots.</param>
/// <param name="HighGround">High ground stops shots (only with terrain on).</param>
/// <param name="Through">Chance that a ball flies through a crown untouched.</param>
/// <param name="Kept">Share of the carry still to come that a stopped ball keeps before it drops.</param>
public sealed record FlightRule(bool Trees, bool HighGround, double Through, double Kept);

public enum FlightStop : byte { None, Tree, HighGround }

/// <summary>Where a shot comes down, and what stopped it if something did.</summary>
public readonly record struct FlightEnd(FramePoint Landing, FlightStop Stop);

/// <summary>
/// One tree as the ball meets it, in the hole's frame (yards) with heights in feet above the ground it stands on. The
/// crown has the 3D view's stand-in sizes, times the plant's scale: a broadleaf is a ball of leaves 4 m out, from 3.8
/// to 10.6 m up; a conifer a cone 3.1 m out, from 2.3 to 13.4 m up. The game's own models differ (PLACEHOLDER).
/// A buried tree stands lower by as much as it is sunk.
/// </summary>
public readonly record struct SimTree(FramePoint At, bool Conifer, double Scale, double SunkFt = 0)
{
    public double RadiusYards => (Conifer ? 3.1 : 4.0) / HoleFrame.Yard * Scale;
    public double BottomFt => (Conifer ? 2.3 : 3.8) / HoleFrame.Foot * Scale - SunkFt;
    public double TopFt => (Conifer ? 13.4 : 10.6) / HoleFrame.Foot * Scale - SunkFt;

    /// <summary>How far out the crown reaches (yards) at a height above the ground; 0 above and below it.</summary>
    public double ReachAt(double heightFt)
    {
        double lo = BottomFt, hi = TopFt;
        if (heightFt <= lo || heightFt >= hi) return 0;
        if (Conifer) return RadiusYards * (hi - heightFt) / (hi - lo);
        double y = (heightFt - (lo + hi) / 2) / ((hi - lo) / 2);
        return RadiusYards * Math.Sqrt(1 - y * y);
    }
}

/// <summary>The trees near a hole, sorted into squares so a shot only looks at the ones under its line.</summary>
public sealed class TreeStand
{
    const double Cell = 20;   // yards
    readonly Dictionary<(int, int), List<int>> _cells = new();

    public IReadOnlyList<SimTree> Trees { get; }

    /// <summary>The widest crown, yards.</summary>
    public double WidestYards { get; }

    /// <summary>Trees at made-up spots: scatter groups and planted areas.</summary>
    public int Scattered { get; init; }

    TreeStand(IReadOnlyList<SimTree> trees)
    {
        Trees = trees; WidestYards = trees.Max(t => t.RadiusYards);
        for (int i = 0; i < trees.Count; i++)
        {
            var key = Key(trees[i].At);
            if (!_cells.TryGetValue(key, out var list)) _cells[key] = list = [];
            list.Add(i);
        }
    }

    /// <summary>The stand, or null when there are no trees (a hole without trees plays exactly as if there were no rule).</summary>
    public static TreeStand? Of(IReadOnlyList<SimTree> trees, int scattered = 0) => trees.Count == 0 ? null : new TreeStand(trees) { Scattered = scattered };

    /// <summary>The trees on and beside a hole's grid; trees standing in water are left out, as in the 3D view. Bushes, and buried trees showing no more than a bush, stop nothing.</summary>
    public static TreeStand? Of(CourseModel course, SurfaceGrid grid)
    {
        var trees = new List<SimTree>(); int scattered = 0;
        foreach (var p in PlantSpots.Of(course))
        {
            if (p.Species.Kind != PlantKind.Tree) continue;
            var at = grid.Frame.ToFrame(p.At);
            if (at.Lat < grid.LatMin || at.Lat > grid.LatMax || at.Along < grid.AlongMin || at.Along > grid.AlongMax || grid.At(at) == Ground.Water) continue;
            trees.Add(new SimTree(at, p.Species.Form == TreeForm.Conifer, p.Scale, p.SunkMetres / HoleFrame.Foot));
            if (!p.Placed) scattered++;
        }
        return Of(trees, scattered);
    }

    static (int, int) Key(FramePoint p) => ((int)Math.Floor(p.Lat / Cell), (int)Math.Floor(p.Along / Cell));

    /// <summary>Indices of the trees whose crown may reach the straight line between two points.</summary>
    public IEnumerable<int> Near(FramePoint a, FramePoint b)
    {
        double pad = WidestYards;
        var (i0, j0) = Key(new FramePoint(Math.Min(a.Lat, b.Lat) - pad, Math.Min(a.Along, b.Along) - pad));
        var (i1, j1) = Key(new FramePoint(Math.Max(a.Lat, b.Lat) + pad, Math.Max(a.Along, b.Along) + pad));
        var d = b - a; double len = Math.Max(d.Length, 1e-9), reach = pad + Cell * 0.7072;
        for (int i = i0; i <= i1; i++)
            for (int j = j0; j <= j1; j++)
            {
                // The square's centre against the endless line: far squares of a diagonal shot are skipped.
                double cx = (i + 0.5) * Cell - a.Lat, cy = (j + 0.5) * Cell - a.Along;
                if (Math.Abs(cx * d.Along - cy * d.Lat) / len > reach || !_cells.TryGetValue((i, j), out var list)) continue;
                foreach (int t in list) yield return t;
            }
    }
}

/// <summary>
/// Whether a shot clears what stands under it. Its height is the drone playthrough's own curve (<see cref="FlightShape"/>)
/// over the straight line from the ball to where it would land. A tree's crown stops it unless it slips through; ground
/// that rises above the curve stops it there. Everything here is PLACEHOLDER until checked against the game.
/// </summary>
public static class Flight
{
    /// <summary>Carries (yds) from which trees and high ground are looked at: shorter shots are chips that run under or pop over.</summary>
    public const double MinTreeCarry = 30, MinGroundCarry = 40;

    /// <summary>Trees this close (yds) to a ball off the tee don't stop it: a golfer plays round, under or over the ones beside them.</summary>
    public const double ClearOfBall = 20;

    /// <summary>High ground counts from this far out (yds) to this share of the carry, where the ground stands this far (ft) above the ball.</summary>
    const double GroundFrom = 10, GroundTo = 0.9, GroundDepth = 1.6;

    /// <param name="terrain">The ground's heights; null plays level ground, where only trees count.</param>
    /// <param name="draw1">The shot's own draws: the same shot always meets a crown the same way. Both 0 is the plan's typical shot, which gets through only if most would.</param>
    public static FlightEnd End(TreeStand? trees, FlightRule? rule, ITerrainModel? terrain, FramePoint from, FramePoint landing, bool fromTee, double draw1, double draw2)
    {
        if (rule is null) return new(landing, FlightStop.None);
        if (terrain is { HasRelief: false }) terrain = null;
        if (!rule.Trees) trees = null;
        bool ground = rule.HighGround && terrain is not null;
        if (trees is null && !ground) return new(landing, FlightStop.None);
        var d = landing - from; double carry = d.Length;
        if (carry < MinTreeCarry || !double.IsFinite(carry)) return new(landing, FlightStop.None);
        var dir = d * (1 / carry);
        double h0 = terrain?.HeightFt(from) ?? 0, h1 = terrain?.HeightFt(landing) ?? 0, apex = FlightShape.ApexMetres(carry) / HoleFrame.Foot;
        double HeightAt(double run) => h0 + (h1 - h0) * run / carry + apex * FlightShape.ShareOfApex(run / carry, carry);

        double at = carry; var stop = FlightStop.None;
        if (ground && carry >= MinGroundCarry)
        {
            double step = Math.Max(4, carry / 40);
            for (double run = GroundFrom; run <= carry * GroundTo; run += step)
                if (terrain!.HeightFt(from + dir * run) > HeightAt(run) + GroundDepth) { at = run; stop = FlightStop.HighGround; break; }
        }
        if (trees is not null)
        {
            foreach (int i in trees.Near(from, from + dir * at))
            {
                var t = trees.Trees[i];
                var q = t.At - from; double run = q.Lat * dir.Lat + q.Along * dir.Along, off = Math.Abs(q.Lat * dir.Along - q.Along * dir.Lat), r = t.RadiusYards;
                if (off >= r || run <= 0 || run - r >= at || (!fromTee && run < ClearOfBall)) continue;
                double half = Math.Sqrt(r * r - off * off), foot = terrain?.HeightFt(t.At) ?? 0;
                // Five looks across the crown: is the ball inside it at any of them?
                for (int k = -2; k <= 2; k++)
                {
                    double x = run + half * k / 2.5;
                    if (x <= 0 || x >= at) continue;
                    double out2 = off * off + (x - run) * (x - run), reach = t.ReachAt(HeightAt(x) - foot);
                    if (out2 >= reach * reach) continue;
                    bool through = draw1 == 0 && draw2 == 0 ? rule.Through > 0.5 : ShotDraws.HashUniform(draw1, draw2, 1000 + i) < rule.Through;
                    if (!through) { at = x; stop = FlightStop.Tree; }
                    break;
                }
            }
        }
        return stop switch
        {
            FlightStop.Tree => new(from + dir * (at + (carry - at) * rule.Kept), stop),
            FlightStop.HighGround => new(from + dir * at, stop),
            _ => new(landing, stop),
        };
    }
}
