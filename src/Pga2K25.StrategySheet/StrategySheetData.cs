using System.Globalization;
using System.Text.Json.Nodes;
using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;

namespace Pga2K25.StrategySheet;

/// <summary>One aim of a player's aim-cost arc: the cheapest club at that aim, its cost against the player's best (averaged over the pins) and its band.</summary>
/// <param name="At">Where that aim's drives finish (the middle of the cluster), in the player's own frame.</param>
public sealed record SheetAim(string Club, double Aim, double Cost, double Ci95, LineBand Band, FramePoint At);

/// <summary>
/// One player on the sheet (D10): Power Drive from the back tee, Normal one tee forward. The best line is the tee
/// candidate with the lowest through-the-hole E averaged over every pin (each pin equally likely), from the same drives.
/// </summary>
public sealed class SheetPlayer
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required int TeeIndex { get; init; }
    public required string TeeName { get; init; }
    public required StrategyHole Hole { get; init; }
    public required StrategyCondition Condition { get; init; }
    /// <summary>One cell per pin, in pin order.</summary>
    public required IReadOnlyList<StrategyCell> Cells { get; init; }
    public required LineCandidate Best { get; init; }
    public required string BestText { get; init; }
    /// <summary>
    /// The play with the lowest average outright, when <see cref="Best"/> was chosen over it: same club, the same score to
    /// within <see cref="StrategySheetBuilder.SameScore"/>, and clearly fewer balls in the sand, water or scrub. Else null.
    /// </summary>
    public LineCandidate? Riskier { get; init; }
    /// <summary>The middle of the best line's finishes, in this player's frame (the stick's end and the approach legs' start).</summary>
    public required FramePoint Landing { get; init; }
    public required LandingZoneShape? Zone { get; init; }
    public required IReadOnlyList<SheetAim> Arc { get; init; }
    /// <summary>Par 5: the go or lay-up mark at the second-shot spot ("Go", "Lay up", "Go: pins 1·3").</summary>
    public string? GoMark { get; init; }

    public HoleModel Model => Hole.Model;
    public Vec2 World(FramePoint p) => Model.Frame.ToWorld(p);
    public double LandingYards => Landing.Length;
    public StrategyCell Cell(int pin) => Cells.First(c => c.Pin == pin);
}

/// <summary>Fairway spots that approach one or more pins better than the rest of their 10-yd band (6c), in Power's frame.</summary>
public sealed record SideZone(IReadOnlyList<int> Pins, IReadOnlyList<FramePoint> Spots, double Spacing, double Gain, string Where, double FromYards, double ToYards)
{
    public FramePoint Centroid => new(Spots.Average(s => s.Lat), Spots.Average(s => s.Along));
    public string Label => $"Pin{(Pins.Count == 1 ? "" : "s")} {StrategySheetBuilder.PinList(Pins)} side";
    public bool Contains(FramePoint p) => Spots.Any(s => Math.Abs(s.Lat - p.Lat) <= Spacing * 0.75 && Math.Abs(s.Along - p.Along) <= Spacing * 0.75);
}

/// <summary>One direction into a pin on its card: degrees right (+) or left (−) of the line of play, its cost against the ideal.</summary>
/// <param name="Toward">A unit direction from the pin back toward where the shot comes from, in Power's frame.</param>
public sealed record SheetSpoke(double Degrees, FramePoint Toward, double Expected, double Cost, bool Ideal, string Label);

/// <summary>One pin's card (section 7).</summary>
public sealed class SheetPin
{
    public required int Number { get; init; }
    public required string Name { get; init; }
    public required FramePoint Frame { get; init; }
    public required Vec2 World { get; init; }
    public required string Types { get; init; }
    public string? NormalTypes { get; init; }
    public required IReadOnlyList<SheetSpoke> Spokes { get; init; }
    public required double Spread { get; init; }
    public required bool AngleMatters { get; init; }
    public double? WrongSideCost { get; init; }
    public required string Direction { get; init; }
    public required string WrongSide { get; init; }
    public required string PowerLine { get; init; }
    /// <summary>Position only (Alex, 9 Dec 2026): how much worse Normal's landing approaches this pin than Power's, on the same heat map, distance taken out.</summary>
    public double? NormalPenalty { get; init; }
    public required string Players { get; init; }
}

/// <summary>
/// One pin's best angle in, as its card draws it: a spoke per direction tried (or per tee on a par 3) with its cost
/// against the best, how much the angle is worth, and the card's two sentences. Shared by the strategy sheet and the
/// simulator's Approach map columns, so both say the same thing about a pin.
/// </summary>
public sealed record PinAngles(IReadOnlyList<SheetSpoke> Spokes, double Spread, bool Matters, string Direction, string WrongSide, double? WrongSideCost)
{
    static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

