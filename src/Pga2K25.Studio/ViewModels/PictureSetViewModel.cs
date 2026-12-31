using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.Studio.Services;
using Pga2K25.StrategySheet;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// A hole's 3D pictures inside Studio: a row of them under the build buttons after a build, and one at a time large in
/// place of the Strategy page, with the arrows going round the set.
/// </summary>
/// <param name="load">Reads a picture at a width in pixels (null for its own); null when it can't be read.</param>
public sealed partial class PictureSetViewModel(Func<string, int?, Bitmap?> load) : ObservableObject
{
    /// <summary>The row's pictures are 212 wide on screen; twice that stays sharp on a scaled display.</summary>
    const int RowPixels = 424;

    public PictureSetViewModel() : this(Read) { }

    BuiltSheet? _sheet; int _chosen;

    public ObservableCollection<PictureItem> Items { get; } = [];
    [ObservableProperty] private bool _isLarge;
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private Bitmap? _big;

    public bool HasPictures => Items.Count > 0;
    public string Heading => _sheet is { } s ? $"3D pictures of hole {s.Hole}" : "";
    string Wind => _sheet is { Wind: { } wind } ? $"wind: {wind}" : "calm";
    public string Detail => _sheet is { } s ? $"{Wind} · built {s.BuiltUtc.ToLocalTime():d MMM, HH:mm} · click a picture to see it large" : "";
    PictureItem? Chosen => _chosen < Items.Count ? Items[_chosen] : null;
    public string LargeTitle => Chosen is { } p ? $"Hole {_sheet!.Hole} · {p.Title}" : "";
    public string LargeDetail => HasPictures ? $"picture {_chosen + 1} of {Items.Count} · {Wind} · the arrow keys go to the next one" : "";
    public string? ChosenPath => Chosen?.Path;

    /// <summary>Shows a built set; false when its pictures aren't there any more.</summary>
    public bool Show(BuiltSheet sheet, bool large = false)
    {
        Clear();
        if (!Directory.Exists(sheet.Path)) return false;
        foreach (var path in Directory.EnumerateFiles(sheet.Path, "*.jpg").Where(f => StrategySheetFiles.IsSetPicture(Path.GetFileName(f))).Order(StringComparer.OrdinalIgnoreCase))
            Items.Add(new PictureItem(path, load(path, RowPixels), Open));
        if (Items.Count == 0) return false;
        _sheet = sheet;
        Changed();
        if (large) Open(Items[0]);
        return true;
    }

    public void Clear()
    {
        IsLarge = false; Items.Clear(); _sheet = null; _chosen = 0; Big = null; Message = "";
        Changed();
    }

    void Open(PictureItem item) { Choose(Items.IndexOf(item)); IsLarge = true; }

    void Choose(int index)
    {
        _chosen = (index + Items.Count) % Items.Count; Message = "";
        foreach (var (p, i) in Items.Select((p, i) => (p, i))) p.IsChosen = i == _chosen;
        Big = load(Items[_chosen].Path, null);
        if (Big is null) Message = "This picture couldn't be read. Build it again.";
        Changed();
    }

    void Changed()
    {
        foreach (var name in new[] { nameof(HasPictures), nameof(Heading), nameof(Detail), nameof(LargeTitle), nameof(LargeDetail), nameof(ChosenPath) }) OnPropertyChanged(name);
    }

    [RelayCommand] private void Next() { if (HasPictures) Choose(_chosen + 1); }
    [RelayCommand] private void Previous() { if (HasPictures) Choose(_chosen - 1); }
    [RelayCommand] private void Back() { IsLarge = false; Big = null; }
    [RelayCommand] private void OpenFolder() { if (_sheet is { } s) Message = ShellOpen.Open(s.Path) ?? ""; }
    [RelayCommand] private void ShowFile() { if (ChosenPath is { } path) Message = ShellOpen.Reveal(path) ?? ""; }

    static Bitmap? Read(string path, int? width)
    {
        // From memory, so the file is free to be built again.
        try { using var bytes = new MemoryStream(File.ReadAllBytes(path)); return width is { } w ? Bitmap.DecodeToWidth(bytes, w) : new Bitmap(bytes); }
        catch (Exception ex) { Program.LogCrash(ex); return null; }
    }
}

/// <summary>One picture of the set: "2 Going for it.jpg" is Going for it.</summary>
public sealed partial class PictureItem : ObservableObject
{
    public PictureItem(string path, Bitmap? small, Action<PictureItem> open) { Path = path; Small = small; OpenCommand = new RelayCommand(() => open(this)); }

    public string Path { get; }
    public string Title => System.IO.Path.GetFileNameWithoutExtension(Path)[2..];
    public Bitmap? Small { get; }
    [ObservableProperty] private bool _isChosen;
    public IRelayCommand OpenCommand { get; }
}
