using System.Text.Json.Nodes;
using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;
using Pga2K25.Maps;

namespace Pga2K25.Overhead;

/// <summary>What to play and how: a run of holes from one tee set to one pin, by one of the simulator's players, in calm air.</summary>
public sealed record OverheadOptions
{
    /// <summary>The holes, in the order they are played.</summary>
    public required IReadOnlyList<int> Holes { get; init; }

    /// <summary>The tee set, 0 the shortest; null for each hole's back tee. A hole with fewer sets plays its back tee.</summary>
    public int? TeeIndex { get; init; }

    public int Pin { get; init; } = 1;

    /// <summary>"power" or "normal".</summary>
    public string Player { get; init; } = "power";

    /// <summary>Ways to play each hole to show, best first: the simulator's graded lines.</summary>
    public int MaxWays { get; init; } = 2;

    public RunSettings Settings { get; init; } = new() { SamplesPerAim = 1500 };

    /// <summary>Hole names (the Holes card's).</summary>
    public CourseHoles? Names { get; init; }

    /// <summary>The designer credit; blank prints nothing.</summary>
    public string Credit { get; init; } = "";

    /// <summary>Ground kept round the holes, metres: enough that the camera never sees past it.</summary>
    public double MarginMetres { get; init; } = 330;

    /// <summary>The ground replay's spacing, metres.</summary>
    public double CellMetres { get; init; } = 1;

    /// <summary>"6", "6-9" or "6,7,12" as hole numbers.</summary>
    public static IReadOnlyList<int> ParseHoles(string text)
    {
        var holes = new List<int>();
        foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var ends = part.Split('-', StringSplitOptions.TrimEntries);
            if (ends.Length > 2 || !ends.All(e => int.TryParse(e, out _))) throw new ArgumentException($"'{part}' isn't a hole or a run of holes (6 or 6-9).");
            int a = int.Parse(ends[0]), b = int.Parse(ends[^1]);
            if (b < a) throw new ArgumentException($"'{part}' runs backwards.");
            holes.AddRange(Enumerable.Range(a, b - a + 1));
        }
        return holes.Distinct().ToList();
    }
}

/// <summary>One way to play a hole: a line the simulator graded from the tee, played once with its typical shots.</summary>
public sealed record OverheadWay(string Letter, double AimLat, double AimAlong, PlaythroughPlan Plan);

/// <summary>A hole and the ways to play it, best first.</summary>
public sealed record OverheadHole(int Number, int Par, int TeeYards, Vec2 Tee, int Pin, IReadOnlyList<OverheadWay> Ways);

/// <summary>
/// The plays an overhead playthrough shows. Each hole's lines come from the hole simulator's Strategy grading (through
/// the hole) and each is played by <see cref="Playthrough.Plan"/>, exactly as the drone playthrough plays the best one,
/// so the two agree.
/// </summary>
public static class OverheadPlans
{
    /// <summary>Plays every hole asked for. A hole the simulator can't play is left out and named in <paramref name="skipped"/>.</summary>
    public static IReadOnlyList<OverheadHole> Build(CourseModel course, JsonObject? description, FileStamp stamp, AssumptionSheet sheet, OverheadOptions options,
        out IReadOnlyList<(int Hole, string Why)> skipped, StrategyCache? cache = null, string? fitFolder = null, IProgress<string>? progress = null, CancellationToken cancel = default)
    {
        if (options.Holes.Count == 0) throw new ArgumentException("Pick at least one hole.");
        var missing = options.Holes.Where(n => course.Holes.All(h => h.Number != n)).ToList();
        if (missing.Count > 0) throw new ArgumentException($"The course has no hole {string.Join(", ", missing)}.");
        var layers = CourseLayers.From(course);
        var water = HoleModelBuilder.TraceWater(course);
        var baseline = TableBaseline.LoadShipped(sheet.BaselineId);
        double stimp = AssumptionSheet.Stimp(course.GreenSpeed) ?? 10;
        var played = new List<OverheadHole>(); var left = new List<(int, string)>();
        for (int i = 0; i < options.Holes.Count; i++)
        {
            cancel.ThrowIfCancellationRequested();
            int n = options.Holes[i];
            progress?.Report(options.Holes.Count == 1 ? $"Playing hole {n}…" : $"Playing hole {n} ({i + 1} of {options.Holes.Count})…");
            try { played.Add(Play(n)); }
            catch (Exception ex) when (ex is not OperationCanceledException) { left.Add((n, ex.Message)); }
        }
        skipped = left;
        if (played.Count == 0) throw new InvalidOperationException($"The simulator couldn't play {(left.Count == 1 ? $"hole {left[0].Item1}" : "any of these holes")}: {left[0].Item2}");
        return played;

        OverheadHole Play(int number)
        {
            var m = HoleModelBuilder.Build(course, description, number, new HoleModelOptions { TeeIndex = options.TeeIndex, Water = water }, stamp, layers);
            var green = GreenSurface.Build(m, ReplayTerrain.Smoothed(course, m, sheet["terrain.smoothing"].Number));
            var (ctx, _) = ApproachSetup.Build(m, green, null, sheet, baseline, stimp, fitFolder, null, cancel, new ShotWind(WindSetting.Calm, m.Frame, sheet.WindEffect()));
            var hole = new StrategyHole { Model = m, Context = ctx, Sheet = sheet, Ground = ctx.Ground };
            var condition = new StrategyCondition("bar", $"{(options.Player == "power" ? "Power" : "Normal")} · {m.Tee.Name} · calm", options.Player, m.TeeIndex, WindSetting.Calm);
            int pin = Math.Clamp(options.Pin, 1, m.Pins.Count);
            var cell = StrategyAnalysis.Sweep(number, sheet, _ => hole, [pin], [condition], options.Settings, cache, stamp.With(course.NotWater).Sha256, null, cancel)[0];
            var ways = Ways(hole, cell, options.MaxWays, cancel);
            return new OverheadHole(number, m.Par, m.Tee.Yards, m.Tee.World, pin, ways);
        }
    }