    /// <summary>Par 4s and 5s: the directions in from a fixed distance, each against the best.</summary>
    public static PinAngles FromApproach(PinInfo info, IReadOnlyList<AngleOption> angles)
    {
        double bestE = angles.Min(a => a.Expected);
        var spokes = angles.Select(a =>
        {
            var d = a.From - info.Frame; d = d * (1 / Math.Max(d.Length, 1e-9));
            double cost = a.Expected - bestE;
            return new SheetSpoke(a.Degrees, d, a.Expected, cost, cost < 1e-9, cost < 1e-9 ? "best" : "+" + cost.ToString("0.00", Inv));
        }).ToList();
        double spread = spokes.Max(s => s.Expected) - spokes.Min(s => s.Expected);
        bool matters = spread > 0.06;
        var ideal = spokes.First(s => s.Ideal);
        string direction = !matters ? "Angle hardly matters (≤ 0.06)."
            : Math.Abs(ideal.Degrees) < 1 ? "Best straight in, along the line of play."
            : $"Best from {Math.Abs(ideal.Degrees):0}° {(ideal.Degrees > 0 ? "right" : "left")} of the line of play.";
        // The wrong side: the side away from the ideal (the dearer side when the ideal is straight in).
        int sign = Math.Abs(ideal.Degrees) >= 1 ? -Math.Sign(ideal.Degrees)
            : spokes.Where(s => s.Degrees > 0).Select(s => s.Cost).DefaultIfEmpty(0).Max() >= spokes.Where(s => s.Degrees < 0).Select(s => s.Cost).DefaultIfEmpty(0).Max() ? 1 : -1;
        var side = spokes.Where(s => Math.Sign(s.Degrees) == sign).ToList();
        string wrong = ""; double? wrongCost = null;
        if (matters && side.Count > 0)
        {
            var worst = side.MaxBy(s => s.Cost)!;
            wrongCost = worst.Cost;
            wrong = $"From the {(sign > 0 ? "right" : "left")}: up to +{worst.Cost.ToString("0.00", Inv)}.";
        }
        return new PinAngles(spokes, spread, matters, direction, wrong, wrongCost);
    }

    /// <summary>Par 3s: the tee shot from each tee instead (as in Tee shots), each against the best tee.</summary>
    public static PinAngles FromTees(PinInfo info, IReadOnlyList<TeeShotOption> shots)
    {
        double bestE = shots.Min(x => x.Best.Expected);
        var spokes = shots.Select(t =>
        {
            var d = t.From - info.Frame; d = d * (1 / Math.Max(d.Length, 1e-9));
            double cost = t.Best.Expected - bestE;
            return new SheetSpoke(0, d, t.Best.Expected, cost, cost < 1e-9, cost < 1e-9 ? t.Tee.Name : $"{t.Tee.Name} +{cost.ToString("0.00", Inv)}");
        }).ToList();
        double spread = spokes.Max(s => s.Expected) - spokes.Min(s => s.Expected);
        bool matters = spread > 0.06;
        var ideal = spokes.First(s => s.Ideal);
        string direction = matters ? $"Best from the {ideal.Label} tee." : "Angle hardly matters (≤ 0.06).";
        var worstT = spokes.MaxBy(s => s.Cost)!;
        string wrong = matters ? $"From the {worstT.Label.Split(' ')[0]} tee: +{worstT.Cost.ToString("0.00", Inv)}." : "";
        return new PinAngles(spokes, spread, matters, direction, wrong, matters ? worstT.Cost : null);
    }

    /// <summary>A card for this pin with no players' line: what the Approach map columns draw.</summary>
    public SheetPin Card(PinInfo info, string types = "") => new()
    {
        Number = info.Number, Name = StrategySheetBuilder.PinName(info), Frame = info.Frame, World = info.World, Types = types,
        Spokes = Spokes, Spread = Spread, AngleMatters = Matters, WrongSideCost = WrongSideCost, Direction = Direction, WrongSide = WrongSide,
        PowerLine = "", Players = "",
    };
}

public enum DecisionKind { Carry, CantCarry, SideZone, GreenGuard }

/// <summary>A numbered decision highlight (6d, D13): its kind, the strokes at stake, the callout text and where its disc goes.</summary>
/// <param name="Callout">The number the decision turns on, printed by its disc (a carry's far edge, yds from that player's tee).</param>
/// <param name="Player">The player it is about (<see cref="SheetPlayer.Id"/>), or null when it is about the hole for both.</param>
public sealed record SheetDecision(DecisionKind Kind, double Stake, string Text, Vec2 Anchor, string? Callout = null, string? Player = null);

/// <summary>Everything the strategy sheet prints, built once (section 8). The renderer only reads it.</summary>
public sealed class StrategySheetData
{
    public required string CourseName { get; init; }
    public required int Hole { get; init; }
    public required int Par { get; init; }
    public required int Yards { get; init; }
    public required string WindLabel { get; init; }
    public required bool Calm { get; init; }
    public required IReadOnlyList<SheetPlayer> Players { get; init; }
    public required IReadOnlyList<SheetPin> Pins { get; init; }
    public required IReadOnlyList<SideZone> SideZones { get; init; }
    public required IReadOnlyList<SheetDecision> Decisions { get; init; }
    /// <summary>"No decision worth more than 0.10 off the tee" (at the default threshold) when nothing clears <c>sheet.decisionMin</c>; otherwise null.</summary>
    public string? NoDecision { get; init; }
    public string? WindShift { get; init; }
    public required IReadOnlyList<string> Warnings { get; init; }
    public required string PlayersLine { get; init; }
    public required int Seed { get; init; }
    public required SheetSettings Settings { get; init; }

