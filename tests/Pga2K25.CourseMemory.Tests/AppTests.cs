using System.Security.Cryptography;
using static Pga2K25.CourseMemory.Tests.Edit;

namespace Pga2K25.CourseMemory.Tests;

public sealed class AppTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("course-memory").FullName;
    public void Dispose() => Directory.Delete(_dir, true);
    static (int Code, string Said) Run(params string[] args) { var w = new StringWriter(); return (App.Run(args, w), w.ToString()); }
    string Copy(string name) { string p = Path.Combine(_dir, name); File.Copy(FixturePath, p); return p; }
    static string Hash(string p) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)));

    [Fact]
    public void Ask_WritesAPage_AndLeavesTheCourseFilesAlone()
    {
        string a = Copy("old.course"), b = Copy("new.course"), before = Hash(a), o = Path.Combine(_dir, "out");
        Assert.Equal(0, Run("ask", a, b, "-o", o).Code);
        Assert.Contains("Nothing to ask", File.ReadAllText(Assert.Single(Directory.GetFiles(o, "*.html"))));
        Assert.Equal((before, before), (Hash(a), Hash(b)));
        Assert.Equal(2, Directory.GetFiles(_dir, "*.course", SearchOption.AllDirectories).Length);
    }

    [Fact]
    public void ACourseFileGivenAsTheAnswersFile_IsRefused()
    {
        string a = Copy("old.course"), before = Hash(a);
        var (code, said) = Run("ask", a, a, "--memory", a, "-o", _dir);
        Assert.NotEqual(0, code);
        Assert.Contains("answers", said);
        Assert.Equal(before, Hash(a));
    }

    [Fact]
    public void MakingOf_UsesTheHoleWithMostAnswers()
    {
        string a = Copy("old.course"), m = Path.Combine(_dir, "answers.json");
        Answer On(int hole) => new() { Lead = new() { Hole = hole, Line = "Moved." }, Verdict = Verdicts.OnPurpose };
        new Memory { Answers = [On(1), On(3), On(3)] }.Write(m);
        Assert.Equal(0, Run("making-of", m, a, "-o", _dir).Code);
        Assert.Contains("The making of hole 3", File.ReadAllText(Assert.Single(Directory.GetFiles(_dir, "*.html"))));
    }

    [Theory]
    [InlineData()]
    [InlineData("ask", "only-one.course")]
    [InlineData("ask", "missing1.course", "missing2.course")]
    [InlineData("ask", "a.course", "b.course", "--memory")]
    public void AnythingUnclear_ExplainsItself(params string[] args)
    {
        var (code, said) = Run(args);
        Assert.NotEqual(0, code);
        Assert.NotEmpty(said.Trim());
    }

    [Fact]
    public void AMemoryFileThatIsNamedButMissing_IsReported()
    {
        string a = Copy("old.course");
        var (code, said) = Run("ask", a, a, "--memory", Path.Combine(_dir, "nope.json"), "-o", _dir);
        Assert.NotEqual(0, code);
        Assert.Contains("nope.json", said);
    }
}
