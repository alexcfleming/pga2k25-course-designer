using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Avalonia.Threading;
using Pga2K25.CourseFormat;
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
        KeptFile.Damaged += d => Dispatcher.UIThread.Post(() => ErrorNotice = DamageWords(d));
        _current = Library;
        Library.Refresh();
    }

    /// <summary>Opens a course, on a given page and hole when it is being read again after a new save.</summary>
    public void OpenCourse(CourseEntry entry, string? section = null, int hole = 0)
    {
        Settings.Touch(entry.Path);
        Settings.Save();
        // Still building from last time it was open: that page comes back, with its count and Cancel, not a second one.
        if (Building is { } busy && string.Equals(busy.Entry.Path, entry.Path, StringComparison.OrdinalIgnoreCase)) { Current = busy; return; }
        var workspace = new WorkspaceViewModel(this, entry);
        if (section is not null) workspace.OpenAt(section, hole);
        Current = workspace;
    }

    /// <summary>The course with a build running, on screen or not; null when nothing is building.</summary>
    public WorkspaceViewModel? Building { get; set; }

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

    /// <summary>What to tell the designer about a file of theirs that was damaged.</summary>
    public static string DamageWords(KeptFileDamage d) =>
        $"{Path.GetFileName(d.Path)} was damaged and couldn't be read. "
        + (d.RestoredFrom is { } t ? $"Studio has put back its copy from {t:d MMM yyyy, h:mm tt}, so check anything you typed after that. " : "There was no earlier copy to put back, so it starts empty. ")
        + $"The damaged file is kept beside it as {Path.GetFileName(d.KeptAs)}.";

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
