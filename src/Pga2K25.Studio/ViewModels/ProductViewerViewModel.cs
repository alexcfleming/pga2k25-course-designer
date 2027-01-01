using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.Studio.Services;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// A built product's pages: thumbnails down the side, the selected page large, and open / rebuild actions. A product
/// that comes in several styles (hole illustrations, scorecard maps) opens on a gallery of every style by picture (7.0),
/// where they are ticked and built; a built style's picture opens its pages alone.
/// </summary>
public partial class ProductViewerViewModel : ObservableObject
{
    /// <summary>Pages are shown at most this wide; the printed files are larger than any screen needs.</summary>
    const int MaxViewWidth = 3200;
    const int ThumbWidth = 180, CoverWidth = 360;

    readonly Func<Task> _build;
    readonly Func<IReadOnlyCollection<string>, Task>? _buildStyles;
    readonly ProductPlace _place;
    readonly DateTime _saved;
    readonly List<string> _pdfs;
    readonly int _pageCount;
    int _loadVersion;

    public ProductDefinition Product { get; }
    public string Name => Product.Name;

    /// <summary>The pages down the side: every page, or the open style's pages.</summary>
    public ObservableCollection<PageItemViewModel> Pages { get; } = [];

    /// <summary>The gallery's cards, newest build first; empty for a product with one look.</summary>
    public ObservableCollection<StyleGroupViewModel> Groups { get; } = [];

    /// <summary>The open style's built versions (Modern: with land, night), to switch between; empty unless there are two or more.</summary>
    public ObservableCollection<OpenVersionViewModel> Versions { get; } = [];
    public bool ShowVersions => OpenGroup is not null && Versions.Count > 1;

    /// <summary>The open style's page in each other style (the same hole), for switching style without losing the hole.</summary>
    public ObservableCollection<OtherStyleViewModel> OtherStyles { get; } = [];

    public bool IsGrouped => Groups.Count > 0;
    public bool Built => _pageCount > 0 || HasDocument;

    /// <summary>A text product's contents (the course book), shown in place of pages; null otherwise or when not built.</summary>
    public string? DocumentText { get; }
    public bool HasDocument => DocumentText is not null;
    public bool NotBuilt => !Built && !ShowGallery;
    /// <summary>Before it is built, the page says what the product is for and shows a page of one.</summary>
    public ProductSample? Sample => ProductSample.For(Product);
    public Bitmap? SamplePicture => NotBuilt ? ProductPictures.Sample(ProductSample.FileOf(Product), grey: false) : null;
    public string BuildNameLabel => $"Build {Name.ToLowerInvariant()}";
    /// <summary>A product that comes in styles is picked by picture, built or not.</summary>
    public bool HasGallery => Tiles.Count > 0;
    /// <summary>The gallery: every style there is, in the product's own order.</summary>
    public IReadOnlyList<StyleTileViewModel> Tiles { get; } = [];
    public bool ShowGallery => HasGallery && OpenGroup is null;
    public bool ShowPage => _pageCount > 0 && !ShowGallery;
    public bool HasPages => ShowPage;
    public bool ManyPages => ShowPage && Pages.Count > 1;
    /// <summary>The page buttons (1–18) above a style's page.</summary>
    public bool ShowNumbers => OpenGroup is not null && Pages.Count > 1;
    public bool ShowOthers => ShowNumbers && OtherStyles.Count > 0;
    public bool HasPdf => IsGrouped ? OpenGroup?.Style.Pdf is not null : _pdfs.Count > 0;
    public string OpenPdfLabel => OpenGroup is { } g ? $"Open {g.TileName} PDF" : Product.DocumentLabel is { } d ? $"Open {d}" : "Open PDF";

    /// <summary>The product's PDF laid out to print and fold, once built.</summary>
    string? PrintPdfPath => Product.PrintPdf is { } p && Path.Combine(_place.Dir, string.Format(p.File, _place.Stem)) is var path && File.Exists(path) ? path : null;
    public bool HasPrintPdf => PrintPdfPath is not null;
    public string PrintPdfLabel => Product.PrintPdf?.Label ?? "";

