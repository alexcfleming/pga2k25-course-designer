using Pga2K25.CompareSaves;
using Pga2K25.CourseFormat;
using Pga2K25.GreensBook;
using Pga2K25.Maps;
using Pga2K25.Readiness;

namespace Pga2K25.CourseMemory;

/// <summary>
/// What changed on each hole between two saves: tees, greens, bunkers, drawn fairway widths, and the ground in the
/// landing area and round the green. Nothing here judges a change; <see cref="Ranking"/> orders them.
/// </summary>
public static class ChangeFinder
{
    const double Yard = 0.9144, SquareYard = Yard * Yard, SquareFeet = GreenSizes.SquareFeetPerSquareMetre;

    /// <summary>The least that is reported: below these it may be the modelling, not the designer.</summary>
    const double LeastMoveYards = 3, LeastBunkerMoveYards = 4, LeastWidthYards = 5, LeastGreenPercent = 10, LeastGroundSquareYards = 100;
    /// <summary>Sand pieces closer than this join into one bunker. The maps use 10 m; a little less keeps neighbours apart.</summary>
    const double SandMergeMetres = 6;
    /// <summary>A bunker that went and one that came this close, and much the same size, are taken as one that moved.</summary>
    const double FurthestBunkerMoveYards = 50;
    /// <summary>Further from every line of play than this, a bunker belongs to no hole.</summary>
    const double BunkerReachYards = 60;
    const double LandingReachYards = 35, GreenReachYards = 20, FairwayNearLineYards = 15;

    sealed record HolePair(Hole Was, Hole Is, HoleLayout Old, HoleLayout Now, GreenOutline OldGreen, GreenOutline NowGreen)
    {
        public int Number => Is.Number;
        public Vec2 Tee => Now.BackTee;
    }

    sealed record Sand(List<Vec2> Outline, double Area, Vec2 Centre);

    public static FoundChanges Find(CourseModel before, CourseModel after)
    {
        var notes = new List<string>();
        if (Renumbered(before, after) is { Length: > 0 } stop) return new([], stop, notes);

        var limits = new ReadinessLimits();
        CourseLayers old = CourseLayers.From(before), now = CourseLayers.From(after);
        var pairs = new List<HolePair>();
        foreach (int n in before.Holes.Concat(after.Holes).Select(h => h.Number).Distinct().Order())
        {
            Hole? a = before.Holes.FirstOrDefault(h => h.Number == n), b = after.Holes.FirstOrDefault(h => h.Number == n);
            if (a is null || b is null) { notes.Add($"Hole {n} is only in the {(a is null ? "later" : "earlier")} save, so there is nothing to compare."); continue; }
            if (a.Route.Count < 2 || b.Route.Count < 2) { notes.Add($"Hole {n} has no line of play yet."); continue; }
            if (a.Par != b.Par) notes.Add($"Hole {n}: par {a.Par} is now {b.Par}.");
            pairs.Add(new(a, b, old.Holes.First(h => h.Hole.Number == n), now.Holes.First(h => h.Hole.Number == n), GreenOutline.Resolve(before, a), GreenOutline.Resolve(after, b)));
        }

        var found = new List<Change>();
        foreach (var p in pairs) { Tees(p, found); Greens(p, found, notes); }
        Bunkers(before, after, old, now, pairs, limits, found, notes);
        Fairways(before, after, pairs, limits, found, notes);
        Ground(before, after, pairs, limits, found);
        return new(found, "", notes);
    }

    // ───────────────────────────── the order of the holes ─────────────────────────────

