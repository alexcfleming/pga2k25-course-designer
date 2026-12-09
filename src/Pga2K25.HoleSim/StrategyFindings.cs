using System.Globalization;

namespace Pga2K25.HoleSim;

/// <summary>A finding for the session record: its id, what it says, and how to check it in playtest.</summary>
public sealed record StrategyFinding(string Id, string Text, string How);

/// <summary>
/// The Strategy tab's findings for one pin and condition (5.3, 01 §7). Ids carry the pin; the Studio record adds the
/// wind (<c>@wind-…</c>) to a finding made in a wind, as it does for Lines.
/// </summary>
public static class StrategyFindings
{
    static string F(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);

    public static IReadOnlyList<StrategyFinding> For(StrategyCell cell, StrategySettings t, bool tee = true)
    {
        var list = new List<StrategyFinding>();
        var through = cell.Tee;
        int pin = cell.Pin;
        string Describe(GradedLine l) => LineGrading.Describe(l, tee);

        if (cell.TeeType.Labels.Count > 0)
            list.Add(new($"strategy.tee-type.{pin}",
                $"The tee shot to pin {pin} reads {cell.TeeType.Text}" + (through.Lines.Count > 0 ? $"; best line {Describe(through.Lines[0])}." : "."),
                through.Lines.Count > 1
                    ? $"Play line {through.Lines[0].Letter} and line {through.Lines[1].Letter} a few times each: does the game ask the same question of the player?"
                    : "Play the line and a play outside it: does the game punish the miss as the type says?"));

        if (StrategyCell.FlagOf(through) == StrategyFlag.SingleLine && through.Lines.Count > 0)
            list.Add(new($"strategy.single-line.{pin}",
                $"The tee shot to pin {pin} has a single ideal line through the hole: {Describe(through.Lines[0])}; every other play costs {F(through.NextBestCost ?? 0)} or more.",
                "Play the line and a couple of the alternatives: does the game punish the alternatives as hard?"));

        // Coupling: how much more one line's position is worth than another's, beyond its distance.
        var credited = through.Lines.Where(l => l.Best.Pricing == LinePricing.ThroughHole).ToList();
        if (credited.Count >= 2)
        {
            var hi = credited.MaxBy(l => l.Best.AngleCredit)!; var lo = credited.MinBy(l => l.Best.AngleCredit)!;
            double gap = hi.Best.AngleCredit - lo.Best.AngleCredit;
            if (gap >= t.CouplingFindingMin)
                list.Add(new($"strategy.coupling.{pin}",
                    $"To pin {pin}, line {lo.Letter}'s position is worth {F(gap)} strokes more than line {hi.Letter}'s, beyond what their distances say: the tee shot and the approach are coupled.",
                    $"From line {lo.Letter}'s and line {hi.Letter}'s landing areas, play approaches to pin {pin}: is one angle clearly easier in the game?"));
        }

        if (cell.TeeDriveOnly is { } drive && drive.Lines.Count > 0 && through.Lines.Count > 0)
        {
            var a = drive.Lines[0]; var b = through.Lines[0];
            bool sameLine = a.Club == b.Club && Math.Abs(a.Best.Offset.Lat - b.Best.Offset.Lat) <= 5;
            var fa = StrategyCell.FlagOf(drive); var fb = StrategyCell.FlagOf(through);
            if (!sameLine || fa != fb)
                list.Add(new($"strategy.pricing-disagrees.{pin}",
                    $"To pin {pin}, pricing by the drive alone picks {Describe(a)} ({StrategyCell.FlagText(drive)}); through the hole picks {Describe(b)} ({StrategyCell.FlagText(through)}).",
                    "Play both best lines through to the cup a few times each: which leaves the easier hole in the game?"));
        }
        return list;
    }
}
