using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.TerrainMap;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// "Check the sketches" (7.9.1): the shapes an import guessed at, asked about one at a time, the largest first, with the
/// pen drawing beside the question. Each answer is saved at once by <paramref name="answer"/>, after which the list is read
/// again and given to <see cref="Show"/>.
/// </summary>
/// <param name="answer">Saves what a question's shapes are.</param>
/// <param name="leave">Leaves something missing as it is, for good.</param>
/// <param name="draw">Starts drawing what is missing on the map.</param>
/// <param name="asked">Another question is up (null for none): the map turns to it.</param>
public sealed partial class SketchReviewViewModel(Action<SketchQuestion, string> answer, Action<SketchQuestion> leave, Action<SketchQuestion> draw, Action<SketchQuestion?> asked) : ObservableObject
{
    static readonly (string Name, string Kind)[] Offered =
        [("Fairway", SketchKinds.Fairway), ("Bunker", SketchKinds.Bunker), ("Trees", SketchKinds.Tree), ("Green", SketchKinds.Green), ("Water", SketchKinds.Water), ("Tee", SketchKinds.Tee), ("Not a shape", SketchKinds.Other)];
    const int NextShown = 3;

    readonly HashSet<string> _later = [];
    readonly HashSet<string> _apart = [];
    SketchReviewList? _list;
    List<SketchQuestion> _queue = [];
    int _answered;

    public SketchQuestion? Question { get; private set; }
    public bool HasQuestion => Question is not null;
    /// <summary>How many are left, for the button on the map.</summary>
    public int Count => _queue.Count;
    public string Summary { get; private set; } = "";
    /// <summary>The sheets came in before reasons were kept: importing them again is what lets them be checked.</summary>
    public bool NeedsImport => _list?.OlderImport == true;
    public string ProgressText => HasQuestion ? $"Question {_answered + 1} of {_answered + Count}, largest first" : "";
    public double Percent => 100.0 * (_answered + 1) / Math.Max(1, _answered + Count);
    public string Title => Question?.Title ?? "";
    public string Text => Question?.Text ?? "";
    public bool IsMissing => Question?.Missing is not null;
    public bool IsShape => HasQuestion && !IsMissing;
    public bool CanKeep => IsShape && Question!.Kind != SketchKinds.Other;
    public string KeepLabel => Question?.Kind switch { SketchKinds.Tree => "Keep as trees", { Length: > 0 } k => $"Keep as {k.ToLowerInvariant()}", _ => "" };
    public string DrawLabel => Question?.Missing?.About == SketchAnswer.NoGreen ? "Draw the green" : "Draw the fairway";
    /// <summary>Several shapes asked about together, which can be asked about singly instead.</summary>
    public bool CanTakeApart => Question?.Shapes.Count > 1;
    public bool IsDone => _list is not null && !HasQuestion;
    public string DoneText => _list is { Shapes: 0 } ? "The imported sheets have no shapes to check." : "Nothing left to check. You can still click any shape on the map to change what it is.";
    public ObservableCollection<ReviewKind> Kinds { get; } = [];
    public ObservableCollection<ReviewNext> Next { get; } = [];
    public bool HasNext => Next.Count > 0;
    /// <summary>The part of the scan the question is about; null while it is being cut out.</summary>
    [ObservableProperty] private Bitmap? _picture;

    /// <summary>Shows the questions as they now stand. The one on screen stays if it is still there.</summary>
    public void Show(SketchReviewList list)
    {
        int before = Count; string? on = Question?.Key;
        _list = list;
        Queue();
        // Fewer questions than before are answers, however many one answer settled.
        if (on is not null && Count < before && _queue.All(q => q.Key != on)) _answered += before - Count;
        if (Count == 0) _answered = 0;
        Summary = SummaryOf(list);
        Up(_queue.FirstOrDefault(q => q.Key == on) ?? _queue.FirstOrDefault());
    }

    /// <summary>A new import: counting starts again.</summary>
    public void Reset() { _answered = 0; _later.Clear(); _apart.Clear(); }

    void Queue() => _queue = (_list?.Questions ?? []).SelectMany(q => _apart.Contains(q.Key) || q.Shapes.Count > 1 && _apart.Contains($"trees {q.Hole}") ? q.OneByOne() : [q])
        .OrderBy(q => _later.Contains(q.Key)).ToList();