    /// <summary>Holes whose tee and green now carry another number: compared as they are, each would look like a new hole.</summary>
    static string Renumbered(CourseModel before, CourseModel after)
    {
        const double far = 100 * Yard, same = 60 * Yard;
        static Vec2 Tee(Hole h) => h.Tees.Count > 0 ? h.Tees[^1] : h.Route[0];
        var moved = new List<string>();
        foreach (var b in after.Holes.Where(h => h.Route.Count > 1))
        {
            var a = before.Holes.FirstOrDefault(h => h.Number == b.Number);
            if (a is { Route.Count: > 1 } && (Vec2.Distance(Tee(a), Tee(b)) < far || Vec2.Distance(a.GreenAnchor, b.GreenAnchor) < far)) continue;
            if (before.Holes.FirstOrDefault(h => h.Number != b.Number && h.Route.Count > 1 && Vec2.Distance(Tee(h), Tee(b)) < same && Vec2.Distance(h.GreenAnchor, b.GreenAnchor) < same) is { } was)
                moved.Add($"{was.Number} is now {b.Number}");
        }
        return moved.Count == 0 ? "" : $"The holes are numbered differently in these two saves ({string.Join(", ", moved)}), so a hole-by-hole comparison would be wrong.";
    }

    // ───────────────────────────── tees ─────────────────────────────

    static void Tees(HolePair p, List<Change> found)
    {
        IReadOnlyList<Vec2> a = p.Was.Tees, b = p.Is.Tees;
        if (a.Count != b.Count)
        {
            var at = (b.Count > a.Count ? b : a).MaxBy(t => (b.Count > a.Count ? a : b).Select(o => Vec2.Distance(o, t)).DefaultIfEmpty(1e6).Min());
            found.Add(new(p.Number, ChangeKind.TeesAddedOrRemoved, Zone.Tee, at, $"The hole had {Count(a.Count, "tee")}, now {b.Count}.") { Was = a.Count, Now = b.Count, Size = 1 });
            return;
        }
        int most = -1; double far = LeastMoveYards * Yard; int others = 0;
        for (int i = 0; i < a.Count; i++)
            if (Vec2.Distance(a[i], b[i]) is var d && d >= LeastMoveYards * Yard) { others++; if (d >= far) { far = d; most = i; } }
        if (most < 0) return;
        bool back = most == b.Count - 1;
        Vec2 from = a[most], to = b[most], aim = p.Is.Route[1];
        Vec2 facing = (aim - from).Normalized(), by = to - from;
        // The same aim point for both, so this is what the tee did, not what the aim point did.
        double turn = Degrees(aim - from, aim - to), longer = (Vec2.Distance(to, aim) - Vec2.Distance(from, aim)) / Yard;
        string name = back ? "back tee" : $"tee {most + 1} (1 is the shortest)";
        string line = $"The {name} moved {far / Yard:0} yds {Heading(by, facing, "forward", "back")}.";
        if (Math.Abs(longer) >= 3) line += $" The first shot is {Math.Abs(longer):0} yds {(longer > 0 ? "longer" : "shorter")} to the aim point.";
        if (turn >= 2) line += $" It turns the first shot {turn:0} degrees.";
        if (others > 1) line += $" {Count(others - 1, "other tee")} moved too.";
        found.Add(new(p.Number, ChangeKind.TeeMoved, Zone.Tee, to, line)
        {
            From = from, Was = p.Was.TeeSetLength(most) / Yard, Now = p.Is.TeeSetLength(most) / Yard, Size = far / Yard / 10, TurnDegrees = turn, LongerYards = longer,
        });
    }

    // ───────────────────────────── greens ─────────────────────────────

