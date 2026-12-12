using System.Text;
using System.Text.RegularExpressions;

namespace Pga2K25.CourseFormat;

/// <summary>A hole's notes as one tee set reads them, with every sentence left out and why.</summary>
public sealed record TeeNotesResult(string Text, IReadOnlyList<string> Dropped, IReadOnlyList<string> Unreadable);

/// <summary>
/// Hole notes written once, from the back tee, that stay right on every tee set. A distance is written as
/// <c>{t:255}</c>, yards from the back tee; for a tee set that many yards forward it reads <c>round5(255 − offset)</c>.
/// A sentence whose distance comes out under <see cref="MinYards"/> (the hazard is behind or on top of that tee) is
/// left out, except that "from {t:N} to" with that first value gone reads "from the tee to". Tokens that aren't
/// <c>{t:number}</c> are left as written and listed.
/// </summary>
public static partial class TeeNotes
{
    /// <summary>Distances under this many yards from the tee drop their sentence.</summary>
    public const int MinYards = 10;

    [GeneratedRegex(@"\{t:(\d+)\}")]
    private static partial Regex Token();

    [GeneratedRegex(@"\bfrom\s+\{t:(\d+)\}(\s+to\b)", RegexOptions.IgnoreCase)]
    private static partial Regex FromTo();

    [GeneratedRegex(@"\{t:[^}]*\}")]
    private static partial Regex AnyToken();

    /// <summary>Yards rounded to the nearest 5.</summary>
    public static int Round5(double yards) => (int)(Math.Round(yards / 5, MidpointRounding.AwayFromZero) * 5);

    /// <summary>The notes for a tee <paramref name="offsetYards"/> forward of the back tee (0 for the back tee).</summary>
    public static TeeNotesResult Render(string? notes, double offsetYards)
    {
        if (string.IsNullOrWhiteSpace(notes)) return new("", [], []);
        var dropped = new List<string>();
        var unreadable = AnyToken().Matches(notes).Select(m => m.Value).Where(v => !Token().IsMatch(v)).Distinct().ToList();
        var paragraphs = new List<string>();
        foreach (string paragraph in notes.Replace("\r\n", "\n").Split('\n'))
        {
            var kept = new StringBuilder();
            foreach (string sentence in Sentences(paragraph))
            {
                // "from {t:N} to": a first value behind the tee becomes "from the tee to".
                string s = FromTo().Replace(sentence, m => Yards(m.Groups[1].Value, offsetYards) < MinYards ? "from the tee" + m.Groups[2].Value : m.Value);
                bool drop = Token().Matches(s).Any(m => Yards(m.Groups[1].Value, offsetYards) < MinYards);
                if (drop) { dropped.Add(sentence.Trim()); continue; }
                kept.Append(Token().Replace(s, m => Yards(m.Groups[1].Value, offsetYards).ToString()));
            }
            paragraphs.Add(kept.ToString().Trim());
        }
        return new(string.Join("\n", paragraphs).Trim(), dropped, unreadable);
    }

    static int Yards(string fromBack, double offset) => Round5(int.Parse(fromBack) - offset);

    /// <summary>A paragraph's sentences, each with its own trailing space, so they join back as written.</summary>
    static IEnumerable<string> Sentences(string paragraph)
    {
        int start = 0;
        for (int i = 0; i < paragraph.Length; i++)
        {
            if (paragraph[i] is not ('.' or '!' or '?')) continue;
            // A full stop inside a number ("2.5 yds") isn't the end of a sentence.
            if (paragraph[i] == '.' && i + 1 < paragraph.Length && char.IsDigit(paragraph[i + 1])) continue;
            int end = i + 1;
            while (end < paragraph.Length && paragraph[end] is '"' or '\'' or ')') end++;
            if (end < paragraph.Length && !char.IsWhiteSpace(paragraph[end])) continue;
            while (end < paragraph.Length && char.IsWhiteSpace(paragraph[end])) end++;
            yield return paragraph[start..end];
            start = end;
            i = end - 1;
        }
        if (start < paragraph.Length) yield return paragraph[start..];
    }
}
