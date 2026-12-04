using SkiaSharp;

namespace Pga2K25.HoleSim;

/// <summary>Settings for <see cref="Sightlines"/>. The eye and flag heights are the Sightlines assumption rows.</summary>
public sealed record SightlineSettings
{
    public double EyeFeet { get; init; } = 5.5;
    public double FlagFeet { get; init; } = 7;
    /// <summary>Size of the cells checked, in yards.</summary>
    public double CellYards { get; init; } = 2;
    /// <summary>Only ground this close to the line of play is checked and shaded.</summary>
    public double CorridorYards { get; init; } = 55;
    /// <summary>The fairway band the Live checks question asks about, in yards along the line of play from the tee.</summary>
    public double LandingFrom { get; init; } = 300;
    public double LandingTo { get; init; } = 350;
    /// <summary>Distance between terrain samples along each sight line, in yards.</summary>
    public double StepYards { get; init; } = 1.5;
}

/// <summary>Whether a pin's cup and flag top can be seen from the tee.</summary>
public sealed record PinSight(int Pin, bool Cup, bool Flag);

/// <summary>What a golfer standing on one tee can see of the hole.</summary>
public sealed record SightlineResult(
    string Tee,
    int Par,
    FramePoint Eye,
    double? LandingShare,
    double GreenShare,
    double? LineHiddenFrom,
    FramePoint? LineHiddenAt,
    IReadOnlyList<PinSight> Pins,
    IReadOnlyList<FramePoint> Hidden,
    IReadOnlyList<FramePoint> HiddenLanding,
    double CellYards)
{
    /// <summary>The share the Live checks question is about: the 300–350 fairway, or the green on a par 3.</summary>
    public double? AnswerShare => Par == 3 ? GreenShare : LandingShare;
    public string? Answer => AnswerShare is { } s ? Sightlines.Word(s) : null;
    public int FlagsSeen => Pins.Count(p => p.Flag);
}

/// <summary>
/// Sightlines from the tee (4.7): which ground near the line of play a golfer on the tee can see. A spot is in view when
/// the straight line from the eye to the ground there clears the terrain in between. Works on any terrain model; the
/// answer is only as good as the terrain, so Studio labels it with the terrain gate's verdict.
/// </summary>
public static class Sightlines
{
    /// <summary>Green cells this close to the hole's green centre are its own green (others may sit in the grid).</summary>
    const double OwnGreenYards = 45;

    /// <summary>The line-of-play figure starts this far out and needs a hidden stretch this long.</summary>
    const double LineStartYards = 60, LineRunYards = 6;

    /// <summary>The Live checks answer for a share in view: All 90 % or more, Most 60–90 %, Some 10–60 %, None under 10 %.</summary>
    public static string Word(double share) => share >= 0.9 ? "All" : share >= 0.6 ? "Most" : share >= 0.1 ? "Some" : "None";

    /// <summary>How many steps apart two answers are (All, Most, Some, None), or null when either isn't one.</summary>
    public static int? StepsApart(string? a, string? b)
    {
        string[] order = ["All", "Most", "Some", "None"];
        int i = Array.IndexOf(order, a), j = Array.IndexOf(order, b);
        return i < 0 || j < 0 ? null : Math.Abs(i - j);
    }

    /// <summary>Sightlines from the hole's chosen tee.</summary>
    public static SightlineResult FromTee(HoleModel m, ITerrainModel terrain, SightlineSettings? s = null) =>
        From(m, terrain, m.Tees[m.TeeIndex].Name, new FramePoint(0, 0), s);

    /// <summary>
    /// Sightlines from every tee, all in the chosen tee's frame and terrain: each tee's line of play runs from that tee
    /// to the same aim marker and green.
    /// </summary>
    public static IReadOnlyList<SightlineResult> FromEveryTee(HoleModel m, ITerrainModel terrain, SightlineSettings? s = null) =>
        m.Tees.Select(t => t.Index == m.TeeIndex ? FromTee(m, terrain, s) : From(m, terrain, t.Name, m.Frame.ToFrame(t.World), s)).ToList();