    public SheetPlayer Power => Players[0];
    public SheetPlayer Normal => Players[1];

    /// <summary>The numbers the sheet prints, field by field: the test that every printed figure has a source reads this.</summary>
    public JsonObject ToJson()
    {
        static double R(double v) => Math.Round(v, 4);
        var players = new JsonArray();
        foreach (var p in Players)
            players.Add(new JsonObject
            {
                ["id"] = p.Id, ["tee"] = p.TeeName, ["best"] = p.BestText, ["bestClub"] = p.Best.Club, ["bestAim"] = R(p.Best.Offset.Lat),
                ["landingYards"] = R(p.LandingYards), ["zoneEllipse"] = p.Zone?.Ellipse, ["goMark"] = p.GoMark,
                ["arc"] = new JsonArray(p.Arc.Select(a => (JsonNode)new JsonObject { ["aim"] = R(a.Aim), ["club"] = a.Club, ["cost"] = R(a.Cost), ["band"] = LineBands.Name(a.Band) }).ToArray()),
            });
        return new JsonObject
        {
            ["course"] = CourseName, ["hole"] = Hole, ["par"] = Par, ["yards"] = Yards, ["wind"] = WindLabel, ["seed"] = Seed, ["players"] = players,
            ["playersLine"] = PlayersLine,
            ["pins"] = new JsonArray(Pins.Select(p => (JsonNode)new JsonObject
            {
                ["pin"] = p.Number, ["name"] = p.Name, ["types"] = p.Types, ["normalTypes"] = p.NormalTypes, ["spread"] = R(p.Spread), ["angleMatters"] = p.AngleMatters,
                ["wrongSideCost"] = p.WrongSideCost is { } w ? R(w) : null, ["direction"] = p.Direction, ["wrongSide"] = p.WrongSide,
                ["powerLine"] = p.PowerLine, ["normalPenalty"] = p.NormalPenalty is { } n ? R(n) : null, ["players"] = p.Players,
                ["spokes"] = new JsonArray(p.Spokes.Select(s => (JsonNode)new JsonObject { ["degrees"] = s.Degrees, ["expected"] = R(s.Expected), ["cost"] = R(s.Cost), ["ideal"] = s.Ideal, ["label"] = s.Label }).ToArray()),
            }).ToArray()),
            ["sideZones"] = new JsonArray(SideZones.Select(z => (JsonNode)new JsonObject { ["pins"] = new JsonArray(z.Pins.Select(x => (JsonNode)x).ToArray()), ["gain"] = R(z.Gain), ["where"] = z.Where, ["label"] = z.Label }).ToArray()),
            ["decisions"] = new JsonArray(Decisions.Select(d => (JsonNode)new JsonObject { ["kind"] = d.Kind.ToString(), ["stake"] = R(d.Stake), ["text"] = d.Text }).ToArray()),
            ["noDecision"] = NoDecision, ["windShift"] = WindShift,
            ["warnings"] = new JsonArray(Warnings.Select(w => (JsonNode)w).ToArray()),
        };
    }
}

/// <summary>What the sheet is built from. <see cref="HoleAt"/> gives the hole set up at a tee index (as the Strategy tab builds it).</summary>
public sealed record StrategySheetInput
{
    public required string CourseName { get; init; }
    public required int HoleNumber { get; init; }
    public required IReadOnlyList<string> TeeNames { get; init; }
    public required Func<int, StrategyHole> HoleAt { get; init; }
    public required AssumptionSheet Sheet { get; init; }
    public required RunSettings Settings { get; init; }
    public StrategyCache? Cache { get; init; }
    public string SaveHash { get; init; } = "";
    /// <summary>Calm (the default sheet, D11) or the wind version's wind.</summary>
    public WindSetting Wind { get; init; } = WindSetting.Calm;
    /// <summary>The course's wind rose, for the calm sheet's wind-shift note; null leaves it off.</summary>
    public WindRose? Rose { get; init; }
    /// <summary>The warnings the results carry (physics, contours, terrain, setup), printed in the header.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
    /// <summary>How many decisions the sheet keeps, dearest first: four fit the map (tests lift it to see the rest).</summary>
    public int MaxDecisions { get; init; } = 4;
    /// <summary>Approach angles out to ±45° (or ±75° when the cards have room).</summary>
    public double? MaxAngle { get; init; }
}

