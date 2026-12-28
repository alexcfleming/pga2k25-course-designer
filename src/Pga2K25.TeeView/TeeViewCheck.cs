using Pga2K25.HoleSim;

namespace Pga2K25.TeeView;

/// <summary>What stands between the camera and one spot.</summary>
/// <param name="GroundHides">Height above the spot (ft) that the ground in between hides.</param>
/// <param name="TreesHide">The same for the trees, taken as solid from the ground up.</param>
/// <param name="GroundAt">Yards from the camera to the ground that hides the most.</param>
/// <param name="TreesFrom">Yards from the camera to the first and last trees over the line; 0 for none.</param>
public readonly record struct Sight(double GroundHides, double TreesHide, double GroundAt, double TreesFrom, double TreesTo)
{
    public double Hides => Math.Max(GroundHides, TreesHide);
}

public enum Verdict { Seen, Partly, Hidden }

/// <summary>A pin's flag or a key position: how much of it shows in each reading of the ground.</summary>
public sealed record TargetView(TeeTarget Target, double Yards, IReadOnlyList<Sight> Sights, double HeightFt)
{
    /// <summary>A spot on the ground counts as seen when no more than this is hidden, a flag when this much of its top shows (ft).</summary>
    public const double Slack = 0.05;

    public bool SeenIn(int reading) => Shows(Sights[reading].Hides);
    /// <summary>Whether it would show with the trees gone.</summary>
    public bool SeenPastTrees(int reading) => Shows(Sights[reading].GroundHides);
    bool Shows(double hides) => HeightFt > 0 ? hides <= HeightFt - Slack : hides <= Slack;
    public Verdict Verdict => Sights.All(s => Shows(s.Hides)) ? Verdict.Seen : Sights.Any(s => Shows(s.Hides)) ? Verdict.Partly : Verdict.Hidden;
    /// <summary>The trees hide it in some reading.</summary>
    public bool ByTrees => Sights.Any(s => !Shows(s.TreesHide));
    public bool ByGround => Sights.Any(s => !Shows(s.GroundHides));
}

/// <summary>How much of an area shows, lowest and highest over the readings of the ground, with the trees and without them.</summary>
public readonly record struct Share(double Low, double High, double LowNoTrees, double HighNoTrees)
{
    public static string Text(double low, double high)
    {
        string P(double v) => (v * 100).ToString("0", System.Globalization.CultureInfo.InvariantCulture);
        return high - low < 0.03 ? (high < 0.005 ? "none" : low > 0.995 ? "all" : $"about {P((low + high) / 2)}%") : $"{P(low)} to {P(high)}%";
    }
    public override string ToString() => Text(Low, High);
    public Verdict Verdict => Low >= 0.5 ? Verdict.Seen : High < 0.02 ? Verdict.Hidden : Verdict.Partly;
}

public sealed record HazardView(HazardPiece Piece, Share Share);

/// <summary>One line of the check: what, how it stands, and why.</summary>
public sealed record CheckRow(string Name, string Value, Verdict Verdict, string Text);

public sealed record TeeViewResult(
    TeeScene Scene,
    IReadOnlyList<TargetView> Flags,
    IReadOnlyList<TargetView> Letters,
    Share? Green,
    Share? Fairway,
    IReadOnlyList<HazardView> Hazards,
    IReadOnlyList<CheckRow> Rows,
    IReadOnlyList<string> Fixes);

/// <summary>
/// What the game's tee camera can see of a hole: its flags, green, fairway, hazards and key positions, what is in the way
/// and what would open it up. A spot shows when the straight line from the camera clears the ground and the trees.
/// </summary>
public static class TeeViewCheck
{
    /// <summary>The flag's top above the ground (ft), as the simulator's sight lines have it.</summary>
    public const double FlagFeet = 7;
    /// <summary>A lowering is worked out to show this much of the flag.</summary>
    const double FlagShown = 3;
    const double GroundStep = 0.5, TreeStep = 0.25;
    /// <summary>Spots looked at for an area's share.</summary>
    const int AreaSpots = 700;
    /// <summary>How far the marker is tried from where it is when the hole has no drawn tee (yds).</summary>
    const int TryWithin = 5;