    /// <summary>Sightlines from <paramref name="eye"/> (a tee, in the hole frame) along the hole's route.</summary>
    public static SightlineResult From(HoleModel m, ITerrainModel terrain, string teeName, FramePoint eye, SightlineSettings? s = null)
    {
        s ??= new SightlineSettings();
        var route = new List<FramePoint> { eye };
        route.AddRange(m.Route.Skip(1));
        double eyeFt = terrain.HeightFt(eye) + s.EyeFeet;

        bool Visible(FramePoint p, double aboveFt)
        {
            var d = p - eye; double len = d.Length;
            if (len < 3) return true;
            double target = terrain.HeightFt(p) + aboveFt;
            for (double t = 2; t < len - 1; t += s.StepYards)
            {
                double f = t / len;
                if (terrain.HeightFt(eye + d * f) > eyeFt + (target - eyeFt) * f + 0.05) return false;
            }
            return true;
        }

        var g = m.Grid; double c = s.CellYards;
        var hidden = new List<FramePoint>(); var hiddenLanding = new List<FramePoint>();
        int land = 0, landSeen = 0, green = 0, greenSeen = 0;
        for (double al = g.AlongMin; al < g.AlongMax; al += c)
            for (double la = g.LatMin; la < g.LatMax; la += c)
            {
                var p = new FramePoint(la + c / 2, al + c / 2);
                var ground = g.At(p);
                var near = Polyline.Nearest(route, p);
                if (near.Distance > s.CorridorYards) continue;
                if ((p - eye).Length < 5) continue;
                bool seen = Visible(p, 0);
                bool landing = m.Par != 3 && ground == Ground.Fairway && near.Along >= s.LandingFrom && near.Along <= s.LandingTo;
                if (landing) { land++; if (seen) landSeen++; }
                if (ground == Ground.Green && p.DistanceTo(m.GreenFrame) <= OwnGreenYards) { green++; if (seen) greenSeen++; }
                if (!seen) (landing ? hiddenLanding : hidden).Add(p);
            }

        // Where the line of play drops out of view: the start of the first hidden stretch of at least LineRunYards,
        // from LineStartYards out (nearer than that, forward tee boxes and the tee's own edge hide a few yards).
        double? lineFrom = null; FramePoint? lineAt = null; double run = 0;
        double? runStart = null; FramePoint? runAt = null;
        for (int i = 0; i + 1 < route.Count && lineFrom is null; i++)
        {
            var a = route[i]; var b = route[i + 1]; double len = a.DistanceTo(b);
            for (double t = 0; t < len; t += 1)
            {
                double along = run + t;
                if (along < LineStartYards) continue;
                var q = a + (b - a) * (t / Math.Max(len, 1e-9));
                if (Visible(q, 0)) { runStart = null; continue; }
                if (runStart is null) { runStart = along; runAt = q; }
                if (along - runStart >= LineRunYards) { lineFrom = runStart; lineAt = runAt; break; }
            }
            run += len;
        }

        var pins = m.Pins.Select(p => new PinSight(p.Number, Visible(p.Frame, 0), Visible(p.Frame, s.FlagFeet))).ToList();
        return new SightlineResult(teeName, m.Par, eye, land == 0 ? null : (double)landSeen / land, green == 0 ? 0 : (double)greenSeen / green,
            lineFrom, lineAt, pins, hidden, hiddenLanding, c);
    }

    /// <summary>
    /// The 3D view's data (the format <see cref="DriveShots3D"/> writes) with no shots: it stands behind the tee so you
    /// can look down the hole yourself, with what this tee sees as its caption.
    /// </summary>
    public static string Json3D(HoleModel m, SightlineResult r, int pin)
    {
        var eye = m.Frame.ToWorld(r.Eye);
        var at = m.Pins.FirstOrDefault(p => p.Number == pin)?.World ?? m.Green;
        static string N(double v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        static string S(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        string what = m.Par == 3 ? "green" : "300-350 fairway";
        string facts = $"{r.AnswerShare ?? 0:P0} of the {what} in view ({r.Answer ?? "none there"}) · line of play " +
            (r.LineHiddenFrom is { } lf ? $"out of view from {lf:0} yds" : "in view to the green") + $" · flags {r.FlagsSeen} of {r.Pins.Count}";
        return "{\"hole\":" + m.Number + ",\"title\":" + S($"Hole {m.Number} · the view from {r.Tee}") + ",\"facts\":" + S(facts) +
            ",\"tee\":[" + N(eye.X) + "," + N(eye.Z) + "],\"pin\":[" + N(at.X) + "," + N(at.Z) + "],\"kinds\":[],\"shots\":[]}";
    }

    static readonly SKColor HiddenInk = new(40, 40, 70, 115), LandingInk = new(230, 120, 0, 170), Route = new(30, 30, 30, 170),
        Seen = new(0, 140, 60), NotSeen = new(200, 30, 30), Label = new(40, 40, 70), LandingLabel = new(170, 85, 0);

    /// <summary>
    /// The hole map with the hidden ground shaded (orange in the 300–350 fairway band), the line of play, where it
    /// drops out of view, and a ring on each pin: green when its flag shows, red when it's hidden.
    /// </summary>
    public static byte[] RenderPng(HoleModel m, SightlineResult r, int selectedPin, double pixelsPerYard = 2)
    {
        var squares = r.Hidden.Select(p => (p, r.CellYards, HiddenInk)).Concat(r.HiddenLanding.Select(p => (p, r.CellYards, LandingInk))).ToList();
        var lines = new List<(FramePoint, FramePoint, SKColor, float)>();
        var route = new List<FramePoint> { r.Eye }; route.AddRange(m.Route.Skip(1));
        for (int i = 0; i + 1 < route.Count; i++) lines.Add((route[i], route[i + 1], Route, 2));
        var labels = new List<(FramePoint, string, SKColor)>();
        if (r.LandingShare is { } ls && r.HiddenLanding.Count > 0)
        {
            var at = new FramePoint(r.HiddenLanding.Average(p => p.Lat) + 38, r.HiddenLanding.Average(p => p.Along));
            labels.Add((at, $"300-350 fairway: {ls:P0} in view", LandingLabel));
        }
        if (r.LineHiddenFrom is { } lf && r.LineHiddenAt is { } la) labels.Add((la + new FramePoint(-32, 0), $"line of play out of view from {lf:0} yds", Label));
        var rings = r.Pins.Select(p => (m.Pins[p.Pin - 1].Frame, p.Flag ? Seen : NotSeen)).ToList();
        return HoleMapRenderer.RenderPng(m, new MapView
        {
            PixelsPerYard = pixelsPerYard, SelectedPin = selectedPin, ShowWidths = false,
            Overlay = new MapOverlay([], rings, labels, squares, lines),
        });
    }
}
