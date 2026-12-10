using System.Globalization;
using Pga2K25.CourseFormat;
using Pga2K25.Maps;
using SkiaSharp;

namespace Pga2K25.Routing;

/// <summary>
/// The routing card: one landscape 11 × 8.5 in PDF page with the routing map, its sequence and scorecard for every tee
/// set, the routing checks (walks, turn, clubhouse, par mix and same-par runs to review) and, when the report has
/// them, the exposure checks, with the sun, crossing and corridor layers on the map.
/// </summary>
public static class RoutingCardExport
{
    const float W = 1100, H = 850;   // page units, 1/100 in
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static void WritePdf(string path, string courseName, CourseLayers layers, HolePool pool, RoutingReport report, IReadOnlyList<string> teeNames, string credit = "")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var stream = File.Create(path);
        using var doc = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
        {
            Title = $"{courseName} — {report.Routing.Name}", Author = credit, Creator = "PGA 2K25 Course Designer",
        });
        var canvas = doc.BeginPage(W * 0.72f, H * 0.72f);
        canvas.Scale(0.72f);
        Draw(canvas, courseName, layers, pool, report, teeNames, credit);
        doc.EndPage();
        doc.Close();
    }

    public static void Draw(SKCanvas canvas, string courseName, CourseLayers layers, HolePool pool, RoutingReport r, IReadOnlyList<string> teeNames, string credit)
    {
        canvas.Clear(SKColors.White);
        var ink = RoutingMap.Ink;
        RoutingMap.Label(canvas, $"{courseName} · {r.Routing.Name}", 40, 52, 22, ink, SKTextAlign.Left, bold: true);
        string outOf = r.Routing.OutOfPlay.Count == 0 ? "" : " · out of play: " + string.Join(", ", r.Routing.OutOfPlay.Select(o => $"{RoutingMap.Ordinal(o.Id)} ({o.Kind})"));
        RoutingMap.Label(canvas, $"Par {r.Par} · {r.YardsTotal.ElementAtOrDefault(r.TeeSet):N0} yds from {TeeName(teeNames, r.TeeSet)}{outOf}", 40, 74, 11, RoutingMap.Grey, SKTextAlign.Left);

        RoutingMap.Draw(canvas, new SKRect(40, 90, 560, 800), layers, pool, r, 0.9f, ExposureLayers.Default);

        // Sequence and scorecard: slot, from club, par, yards per tee set (longest first), walk after.
        float x0 = 580, y = 104, row = 16.5f;
        var sets = Enumerable.Range(0, pool.TeeSets).Reverse().ToList();
        var cols = new List<(string Head, float Width)> { ("Hole", 34), ("Club", 34), ("Par", 28), ("Type", 44) };
        float teeW = Math.Min(52f, (480f - 34 - 34 - 28 - 44 - 44) / Math.Max(1, sets.Count));
        cols.AddRange(sets.Select(s => (TeeName(teeNames, s), teeW)));
        cols.Add(("Walk", 44));
        float x = x0;
        foreach (var (head, width) in cols) { RoutingMap.Label(canvas, head, x + width - 4, y, 8.5f, RoutingMap.Grey, SKTextAlign.Right, bold: true); x += width; }
        y += row;
        void Row(string a, string b, string par, string type, IEnumerable<int> yards, string walk, bool bold, bool moved)
        {
            x = x0;
            var cells = new List<string> { a, b, par, type };
            cells.AddRange(yards.Select(v => v.ToString("N0", Inv)));
            cells.Add(walk);
            for (int i = 0; i < cells.Count; i++)
            {
                RoutingMap.Label(canvas, cells[i], x + cols[i].Width - 4, y, 9.5f, i == 1 && moved ? RoutingMap.Gold : ink, SKTextAlign.Right, bold: bold);
                x += cols[i].Width;
            }
            y += row;
        }
        foreach (var s in r.Slots.Take(9)) Row(s.Slot.ToString(), s.Hole.Id.ToString(), s.Hole.Par.ToString(), TypeLetters(r, s.Hole.Id), sets.Select(s.Hole.YardsAt), s.WalkAfter is { } w ? $"≈{w}" : "", false, s.Moved);
        Row("Out", "", r.ParOut.ToString(), "", sets.Select(t => r.YardsOut[t]), "", true, false);
        foreach (var s in r.Slots.Skip(9)) Row(s.Slot.ToString(), s.Hole.Id.ToString(), s.Hole.Par.ToString(), TypeLetters(r, s.Hole.Id), sets.Select(s.Hole.YardsAt), s.WalkAfter is { } w ? $"≈{w}" : "", false, s.Moved);
        if (r.Slots.Count > 9)
        {
            Row("In", "", r.ParIn.ToString(), "", sets.Select(t => r.YardsIn[t]), "", true, false);
            Row("Total", "", r.Par.ToString(), "", sets.Select(t => r.YardsTotal[t]), "", true, false);
        }

        // Checks.
        y += 10;
        RoutingMap.Label(canvas, "Routing checks", x0, y, 11, ink, SKTextAlign.Left, bold: true);
        y += 16;
        // A check: its label on the left, its value right-aligned; a value too long for the room beside its label
        // carries on in lines under it, right-aligned, rather than running over the label.
        void Check(string label, string value)
        {
            RoutingMap.Label(canvas, label, x0, y, 9, RoutingMap.Grey, SKTextAlign.Left);
            float room = 470 - RoutingMap.Measure(label, 9) - 14;
            // Two lines at most, so the corridor rows on a crowded course still leave the notes clear of the footer.
            var lines = WrapValue(value, room, 470, s => RoutingMap.Measure(s, 9, bold: true), maxLines: 2);
            for (int i = 0; i < lines.Count; i++)
            {
                RoutingMap.Label(canvas, lines[i], x0 + 470, y, 9, ink, SKTextAlign.Right, bold: true);
                y += i < lines.Count - 1 ? 12 : 13;
            }
        }
        foreach (var (label, value) in Checks(r)) Check(label, value);
        if (r.Exposure is { } e)
        {
            y += 6;
            RoutingMap.Label(canvas, "Exposure", x0, y, 11, ink, SKTextAlign.Left, bold: true);
            y += 16;
            foreach (var (label, value) in RoutingExposure.Rows(e)) Check(label, value);
            RoutingMap.Label(canvas, RoutingExposure.SunNote(e), x0, y + 4, 8, RoutingMap.Grey, SKTextAlign.Left);
            y += 12;
        }
        RoutingMap.Label(canvas, "Walks are straight lines from each green to the next back tee.", x0, y + 4, 8, RoutingMap.Grey, SKTextAlign.Left);

        string foot = string.IsNullOrWhiteSpace(credit) ? Attribution.Text : $"{credit.Trim().ToUpperInvariant()} · {Attribution.Text}";
        RoutingMap.Label(canvas, foot, W - 40, H - 24, 8, RoutingMap.Grey, SKTextAlign.Right);
    }

    /// <summary>
    /// A check's value as lines for the card: the first fits in <paramref name="first"/> beside its label, the rest in
    /// <paramref name="rest"/>, breaking after a comma or semicolon (or at spaces when an item is too long). At most
    /// <paramref name="maxLines"/> lines; anything beyond ends the last line with "… and N more".
    /// </summary>
    public static List<string> WrapValue(string value, float first, float rest, Func<string, float> measure, int maxLines = 3)
    {
        if (measure(value) <= first) return [value];
        // Items keep their separator ("4 & 5 (80),"), so a line can end on one.
        var items = System.Text.RegularExpressions.Regex.Split(value, @"(?<=[,;]) ");
        var lines = new List<List<string>>();
        int next = 0;
        while (next < items.Length && lines.Count < maxLines)
        {
            float width = lines.Count == 0 ? first : rest;
            var line = new List<string>();
            while (next < items.Length && (line.Count == 0 ? measure(items[next]) <= width || lines.Count > 0 : measure(string.Join(" ", line) + " " + items[next]) <= width))
                line.Add(items[next++]);
            lines.Add(line);   // empty only for the first line, when not one item fits beside the label
        }
        if (next < items.Length)
        {
            // Make room on the last line for "… and N more", dropping items from its end as needed.
            var last = lines[^1];
            string Tail() => $"… and {items.Length - next} more";
            while (last.Count > 1 && measure(string.Join(" ", last) + " " + Tail()) > rest) { last.RemoveAt(last.Count - 1); next--; }
            last[^1] = last[^1].TrimEnd(',', ';');
            last.Add(Tail());
        }
        return lines.Select(l => string.Join(" ", l)).ToList();
    }

    /// <summary>
    /// The same tee-shot runs as one line: "none", the runs, or, with under half the slots' holes analysed by the hole
    /// simulator, how many are (reported, not judged, as on the Shot variety card).
    /// </summary>
    public static string TypeRunsText(RoutingReport r)
    {
        int n = r.Slots.Count, analysed = r.TypesAnalysed;
        if (analysed * 2 < n || analysed == 0) return $"{analysed} of {n} holes analysed";
        return r.TypeRuns.Count == 0 ? "none" : string.Join("; ", r.TypeRuns.Select(x => $"{x.FromSlot}–{x.ToSlot}: {x.Types}"));
    }

    /// <summary>A pool hole's tee-shot letters, "—" when not analysed or when the report has no tags.</summary>
    public static string TypeLetters(RoutingReport r, int holeId) => r.TeeTypes?.Invoke(holeId)?.Letters ?? "—";

    static string TeeName(IReadOnlyList<string> names, int set) => set < names.Count ? names[set] : $"Tee {set + 1}";

    /// <summary>The checks as label and value, the same rows Studio shows.</summary>
    public static IEnumerable<(string Label, string Value)> Checks(RoutingReport r)
    {
        yield return ("Par (out / in)", $"{r.Par} ({r.ParOut} / {r.ParIn})");
        yield return ("Par 3s / par 5s, out", $"{r.Par3Out} / {r.Par5Out}");
        yield return ("Par 3s / par 5s, in", $"{r.Par3In} / {r.Par5In}");
        yield return ("All walks, summed", $"≈{r.TotalWalk:N0} yds");
        yield return ("Longest walk", r.LongestWalkAfterSlot == 0 ? "—" : $"≈{r.LongestWalk} yds after {r.LongestWalkAfterSlot}");
        yield return ("Turn walk (9th green to 10th tee)", r.TurnWalk is { } t ? $"≈{t} yds" : "—");
        yield return ($"Walks over {RoutingMetrics.LongWalkYards} yds", r.LongWalks.Count == 0 ? "none" : string.Join(", ", r.LongWalks.Select(s => $"after {s.Slot}")));
        string from = r.Clubhouse.FromBuilding ? "clubhouse" : "1st tee";
        yield return ($"9th green to {from}", r.NinthGreenToClubhouse is { } a ? $"≈{a} yds" : "—");
        yield return ($"10th tee to {from}", r.TenthTeeToClubhouse is { } b ? $"≈{b} yds" : "—");
        yield return ($"18th green to {from}", r.LastGreenToClubhouse is { } c ? $"≈{c} yds" : "—");
        yield return ("Same tee-shot runs (Power, back tee)", TypeRunsText(r));
        yield return ("Same-par runs to review", r.Runs.Count == 0 ? "none" : string.Join("; ", r.Runs.Select(x => $"{x.FromSlot}–{x.ToSlot}: {x.Count} par {x.Par}s, {x.SpreadYards} yd spread")));
    }
}
