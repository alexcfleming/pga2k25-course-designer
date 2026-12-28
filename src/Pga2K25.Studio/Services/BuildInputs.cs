using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Pga2K25.CourseCard;
using Pga2K25.Estimate;

namespace Pga2K25.Studio.Services;

/// <summary>
/// Everything a product is drawn from, as one short text: the course file, what has been filled in for the course,
/// its choices, and the app itself. While it stays the same, building again would draw the same pages.
/// </summary>
public static class BuildInputs
{
    /// <summary>The signature, or null when something couldn't be read, in which case the product is always built.</summary>
    public static string? Signature(BuildContext context, ProductDefinition product)
    {
        try
        {
            var text = new StringBuilder();
            text.Append(App.Value).Append('\n');
            Add(text, context.CoursePath);
            foreach (var file in SideFiles(context.OutputDir)) Add(text, file);
            Add(text, EstimateData.UserCostsPath);
            Add(text, CourseFormat.PlantBook.UserPath);
            if (context.Extras.CardConfig is { } config && File.Exists(config))
            {
                Add(text, config);
                if (CourseCardConfig.Load(config).LogoPath is { } logo) Add(text, logo);
            }
            if (product.Name == Products.VarietyProduct) foreach (var other in Products.VarietyOthers(context.Settings, context.CoursePath)) Add(text, other);
            text.Append(context.Settings.Credit).Append('\n').Append(Choices(context.Extras, product));
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString()))).ToLowerInvariant();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException) { return null; }
    }

    /// <summary>What the designer has filled in, kept in the course's product folder. Studio's own records and the products' files don't count.</summary>
    static IEnumerable<string> SideFiles(string dir)
    {
        if (!Directory.Exists(dir)) return [];
        var own = new[] { BuildRecords.FileName, CourseFolders.StampFile };
        var files = Directory.GetFiles(dir, "*.json").Concat(Directory.GetFiles(dir, "*.csv"))
            .Where(f => !own.Contains(Path.GetFileName(f), StringComparer.OrdinalIgnoreCase) && !Path.GetFileName(f).Contains(" - "));
        // The tee-shot types the simulator worked out, which the Shot Variety Card prints.
        files = files.Append(HoleSim.StrategyTypesFile.PathIn(dir));
        string logos = Path.Combine(dir, CourseFormat.CourseLogosFile.Folder);
        if (Directory.Exists(logos)) files = files.Concat(Directory.GetFiles(logos));
        return files.Order(StringComparer.OrdinalIgnoreCase).ToList();
    }

    static void Add(StringBuilder text, string path)
    {
        text.Append(Path.GetFileName(path)).Append(' ');
        if (File.Exists(path))
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            text.Append(Convert.ToHexString(SHA256.HashData(stream)));
        }
        text.Append('\n');
    }

    /// <summary>The course's choices, without the ones that only say which styles of another product are ticked.</summary>
    static string Choices(CourseExtras extras, ProductDefinition product)
    {
        var node = JsonSerializer.SerializeToNode(extras)!.AsObject();
        node.Remove(nameof(CourseExtras.Id));
        node.Remove(nameof(CourseExtras.Stage));
        if (!product.StyleNames.SequenceEqual(Products.IllustrationNames)) node.Remove(nameof(CourseExtras.IllustrationLooks));
        if (!product.StyleNames.SequenceEqual(Products.ScorecardNames)) node.Remove(nameof(CourseExtras.ScorecardThemes));
        return node.ToJsonString();
    }

    /// <summary>This build of the app: the identity of each of its own libraries, so any new version draws everything afresh.</summary>
    static readonly Lazy<string> App = new(() =>
    {
        var seen = new SortedDictionary<string, string>(StringComparer.Ordinal);
        void Visit(Assembly a)
        {
            if (!seen.TryAdd(a.GetName().Name!, a.ManifestModule.ModuleVersionId.ToString("N"))) return;
            foreach (var r in a.GetReferencedAssemblies().Where(r => r.Name!.StartsWith("Pga2K25.", StringComparison.Ordinal))) Visit(Assembly.Load(r));
        }
        Visit(typeof(BuildInputs).Assembly);
        return string.Join(' ', seen.Values);
    });
}
