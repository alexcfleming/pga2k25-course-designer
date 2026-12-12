namespace Pga2K25.CourseFormat;

/// <summary>
/// A hole frame that follows a bending line of play: any point as yards along the line and yards to its side (− left,
/// + right, looking from the tee), and back. Past either end the end segments run on, so a green-side bunker beyond the
/// green still has a side. World north is −Z and east is −X, so the right of a forward unit vector f is (f.Z, −f.X).
/// </summary>
public sealed class RouteFrame
{
    const double Yard = 0.9144;

    readonly IReadOnlyList<Vec2> _line;
    readonly double[] _at;

    public RouteFrame(IReadOnlyList<Vec2> line)
    {
        if (line.Count < 2) throw new ArgumentException("A line of play needs two points.", nameof(line));
        _line = line;
        _at = new double[line.Count];
        for (int i = 1; i < line.Count; i++) _at[i] = _at[i - 1] + Vec2.Distance(line[i - 1], line[i]);
    }

    public double LengthMetres => _at[^1];

    /// <summary>(Lat, Along) in yards.</summary>
    public (double Lat, double Along) ToFrame(Vec2 p)
    {
        double best = double.MaxValue, lat = 0, along = 0;
        for (int i = 1; i < _line.Count; i++)
        {
            var a = _line[i - 1];
            var ab = _line[i] - a;
            double len = Vec2.Distance(a, _line[i]);
            if (len < 1e-9) continue;
            var f = ab * (1 / len);
            var right = new Vec2(f.Z, -f.X);
            var d = p - a;
            double t = d.X * f.X + d.Z * f.Z;
            double tc = Math.Clamp(t, i == 1 ? double.NegativeInfinity : 0, i == _line.Count - 1 ? double.PositiveInfinity : len);
            var foot = a + f * tc;
            double dist = Vec2.Distance(p, foot);
            if (dist < best)
            {
                best = dist;
                along = (_at[i - 1] + tc) / Yard;
                lat = (d.X * right.X + d.Z * right.Z) / Yard;
            }
        }
        return (lat, along);
    }

    /// <summary>The point so many metres along the line (clamped to its ends).</summary>
    public Vec2 PointAt(double metres)
    {
        metres = Math.Clamp(metres, 0, LengthMetres);
        for (int i = 1; i < _line.Count; i++)
            if (metres <= _at[i] || i == _line.Count - 1)
            {
                double len = _at[i] - _at[i - 1];
                double t = len < 1e-9 ? 0 : (metres - _at[i - 1]) / len;
                return _line[i - 1] + (_line[i] - _line[i - 1]) * t;
            }
        return _line[^1];
    }

    /// <summary>The world point at (lateral yards, yards along).</summary>
    public Vec2 ToWorld(double lat, double along)
    {
        double m = along * Yard;
        int i = 1;
        while (i < _line.Count - 1 && m > _at[i]) i++;
        var f = (_line[i] - _line[i - 1]).Normalized();
        var right = new Vec2(f.Z, -f.X);
        return _line[i - 1] + f * (m - _at[i - 1]) + right * (lat * Yard);
    }
}