    static void Greens(HolePair p, List<Change> found, List<string> notes)
    {
        GreenOutline a = p.OldGreen, b = p.NowGreen;
        if (a.Estimated != b.Estimated)
        {
            notes.Add($"The green on hole {p.Number} is drawn only in the {(a.Estimated ? "later" : "earlier")} save, so its place and size aren't compared.");
            return;
        }
        Vec2 from = a.Estimated ? p.Was.GreenAnchor : Centre(a.Points), to = b.Estimated ? p.Is.GreenAnchor : Centre(b.Points);
        double moved = Vec2.Distance(from, to) / Yard;
        string went = $"moved {moved:0} yds {Heading(to - from, GreenOutline.Approach(p.Was))}";
        if (a.Estimated)
        {
            if (moved >= LeastMoveYards) found.Add(new(p.Number, ChangeKind.GreenMoved, Zone.Green, to, $"The green site {went}.") { From = from, Size = moved / 5, Caution = "The green isn't drawn yet, so this is the hole's end point." });
            return;
        }
        double was = Geometry.Area(a.Points) * SquareFeet, now = Geometry.Area(b.Points) * SquareFeet, percent = (now - was) / was * 100;
        string size = $"{Math.Abs(percent):0}% {(now > was ? "larger" : "smaller")}: {Round(now):N0} sq ft, was {Round(was):N0}";
        bool resized = Math.Abs(percent) >= LeastGreenPercent;
        if (moved >= LeastMoveYards)
            found.Add(new(p.Number, ChangeKind.GreenMoved, Zone.Green, to, $"The green {went}{(resized ? $" and is {size}" : "")}.") { From = from, Was = was, Now = now, Size = Math.Max(moved / 5, Math.Abs(percent) / 15) });
        else if (resized)
            found.Add(new(p.Number, ChangeKind.GreenResized, Zone.Green, to, $"The green is {size}.") { From = from, Was = was, Now = now, Size = Math.Abs(percent) / 15 });
        else if (Unshared(a.Points, b.Points) is >= 15 and var share)
            found.Add(new(p.Number, ChangeKind.GreenReshaped, Zone.Green, to, $"The green has a new outline at about the same size: {share:0}% of it is ground that wasn't green before.") { From = from, Was = was, Now = now, Size = share / 20 });
    }

    /// <summary>How much of the later outline lies outside the earlier one, in percent.</summary>
    static double Unshared(IReadOnlyList<Vec2> was, IReadOnlyList<Vec2> now)
    {
        int all = 0, fresh = 0;
        for (double x = now.Min(q => q.X); x <= now.Max(q => q.X); x += 0.5)
            for (double z = now.Min(q => q.Z); z <= now.Max(q => q.Z); z += 0.5)
                if (new Vec2(x, z) is var q && Geometry.Contains(now, q)) { all++; if (!Geometry.Contains(was, q)) fresh++; }
        return all == 0 ? 0 : 100.0 * fresh / all;
    }

    // ───────────────────────────── bunkers ─────────────────────────────

