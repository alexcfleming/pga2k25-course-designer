using System.Collections.Concurrent;
using System.Text.Json;
using Pga2K25.CourseFormat;
using Pga2K25.Readiness;
using Severity = Pga2K25.Readiness.Severity;

namespace Pga2K25.Tests;

/// <summary>
/// Fixture courses (samples/fixtures, listed in fixtures.json): a clean course built to pass every readiness check the
/// course file can answer, and copies with one thing changed so one check fails. The manifest records what was built
/// and which holes were touched; how each check should judge it is Studio's, below.
/// </summary>
[Trait("Area", "Readiness")]
public class FixtureTests
{
    public static string FixturesDir => Path.Combine(TestPaths.RepoRoot, "samples", "fixtures");

    public sealed record Fixture(string File, string Variant, string Check, int[] Holes, string Purpose, int[][] Card);
    sealed record Manifest(Fixture[] Fixtures);

    static readonly Lazy<Fixture[]> All = new(() => JsonSerializer.Deserialize<Manifest>(
        File.ReadAllText(Path.Combine(FixturesDir, "fixtures.json")), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!.Fixtures);

    /// <summary>Every fixture's readiness report, worked out side by side on first use (one at a time took 30 s).</summary>
    static readonly Lazy<ConcurrentDictionary<string, ReadinessReport>> Reports = new(() =>
    {
        var reports = new ConcurrentDictionary<string, ReadinessReport>();
        Parallel.ForEach(All.Value.Where(f => f.Check.Length > 0 || f.Variant == "clean"), f =>
            reports[f.File] = ReadinessChecker.Run(CourseFile.Load(Path.Combine(FixturesDir, f.File)).ReadModel()));
        return reports;
    });

    internal static ReadinessReport Report(string file) => Reports.Value[file];

    /// <summary>How each variant's target check should judge it. A variant missing here fails its test.</summary>
    static readonly Dictionary<string, Severity> Expected = new()
    {
        ["short-par4s"] = Severity.Warning,
        ["short-par5"] = Severity.Warning,
        ["par3s-alike"] = Severity.Flag,
        ["par3-pair"] = Severity.Flag,
        ["seventeen"] = Severity.Flag,
        ["fast-greens"] = Severity.Flag,
        ["fringe"] = Severity.Flag,
        ["hills"] = Severity.Flag,
        ["no-tee"] = Severity.Flag,
        ["no-green"] = Severity.Confirm,
        ["shared-green"] = Severity.Flag,
        ["close-aims"] = Severity.Flag,
        ["corridor"] = Severity.Flag,
        ["narrow-fairway"] = Severity.Warning,
        ["wider-landing"] = Severity.Warning,
        ["near-edge"] = Severity.Warning,
        ["long-walk"] = Severity.Warning,
        ["flat-green"] = Severity.Flag,
        ["steep-green"] = Severity.Flag,
        ["climb"] = Severity.Flag,
        ["low-range"] = Severity.Flag,
    };

    public static TheoryData<string> Variants()
    {
        var data = new TheoryData<string>();
        foreach (var f in All.Value.Where(f => f.Check.Length > 0)) data.Add(f.Variant);
        return data;
    }

    static Fixture Get(string variant) => All.Value.Single(f => f.Variant == variant);

    [Fact]
    public void Clean_PassesEveryCheck()
    {
        var report = Report(Get("clean").File);
        var open = report.Checks.Where(c => c.Severity is Severity.Warning or Severity.Flag or Severity.High)
            .Select(c => $"{c.Id} {c.Severity}: {c.Detail}").ToList();
        Assert.True(open.Count == 0, "The clean fixture should pass:\n" + string.Join("\n", open));
    }

    [Fact]
    public void Clean_CardYardsMatchWhatWasBuilt()
    {
        var clean = Get("clean");
        var report = Report(clean.File);
        Assert.Equal(clean.Card.Select(c => (c[0], c[1], c[2])), report.Holes.Select(h => (h.Number, h.Par, h.Yards)));
    }

    [Fact]
    public void EveryVariantHasAnExpectation()
    {
        var missing = All.Value.Where(f => f.Check.Length > 0 && !Expected.ContainsKey(f.Variant)).Select(f => f.Variant).ToList();
        Assert.True(missing.Count == 0, "No expected severity for: " + string.Join(", ", missing));
    }

    [Theory]
    [MemberData(nameof(Variants))]
    public void Variant_FailsItsCheck(string variant)
    {
        var f = Get(variant);
        Assert.True(Expected.TryGetValue(variant, out var severity), $"No expected severity for {variant}.");
        var check = Report(f.File).Check(f.Check) ?? throw new Xunit.Sdk.XunitException($"{variant}: no check {f.Check}");
        Assert.True(check.Severity == severity, $"{variant} ({f.Purpose}): {f.Check} is {check.Severity}, expected {severity}. {check.Detail}");
        foreach (int hole in f.Holes)
            Assert.True(check.Holes.Contains(hole), $"{variant}: {f.Check} should name hole {hole}; it names {string.Join(", ", check.Holes)}. {check.Detail}");
        // The same check passes on the clean course, so this one change is what moved it.
        Assert.Equal(Severity.Pass, Report(Get("clean").File).Check(f.Check)!.Severity);
    }
}
