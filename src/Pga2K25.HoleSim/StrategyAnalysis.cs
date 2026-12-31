using Pga2K25.CourseFormat;
using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Pga2K25.HoleSim;

/// <summary>One column of the strategy sweep: a player, the tee they play and a wind.</summary>
public sealed record StrategyCondition(string Id, string Label, string PlayerId, int TeeIndex, WindSetting Wind)
{
    /// <summary>The wind part of a cache key and finding id: "calm", "year", or from-degrees and mph.</summary>
    public string WindKey => Wind.IsCalm ? "calm" : Wind.Mode == WindMode.Year ? "year" : FormattableString.Invariant($"{Wind.FromDegrees:0}-{Wind.Mph:0}");
}

/// <summary>What a strategy flag says of a shot. Choice: two or more lines. Single line: one line, every other play 0.30 or more behind. One line: one line, but
/// the next play is closer than that. Forgiving: every play tried is viable.</summary>
public enum StrategyFlag { Choice, SingleLine, OneLine, Forgiving }

/// <summary>
/// One pin × condition of the strategy sweep (5.3, E5): the tee shot graded both ways (drive only and through the hole)
/// and classified through the hole; the approach (par 4s) or second shot (par 5s) from the best tee line's typical
/// finish, graded and classified. On a par 3 the tee shot is the approach grade from the tee, and there's no second grade.
/// </summary>
public sealed record StrategyCell(int Pin, StrategyCondition Condition, int Par,
    LineGrade Tee, LineGrade? TeeDriveOnly, ShotTypeResult TeeType,
    FramePoint? NextFrom, LineGrade? Next, ShotTypeResult? NextType, SecondShotPlan? Second, double Seconds)
{
    /// <summary>The tee grade under a pricing (a par 3's tee grade is already priced by where it finishes).</summary>
    public LineGrade TeeGrade(LinePricing pricing) => pricing == LinePricing.DriveOnly && TeeDriveOnly is not null ? TeeDriveOnly : Tee;

    public static StrategyFlag FlagOf(LineGrade g) =>
        g.Candidates.Count > 0 && g.Candidates.All(g.Viable) ? StrategyFlag.Forgiving : g.SingleIdealLine ? StrategyFlag.SingleLine
        : g.Lines.Count <= 1 ? StrategyFlag.OneLine : StrategyFlag.Choice;

    public StrategyFlag Flag(LinePricing pricing) => FlagOf(TeeGrade(pricing));

    public static string FlagText(LineGrade g) => FlagOf(g) switch
    {
        StrategyFlag.Forgiving => "Forgiving",
        StrategyFlag.SingleLine => "Single ideal line",
        StrategyFlag.OneLine => "One line, not single",
        _ => $"Choice · {g.Lines.Count} line{(g.Lines.Count == 1 ? "" : "s")}",
    };

    /// <summary>The kind of the shot after the tee: "Approach" (par 4), "Second shot" (par 5), none on a par 3.</summary>
    public string? NextName => Par == 3 ? null : Par >= 5 ? "Second shot" : "Approach";
}

/// <summary>A hole set up for the strategy sweep at one tee: the model, its shot context (calm), and what grading needs.</summary>
public sealed class StrategyHole
{
    public required HoleModel Model { get; init; }
    public required ShotContext Context { get; init; }
    public required AssumptionSheet Sheet { get; init; }
    public required GroundTable Ground { get; init; }
    public TerrainUse? Terrain { get; init; }

    readonly ConcurrentDictionary<string, ShotContext> _byWind = new();

    /// <summary>The shot context for a condition's player in its wind, built once for each (heat maps fill in as pins are graded).</summary>
    public ShotContext In(StrategyCondition c) => InWind(c).ForPlayer(Sheet, c.PlayerId);

    ShotContext InWind(StrategyCondition c) => c.Wind.IsCalm && Context.Wind.IsCalm ? Context.Fitted
        : _byWind.GetOrAdd(c.WindKey, _ => Context.Fitted.WithWind(new ShotWind(c.Wind, Model.Frame, Sheet.WindEffect())));
}

