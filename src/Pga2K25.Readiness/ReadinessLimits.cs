namespace Pga2K25.Readiness;

/// <summary>
/// The numbers the course-file checks judge against. They come from the design principles (§3, §7, §12), TGC Tours'
/// published minimums and a few provisional bands; none of them is a rule, so every one can be changed per course.
/// The §12 length and width limits are provisional: chosen after seeing a handful of reviewed courses, so they warn.
/// </summary>
public sealed record ReadinessLimits
{
    /// <summary>Design tee shot from the back tee (yds): every landing-zone figure is measured from this range.</summary>
    public double DesignDriveMinYards { get; init; } = 300;
    public double DesignDriveMaxYards { get; init; } = 350;
    public double DesignDriveMidYards => (DesignDriveMinYards + DesignDriveMaxYards) / 2;

    /// <summary>Test drive with the power profile (yds), recorded to check the design tee shot against. Nothing is judged on it.</summary>
    public double? TestDriveYards { get; init; }

    /// <summary>Green area against the course median: outside this band is a prompt to look, not a limit.</summary>
    public double ScaleLow { get; init; } = 0.6;
    public double ScaleHigh { get; init; } = 1.6;

    /// <summary>A line of play closer than this (yds) to another hole's green is flagged; crossing it is worse.</summary>
    public double CorridorYards { get; init; } = 25;

    /// <summary>Aim points of two holes closer than this (yds) share a landing zone.</summary>
    public double AimSpacingYards { get; init; } = 35;

    /// <summary>Longest green-to-tee walk (yds). Alex's ten courses: longest walks 90–241 yds (Plot Starter, 2026-11-08).</summary>
    public double MaxWalkYards { get; init; } = 240;

    /// <summary>Most a walk may climb or drop along the way (ft): more is a walk through a gorge (Plot Starter's ground rules).</summary>
    public double WalkClimbFeet { get; init; } = 60;

    /// <summary>Most one shot may rise or fall, tee to aim point or aim point to green (ft).</summary>
    public double ShotRiseFeet { get; init; } = 60;

    /// <summary>A tee, aim point or green on ground this steep (%) sits on a cliff edge.</summary>
    public double SteepSitePct { get; init; } = 35;

    /// <summary>A shot crossing at least <see cref="GorgeRunYards"/> of ground this far below both its ends (ft) plays over a gorge.</summary>
    public double GorgeFeet { get; init; } = 60;
    public double GorgeRunYards { get; init; } = 60;

    /// <summary>Play kept this far inside the plot edge (m) leaves room to hide it with planting and hills (Alex: 200 m).</summary>
    public double EdgeSetbackMetres { get; init; } = 200;

    /// <summary>A par 4 or 5 turning this much (°) at its first aim point is a dogleg.</summary>
    public double DoglegDegrees { get; init; } = 10;

    /// <summary>Doglegs are lopsided when more than this share bend one way (with six or more), or this many in a row do.</summary>
    public double DoglegShareMax { get; init; } = 0.7;
    public int DoglegRunMax { get; init; } = 5;

    /// <summary>Largest tee-to-green drop and climb (ft).</summary>
    public double MaxDropFeet { get; init; } = 50;
    public double MaxClimbFeet { get; init; } = 30;
    /// <summary>Whether a tee-to-green height change (ft) climbs past the limit, judged as the whole feet it is shown in: "+30 ft" isn't over 30.</summary>
    public bool ClimbsTooFar(double changeFeet) => Math.Round(changeFeet) > MaxClimbFeet;
    /// <summary>The same for a drop.</summary>
    public bool DropsTooFar(double changeFeet) => Math.Round(-changeFeet) > MaxDropFeet;

    /// <summary>Ground range across the tees, aim points and greens (ft).</summary>
    public double PlotRangeMinFeet { get; init; } = 50;
    public double PlotRangeMaxFeet { get; init; } = 70;

    /// <summary>Internal height range of a built green (ft): flatter reads as under-built, more as extreme.</summary>
    public double GreenReliefMinFeet { get; init; } = 1.5;
    public double GreenReliefMaxFeet { get; init; } = 3;