    public bool HasPrevGroup => OpenGroup is { } g && Groups.IndexOf(g) > 0;
    public bool HasNextGroup => OpenGroup is { } g && Groups.IndexOf(g) < Groups.Count - 1;
    public string PrevGroupLabel => HasPrevGroup ? $"‹ {Groups[Groups.IndexOf(OpenGroup!) - 1].Title}" : "";
    public string NextGroupLabel => HasNextGroup ? $"{Groups[Groups.IndexOf(OpenGroup!) + 1].Title} ›" : "";
    public string OthersLabel => SelectedPage is { } p ? $"{p.Title} in other styles:" : "";

    /// <summary>The toolbar's bold text: the product in the gallery, "product · style" in a style, else the page.</summary>
    public string Heading => OpenGroup is { } g ? $"{Name} · {g.Title}" : ShowGallery ? $"{Tiles.Count} styles" : HasDocument ? Name : SelectedPage?.Title ?? "";

    /// <summary>The toolbar's grey text.</summary>
    public string Summary
    {
        get
        {
            if (ShowGallery)
                return Built ? "Click a built style's picture to see its pages." : "The pictures are samples. A style you build shows your own course.";
            if (!Built) return "Not built yet";
            if (HasDocument) return $"built {File.GetLastWriteTime(_pdfs[0]):d MMM HH:mm}";
            if (OpenGroup is { } g)
            {
                int at = SelectedPage is { } p ? Pages.IndexOf(p) + 1 : 0;
                return (Pages.Count > 1 && at > 0 ? $"{SelectedPage!.Title} · page {at} of {Pages.Count} · " : "") + $"built {g.BuiltText}";
            }
            return $"{_pageCount} page{(_pageCount == 1 ? "" : "s")} · built {File.GetLastWriteTime(Pages[0].Page.Path):d MMM HH:mm}" + (_pdfs.Count > 0 ? " · PDF" : "");
        }
    }

    [ObservableProperty] private PageItemViewModel? _selectedPage;
    [ObservableProperty] private StyleGroupViewModel? _openGroup;
    [ObservableProperty] private Bitmap? _image;
    [ObservableProperty] private bool _loadingPage;
    /// <summary>Why an open didn't happen, shown in the toolbar; empty when all is well.</summary>
    [ObservableProperty] private string _message = "";

    /// <summary>Which styles Build makes (the scorecard maps' and hole illustrations' ticks); empty for a product with one look.</summary>
    public IReadOnlyList<StyleChoiceViewModel> Styles { get; }
    /// <summary>The row of ticks: a product's extras. Styles are ticked on their pictures instead.</summary>
    public bool HasStyles => Styles.Count > 0 && !HasGallery;

    /// <summary>The label before the ticks: "Styles to build:" for looks, something else for a product's extras.</summary>
    public string StylesLabel { get; }

    /// <summary>The greens book's 3D green choices; null for every other product.</summary>
    public Green3DChoicesViewModel? Green3D { get; }
    public bool HasGreen3D => Green3D is not null;
    public TeeChoiceViewModel? Tee { get; }
    public bool HasTee => Tee is not null;
    /// <summary>The Course variety page's other courses; null for every other product.</summary>
    public BesideCoursesViewModel? Beside { get; }
    public bool HasBeside => Beside is not null;

