using System.Text.RegularExpressions;
using Pga2K25.HoleSim;

namespace Pga2K25.StrategySheet;

/// <summary>One built strategy sheet on disk: its hole, its wind (null for the calm sheet), where it is, when it was written, and whether it is the Fried Egg version.</summary>
public sealed record BuiltSheet(int Hole, string? Wind, string Path, DateTime BuiltUtc, bool IsFriedEgg = false)
{
    public bool IsCalm => Wind is null;
}

/// <summary>
/// Where strategy sheets are saved (<c>Hole Sim/HNN strategy sheet.pdf</c>, the wind version with its wind in
/// brackets), and which ones are there. Building and listing share these names so they can't drift apart.
/// </summary>
public static partial class StrategySheetFiles
{
    public static string Folder(string outputDir) => Path.Combine(outputDir, "Hole Sim");

    public static string PathFor(string outputDir, int hole, WindSetting wind) =>
        Path.Combine(Folder(outputDir), wind.IsCalm ? $"H{hole:00} strategy sheet.pdf" : $"H{hole:00} strategy sheet ({wind.Label}).pdf");

    /// <summary>6.4.0: the Fried Egg strategy sheet beside it (<c>HNN strategy sheet - Fried Egg.pdf</c>).</summary>
    public static string FriedEggPathFor(string outputDir, int hole, WindSetting wind) =>
        Path.Combine(Folder(outputDir), wind.IsCalm ? $"H{hole:00} strategy sheet - Fried Egg.pdf" : $"H{hole:00} strategy sheet - Fried Egg ({wind.Label}).pdf");

    [GeneratedRegex(@"^H(\d{2}) strategy sheet( - Fried Egg)?(?: \((.+)\))?\.pdf$", RegexOptions.IgnoreCase)]
    private static partial Regex SheetName();

    /// <summary>The sheets in the folder, by hole, the calm sheet first and then the wind versions by name, each followed by its Fried Egg sheet. Other files are ignored.</summary>
    public static List<BuiltSheet> List(string outputDir)
    {
        string dir = Folder(outputDir);
        if (!Directory.Exists(dir)) return [];
        var sheets = new List<BuiltSheet>();
        foreach (var path in Directory.EnumerateFiles(dir, "*.pdf"))
        {
            var m = SheetName().Match(Path.GetFileName(path));
            if (!m.Success) continue;
            string? wind = m.Groups[3].Success ? m.Groups[3].Value : null;
            sheets.Add(new BuiltSheet(int.Parse(m.Groups[1].Value), wind, path, File.GetLastWriteTimeUtc(path), m.Groups[2].Success));
        }
        return sheets.OrderBy(s => s.Hole).ThenBy(s => s.IsCalm ? 0 : 1).ThenBy(s => s.Wind, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.IsFriedEgg).ToList();
    }

    /// <summary>"4 of 18 holes have a sheet", adding the number of PDFs and what else is counted when there are more PDFs than holes.</summary>
    public static string CountText(IReadOnlyCollection<BuiltSheet> sheets, int totalHoles)
    {
        int holes = sheets.Select(s => s.Hole).Distinct().Count();
        string text = $"{holes} of {totalHoles} holes {(holes == 1 ? "has" : "have")} a sheet";
        if (sheets.Count == holes) return text;
        var extras = new List<string>();
        if (sheets.Any(s => !s.IsCalm)) extras.Add("wind versions");
        if (sheets.Any(s => s.IsFriedEgg)) extras.Add("Fried Egg sheets");
        return $"{text} ({sheets.Count} PDFs, counting {string.Join(" and ", extras)})";
    }
}