/// <summary>
/// The strategy sweep (5.3, E5): E2–E4 for each pin × condition, cached by save, hole, tee, pin, player, wind and the
/// assumptions. Default conditions are Power Drive calm, in the prevailing wind and across the year from the bar's tee,
/// and Normal calm one tee forward of the back tee (the Shot variety convention); the wind sweep is the bar's pin with
/// the game's H wind blowing toward each of its eight directions.
/// </summary>
public static class StrategyAnalysis
{
    /// <summary>The default columns. Without a wind rose only the calm columns are offered. <paramref name="bar"/>, the player and wind chosen in the bar, comes first when none of them is it.</summary>
    public static IReadOnlyList<StrategyCondition> DefaultConditions(IReadOnlyList<string> teeNames, int barTee, WindRose? rose, StrategyCondition? bar = null)
    {
        int n = Math.Max(1, teeNames.Count);
        string T(int i) => i < teeNames.Count ? teeNames[i] : "Tee";
        var list = new List<StrategyCondition> { new("power-calm", "Power · calm", "power", barTee, WindSetting.Calm) };
        if (rose is not null)
        {
            var prev = WindSetting.Prevailing(rose);
            list.Add(new("power-prevailing", $"Power · prevailing {prev.Label}", "power", barTee, prev));
            list.Add(new("power-year", "Power · across the year", "power", barTee, WindSetting.Year(rose)));
        }
        int normal = StrategyTees.TeeIndex(n, "normal");
        list.Add(new("normal-calm", n == 1 ? $"Normal · {T(0)} (only tee) · calm" : $"Normal · {T(normal)} · calm", "normal", normal, WindSetting.Calm));
        if (bar is not null && !list.Any(c => c.PlayerId == bar.PlayerId && c.TeeIndex == bar.TeeIndex && c.WindKey == bar.WindKey)) list.Insert(0, bar);
        return list;
    }

    /// <summary>The wind sweep's columns: the game's H wind toward each of its eight directions, one player from the bar's tee.</summary>
    public static IReadOnlyList<StrategyCondition> WindConditions(AssumptionSheet sheet, int barTee, string playerId = "power") =>
        LineGrading.GameWindSweep(sheet.GameWindMph("H"), "H").Select(w => new StrategyCondition($"{playerId}-{w.Label}", $"{(playerId == "power" ? "Power" : "Normal")} · {w.Label}", playerId, barTee, w)).ToList();