    static void Bunkers(CourseModel before, CourseModel after, CourseLayers old, CourseLayers now, List<HolePair> pairs, ReadinessLimits limits, List<Change> found, List<string> notes)
    {
        var (touched, painted) = ChangedSand(before, after);
        if (touched.Count == 0) return;
        int away = 0;
        bool Touched(Sand s) => touched.Any(q => Geometry.Contains(s.Outline, q) || Geometry.DistanceToEdge(s.Outline, q) < 2);
        // Only sand whose own pieces differ: a fairway edit next to a bunker can trim the merged outline without the bunker changing.
        List<Sand> was = Merged(old).Where(Touched).ToList(), is_ = Merged(now).Where(Touched).ToList();

        var gone = new List<Sand>(); var fresh = new List<Sand>(is_); var moves = new List<(Sand Was, Sand Is)>();
        foreach (var group in Overlapping(was, is_))
        {
            foreach (var s in group.Is) fresh.Remove(s);
            if (group.Is.Count == 0) { gone.AddRange(group.Was); continue; }
            Sand a = Together(group.Was), b = Together(group.Is);
            bool alike = b.Area / a.Area is > 0.6 and < 1.6;
            if (alike && group.Was.Count == 1 && group.Is.Count == 1 && Vec2.Distance(a.Centre, b.Centre) >= LeastBunkerMoveYards * Yard) moves.Add((a, b));
            else if (Math.Abs(b.Area - a.Area) >= Math.Max(20 * SquareYard, 0.2 * a.Area)) Resized(a, b);
        }
        // What went and what came, nearest first, when much the same size and on the same hole.
        foreach (var (a, b) in gone.SelectMany(a => fresh.Select(b => (A: a, B: b)))
                     .Where(x => x.B.Area / x.A.Area is > 0.5 and < 2 && Vec2.Distance(x.A.Centre, x.B.Centre) <= FurthestBunkerMoveYards * Yard && Nearest(x.A)?.Number == Nearest(x.B)?.Number)
                     .OrderBy(x => Vec2.Distance(x.A.Centre, x.B.Centre)).ToList())
            if (gone.Contains(a) && fresh.Contains(b)) { gone.Remove(a); fresh.Remove(b); moves.Add((a, b)); }

        foreach (var (a, b) in moves)
        {
            if (Nearest(b) is not { } p) { away++; continue; }
            double far = Vec2.Distance(a.Centre, b.Centre) / Yard;
            Add(p, ChangeKind.BunkerMoved, b, a, $"A bunker {Where(p, a.Centre)}, moved {far:0} yds {Heading(b.Centre - a.Centre, Facing(p, a.Centre))}. It is now {Where(p, b.Centre)}.",
                far / 10, "Matched by size and place, so it could be one bunker taken out and another put in.");
        }
        foreach (var s in fresh) { if (Nearest(s) is { } p) Add(p, ChangeKind.BunkerAdded, s, null, $"A new bunker {Where(p, s.Centre)}, {Yards(s.Area)}.", 1 + s.Area / SquareYard / 200); else away++; }
        foreach (var s in gone)
        {
            if (Nearest(s) is not { } p) { away++; continue; }
            bool wet = now.WaterWalls.Any(w => Geometry.Contains(w, s.Centre));
            Add(p, ChangeKind.BunkerRemoved, s, null, wet ? $"The bunker {Where(p, s.Centre)} now holds water, {Yards(s.Area)}." : $"The bunker {Where(p, s.Centre)}, is gone, {Yards(s.Area)}.", 1 + s.Area / SquareYard / 200);
        }
        if (away > 0) notes.Add($"{Count(away, "bunker change")} away from the holes, left out.");

        void Resized(Sand a, Sand b)
        {
            if (Nearest(b) is not { } p) { away++; return; }
            Add(p, ChangeKind.BunkerResized, b, a, $"The bunker {Where(p, b.Centre)} is {(b.Area > a.Area ? "larger" : "smaller")}: {Yards(b.Area)}, was {Yards(a.Area)}.", Math.Abs(b.Area - a.Area) / SquareYard / 100);
        }
        void Add(HolePair p, ChangeKind kind, Sand at, Sand? from, string line, double size, string caution = "")
        {
            var zone = Zones(p, at.Outline, limits);
            if (zone == Zone.Elsewhere && from is not null) zone = Zones(p, from.Outline, limits);
            if (painted.Any(q => Geometry.Contains(at.Outline, q) || Geometry.DistanceToEdge(at.Outline, q) < 2))
                caution = (caution + " This sand is painted, so its outline is my grouping of the brush marks.").Trim();
            found.Add(new(p.Number, kind, zone, at.Centre, line) { From = from?.Centre, Was = from is null ? 0 : from.Area / SquareYard, Now = kind == ChangeKind.BunkerRemoved ? 0 : at.Area / SquareYard, Size = size, Caution = caution });
        }
        HolePair? Nearest(Sand s) => pairs.Select(p => (p, d: Math.Min(Apart(p.Now.Route, s.Centre), Apart(p.Old.Route, s.Centre)))).Where(x => x.d <= BunkerReachYards * Yard).OrderBy(x => x.d).Select(x => x.p).FirstOrDefault();
    }

