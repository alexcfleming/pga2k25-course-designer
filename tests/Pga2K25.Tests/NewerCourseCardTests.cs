using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Pga2K25.CourseFormat;
using Pga2K25.Studio.Services;
using Pga2K25.Studio.ViewModels;

namespace Pga2K25.Tests;

/// <summary>What the Library says about a course saved by a newer game than this Studio has been checked against.</summary>
[Trait("Area", "Core")]
public class NewerCourseCardTests
{
    [Fact]
    public void ACourseFromANewerGame_SaysSo_AndThatTheFileIsUnchanged()
    {
        var entry = ReadSavedAs(CourseModel.NewestKnownSchema + 1);

        Assert.Equal("Saved by a newer version of the game", CourseCardViewModel.MetaOf(entry));
        Assert.Equal("This version of Studio can't read it yet, so it stays closed rather than show you the wrong thing. "
            + "Your course file hasn't been changed. Look for a newer Studio.", entry.Error);
    }

    [Fact]
    public void ADamagedFile_IsNotBlamedOnANewerGame()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "not a course");
            Assert.Equal("Could not read this file", CourseCardViewModel.MetaOf(CourseLibrary.Read(path)));
        }
        finally { File.Delete(path); }
    }

    /// <summary>The clean fixture as the library reads it, saved with another save version.</summary>
    static CourseEntry ReadSavedAs(int schema)
    {
        var desc = (JsonObject)CourseFile.Load(Path.Combine(TestPaths.RepoRoot, "samples", "fixtures", "clean.course")).Description.DeepClone();
        desc["version"] = schema;
        var envelope = new JsonObject { ["binaryData"] = new JsonObject { [CourseFile.DescriptionKey] = Convert.ToBase64String(Zip(desc)) } };
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, Zip(envelope));
            return CourseLibrary.Read(path);
        }
        finally { File.Delete(path); }
    }

    static byte[] Zip(JsonNode node)
    {
        using var packed = new MemoryStream();
        using (var gzip = new GZipStream(packed, CompressionLevel.Fastest))
            gzip.Write([.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(node.ToJsonString())]);
        return packed.ToArray();
    }
}
