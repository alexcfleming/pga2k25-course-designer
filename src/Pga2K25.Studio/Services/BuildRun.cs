using Pga2K25.CourseFormat;
using System.Text.Json;

namespace Pga2K25.Studio.Services;

public enum BuildOutcome { Built, Skipped, Failed, Cancelled, UpToDate }

/// <summary>What happened to one product in a build, and in <paramref name="Detail"/> why it wasn't built.</summary>
public sealed record BuildResult(string Product, BuildOutcome Outcome, string Detail, double Seconds);

/// <summary>Where a build has got to: the product being built (counted from 1), and its latest log line.</summary>
public sealed record BuildStep(int Number, int Total, string Product, string Line);

/// <summary>A finished build: every product asked for, in order, with what became of it.</summary>
public sealed record BuildSummary(IReadOnlyList<BuildResult> Results, double Seconds)
{
    int Count(BuildOutcome o) => Results.Count(r => r.Outcome == o);
    public int Built => Count(BuildOutcome.Built);
    public bool Cancelled => Count(BuildOutcome.Cancelled) > 0;

    /// <summary>Everything asked for was built, or didn't need to be.</summary>
    public bool Clean => Results.All(r => Fine(r.Outcome));
    static bool Fine(BuildOutcome o) => o is BuildOutcome.Built or BuildOutcome.UpToDate;

    /// <summary>The products that weren't built, for the list under the headline; those a cancel never reached share one line.</summary>
    public IReadOnlyList<BuildResult> Problems
    {
        get
        {
            var list = Results.Where(r => !Fine(r.Outcome) && r.Detail != NotStarted).ToList();
            var left = Results.Where(r => r.Detail == NotStarted).ToList();
            if (left.Count > 0) list.Add(new("Not started:", BuildOutcome.Cancelled, string.Join(", ", left.Select(r => r.Product)), 0));
            return list;
        }
    }

    /// <summary>The detail of a product a cancelled build never got to.</summary>
    public const string NotStarted = "Not started.";

    /// <summary>"Yardage book built in 13 s", "8 built, 1 failed, 2 skipped", or "2 built in 40 s, 8 already up to date".</summary>
    public string Headline
    {
        get
        {
            if (Results.Count == 0) return "Nothing to build";
            if (Results.Count == 1)
            {
                var r = Results[0];
                return r.Outcome switch
                {
                    BuildOutcome.Built => $"{r.Product} built in {Took(r.Seconds)}",
                    BuildOutcome.Failed => $"{r.Product} wasn't built",
                    BuildOutcome.Cancelled => $"{r.Product} cancelled",
                    BuildOutcome.UpToDate => $"{r.Product} is already up to date",
                    _ => $"{r.Product}: nothing was built",
                };
            }
            int fresh = Count(BuildOutcome.UpToDate);
            if (Clean)
                return fresh == 0 ? $"All {Results.Count} products built in {Took(Seconds)}"
                    : fresh == Results.Count ? $"All {Results.Count} products are already up to date"
                    : $"{Built} built in {Took(Seconds)}, {fresh} already up to date";
            var parts = new List<string>();
            if (Built > 0 || fresh == 0) parts.Add($"{Built} built");
            void Add(BuildOutcome o, string word) { if (Count(o) is > 0 and var n) parts.Add($"{n} {word}"); }
            Add(BuildOutcome.UpToDate, "already up to date");
            Add(BuildOutcome.Failed, "failed");
            Add(BuildOutcome.Skipped, "skipped");
            Add(BuildOutcome.Cancelled, "cancelled");
            return string.Join(", ", parts);
        }
    }

    public static string Took(double seconds) =>
        seconds < 1 ? "under a second" : seconds < 90 ? $"{seconds:0} s" : $"{(int)seconds / 60} min {(int)seconds % 60} s";
}

