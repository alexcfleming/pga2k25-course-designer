using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.CourseCard;
using Pga2K25.Studio.Services;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// The other courses the Course variety page sets beside the open one. They are picked from the library or as files, and
/// kept in the app's settings, so the same ones are there for every course.
/// </summary>
public sealed partial class BesideCoursesViewModel : ObservableObject
{
    readonly StudioSettings _settings;
    readonly string _mine;
    readonly Action _save;
    IReadOnlyList<CourseEntry> _library = [];

    public ObservableCollection<BesideCourseViewModel> Picked { get; } = [];
    /// <summary>The library's courses that aren't picked yet.</summary>
    public ObservableCollection<CourseChoiceViewModel> Choices { get; } = [];
    public bool CanAdd => Picked.Count < CourseVarietyBuilder.MostOthers;
    [ObservableProperty] private string _hint = "";
    bool _changed;

    public BesideCoursesViewModel(StudioSettings settings, string coursePath, Action save)
    {
        (_settings, _mine, _save) = (settings, coursePath, save);
        Refresh();
    }

    public void ShowLibrary(IReadOnlyList<CourseEntry> library)
    {
        _library = library;
        Refresh();
    }

    static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    public void Add(string path)
    {
        if (!CanAdd || Same(path, _mine) || _settings.VarietyCourses.Any(p => Same(p, path))) return;
        _settings.VarietyCourses.Add(path);
        Changed();
    }

    void Remove(string path)
    {
        _settings.VarietyCourses.RemoveAll(p => Same(p, path));
        Changed();
    }

    void Changed()
    {
        _changed = true;
        _save();
        Refresh();
    }

    void Refresh()
    {
        string NameOf(string path) => _library.FirstOrDefault(e => Same(e.Path, path))?.Name ?? Path.GetFileNameWithoutExtension(path);
        Picked.Clear();
        foreach (string p in _settings.VarietyCourses.Where(p => !Same(p, _mine))) Picked.Add(new(p, NameOf(p), () => Remove(p)));
        Choices.Clear();
        foreach (var e in _library.Where(e => e.Holes > 0 && !Same(e.Path, _mine) && !Picked.Any(p => Same(p.Path, e.Path))))
            Choices.Add(new(e.Name, $"{e.Holes} holes, saved {e.Saved:d MMM yyyy}", () => Add(e.Path)));
        Hint = _changed ? "Shown the next time you build it." : Picked.Count == 0 ? "Add courses you know play well, and see how this one compares." : "";
        OnPropertyChanged(nameof(CanAdd));
    }
}

/// <summary>A course set beside the open one.</summary>
public sealed partial class BesideCourseViewModel(string path, string name, Action remove) : ObservableObject
{
    public string Path { get; } = path;
    public string Name { get; } = name;
    public string RemoveName => $"Leave out {Name}";
    [RelayCommand] private void Remove() => remove();
}

/// <summary>A course in the list to pick from.</summary>
public sealed partial class CourseChoiceViewModel(string name, string detail, Action pick) : ObservableObject
{
    public string Name { get; } = name;
    public string Detail { get; } = detail;
    [RelayCommand] private void Pick() => pick();
}
