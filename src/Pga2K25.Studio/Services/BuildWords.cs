using System.Text.RegularExpressions;

namespace Pga2K25.Studio.Services;

/// <summary>A build's log lines in the words the status bar and the build notice use. "Show log" keeps the lines as written.</summary>
public static partial class BuildWords
{
    [GeneratedRegex(@"^\s*\[(INFO|WARN|WARNING|ERROR)\]\s*", RegexOptions.IgnoreCase)] private static partial Regex Tag();
    [GeneratedRegex(@"\b([\d,.]+)((?: \p{L}+)*? \p{L}+)\(s\)")] private static partial Regex Count();

    /// <summary>
    /// The line without its log tag, with "3 page(s)" as "3 pages", and with files in <paramref name="outputDir"/> by
    /// name instead of by their whole path.
    /// </summary>
    public static string Plain(string line, string outputDir)
    {
        string s = Count().Replace(Tag().Replace(line, ""), m => $"{m.Groups[1].Value}{m.Groups[2].Value}{(m.Groups[1].Value == "1" ? "" : "s")}").Trim();
        string dir = outputDir.TrimEnd('/', '\\');
        if (dir.Length == 0) return s;
        return s.Replace(dir + "\\", "", StringComparison.OrdinalIgnoreCase).Replace(dir + "/", "", StringComparison.OrdinalIgnoreCase)
            .Replace(dir, "the output folder", StringComparison.OrdinalIgnoreCase);
    }
}