/// <summary>Builds <see cref="StrategySheetData"/> from the Strategy sweep, the heat maps and the angle runs.</summary>
public static class StrategySheetBuilder
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string PinList(IEnumerable<int> pins) => string.Join("·", pins.OrderBy(p => p));

    public static string AimText(double lat) => Math.Abs(lat) < 0.5 ? "at the aim marker" : $"{Math.Abs(lat):0} {(lat < 0 ? "left" : "right")}";

    public static StrategySheetData Build(StrategySheetInput i, IProgress<string>? progress = null, CancellationToken cancel = default)
    {
        int nTees = Math.Max(1, i.TeeNames.Count);
        string T(int k) => k < i.TeeNames.Count ? i.TeeNames[k] : "Tee";
        int powerTee = StrategyTees.TeeIndex(nTees, "power"), normalTee = StrategyTees.TeeIndex(nTees, "normal");
        var powerHole = i.HoleAt(powerTee);
        var m = powerHole.Model;
        if (m.Pins.Count > 4)
            throw new InvalidOperationException($"Hole {m.Number} has {m.Pins.Count} pins. The sheet has room for four cards; the course format allows 1–4, so this file needs checking.");
        var pins = m.Pins.Select(p => p.Number).ToList();
        string windText = i.Wind.IsCalm ? "calm" : i.Wind.Label;
        var conds = new[]
        {
            new StrategyCondition("sheet-power", $"Power · {T(powerTee)} · {windText}", "power", powerTee, i.Wind),
            new StrategyCondition("sheet-normal", $"Normal · {T(normalTee)} · {windText}", "normal", normalTee, i.Wind),
        };
        var holes = new Dictionary<int, StrategyHole> { [powerTee] = powerHole };
        StrategyHole At(int t) => holes.TryGetValue(t, out var h) ? h : holes[t] = i.HoleAt(t);
        var cells = StrategyAnalysis.Sweep(m.Number, i.Sheet, At, pins, conds, i.Settings, i.Cache, i.SaveHash, progress, cancel);
        var settings = i.Sheet.Sheet();

        var players = new List<SheetPlayer>();
        foreach (var cond in conds)
        {
            var hole = At(cond.TeeIndex);
            var mine = cells.Where(c => c.Condition.Id == cond.Id).OrderBy(c => c.Pin).ToList();
            players.Add(Player(cond, hole, mine, T(cond.TeeIndex), settings));
        }
        var power = players[0]; var normal = players[1];

        progress?.Report("Approach maps and angles for every pin…");
        var ctx = powerHole.In(conds[0]);
        var heats = pins.ToDictionary(p => p, p => OnThisHole(ctx.HeatMap(p, cancel), m));
        var zones = SideZones(heats, settings);
        double maxAngle = i.MaxAngle ?? (pins.Count <= 2 ? 75 : 45);
        var pinData = pins.Select(p => Pin(p, ctx, heats[p], power, normal, maxAngle, cancel)).ToList();

        var decisions = Decisions(power, normal, zones, pinData, ctx, settings, i.MaxDecisions);
        string? windShift = null;
        if (i.Wind.IsCalm && i.Rose is { } rose && m.Par > 3)
        {
            progress?.Report("The prevailing wind, for the wind-shift note…");
            var prev = WindSetting.Prevailing(rose);
            var wc = conds.Select(c => c with { Id = c.Id + "-prevailing", Wind = prev }).ToList();
            var windy = StrategyAnalysis.Sweep(m.Number, i.Sheet, At, pins, wc, i.Settings, i.Cache, i.SaveHash, progress, cancel);
            var moves = new List<string>();
            foreach (var (p, c) in players.Zip(wc))
            {
                var best = BestAveraged(windy.Where(x => x.Condition.Id == c.Id).ToList()).Best;
                if (Math.Abs(best.Offset.Lat - p.Best.Offset.Lat) >= settings.WindShiftMin)
                    moves.Add($"{p.Name}’s best aim moves to {AimText(best.Offset.Lat)}" + (best.Club != p.Best.Club ? $" ({best.Club})" : ""));
            }
            if (moves.Count > 0) windShift = $"In the prevailing wind ({prev.Label}), {string.Join("; ", moves)}.";
        }

        var warnings = new List<string>(i.Warnings);
        bool types = i.Sheet.Rows.Any(r => r.Group == "Strategy" && r.IsPlaceholder), rows = i.Sheet.Rows.Any(r => r.Group == "Sheet" && r.IsPlaceholder);
        if (types || rows) warnings.Add(types && rows ? "Shot-type and sheet thresholds: PLACEHOLDER" : types ? "Shot-type thresholds: PLACEHOLDER" : "Sheet thresholds: PLACEHOLDER");
        string playersLine = nTees == 1 ? $"Power · Normal · both from {T(0)} (only tee)" : $"Power · {power.TeeName} · Normal · {normal.TeeName}";

        return new StrategySheetData
        {
            CourseName = i.CourseName, Hole = m.Number, Par = m.Par, Yards = m.Tees.Count > 0 ? m.Tees[^1].Yards : (int)Math.Round(m.GreenFrame.Length),
            WindLabel = windText, Calm = i.Wind.IsCalm, Players = players, Pins = pinData, SideZones = zones, Decisions = decisions,
            NoDecision = decisions.Count == 0 ? $"No decision worth more than {settings.DecisionMin.ToString("0.00", Inv)} off the tee" : null,
            WindShift = windShift, Warnings = warnings, PlayersLine = playersLine, Seed = i.Settings.Seed, Settings = settings,
        };
    }

    /// <summary>Each tee candidate's through-the-hole E averaged over the pins (the same club and aim, the same drives), and the cheapest.</summary>
    internal static (LineCandidate Best, IReadOnlyList<(LineCandidate Candidate, double Mean)> All) BestAveraged(IReadOnlyList<StrategyCell> cells)
    {
        var first = cells[0].Tee.Candidates;
        var all = first.Select(c =>
        {
            double mean = cells.Average(cell => cell.Tee.Candidates.FirstOrDefault(x => x.Club == c.Club && Math.Abs(x.Offset.Lat - c.Offset.Lat) < 1e-6 && Math.Abs(x.Offset.Along - c.Offset.Along) < 1e-6)?.Expected ?? c.Expected);
            return (c, mean);
        }).ToList();
        return (all.MinBy(x => x.mean).c, all);
    }

    /// <summary>Two plays closer than this in average score are the same play for scoring; the one that finds less trouble is then the better plan.</summary>
    public const double SameScore = 0.01;

    /// <summary>The share of a play's shots that finish in sand, water or scrub.</summary>
    public static double Trouble(LineCandidate c) => c.Share(Ground.Bunker) + c.Share(Ground.Water) + c.Share(Ground.Scrub);

    /// <summary>The best play, unless the same club on another aim scores the same and finds trouble at least 5 shots in 100 less often.</summary>
    internal static LineCandidate Safest(LineCandidate lowest, IReadOnlyList<(LineCandidate Candidate, double Mean)> all)
    {
        double e = all.First(x => ReferenceEquals(x.Candidate, lowest)).Mean;
        var safest = all.Where(x => x.Candidate.Club == lowest.Club && x.Mean - e <= SameScore).MinBy(x => Trouble(x.Candidate)).Candidate;
        return Trouble(lowest) - Trouble(safest) >= 0.05 ? safest : lowest;
    }

    static SheetPlayer Player(StrategyCondition cond, StrategyHole hole, IReadOnlyList<StrategyCell> cells, string teeName, SheetSettings s)
    {
        var (lowest, all) = BestAveraged(cells);
        double bestMean = all.Min(x => x.Mean);
        var best = hole.Model.Par > 3 ? Safest(lowest, all) : lowest;
        var arc = new List<SheetAim>();
        if (hole.Model.Par > 3)
            foreach (var g in all.GroupBy(x => Math.Round(x.Candidate.Offset.Lat, 3)).OrderBy(g => g.Key))
            {
                var (c, mean) = g.MinBy(x => x.Mean);
                double cost = mean - bestMean;
                arc.Add(new SheetAim(c.Club, c.Offset.Lat, cost, c.Ci95, LineBands.Of(Math.Max(0, cost - c.Ci95)), c.Finishes.Count > 0 ? LandingZone.Centre(c.Finishes) : c.Target));
            }
        string? go = null;
        if (hole.Model.Par >= 5 && cells.All(c => c.Second is not null))
        {
            var going = cells.Where(c => c.Second!.ShouldGo).Select(c => c.Pin).ToList();
            go = going.Count == cells.Count ? "Go" : going.Count == 0 ? "Lay up" : $"Go: pin{(going.Count == 1 ? "" : "s")} {PinList(going)}";
        }
        string name = cond.PlayerId == "power" ? "Power" : "Normal";
        string text = hole.Model.Par == 3 ? $"{best.Club}, {AimText(best.Offset.Lat)} of the pin" : $"{best.Club}, {AimText(best.Offset.Lat)}";
        return new SheetPlayer
        {
            Id = cond.PlayerId, Name = name, TeeIndex = cond.TeeIndex, TeeName = teeName, Hole = hole, Condition = cond, Cells = cells,
            Best = best, Riskier = ReferenceEquals(best, lowest) ? null : lowest, BestText = text, Landing = best.Finishes.Count > 0 ? LandingZone.Centre(best.Finishes) : best.Target,
            Zone = best.Finishes.Count > 0 ? LandingZone.Contour(best.Finishes, s.ZoneMinSamples) : null, Arc = arc, GoMark = go,
        };
    }

    /// <summary>Side zones are for full shots: 60 yds and out, as the heat map's best angle counts them.</summary>
    public const double FullShotYards = 60;

    /// <summary>
    /// A heat map with only the spots a player could be told to aim for: short of the green, and on fairway that is this
    /// hole's own. Another hole's fairway beside the line, or behind the green, would otherwise be called "the place to be"
    /// and drag the averages its neighbours are compared with (Blackwolf 10, 8.4.0).
    /// </summary>
    internal static ApproachHeatMap OnThisHole(ApproachHeatMap heat, HoleModel m)
    {
        var own = OwnFairway.Of(m);
        return new ApproachHeatMap(heat.Pin, heat.Spacing, heat.Spots.Where(s => own.ShortOfGreen(s.Where) && (s.Lie != Ground.Fairway || own.Contains(s.Where))).ToList(), heat.Samples);
    }

    /// <summary>6c: per pin, the fairway spots that beat their own 10-yd band by <c>sheet.sideZoneMin</c>; pins whose spots overlap by <c>sheet.sideZoneMerge</c> share a zone.</summary>
    internal static IReadOnlyList<SideZone> SideZones(IReadOnlyDictionary<int, ApproachHeatMap> heats, SheetSettings s)
    {
        // Fairway against fairway: with the rough in the averages, a strip of fairway beats its band only for being cut short.
        heats = heats.ToDictionary(h => h.Key, h => new ApproachHeatMap(h.Value.Pin, h.Value.Spacing, h.Value.Spots.Where(x => x.Lie == Ground.Fairway).ToList(), h.Value.Samples));
        var perPin = new List<(int Pin, HashSet<FramePoint> Spots, double Gain, ApproachHeatMap Heat)>();
        foreach (var (pin, heat) in heats.OrderBy(h => h.Key))
        {
            var spots = heat.Spots.Where(x => x.Lie == Ground.Fairway && x.Yards >= FullShotYards && heat.Relative.TryGetValue(x, out var r) && r >= s.SideZoneMin).ToList();
            if (spots.Count == 0) continue;
            perPin.Add((pin, spots.Select(x => x.Where).ToHashSet(), spots.Average(x => heat.Relative[x]), heat));
        }
        var groups = new List<List<(int Pin, HashSet<FramePoint> Spots, double Gain, ApproachHeatMap Heat)>>();
        foreach (var p in perPin)
        {
            // A pin joins a group only when its zone overlaps every member's, so one wide zone can't chain the others in.
            static double Overlap(HashSet<FramePoint> a, HashSet<FramePoint> b) => a.Count == 0 || b.Count == 0 ? 0 : (double)a.Intersect(b).Count() / Math.Min(a.Count, b.Count);
            var home = groups.Where(g => g.All(x => Overlap(x.Spots, p.Spots) >= s.SideZoneMerge))
                .MaxBy(g => g.Average(x => Overlap(x.Spots, p.Spots)));
            if (home is null) groups.Add([p]); else home.Add(p);
        }
        var zones = new List<SideZone>();
        foreach (var g in groups)
        {
            var spots = g.SelectMany(x => x.Spots).Distinct().ToList();
            var heat = g[0].Heat;
            // Which side of the fairway: the zone's spots against every fairway spot at the same distances from the pin.
            var bands = heat.Spots.Where(x => x.Lie == Ground.Fairway).GroupBy(x => Math.Floor(x.Yards / ApproachHeatMap.BandYards)).ToDictionary(b => b.Key, b => b.Average(x => x.Where.Lat));
            var mine = heat.Spots.Where(x => spots.Contains(x.Where)).ToList();
            double off = mine.Count == 0 ? 0 : mine.Average(x => x.Where.Lat - (bands.TryGetValue(Math.Floor(x.Yards / ApproachHeatMap.BandYards), out var c) ? c : x.Where.Lat));
            string side = Math.Abs(off) < 5 ? "middle of the fairway" : off < 0 ? "left side of the fairway" : "right side of the fairway";
            // Distances from each pin's own spots (each is 60 yds or more from its pin).
            var own = g.SelectMany(x => x.Heat.Spots.Where(sp => x.Spots.Contains(sp.Where))).ToList();
            double from = own.Count == 0 ? 0 : own.Min(x => x.Yards), to = own.Count == 0 ? 0 : own.Max(x => x.Yards);
            zones.Add(new SideZone(g.Select(x => x.Pin).ToList(), spots, heat.Spacing, g.Average(x => x.Gain), side, from, to));
        }
        return zones;
    }

    /// <summary>The pin's name from where it sits on the green: front or back, left or right, beyond the same 3 yds the pin buttons use.</summary>
    public static string PinName(PinInfo p)
    {
        string depth = Math.Abs(p.BackYards) < 3 ? "" : p.BackYards > 0 ? "Back" : "Front";
        string side = Math.Abs(p.RightYards) < 3 ? "" : p.RightYards > 0 ? "right" : "left";
        if (depth == "" && side == "") return "Centre";
        if (depth == "") return side == "right" ? "Right" : "Left";
        return side == "" ? $"{depth} centre" : $"{depth} {side}";
    }

    static SheetPin Pin(int pin, ShotContext ctx, ApproachHeatMap heat, SheetPlayer power, SheetPlayer normal, double maxAngle, CancellationToken cancel)
    {
        var m = power.Model; var info = m.Pins[pin - 1];
        var pc = power.Cell(pin); var nc = normal.Cell(pin);
        // Only the shots a rule classified: "Unclassified" says nothing on paper (the tab's evidence card explains a miss).
        string Types(StrategyCell c)
        {
            var parts = new List<string>();
            if (c.TeeType.Labels.Count > 0) parts.Add($"Tee {c.TeeType.Text}");
            if (c.NextType is { Labels.Count: > 0 } n) parts.Add($"{c.NextName} {n.Text}");
            return string.Join(" · ", parts);
        }
        string types = Types(pc), normalTypes = Types(nc);
        if (normalTypes.Length == 0 && types.Length > 0) normalTypes = "no clear shot type";

        var shape = m.Par == 3 ? PinAngles.FromTees(info, ApproachMaps.TeeShots(ctx, pin))
            : PinAngles.FromApproach(info, ApproachMaps.Angles(ctx, pin, 150, maxAngle, 15, cancel: cancel));
        var (spokes, spread, matters, direction, wrong, wrongCost) = (shape.Spokes, shape.Spread, shape.Matters, shape.Direction, shape.WrongSide, shape.WrongSideCost);

        // Each player's line to this pin; Normal's position against Power's on the same heat map, distance taken out.
        var pl = pc.Tee.Lines.Count > 0 ? pc.Tee.Lines[0] : null;
        string powerLine = pl is null ? "Power: no line" : $"Power {pl.Letter}" + (pc.TeeType.Labels.Count > 0 ? $" ({ShotTypes.Name(pc.TeeType.Labels[0].Type).ToLowerInvariant()})" : "");
        double? penalty = null;
        if (m.Par > 3 && pl is not null && nc.Tee.Lines.Count > 0)
        {
            var nf = nc.Tee.Lines[0].Best.Finishes.Select(f => m.Frame.ToFrame(normal.World(f)));
            double? a = MeanRelative(heat, pl.Best.Finishes), b = MeanRelative(heat, nf);
            if (a is { } x && b is { } y) penalty = x - y;
        }
        string players = powerLine + " · " + (penalty is { } pen ? $"Normal {pen.ToString("+0.00;-0.00;0.00", Inv)}" : "Normal —");
        return new SheetPin
        {
            Number = pin, Name = PinName(info), Frame = info.Frame, World = info.World, Types = types, NormalTypes = normalTypes == types ? null : normalTypes,
            Spokes = spokes, Spread = spread, AngleMatters = matters, WrongSideCost = wrongCost, Direction = direction, WrongSide = wrong,
            PowerLine = powerLine, NormalPenalty = penalty, Players = players,
        };
    }

    /// <summary>The mean of the heat map's band-relative value over finishes that land on a spot with one: + better than the band.</summary>
    internal static double? MeanRelative(ApproachHeatMap heat, IEnumerable<FramePoint> finishes)
    {
        double sum = 0; int n = 0;
        foreach (var f in finishes)
            if (heat.At(f) is { } s && heat.Relative.TryGetValue(s, out var r)) { sum += r; n++; }
        return n == 0 ? null : sum / n;
    }

    /// <summary>The last run of bunker, water or scrub a straight line crosses (from 30 yds out), if any: its ground and far-edge point.</summary>
    public static (Ground Ground, FramePoint Far)? Crossed(SurfaceGrid grid, FramePoint from, FramePoint to)
    {
        var d = to - from; double len = d.Length;
        if (len < 31) return null;
        var u = d * (1 / len);
        (Ground, FramePoint)? last = null; Ground? run = null; FramePoint end = from;
        for (double t = 30; t <= len; t += 1)
        {
            var p = from + u * t; var g = grid.At(p);
            if (Grounds.IsHazard(g)) { run = g; end = p; }
            else if (run is { } r) { last = (r, end); run = null; }
        }
        return last;
    }

    /// <summary>Whether a tee shot's line touches a bunker, water or scrub from 30 yds out to where it lands, the landing
    /// included: a lay-up stays clear of all of it, so a drive finishing in the sand is not one.</summary>
    public static bool Reaches(SurfaceGrid grid, FramePoint from, FramePoint to)
    {
        var d = to - from; double len = d.Length;
        if (len < 30) return Grounds.IsHazard(grid.At(to));
        var u = d * (1 / len);
        for (double t = 30; t < len; t += 1) if (Grounds.IsHazard(grid.At(from + u * t))) return true;
        return Grounds.IsHazard(grid.At(to));
    }

    /// <summary>The first bunker, water or scrub on the line into a pin, 3–40 yds out from it along <paramref name="toward"/>: what a shot from that side carries.</summary>
    internal static (Ground Ground, FramePoint Far)? Guard(SurfaceGrid grid, FramePoint pin, FramePoint toward)
    {
        for (double t = 3; t <= 40; t += 1)
        {
            var p = pin + toward * t; var g = grid.At(p);
            if (Grounds.IsHazard(g)) return (g, p);
        }
        return null;
    }

    static string Noun(Ground g) => g switch { Ground.Bunker => "bunker", Ground.Water => "water", _ => "scrub" };

    static IReadOnlyList<SheetDecision> Decisions(SheetPlayer power, SheetPlayer normal, IReadOnlyList<SideZone> zones, IReadOnlyList<SheetPin> pins, ShotContext ctx, SheetSettings s, int max)
    {
        var list = new List<SheetDecision>();
        var m = power.Model;
        if (m.Par > 3)
            foreach (var (p, q) in new[] { (power, normal), (normal, power) })
            {
                if (Crossed(p.Model.Grid, new FramePoint(0, 0), p.Landing) is not { } run) continue;
                // The other player carries the same hazard further: its turn states this one as the short end.
                if (Crossed(q.Model.Grid, new FramePoint(0, 0), q.Landing) is { } further && further.Ground == run.Ground && further.Far.Length > run.Far.Length + 1) continue;
                var farWorld = p.World(run.Far);
                bool SameCarry(SheetPlayer who, LineCandidate c)
                {
                    var end = c.Finishes.Count > 0 ? LandingZone.Centre(c.Finishes) : c.Target;
                    return Crossed(who.Model.Grid, new FramePoint(0, 0), end) is { } r && (who.World(r.Far) - farWorld).Length <= 15;
                }
                var (_, all) = BestAveraged(p.Cells);
                double bestMean = all.Min(x => x.Mean);
                // The stake is carrying against laying up: the best play whose landing crosses no hazard at all. (Against
                // aims that cross elsewhere, a diagonal hazard would only price how much of it you bite off.)
                bool StaysShort(LineCandidate c) => !Reaches(p.Model.Grid, new FramePoint(0, 0), c.Finishes.Count > 0 ? LandingZone.Centre(c.Finishes) : c.Target);
                var layUps = all.Where(x => StaysShort(x.Candidate)).ToList();
                if (layUps.Count == 0) continue;
                double stake = layUps.Min(x => x.Mean) - bestMean;
                var landPower = m.Frame.ToFrame(p.World(p.Landing));
                var zonePins = zones.Where(z => z.Contains(landPower)).SelectMany(z => z.Pins).Distinct().ToList();
                string text = $"{p.Name} carries the {Noun(run.Ground)}’s far edge ({run.Far.Length:0}) aiming {AimText(p.Best.Offset.Lat)}."
                    + (zonePins.Count > 0 ? $" That buys the angle for pin{(zonePins.Count == 1 ? "" : "s")} {PinList(zonePins)}." : "");
                list.Add(new SheetDecision(DecisionKind.Carry, stake, text, farWorld, $"{run.Far.Length:0}", p.Id));

                // The other player: can it take the same carry?
                if (SameCarry(q, q.Best)) continue;
                var (_, qall) = BestAveraged(q.Cells);
                double qBest = qall.Min(x => x.Mean);
                FramePoint QEnd(LineCandidate c) => c.Finishes.Count > 0 ? LandingZone.Centre(c.Finishes) : c.Target;
                bool QShort(LineCandidate c) => !Reaches(q.Model.Grid, new FramePoint(0, 0), QEnd(c));
                // It carries the same hazard somewhere shorter (a diagonal's near end): priced against its own lay-up, as a carry is.
                if (Crossed(q.Model.Grid, new FramePoint(0, 0), q.Landing) is { } qRun && qRun.Ground == run.Ground && qRun.Far.Length < run.Far.Length)
                {
                    var qLayUps = qall.Where(x => QShort(x.Candidate)).ToList();
                    if (qLayUps.Count == 0) continue;
                    list.Add(new SheetDecision(DecisionKind.CantCarry, qLayUps.Min(x => x.Mean) - qBest,
                        $"{q.Name} takes the short end, carrying its far edge ({qRun.Far.Length:0}) aiming {AimText(q.Best.Offset.Lat)}.", q.World(qRun.Far), $"{qRun.Far.Length:0}", q.Id));
                    continue;
                }
                var tries = qall.Where(x => SameCarry(q, x.Candidate)).ToList();
                if (tries.Any(x => x.Mean - qBest - x.Candidate.Ci95 <= LineBands.Good)) continue;
                // Its stake: the cheapest of its own plays that carry this hazard anywhere; with none, nothing to price.
                var qCarries = tries.Count > 0 ? tries : qall.Where(x => Crossed(q.Model.Grid, new FramePoint(0, 0), QEnd(x.Candidate)) is not null).ToList();
                if (qCarries.Count == 0) continue;
                double qStake = qCarries.Min(x => x.Mean) - qBest;
                double back = (q.World(q.Landing) - m.Tees[^1].World).Length / HoleFrame.Yard;
                var width = m.Widths.Where(w => Math.Abs(w.Station - back) <= 40).MaxBy(w => w.Yards);
                string where = width is null ? "" : $", into the widest fairway ({width.Yards} at {width.Station})";
                list.Add(new SheetDecision(DecisionKind.CantCarry, qStake, $"{q.Name} can’t carry it. Its best aim is {AimText(q.Best.Offset.Lat)}{where}.", q.World(q.Landing), null, q.Id));
            }
        foreach (var z in zones)
            list.Add(new SheetDecision(DecisionKind.SideZone, z.Gain,
                $"The {z.Where}, {(Math.Round(z.FromYards) == Math.Round(z.ToYards) ? $"about {z.FromYards:0}" : $"{z.FromYards:0}–{z.ToYards:0}")} yds out, is the place to be for pin{(z.Pins.Count == 1 ? "" : "s")} {PinList(z.Pins)}. It plays {z.Gain.ToString("0.00", Inv)} easier than the rest of the fairway at the same distance.",
                m.Frame.ToWorld(z.Centroid)));
        if (m.Par > 3)
            foreach (var pin in pins.Where(p => p.WrongSideCost >= 0.10))
            {
                var info = m.Pins[pin.Number - 1];
                var worst = pin.Spokes.Where(x => !x.Ideal).MaxBy(x => x.Cost)!;
                if (Guard(m.Grid, info.Frame, worst.Toward) is not { } guard) continue;
                string side = worst.Degrees > 0 ? "right" : "left";
                string stuff = guard.Ground == Ground.Bunker ? "sand" : Noun(guard.Ground);
                list.Add(new SheetDecision(DecisionKind.GreenGuard, pin.WrongSideCost!.Value,
                    $"Pin {pin.Number} sits behind the {Noun(guard.Ground)}. From the {side}, you carry the {stuff} to reach it.", m.Frame.ToWorld(guard.Far)));
            }
        return list.Where(d => d.Stake >= s.DecisionMin).OrderByDescending(d => d.Stake).Take(max).ToList();
    }
}
