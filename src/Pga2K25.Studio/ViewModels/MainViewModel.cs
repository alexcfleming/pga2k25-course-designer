using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.Studio.Services;

namespace Pga2K25.Studio.ViewModels;

/// <summary>The window: the library, settings, or one course's workspace.</summary>
public partial class MainViewModel : ObservableObject
{
    public StudioSettings Settings { get; } = StudioSettings.Load();
    public LibraryViewModel Library { get; }

    [ObservableProperty] private ObservableObject _current;

    public MainViewModel()
    {
        Library = new LibraryViewModel(this);
        _current = Library;
        Library.Refresh();
    }

    /// <summary>Opens a course, on a given page and hole when it is being read again after a new save.</summary>
    public void OpenCourse(CourseEntry entry, string? section = null, int hole = 0)
    {
        Settings.Touch(entry.Path);
        Settings.Save();
        var workspace = new WorkspaceViewModel(this, entry);
        if (section is not null) workspace.OpenAt(section, hole);
        Current = workspace;
    }

    partial void OnCurrentChanged(ObservableObject? oldValue, ObservableObject newValue)
    {
        (oldValue as WorkspaceViewModel)?.Leave();
        (newValue as WorkspaceViewModel)?.Enter();
    }

    /// <summary>The window is closing: anything typed in the last second is saved first.</summary>
    public void Close()
    {
        (Current as WorkspaceViewModel)?.Leave();
        (Current as SettingsViewModel)?.Flush();
    }

    /// <summary>A short note that something went wrong and was logged; empty when there is nothing to say.</summary>
    [ObservableProperty] private string _errorNotice = "";

    public void ShowError(Exception ex) =>
        ErrorNotice = $"Something went wrong on this page: {ex.Message} Studio has carried on, and the details are saved in its error log.";

    [RelayCommand] private void DismissError() => ErrorNotice = "";
    [RelayCommand] private void OpenErrorLog() => ShellOpen.Open(Program.CrashLogPath);

    public void OpenCourse(string path)
    {
        if (File.Exists(path)) OpenCourse(CourseLibrary.Read(path));
    }

    public void ShowLibrary()
    {
        Current = Library;
        Library.Refresh();
    }

    public void ShowSettings() => Current = new SettingsViewModel(this);
}
