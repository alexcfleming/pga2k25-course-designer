using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// The streamlined frame (5.4): the bar as one line of chips (each opens its choices), a chip for unfinished set up,
/// and every step in one rail grouped Set up / Shots / Hole, with Approach's two views under it.
/// </summary>
public partial class HoleSimViewModel
{
    public ObservableCollection<RailItemViewModel> RailItems { get; } = [];

    [ObservableProperty] private string _barNote = "";
    [ObservableProperty] private string _setupChip = "";
    [ObservableProperty] private bool _showBarDetails;

    public string TeeChip => Chip(TeeButtons) ?? "Tee";
    public string PinChip => Chip(PinButtons) is { } p ? "Pin " + p.Replace("  ", ", ") : "Pin";
    public string PlayerChip => Chip(PlayerButtons) ?? "Player";
    public string WindChip => Chip(WindButtons) ?? "Wind";
    public bool HasSetupChip => SetupChip.Length > 0;
    public bool HasSectionHint => SectionHint.Length > 0;

    static string? Chip(IEnumerable<TabViewModel> buttons) => buttons.FirstOrDefault(b => b.IsSelected)?.Label;

    partial void OnSetupChipChanged(string value) => OnPropertyChanged(nameof(HasSetupChip));
    partial void OnSectionHintChanged(string value) => OnPropertyChanged(nameof(HasSectionHint));

    /// <summary>Keeps each chip's label on its selected choice, whichever way the choice changes.</summary>
    void HookChips()
    {
        void Watch(ObservableCollection<TabViewModel> list, string chip)
        {
            void Item(object? s, PropertyChangedEventArgs e) { if (e.PropertyName == nameof(TabViewModel.IsSelected)) OnPropertyChanged(chip); }
            list.CollectionChanged += (_, e) =>
            {
                foreach (TabViewModel t in e.NewItems ?? Array.Empty<TabViewModel>()) t.PropertyChanged += Item;
                if (e.Action == NotifyCollectionChangedAction.Reset || e.NewItems is not null) OnPropertyChanged(chip);
            };
            foreach (var t in list) t.PropertyChanged += Item;
        }
        Watch(TeeButtons, nameof(TeeChip));
        Watch(PinButtons, nameof(PinChip));
        Watch(PlayerButtons, nameof(PlayerChip));
        Watch(WindButtons, nameof(WindChip));
    }

    [RelayCommand] private void GoSetup() => GoSection(SetupSection);
    [RelayCommand] private void ToggleBarDetails() => ShowBarDetails = !ShowBarDetails;

    /// <summary>Every step of every section, the current one marked; Approach (or Tee shot) carries its Play a shot and Map views; a page with tabs is one line.</summary>
    void BuildRail(int done)
    {
        RailItems.Clear();
        foreach (var section in new[] { SetupSection, ShotsSection, HoleSection })
        {
            RailItems.Add(RailItemViewModel.Head(section == SetupSection ? $"SET UP  ·  {done} of 4" : section.ToUpperInvariant()));
            foreach (var (step, label) in SubsOf(section))
            {
                string st = step;
                if (step == RecordStep)
                {
                    RailItems.Add(new RailItemViewModel("Record", 0, Step == RecordStep, false, OpenFindings > 0 ? OpenFindings.ToString() : "", () => Step = st));
                    continue;
                }
                if (PageOf(step) is { } page)
                {
                    RailItems.Add(new RailItemViewModel(label, 0, PageOf(Step) == page, false, "", () => { if (PageOf(Step) != page) OpenPage(page); }));
                    continue;
                }
                bool group = step == ApproachStep;
                bool inGroup = group && IsApproachGroup;
                RailItems.Add(new RailItemViewModel(label, 0, Step == step && !group, inGroup, "", () => { if (!(group && IsApproachGroup)) Step = st; }));
                if (group)
                {
                    RailItems.Add(new RailItemViewModel("Play a shot", 1, Step == ApproachStep, false, "", () => Step = ApproachStep));
                    RailItems.Add(new RailItemViewModel("Map", 1, Step == ApproachMapStep, false, "", () => Step = ApproachMapStep));
                }
            }
        }
    }
}

/// <summary>A line in the steps rail: a group heading, a step, or one of a step's views (indented).</summary>
public partial class RailItemViewModel(string label, int indent, bool selected, bool inGroup, string badge, Action? select) : ObservableObject
{
    public static RailItemViewModel Head(string title) => new(title, -1, false, false, "", null);
    public string Label { get; } = label;
    public bool IsHead => indent < 0;
    public bool IsStep => indent >= 0;
    public Avalonia.Thickness Indent => new(indent > 0 ? 18 : 0, 0, 0, 0);
    public bool IsSelected { get; } = selected;
    /// <summary>A step whose view is open below it: drawn in the accent, not filled.</summary>
    public bool IsOpenGroup { get; } = inGroup;
    public string Badge { get; } = badge;
    public bool HasBadge => Badge.Length > 0;
    [RelayCommand] private void Select() => select?.Invoke();
}
