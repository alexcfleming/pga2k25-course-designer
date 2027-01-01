using Pga2K25.CourseFormat;

namespace Pga2K25.CourseMemory;

/// <param name="Lead">The change asked about.</param>
/// <param name="Also">Other changes in the same place on the same hole, shown with it.</param>
/// <param name="Why">Why it was picked, in words.</param>
/// <param name="Before">What was last said about this, if anything.</param>
/// <param name="Returning">A "still trying" come back with nothing further changed.</param>
public sealed record Question(Change Lead, IReadOnlyList<Change> Also, string Why, string Ask, Answer? Before, bool Returning);

/// <summary>
/// Which changes to ask about, at most three and one a hole. The order is: anything marked "still trying"; then changes
/// in a landing area or at a green; then the rest; then small ones. Within each, the larger for its kind comes first
/// (<see cref="Change.Size"/>: 1 is a 10-yd bunker or tee move, a 5-yd green move, 15% of a green, 8 yds of fairway, 2 ft
/// of ground). Those figures are starting guesses. It orders changes and says nothing about whether they work.
/// </summary>
public static class Ranking
{
    const double SamePlaceMetres = 36.6;   // 40 yds

    public static IReadOnlyList<Question> Pick(IReadOnlyList<Change> found, Memory memory, int most = 3)
    {
        var unsettled = found.Where(c => memory.Latest(c)?.Verdict is null or Verdicts.StillTrying).ToList();
        var asked = new List<Question>();
        var ordered = unsettled.OrderBy(Tier).ThenByDescending(c => c.Size).ThenBy(c => c.Hole).ToList();

        foreach (var open in memory.Open)
        {
            if (asked.Count == most) break;
            if (asked.Any(q => q.Lead.Hole == open.Lead.Hole)) continue;
            // If it has changed again, or this pair shows the same change, ask about what is there now.
            var now = ordered.FirstOrDefault(c => open.Covers(c)) ?? ordered.FirstOrDefault(c => open.Lead.LeadsTo(c));
            string why = $"You said you were still trying this{(open.AnsweredOn.Length > 0 ? $" on {open.AnsweredOn}" : "")}.";
            asked.Add(now is null
                ? new(open.Lead.ToChange(), [], why + " Nothing more has changed there between these two saves.", "What have you decided about this one?", open, true)
                : new(now, Beside(now, unsettled), why, open.Covers(now) ? "What have you decided about this one?" : Questions.For(now, Beside(now, unsettled)), open, false));
        }

        foreach (var c in ordered)
        {
            if (asked.Count == most) break;
            if (asked.Any(q => q.Lead.Hole == c.Hole)) continue;
            var also = Beside(c, unsettled);
            asked.Add(new(c, also, Why(c, ordered), Questions.For(c, also), memory.Earlier(c), false));
        }
        return asked;
    }

    static int Tier(Change c) => c.Size < 1 ? 2 : c.Zone is Zone.Landing or Zone.Green ? 0 : 1;

    static List<Change> Beside(Change c, List<Change> all) => all.Where(o => !ReferenceEquals(o, c) && o.Hole == c.Hole
        && (c.Zone is Zone.Elsewhere ? Vec2.Distance(o.At, c.At) <= SamePlaceMetres : o.Zone == c.Zone)).OrderByDescending(o => o.Size).ToList();

    static string Why(Change c, List<Change> ordered)
    {
        string where = c.Zone switch { Zone.Landing => "It is in the landing area", Zone.Green => "It is at the green", Zone.Tee => "It is at the tee", _ => "It is away from the landing area and the green" };
        int place = ordered.IndexOf(c) + 1, all = ordered.Count;
        string rank = all == 1 ? "it is the only change not yet answered" : $"it ranks {Place(place)} of {all} changes";
        return $"{where}, and {rank}. Landing areas and greens come first, then the larger change.";
    }
    static string Place(int n) => n switch { 1 => "first", 2 => "second", 3 => "third", _ => $"number {n}" };
}

/// <summary>The question for each kind of change. Each one asks what the designer meant; none of them says how the change plays.</summary>
public static class Questions
{
    public static string For(Change c, IReadOnlyList<Change> also)
    {
        bool sandCame = Any(ChangeKind.BunkerAdded, ChangeKind.BunkerMoved), tighter = Any(ChangeKind.FairwayNarrower);
        bool Any(params ChangeKind[] k) => k.Contains(c.Kind) || also.Any(a => k.Contains(a.Kind));
        if (c.Zone == Zone.Landing && sandCame && tighter) return "The sand and the narrower fairway arrived together. Where do you want the tee shot to go now?";
        return (c.Kind, c.Zone) switch
        {
            (ChangeKind.BunkerAdded, Zone.Landing) => "What do you want the player to do about this bunker from the tee: carry it, steer away, or stay short?",
            (ChangeKind.BunkerAdded, Zone.Green) => "Which approach, or which pin, is this bunker there for?",
            (ChangeKind.BunkerAdded, _) => "Who is this bunker for, and what is it meant to do?",
            (ChangeKind.BunkerRemoved, Zone.Landing) => "What did you want to open up from the tee by taking this bunker out?",
            (ChangeKind.BunkerRemoved, Zone.Green) => "What did you want to let in at the green by taking this bunker out?",
            (ChangeKind.BunkerRemoved, _) => "What was this bunker doing that you didn't want?",
            (ChangeKind.BunkerMoved, Zone.Green) => "What does this bunker guard from its new spot?",
            (ChangeKind.BunkerMoved, _) => "What is this bunker meant to do here that it didn't do where it was?",
            (ChangeKind.BunkerResized, _) => c.Now > c.Was ? "What did you want the extra sand to reach?" : "What made you take sand away here?",
            (ChangeKind.FairwayNarrower, Zone.Landing) => "Where do you want the tee shot to finish, now there is less fairway here?",
            (ChangeKind.FairwayNarrower, _) => "What is the narrower stretch there to ask for?",
            (ChangeKind.FairwayWider, Zone.Landing) => "Which line or angle is the extra room here for?",
            (ChangeKind.FairwayWider, _) => "What is the extra room here for?",
            (ChangeKind.GreenMoved, _) => "What were you after at the new green site that the old one didn't give you?",
            (ChangeKind.GreenResized, _) => c.Now > c.Was ? "What is the extra green for: a pin, a shape, or the length of shot coming in?" : "Which shot did you have in mind when you made the target smaller?",
            (ChangeKind.GreenReshaped, _) => "What does the new outline make room for, or take away?",
            (ChangeKind.TeeMoved, _) => c.TurnDegrees >= 3 && Math.Abs(c.LongerYards) >= 10 ? "Was it the new length or the new angle you were after?"
                : c.TurnDegrees >= 3 ? "What did you want the player to see or play across from the new angle?"
                : c.LongerYards <= -10 ? "What did you want to bring within reach by shortening the tee shot?"
                : c.LongerYards >= 10 ? "What did you want the extra length to bring into play?" : "What was the tee move for?",
            (ChangeKind.TeesAddedOrRemoved, _) => c.Now > c.Was ? "Who is the new tee for?" : "What made you drop a tee here?",
            (_, Zone.Landing) => "Was this for how the hole looks from the tee, or for what the ball does when it lands?",
            (_, Zone.Green) => "Was this for how the green site looks, or for shots that miss?",
            _ => "What was this ground work for?",
        };
    }
}
