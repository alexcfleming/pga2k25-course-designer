using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;
using Pga2K25.Maps;
using Pga2K25.View3D;

namespace Pga2K25.Overhead;

/// <summary>
/// The overhead playthrough page: a hole, or a run of holes, played from straight above on a topographic map in the
/// Field Guide style, with a height profile that follows the ball. One file, no network, like the drone playthrough's,
/// and saved as an MP4 the same way (<see cref="PlaythroughVideo"/>).
/// </summary>
public static class OverheadBuilder
{
    /// <summary>The page's script object, for <see cref="PlaythroughVideo.ExportAsync"/>.</summary>
    public const string ClipObject = "overheadPlaythrough";

    /// <summary>The credit the cup sound's licence asks for.</summary>
    public const string SoundCredit = "Cup sound: “Drop ball in cup-1” by AGFX, freesound.org, CC BY 4.0";

    public static string Html(CourseModel course, string name, IReadOnlyList<OverheadHole> holes, OverheadOptions options, IProgress<string>? progress = null, CancellationToken cancel = default)
    {
        progress?.Report("Drawing the map…");
        var map = OverheadMap.Build(course, holes, options);
        cancel.ThrowIfCancellationRequested();
        var data = map.Json(holes.Select(h => h.Number).ToHashSet());
        data["course"] = name;
        data["holes"] = new JsonArray(holes.Select(h => (JsonNode)HoleJson(course, name, h, options, map)).ToArray());
        cancel.ThrowIfCancellationRequested();
        string relief = Address(map.ReliefWebp(), "image/webp"), sea = map.SeaWebp() is { } s ? Address(s, "image/webp") : "";
        string title = $"{name}: {HolesText(holes.Select(h => h.Number).ToList())}, overhead playthrough";
        return Text("overhead.html")
            .Replace("{{TITLE}}", WebUtility.HtmlEncode(title)).Replace("{{FOOT}}", WebUtility.HtmlEncode(Foot(name, holes, options)))
            .Replace("{{REGULAR}}", Convert.ToBase64String(Bytes("font.regular"))).Replace("{{ITALIC}}", Convert.ToBase64String(Bytes("font.italic")))
            .Replace("/*{{SCRIPT}}*/", Text("overhead.js").Replace("/*{{SOUNDS}}*/", View3DBuilder.Sounds()))
            .Replace("{{RELIEF}}", relief).Replace("{{SEA}}", sea)
            .Replace("{{DATA}}", data.ToJsonString().Replace("</", "<\\/"));
    }

    /// <summary>"hole 6", "holes 6-9" or "holes 6, 8, 12".</summary>
    public static string HolesText(IReadOnlyList<int> holes) => holes.Count == 1 ? $"hole {holes[0]}"
        : holes.Zip(holes.Skip(1)).All(p => p.Second == p.First + 1) ? $"holes {holes[0]}-{holes[^1]}" : $"holes {string.Join(", ", holes)}";

    /// <summary>What is being shown, whose style it is after, and the credits.</summary>
    static string Foot(string name, IReadOnlyList<OverheadHole> holes, OverheadOptions options)
    {
        var plan = holes[0].Ways[0].Plan;
        string tee = options.TeeIndex is null ? "back tee" : $"tee {plan.Tee}";
        return $"{name}. {(string.IsNullOrWhiteSpace(options.Credit) ? "" : $"Course design by {options.Credit.Trim()}. ")}"
            + $"Shots are the hole simulator’s: {plan.Player}, {tee}, pin {options.Pin}, {plan.Condition}. How high and how long they fly is only a picture. "
            + $"{FieldGuideRenderer.StyleCredit}. {Attribution.Text}. {SoundCredit}.";
    }

    static JsonObject HoleJson(CourseModel course, string name, OverheadHole hole, OverheadOptions options, OverheadMap map)
    {
        var h = course.Holes.First(x => x.Number == hole.Number);
        // The line of play from the tee being played: the file's starts at the back tee.
        IReadOnlyList<Vec2> route = [hole.Tee, .. h.Route.Skip(1)];
        var pin = hole.Pin <= h.Pins.Count ? h.Pins[hole.Pin - 1] : h.Route[^1];
        return new JsonObject
        {
            ["n"] = hole.Number, ["par"] = hole.Par, ["yards"] = hole.TeeYards, ["name"] = options.Names?.NameOf(hole.Number) ?? name,
            ["tee"] = map.Point(hole.Tee), ["tees"] = new JsonArray(h.Tees.Select(t => (JsonNode)map.Point(t)).ToArray()), ["pin"] = map.Point(pin),
            ["route"] = new JsonArray(route.Select(p => (JsonNode)map.Point(p)).ToArray()), ["profile"] = map.Profile(route),
            ["ways"] = new JsonArray(hole.Ways.Select(w => (JsonNode)WayJson(hole, w, pin, map)).ToArray()),
        };
    }

    static JsonObject WayJson(OverheadHole hole, OverheadWay way, Vec2 pin, OverheadMap map) => new()
    {
        ["letter"] = way.Letter, ["title"] = OverheadWords.Title(hole, way), ["text"] = OverheadWords.Text(hole, way),
        ["score"] = way.Plan.ScoreName, ["strokes"] = way.Plan.Strokes, ["expected"] = Math.Round(way.Plan.Expected, 2),
        ["shots"] = new JsonArray(way.Plan.Shots.Select(s => (JsonNode)new JsonObject
        {
            ["kind"] = s.Kind, ["club"] = s.Club, ["from"] = map.Point(s.From), ["land"] = map.Point(s.Land), ["finish"] = map.Point(s.Finish),
            ["on"] = Grounds.Name(s.FinishesOn), ["carry"] = Math.Round(s.CarryYards), ["total"] = Math.Round(s.TotalYards),
            ["left"] = Math.Round(Vec2.Distance(s.Finish, pin) / 0.9144), ["apex"] = Math.Round(s.ApexMetres, 2),
            ["curve"] = new JsonArray(FlightShape.Curve(s.CarryYards).SelectMany(q => q).Select(v => (JsonNode)Math.Round(v, 4)).ToArray()),
        }).ToArray()),
        ["putts"] = new JsonArray(way.Plan.Putts.Select(p => (JsonNode)new JsonObject
        {
            ["path"] = map.Path(p.Path), ["step"] = p.Step, ["holed"] = p.Holed, ["feet"] = Math.Round(p.Feet, 1),
        }).ToArray()),
    };

    /// <summary>Writes the page to <paramref name="path"/> and returns its size in bytes.</summary>
    public static long Write(string path, string html) => PlaythroughBuilder.Write(path, html);

    static string Address(byte[] bytes, string type) => $"data:{type};base64,{Convert.ToBase64String(bytes)}";

    static byte[] Bytes(string resource)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource) ?? throw new InvalidOperationException($"Missing embedded resource {resource}.");
        using var bytes = new MemoryStream(); stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    static string Text(string resource) => Encoding.UTF8.GetString(Bytes(resource)).TrimStart('\uFEFF');
}