    public ProductViewerViewModel(ProductDefinition product, ProductPlace place, Func<Task> build,
        IReadOnlyList<StyleChoiceViewModel>? styles = null, Green3DChoicesViewModel? green3D = null, string stylesLabel = "Styles to build:",
        TeeChoiceViewModel? tee = null, DateTime saved = default, Func<IReadOnlyCollection<string>, Task>? buildStyles = null, BesideCoursesViewModel? beside = null)
    {
        Beside = beside;
        _place = place;
        _saved = saved;
        _buildStyles = buildStyles;
        Product = product;
        Tee = tee;
        StylesLabel = stylesLabel;
        _build = build;
        Styles = styles ?? [];
        foreach (var s in Styles)
            s.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(StyleChoiceViewModel.IsChecked)) return;
                TicksChanged();
                BuildCommand.NotifyCanExecuteChanged();
            };
        Green3D = green3D;
        _pdfs = Products.PdfsOf(product, place);
        if (product.DocumentLabel is not null && _pdfs.Count > 0)
            try { DocumentText = File.ReadAllText(_pdfs[0]); }
            catch (IOException) { /* a book that can't be read shows as not built */ }

        var built = Products.StylesOf(product, place);
        if (built.Count > 0)
        {
            for (int i = 0; i < built.Count; i++)
                Groups.Add(new StyleGroupViewModel(product, built[i], newest: i == 0 && built.Count > 1, Open, PickPage));
            _pageCount = built.Sum(s => s.Pages.Count);
            LoadThumbnails(Groups.Select(g => g.Cover), CoverWidth);
        }
        if (product.StyleNames.Count > 0)
        {
            var groups = Groups.ToDictionary(g => g.Name);
            Tiles = product.StyleTiles.Select(t => new StyleTileViewModel(product, t,
                t.Versions.Select(v => new StyleVersionViewModel(product, v, Styles.FirstOrDefault(c => c.Label == v.Style), groups.GetValueOrDefault(v.Style))).ToList(), Open)).ToList();
            TicksChanged();
        }
        else
        {
            foreach (var p in Products.PagesOf(product, place)) Pages.Add(new PageItemViewModel(p, PickPage));
            _pageCount = Pages.Count;
            LoadThumbnails(Pages, ThumbWidth);
            SelectedPage = Pages.FirstOrDefault();
        }
    }

    /// <summary>Decodes the thumbnails one at a time in the background (the pages are large), skipping any already done.</summary>
    static void LoadThumbnails(IEnumerable<PageItemViewModel> items, int width)
    {
        var todo = items.Where(i => i.ClaimThumbnail()).ToList();
        if (todo.Count == 0) return;
        Task.Run(() =>
        {
            foreach (var page in todo)
            {
                try
                {
                    var thumb = Bitmap.DecodeToWidth(new MemoryStream(File.ReadAllBytes(page.Page.Path)), width);
                    Dispatcher.UIThread.Post(() => page.Thumbnail = thumb);
                }
                catch (Exception) { /* a page that won't decode just has no thumbnail */ }
            }
        });
    }

    /// <summary>Opens a style's pages on the same page number as the style left (the same hole), else its first.</summary>
    void Open(StyleGroupViewModel group)
    {
        int at = SelectedPage is { } p && Pages.IndexOf(p) is >= 0 and var i ? i : 0;
        Pages.Clear();
        foreach (var page in group.Pages) Pages.Add(page);
        OpenGroup = group;
        Versions.Clear();
        if (Tiles.FirstOrDefault(t => t.Versions.Any(v => v.Group == group)) is { } tile)
        {
            tile.Show(group);
            foreach (var v in tile.Versions.Where(v => v.Group is not null)) Versions.Add(new OpenVersionViewModel(v.Label, v.Group!, v.Group == group, Open));
        }
        LoadThumbnails(group.Pages, ThumbWidth);
        SelectedPage = Pages.Count == 0 ? null : Pages[Math.Min(at, Pages.Count - 1)];
        RaiseLayout();
    }

    /// <summary>Raised with the hole when a hole's page is picked, so the other tools open on it.</summary>
    public event Action<int>? HolePicked;

    /// <summary>Turns to a hole's page, where the product has one.</summary>
    public void GoToHole(int hole)
    {
        if (Pages.FirstOrDefault(p => p.Title == $"Hole {hole}") is { } page) SelectedPage = page;
    }

    void PickPage(PageItemViewModel page)
    {
        if (Pages.Contains(page)) SelectedPage = page;
    }

    [RelayCommand] private void ShowAllStyles()
    {
        if (!HasGallery || OpenGroup is null) return;
        OpenGroup = null;
        Pages.Clear();
        SelectedPage = null;
        OtherStyles.Clear();
        Versions.Clear();
        var old = Image;
        Image = null;
        old?.Dispose();
        LoadingPage = false;
        RaiseLayout();
    }

    [RelayCommand] private void PrevGroup()
    {
        if (HasPrevGroup) Open(Groups[Groups.IndexOf(OpenGroup!) - 1]);
    }

    [RelayCommand] private void NextGroup()
    {
        if (HasNextGroup) Open(Groups[Groups.IndexOf(OpenGroup!) + 1]);
    }

    /// <summary>The ← key: the page before, or for one-page styles (scorecard maps) the style before.</summary>
    [RelayCommand] private void StepBack()
    {
        if (ShowGallery) return;
        if (Pages.Count > 1 && SelectedPage is { } p && Pages.IndexOf(p) > 0) SelectedPage = Pages[Pages.IndexOf(p) - 1];
        else if (Pages.Count <= 1) PrevGroup();
    }

    /// <summary>The → key: the page after, or for one-page styles the style after.</summary>
    [RelayCommand] private void StepForward()
    {
        if (ShowGallery) return;
        if (Pages.Count > 1 && SelectedPage is { } p && Pages.IndexOf(p) < Pages.Count - 1) SelectedPage = Pages[Pages.IndexOf(p) + 1];
        else if (Pages.Count <= 1) NextGroup();
    }

    void RaiseLayout()
    {
        foreach (var name in new[] { nameof(ShowGallery), nameof(ShowPage), nameof(HasPages), nameof(ManyPages), nameof(ShowNumbers), nameof(ShowOthers), nameof(ShowVersions),
                     nameof(HasPdf), nameof(NotBuilt), nameof(ShowsBuild), nameof(BuildLeads), nameof(OpenPdfLabel), nameof(HasPrevGroup), nameof(HasNextGroup), nameof(PrevGroupLabel), nameof(NextGroupLabel),
                     nameof(Heading), nameof(Summary), nameof(OthersLabel) })
            OnPropertyChanged(name);
    }

    partial void OnSelectedPageChanged(PageItemViewModel? value)
    {
        foreach (var p in Pages) p.IsCurrent = p == value;
        RefreshOthers();
        RaiseLayout();
        if (value is null) return;
        if (value.Hole > 0) HolePicked?.Invoke(value.Hole);
        int version = ++_loadVersion;
        LoadingPage = true;
        Task.Run(() =>
        {
            Bitmap? bmp = null;
            try
            {
                // Pages wider than the screen needs are decoded smaller; the rest load as they are.
                int native = PngWidth(value.Page.Path) ?? int.MaxValue;
                bmp = native <= MaxViewWidth
                    ? new Bitmap(value.Page.Path)
                    : Bitmap.DecodeToWidth(new MemoryStream(File.ReadAllBytes(value.Page.Path)), MaxViewWidth, BitmapInterpolationMode.HighQuality);
            }
            catch (Exception) { bmp = null; }
            Dispatcher.UIThread.Post(() =>
            {
                if (version != _loadVersion) { bmp?.Dispose(); return; }
                var old = Image;
                Image = bmp;
                old?.Dispose();
                LoadingPage = false;
            });
        });
    }

    /// <summary>The page at the same place in every other style, for the "in other styles" row.</summary>
    void RefreshOthers()
    {
        OtherStyles.Clear();
        if (OpenGroup is not { } open || SelectedPage is not { } page || Pages.Count < 2) return;
        int at = Pages.IndexOf(page);
        foreach (var g in Groups.Where(g => g != open && at < g.Pages.Count))
            OtherStyles.Add(new OtherStyleViewModel(g, g.Pages[at], Open));
        LoadThumbnails(OtherStyles.Select(o => o.Page), ThumbWidth);
    }

    /// <summary>Width from a PNG header, without decoding the image.</summary>
    static int? PngWidth(string path)
    {
        Span<byte> head = stackalloc byte[24];
        using var f = File.OpenRead(path);
        if (f.Read(head) < 24 || head[1] != (byte)'P' || head[2] != (byte)'N' || head[3] != (byte)'G') return null;
        return head[16] << 24 | head[17] << 16 | head[18] << 8 | head[19];
    }

    [RelayCommand] private void OpenPdf()
    {
        string? pdf = IsGrouped ? OpenGroup?.Style.Pdf : _pdfs.FirstOrDefault();
        if (pdf is not null) Message = ShellOpen.Open(pdf) ?? "";
    }

    [RelayCommand] private void OpenPrintPdf()
    {
        if (PrintPdfPath is { } pdf) Message = ShellOpen.Open(pdf) ?? "";
    }

    [RelayCommand] private void OpenImage()
    {
        if (SelectedPage is { } p) Message = ShellOpen.Open(p.Page.Path) ?? "";
    }

    /// <summary>The selected page in its folder; in the gallery, the newest style's first page.</summary>
    [RelayCommand] private void ShowInFolder()
    {
        var path = SelectedPage?.Page.Path ?? Groups.FirstOrDefault()?.Style.Pages[0].Path ?? (HasDocument ? _pdfs[0] : null);
        if (path is not null) Message = ShellOpen.Reveal(path) ?? "";
    }

    // ───────────────────────── choosing styles ─────────────────────────

    IReadOnlyList<string> _toBuild = [];
    List<string> Ticked => Styles.Where(s => s.IsChecked).Select(s => s.Label).ToList();
    public bool HasTicks => HasGallery && Styles.Any(s => s.IsChecked);
    public string TickedText => HasGallery && Ticked.Count is > 0 and var n ? $"{n} ticked" : "";

    /// <summary>"Build 2 new styles" when some ticked style is missing or older than the save; else a rebuild of them all.</summary>
    public string BuildLabel
    {
        get
        {
            if (!HasGallery) return "Rebuild";
            int ticked = Ticked.Count;
            if (ticked == 0) return "Tick a style to build";
            if (_toBuild.Count == 0) return ticked == 1 ? "Rebuild it" : $"Rebuild all {ticked}";
            string kind = _toBuild.Any(t => Groups.Any(g => g.Name == t)) ? "" : "new ";
            string noun = Product.Merged.Count > 0 ? "map" : "style";   // two versions of one style are two maps
            return $"Build {_toBuild.Count} {kind}{noun}{(_toBuild.Count == 1 ? "" : "s")}";
        }
    }

    /// <summary>The build button's place in the bar: always in the gallery, else once there is something to rebuild.</summary>
    public bool ShowsBuild => ShowGallery || (Built && !HasGallery);
    /// <summary>The bar's build button leads in the gallery, where it is the thing to do next.</summary>
    public bool BuildLeads => ShowGallery;

    void TicksChanged()
    {
        if (HasGallery)
        {
            _toBuild = Products.StylesToBuild(Product, _place, _saved, Ticked);
            foreach (var t in Tiles) t.Note(_toBuild);
        }
        foreach (var name in new[] { nameof(HasTicks), nameof(TickedText), nameof(BuildLabel) }) OnPropertyChanged(name);
    }

    [RelayCommand] private void ClearTicks()
    {
        foreach (var s in Styles) s.IsChecked = false;
    }

    bool CanBuild => !HasGallery || Styles.Count == 0 || HasTicks;

    [RelayCommand(CanExecute = nameof(CanBuild))] private Task Build() =>
        _buildStyles is { } some && _toBuild.Count > 0 ? some(_toBuild) : _build();
}

