using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.Studio.Services;

namespace Pga2K25.Studio.ViewModels;

/// <summary>Building products: the count and Cancel in the status bar, and the notice that says what was and wasn't built.</summary>
public partial class WorkspaceViewModel
{
    CancellationTokenSource? _cancelBuild;

    /// <summary>"3 of 9 · Yardage book"; empty when nothing is building.</summary>
    [ObservableProperty] private string _buildCount = "";
    /// <summary>Products finished out of those asked for, 0 to 100.</summary>
    [ObservableProperty] private double _buildPercent;
    /// <summary>One product gives nothing to count, so its bar just moves.</summary>
    [ObservableProperty] private bool _buildUncounted = true;
    [ObservableProperty] private bool _canCancelBuild;

    [ObservableProperty] private bool _hasBuildNotice;
    [ObservableProperty] private string _buildHeadline = "";
    [ObservableProperty] private bool _buildHadProblems;
    [ObservableProperty] private bool _showBuildLog;
    public ObservableCollection<BuildResult> BuildProblems { get; } = [];
    public IBrush BuildNoticeBackground => Brush.Parse(BuildHadProblems ? "#FAEEDA" : "#E4EFE6");
    public IBrush BuildNoticeForeground => Brush.Parse(BuildHadProblems ? "#7A4A0E" : "#1F4D30");
    public string BuildLogLabel => ShowBuildLog ? "Hide log" : "Show log";
    partial void OnBuildHadProblemsChanged(bool value) { OnPropertyChanged(nameof(BuildNoticeBackground)); OnPropertyChanged(nameof(BuildNoticeForeground)); }
    partial void OnShowBuildLogChanged(bool value) => OnPropertyChanged(nameof(BuildLogLabel));

    [RelayCommand] private void DismissBuildNotice() => HasBuildNotice = false;
    [RelayCommand] private void ToggleBuildLog() => ShowBuildLog = !ShowBuildLog;

    [RelayCommand] private void CancelBuild()
    {
        if (_cancelBuild is null) return;
        _cancelBuild.Cancel();
        CanCancelBuild = false;
        Status = "Stopping at the next step…";
    }

    [RelayCommand] private async Task BuildAll()
    {
        await BuildAsync(Products.All.Where(p => p.InBuildAll).ToList(), skipUnchanged: true);
        foreach (var p in Products.All.Where(p => !p.InBuildAll)) Log.Add(string.Format(Products.LeftOutOfBuildAll, p.Name));
    }

    async Task BuildAsync(IReadOnlyList<ProductDefinition> products, IReadOnlyCollection<string>? styles = null, bool skipUnchanged = false)
    {
        if (Busy) return;
        if (_main.Building is { } other)
        {
            Status = $"{other.CourseName} is still building. Open it to see how far it has got or to cancel, then build this course.";
            return;
        }
        if (RenamePending)
        {
            Status = "Rename the products to the course's new name first (see the notice at the top)";
            HasRenameNotice = true;
            return;
        }
        Busy = true;
        _main.Building = this;
        HasBuildNotice = false;
        ShowBuildLog = false;
        Log.Clear();
        using var cancel = _cancelBuild = new CancellationTokenSource();
        CanCancelBuild = true;
        BuildUncounted = products.Count == 1;
        BuildPercent = 0;
        BuildSummary summary;
        try
        {
            var log = new Progress<string>(Log.Add);
            var step = new Progress<BuildStep>(s =>
            {
                if (_cancelBuild != cancel) return;   // a line that arrives after the build has ended
                BuildCount = s.Total == 1 ? s.Product : $"{s.Number} of {s.Total} · {s.Product}";
                BuildPercent = 100.0 * (s.Number - 1) / s.Total;
                if (!cancel.IsCancellationRequested) Status = BuildWords.Plain(s.Line, OutputFolder);
                if (s.Line.Length > 0) return;
                Log.Add($"— {s.Product} —");   // a product is starting, so the one before it has its dot
                RefreshProductSections(viewer: false);
            });
            var context = new BuildContext(Entry.Path, OutputFolder, Settings, Settings.ExtrasFor(Entry.Path, Entry.Id), log) { Cancel = cancel.Token, Styles = styles };
            summary = await Task.Run(() => BuildRun.Run(products, context, step, skipUnchanged));
        }
        finally
        {
            _cancelBuild = null;
            CanCancelBuild = false;
            BuildCount = "";
            Busy = false;
            _main.Building = null;
        }
        try { CourseFolders.Stamp(Settings, Entry); } catch (Exception) { /* unstamped still works */ }
        RefreshProducts();
        RefreshProductSections();
        ShowBuild(summary);
    }

    /// <summary>The status bar always says how it went; the notice shows for a whole set, or when something wasn't built.</summary>
    void ShowBuild(BuildSummary summary)
    {
        Status = summary.Headline;
        BuildHeadline = summary.Headline;
        BuildHadProblems = !summary.Clean;
        BuildProblems.Clear();
        foreach (var r in summary.Problems) BuildProblems.Add(r);
        HasBuildNotice = summary.Results.Count > 1 || !summary.Clean;
    }
}
