using Pga2K25.StrategySheet;
using Pga2K25.Studio.ViewModels;

namespace Pga2K25.Tests;

/// <summary>A hole's 3D pictures shown inside Studio: the row after a build and one picture large.</summary>
[Trait("Area", "Core")]
public sealed class PictureSetTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "picture-set-" + Guid.NewGuid().ToString("N"), "H10 strategy pictures");
    readonly PictureSetViewModel _set = new((_, _) => null);

    public PictureSetTests()
    {
        Directory.CreateDirectory(_dir);
        foreach (var name in new[] { "2 Going for it.jpg", "1 Laying back.jpg", "3 From above.jpg", "my own.jpg" }) File.WriteAllText(Path.Combine(_dir, name), "");
    }

    public void Dispose() => Directory.Delete(Path.GetDirectoryName(_dir)!, true);

    BuiltSheet Sheet(string? wind = null) => new(10, wind, _dir, new DateTime(2026, 12, 31, 12, 14, 0, DateTimeKind.Local).ToUniversalTime(), IsPictures: true);

    [Fact]
    public void The_row_lists_the_sets_own_pictures_in_order()
    {
        Assert.False(_set.HasPictures);
        _set.Show(Sheet());
        Assert.True(_set.HasPictures); Assert.False(_set.IsLarge);
        Assert.Equal(["Laying back", "Going for it", "From above"], _set.Items.Select(i => i.Title));
        Assert.Equal("3D pictures of hole 10", _set.Heading);
        Assert.StartsWith("calm · built 31 Dec, 12:14", _set.Detail);
        _set.Show(Sheet("H wind from NW")); Assert.StartsWith("wind: H wind from NW · built", _set.Detail);
    }

    [Fact]
    public void A_picture_opens_large_and_the_arrows_go_round_the_set()
    {
        _set.Show(Sheet()); _set.Items[1].OpenCommand.Execute(null);
        Assert.True(_set.IsLarge); Assert.Equal("Hole 10 · Going for it", _set.LargeTitle); Assert.StartsWith("picture 2 of 3 · calm", _set.LargeDetail);
        Assert.Equal([false, true, false], _set.Items.Select(i => i.IsChosen));
        Assert.EndsWith("2 Going for it.jpg", _set.ChosenPath);
        _set.NextCommand.Execute(null); Assert.Equal("Hole 10 · From above", _set.LargeTitle);
        _set.NextCommand.Execute(null); Assert.Equal("Hole 10 · Laying back", _set.LargeTitle);
        _set.PreviousCommand.Execute(null); Assert.Equal("Hole 10 · From above", _set.LargeTitle);
        _set.BackCommand.Execute(null); Assert.False(_set.IsLarge); Assert.True(_set.HasPictures);
    }

    [Fact]
    public void A_set_can_open_large_at_once_and_a_missing_one_says_so()
    {
        _set.Show(Sheet(), large: true); Assert.True(_set.IsLarge); Assert.Equal("Hole 10 · Laying back", _set.LargeTitle);
        _set.Clear(); Assert.False(_set.IsLarge); Assert.False(_set.HasPictures);
        Assert.False(_set.Show(Sheet() with { Path = _dir + " gone" }, large: true)); Assert.False(_set.IsLarge);
    }
}