    /// <summary>Normal green speed range (Stimp).</summary>
    public double StimpMin { get; init; } = 8;
    public double StimpMax { get; init; } = 13;

    /// <summary>Section 7: a two-hole same-par run is narrow under this spread and safe from this spread (yds).</summary>
    public double RunNarrowYards { get; init; } = 40;
    public double RunWideYards { get; init; } = 60;

    // TGC Tours' published minimums.

    /// <summary>Total par allowed.</summary>
    public int ParMin { get; init; } = 69;
    public int ParMax { get; init; } = 74;

    /// <summary>Holes of the same par should span at least this many yards.</summary>
    public double SameParSpreadYards { get; init; } = 30;

    /// <summary>A pin this close to the green's edge (yds) is flagged, to point at pins to count against the three-grid-square minimum in the designer.</summary>
    public double PinEdgeYards { get; init; } = 2;

    /// <summary>A pin with slope this steep (%) within its grid square is flagged: the greens book's red (3.3°).</summary>
    public double PinSteepPct { get; init; } = 5.8;

    // §12 length (card yards, back tee). Provisional.

    /// <summary>Back-tee total seen on passing courses: shown as a range, never judged.</summary>
    public double BackTeeMinYards { get; init; } = 7050;
    public double BackTeeMaxYards { get; init; } = 7600;

    /// <summary>The median par 4 should be at least this long (yds).</summary>
    public double MedianPar4MinYards { get; init; } = 430;

    /// <summary>Par 4s under this length (yds): more than <see cref="MaxShortPar4s"/> warns.</summary>
    public double ShortPar4Yards { get; init; } = 400;
    public int MaxShortPar4s { get; init; } = 3;

    /// <summary>The shortest par 5 should be at least this long (yds).</summary>
    public double ShortestPar5MinYards { get; init; } = 560;

    /// <summary>Card and straight-line yards this far apart (yds) are both shown.</summary>
    public double StraightDiffYards { get; init; } = 15;

    // §12 width, across the built fairway at driver and 3-wood distance. Provisional. The ranges were set
    // in Nov 2026: 25–35 yds at driver distance, 30–50 at 3-wood distance (260–290).
    // Driver distance is the design tee shot above.

    /// <summary>Fairway width at driver distance (yds): narrower or wider at any station warns; shared fairways count.</summary>
    public double DriverWidthMinYards { get; init; } = 25;
    public double DriverWidthMaxYards { get; init; } = 35;

    /// <summary>3-wood distance from the back tee (yds): the lay-up short of the design tee shot.</summary>
    public double ThreeWoodMinYards { get; init; } = 260;
    public double ThreeWoodMaxYards { get; init; } = 290;
    public double ThreeWoodMidYards => (ThreeWoodMinYards + ThreeWoodMaxYards) / 2;

    /// <summary>Fairway width at 3-wood distance (yds): narrower or wider at any station warns.</summary>
    public double ThreeWoodWidthMinYards { get; init; } = 30;
    public double ThreeWoodWidthMaxYards { get; init; } = 50;

    /// <summary>Wider than this at any driver station (yds) needs a written reason on the hole.</summary>
    public double WidthReasonYards { get; init; } = 60;

    /// <summary>Past 200 yds, wide stretches more than this many times the narrow ones warn.</summary>
    public double WidthSteadinessMax { get; init; } = 3;

    /// <summary>Hazards this close (yds) to the line between these distances from the back tee are listed (a prompt only).</summary>
    public double LandingHazardReachYards { get; init; } = 25;
    public double LandingHazardFromYards { get; init; } = 275;
    public double LandingHazardToYards { get; init; } = 360;

    // Notes only.

    /// <summary>Main fairway start from the back tee on par 4s and 5s (yds): shown, never warned.</summary>
    public double FairwayStartMinYards { get; init; } = 150;
    public double FairwayStartMaxYards { get; init; } = 225;

    /// <summary>The main fairway starts where the strip by the line is this wide (yds) and stays so this far (yds).</summary>
    public double FairwayStartWidthYards { get; init; } = 25;
    public double FairwayStartHoldYards { get; init; } = 35;
}
