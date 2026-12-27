using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.HoleSim;
using Pga2K25.Studio.Services;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// Watches for the course being saved again in the designer, on every page. The notice only offers: nothing is read
/// again until Refresh is pressed. The product dots turn amber straight away, because the products are now older than
/// the file. The hole design simulator keeps its own notice, which reads the hole again without losing the shots set up.
/// </summary>
public partial class WorkspaceViewModel
{
    DispatcherTimer? _saveTimer;
    CourseSaveWatcher? _saveWatcher;
    bool _checkingSave;

    [ObservableProperty] private bool _hasNewSave;
    [ObservableProperty] private string _newSaveText = "";
    public bool ShowNewSave => HasNewSave && !IsHoleSim;
    partial void OnHasNewSaveChanged(bool value) => OnPropertyChanged(nameof(ShowNewSave));

    /// <summary>The course came on screen: watch its file, and let the open tool carry on.</summary>
    public void Enter()
    {
        if (_saveTimer is null)
        {
            _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _saveTimer.Tick += (_, _) => CheckForNewSave();
        }
        _saveTimer.Start();
        HoleSim?.SetActive(IsHoleSim);
        Overhead?.SetActive(IsOverhead);
    }

    /// <summary>The course left the screen: stop watching, and pause the tools.</summary>
    public void Leave()
    {
        _saveTimer?.Stop();
        if (_notesSave?.IsEnabled == true) SaveNotesNow();
        _optSave?.Flush();
        EstimateInputs?.Flush();
        Readiness?.Flush();
        HoleSim?.SetActive(false);
        Overhead?.SetActive(false);
    }

    /// <summary>Remembers which save the page was read from. Called before the file is read, so a save during reading is still noticed.</summary>
    void WatchSave()
    {
        try { _saveWatcher = new CourseSaveWatcher(FileStamp.Read(Entry.Path)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* unreadable: the page says so itself */ }
    }

    async void CheckForNewSave()
    {
        if (_checkingSave || HasNewSave || _saveWatcher is not { } watcher) return;
        _checkingSave = true;
        try
        {
            var check = await Task.Run(watcher.Check);
            if (check is not { State: SaveCheckState.NewSave, Stamp: { } stamp }) return;
            NewSaveText = $"{CourseName} was saved again at {stamp.ModifiedUtc.ToLocalTime():h:mm tt}. This page still shows the earlier save.";
            HasNewSave = true;
            RefreshProductSections(viewer: false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* being written: the next check looks again */ }
        finally { _checkingSave = false; }
    }

    /// <summary>Reads the course again from the new save, on the same page and hole.</summary>
    [RelayCommand] private void RefreshCourse()
    {
        if (Busy) return;
        var entry = CourseLibrary.Read(Entry.Path);
        if (entry.Error is { } error) { Status = $"Could not read the new save: {error}"; return; }
        _main.OpenCourse(entry, Section, _selectedHole);
    }

    /// <summary>"Not now": quiet until the course is saved again.</summary>
    [RelayCommand] private void DismissNewSave()
    {
        _saveWatcher?.Dismiss();
        HasNewSave = false;
    }
}