    /// <summary>Grades one pin in one condition.</summary>
    public static StrategyCell Grade(StrategyHole h, int pin, StrategyCondition cond, RunSettings settings, CancellationToken cancel = default)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var m = h.Model; var ctx = h.In(cond); var t = h.Sheet.Strategy();
        string condText = cond.Wind.IsCalm ? "calm" : cond.Wind.Label;
        var tee = new FramePoint(0, 0);
        if (m.Par == 3)
        {
            var g = LineGrading.Approach(ctx, tee, pin, fromTee: true, condText, cancel: cancel);
            return new StrategyCell(pin, cond, m.Par, g, null, ShotTypes.Classify(g, m.Grid, tee, t, approach: true), null, null, null, null, sw.Elapsed.TotalSeconds);
        }
        var clubs = h.Sheet.TeeClubs(cond.PlayerId); var wind = cond.Wind.IsCalm ? null : ctx.Wind;
        var driveOnly = LineGrading.TeeShots(m, clubs, pin, h.Ground, h.Sheet.Lies(), ctx.Baseline, settings, h.Terrain, wind, condText);
        cancel.ThrowIfCancellationRequested();
        var through = LineGrading.TeeShots(m, clubs, pin, h.Ground, h.Sheet.Lies(), ctx.Baseline, settings, h.Terrain, wind, condText, LinePricing.ThroughHole, ctx, cancel,
            reach: h.Sheet.Reach(cond.PlayerId));
        var teeType = ShotTypes.Classify(through, m.Grid, tee, t);
        // The next shot from the middle of the best tee line's finishes (the same point the map's stick ends at).
        var best = through.Lines.Count > 0 ? through.Lines[0].Best : through.Candidates.MinBy(c => c.Expected)!;
        var from = best.Finishes.Count > 0 ? LandingZone.Centre(best.Finishes) : best.Target;
        cancel.ThrowIfCancellationRequested();
        var next = LineGrading.Approach(ctx, from, pin, fromTee: false, condText, cancel: cancel);
        SecondShotPlan? second = m.Par >= 5 ? SecondShot.Plan(ctx, ctx.HeatMap(pin, cancel), from, pin, h.Sheet.Reach(cond.PlayerId), cancel: cancel) : null;
        var nextType = ShotTypes.Classify(next, m.Grid, from, t, second: second, approach: true);
        return new StrategyCell(pin, cond, m.Par, through, driveOnly, teeType, from, next, nextType, second, sw.Elapsed.TotalSeconds);
    }

    /// <summary>
    /// Grades every pin in every condition, through the cache. <paramref name="holeAt"/> gives the hole set up at a tee
    /// (built once per tee, and only when a cell isn't cached). Cells come back pin by pin, conditions in order.
    /// </summary>
    public static IReadOnlyList<StrategyCell> Sweep(int holeNumber, AssumptionSheet sheet, Func<int, StrategyHole> holeAt, IReadOnlyList<int> pins, IReadOnlyList<StrategyCondition> conditions,
        RunSettings settings, StrategyCache? cache, string saveHash, IProgress<string>? progress = null, CancellationToken cancel = default)
    {
        var holes = new Dictionary<int, StrategyHole>();
        var cells = new List<StrategyCell>();
        int total = pins.Count * conditions.Count, done = 0;
        foreach (var pin in pins)
            foreach (var cond in conditions)
            {
                cancel.ThrowIfCancellationRequested();
                progress?.Report($"Pin {pin}, {cond.Label} ({++done} of {total})…");
                string key = StrategyCache.Key(saveHash, holeNumber, cond.TeeIndex, pin, cond, sheet, settings);
                // A hit may have been graded under another name for the same condition (the bar's, say): label it as asked.
                if (cache?.Get(key) is { } hit) { cells.Add(hit with { Condition = cond }); continue; }
                if (!holes.TryGetValue(cond.TeeIndex, out var h)) holes[cond.TeeIndex] = h = holeAt(cond.TeeIndex);
                var cell = Grade(h, pin, cond, settings, cancel);
                cache?.Put(key, cell); cells.Add(cell);
            }
        return cells;
    }

    /// <summary>"3 of 4 pins a choice in every condition" and so on: the summary line above the grid.</summary>
    public static string Summary(IReadOnlyList<StrategyCell> cells, LinePricing pricing)
    {
        if (cells.Count == 0) return "";
        int choice = cells.Count(c => c.Flag(pricing) == StrategyFlag.Choice), single = cells.Count(c => c.Flag(pricing) == StrategyFlag.SingleLine);
        int one = cells.Count(c => c.Flag(pricing) == StrategyFlag.OneLine), forgiving = cells.Count - choice - single - one;
        var types = cells.GroupBy(c => c.TeeType.Text).OrderByDescending(g => g.Count()).First();
        return $"{choice} of {cells.Count} cells a choice of lines, {single} a single ideal line, {one} one line but not single, {forgiving} forgiving. Most often: {types.Key} ({types.Count()}).";
    }
}

/// <summary>Strategy results by save, hole, tee, pin, player, wind and assumptions (5.3). Cleared when the save changes.</summary>
public sealed class StrategyCache
{
    readonly ConcurrentDictionary<string, StrategyCell> _cells = new();

    public int Count => _cells.Count;
    public StrategyCell? Get(string key) => _cells.TryGetValue(key, out var c) ? c : null;
    public StrategyCell Put(string key, StrategyCell cell) { _cells[key] = cell; return cell; }
    public void Clear() => _cells.Clear();

    public static string Key(string saveHash, int hole, int tee, int pin, StrategyCondition c, AssumptionSheet sheet, RunSettings settings) =>
        string.Join("|", saveHash, hole.ToString(CultureInfo.InvariantCulture), tee.ToString(CultureInfo.InvariantCulture), pin.ToString(CultureInfo.InvariantCulture),
            c.PlayerId, c.WindKey, AssumptionsHash(sheet), FormattableString.Invariant($"{settings.Seed}:{settings.SamplesPerAim}:{settings.AimMin}:{settings.AimMax}:{settings.AimStep}"));

    /// <summary>A short hash of every assumption row's value: any change to a row makes a new key.</summary>
    public static string AssumptionsHash(AssumptionSheet sheet)
    {
        var text = string.Join("\n", sheet.Rows.OrderBy(r => r.Id, StringComparer.Ordinal).Select(r => $"{r.Id}={r.Value}"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..12];
    }
}