    static string SummaryOf(SketchReviewList l)
    {
        static string N(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n} {many}";
        if (l.OlderImport) return "These sheets were imported before Studio kept its reasons, so it can't say which shapes it guessed at. Import the same sheets again to have them checked. What you have set by hand stays.";
        if (l.Questions.Count == 0) return $"{N(l.Shapes, "shape", "shapes")} read, and all are clear.";
        string rest = l.Doubtful > 0 && l.NotFound > 0 ? $"The other {l.Doubtful}, and {N(l.NotFound, "thing", "things")} not found, make {N(l.Questions.Count, "question", "questions")}."
            : l.Doubtful > 0 ? $"The other {l.Doubtful} make {N(l.Questions.Count, "question", "questions")}." : $"{N(l.NotFound, "thing was", "things were")} not found.";
        return $"{N(l.Shapes, "shape", "shapes")} read. {(l.Clear == 1 ? "1 is" : $"{l.Clear} are")} clear. {rest}" + (l.Questions.Any(q => q.Shapes.Count > 1) ? " Trees are asked about once per hole." : "");
    }

    void Up(SketchQuestion? question)
    {
        bool another = question?.Key != Question?.Key;
        Question = question;
        Kinds.Clear();
        if (IsShape) foreach (var (name, kind) in Offered) Kinds.Add(new(name, WorkspaceViewModel.FillOf(kind), kind == question!.Kind, () => Answer(kind)));
        Next.Clear();
        foreach (var q in _queue.Where(q => q != question).Take(NextShown)) Next.Add(new(q.Hole, q.Short, () => Up(q)));
        if (another) Picture = null;
        OnPropertyChanged(string.Empty);
        if (another) asked(question);
    }

    void Answer(string kind)
    {
        if (Question is not { } q) return;
        Gone(q);
        answer(q, kind);
    }

    /// <summary>Goes on to the next question at once; the list read again after saving agrees.</summary>
    void Gone(SketchQuestion q)
    {
        int at = _queue.IndexOf(q);
        _queue.Remove(q);
        _answered++;
        Up(_queue.Count == 0 ? null : _queue[Math.Min(Math.Max(at, 0), _queue.Count - 1)]);
    }

    [RelayCommand] private void Keep() { if (CanKeep) Answer(Question!.Kind); }

    [RelayCommand] private void Later()
    {
        if (Question is not { } q) return;
        _later.Add(q.Key);
        int at = _queue.IndexOf(q);
        _queue.Remove(q); _queue.Add(q);
        Up(_queue[Math.Min(Math.Max(at, 0), _queue.Count - 1)]);
    }

    [RelayCommand] private void Leave()
    {
        if (Question is not { Missing: not null } q) return;
        Gone(q);
        leave(q);
    }

    [RelayCommand] private void Draw() { if (Question is { Missing: not null } q) draw(q); }

    [RelayCommand] private void TakeApart()
    {
        if (!CanTakeApart || Question is not { } q) return;
        _apart.Add($"trees {q.Hole}");
        var one = q.OneByOne().ToList();
        int at = _queue.IndexOf(q);
        _queue.RemoveAt(at); _queue.InsertRange(at, one);
        Up(one[0]);
    }

    /// <summary>The question in a few words, beside the shape on the map.</summary>
    public static string LabelOf(SketchQuestion q) => q.Missing?.About switch
    {
        SketchAnswer.NoGreen => "No green here?",
        SketchAnswer.NoFairway => "No fairway here?",
        _ => q.Kind switch
        {
            SketchKinds.Bunker => "Is this sand?", SketchKinds.Tree => "Are these trees?", SketchKinds.Fairway => "Is this fairway?", SketchKinds.Green => "Is this a green?",
            SketchKinds.Water => "Is this water?", SketchKinds.Tee => "Is this a tee?", _ => "What is this?",
        },
    };
}

/// <summary>A button saying what the shape is; the one the import read is marked.</summary>
public sealed partial class ReviewKind(string name, IBrush swatch, bool isRead, Action pick) : ObservableObject
{
    public string Name { get; } = name;
    public string Label { get; } = isRead ? $"{name} (read)" : name;
    public IBrush Swatch { get; } = swatch;
    public bool IsRead { get; } = isRead;
    [RelayCommand] private void Pick() => pick();
}

/// <summary>A question still to come.</summary>
public sealed partial class ReviewNext(int hole, string text, Action open) : ObservableObject
{
    public int Hole { get; } = hole;
    public string HoleText => $"Hole {Hole}";
    public string Text { get; } = text;
    [RelayCommand] private void Open() => open();
}
