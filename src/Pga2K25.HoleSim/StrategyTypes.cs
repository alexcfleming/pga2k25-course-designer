using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Pga2K25.HoleSim;

/// <summary>One pin's calm tee-shot types for one golfer's tee, as <c>strategy types.json</c> holds them.</summary>
/// <param name="Types">Every type a rule found, first one first; empty when the shot is unclassified.</param>
public sealed record PinShotTypes(int Pin, IReadOnlyList<ShotType> Types, string? Exception);

/// <summary>A hole's tee-shot types for one golfer: each pin's types, in pin order, from the save the file was read against.</summary>
public sealed record HoleShotTypes(int Hole, IReadOnlyList<PinShotTypes> Pins)
{
    /// <summary>The types every pin has (empty when the pins disagree or any pin is unclassified).</summary>
    public IReadOnlySet<ShotType> Shared => Pins.Count == 0 ? new HashSet<ShotType>()
        : Pins.Skip(1).Aggregate(Pins[0].Types.ToHashSet(), (set, p) => { set.IntersectWith(p.Types); return set; });

    /// <summary>The shared types' names in lower case, in type order: the Routing Lab's tag.</summary>
    public IReadOnlyList<string> SharedNames => Shared.Order().Select(x => ShotTypes.Name(x).ToLowerInvariant()).ToList();

    /// <summary>How many pins carry a D1 exception ("penal (exception)", "open (exception)").</summary>
    public int Exceptions => Pins.Count(p => p.Exception is not null);

    /// <summary>A hole's tee-shot types as a letter per pin, the pin's first type (H D P L O, a dot when untyped); "—" when not analysed.</summary>
    public static string Letters(HoleShotTypes? t) => t is null ? "—"
        : string.Concat(t.Pins.Select(p => p.Types.Count == 0 ? "·" : p.Types[0] switch
        {
            ShotType.Heroic => "H", ShotType.Detour => "D", ShotType.Penal => "P", ShotType.LayUp => "L", _ => "O",
        }));
}

/// <summary>
/// The Shot variety card's reading of <c>Hole Sim/strategy types.json</c> (5.3, D6): per hole, the calm tee-shot types
/// each pin was graded with from a given tee, but only from an entry made on the current save. Anything else, a missing
/// file, an old save, no cell for that tee, is "not analysed" (null), never a guessed type.
/// </summary>
public sealed class StrategyTypes
{
    readonly Dictionary<int, JsonArray> _cells;

    StrategyTypes(Dictionary<int, JsonArray> cells) => _cells = cells;

    public static StrategyTypes Empty { get; } = new([]);

    /// <summary>How many holes have an entry from this save.</summary>
    public int Count => _cells.Count;

    /// <summary>Reads the file in <paramref name="outputDir"/> against the course file's current bytes.</summary>
    public static StrategyTypes ForCourse(string outputDir, string coursePath) =>
        File.Exists(coursePath) ? Load(StrategyTypesFile.PathIn(outputDir), FileStamp.Read(coursePath).With(CourseFormat.NotWaterMarks.Points(outputDir)).Sha256) : Empty;

    public static StrategyTypes Load(string path, string saveHash)
    {
        if (!File.Exists(path)) return Empty;
        try
        {
            var holes = (JsonNode.Parse(File.ReadAllText(path)) as JsonObject)?["holes"] as JsonObject;
            var cells = new Dictionary<int, JsonArray>();
            foreach (var (key, node) in holes ?? [])
                if (node is JsonObject e && e["save"]?.GetValue<string>() == saveHash && e["cells"] is JsonArray a
                    && int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out int hole))
                    cells[hole] = a;
            return new StrategyTypes(cells);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) { return Empty; }
    }

    /// <summary>
    /// A hole's calm tee-shot types for <paramref name="playerId"/> playing tee <paramref name="teeIndex"/>, one per pin
    /// graded; null when the hole has no such cells on this save.
    /// </summary>
    public HoleShotTypes? For(int hole, string playerId, int teeIndex)
    {
        if (!_cells.TryGetValue(hole, out var cells)) return null;
        var pins = new SortedDictionary<int, PinShotTypes>();
        foreach (var c in cells.OfType<JsonObject>())
        {
            if ((string?)c["player"] != playerId || (int?)c["tee"] != teeIndex || (string?)c["wind"] != "calm") continue;
            if (c["teeShot"] is not JsonObject shot || (bool?)shot["judged"] != true || c["pin"] is not JsonValue pv) continue;
            int pin = (int)pv;
            var types = (shot["types"] as JsonArray ?? []).Select(t => Parse((string?)t)).OfType<ShotType>().ToList();
            pins[pin] = new PinShotTypes(pin, types, (string?)shot["exception"]);
        }
        return pins.Count == 0 ? null : new HoleShotTypes(hole, pins.Values.ToList());
    }

    static ShotType? Parse(string? name) =>
        Enum.GetValues<ShotType>().Cast<ShotType?>().FirstOrDefault(t => ShotTypes.Name(t!.Value) == name);
}