/// <summary>
/// Builds products one after another and says truthfully what became of each. A product that fails doesn't stop the
/// rest. Cancelling stops the product being drawn at its next step and leaves out those not started.
/// </summary>
public static class BuildRun
{
    /// <param name="skipUnchanged">Leave alone the products nothing has changed for since they were last built ("Build all").</param>
    public static BuildSummary Run(IReadOnlyList<ProductDefinition> products, BuildContext context, IProgress<BuildStep>? progress = null, bool skipUnchanged = false)
    {
        var results = new List<BuildResult>();
        var all = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < products.Count; i++)
        {
            var p = products[i];
            if (context.Cancel.IsCancellationRequested) { results.Add(new(p.Name, BuildOutcome.Cancelled, BuildSummary.NotStarted, 0)); continue; }
            void Say(string line) => progress?.Report(new BuildStep(i + 1, products.Count, p.Name, line));
            Say("");
            if (p.CantBuild?.Invoke(context.Extras) is { } why)
            {
                context.Log.Report(why);
                results.Add(new(p.Name, BuildOutcome.Skipped, why, 0));
                continue;
            }
            // Taken before drawing starts, so a save or an edit part way through means building again. A build of some of
            // a product's styles leaves the others as they were, so it has no signature.
            string? inputs = context.Styles is null ? BuildInputs.Signature(context, p) : null;
            if (skipUnchanged && inputs is not null && BuildRecords.UpToDate(context, p, inputs))
            {
                context.Log.Report("Nothing has changed since it was last built.");
                results.Add(new(p.Name, BuildOutcome.UpToDate, "", 0));
                continue;
            }
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var before = BuildRecords.PagesNow(context.OutputDir, p);
            BuildRecords.Start(context.OutputDir, p.Name);
            try
            {
                p.Build(context with { Log = new StoppableLog(context.Log, Say, context.Cancel) });
                if (p.StyleNames.Count == 0) BuildRecords.RemoveOld(context.OutputDir, p, before);
                BuildRecords.Finish(context.OutputDir, p, inputs);
                results.Add(new(p.Name, BuildOutcome.Built, "", watch.Elapsed.TotalSeconds));
            }
            catch (Exception ex) when (ex is OperationCanceledException || context.Cancel.IsCancellationRequested)
            {
                results.Add(new(p.Name, BuildOutcome.Cancelled, "Stopped part way through, so its pages may be from two builds. Build it again to finish it.", watch.Elapsed.TotalSeconds));
            }
            catch (Exception ex)
            {
                Program.LogCrash(ex);
                results.Add(new(p.Name, BuildOutcome.Failed, BuildWords.Plain(Explain(ex), context.OutputDir), watch.Elapsed.TotalSeconds));
            }
        }
        return new BuildSummary(results, all.Elapsed.TotalSeconds);
    }

    /// <summary>Why a build failed, in words that say what to do where Studio knows.</summary>
    public static string Explain(Exception ex)
    {
        if (ex is AggregateException { InnerException: { } inner }) return Explain(inner);
        const int SharingViolation = unchecked((int)0x80070020), LockViolation = unchecked((int)0x80070021), DiskFull = unchecked((int)0x80070070);
        return ex switch
        {
            IOException { HResult: SharingViolation or LockViolation } => $"One of its files is open in another program. Close it there, then build again. ({ex.Message})",
            IOException { HResult: DiskFull } => "The disk is full. Free some space, then build again.",
            UnauthorizedAccessException => $"Windows wouldn't let Studio write there. Check the file isn't open or read-only, then build again. ({ex.Message})",
            _ => ex.Message,
        };
    }

    /// <summary>Passes a product's log lines on, and stops the product at its next line once the build is cancelled.</summary>
    sealed class StoppableLog(IProgress<string> log, Action<string> step, CancellationToken cancel) : IProgress<string>
    {
        public void Report(string line)
        {
            cancel.ThrowIfCancellationRequested();
            log.Report(line);
            step(line);
        }
    }
}

/// <summary>When a product's last build started and when it finished; null means it didn't.</summary>
public sealed record BuildRecord(DateTime Started, DateTime? Finished)
{
    /// <summary>What it was drawn from (<see cref="BuildInputs"/>); null when that isn't known.</summary>
    public string? Inputs { get; init; }

    /// <summary>The page and PDF files it left, by name in the product folder.</summary>
    public IReadOnlyList<string> Files { get; init; } = [];
}

/// <summary>
/// Builds.json in a product folder: each product's last build. A build that failed, was cancelled or was cut off by
/// closing the app has no finish time, so its product isn't shown as up to date. Products built before 7.0 or by the
/// command line have no record and go by their files alone, as before.
/// </summary>
public static class BuildRecords
{
    public const string FileName = "Builds.json";
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    static readonly object Gate = new();