/// <summary>
/// One tile in the gallery: a style's picture (this course's own first page once built, else the sample that comes with
/// Studio), its tick, and whether it is built. A merged style has a button per version under its name; several can be
/// ticked, and the picture follows the last one chosen.
/// </summary>
public partial class StyleTileViewModel : ObservableObject
{
    static readonly Dictionary<string, Bitmap?> Samples = [];
    readonly Action<StyleGroupViewModel> _open;
    IReadOnlyCollection<string> _toBuild = [];

    public string Name { get; }
    public IReadOnlyList<StyleVersionViewModel> Versions { get; }
    public bool HasVersions => Versions.Count > 1;
    /// <summary>The version in the picture.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Sample), nameof(Own), nameof(ShowsOwn), nameof(Tip))] private StyleVersionViewModel _shown;
    public Bitmap? Sample => SampleOf(Shown.SampleFile);
    public PageItemViewModel? Own => Shown.Group?.Cover;
    public bool ShowsOwn => Shown.Group is not null;
    /// <summary>True when any version is built.</summary>
    public bool IsBuilt => Opens is not null;
    /// <summary>What a click on the picture opens: the version shown, else the newest one built.</summary>
    StyleGroupViewModel? Opens => Shown.Group ?? Versions.Select(v => v.Group).OfType<StyleGroupViewModel>().MaxBy(g => g.Style.Built);
    [ObservableProperty] private string _noteText = "";
    public IRelayCommand OpenCommand { get; }
    public string Tip => Opens is { } g ? $"See {g.Title}'s pages" : $"Tick {Name}";

