using System.Text.Json;
using Pga2K25.CourseFormat;

namespace Pga2K25.CourseMemory;

public static class App
{
    const string Help = """
        course-memory ask <older.course> <newer.course> [--memory answers.json] [-o folder]
            Writes a page with up to three questions about what changed.
        course-memory making-of <answers.json> <save.course> [more saves, oldest first] [--hole N] [-o folder]
            Writes a page with one hole's maps in order and your reasons under them.
        Course files are only ever read.
        """;

    sealed class Problem(string message) : Exception(message);

    public static int Run(string[] args, TextWriter say)
    {
        try
        {
            var (files, options) = Split(args);
            string command = files.FirstOrDefault() ?? "";
            files = files.Skip(1).ToList();
            string folder = options.GetValueOrDefault("-o", ".");
            if (command == "ask" && files.Count == 2) return Ask(files[0], files[1], options.GetValueOrDefault("--memory"), folder, say);
            if (command == "making-of" && files.Count >= 2) return MakingOf(files[0], files.Skip(1).ToList(), options.GetValueOrDefault("--hole"), folder, say);
            say.WriteLine(Help);
            return 1;
        }
        catch (Exception e) when (e is Problem or IOException or UnauthorizedAccessException or InvalidDataException) { say.WriteLine(e.Message); return 1; }
    }

    static (List<string>, Dictionary<string, string>) Split(string[] args)
    {
        var files = new List<string>(); var options = new Dictionary<string, string>();
        for (int i = 0; i < args.Length; i++)
            if (args[i] is "--memory" or "--hole" or "-o") options[args[i]] = i + 1 < args.Length ? args[++i] : throw new Problem($"{args[i]} needs a value after it.");
            else files.Add(args[i]);
        return (files, options);
    }

    static int Ask(string olderPath, string newerPath, string? memoryPath, string folder, TextWriter say)
    {
        var memory = memoryPath is null ? new Memory() : Answers(memoryPath);
        LoadedSave older = Load(olderPath), newer = Load(newerPath);
        if (older.Model.Id != newer.Model.Id && older.Model.Name != newer.Model.Name)
            say.WriteLine($"Check these are the same course: one is {older.Model.Name}, the other {newer.Model.Name}.");
        if (memory.CourseId.Length > 0 && memory.CourseId != newer.Model.Id) say.WriteLine($"Check the answers file: it was saved for {memory.Course}, and this save has a different course id.");
        var found = ChangeFinder.Find(older.Model, newer.Model);
        if (found.Stop.Length > 0) throw new Problem(found.Stop);
        var asked = Ranking.Pick(found.Changes, memory);
        Write(folder, $"{newer.Model.Name} - questions.html", Pages.Ask(older, newer, found, asked, memory), say);
        say.WriteLine($"{found.Changes.Count} changes found, {asked.Count} asked about.");
        foreach (var q in asked) say.WriteLine($"  Hole {q.Lead.Hole}: {q.Ask}  ({q.Why})");
        return 0;
    }

    static int MakingOf(string memoryPath, List<string> savePaths, string? holeText, string folder, TextWriter say)
    {
        var memory = Answers(memoryPath);
        var saves = savePaths.Select(Load).ToList();
        int hole;
        if (holeText is not null) { if (!int.TryParse(holeText, out hole)) throw new Problem($"{holeText} isn't a hole number."); }
        else hole = memory.Answers.GroupBy(a => a.Lead.Hole).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key ?? throw new Problem("The answers file has no answers yet, so there is nothing to tell.");
        if (saves.FirstOrDefault(s => s.Model.Holes.All(h => h.Number != hole)) is { } without) throw new Problem($"{without.File} has no hole {hole}.");
        Write(folder, $"{saves[^1].Model.Name} - making of hole {hole}.html", Pages.MakingOf(memory, saves, hole), say);
        return 0;
    }

    static Memory Answers(string path)
    {
        if (Path.GetExtension(path).Equals(".course", StringComparison.OrdinalIgnoreCase)) throw new Problem($"{path} is a course file, not an answers file.");
        if (!File.Exists(path)) throw new Problem($"No answers file at {path}.");
        try { return Memory.Read(path); } catch (JsonException) { throw new Problem($"{path} can't be read as an answers file."); }
    }

    static LoadedSave Load(string path) => File.Exists(path) ? new(CourseFile.Load(path).ReadModel(), Path.GetFileName(path)) : throw new Problem($"No course file at {path}.");

    static void Write(string folder, string name, string text, TextWriter say)
    {
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, Output.Safe(name));
        Output.Check(path);
        File.WriteAllText(path, text);
        say.WriteLine($"Wrote {path}");
    }
}
