using System.Text.RegularExpressions;

namespace Pga2K25.CourseFormat;

public enum PlantKind { Tree, Bush, Grass, Flower }

/// <summary>Trees are drawn darker for conifers than for broadleaf trees, so the two read apart in black and white too.</summary>
public enum TreeForm { Broadleaf, Conifer }

/// <summary>
/// An asset's kind and species, from the folders in its path ("…/SpeedTree8/Trees/Birch_River/Prefabs/…"). Some of what
/// the game files under trees is a bush: <see cref="PlantBook"/> knows which, and a course's plants come through it.
/// </summary>
public sealed record PlantSpecies(string Name, PlantKind Kind, TreeForm Form)
{
    /// <summary>The shape it is drawn in where it stands up (3D view, drone).</summary>
    public PlantLook Look { get; init; } = Kind == PlantKind.Tree ? (Form == TreeForm.Conifer ? PlantLook.Conifer : PlantLook.Broadleaf) : BushLook(Name);

    /// <summary>How tall it stands at size 1, in feet (an estimate unless it was measured in the game).</summary>
    public double HeightFt { get; init; } = Kind == PlantKind.Tree ? StandardFeet(Form == TreeForm.Conifer ? PlantLook.Conifer : PlantLook.Broadleaf) : StandardFeet(PlantLook.Rounded);

    /// <summary>Its height against the shape's usual one: what its size is multiplied by.</summary>
    public double Size => HeightFt / StandardFeet(Look);

    /// <summary>How tall each stand-in shape is drawn at size 1, in feet. Estimates.</summary>
    public static double StandardFeet(PlantLook look) => look switch { PlantLook.Broadleaf => 36, PlantLook.Conifer => 43, _ => 6 };

    static PlantLook BushLook(string name)
    {
        bool Has(params string[] words) => words.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase));
        return Has("Gorse", "Heather", "Nature Pack") ? PlantLook.Spiky : Has("Afghan", "Winter") ? PlantLook.Twiggy : PlantLook.Rounded;
    }

    static readonly string[] Conifers = ["Conifer", "Pine", "Larch", "Cedar", "Spruce", "Fir", "Cypress", "Juniper", "Hemlock", "Redwood", "Sequoia", "Yew"];

    /// <summary>The plant an asset path names, or null for anything that isn't vegetation (props, rocks, walls).</summary>
    public static PlantSpecies? Of(string assetPath)
    {
        var parts = assetPath.Split('/');
        for (int i = 0; i < parts.Length; i++)
        {
            PlantKind? kind = parts[i] switch
            {
                "Trees" => PlantKind.Tree,
                "Bushes" => PlantKind.Bush,
                "Grass" => PlantKind.Grass,
                "Plants" => PlantKind.Flower,
                _ => null,
            };
            // Only foliage and the course generator's detail plants: "Grass" elsewhere could be anything.
            if (kind is not { } k || !(assetPath.Contains("/Foliage/") || assetPath.Contains("/CourseGen/Detail/"))) continue;
            string folder = i + 1 < parts.Length - 1 ? parts[i + 1] : "";
            string name = folder is "" or "Prefabs" ? KindName(k) : Readable(folder);
            var form = k == PlantKind.Tree && Conifers.Any(c => name.Contains(c, StringComparison.OrdinalIgnoreCase)) ? TreeForm.Conifer : TreeForm.Broadleaf;
            return new PlantSpecies(name, k, form);
        }
        return null;
    }

    static string KindName(PlantKind k) => k switch { PlantKind.Tree => "Trees", PlantKind.Bush => "Bushes", PlantKind.Grass => "Grass", _ => "Flowers" };

    /// <summary>"Birch_River" → "Birch River", "AfghanBushes" → "Afghan Bushes".</summary>
    public static string Readable(string folder) =>
        Regex.Replace(folder.Replace('_', ' '), "(?<=[a-z])(?=[A-Z])", " ").Trim();
}
