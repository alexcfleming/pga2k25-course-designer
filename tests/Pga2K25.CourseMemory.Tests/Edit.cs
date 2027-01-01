using System.Reflection;
using Pga2K25.CourseFormat;
using Pga2K25.CourseMemory;

namespace Pga2K25.CourseMemory.Tests;

/// <summary>
/// Made-up edits to a copy of the three-hole features fixture, held in memory. No course file is written. Hole 1 is a
/// 420-yd par 4 running along +X at Z = -80, so left is +Z; its drawn fairway is 36 m (39 yds) wide.
/// </summary>
static class Edit
{
    public const double Yard = 0.9144;
    public static string Root { get; } = Find();
    static string Find() { var d = new DirectoryInfo(AppContext.BaseDirectory); while (!File.Exists(Path.Combine(d!.FullName, "Pga2K25.sln"))) d = d.Parent; return d.FullName; }
    public static string FixturePath => Path.Combine(Root, "samples", "fixtures", "features.course");
    static readonly Lazy<CourseModel> Course = new(() => CourseFile.Load(FixturePath).ReadModel());
    public static CourseModel Base => Course.Value;

    public static CourseModel With(this CourseModel course, string property, object value)
    {
        var copy = (CourseModel)typeof(object).GetMethod("MemberwiseClone", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(course, null)!;
        typeof(CourseModel).GetProperty(property)!.SetValue(copy, value);
        return copy;
    }

    public static Hole Hole(this CourseModel c, int n) => c.Holes.Single(h => h.Number == n);
    public static CourseModel Change(this CourseModel c, int hole, Func<Hole, Hole> edit) => c.With(nameof(CourseModel.Holes), c.Holes.Select(h => h.Number == hole ? edit(h) : h).ToList());
    public static CourseModel Splines(this CourseModel c, Func<IEnumerable<SurfaceSpline>, IEnumerable<SurfaceSpline>> edit) => c.With(nameof(CourseModel.SurfaceSplines), edit(c.SurfaceSplines).ToList());
    public static CourseModel MoveSpline(this CourseModel c, int index, Vec2 by) => c.EachPoint(index, p => p + by);
    public static CourseModel EachPoint(this CourseModel c, int index, Func<Vec2, Vec2> f) =>
        c.Splines(all => all.Select(s => s.Index != index ? s : s with { Points = s.Points.Select(p => p with { In = f(p.In), Anchor = f(p.Anchor), Out = f(p.Out) }).ToList() }));

    /// <summary>A point on hole 1 or 3, so many yards from the back tee and so many to the left.</summary>
    public static Vec2 Out(int hole, double yards, double left = 0) => Base.Hole(hole).Tees[^1] + new Vec2(yards * Yard, left * Yard);

    /// <summary>A drawn bunker, 14 by 14 yds.</summary>
    public static SurfaceSpline Bunker(Vec2 at, int index = 900, double half = 7 * Yard)
    {
        SplinePoint P(double x, double z) { var q = at + new Vec2(x * half, z * half); return new(q, q, q, 1); }
        return new(index, Surfaces.Bunker, true, 1, [P(-1, -1), P(1, -1), P(1, 1), P(-1, 1)]);
    }
    public static CourseModel AddBunker(this CourseModel c, Vec2 at, int index = 900) => c.Splines(s => s.Append(Bunker(at, index)));

    /// <summary>A painted bunker: a loose cluster of dabs, as the designer's brush leaves it.</summary>
    public static CourseModel PaintBunker(this CourseModel c, Vec2 at) => c.With(nameof(CourseModel.SurfaceBrushes), c.SurfaceBrushes.Concat(
        from x in Enumerable.Range(-1, 3) from z in Enumerable.Range(-1, 3) select new SurfaceBrush(5000 + x * 3 + z, Surfaces.Bunker, 54, at + new Vec2(x * 4, z * 4), 5, 0, 1)).ToList());

    public static CourseModel Raise(this CourseModel c, Vec2 at, double feet, double scale = 20) =>
        c.With(nameof(CourseModel.HeightStamps), c.HeightStamps.Append(new HeightStamp(9999, 1, 0, at, scale, 0, feet * 0.3048)).ToList());

    public static IReadOnlyList<Change> Found(CourseModel before, CourseModel after) => ChangeFinder.Find(before, after).Changes;
}
