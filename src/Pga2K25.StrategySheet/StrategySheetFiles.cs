using System.Text.RegularExpressions;
using Pga2K25.HoleSim;

namespace Pga2K25.StrategySheet;

/// <summary>One built strategy sheet on disk: its hole, its wind (null for the calm sheet), where it is, when it was written, and whether it is the Fried Egg version or the 3D picture set (whose path is its folder).</summary>
public sealed record BuiltSheet(int Hole, string? Wind, string Path, DateTime BuiltUtc, bool IsFriedEgg = false, bool IsPictures = false)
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

    /// <summary>The 3D picture set's folder (<c>HNN strategy pictures</c>), numbered pictures inside.</summary>
    public static string PicturesPathFor(string outputDir, int hole, WindSetting wind) =>
        Path.Combine(Folder(outputDir), wind.IsCalm ? $"H{hole:00} strategy pictures" : $"H{hole:00} strategy pictures ({wind.Label})");

    [GeneratedRegex(@"^H(\d{2}) strategy pictures(?: \((.+)\))?$", RegexOptions.IgnoreCase)]
    private static partial Regex PicturesName();
    [GeneratedRegex(@"^\d .+\.jpg$", RegexOptions.IgnoreCase)]
    private static partial Regex SetPictureName();
    /// <summary>Whether a file in the pictures folder is one the set wrote ("2 Going for it.jpg"); anything else there is left alone.</summary>
    public static bool IsSetPicture(string fileName) => SetPictureName().IsMatch(fileName);

    [GeneratedRegex(@"^H(\d{2}) strategy sheet( - Fried Egg)?(?: \((.+)\))?\.pdf$", RegexOptions.IgnoreCase)]
    private static partial Regex SheetName();

    /// <summary>The sheets in the folder, by hole, the calm sheet first and then the wind versions by name, each followed by its Fried Egg sheet and its 3D pictures. Other files are ignored.</summary>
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
        foreach (var path in Directory.EnumerateDirectories(dir))
        {
            var m = PicturesName().Match(Path.GetFileName(path));
            if (!m.Success) continue;
            var pictures = Directory.EnumerateFiles(path, "*.jpg").Where(f => IsSetPicture(Path.GetFileName(f))).Select(File.GetLastWriteTimeUtc).ToList();
            if (pictures.Count > 0) sheets.Add(new BuiltSheet(int.Parse(m.Groups[1].Value), m.Groups[2].Success ? m.Groups[2].Value : null, path, pictures.Max(), IsPictures: true));
        }
        return sheets.OrderBy(s => s.Hole).ThenBy(s => s.IsCalm ? 0 : 1).ThenBy(s => s.Wind, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.IsPictures).ThenBy(s => s.IsFriedEgg).ToList();
    }

    /// <summary>"4 of 18 holes have a sheet", adding the number of PDFs and what else is counted when there are more PDFs than holes.</summary>
    public static string CountText(IReadOnlyCollection<BuiltSheet> sheets, int totalHoles)
    {
        var pdfs = sheets.Where(s => !s.IsPictures).ToList(); int sets = sheets.Count - pdfs.Count;
        int holes = pdfs.Select(s => s.Hole).Distinct().Count();
        string text = $"{holes} of {totalHoles} holes {(holes == 1 ? "has" : "have")} a sheet";
        string pictures = sets == 0 ? "" : $", and {sets} 3D picture set{(sets == 1 ? "" : "s")}";
        if (pdfs.Count == holes) return text + pictures;
        var extras = new List<string>();
        if (pdfs.Any(s => !s.IsCalm)) extras.Add("wind versions");
        if (pdfs.Any(s => s.IsFriedEgg)) extras.Add("Fried Egg sheets");
        return $"{text} ({pdfs.Count} PDFs, counting {string.Join(" and ", extras)}){pictures}";
    }
}