    public bool HasChoice => Versions.Any(v => v.Choice is not null);
    /// <summary>Ticked while any version is: ticking takes the version in the picture, unticking clears them all.</summary>
    public bool IsTicked
    {
        get => Versions.Any(v => v.Choice?.IsChecked == true);
        set
        {
            if (value == IsTicked) return;
            if (value) Shown.Choice?.IsChecked = true;
            else foreach (var v in Versions) v.Choice?.IsChecked = false;
        }
    }

    public StyleTileViewModel(ProductDefinition product, MergedStyle style, IReadOnlyList<StyleVersionViewModel> versions, Action<StyleGroupViewModel> open)
    {
        Name = style.Name;
        Versions = versions;
        _open = open;
        // To start with: a ticked version that is built, a ticked one, the newest built, else the first.
        _shown = versions.FirstOrDefault(v => v.Choice?.IsChecked == true && v.Group is not null) ?? versions.FirstOrDefault(v => v.Choice?.IsChecked == true)
            ?? versions.Where(v => v.Group is not null).MaxBy(v => v.Group!.Style.Built) ?? versions[0];
        foreach (var v in versions.Where(v => v.Choice is not null))
            v.Choice!.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(StyleChoiceViewModel.IsChecked)) return;
                if (v.Choice.IsChecked) Shown = v;
                else if (Shown == v) Shown = Versions.LastOrDefault(x => x.Choice?.IsChecked == true) ?? v;
                OnPropertyChanged(nameof(IsTicked));
                Note(_toBuild);
            };
        OpenCommand = new RelayCommand(() =>
        {
            if (Opens is { } g) _open(g);
            else IsTicked = !IsTicked;
        });
        Note([]);
    }

    /// <summary>Puts a built version in the picture, when its pages are opened.</summary>
    public void Show(StyleGroupViewModel group)
    {
        Shown = Versions.FirstOrDefault(v => v.Group == group) ?? Shown;
        Note(_toBuild);
    }

    /// <summary>The grey line: what is ticked but not built yet, else when the version shown was built.</summary>
    public void Note(IReadOnlyCollection<string> toBuild)
    {
        _toBuild = toBuild;
        var waiting = Versions.Where(v => v.Choice?.IsChecked == true && v.Group is null).ToList();
        if (waiting.Count > 0)
            NoteText = !HasVersions ? "Ticked, not built" : waiting.Count == 1 ? $"{waiting[0].Label} ticked, not built" : $"{waiting.Count} versions ticked, not built";
        else
            NoteText = Opens is { } g ? $"Built {g.BuiltText}" + (toBuild.Contains(g.Name) ? ", before the last save" : "") : "";
    }

    /// <summary>The sample's file name, without its folder: "map-ocm-style.jpg", "hole-coore-crenshaw.jpg".</summary>
    public static string SampleName(ProductDefinition product, string style)
    {
        var words = new string(style.ToLowerInvariant().Select(ch => char.IsAsciiLetterOrDigit(ch) ? ch : ' ').ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return (product.Name == "Scorecard map" ? "map-" : "hole-") + string.Join('-', words) + ".jpg";
    }

    static Bitmap? SampleOf(string file)
    {
        if (Samples.TryGetValue(file, out var known)) return known;
        try
        {
            using var s = Avalonia.Platform.AssetLoader.Open(new Uri($"avares://CourseDesignerStudio/Assets/Styles/{file}"));
            return Samples[file] = new Bitmap(s);
        }
        catch (Exception) { return null; }   // no picture: the tile still has its name and tick (and tests run without a window)
    }
}

