using System.Reflection;
using Xunit;
using Xunit.Abstractions;

[assembly: TestCollectionOrderer("Pga2K25.Tests.RunFirstOrderer", "Pga2K25.Tests")]

namespace Pga2K25.Tests;

/// <summary>
/// Marks a test class whose longest test sets the full run's finish time (a whole-course play-out or product build of a
/// minute or more alone). Such classes start before the rest, so they don't begin last and run on after everything
/// else has finished. Order changes nothing a test checks.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class RunFirstAttribute(int rank = 1) : Attribute
{
    /// <summary>Lower starts sooner: 0 for the very longest.</summary>
    public int Rank { get; } = rank;
}

/// <summary>Starts <see cref="RunFirstAttribute"/> classes first, then the rest in their usual order.</summary>
public sealed class RunFirstOrderer : ITestCollectionOrderer
{
    const string Prefix = "Test collection for ";

    public IEnumerable<ITestCollection> OrderTestCollections(IEnumerable<ITestCollection> collections)
    {
        var list = collections.ToList();
        return list.Select((c, i) => (c, i, Rank: Rank(c))).OrderBy(x => x.Rank).ThenBy(x => x.i).Select(x => x.c);
    }

    /// <summary>A nested class (a class's tests split to run side by side) takes its outer class's mark.</summary>
    static int Rank(ITestCollection c)
    {
        if (!c.DisplayName.StartsWith(Prefix, StringComparison.Ordinal)) return int.MaxValue;
        for (var type = typeof(RunFirstOrderer).Assembly.GetType(c.DisplayName[Prefix.Length..]); type != null; type = type.DeclaringType)
            if (type.GetCustomAttribute<RunFirstAttribute>() is { } first) return first.Rank;
        return int.MaxValue;
    }
}