    /// <summary>Points on every piece of sand that is in only one save, and which of them are brush marks.</summary>
    static (List<Vec2> Touched, List<Vec2> Painted) ChangedSand(CourseModel before, CourseModel after)
    {
        static IEnumerable<(string Key, List<Vec2> Points, bool Painted)> Pieces(CourseModel c)
        {
            foreach (var s in c.SurfaceSplines.Where(s => s.Surface == Surfaces.Bunker && s.Points.Count > 1))
            {
                var line = Geometry.SampleSpline(s, 6);
                yield return ($"{s.Closed} {s.Outline} {s.Width:0.0} {string.Join(' ', line.Select(p => $"{p.X:0.0},{p.Z:0.0}"))}", line, false);
            }
            foreach (var b in c.SurfaceBrushes.Where(b => b.Category == Surfaces.Bunker && b.Scale > 0 && b.Value >= 0.3))
                yield return ($"{b.Position.X:0.0},{b.Position.Z:0.0} {b.Scale:0.0}", [b.Position], true);
            foreach (var (centre, radius) in ObjectInventory.PotBunkers(c)) yield return ($"pot {centre.X:0.0},{centre.Z:0.0} {radius:0.0}", [centre], false);
        }
        var a = Pieces(before).ToList(); var b = Pieces(after).ToList();
        HashSet<string> inA = a.Select(x => x.Key).ToHashSet(), inB = b.Select(x => x.Key).ToHashSet();
        var changed = a.Where(x => !inB.Contains(x.Key)).Concat(b.Where(x => !inA.Contains(x.Key))).ToList();
        return (changed.SelectMany(x => x.Points).ToList(), changed.Where(x => x.Painted).SelectMany(x => x.Points).ToList());
    }

    static List<Sand> Merged(CourseLayers layers) => layers.MergedBunkers(SandMergeMetres).Where(o => o.Count > 2)
        .Select(o => new Sand(o, Math.Abs(Geometry.Area(o)), Centre(o))).Where(s => s.Area >= 4).ToList();

    static Sand Together(List<Sand> s)
    {
        double area = s.Sum(x => x.Area);
        return new(s.MaxBy(x => x.Area)!.Outline, area, new(s.Sum(x => x.Centre.X * x.Area) / area, s.Sum(x => x.Centre.Z * x.Area) / area));
    }

    /// <summary>Bunkers of the two saves that lie on each other, as groups: two can have been joined, or one split.</summary>
    static IEnumerable<(List<Sand> Was, List<Sand> Is)> Overlapping(List<Sand> was, List<Sand> now)
    {
        var left = new List<Sand>(was);
        while (left.Count > 0)
        {
            var a = new List<Sand> { left[0] }; var b = new List<Sand>(); left.RemoveAt(0);
            for (bool grew = true; grew;)
            {
                grew = false;
                foreach (var s in now.Where(s => !b.Contains(s) && a.Any(q => Geometry.Overlaps(q.Outline, s.Outline))).ToList()) { b.Add(s); grew = true; }
                foreach (var s in left.Where(s => b.Any(q => Geometry.Overlaps(q.Outline, s.Outline))).ToList()) { a.Add(s); left.Remove(s); grew = true; }
            }
            yield return (a, b);
        }
    }

    // ───────────────────────────── fairways ─────────────────────────────