    public static Dictionary<string, BuildRecord> Load(string dir)
    {
        try
        {
            string f = Path.Combine(dir, FileName);
            if (File.Exists(f)) return JsonSerializer.Deserialize<Dictionary<string, BuildRecord>>(File.ReadAllText(f), Json) ?? [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { /* no record: the files speak for themselves */ }
        return [];
    }

    public static void Start(string dir, string product) => Change(dir, product, r => new BuildRecord(DateTime.UtcNow, null) { Files = r?.Files ?? [] });

    public static void Finish(string dir, ProductDefinition product, string? inputs) =>
        Change(dir, product.Name, r =>
        {
            var started = r?.Started ?? DateTime.UtcNow;
            var record = new BuildRecord(started, DateTime.UtcNow);
            // Only the files this build wrote: a page left from an earlier one isn't part of it.
            return inputs is null ? record : record with { Inputs = inputs, Files = FilesOf(dir, product, started) };
        });

    /// <summary>
    /// Whether a product was last built from these same inputs, to the end, and its files are still as that build left
    /// them. A course saved again without a change is built again too, so its dot doesn't stay at "older than this save".
    /// </summary>
    public static bool UpToDate(BuildContext context, ProductDefinition product, string inputs)
    {
        string dir = context.OutputDir;
        if (Load(dir).GetValueOrDefault(product.Name) is not { Finished: { } finished, Files.Count: > 0 } r || r.Inputs != inputs) return false;
        if (File.GetLastWriteTimeUtc(context.CoursePath) > r.Started) return false;
        return r.Files.All(f => new FileInfo(Path.Combine(dir, f)) is { Exists: true } file && file.LastWriteTimeUtc <= finished.AddSeconds(2));
    }

    /// <summary>
    /// Deletes the pages an earlier build of the product left that this one no longer draws (a card whose wind rose was
    /// taken off, a hole since removed), so an old page never sits among the new ones. Only files the product is known to
    /// write: its own fixed names for this course, and those its last record lists.
    /// </summary>
    public static void RemoveOld(string dir, ProductDefinition product, IReadOnlyDictionary<string, DateTime> before)
    {
        bool Old(string f) => before.TryGetValue(Path.GetRelativePath(dir, f), out var was) && File.Exists(f) && File.GetLastWriteTimeUtc(f) == was;
        // The course's file stem, from the page just written. With none written there is nothing to compare with.
        string? main = Directory.GetFiles(dir, "*" + product.FileSuffix).Where(f => !Old(f)).MaxBy(File.GetLastWriteTimeUtc);
        if (main is null) return;
        string stem = Path.GetFileName(main)[..^product.FileSuffix.Length];
        var recorded = Load(dir).GetValueOrDefault(product.Name)?.Files ?? [];
        var known = product.Pages.Concat(product.Pdfs).Concat(product.Others).Where(p => !p.Contains('*')).Select(p => string.Format(p, stem))
            .Concat(recorded.Where(f => f.StartsWith(stem + " - ", StringComparison.OrdinalIgnoreCase)));
        foreach (var f in known.Select(f => Path.Combine(dir, f)).Distinct(StringComparer.OrdinalIgnoreCase).Where(Old).ToList())
            try { File.Delete(f); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* open in a viewer: the next build tries again */ }
    }

    /// <summary>The product's files on disk before a build, by name in the product folder, with when each was written.</summary>
    public static Dictionary<string, DateTime> PagesNow(string dir, ProductDefinition product) =>
        !Directory.Exists(dir) ? [] : FilesOf(dir, product, DateTime.MinValue.AddDays(1)).ToDictionary(f => f, f => File.GetLastWriteTimeUtc(Path.Combine(dir, f)), StringComparer.OrdinalIgnoreCase);

    static List<string> FilesOf(string dir, ProductDefinition product, DateTime started)
    {
        var files = new List<string>();
        foreach (var pattern in product.Pages.Concat(product.Pdfs).Concat(product.Others).Append("{0}" + product.FileSuffix).Distinct())
        {
            string rel = string.Format(pattern, "*");
            string folder = rel.EndsWith("/*.png", StringComparison.Ordinal) ? rel[..^"/*.png".Length] : "";
            IEnumerable<string> found = folder.Length == 0 ? Directory.GetFiles(dir, rel)
                : Directory.GetDirectories(dir, folder).SelectMany(d => Directory.GetFiles(d, "*.png"));
            files.AddRange(found.Where(f => File.GetLastWriteTimeUtc(f) >= started.AddSeconds(-2)).Select(f => Path.GetRelativePath(dir, f)));
        }
        return files.Distinct().Order(StringComparer.OrdinalIgnoreCase).ToList();
    }

    static void Change(string dir, string product, Func<BuildRecord?, BuildRecord> change)
    {
        lock (Gate)
        {
            var all = Load(dir);
            all[product] = change(all.GetValueOrDefault(product));
            try { KeptFile.Swap(Path.Combine(dir, FileName), JsonSerializer.Serialize(all, Json)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* a folder that can't be written fails in the build itself */ }
        }
    }
}
