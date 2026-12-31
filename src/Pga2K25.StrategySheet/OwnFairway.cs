using Pga2K25.HoleSim;

namespace Pga2K25.StrategySheet;

/// <summary>
/// The fairway that belongs to a hole: the connected pieces that come within <see cref="ReachYards"/> yds of its line of
/// play before the green. The surface grid paints every fairway near the hole, the neighbours' included.
/// </summary>
public sealed class OwnFairway
{
    public const double ReachYards = 15;

    readonly SurfaceGrid _grid;
    readonly int[] _own;
    readonly FramePoint _green, _in;
    readonly double _half;

    OwnFairway(SurfaceGrid grid, int[] own, FramePoint green, FramePoint into, double half) { _grid = grid; _own = own; _green = green; _in = into; _half = half; }

    public bool Contains(FramePoint p) => Piece(p) >= 0;

    /// <summary>Which connected piece of the fairway a point is on, or −1 off it.</summary>
    public int Piece(FramePoint p)
    {
        int x = (int)Math.Floor(p.Lat - _grid.LatMin), y = (int)Math.Floor(p.Along - _grid.AlongMin);
        return x >= 0 && y >= 0 && x < _grid.Width && y < _grid.Height ? _own[y * _grid.Width + x] - 1 : -1;
    }

    /// <summary>Whether a point is on the tee's side of the green's front edge, along the last leg of the line of play.</summary>
    public bool ShortOfGreen(FramePoint p) { var d = p - _green; return d.Lat * _in.Lat + d.Along * _in.Along < -_half; }

    /// <summary>The own fairway's cells, as points in the hole's frame.</summary>
    public IEnumerable<FramePoint> Cells()
    {
        for (int y = 0; y < _grid.Height; y++)
            for (int x = 0; x < _grid.Width; x++)
                if (_own[y * _grid.Width + x] != 0) yield return _grid.CellCentre(x, y);
    }

    public static OwnFairway Of(HoleModel m)
    {
        var g = m.Grid; int w = g.Width, h = g.Height;
        var last = m.Route[^1] - m.Route[^2]; last *= 1 / Math.Max(last.Length, 1e-9);
        var own = new int[w * h]; int piece = 0;
        var result = new OwnFairway(g, own, m.GreenFrame, last, m.GreenDepthYards / 2.0);
        var queue = new Queue<int>();
        for (int k = 0; k < w * h; k++)
        {
            if (own[k] != 0 || g[k % w, k / w] != Ground.Fairway) continue;
            var c = g.CellCentre(k % w, k / w);
            if (c.Along < 0 || !result.ShortOfGreen(c) || Polyline.Nearest(m.Route, c).Distance > ReachYards) continue;
            own[k] = ++piece; queue.Enqueue(k);
            while (queue.Count > 0)
            {
                int q = queue.Dequeue(), x = q % w, y = q / w;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int xx = x + dx, yy = y + dy;
                        if (xx < 0 || yy < 0 || xx >= w || yy >= h || own[yy * w + xx] != 0 || g[xx, yy] != Ground.Fairway) continue;
                        own[yy * w + xx] = piece; queue.Enqueue(yy * w + xx);
                    }
            }
        }
        return result;
    }
}