    public static Sight Look(TeeScene s, FramePoint camera, double eyeFt, FramePoint p, int reading)
    {
        var d = p - camera; double len = d.Length;
        double at = s.HeightFt(p, reading), ground = double.MinValue, trees = double.MinValue, groundAt = 0, from = 0, to = 0;
        if (len < 3) return default;
        int n = (int)((len - 1) / TreeStep), skip = (int)Math.Round(GroundStep / TreeStep);
        for (int i = 4; i < n; i++)
        {
            double t = i * TreeStep;
            var q = camera + d * (t / len);
            double top = s.TreeTopFt(q);
            if (top == 0 && i % skip != 0) continue;
            double h = s.HeightFt(q, reading), slope = (h - eyeFt) / t;
            if (slope > ground) { ground = slope; groundAt = t; }
            if (top == 0) continue;
            trees = Math.Max(trees, (h + top - eyeFt) / t);
            if (from == 0) from = t;
            to = t;
        }
        double Hides(double slope) => slope == double.MinValue ? 0 : Math.Max(0, eyeFt + slope * len - at);
        return new Sight(Hides(ground), Hides(trees), groundAt, from, to);
    }

    /// <summary>The shortest tree that would hide the top of <paramref name="aboveFt"/> over <paramref name="p"/>, among the trees on the line (ft).</summary>
    static double TreeThatHides(TeeScene s, FramePoint camera, double eyeFt, FramePoint p, double aboveFt, int reading)
    {
        var d = p - camera; double len = d.Length, target = s.HeightFt(p, reading) + aboveFt, least = double.MaxValue;
        for (double t = 1; t < len - 1; t += TreeStep)
        {
            var q = camera + d * (t / len);
            if (s.TreeTopFt(q) > 0) least = Math.Min(least, eyeFt + (target - eyeFt) * t / len - s.HeightFt(q, reading));
        }
        return Math.Max(0, least);
    }

    static (FramePoint At, double[] Eye) Stand(TeeScene s, FramePoint marker)
    {
        var at = s.CameraFor(marker).At;
        return (at, Enumerable.Range(0, TeeScene.Readings).Select(r => s.HeightFt(at, r) + s.CameraFeet).ToArray());
    }

    static TargetView View(TeeScene s, (FramePoint At, double[] Eye) cam, TeeTarget t, FramePoint marker, double height) =>
        new(t, t.At.DistanceTo(marker), Enumerable.Range(0, TeeScene.Readings).Select(r => Look(s, cam.At, cam.Eye[r], t.At, r)).ToArray(), height);

    /// <param name="fixes">Work out what would open the view up too, which is most of the time a check takes.</param>
    public static TeeViewResult Run(TeeScene s, bool fixes = true)
    {
        var cam = Stand(s, default);
        var flags = s.Pins.Select(p => View(s, cam, p, default, FlagFeet)).ToList();
        var letters = s.Letters.Select(p => View(s, cam, p, default, 0)).ToList();

        // Cells by what they are, so an area's share is taken over its own cells.
        var green = new List<int>(); var fairway = new List<int>();
        var pieces = s.Hazards.ToDictionary(h => h.Id, _ => new List<int>());
        for (int i = 0; i < s.Width * s.Height; i++)
        {
            switch (s[i])
            {
                case Seen.Green when s.Centre(i).DistanceTo(s.Hole.GreenFrame) <= 45: green.Add(i); break;
                case Seen.Fairway when Polyline.Nearest(s.Hole.Route, s.Centre(i)).Distance <= 55: fairway.Add(i); break;
                case Seen.Bunker or Seen.Water when s.PieceOf(i) is > 0 and var id: pieces[id].Add(i); break;
            }
        }
        Share ShareOf(List<int> cells)
        {
            int step = Math.Max(1, cells.Count / AreaSpots), n = (cells.Count + step - 1) / step;
            var seen = new int[TeeScene.Readings]; var past = new int[TeeScene.Readings];
            Parallel.For(0, n, i =>
            {
                var p = s.Centre(cells[i * step]);
                for (int r = 0; r < TeeScene.Readings; r++)
                {
                    var look = Look(s, cam.At, cam.Eye[r], p, r);
                    if (look.Hides <= TargetView.Slack) Interlocked.Increment(ref seen[r]);
                    if (look.GroundHides <= TargetView.Slack) Interlocked.Increment(ref past[r]);
                }
            });
            return new Share(seen.Min() / (double)n, seen.Max() / (double)n, past.Min() / (double)n, past.Max() / (double)n);
        }
        Share? greenShare = green.Count > 0 ? ShareOf(green) : null, fairwayShare = fairway.Count > 0 ? ShareOf(fairway) : null;
        var hazards = s.Hazards.OrderBy(h => h.Yards).Select(h => new HazardView(h, ShareOf(pieces[h.Id]))).ToList();

        var result = new TeeViewResult(s, flags, letters, greenShare, fairwayShare, hazards, [], []);
        return result with { Rows = Describe(result, cam), Fixes = fixes ? Fixes(result, cam) : [] };
    }

