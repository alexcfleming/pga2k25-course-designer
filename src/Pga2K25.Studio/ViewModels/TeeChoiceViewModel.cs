using CommunityToolkit.Mvvm.ComponentModel;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// One pick from a product's tee sets (the course book's "Notes for", 6.1.0): the names shortest first, the last the back
/// tee. Picking the back tee saves null, so a tee set added later becomes the new back tee.
/// </summary>
public partial class TeeChoiceViewModel : ObservableObject
{
    readonly Action<int?> _save;

    public string Label { get; }
    public IReadOnlyList<string> Tees { get; }
    [ObservableProperty] private string _selected;

    public TeeChoiceViewModel(string label, IReadOnlyList<string> tees, int? saved, Action<int?> save)
    {
        Label = label;
        Tees = tees.Count > 0 ? tees : ["Back tee"];
        _save = save;
        _selected = Tees[saved is int i && i >= 0 && i < Tees.Count ? i : Tees.Count - 1];
    }

    /// <summary>The index saved for <paramref name="name"/>: null for the back tee.</summary>
    public int? IndexOf(string name)
    {
        int i = Tees.ToList().IndexOf(name);
        return i < 0 || i == Tees.Count - 1 ? null : i;
    }

    partial void OnSelectedChanged(string value) => _save(IndexOf(value));
}
