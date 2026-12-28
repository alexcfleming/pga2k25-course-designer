using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.CourseFormat;

namespace Pga2K25.Studio.ViewModels;

/// <summary>One tree or bush item used on the course, as the list offers it.</summary>
public sealed record PlantItem(string Item, int Count, PlantSpecies Species, PlantMark? Mark, bool FiledWithTrees)
{
    public string Name => PlantSpecies.Readable(Item);
    public string Label => $"{Name} · {Count:N0} · {PlantListViewModel.KindWord(Species).ToLowerInvariant()}";
    public override string ToString() => Label;
}

/// <summary>
/// The plant list for the open course: what each tree and bush item is drawn as, and how tall. A change is kept with
/// the app and the course is read again, so every map, view and simulation follows it. The course file isn't touched.
/// </summary>
public partial class PlantListViewModel : ObservableObject
{
    public const string Tree = "Tree", LargeBush = "Large bush", SmallBush = "Small bush";
    static readonly (string Label, PlantLook Look)[] TreeShapes = [("Round-headed", PlantLook.Broadleaf), ("Conifer", PlantLook.Conifer)];
    static readonly (string Label, PlantLook Look)[] BushShapes = [("Rounded", PlantLook.Rounded), ("Spiky, like gorse", PlantLook.Spiky), ("Open and twiggy", PlantLook.Twiggy)];

    readonly CourseModel _course;
    readonly Action _changed;
    bool _loading;

    /// <summary>What the game files with its trees first, since those are the ones to check; then the bushes. Most used first.</summary>
    public IReadOnlyList<PlantItem> Items { get; }
    public bool HasItems => Items.Count > 0;
    public IReadOnlyList<string> Kinds { get; } = [Tree, LargeBush, SmallBush];
    public ObservableCollection<string> Shapes { get; } = [];

    [ObservableProperty] private PlantItem? _selected;
    [ObservableProperty] private string? _kind;
    [ObservableProperty] private string? _shape;
    [ObservableProperty] private string _height = "";
    [ObservableProperty] private bool _measured;
    [ObservableProperty] private bool _thisCourseOnly;
    [ObservableProperty] private string _error = "";
    [ObservableProperty] private string _standing = "";

    public bool HasSelection => Selected is not null;
    public bool HasError => Error.Length > 0;
    partial void OnErrorChanged(string value) => OnPropertyChanged(nameof(HasError));

    /// <summary>The designer has changed this plant, so it can be put back.</summary>
    public bool CanPutBack => Selected is { } s && PlantBook.Current.OwnFor(s.Item, _course.Name, _course.Id) is not null;

    /// <param name="changed">Reads the course again after a change.</param>
    public PlantListViewModel(CourseModel course, Action changed)
    {
        _course = course; _changed = changed;
        var book = PlantBook.Current;
        Items = course.PlacedObjects.Select(o => (o.AssetPath, o.Species, Count: 1))
            .Concat(course.PlacedClusters.Select(c => (c.AssetPath, c.Species, c.Count)))
            .Concat(course.PlacedAreas.Select(a => (a.AssetPath, a.Species, Count: a.EstimatedCount)))
            .Where(p => p.Species is { Kind: PlantKind.Tree or PlantKind.Bush })
            .GroupBy(p => PlantBook.ItemOf(p.AssetPath))
            .Select(g => new PlantItem(g.Key, g.Sum(p => p.Count), g.First().Species!, book.MarkFor(g.Key, course.Name, course.Id),
                PlantSpecies.Of(g.First().AssetPath)?.Kind == PlantKind.Tree))
            .OrderBy(i => i.FiledWithTrees ? 0 : 1).ThenByDescending(i => i.Count).ThenBy(i => i.Item, StringComparer.Ordinal).ToList();
    }

    public static string KindWord(PlantSpecies s) => s.Kind == PlantKind.Tree ? Tree : s.HeightFt < PlantBook.SmallBushFt ? SmallBush : LargeBush;

    partial void OnSelectedChanged(PlantItem? value)
    {
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(CanPutBack));
        Error = "";
        if (value is null) return;
        _loading = true;
        Kind = KindWord(value.Species);
        FillShapes();
        Shape = ShapesFor(Kind).First(s => s.Look == value.Species.Look).Label;
        Height = value.Species.HeightFt.ToString("0.#", CultureInfo.CurrentCulture);
        Measured = value.Mark?.Measured == true;
        ThisCourseOnly = value.Mark?.ForOneCourse == true;
        Standing = value.Mark is not { } m ? "Drawn as the game files it."
            : m.ForOneCourse ? "Set for this course only." : "Set for every course.";
        _loading = false;
    }

    static (string Label, PlantLook Look)[] ShapesFor(string? kind) => kind == Tree ? TreeShapes : BushShapes;

    void FillShapes()
    {
        Shapes.Clear();
        foreach (var (label, _) in ShapesFor(Kind)) Shapes.Add(label);
    }

    partial void OnKindChanged(string? oldValue, string? newValue)
    {
        if (_loading || newValue is null) return;
        string? shape = Shape;
        if ((oldValue == Tree) != (newValue == Tree)) { FillShapes(); shape = Shapes[0]; }
        Shape = shape;
        SetUsualHeight();
    }

    partial void OnShapeChanged(string? value)
    {
        // Round-headed trees and conifers have different usual heights; the bushes share one.
        if (!_loading && value is not null && Kind == Tree) SetUsualHeight();
    }

    void SetUsualHeight()
    {
        if (LookNow is not { } look) return;
        Height = (Kind == SmallBush ? 3 : PlantSpecies.StandardFeet(look)).ToString("0.#", CultureInfo.CurrentCulture);
        Measured = false;
    }

    PlantLook? LookNow => ShapesFor(Kind).Where(s => s.Label == Shape).Select(s => (PlantLook?)s.Look).FirstOrDefault();

    /// <summary>The heights a plant can be given, feet at size 1.</summary>
    const double Shortest = 0.5, Tallest = 200;

    [RelayCommand] private void Save()
    {
        if (Selected is not { } plant || LookNow is not { } look) return;
        if (!double.TryParse(Height, NumberStyles.Float, CultureInfo.CurrentCulture, out double feet) || feet is < Shortest or > Tallest)
        {
            Error = "Give the height in feet, from 0.5 to 200.";
            return;
        }
        var mark = new PlantMark(plant.Item, look, feet, Measured);
        var one = _course.Id.Length > 0 ? mark with { CourseId = _course.Id } : mark with { CourseName = _course.Name };
        if (ThisCourseOnly) { Keep(PlantBook.Current.With(one)); return; }   // what is set for every other course stays set
        var book = PlantBook.Current.Without(one).With(mark);
        // An exception the app ships for this course would still win: here too the plant is what was just chosen.
        if (book.MarkFor(plant.Item, _course.Name, _course.Id) != mark) book = book.With(one);
        Keep(book);
    }

    [RelayCommand] private void PutBack()
    {
        var book = PlantBook.Current;
        if (Selected is { } plant && book.OwnFor(plant.Item, _course.Name, _course.Id) is { } mark) Keep(book.Without(mark));
    }

    void Keep(PlantBook book)
    {
        try { book.Save(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Error = "The plant list couldn't be saved. Close anything that has it open, then save again.";
            return;
        }
        _changed();
    }
}
