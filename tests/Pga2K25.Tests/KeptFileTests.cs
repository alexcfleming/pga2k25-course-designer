using Pga2K25.CourseFormat;
using Pga2K25.Estimate;
using Pga2K25.HoleSim;
using Pga2K25.Readiness;
using Pga2K25.Studio.Services;
using Pga2K25.TeeView;
using Pga2K25.TerrainMap;

namespace Pga2K25.Tests;

/// <summary>What the designer types is never lost to a damaged file: the last good copy comes back and the damaged one is kept (7.8).</summary>
[Trait("Area", "Core")]
public sealed class KeptFileTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("kept-").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    static void CutInHalf(string path) { var b = File.ReadAllBytes(path); File.WriteAllBytes(path, b[..(b.Length / 2)]); }

    string[] SetAside(string file) => Directory.GetFiles(Path.GetDirectoryName(file)!, Path.GetFileName(file) + ".damaged-*");

    static CourseHoles Named(string name) { var h = new CourseHoles { TeeNames = ["Sage", "Heather"] }; h.Entry(1).Name = name; return h; }

    [Fact]
    public void DamagedHoles_ComeBackFromTheLastGoodCopy()
    {
        CourseHolesFile.Save(_dir, Named("Wolf"));
        CourseHolesFile.Save(_dir, Named("Grey Wolf"));
        string path = CourseHolesFile.PathFor(_dir);
        CutInHalf(path);
        var damaged = File.ReadAllBytes(path);

        var back = CourseHolesFile.Load(_dir);

        Assert.Equal(["Sage", "Heather"], back.TeeNames);
        Assert.Equal("Wolf", back.NameOf(1));
        Assert.Equal(damaged, File.ReadAllBytes(Assert.Single(SetAside(path))));
        CourseHolesFile.Save(_dir, back);
        Assert.Single(SetAside(path));
        Assert.Equal("Wolf", CourseHolesFile.Load(_dir).NameOf(1));
    }

    [Fact]
    public void DamagedWithNoCopy_IsSetAsideNotOverwritten()
    {
        CourseHolesFile.Save(_dir, Named("Wolf"));
        string path = CourseHolesFile.PathFor(_dir);
        CutInHalf(path);
        var damaged = File.ReadAllBytes(path);

        Assert.Empty(CourseHolesFile.Load(_dir).TeeNames);
        CourseHolesFile.Save(_dir, Named("New"));

        Assert.Equal(damaged, File.ReadAllBytes(Assert.Single(SetAside(path))));
    }

    [Fact]
    public void Damage_IsReportedOnce_NamingTheFileAndWhetherACopyCameBack()
    {
        CourseHolesFile.Save(_dir, Named("Wolf"));
        CourseHolesFile.Save(_dir, Named("Grey Wolf"));
        string path = CourseHolesFile.PathFor(_dir);
        CutInHalf(path);
        var seen = new List<KeptFileDamage>();
        void On(KeptFileDamage d) { if (d.Path == path) seen.Add(d); }
        KeptFile.Damaged += On;
        try { CourseHolesFile.Load(_dir); CourseHolesFile.Load(_dir); }
        finally { KeptFile.Damaged -= On; }

        var one = Assert.Single(seen);
        Assert.NotNull(one.RestoredFrom);
        Assert.True(File.Exists(one.KeptAs));
    }

    [Fact]
    public void ADamagedFileIsNeverCopiedOverTheGoodCopy()
    {
        string path = Path.Combine(_dir, "a.json");
        KeptFile.Write(path, "[1]");
        KeptFile.Write(path, "[2]");
        File.WriteAllText(path, "[2");
        KeptFile.Write(path, "[3]");
        Assert.Equal("[1]", File.ReadAllText(KeptFile.BackupOf(path)));
        Assert.Equal("[2", File.ReadAllText(Assert.Single(SetAside(path))));
    }

    [Fact]
    public void AMissingFile_StaysMissing_EvenWithACopy()
    {
        CourseHolesFile.Save(_dir, Named("Wolf"));
        CourseHolesFile.Save(_dir, Named("Grey Wolf"));
        File.Delete(CourseHolesFile.PathFor(_dir));
        Assert.Empty(CourseHolesFile.Load(_dir).TeeNames);
    }

    [Theory]
    [InlineData("Place.json")] [InlineData("Logos.json")] [InlineData("NotWater.json")] [InlineData("Notes.json")] [InlineData("Readiness.json")]
    [InlineData("SurfaceNotes.json")] [InlineData("RoutingTest.json")] [InlineData("TeeView.json")] [InlineData("Estimate.json")]
    [InlineData("unit-costs.json")] [InlineData("surface-notes.json")] [InlineData("live checks.json")] [InlineData("session.json")]
    [InlineData("sheet.json")] [InlineData("priors.json")]
    public void EveryFileOfTypedNotes_IsSetAsideWhenDamaged(string which)
    {
        string path = Path.Combine(_dir, which);
        Action load = which switch
        {
            "Place.json" => () => CoursePlaces.Load(_dir),
            "Logos.json" => () => CourseLogosFile.Load(_dir),
            "NotWater.json" => () => NotWaterMarks.Load(_dir),
            "Notes.json" => () => CourseNotes.Load(path),
            "Readiness.json" => () => ReadinessStore.Load(path),
            "SurfaceNotes.json" => () => CourseSurfaceNotes.Load(_dir),
            "surface-notes.json" => () => MaterialNotes.Load(path),
            "RoutingTest.json" => () => RoutingTest.Load(_dir),
            "TeeView.json" => () => TeeViewFile.Load(_dir),
            "Estimate.json" => () => EstimateData.LoadInput(path),
            "unit-costs.json" => () => EstimateData.LoadUserCosts(path),
            "live checks.json" => () => LiveChecks.Load(path, 1),
            "session.json" => () => SessionRecord.LoadOrNew(path, "Test", 1, 4, DateTime.Now),
            "priors.json" => () => AssumptionSheet.Load(path),
            _ => () => HoleSketches.Load(_dir),
        };
        path = which switch
        {
            "Logos.json" => CourseLogosFile.PathFor(_dir), "TeeView.json" => TeeViewFile.PathIn(_dir), "RoutingTest.json" => RoutingTest.PathFor(_dir),
            "sheet.json" => Path.Combine(_dir, HoleSketches.FileName), _ => path,
        };
        File.WriteAllText(path, "{\"half\": [1, 2");
        load();
        Assert.Single(SetAside(path));
        Assert.False(File.Exists(path));
    }
}