    static void Fairways(CourseModel before, CourseModel after, List<HolePair> pairs, ReadinessLimits limits, List<Change> found, List<string> notes)
    {
        FairwayArea a = FairwayArea.From(before), b = FairwayArea.From(after);
        const double step = 5;
        foreach (var p in pairs.Where(p => p.Is.Par >= 4))
        {
            var line = p.Now.Route;
            double end = Length(line) / Yard - 40;
            var at = new List<(double Yards, Vec2 Point, double Was, double Is)>();
            for (double yd = 60; yd <= end; yd += step)
            {
                if (FairwayArea.Station(line, yd * Yard) is not { } st) continue;
                // One spot on the ground, measured in both saves, whatever the tee did.
                var across = new Vec2(-st.Direction.Z, st.Direction.X);
                double Width(FairwayArea f) => f.RunAcross(st.Point, across) is { } r && r.Gap <= FairwayNearLineYards * Yard ? (r.Hi - r.Lo) / Yard : 0;
                at.Add((yd, st.Point, Width(a), Width(b)));
            }
            bool InLanding(double yd) => yd >= limits.DesignDriveMinYards && yd <= limits.DesignDriveMaxYards;
            var best = Stretches(at).Select(run =>
            {
                var landing = run.Where(x => InLanding(x.Yards)).ToList();
                var most = (landing.Count > 0 ? landing : run).MaxBy(x => Math.Abs(x.Is - x.Was));
                return (Run: run, Most: most, Landing: landing.Count > 0);
            }).OrderByDescending(x => x.Landing).ThenByDescending(x => Math.Abs(x.Most.Is - x.Most.Was)).FirstOrDefault();
            if (best.Run is null) continue;
            var m = best.Most; double change = m.Is - m.Was;
            string text = m.Was <= 0 ? $"There is fairway {m.Yards:0} yds from the back tee where there was none, {m.Is:0} yds wide."
                : m.Is <= 0 ? $"The fairway {m.Yards:0} yds from the back tee is gone. It was {m.Was:0} yds wide."
                : $"The fairway {m.Yards:0} yds from the back tee is {m.Is:0} yds wide, was {m.Was:0}.";
            found.Add(new(p.Number, change > 0 ? ChangeKind.FairwayWider : ChangeKind.FairwayNarrower, best.Landing ? Zone.Landing : Zone.Elsewhere, m.Point,
                text + $" It {(change > 0 ? "widens" : "narrows")} from {best.Run[0].Yards:0} to {best.Run[^1].Yards:0} yds out.") { Was = m.Was, Now = m.Is, Size = Math.Abs(change) / 8 });
        }

        static HashSet<string> Loose(CourseModel c, List<HolePair> pairs, out Dictionary<string, Vec2> where)
        {
            where = [];
            foreach (var x in c.SurfaceBrushes.Where(x => x.Category == Surfaces.Fairway)) where[$"{x.Position.X:0.0},{x.Position.Z:0.0} {x.Scale:0.0}"] = x.Position;
            foreach (var s in c.SurfaceSplines.Where(s => s.Surface == Surfaces.Fairway && !s.Closed && s.Points.Count > 0)) where["line " + string.Join(' ', s.Points.Select(q => $"{q.Anchor.X:0.0},{q.Anchor.Z:0.0}"))] = s.Points[s.Points.Count / 2].Anchor;
            return [.. where.Keys];
        }
        HashSet<string> x = Loose(before, pairs, out var wa), y = Loose(after, pairs, out var wb);
        var spots = x.Except(y).Select(k => wa[k]).Concat(y.Except(x).Select(k => wb[k])).ToList();
        var holes = spots.Select(q => pairs.MinBy(p => Apart(p.Now.Route, q))?.Number ?? 0).Where(n => n > 0).Distinct().Order().ToList();
        if (holes.Count > 0) notes.Add($"Painted fairway, or fairway drawn as an open line, changed on {Holes(holes)}. Widths count only closed fairway outlines, so that isn't measured.");
    }

    /// <summary>Runs of at least 20 yds along the line where the width changed the same way.</summary>
    static IEnumerable<List<(double Yards, Vec2 Point, double Was, double Is)>> Stretches(List<(double Yards, Vec2 Point, double Was, double Is)> at)
    {
        var run = new List<(double, Vec2, double, double)>(); int way = 0;
        foreach (var s in at)
        {
            int w = Math.Abs(s.Is - s.Was) < LeastWidthYards ? 0 : Math.Sign(s.Is - s.Was);
            if (w != way) { if (way != 0 && run.Count >= 5) yield return run; run = []; way = w; }
            run.Add(s);
        }
        if (way != 0 && run.Count >= 5) yield return run;
    }

    // ───────────────────────────── ground ─────────────────────────────

