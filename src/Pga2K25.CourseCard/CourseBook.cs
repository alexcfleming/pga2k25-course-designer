using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Pga2K25.CourseFormat;
using Pga2K25.HoleSim;
using Pga2K25.YardageBook;

namespace Pga2K25.CourseCard;

public sealed record CourseBookOptions
{
    public string Credit { get; init; } = "";

    /// <summary>The tee set the notes are written out for, as an index into the tee sets (shortest first); null is the back tee.</summary>
    public int? NotesTee { get; init; }
}

public sealed record CourseBookResult(string MarkdownPath, string JsonPath, IReadOnlyList<HoleFacts> Holes, IReadOnlyList<string> Quality);

/// <summary>
/// The course book: one plain-text Markdown file for the whole course (meta, the scorecard for every tee, and per hole its
/// facts, the designer's notes for one tee, and the Strategy tab's verdicts when they're from this save), plus the hole
/// facts as JSON for the other products. Read-only: it reads the course file, Holes.json, Place.json and
/// Hole Sim/strategy types.json from the output folder, and writes two files beside them.
/// </summary>
public static class CourseBookBuilder
{
    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static CourseBookResult Build(string coursePath, string outputDir, CourseBookOptions options, IProgress<string>? log = null)
    {
        var holesFile = CourseHolesFile.Load(outputDir);
        var place = CoursePlaces.Load(outputDir);
        var course = CourseFile.Load(coursePath).ReadModel();
        course.NotWater = NotWaterMarks.Points(outputDir);
        var layers = Pga2K25.Maps.CourseLayers.From(course);
        var water = course.HasWater ? Pga2K25.GreensBook.WaterTracer.Trace(course, new YardageOptions().Terrain) : null;
        var yardage = new YardageOptions { Holes = holesFile, Credit = options.Credit };
        double aspect = YardagePageRenderer.MapRect.Width / YardagePageRenderer.MapRect.Height;

        var analyses = new List<HoleAnalysis>();
        var facts = new List<HoleFacts>();
        foreach (var h in course.Holes.OrderBy(h => h.Number))
        {
            var a = HoleAnalysis.Analyze(course, layers, h, yardage, aspect, water);
            analyses.Add(a);
            facts.Add(HoleFacts.From(a, holesFile.NameOf(h.Number)));
            log?.Report($"Hole {h.Number,2}: facts measured.");
        }

        string hash = FileStamp.Read(coursePath).Sha256;
        string strategyPath = StrategyTypesFile.PathIn(outputDir);
        var quality = new List<string>();
        string md = Markdown(course, place, holesFile, options, analyses, facts, strategyPath, hash, quality);

        Directory.CreateDirectory(outputDir);
        string baseName = string.Concat((string.IsNullOrWhiteSpace(course.Name) ? Path.GetFileNameWithoutExtension(coursePath) : course.Name)
            .Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
        string mdPath = Path.Combine(outputDir, $"{baseName} - Course Book.md");
        string jsonPath = Path.Combine(outputDir, $"{baseName} - Hole Facts.json");
        File.WriteAllText(mdPath, md, new UTF8Encoding(false));
        File.WriteAllText(jsonPath, JsonSerializer.Serialize(new { course = course.Name, par = facts.Sum(f => f.Par), holes = facts, quality }, Json), new UTF8Encoding(false));
        log?.Report($"Course book: {mdPath}");
        log?.Report($"Hole facts: {jsonPath}");
        return new CourseBookResult(mdPath, jsonPath, facts, quality);
    }

    static string N(int v) => v.ToString("N0", CultureInfo.InvariantCulture);
    static string F(double v) => v.ToString("0", CultureInfo.InvariantCulture);
    static string Signed(double v) => (v >= 0 ? "+" : "−") + Math.Abs(v).ToString("0", CultureInfo.InvariantCulture);

    static string Markdown(CourseModel course, CoursePlace place, CourseHoles holesFile, CourseBookOptions o,
        List<HoleAnalysis> analyses, List<HoleFacts> facts, string strategyPath, string hash, List<string> quality)
    {
        var sb = new StringBuilder();
        string name = string.IsNullOrWhiteSpace(course.Name) ? "Course" : course.Name.Trim();
        var teeNames = TeeNames(holesFile, analyses);
        int teeCount = teeNames.Count;
        int notesTee = o.NotesTee is int nt && nt >= 0 && nt < teeCount ? nt : teeCount - 1;

        sb.AppendLine($"# {name}").AppendLine();
        var meta = new List<string>();
        if (o.Credit.Trim().Length > 0) meta.Add($"Designed by {o.Credit.Trim()}");
        meta.Add($"Par {facts.Sum(f => f.Par)}");
        meta.Add($"{facts.Count} holes");
        if (place.Line.Length > 0) meta.Add(place.Line);
        sb.AppendLine(string.Join(" · ", meta)).AppendLine();
        if (place.Description.Trim().Length > 0) sb.AppendLine(place.Description.Trim()).AppendLine();
        if (place.About.Trim().Length > 0) sb.AppendLine(place.About.Trim()).AppendLine();
        sb.AppendLine("Distances are yards along the line of play from the back tee unless a tee is named; heights are feet. " +
                      $"Notes are written out for the {teeNames[notesTee]} tee.").AppendLine();

        // Scorecard: a row per tee set, shortest first, then par.
        sb.AppendLine("## Scorecard").AppendLine();
        var front = facts.Where(f => f.Hole <= 9).ToList();
        var back = facts.Where(f => f.Hole > 9).ToList();
        var head = new List<string> { "Tee" };
        head.AddRange(front.Select(f => f.Hole.ToString(CultureInfo.InvariantCulture)));
        if (front.Count > 0) head.Add("Out");
        head.AddRange(back.Select(f => f.Hole.ToString(CultureInfo.InvariantCulture)));
        if (back.Count > 0) head.Add("In");
        head.Add("Total");
        sb.AppendLine("| " + string.Join(" | ", head) + " |");
        sb.AppendLine("|" + string.Concat(Enumerable.Repeat("---|", head.Count)));
        string Row(string label, Func<HoleFacts, int?> value)
        {
            var cells = new List<string> { label };
            int? Sum(IEnumerable<HoleFacts> fs) { var v = fs.Select(value).ToList(); return v.Any(x => x is null) ? null : v.Sum(); }
            string C(int? v) => v is int x ? N(x) : "—";
            cells.AddRange(front.Select(f => C(value(f))));
            if (front.Count > 0) cells.Add(C(Sum(front)));
            cells.AddRange(back.Select(f => C(value(f))));
            if (back.Count > 0) cells.Add(C(Sum(back)));
            cells.Add(C(Sum(facts)));
            return "| " + string.Join(" | ", cells) + " |";
        }
        for (int i = 0; i < teeCount; i++)
        {
            int ti = i;
            sb.AppendLine(Row(teeNames[i], f => ti < f.Tees.Count ? f.Tees[ti].Yards : null));
        }
        sb.AppendLine(Row("Par", f => f.Par));
        if (holesFile.HasNames)
        {
            sb.AppendLine();
            foreach (var f in facts.Where(f => f.Name is not null)) sb.AppendLine($"- {f.Hole}. {f.Name}");
        }
        sb.AppendLine();

        sb.AppendLine("## Holes").AppendLine();
        foreach (var f in facts)
        {
            var a = analyses.First(x => x.Hole.Number == f.Hole);
            var entry = holesFile.For(f.Hole);
            sb.AppendLine($"### {f.Hole}{(f.Name is null ? "" : $" · {f.Name}")}").AppendLine();
            sb.AppendLine($"Par {f.Par} · {N(f.Yards)} yds" + (holesFile.TemplateOf(f.Hole) is { } tpl ? $" · {tpl}" : "")).AppendLine();
            sb.AppendLine("- **Tees:** " + string.Join(" · ", f.Tees.Select((t, i) => $"{(i < teeNames.Count ? teeNames[i] : t.Name)} {N(t.Yards)}" +
                                                                                     (t.OffsetYards > 0 ? $" ({N(t.OffsetYards)} forward)" : ""))));
            if (f.Tees.Count > 0)
            {
                var bt = f.Tees[^1];
                sb.Append($"- **Elevation:** from the back tee the hole {bt.Elevation}");
                if (f.Low is { } lo && f.High is { } hi)
                    sb.Append($"; low point {Signed(lo.Feet)} ft at {N(lo.Yards)}, high point {Signed(hi.Feet)} ft at {N(hi.Yards)}");
                sb.AppendLine(".");
                if (f.Tees.Count > 1)
                    sb.AppendLine("  " + string.Join(" · ", f.Tees.Select((t, i) => $"{(i < teeNames.Count ? teeNames[i] : t.Name)}: {t.Elevation}")) + ".");
            }
            if (f.FairwayStartYards is int start)
            {
                sb.Append($"- **Fairway:** starts at {N(start)}");
                if (f.Widths.Count > 0) sb.Append("; widths " + string.Join(", ", f.Widths.Select(w => $"{w.Width} at {w.Yards}")));
                if (f.Narrowest is { } nw && f.Widest is { } ww) sb.Append($"; narrowest {nw.Width} at {N(nw.Yards)}, widest {ww.Width} at {N(ww.Yards)}");
                sb.AppendLine(".");
            }
            else if (f.Par >= 4) sb.AppendLine("- **Fairway:** none of this hole's own on the line of play.");
            if (f.Hazards.Count > 0)
            {
                sb.AppendLine("- **Hazards** (within 40 yds of the line):");
                foreach (var h in f.Hazards)
                    sb.AppendLine($"  - {(h.IsChain ? $"chain of {h.Pieces} {h.Kind}{(h.Kind == "bunker" ? "s" : " pieces")}" : h.Kind)}, " +
                                  $"{(h.CrossesLine ? "crossing the line" : $"{h.Side}, {h.NearestYards} yds off the line")}, {N(h.StartYards)}–{N(h.EndYards)}");
            }
            var carryTees = f.Tees.Select((t, i) => (Name: i < teeNames.Count ? teeNames[i] : t.Name, t.Carries)).Where(x => x.Carries.Count > 0).ToList();
            if (carryTees.Count > 0)
                sb.AppendLine("- **Carries:** " + string.Join("; ", carryTees.Select(x => $"{x.Name} " + string.Join(", ", x.Carries.Select(c => $"{c.Kind} {N(c.CarryYards)}")))));
            if (f.Green is { } g)
                sb.AppendLine($"- **Green:** {g.DepthYards} deep, {g.WidthYards} wide; " +
                              (g.Bunkers == 0 ? "no bunkers within 10 yds." : $"{g.Bunkers} bunker{(g.Bunkers == 1 ? "" : "s")} within 10 yds ({string.Join(", ", g.BunkerSides)})."));

            // The designer's notes, for the chosen tee; every sentence dropped on any tee goes in the quality notes.
            string notes = entry?.Notes ?? "";
            if (notes.Trim().Length > 0)
            {
                int ti = Math.Min(notesTee, f.Tees.Count - 1);
                var rendered = TeeNotes.Render(notes, ti >= 0 ? f.Tees[ti].OffsetYards : 0);
                sb.AppendLine().AppendLine($"**Notes ({teeNames[notesTee]} tee):** {rendered.Text}");
                for (int i = 0; i < f.Tees.Count; i++)
                    foreach (string d in TeeNotes.Render(notes, f.Tees[i].OffsetYards).Dropped)
                        quality.Add($"Hole {f.Hole} notes, {(i < teeNames.Count ? teeNames[i] : f.Tees[i].Name)} tee: left out \"{d}\" (a distance under {TeeNotes.MinYards} yds from that tee).");
                foreach (string u in rendered.Unreadable)
                    quality.Add($"Hole {f.Hole} notes: \"{u}\" isn't a {{t:yards}} distance, so it prints as written.");
            }
            if (entry?.GreenNotes.Trim() is { Length: > 0 } gn) sb.AppendLine().AppendLine($"**Green notes:** {gn}");

            // The Strategy tab's verdicts, from this save only.
            if (StrategyTypesFile.Entry(strategyPath, f.Hole, hash)?["cells"] is JsonArray cells && cells.Count > 0)
            {
                sb.AppendLine().AppendLine("**Strategy** (Hole design simulator, this save):");
                foreach (var c in cells.OfType<JsonObject>())
                {
                    string tee = (string?)c["teeShot"]?["text"] ?? "unclassified";
                    string flag = (string?)c["flag"] ?? "";
                    string next = c["nextShot"]?["text"] is JsonNode nx ? $"; {(string?)c["next"] ?? "next shot"} {(string?)nx}" : "";
                    sb.AppendLine($"- Pin {(int?)c["pin"]}, {(string?)c["label"]}: tee shot {tee}{(flag.Length > 0 ? $" ({Words(flag)})" : "")}{next}");
                }
            }
            else sb.AppendLine().AppendLine("**Strategy:** not analysed on this save.");

            foreach (var t in f.Tees.Select((t, i) => (t, i)).Where(x => x.t.Behind.Count > 0))
                quality.Add($"Hole {f.Hole}: {t.t.Behind.Count} hazard{(t.t.Behind.Count == 1 ? "" : "s")} near the line behind the {(t.i < teeNames.Count ? teeNames[t.i] : t.t.Name)} tee " +
                            $"({string.Join(", ", t.t.Behind.Select(b => $"{b.Kind} {N(b.StartYards)}–{N(b.EndYards)}"))}). Listed, not changed.");
            quality.AddRange(f.Quality.Select(q => $"Hole {f.Hole}: {q}"));
            sb.AppendLine();
        }

        // A par longer than the shortest of the par above it.
        foreach (int par in new[] { 3, 4 })
        {
            var above = facts.Where(x => x.Par == par + 1).ToList();
            if (above.Count == 0) continue;
            var shortest = above.MinBy(x => x.Yards)!;
            foreach (var h in facts.Where(x => x.Par == par && x.Yards > shortest.Yards))
                quality.Add($"Hole {h.Hole}: par {par} at {N(h.Yards)} is longer than par {par + 1} hole {shortest.Hole} ({N(shortest.Yards)}). Listed, not changed.");
        }

        sb.AppendLine("## Data-quality notes").AppendLine();
        if (quality.Count == 0) sb.AppendLine("Nothing to report.");
        foreach (string q in quality) sb.AppendLine($"- {q}");
        return sb.ToString();
    }

    static string Words(string flag) => string.Concat(flag.Select((c, i) => i > 0 && char.IsUpper(c) ? " " + char.ToLowerInvariant(c) : c.ToString()));

    /// <summary>The Holes card's tee names, else the course file's.</summary>
    /// <summary>
    /// The tee sets the notes can be written out for, shortest first, named as the book names them (Holes.json's names,
    /// else T1, T2…), without measuring the holes: the last is the back tee.
    /// </summary>
    public static IReadOnlyList<string> TeeChoices(CourseModel course, CourseHoles holes)
    {
        int count = Math.Max(1, course.Holes.Count == 0 ? 1 : course.Holes.Max(h => h.Tees.Count));
        return Enumerable.Range(0, count).Select(i => holes.Tees.ElementAtOrDefault(i) is { Length: > 0 } n ? n : $"T{i + 1}").ToList();
    }

    static List<string> TeeNames(CourseHoles holes, List<HoleAnalysis> analyses)
    {
        int count = analyses.Count == 0 ? 0 : analyses.Max(a => a.TeeSets.Count);
        var given = holes.Tees;
        return Enumerable.Range(0, count).Select(i =>
            i < given.Count ? given[i] : analyses.FirstOrDefault(a => i < a.TeeSets.Count)?.TeeSets[i].Name ?? $"Tee {i + 1}").ToList();
    }
}
