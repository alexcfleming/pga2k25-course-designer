using System.Globalization;
using Pga2K25.CourseFormat;

namespace Pga2K25.CourseMemory;

public enum ChangeKind { TeeMoved, TeesAddedOrRemoved, GreenMoved, GreenResized, GreenReshaped, BunkerAdded, BunkerRemoved, BunkerMoved, BunkerResized, FairwayNarrower, FairwayWider, Ground }

/// <summary>Where on the hole a change sits. Landing is the design tee shot's distance from the back tee (300-350 yds unless Studio's limits say otherwise).</summary>
public enum Zone { Landing, Green, Tee, Elsewhere }

/// <summary>One measured difference between two saves of a hole. Distances are in yards, heights in feet.</summary>
public sealed record Change(int Hole, ChangeKind Kind, Zone Zone, Vec2 At, string Line)
{
    /// <summary>Where it was in the earlier save, for something that moved.</summary>
    public Vec2? From { get; init; }
    /// <summary>The measured figure in each save: a width, an area, a yardage. Zero when there is none.</summary>
    public double Was { get; init; }
    public double Now { get; init; }
    /// <summary>How big the change is for its kind: 1 is the least worth asking about (see <see cref="Ranking"/>).</summary>
    public double Size { get; init; }
    /// <summary>How sure the reading is, when it is a judgement.</summary>
    public string Caution { get; init; } = "";
    /// <summary>For a moved tee: degrees the first shot turned, and yards longer (+) or shorter (-).</summary>
    public double TurnDegrees { get; init; }
    public double LongerYards { get; init; }
    /// <summary>For ground: the most raised and the most lowered, feet.</summary>
    public double RaisedFeet { get; init; }
    public double LoweredFeet { get; init; }

    public string Id => string.Create(CultureInfo.InvariantCulture, $"h{Hole}-{Kind}-{At.X:0}-{At.Z:0}");

    /// <summary>Tee, green, bunker, fairway or ground: what the change is a change to.</summary>
    public string Feature => FeatureOf(Kind);
    public static string FeatureOf(ChangeKind kind) => kind switch
    {
        ChangeKind.TeeMoved or ChangeKind.TeesAddedOrRemoved => "tee",
        ChangeKind.GreenMoved or ChangeKind.GreenResized or ChangeKind.GreenReshaped => "green",
        ChangeKind.FairwayNarrower or ChangeKind.FairwayWider => "fairway",
        ChangeKind.Ground => "ground",
        _ => "bunker",
    };
}

/// <param name="Stop">Why the two saves can't be compared hole by hole; empty when they can.</param>
/// <param name="Notes">What was left out or couldn't be measured, in words.</param>
public sealed record FoundChanges(IReadOnlyList<Change> Changes, string Stop, IReadOnlyList<string> Notes);