    static void Ground(CourseModel before, CourseModel after, List<HolePair> pairs, ReadinessLimits limits, List<Change> found)
    {
        if (pairs.Count == 0 || before.HeightStamps.SequenceEqual(after.HeightStamps)) return;
        var c = SaveComparison.Of(before, after);
        var f = c.After.Field;
        double cell = f.Cell * f.Cell / SquareYard;
        foreach (var p in pairs)
        {
            var green = p.NowGreen.Points; var mid = Centre(green); double wide = green.Max(q => Vec2.Distance(q, mid)) + GreenReachYards * Yard;
            bool AtGreen(Vec2 q) => Vec2.Distance(q, mid) <= wide && (Geometry.Contains(green, q) || Geometry.DistanceToEdge(green, q) <= GreenReachYards * Yard);
            Measure(p, Zone.Green, "round the green", AtGreen);
            if (p.Is.Par >= 4 && Length(p.Now.Route) / Yard - 40 >= limits.DesignDriveMinYards)
                Measure(p, Zone.Landing, $"in the landing area ({limits.DesignDriveMinYards:0} to {limits.DesignDriveMaxYards:0} yds)", q =>
                    Vec2.Distance(q, p.Tee) / Yard is var d && d >= limits.DesignDriveMinYards && d <= limits.DesignDriveMaxYards && Apart(p.Now.Route, q) <= LandingReachYards * Yard && !AtGreen(q));
        }

        void Measure(HolePair p, Zone zone, string where, Func<Vec2, bool> inside)
        {
            double up = 0, down = 0, area = 0; Vec2 upAt = default, downAt = default;
            for (int iz = 0; iz < f.Height; iz++)
                for (int ix = 0; ix < f.Width; ix++)
                {
                    double d = c.ChangeFeet[iz * f.Width + ix];
                    if (Math.Abs(d) < SaveComparison.LeastFeet) continue;
                    var q = f.CellCentre(ix, iz);
                    if (!inside(q)) continue;
                    area += cell;
                    if (d > up) { up = d; upAt = q; }
                    if (-d > down) { down = -d; downAt = q; }
                }
            if (area < LeastGroundSquareYards) return;
            string what = down < SaveComparison.LeastFeet ? $"raised by up to {up:0.0} ft" : up < SaveComparison.LeastFeet ? $"lowered by up to {down:0.0} ft" : $"raised by up to {up:0.0} ft and lowered by up to {down:0.0} ft";
            found.Add(new(p.Number, ChangeKind.Ground, zone, up >= down ? upAt : downAt, $"The ground {where} was {what}, over {SaveComparison.Round(area):N0} sq yds.")
            { RaisedFeet = up, LoweredFeet = down, Now = up >= down ? up : -down, Size = Math.Max(up, down) / 2, Caution = "Heights are Studio's model of the ground, not readings from the game." });
        }
    }

    // ───────────────────────────── where and which way ─────────────────────────────

    static Zone Zones(HolePair p, IReadOnlyList<Vec2> outline, ReadinessLimits limits)
    {
        if (outline.Any(q => Geometry.Contains(p.NowGreen.Points, q) || Geometry.DistanceToEdge(p.NowGreen.Points, q) <= GreenReachYards * Yard)) return Zone.Green;
        if (p.Is.Par >= 4 && outline.Any(q => Vec2.Distance(q, p.Tee) / Yard is var d && d >= limits.DesignDriveMinYards && d <= limits.DesignDriveMaxYards) && Apart(p.Now.Route, Centre(outline)) <= (LandingReachYards + 10) * Yard) return Zone.Landing;
        return Zone.Elsewhere;
    }

    static string Where(HolePair p, Vec2 at)
    {
        var green = p.NowGreen.Points;
        if (Geometry.Contains(green, at) || Geometry.DistanceToEdge(green, at) <= GreenReachYards * 1.5 * Yard)
        {
            var approach = GreenOutline.Approach(p.Is); var by = at - Centre(green);
            double on = by.X * approach.X + by.Z * approach.Z, right = by.X * approach.Z - by.Z * approach.X;
            return Math.Abs(on) > 2 * Math.Abs(right) ? on > 0 ? "behind the green" : "short of the green"
                : Math.Abs(right) > 2 * Math.Abs(on) ? $"{(right > 0 ? "right" : "left")} of the green"
                : $"{(on > 0 ? "long" : "short")} {(right > 0 ? "right" : "left")} of the green";
        }
        double off = Apart(p.Now.Route, at) / Yard;
        var facing = Facing(p, at); var near = Closest(p.Now.Route, at); var side = at - near;
        string across = off < 3 ? "on the line" : $"{off:0} yds {(side.X * facing.Z - side.Z * facing.X > 0 ? "right" : "left")} of the line";
        return $"{Vec2.Distance(p.Tee, at) / Yard:0} yds from the back tee, {across}";
    }

