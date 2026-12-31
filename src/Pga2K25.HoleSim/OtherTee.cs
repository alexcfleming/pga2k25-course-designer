namespace Pga2K25.HoleSim;

/// <summary>
/// Ground heights made for the hole seen from one tee, read in the frame of the same hole seen from another. A terrain
/// model answers in its own tee's yards right and along, so handing it another tee's points reads the wrong ground.
/// </summary>
public sealed class TerrainFromTee(ITerrainModel model, HoleFrame made, HoleFrame asked) : ITerrainModel
{
    public string Id => model.Id;
    public string Name => model.Name;
    public bool HasRelief => model.HasRelief;

    FramePoint There(FramePoint p) => made.ToFrame(asked.ToWorld(p));

    public double HeightFt(FramePoint p) => model.HeightFt(There(p));

    /// <summary>The slope at the same spot, turned to the asking frame's right and along.</summary>
    public FramePoint Slope(FramePoint p)
    {
        var s = model.Slope(There(p));
        double x = made.Right.X * s.Lat + made.Forward.X * s.Along, z = made.Right.Z * s.Lat + made.Forward.Z * s.Along;
        return new FramePoint(x * asked.Right.X + z * asked.Right.Z, x * asked.Forward.X + z * asked.Forward.Z);
    }

    /// <summary><paramref name="model"/>, made for <paramref name="made"/>, as <paramref name="asked"/> must read it.</summary>
    public static ITerrainModel For(ITerrainModel model, HoleModel made, HoleModel asked) =>
        ReferenceEquals(made.Frame, asked.Frame) || model is FlatTerrain ? model : new TerrainFromTee(model, made.Frame, asked.Frame);
}

public static class OtherTee
{
    /// <summary>
    /// The hole set up at another tee than the chosen one, on the chosen hole's green and ground: what the strategy
    /// table and the strategy sheet grade when a player doesn't play the bar's tee.
    /// </summary>
    public static StrategyHole Build(HoleModel chosen, HoleModel other, ITerrainModel greenTerrain, TerrainUse? terrain, AssumptionSheet sheet, IBaseline baseline,
        double stimp, string? fitCache, IProgress<string>? progress = null, CancellationToken cancel = default)
    {
        var ground = terrain is null ? null : terrain with { Model = TerrainFromTee.For(terrain.Model, chosen, other) };
        var green = GreenSurface.Build(other, TerrainFromTee.For(greenTerrain, chosen, other));
        var (context, _) = ApproachSetup.Build(other, green, ground?.Model, sheet, baseline, stimp, fitCache, progress, cancel, new ShotWind(WindSetting.Calm, other.Frame, sheet.WindEffect()));
        return new StrategyHole { Model = other, Context = context, Sheet = sheet, Ground = context.Ground, Terrain = ground };
    }
}
