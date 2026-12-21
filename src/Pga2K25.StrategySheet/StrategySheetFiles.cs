using System.Text.RegularExpressions;
using Pga2K25.HoleSim;

namespace Pga2K25.StrategySheet;

/// <summary>One built strategy sheet on disk: its hole, its wind (null for the calm sheet), where it is and when it was written.</summary>
public sealed record BuiltSheet(int Hole, string? Wind, string Path, DateTime BuiltUtc)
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

    /// <summary>6.4.0: the Fried Egg strategy sheet beside it (<c>HNN strategy sheet - Fried Egg.pdf</c>); <see cref="List"/> skips it.</summary>
    public static string FriedEggPathFor(string outputDir, int hole, WindSetting wind) =>
        Path.Combine(Folder(outputDir), wind.IsCalm ? $"H{hole:00} strategy sheet - Fried Egg.pdf" : $"H{hole:00} strategy sheet - Fried Egg ({wind.Label}).pdf");

    [GeneratedRegex(@"^H(\d{2}) strategy sheet(?: \((.+)\))?\.pdf$", RegexOptions.IgnoreCase)]
    private static partial Regex SheetName();

    /// <summary>The sheets in the folder, by hole, the calm sheet first and then the wind versions by name. Other files are ignored.</summary>
    public static List<BuiltSheet> List(string outputDir)
    {
        string dir = Folder(outputDir);
        if (!Directory.Exists(dir)) return [];
        var sheets = new List<BuiltSheet>();
        foreach (var path in Directory.EnumerateFiles(dir, "*.pdf"))
        {
            var m = SheetName().Match(Path.GetFileName(path));
            if (!m.Success) continue;
            string? wind = m.Groups[2].Success ? m.Groups[2].Value : null;
            sheets.Add(new BuiltSheet(int.Parse(m.Groups[1].Value), wind, path, File.GetLastWriteTimeUtc(path)));
        }
        return sheets.OrderBy(s => s.Hole).ThenBy(s => s.IsCalm ? 0 : 1).ThenBy(s => s.Wind, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
