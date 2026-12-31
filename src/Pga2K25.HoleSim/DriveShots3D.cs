using System.Globalization;
using System.Text;
using Pga2K25.CourseFormat;

namespace Pga2K25.HoleSim;

/// <summary>
/// A drive run's best line as data for the 3D view: the tee, the pin and each kept drive's landing and finish in world
/// metres (game X and Z, as the 3D page uses), each finish tagged with the ground it stopped on. The words on the page
/// (the line, the fairway share, the yards left) come from the same run, so the picture and the numbers agree.
/// </summary>
public static class DriveShots3D
{
    /// <summary>How many balls of each following shot are drawn (its pattern and percentages use them all).</summary>
    public const int NextShown = 160;

    /// <summary>Ground colours for the finish dots, by <see cref="Ground"/> value.</summary>
    public static readonly IReadOnlyList<(Ground Ground, string Name, string Colour)> Kinds =
    [
        (Ground.Native, "Native", "#b9a77e"),
        (Ground.HeavyRough, "Heavy rough", "#8f7a3c"),
        (Ground.Rough, "Rough", "#d0c159"),
        (Ground.Scrub, "Scrub", "#8a5a3a"),
        (Ground.Water, "Water", "#3d8fd6"),
        (Ground.Fairway, "Fairway", "#7fd36b"),
        (Ground.Bunker, "Bunker", "#f3e6b9"),
        (Ground.Green, "Green", "#2f9e56"),
    ];

    /// <param name="next">The shots that follow the drive (<see cref="SpreadShot.AfterDrive"/>), drawn beside it; none = drives only.</param>
    public static string Json(HoleModel hole, GeometryRunResult run, AimResult? aim = null, IReadOnlyList<SpreadShot>? next = null)
    {
        aim ??= run.Best;
        var f = hole.Frame;
        var pin = hole.Pins.FirstOrDefault(p => p.Number == run.Pin)?.World ?? hole.Green;
        static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
        static string S(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        var sb = new StringBuilder();
        sb.Append("{\"hole\":").Append(hole.Number);
        string line = $"best line {aim.Aim:+0;-0;0} yds {(aim.Aim >= 0 ? "right" : "left")} of the aim marker";
        sb.Append(",\"title\":").Append(S($"Hole {hole.Number} · {run.Player.Name} · {(next is { Count: > 0 } ? "best line and the shot in" : line)}"));
        sb.Append(",\"facts\":").Append(S((next is { Count: > 0 } ? $"Driver, {(aim.Aim == 0 ? "at" : $"{Math.Abs(aim.Aim):0} yds {(aim.Aim > 0 ? "right" : "left")} of")} the aim marker: " : "") + $"{aim.Share(Ground.Fairway):P0} fairway · {aim.MeanYardsLeft:0} yds left on average · {aim.MeanSg:+0.000;-0.000} strokes gained · {aim.Samples.Count} of {run.Settings.SamplesPerAim:#,0} drives shown"
            + string.Concat((next ?? []).Select(x => $" · {x.Kind}, {x.Club}: " + (x.Share(Ground.Green) < 0.02 ? $"{x.Share(Ground.Fairway):P0} fairway" : $"{x.Share(Ground.Green):P0} on the green")))
            + (run.Wind.IsCalm ? "" : $" · wind {run.Wind.Label}")));
        sb.Append(",\"tee\":[").Append(N(f.Origin.X)).Append(',').Append(N(f.Origin.Z)).Append(']');
        sb.Append(",\"pin\":[").Append(N(pin.X)).Append(',').Append(N(pin.Z)).Append(']');
        sb.Append(",\"kinds\":[").AppendJoin(',', Kinds.Select(k => $"{{\"name\":{S(k.Name)},\"colour\":{S(k.Colour)}}}")).Append(']');
        sb.Append(",\"flight\":").Append(FlightShape.Json);
        // Where each shot lands: half of them, and the outer edge.
        var zones = new[] { LandingPattern.Of(aim.Samples.Select(s => s.Landing).ToList(), new FramePoint(0, 0)) }.Concat((next ?? []).Select(x => x.Pattern)).OfType<LandingPattern>().Select(z => z.InWorld(f));
        string Row(IEnumerable<double> v) => "[" + string.Join(',', v.Select(N)) + "]";
        sb.Append(",\"zones\":[").AppendJoin(',', zones.Select(z => $"{{\"half\":{Row(z.Half)},\"edge\":{Row(z.Edge)}}}")).Append(']');
        sb.Append(",\"next\":[").AppendJoin(',', (next ?? []).Select(x =>
        {
            var at = f.ToWorld(x.From);
            return $"{{\"from\":{Row([at.X, at.Z])},\"shots\":{Row(x.Balls.Take(NextShown).SelectMany(b => { Vec2 l = f.ToWorld(b.Landing), e = f.ToWorld(b.Finish); return new[] { l.X, l.Z, e.X, e.Z, (double)(int)b.Lie }; }))}}}";
        })).Append(']');
        sb.Append(",\"shots\":[");
        bool first = true;
        foreach (var s in aim.Samples)
        {
            Vec2 l = f.ToWorld(s.Landing), e = f.ToWorld(s.Finish);
            if (!first) sb.Append(',');
            first = false;
            sb.Append(N(l.X)).Append(',').Append(N(l.Z)).Append(',').Append(N(e.X)).Append(',').Append(N(e.Z)).Append(',').Append((int)s.Ground);
        }
        sb.Append("]}");
        return sb.ToString();
    }

    /// <summary>
    /// Graded lines for the 3D view (5.3): each line's kept finishes, coloured by line instead of by ground (each line is
    /// one "kind"). Finishes are all a line keeps, so each shot's landing is drawn at its finish.
    /// </summary>
    public static string JsonLines(HoleModel hole, int pin, string title, IReadOnlyList<(string Letter, IReadOnlyList<FramePoint> Finishes, string Colour)> lines)
    {
        var f = hole.Frame;
        var at = hole.Pins.FirstOrDefault(p => p.Number == pin)?.World ?? hole.Green;
        static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
        static string S(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        var sb = new StringBuilder();
        sb.Append("{\"hole\":").Append(hole.Number);
        sb.Append(",\"title\":").Append(S(title));
        sb.Append(",\"facts\":").Append(S(string.Join(" · ", lines.Select(l => $"line {l.Letter}: {l.Finishes.Count} finishes"))));
        sb.Append(",\"tee\":[").Append(N(f.Origin.X)).Append(',').Append(N(f.Origin.Z)).Append(']');
        sb.Append(",\"pin\":[").Append(N(at.X)).Append(',').Append(N(at.Z)).Append(']');
        sb.Append(",\"kinds\":[").AppendJoin(',', lines.Select(l => $"{{\"name\":{S("Line " + l.Letter)},\"colour\":{S(l.Colour)}}}")).Append(']');
        sb.Append(",\"flight\":").Append(FlightShape.Json);
        sb.Append(",\"shots\":[");
        bool first = true;
        foreach (var (line, i) in lines.Select((l, i) => (l, i)))
            foreach (var p in line.Finishes)
            {
                var e = f.ToWorld(p);
                if (!first) sb.Append(',');
                first = false;
                sb.Append(N(e.X)).Append(',').Append(N(e.Z)).Append(',').Append(N(e.X)).Append(',').Append(N(e.Z)).Append(',').Append(i);
            }
        sb.Append("]}");
        return sb.ToString();
    }
}
