using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Pga2K25.CourseFormat;

namespace Pga2K25.CourseMemory;

/// <summary>A course model with the file it came from.</summary>
public sealed record LoadedSave(CourseModel Model, string File)
{
    public Save Mark => new() { File = File, Hash = Model.SourceHash };
    public string Name => Path.GetFileNameWithoutExtension(File);
}

/// <summary>The two pages. Each is one HTML file with its maps, typeface and script inside it.</summary>
public static class Pages
{
    static readonly (string Value, string Label, string Hint)[] Answers =
        [(Verdicts.OnPurpose, "On purpose", "won't be asked again"), (Verdicts.StillTrying, "Still trying", "comes back next time"), (Verdicts.Oops, "Oops", "goes on the fix list")];
    static readonly string[] Reasons = ["angle", "hide", "wind", "look"];

    public static string Ask(LoadedSave older, LoadedSave newer, FoundChanges found, IReadOnlyList<Question> asked, Memory memory)
    {
        var b = new StringBuilder();
        string course = newer.Model.Name;
        b.Append($"<header><h1>{E(course)}</h1><p class=\"saves\">{E(older.Name)} compared with {E(newer.Name)}</p>");
        b.Append(asked.Count == 0 ? "<p class=\"intro\">Nothing to ask. Every change found between these two saves is already answered, or nothing changed that this tool can see.</p>"
            : $"<p class=\"intro\">{(asked.Count == 1 ? "One change" : $"{Words(asked.Count)} changes")} worth a question, out of {found.Changes.Count} found. Answer the ones you want to.</p>");
        b.Append("</header><main>");

        for (int i = 0; i < asked.Count; i++)
        {
            var q = asked[i];
            var (was, now, key) = HoleMaps.ForQuestion(older.Model, newer.Model, q);
            b.Append($"<section class=\"q\" data-q=\"{i}\" aria-labelledby=\"ask{i}\"><h2>Hole {q.Lead.Hole}</h2><div class=\"maps\">");
            b.Append(Figure(was, "Before", $"Hole {q.Lead.Hole} in {older.Name}")).Append(Figure(now, "After", $"Hole {q.Lead.Hole} in {newer.Name}"));
            b.Append($"</div>{(key.Length > 0 ? $"<p class=\"key\">{E(key)}</p>" : "")}<div class=\"cols\"><div class=\"facts\"><p class=\"line\">{E(q.Lead.Line)}</p>");
            if (q.Also.Count > 0) b.Append($"<ul>{string.Concat(q.Also.Select(a => $"<li>{E(a.Line)}</li>"))}</ul>");
            foreach (string caution in q.Also.Prepend(q.Lead).Select(c => c.Caution).Where(c => c.Length > 0).Distinct()) b.Append($"<p class=\"note\">{E(caution)}</p>");
            b.Append($"<p class=\"note\">{E(q.Why)}</p></div><div class=\"answer\"><p class=\"ask\" id=\"ask{i}\">{E(q.Ask)}</p>");
            if (q.Before is { } said) b.Append($"<p class=\"said\">Last time you said: {E(InBrief(said))}</p>");
            b.Append($"<fieldset class=\"verdicts\"><legend>Your answer</legend>{string.Concat(Answers.Select(a => $"<label><input type=\"radio\" name=\"v{i}\" value=\"{a.Value}\"><span><b>{a.Label}</b><small>{a.Hint}</small></span></label>"))}</fieldset>");
            b.Append($"<fieldset class=\"reasons\"><legend>Because of (any that fit)</legend>{string.Concat(Reasons.Select(r => $"<label><input type=\"checkbox\" value=\"{r}\"><span>{r}</span></label>"))}</fieldset>");
            b.Append($"<label class=\"words\" for=\"w{i}\">In your own words, if you like</label><textarea id=\"w{i}\" data-words rows=\"3\"></textarea>");
            b.Append("<button type=\"button\" class=\"skip\">Skip this one</button></div></div></section>");
        }
        b.Append("</main>");

        if (asked.Count > 0) b.Append("""
            <div class="save"><p id="count" role="status">No answers yet</p><div><button type="button" id="copy" class="plain">Copy answers</button><button type="button" id="save">Save answers</button></div>
            <div id="handover" hidden><label for="text">Copy this text and paste it back to Claude</label><textarea id="text" readonly rows="4"></textarea></div></div>
            """);

        b.Append("<aside>");
        if (memory.FixList is { Count: > 0 } fixes)
            b.Append($"<h2>Fix list</h2><ul>{string.Concat(fixes.Select(f => $"<li>Hole {f.Lead.Hole}: {E(f.Lead.Line)}{(f.Words.Length > 0 ? $" <q>{E(f.Words)}</q>" : "")}</li>"))}</ul>");
        var rest = found.Changes.Where(c => !asked.Any(q => ReferenceEquals(q.Lead, c) || q.Also.Contains(c))).OrderBy(c => c.Hole).ToList();
        if (rest.Count > 0) b.Append($"<details><summary>{rest.Count} other {(rest.Count == 1 ? "change" : "changes")} found, not asked about</summary><ul>{string.Concat(rest.Select(c => $"<li>Hole {c.Hole}: {E(c.Line)}{(memory.Latest(c) is { } a ? $" <em>You said: {E(a.Verdict)}.</em>" : "")}</li>"))}</ul></details>");
        if (found.Notes.Count > 0) b.Append($"<details><summary>{found.Notes.Count} {(found.Notes.Count == 1 ? "thing" : "things")} noted or not measured</summary><ul>{string.Concat(found.Notes.Select(n => $"<li>{E(n)}</li>"))}</ul></details>");
        b.Append("<p class=\"note\">This page reports what differs between the two files. It doesn't measure how a hole plays, what can be seen from where, or what the wind does, so it says nothing about them.</p></aside>");

        var data = new
        {
            memory = new Memory { Course = course, CourseId = newer.Model.Id, Answers = memory.Answers },
            questions = asked.Select(q => new Answer
            {
                Id = q.Lead.Id, Lead = Mark.Of(q.Lead), Also = q.Also.Select(Mark.Of).ToList(), Question = q.Ask, Older = older.Mark, Newer = newer.Mark,
                Follows = q.Before is { } p && p.Id != q.Lead.Id ? p.Id : "",
            }),
            file = $"{Output.Safe(course)} - answers.json",
            draft = $"course-memory {older.Model.SourceHash} {newer.Model.SourceHash}",
        };
        // The serializer writes < as \u003C, so nothing in a course name can end the script element.
        b.Append($"<script type=\"application/json\" id=\"data\">{JsonSerializer.Serialize(data, Memory.Json)}</script><script>{Resource("page.js")}</script>");
        return Shell($"{course}: questions", b.ToString());
    }

    /// <summary>One hole's maps in the order of the saves, each with what was said about the changes that arrived in it.</summary>
    public static string MakingOf(Memory memory, IReadOnlyList<LoadedSave> saves, int hole)
    {
        var last = saves[^1].Model; var h = last.Holes.First(x => x.Number == hole);
        List<Answer> Said(LoadedSave s) => memory.Answers.Where(a => a.Lead.Hole == hole && (a.Newer.Hash.Length > 0 ? a.Newer.Hash == s.Model.SourceHash : a.Newer.File == s.File)).ToList();
        var maps = HoleMaps.ForMakingOf(saves.Select(s => s.Model).ToList(), hole, i => Said(saves[i]).SelectMany(a => a.Also.Prepend(a.Lead)).Select(m => new Vec2(m.X, m.Z)));
        var b = new StringBuilder($"<header><h1>The making of hole {hole}</h1><p class=\"saves\">{E(last.Name)}. Par {h.Par}, {Yards(h)} yards from the back tee.</p></header><main class=\"making\">");
        for (int i = 0; i < saves.Count; i++)
        {
            var s = saves[i]; var then = s.Model.Holes.First(x => x.Number == hole);
            b.Append($"<section>{Figure(maps[i], i == 0 ? "Where it started" : i == saves.Count - 1 ? "Where it is now" : $"Stage {i + 1}", $"Hole {hole} in {s.Name}", $"{s.Name}, {Yards(then)} yards")}");
            var said = Said(s);
            if (said.Count > 0) b.Append("<p class=\"key\">The red mark shows where the change below is.</p>");
            foreach (var a in said)
            {
                b.Append($"<article><p class=\"line\">{E(a.Lead.Line)}</p>{string.Concat(a.Also.Select(m => $"<p class=\"line\">{E(m.Line)}</p>"))}");
                if (a.Words.Length > 0) b.Append($"<blockquote>{E(a.Words)}</blockquote>");
                b.Append($"<p class=\"note\">{E(char.ToUpperInvariant(a.Verdict[0]) + a.Verdict[1..])}{(a.Reasons.Count > 0 ? $", for the {E(string.Join(" and the ", a.Reasons))}" : "")}.</p></article>");
            }
            if (said.Count == 0 && i > 0) b.Append("<p class=\"note\">No reason recorded for this step.</p>");
            b.Append("</section>");
        }
        b.Append("</main>");
        return Shell($"The making of hole {hole}, {last.Name}", b.ToString());
    }

    static string InBrief(Answer a) => $"{a.Verdict}{(a.Reasons.Count > 0 ? $" ({string.Join(", ", a.Reasons)})" : "")}. {a.Words}".Trim();
    static int Yards(Hole h) => (int)Math.Round(h.TeeSetLength(h.Tees.Count - 1) * 1.0936133);
    static string Words(int n) => n switch { 2 => "Two", 3 => "Three", _ => $"{n}" };
    static string E(string s) => WebUtility.HtmlEncode(s);
    static string Figure(byte[] jpeg, string caption, string alt, string small = "") =>
        $"<figure><figcaption>{E(caption)}{(small.Length > 0 ? $" <small>{E(small)}</small>" : "")}</figcaption><img alt=\"{E(alt)}\" src=\"data:image/jpeg;base64,{Convert.ToBase64String(jpeg)}\"></figure>";

    static string Shell(string title, string body)
    {
        static string Face(string file, string style) => Path.Combine(AppContext.BaseDirectory, "fonts", "lora", file) is var p && File.Exists(p)
            ? $"@font-face{{font-family:Lora;font-style:{style};font-weight:400 700;src:url(data:font/ttf;base64,{Convert.ToBase64String(File.ReadAllBytes(p))}) format('truetype')}}" : "";
        return $"<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>{E(title)}</title><style>{Face("Lora[wght].ttf", "normal")}{Face("Lora-Italic[wght].ttf", "italic")}{Resource("page.css")}</style></head><body>{body}<footer>Created using Alex Fleming's Course Designer Studio</footer></body></html>";
    }

    static string Resource(string name)
    {
        var a = Assembly.GetExecutingAssembly();
        using var r = new StreamReader(a.GetManifestResourceStream(a.GetManifestResourceNames().Single(n => n.EndsWith(name)))!);
        return r.ReadToEnd();
    }
}