    /// <summary>The cell's best lines, each played on its own; a tee with no graded lines is played at its best aim.</summary>
    public static IReadOnlyList<OverheadWay> Ways(StrategyHole hole, StrategyCell cell, int most, CancellationToken cancel = default)
    {
        if (cell.Tee.Lines.Count == 0)
        {
            var best = cell.Tee.Candidates.MinBy(c => c.Expected)!;
            return [new OverheadWay("A", best.Offset.Lat, best.Offset.Along, Playthrough.Plan(hole, cell, cancel))];
        }
        return cell.Tee.Lines.Take(Math.Max(1, most)).Select(line => new OverheadWay(line.Letter, line.Best.Offset.Lat, line.Best.Offset.Along,
            Playthrough.Plan(hole, cell with { Tee = cell.Tee with { Lines = [line] } }, cancel))).ToList();
    }
}

/// <summary>The panel's words for a way to play a hole, made from the simulator's figures.</summary>
public static class OverheadWords
{
    /// <summary>"Driver, left of the aim marker"; on a par 3, "7-iron, right of the pin".</summary>
    public static string Title(OverheadHole hole, OverheadWay way)
    {
        string mark = hole.Par == 3 ? "the pin" : "the aim marker", club = way.Plan.Shots[0].Club;
        return way.AimLat < -2 ? $"{club}, left of {mark}" : way.AimLat > 2 ? $"{club}, right of {mark}" : $"{club}, at {mark}";
    }

    public static string Text(OverheadHole hole, OverheadWay way)
    {
        var s = way.Plan.Shots[0];
        double carry = Math.Round(s.CarryYards), total = Math.Round(s.TotalYards);
        string shot = hole.Par == 3 ? "tee shot" : "drive";
        string text = total - carry > 7 ? $"The {shot} carries {carry:0} yards and runs out to {total:0}, {Lie(s.FinishesOn)}" : $"The {shot} carries {carry:0} yards and stops {Lie(s.FinishesOn)}";
        if (way.Plan.Shots.Count == 1 && way.Plan.Putts.Count > 0) text += $", {Feet(way.Plan.Putts[0].Feet)} from the pin";
        else if (way.Plan.Shots.Count > 1) text += $", leaving {LeftYards(way):0}";
        text += $". The simulator expects {way.Plan.Expected:0.00} strokes this way";
        if (hole.Ways.FirstOrDefault(w => w.Letter != way.Letter) is { } other)
        {
            double gap = Math.Round(way.Plan.Expected, 2) - Math.Round(other.Plan.Expected, 2);   // the figures as printed, so the sentence adds up
            text += Math.Abs(gap) < 0.015 ? $", level with line {other.Letter}" : $", {Math.Abs(gap):0.00} {(gap < 0 ? "better" : "worse")} than line {other.Letter}";
        }
        return text + ".";
    }

    /// <summary>Yards from where the tee shot stopped to the pin (the last putt's hole, or the green's end of the play).</summary>
    static double LeftYards(OverheadWay way) => Vec2.Distance(way.Plan.Shots[0].Finish, End(way.Plan)) / 0.9144;

    static Vec2 End(PlaythroughPlan plan) => plan.Putts.Count > 0 ? plan.Putts[^1].Path[^1] : plan.Shots[^1].Finish;

    static string Feet(double ft) => Math.Round(ft) <= 1 ? "a foot" : $"{ft:0} feet";

    public static string Lie(Ground g) => g switch
    {
        Ground.Fairway => "in the fairway", Ground.Green => "on the green", Ground.Bunker => "in a bunker", Ground.Water => "in the water",
        Ground.HeavyRough => "in the heavy rough", Ground.Rough => "in the rough", Ground.Scrub => "in the scrub", _ => "in the native ground",
    };
}
