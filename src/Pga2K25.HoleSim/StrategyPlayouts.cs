namespace Pga2K25.HoleSim;

/// <summary>
/// One graded line played through the whole hole many times (5.3, E3): the line's best aim and club, with its
/// expected strokes, its blow-up share (double bogey or worse by default, <c>strategy.blowup.over</c>) and its bogey-or-
/// worse share, and its paired difference from the best line, with the 95% range of that difference.
/// </summary>
public sealed record LinePlayout(string Letter, string Club, LineCandidate Aim, HoleSummary Summary, double BlowUp, double BogeyOrWorse,
    double VsBest, double VsBestCi95, string? Note)
{
    public double Expected => Summary.Expected;
    public double Ci95 => Summary.Ci95;
}

/// <summary>
/// Plays each line of a graded shot through the hole with <see cref="HolePlay.Play"/>: par 4s and 5s with the line's
/// drive aim and club, par 3s with the line's tee aim. Every line uses the same seed, so play-out <c>i</c> of each line
/// shares its draws and line-against-line differences are paired, as in <see cref="Experiments.Compare"/>. This full
/// play-out is the ledger's "E, through hole"; the grade's per-drive value only groups the aim sweep into lines.
/// </summary>
public static class StrategyPlayouts
{
    /// <param name="basePlan">The hole's plan (context, player, reach, terrain); each line replaces its drive club and aim.</param>
    /// <param name="clubs">The tee clubs the grade was made with, by name, so a lay-up line drives with its own club.</param>
    /// <param name="blowupOver">Blow-up is a score of par + this or worse.</param>
    public static IReadOnlyList<LinePlayout> Run(HolePlan basePlan, LineGrade grade, IReadOnlyDictionary<string, PlayerProfile> clubs, double blowupOver,
        int samples = 600, int seed = 61, IProgress<string>? progress = null, CancellationToken cancel = default)
    {
        var hole = basePlan.Context.Hole;
        bool par3 = hole.Par == 3;
        var played = new List<(GradedLine Line, HoleSummary Summary)>();
        foreach (var line in grade.Lines)
        {
            cancel.ThrowIfCancellationRequested();
            progress?.Report($"Line {line.Letter}: playing the hole…");
            var plan = new HolePlan
            {
                Context = basePlan.Context, Reach = basePlan.Reach, Terrain = basePlan.Terrain,
                Player = !par3 && clubs.TryGetValue(line.Club, out var p) ? p : basePlan.Player,
                DriveAim = par3 ? basePlan.DriveAim : line.Best.Offset.Lat,
                TeeAim = par3 ? line.Best.Target : null,
            };
            played.Add((line, HolePlay.Play(plan, grade.Pin, samples, seed, cancel)));
        }
        if (played.Count == 0) return [];
        var best = played.MinBy(x => x.Summary.Expected).Summary;
        int par = hole.Par;
        // Scores carry fractional putts: a score of par + k or worse is anything at or above par + k − 0.5.
        double Share(HoleSummary s, double over) => s.Scores.Count(x => x >= par + over - 0.5) / (double)Math.Max(1, s.Scores.Count);
        return played.Select(x =>
        {
            var diff = x.Summary.Scores.Zip(best.Scores, (a, b) => a - b).ToArray();
            double mean = diff.Average(), sd = Math.Sqrt(diff.Sum(d => (d - mean) * (d - mean)) / Math.Max(1, diff.Length - 1));
            string? note = null;
            if (x.Line.Best.Pricing == LinePricing.ThroughHole || par3)
            {
                double gap = Math.Abs(x.Line.Best.Expected - x.Summary.Expected), allowed = x.Line.Best.Ci95 + x.Summary.Ci95;
                if (gap > allowed)
                    note = FormattableString.Invariant($"Line {x.Line.Letter}: the aim sweep priced it at {x.Line.Best.Expected:0.00} and the full play-out at {x.Summary.Expected:0.00}, a gap of {gap:0.00} beyond their combined 95% range ({allowed:0.00}).");
            }
            return new LinePlayout(x.Line.Letter, x.Line.Club, x.Line.Best, x.Summary, Share(x.Summary, blowupOver), Share(x.Summary, 1),
                mean, 1.96 * sd / Math.Sqrt(Math.Max(1, diff.Length)), note);
        }).ToList();
    }
}
