namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// Whether the simulator can run drives now, and on what footing. What stops a run is in <see cref="Blockers"/>. A hole
/// or assumptions nobody has confirmed don't stop one: the drives run on Studio's estimates, and the result says so.
/// </summary>
public sealed record DriveGate(string Blockers, string Title, string Text, string RunLabel, string ReviewLabel, string Badge)
{
    /// <summary>Something is still unconfirmed, so a result would be an estimate.</summary>
    public bool IsEstimate => Badge.Length > 0;

    public static DriveGate For(bool loaded, bool holeChecked, int unconfirmed, bool newSave, bool par3)
    {
        var stops = new List<string>();
        if (!loaded) stops.Add("the hole is still loading");
        if (newSave) stops.Add("reload or set aside the new save");
        if (par3) stops.Add("this is a par 3: play it under Shots › Tee shot");
        string blockers = stops.Count == 0 ? "" : "Before running: " + string.Join("; ", stops) + ".";
        if (holeChecked && unconfirmed == 0) return new(blockers, "", "", "Run drives", "", "");

        string count = $"{unconfirmed} assumption{(unconfirmed == 1 ? "" : "s")}";
        const string marked = " Results are marked \u201cestimated\u201d until you confirm them and run again.";
        if (unconfirmed == 0)
            return new(blockers, "This hole hasn't been checked against the game yet.", "You can run with the hole as the course file has it." + marked.Replace("them", "it"),
                "Run drives", "Check the hole", "Estimated: hole not checked in the game");
        return new(blockers, $"{count} {(unconfirmed == 1 ? "hasn't" : "haven't")} been confirmed yet.",
            "You can run with Studio's estimates now." + (holeChecked ? "" : " The hole itself hasn't been checked against the game either.") + marked,
            "Run drives with estimates", $"Review {count}", $"Estimated: {count} not confirmed" + (holeChecked ? "" : ", hole not checked in the game"));
    }
}
