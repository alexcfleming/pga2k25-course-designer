using Pga2K25.CourseFormat;

namespace Pga2K25.HoleSim;

/// <summary>
/// Where one shot lands when it is played many times: an outline that holds half of the landings and an outer edge that
/// holds 49 in 50. Both have the shot's own shape (wider short than long when the player misses short) and are sized
/// from the simulated landings, so wind, slopes and trees that stop a ball are in them.
/// </summary>
/// <param name="Half">The outline round half of the landings, in the hole's frame (yds), in order.</param>
/// <param name="Edge">The outline round 49 in 50 of them, the same way.</param>
public sealed record LandingPattern(IReadOnlyList<FramePoint> Half, IReadOnlyList<FramePoint> Edge)
{
    public const double EdgeShare = 0.98;
    public const int Points = 72, MinLandings = 50;

    /// <summary>The pattern of a set of landings of one shot, or null when there are too few to say.</summary>
    public static LandingPattern? Of(IReadOnlyList<FramePoint> landings, FramePoint from)
    {
        if (landings.Count < MinLandings) return null;
        var mid = LandingZone.Centre(landings);
        var along = mid - from;
        if (along.Length < 1) return null;
        along *= 1 / along.Length; var right = new FramePoint(along.Along, -along.Lat);
        var off = landings.Select(p => { var e = p - mid; return (Long: e.Lat * along.Lat + e.Along * along.Along, Side: e.Lat * right.Lat + e.Along * right.Along); }).ToList();
        // Each way's spread, read at the share of a bell curve one spread holds, so a few balls stopped by trees don't stretch it.
        static double Spread(IEnumerable<double> v) { var l = v.Order().ToList(); return l.Count == 0 ? 0.5 : Math.Max(0.5, l[(int)(0.683 * (l.Count - 1))]); }
        double s = Spread(off.Where(o => o.Long < 0).Select(o => -o.Long)), l = Spread(off.Where(o => o.Long >= 0).Select(o => o.Long)), w = Spread(off.Select(o => Math.Abs(o.Side)));
        var reach = off.Select(o => Math.Sqrt(Math.Pow(o.Long / (o.Long < 0 ? s : l), 2) + Math.Pow(o.Side / w, 2))).Order().ToList();
        double Holding(double share) => reach[Math.Min(reach.Count - 1, (int)Math.Ceiling(share * reach.Count) - 1)];
        List<FramePoint> Ring(double r) => Enumerable.Range(0, Points).Select(i =>
        {
            double a = 2 * Math.PI * i / Points, up = Math.Sin(a);
            return mid + along * (r * (up < 0 ? s : l) * up) + right * (r * w * Math.Cos(a));
        }).ToList();
        return new LandingPattern(Ring(Holding(0.5)), Ring(Holding(EdgeShare)));
    }

    /// <summary>The outlines in world metres (game X, Z), flat lists as the 3D pages take them.</summary>
    public WorldPattern InWorld(HoleFrame frame)
    {
        double[] Flat(IReadOnlyList<FramePoint> ring) => ring.Select(frame.ToWorld).SelectMany(p => new[] { Math.Round(p.X, 2), Math.Round(p.Z, 2) }).ToArray();
        return new WorldPattern(Flat(Half), Flat(Edge));
    }
}

/// <summary>A <see cref="LandingPattern"/> in world metres: x, z, x, z…</summary>
public sealed record WorldPattern(double[] Half, double[] Edge);

/// <summary>One shot after the drive, played many times at its best aim: for the 3D view.</summary>
public sealed record SpreadShot(string Kind, string Club, FramePoint From, IReadOnlyList<(FramePoint Landing, FramePoint Finish, Ground Lie)> Balls)
{
    public LandingPattern? Pattern { get; } = LandingPattern.Of(Balls.Select(b => b.Landing).ToList(), From);
    public double Share(Ground g) => Balls.Count == 0 ? 0 : Balls.Count(b => b.Lie == g) / (double)Balls.Count;

    /// <summary>A shot from a spot at an aim, spreads and all, on the simulator's own draws.</summary>
    public static SpreadShot Play(ShotContext c, string kind, string club, FramePoint from, FramePoint aim, int pin, bool fromTee, int n = 600)
    {
        var draws = ShotDraws.For(71, n);
        return new SpreadShot(kind, club, from, draws.Select(d =>
        {
            var s = ShotEngine.Shoot(c, from, aim, pin, d.Distance, d.Side, fromTee, value: false);
            return (s.Landing, s.Finish, s.Lie);
        }).ToList());
    }

    /// <summary>
    /// The shots that follow a drive, each from where the typical one before it stops: the approach on a par 4; on a par 5
    /// going for the green, or the lay-up and the shot in, whichever the second-shot plan prefers. Same plan as the
    /// playthrough's (<see cref="Playthrough"/>). <paramref name="c"/> is the player's own context.
    /// </summary>
    public static IReadOnlyList<SpreadShot> AfterDrive(ShotContext c, string playerId, double reach, FramePoint from, int pin, CancellationToken cancel = default)
    {
        var list = new List<SpreadShot>(); var at = from; bool par5 = c.Hole.Par >= 5;
        string Club(FramePoint a, FramePoint b) => ClubBag.NameFor(a.DistanceTo(b), playerId);
        if (par5)
        {
            var plan = SecondShot.Plan(c, c.HeatMap(pin, cancel), at, pin, reach, cancel: cancel);
            if (plan.GoGain < 0 && plan.BestLayup is { } layup)
            {
                var s = ShotEngine.Shoot(c, at, layup.Target, pin, 0, 0, value: false);
                list.Add(Play(c, "Lay-up", Club(at, s.Landing), at, layup.Target, pin, false));
                at = s.Finish;
            }
        }
        // On to the green. A shot that can't get there (out of reach, or a poor lie) is followed by the next; chips aren't drawn.
        var pinAt = c.Hole.Pins[pin - 1].Frame;
        while (list.Count < 3 && !(c.Grid.At(at) == Ground.Green && c.Green.OnGreen(at)) && (list.Count == 0 || at.DistanceTo(pinAt) > 40))
        {
            cancel.ThrowIfCancellationRequested();
            var g = LineGrading.Approach(c, at, pin, fromTee: false, "", cancel: cancel);
            var aim = (g.Lines.Count > 0 ? g.Lines[0].Best : g.Candidates.MinBy(x => x.Expected)!).Target;
            var typical = ShotEngine.Shoot(c, at, aim, pin, 0, 0, value: false);
            list.Add(Play(c, par5 && list.Count == 0 ? "Second shot" : "Approach", Club(at, typical.Landing), at, aim, pin, false));
            at = typical.Finish;
        }
        return list;
    }
}