    // ───────────────────────────── in words ─────────────────────────────

    public static string List(IEnumerable<string> names)
    {
        var n = names.ToList();
        return n.Count switch { 0 => "", 1 => n[0], _ => string.Join(", ", n[..^1]) + " and " + n[^1] };
    }

    static string Flag(IReadOnlyCollection<string> names) => (names.Count == 1 ? "flag " : "flags ") + List(names);
    static string Upper(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
    static string Range(double a, double b) => Math.Round(a) == Math.Round(b) ? $"{a:0}" : $"{a:0} to {b:0}";
    /// <summary>A small height: inches under a foot, a decimal under 10 ft.</summary>
    static string Feet(double ft) => ft < 0.95 ? $"{Math.Max(1, Math.Round(ft * 12)):0} in" : ft < 9.95 ? $"{ft:0.#} ft" : $"{ft:0} ft";

    static List<CheckRow> Describe(TeeViewResult r, (FramePoint At, double[] Eye) cam)
    {
        var s = r.Scene; double back = s.BackYards;
        var rows = new List<CheckRow>();

        if (r.Flags.Count > 0)
        {
            int[] seen = Enumerable.Range(0, TeeScene.Readings).Select(k => r.Flags.Count(f => f.SeenIn(k))).ToArray();
            string value = seen.Min() == seen.Max() ? $"{seen[0]} of {r.Flags.Count}" : $"{seen.Min()} to {seen.Max()} of {r.Flags.Count}";
            var verdict = seen.Min() == r.Flags.Count ? Verdict.Seen : seen.Max() == 0 ? Verdict.Hidden : Verdict.Partly;
            var say = new List<string>();
            var trees = r.Flags.Where(f => f.ByTrees).ToList(); var ground = r.Flags.Where(f => !f.ByTrees && f.ByGround).ToList();
            if (trees.Count > 0)
            {
                double from = trees.Min(f => f.Sights.Min(x => x.TreesFrom)) - back, to = trees.Max(f => f.Sights.Max(x => x.TreesTo)) - back;
                var least = trees.SelectMany(f => Enumerable.Range(0, TeeScene.Readings).Select(k => TreeThatHides(s, cam.At, cam.Eye[k], f.Target.At, FlagFeet, k))).ToList();
                say.Add($"{(trees.Count == r.Flags.Count ? "Hidden" : $"{Upper(Flag(trees.Select(f => f.Target.Name).ToList()))} hidden")} by the trees {Range(from, to)} yds out. Any tree there over about {Range(least.Min(), least.Max())} ft tall is in the way.");
            }
            if (ground.Count > 0)
                say.Add($"{Upper(Flag(ground.Select(f => f.Target.Name).ToList()))} {(ground.Count == 1 ? "sits" : "sit")} behind the ground {GroundSpot(ground, back)}.");
            var low = r.Flags.Where(f => f.Verdict == Verdict.Seen && FlagFeet - f.Sights.Max(x => x.Hides) < FlagShown).ToList();
            if (low.Count > 0) say.Add($"Only the top of {Flag(low.Select(f => f.Target.Name).ToList())} shows.");
            rows.Add(new CheckRow("Flags", value, verdict, say.Count == 0 ? "Every flag shows." : string.Join(" ", say)));
        }
        if (r.Green is { } g) rows.Add(Area("Green", g, "Most of it shows.", "The ground in front hides the rest.", "The ground in front hides nearly all of it."));
        if (r.Fairway is { } fw) rows.Add(Area("Fairway", fw, "Most of it shows.", "Rises in the ground hide the rest.", "Rises in the ground hide nearly all of it."));
        foreach (var l in r.Letters)
        {
            string value = l.Verdict switch { Verdict.Seen => "seen", Verdict.Partly => "borderline", _ => "hidden" };
            double hides = l.Sights.Max(x => x.GroundHides);
            string text = l.Verdict == Verdict.Seen ? "Nothing in the way."
                : l.ByTrees ? $"Behind the trees {Range(l.Sights.Min(x => x.TreesFrom) - back, l.Sights.Max(x => x.TreesTo) - back)} yds out." + (l.ByGround ? $" The ground hides it by up to {Feet(hides)} as well." : "")
                : $"The ground {GroundSpot([l], back)} hides it by up to {Feet(hides)}.";
            rows.Add(new CheckRow($"{l.Target.Name}, {l.Yards:0} yds", value, l.Verdict, text));
        }
        var sand = r.Hazards.Where(h => h.Piece.Kind == Seen.Bunker).ToList();
        if (sand.Count > 0) rows.Add(Pieces("Bunkers", sand));
        var water = r.Hazards.Where(h => h.Piece.Kind == Seen.Water).ToList();
        if (water.Count > 0) rows.Add(Pieces("Water", water));
        return rows;

        CheckRow Area(string name, Share v, string all, string rest, string none)
        {
            bool trees = v.LowNoTrees - v.Low > 0.03 || v.HighNoTrees - v.High > 0.03;
            string text = trees ? $"Without the trees it would be {Share.Text(v.LowNoTrees, v.HighNoTrees)}." : v.Verdict switch { Verdict.Seen => v.Low >= 0.9 ? "Nothing much in the way." : all, Verdict.Partly when v.High >= 0.15 => rest, _ => none };
            // Under about a seventh reads as hidden, even if a sliver shows.
            return new CheckRow(name, v.ToString(), v.High < 0.15 ? Verdict.Hidden : v.Verdict, text);
        }
        static CheckRow Pieces(string name, List<HazardView> of)
        {
            int seen = of.Count(h => h.Share.Verdict == Verdict.Seen), hidden = of.Count(h => h.Share.Verdict == Verdict.Hidden);
            var verdict = seen == of.Count ? Verdict.Seen : hidden == of.Count ? Verdict.Hidden : Verdict.Partly;
            string value = of.Count == 1 ? of[0].Share.Verdict switch { Verdict.Seen => "seen", Verdict.Hidden => "hidden", _ => "in part" }
                : seen == of.Count ? "all seen" : hidden == of.Count ? "all hidden" : hidden == 0 ? (seen == 0 ? "all in part" : "all show") : $"{of.Count - hidden} of {of.Count}";
            string At(HazardView h) => h.Piece.Kind == Seen.Water ? $"starting {h.Piece.From:0} yds out" : $"at {h.Piece.Yards:0} yds";
            string text;
            if (of.Count <= 2) text = Upper(string.Join(", ", of.Select((h, i) => h.Share.Verdict == Verdict.Hidden ? $"the one {At(h)} is hidden" : $"{h.Share} of the one {At(h)}"))) + ".";
            else
            {
                var gone = of.Where(h => h.Share.Verdict == Verdict.Hidden).ToList(); var part = of.Where(h => h.Share.Verdict == Verdict.Partly).ToList();
                string Yards(List<HazardView> l) => List(l.Take(6).Select(h => $"{(h.Piece.Kind == Seen.Water ? h.Piece.From : h.Piece.Yards):0}")) + " yds" + (l.Count > 6 ? $" and {l.Count - 6} more" : "");
                text = string.Join(" ", new[] { gone.Count > 0 ? $"Hidden: {Yards(gone)}." : "", part.Count > 0 ? $"In part: {Yards(part)}." : "" }.Where(t => t != ""));
                if (text == "") text = "At least half of each shows.";
            }
            return new CheckRow(name, value, verdict, text);
        }
    }

    /// <summary>Where the ground that hides these stands: "on the front of the tee" close in, otherwise its yards from the marker.</summary>
    static string GroundSpot(IReadOnlyList<TargetView> hidden, double back)
    {
        var at = hidden.SelectMany(f => f.Sights.Where((_, k) => !f.SeenPastTrees(k)).Select(x => x.GroundAt - back)).DefaultIfEmpty(0).ToList();
        return at.Max() < 40 ? $"just in front of the tee, {Range(Math.Max(0, at.Min()), at.Max())} yds out" : $"{Range(at.Min(), at.Max())} yds out";
    }

    // ───────────────────────────── what would open it up ─────────────────────────────

    static List<string> Fixes(TeeViewResult r, (FramePoint At, double[] Eye) cam)
    {
        var s = r.Scene;
        var all = r.Flags.Concat(r.Letters).ToList();
        var hidden = all.Where(t => t.Verdict != Verdict.Seen).ToList();
        var fixes = new List<string>();
        if (hidden.Count == 0) return fixes;

        // ── the marker ──
        int Score(IEnumerable<TargetView> v) => v.Where(t => t.Verdict == Verdict.Seen).Sum(t => t.HeightFt > 0 ? 10 : 6);
        List<TargetView> From(FramePoint marker)
        {
            var c = Stand(s, marker);
            return s.Pins.Select(p => View(s, c, p, marker, FlagFeet)).Concat(s.Letters.Select(p => View(s, c, p, marker, 0))).ToList();
        }
        var tries = new List<FramePoint>();
        if (s.DrawnTee is { } tee)
        {
            for (double a = Math.Ceiling(tee.Min(p => p.Along)) + 1; a <= tee.Max(p => p.Along) - 1; a += 2)
                for (double l = Math.Ceiling(tee.Min(p => p.Lat)) + 1; l <= tee.Max(p => p.Lat) - 1; l += 1)
                    if (Inside(tee, new FramePoint(l, a))) tries.Add(new FramePoint(l, a));
        }
        else
            for (int a = -TryWithin; a <= TryWithin; a++)
                for (int l = -TryWithin; l <= TryWithin; l++) tries.Add(new FramePoint(l, a));
        // Nearest first, so of the spots that show as much the shortest move is taken.
        tries = tries.OrderBy(p => p.Length).Take(900).ToList();
        int now = Score(all), best = now; FramePoint spot = default; List<TargetView>? there = null;
        var tried = new List<TargetView>[tries.Count];
        Parallel.For(0, tries.Count, i => tried[i] = From(tries[i]));
        for (int i = 0; i < tries.Count; i++)
            if (Score(tried[i]) is var score && score > best) { best = score; spot = tries[i]; there = tried[i]; }
        string on = s.DrawnTee is null ? "if the tee has room" : "still on the drawn tee";
        if (there is not null)
        {
            var gained = hidden.Where(t => there.First(x => x.Target == t.Target).Verdict == Verdict.Seen).ToList();
            var lost = all.Where(t => t.Verdict == Verdict.Seen && there.First(x => x.Target == t.Target).Verdict != Verdict.Seen).ToList();
            var still = hidden.Except(gained).ToList();
            fixes.Add($"Move the marker {Move(spot)}, {on}: {Named(gained)} {(gained.Count == 1 ? "shows" : "show")}."
                + (still.Count > 0 ? $" {Upper(Named(still))} {(still.Count == 1 ? "stays" : "stay")} hidden or borderline." : "")
                + (lost.Count > 0 ? $" {Upper(Named(lost))} would be lost." : ""));
        }
        else fixes.Add($"Moving the marker {(s.DrawnTee is null ? $"up to {TryWithin} yds" : "around the drawn tee")} does not bring any of them into view.");

        // ── the trees ──
        var trees = hidden.Where(t => t.ByTrees).ToList();
        if (trees.Count > 0)
        {
            var clear = trees.Where(t => !t.ByGround).ToList(); var edge = trees.Except(clear).ToList();
            string text = "Leave out the trees in the way: ";
            text += clear.Count > 0 ? $"{Named(clear)} {(clear.Count == 1 ? "shows" : "show")}" : "";
            if (edge.Count > 0)
                text += (clear.Count > 0 ? ", and " : "") + $"{Named(edge)} {(edge.Count == 1 ? "still has" : "still have")} up to {Feet(edge.Max(t => t.Sights.Max(x => Over(t, x))))} of ground in the way";
            fixes.Add(text + ".");
        }

        // ── the ground ──
        foreach (var group in new[] { hidden.Where(t => t.ByGround && t.HeightFt > 0).ToList(), hidden.Where(t => t.ByGround && t.HeightFt == 0).ToList() })
        {
            if (group.Count == 0) continue;
            double from = double.MaxValue, to = 0, cut = 0, raise = 0;
            foreach (var t in group)
                for (int k = 0; k < TeeScene.Readings; k++)
                {
                    var d = t.Target.At - cam.At; double len = d.Length;
                    double target = s.HeightFt(t.Target.At, k) + (t.HeightFt > 0 ? FlagFeet - FlagShown : 0);
                    for (double x = 1; x < len - 1; x += GroundStep)
                    {
                        double over = s.HeightFt(cam.At + d * (x / len), k) - (cam.Eye[k] + (target - cam.Eye[k]) * x / len);
                        if (over <= TargetView.Slack) continue;
                        from = Math.Min(from, x); to = Math.Max(to, x); cut = Math.Max(cut, over); raise = Math.Max(raise, over * len / (len - x));
                    }
                }
            if (cut <= 0) continue;
            from -= s.BackYards; to -= s.BackYards;
            string what = group[0].HeightFt > 0 ? $"the top {FlagShown:0} ft of {Named(group)} {(group.Count == 1 ? "shows" : "show")}" : $"{Named(group)} {(group.Count == 1 ? "shows" : "show")}";
            string past = trees.Intersect(group).Any() ? ", once the trees are out of the way" : "";
            fixes.Add($"Lower the ground {(to < 40 ? "just in front of the tee, " : "")}{Range(Math.Max(0, from), to)} yds out by up to {Feet(cut)}"
                + (raise is > 0.95 and < 12 ? $", or raise the tee about {raise:0} ft" : "") + $": {what}{past}.");
        }
        return fixes;

        static double Over(TargetView t, Sight x) => t.HeightFt > 0 ? Math.Max(0, x.GroundHides - t.HeightFt) : x.GroundHides;
        string Named(IReadOnlyList<TargetView> of)
        {
            var f = of.Where(t => t.HeightFt > 0).Select(t => t.Target.Name).ToList(); var l = of.Where(t => t.HeightFt == 0).Select(t => t.Target.Name).ToList();
            string flags = f.Count == 0 ? "" : f.Count == s.Pins.Count && f.Count > 1 ? (f.Count == 2 ? "both flags" : $"all {f.Count} flags") : Flag(f);
            return flags == "" ? List(l) : l.Count == 0 ? flags : f.Count > 1 || l.Count > 1 ? $"{flags}, and {List(l)}" : $"{flags} and {l[0]}";
        }
    }

    static string Move(FramePoint p)
    {
        var parts = new List<string>();
        if (Math.Abs(p.Lat) >= 0.5) parts.Add($"{Math.Abs(p.Lat):0} {(Math.Abs(p.Lat) < 1.5 ? "yd" : "yds")} {(p.Lat < 0 ? "left" : "right")}");
        if (Math.Abs(p.Along) >= 0.5) parts.Add($"{Math.Abs(p.Along):0} {(Math.Abs(p.Along) < 1.5 ? "yd" : "yds")} {(p.Along < 0 ? "back" : "forward")}");
        return string.Join(" and ", parts);
    }

    static bool Inside(IReadOnlyList<FramePoint> ring, FramePoint p)
    {
        bool inside = false;
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            if (ring[i].Along > p.Along != ring[j].Along > p.Along
                && p.Lat < (ring[j].Lat - ring[i].Lat) * (p.Along - ring[i].Along) / (ring[j].Along - ring[i].Along) + ring[i].Lat) inside = !inside;
        return inside;
    }
}
