using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Pga2K25.HoleSim;

/// <summary>
/// <c>Hole Sim/strategy types.json</c> (5.3, D6): per hole, the latest confirmed tee-shot and approach types for each pin
/// and condition, with any D1 exception, the save's hash and the date. A run on the save a hole's entry came from adds
/// to it (a cell for the same pin and condition is replaced); a run on a newer save replaces the entry whole; the Shot variety card and routing check (next stage) show "not analysed" for a hole with
/// no entry or whose hash doesn't match the save.
/// </summary>
public static class StrategyTypesFile
{
    public const string FileName = "strategy types.json";

    public static string PathIn(string outputDir) => Path.Combine(outputDir, "Hole Sim", FileName);

    public static void Write(string path, int hole, int par, string saveHash, DateTime when, IEnumerable<StrategyCell> cells)
    {
        JsonObject root;
        try { root = File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? new JsonObject() : new JsonObject(); }
        catch (JsonException) { root = new JsonObject(); }
        if (root["holes"] is not JsonObject holes) root["holes"] = holes = new JsonObject();
        // An entry from this same save keeps its other cells (the tab's send and a sheet build add to each other); an
        // entry from an older save is replaced whole.
        var kept = new SortedDictionary<(int Pin, string Condition), JsonObject>(Comparer<(int Pin, string Condition)>.Create((x, y) =>
            x.Pin != y.Pin ? x.Pin.CompareTo(y.Pin) : string.CompareOrdinal(x.Condition, y.Condition)));
        if (holes[hole.ToString(CultureInfo.InvariantCulture)] is JsonObject old && (string?)old["save"] == saveHash && old["cells"] is JsonArray oldCells)
            foreach (var o in oldCells.OfType<JsonObject>())
                if (o["pin"] is JsonValue pv && (string?)o["condition"] is { } cid) kept[((int)pv, cid)] = (JsonObject)o.DeepClone();
        foreach (var c in cells.GroupBy(c => (c.Pin, c.Condition.Id)).Select(g => g.Last()).OrderBy(c => c.Pin).ThenBy(c => c.Condition.Id, StringComparer.Ordinal))
        {
            var cell = new JsonObject
            {
                ["pin"] = c.Pin,
                ["condition"] = c.Condition.Id,
                ["label"] = c.Condition.Label,
                ["player"] = c.Condition.PlayerId,
                ["tee"] = c.Condition.TeeIndex,
                ["wind"] = c.Condition.WindKey,
                ["teeShot"] = Types(c.TeeType),
                ["flag"] = c.Flag(LinePricing.ThroughHole).ToString(),
            };
            if (c.NextType is { } n) { cell["next"] = c.NextName; cell["nextShot"] = Types(n); }
            kept[(c.Pin, c.Condition.Id)] = cell;
        }
        var list = new JsonArray(kept.Values.Cast<JsonNode>().ToArray());
        holes[hole.ToString(CultureInfo.InvariantCulture)] = new JsonObject
        {
            ["par"] = par,
            ["save"] = saveHash,
            ["date"] = when.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
            ["cells"] = list,
        };
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    static JsonObject Types(ShotTypeResult r)
    {
        var o = new JsonObject
        {
            ["text"] = r.Text,
            ["judged"] = r.Judged,
            ["types"] = new JsonArray(r.Labels.Select(l => (JsonNode)JsonValue.Create(ShotTypes.Name(l.Type))!).ToArray()),
        };
        if (r.Exception is { } e) o["exception"] = e;
        return o;
    }

    /// <summary>A hole's entry, if it's there and from this save (else null: "not analysed").</summary>
    public static JsonObject? Entry(string path, int hole, string saveHash)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var e = (JsonNode.Parse(File.ReadAllText(path)) as JsonObject)?["holes"]?[hole.ToString(CultureInfo.InvariantCulture)] as JsonObject;
            return e?["save"]?.GetValue<string>() == saveHash ? e : null;
        }
        catch (JsonException) { return null; }
    }
}
