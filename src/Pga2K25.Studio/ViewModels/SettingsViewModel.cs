using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Pga2K25.Studio.ViewModels;

/// <summary>App-wide settings: where courses are read from, where products go, and the credit line.</summary>
public partial class SettingsViewModel : ObservableObject
{
    readonly MainViewModel _main;

    [ObservableProperty] private string _coursesFolder;
    [ObservableProperty] private string _outputRoot;
    [ObservableProperty] private string _credit;
    [ObservableProperty] private bool _allowOnlineWind;
    [ObservableProperty] private string _error = "";

    public string SettingsFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CourseDesignerStudio", "settings.json");

    public SettingsViewModel(MainViewModel main)
    {
        _main = main;
        _coursesFolder = main.Settings.CoursesFolder;
        _outputRoot = main.Settings.OutputRoot;
        _credit = main.Settings.Credit;
        _allowOnlineWind = main.Settings.AllowOnlineWind;
        _save = new Services.SaveSoon(Save);
        PropertyChanged += (_, e) => { if (e.PropertyName != nameof(Error)) _save.Touch(); };
    }

    readonly Services.SaveSoon _save;

    /// <summary>Saves what is typed. A folder that isn't there yet is left as it was, and said so.</summary>
    void Save()
    {
        var s = _main.Settings;
        bool folder = Directory.Exists(CoursesFolder.Trim()), output = !string.IsNullOrWhiteSpace(OutputRoot);
        Error = !folder ? "That courses folder doesn't exist, so the one before is still used." : !output ? "Choose an output folder. The one before is still used." : "";
        if (folder) s.CoursesFolder = CoursesFolder.Trim();
        if (output) s.OutputRoot = OutputRoot.Trim();
        s.Credit = Credit.Trim();
        s.AllowOnlineWind = AllowOnlineWind;
        s.Save();
    }

    public void Flush() => _save.Flush();

    [RelayCommand] private void Back()
    {
        Flush();
        _main.ShowLibrary();
    }
}