    /// <summary>The way the line of play runs beside a point.</summary>
    static Vec2 Facing(HolePair p, Vec2 at)
    {
        var line = p.Now.Route; int best = 1; double d = double.MaxValue;
        for (int i = 1; i < line.Count; i++) if (Apart([line[i - 1], line[i]], at) is var e && e < d) { d = e; best = i; }
        return (line[best] - line[best - 1]).Normalized();
    }

    /// <summary>"toward the green", "back and left"... for a move, seen along <paramref name="facing"/>.</summary>
    static string Heading(Vec2 by, Vec2 facing, string onward = "toward the green", string backward = "back toward the tee")
    {
        double on = by.X * facing.X + by.Z * facing.Z, right = by.X * facing.Z - by.Z * facing.X;
        string along = on > 0 ? onward : backward, across = right > 0 ? "right" : "left";
        return Math.Abs(on) > 2.5 * Math.Abs(right) ? along : Math.Abs(right) > 2.5 * Math.Abs(on) ? across : $"{across} and {along}";
    }

    static Vec2 Closest(IReadOnlyList<Vec2> line, Vec2 p)
    {
        Vec2 best = line[0];
        for (int i = 1; i < line.Count; i++)
        {
            Vec2 a = line[i - 1], ab = line[i] - a, ap = p - a; double len2 = ab.X * ab.X + ab.Z * ab.Z;
            var q = a + ab * (len2 < 1e-12 ? 0 : Math.Clamp((ap.X * ab.X + ap.Z * ab.Z) / len2, 0, 1));
            if (Vec2.Distance(q, p) < Vec2.Distance(best, p)) best = q;
        }
        return best;
    }
    internal static double Apart(IReadOnlyList<Vec2> line, Vec2 p) => Vec2.Distance(Closest(line, p), p);
    static double Length(IReadOnlyList<Vec2> line) => line.Zip(line.Skip(1), Vec2.Distance).Sum();
    static double Degrees(Vec2 a, Vec2 b) => Math.Abs(Math.Atan2(a.X * b.Z - a.Z * b.X, a.X * b.X + a.Z * b.Z)) * 180 / Math.PI;
    static double Round(double v) => Math.Round(v / 50) * 50;
    static string Yards(double squareMetres) => $"{SaveComparison.Round(squareMetres / SquareYard):N0} sq yds";
    static string Count(int n, string what) => $"{n} {what}{(n == 1 ? "" : "s")}";
    internal static string Holes(IReadOnlyList<int> n) => n.Count == 1 ? $"hole {n[0]}" : $"holes {string.Join(", ", n.SkipLast(1))} and {n[^1]}";

    /// <summary>Centre of an outline's area.</summary>
    internal static Vec2 Centre(IReadOnlyList<Vec2> o)
    {
        double a = 0, x = 0, z = 0; var c = o[0];   // about the first point, so large coordinates keep their digits
        for (int i = 0, j = o.Count - 1; i < o.Count; j = i++)
        {
            Vec2 p = o[j] - c, q = o[i] - c; double k = p.X * q.Z - q.X * p.Z;
            a += k; x += (p.X + q.X) * k; z += (p.Z + q.Z) * k;
        }
        return Math.Abs(a) < 1e-9 ? new(o.Average(q => q.X), o.Average(q => q.Z)) : c + new Vec2(x / (3 * a), z / (3 * a));
    }
}