/// <summary>A gallery card: one built style, its cover (first page), page count and build time.</summary>
public partial class StyleGroupViewModel : ObservableObject
{
    public ProductStyle Style { get; }
    public string Name => Style.Name;
    /// <summary>The name on screen: "Modern, night" for a version of a merged style.</summary>
    public string Title { get; }
    /// <summary>The gallery tile it belongs to: "Modern".</summary>
    public string TileName { get; }
    public bool IsNewest { get; }
    public string BuiltText => Style.Built.ToString("d MMM HH:mm");
    public string Detail => (Style.Pages.Count > 1 ? $"{Style.Pages.Count} pages · " : "") + $"built {BuiltText}";
    public IReadOnlyList<PageItemViewModel> Pages { get; }
    /// <summary>The first page again, decoded larger for the card.</summary>
    public PageItemViewModel Cover { get; }
    public IRelayCommand OpenCommand { get; }

    public StyleGroupViewModel(ProductDefinition product, ProductStyle style, bool newest, Action<StyleGroupViewModel> open, Action<PageItemViewModel> pick)
    {
        Style = style;
        Title = product.TitleOf(style.Name);
        TileName = product.StyleTiles.First(t => t.Versions.Any(v => v.Style == style.Name)).Name;
        IsNewest = newest;
        Pages = style.Pages.Select(p => new PageItemViewModel(p, pick)).ToList();
        Cover = new PageItemViewModel(style.Pages[0], _ => open(this));
        OpenCommand = new RelayCommand(() => open(this));
    }
}

