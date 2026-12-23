using System.Text.Json;

namespace Pga2K25.Studio.Services;

public enum BuildOutcome { Built, Skipped, Failed, Cancelled }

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

    /// <summary>Everything asked for was built.</summary>
    public bool Clean => Results.All(r => r.Outcome == BuildOutcome.Built);

    /// <summary>The products that weren't built, for the list under the headline; those a cancel never reached share one line.</summary>
    public IReadOnlyList<BuildResult> Problems
    {
        get
        {
            var list = Results.Where(r => r.Outcome != BuildOutcome.Built && r.Detail != NotStarted).ToList();
            var left = Results.Where(r => r.Detail == NotStarted).ToList();
            if (left.Count > 0) list.Add(new("Not started:", BuildOutcome.Cancelled, string.Join(", ", left.Select(r => r.Product)), 0));
            return list;
        }
    }

    /// <summary>The detail of a product a cancelled build never got to.</summary>
    public const string NotStarted = "Not started.";

    /// <summary>"Yardage book built in 13 s", or "8 built, 1 failed, 2 skipped".</summary>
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
                    _ => $"{r.Product}: nothing was built",
                };
            }
            if (Clean) return $"All {Results.Count} products built in {Took(Seconds)}";
            var parts = new List<string> { $"{Built} built" };
            void Add(BuildOutcome o, string word) { if (Count(o) is > 0 and var n) parts.Add($"{n} {word}"); }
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
    public static BuildSummary Run(IReadOnlyList<ProductDefinition> products, BuildContext context, IProgress<BuildStep>? progress = null)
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
            var watch = System.Diagnostics.Stopwatch.StartNew();
            BuildRecords.Start(context.OutputDir, p.Name);
            try
            {
                p.Build(context with { Log = new StoppableLog(context.Log, Say, context.Cancel) });
                BuildRecords.Finish(context.OutputDir, p.Name);
                results.Add(new(p.Name, BuildOutcome.Built, "", watch.Elapsed.TotalSeconds));
            }
            catch (Exception ex) when (ex is OperationCanceledException || context.Cancel.IsCancellationRequested)
            {
                results.Add(new(p.Name, BuildOutcome.Cancelled, "Stopped part way through, so its pages may be from two builds. Build it again to finish it.", watch.Elapsed.TotalSeconds));
            }
            catch (Exception ex)
            {
                Program.LogCrash(ex);
                results.Add(new(p.Name, BuildOutcome.Failed, Explain(ex), watch.Elapsed.TotalSeconds));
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
public sealed record BuildRecord(DateTime Started, DateTime? Finished);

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

    public static void Start(string dir, string product) => Change(dir, product, _ => new BuildRecord(DateTime.UtcNow, null));

    public static void Finish(string dir, string product) =>
        Change(dir, product, r => new BuildRecord(r?.Started ?? DateTime.UtcNow, DateTime.UtcNow));

    static void Change(string dir, string product, Func<BuildRecord?, BuildRecord> change)
    {
        lock (Gate)
        {
            var all = Load(dir);
            all[product] = change(all.GetValueOrDefault(product));
            try { SafeFile.Write(Path.Combine(dir, FileName), JsonSerializer.Serialize(all, Json)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* a folder that can't be written fails in the build itself */ }
        }
    }
}