/// <summary>One version of a style on its tile: its button's words, its tick, and its pages when built.</summary>
public sealed class StyleVersionViewModel(ProductDefinition product, StyleVersion version, StyleChoiceViewModel? choice, StyleGroupViewModel? group)
{
    public string Label => version.Label;
    public StyleChoiceViewModel? Choice => choice;
    public StyleGroupViewModel? Group => group;
    public string SampleFile { get; } = StyleTileViewModel.SampleName(product, version.Style);
}

/// <summary>A button above an open style's page that turns to another built version of it.</summary>
public sealed class OpenVersionViewModel(string label, StyleGroupViewModel group, bool current, Action<StyleGroupViewModel> open)
{
    public string Label => label;
    public bool IsCurrent => current;
    public IRelayCommand OpenCommand { get; } = new RelayCommand(() => open(group));
}

/// <summary>One thumbnail in the "in other styles" row: clicking it opens that style on the same page.</summary>
public sealed class OtherStyleViewModel(StyleGroupViewModel group, PageItemViewModel page, Action<StyleGroupViewModel> open)
{
    public StyleGroupViewModel Group { get; } = group;
    public PageItemViewModel Page { get; } = page;
    public string Name => Group.Title;
    public IRelayCommand OpenCommand { get; } = new RelayCommand(() => open(group));
}

/// <summary>
/// One tick box for a product style. <paramref name="change"/> applies the tick and returns false when it is refused
/// (the last ticked style), and the box then springs back.
/// </summary>
public partial class StyleChoiceViewModel(string label, bool isChecked, Func<bool, bool> change) : ObservableObject
{
    public string Label { get; } = label;
    [ObservableProperty] private bool _isChecked = isChecked;

    partial void OnIsCheckedChanged(bool value)
    {
        if (!change(value)) Dispatcher.UIThread.Post(() => IsChecked = !value);
    }
}

public partial class PageItemViewModel(ProductPage page, Action<PageItemViewModel>? pick = null) : ObservableObject
{
    int _claimed;

    public ProductPage Page { get; } = page;
    public string Title => Page.Title;
    /// <summary>The page button's label: the hole number for "Hole 7", else the page's place in its style.</summary>
    public string Number => Title.StartsWith("Hole ", StringComparison.Ordinal) ? Title[5..] : Title;
    /// <summary>The hole a page is about, or 0.</summary>
    public int Hole => int.TryParse(Number, out int n) && Title == $"Hole {n}" ? n : 0;
    [ObservableProperty] private Bitmap? _thumbnail;
    /// <summary>The page shown large (its page button is filled).</summary>
    [ObservableProperty] private bool _isCurrent;

    /// <summary>True the first time only, so each thumbnail is decoded once.</summary>
    public bool ClaimThumbnail() => Interlocked.Exchange(ref _claimed, 1) == 0;

    [RelayCommand] private void Pick() => pick?.Invoke(this);
}
