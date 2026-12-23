using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pga2K25.Studio.Services;

namespace Pga2K25.Studio.ViewModels;

/// <summary>
/// A built product's pages: thumbnails down the side, the selected page large, and open / rebuild actions. A product
/// that comes in several styles (hole illustrations, scorecard maps) opens on a gallery, one card per built style,
/// newest first; a card opens that style's pages alone (5.0).
/// </summary>
public partial class ProductViewerViewModel : ObservableObject
{
    /// <summary>Pages are shown at most this wide; the printed files are larger than any screen needs.</summary>
    const int MaxViewWidth = 3200;
    const int ThumbWidth = 180, CoverWidth = 360;

    readonly Func<Task> _build;
    readonly List<string> _pdfs;
    readonly int _pageCount;
    int _loadVersion;

    public ProductDefinition Product { get; }
    public string Name => Product.Name;

    /// <summary>The pages down the side: every page, or the open style's pages.</summary>
    public ObservableCollection<PageItemViewModel> Pages { get; } = [];

    /// <summary>The gallery's cards, newest build first; empty for a product with one look.</summary>
    public ObservableCollection<StyleGroupViewModel> Groups { get; } = [];

    /// <summary>The open style's page in each other style (the same hole), for switching style without losing the hole.</summary>
    public ObservableCollection<OtherStyleViewModel> OtherStyles { get; } = [];

    public bool IsGrouped => Groups.Count > 0;
    public bool Built => _pageCount > 0 || HasDocument;

    /// <summary>A text product's contents (the course book), shown in place of pages; null otherwise or when not built.</summary>
    public string? DocumentText { get; }
    public bool HasDocument => DocumentText is not null;
    public bool NotBuilt => !Built;
    public bool ShowGallery => IsGrouped && OpenGroup is null;
    public bool ShowPage => _pageCount > 0 && !ShowGallery;
    public bool HasPages => ShowPage;
    public bool ManyPages => ShowPage && Pages.Count > 1;
    /// <summary>The page buttons (1–18) above a style's page.</summary>
    public bool ShowNumbers => OpenGroup is not null && Pages.Count > 1;
    public bool ShowOthers => ShowNumbers && OtherStyles.Count > 0;
    public bool HasPdf => IsGrouped ? OpenGroup?.Style.Pdf is not null : _pdfs.Count > 0;
    public string OpenPdfLabel => OpenGroup is { } g ? $"Open {g.Name} PDF" : Product.DocumentLabel is { } d ? $"Open {d}" : "Open PDF";

    public bool HasPrevGroup => OpenGroup is { } g && Groups.IndexOf(g) > 0;
    public bool HasNextGroup => OpenGroup is { } g && Groups.IndexOf(g) < Groups.Count - 1;
    public string PrevGroupLabel => HasPrevGroup ? $"‹ {Groups[Groups.IndexOf(OpenGroup!) - 1].Name}" : "";
    public string NextGroupLabel => HasNextGroup ? $"{Groups[Groups.IndexOf(OpenGroup!) + 1].Name} ›" : "";
    public string OthersLabel => SelectedPage is { } p ? $"{p.Title} in other styles:" : "";

    /// <summary>The toolbar's bold text: the product in the gallery, "product · style" in a style, else the page.</summary>
    public string Heading => OpenGroup is { } g ? $"{Name} · {g.Name}" : IsGrouped ? Name : HasDocument ? Name : SelectedPage?.Title ?? "";

    /// <summary>The toolbar's grey text.</summary>
    public string Summary
    {
        get
        {
            if (!Built) return "Not built yet";
            if (HasDocument) return $"built {File.GetLastWriteTime(_pdfs[0]):d MMM HH:mm}";
            if (OpenGroup is { } g)
            {
                int at = SelectedPage is { } p ? Pages.IndexOf(p) + 1 : 0;
                return (Pages.Count > 1 && at > 0 ? $"{SelectedPage!.Title} · page {at} of {Pages.Count} · " : "") + $"built {g.BuiltText}";
            }
            if (IsGrouped)
                return $"{Groups.Count} style{(Groups.Count == 1 ? "" : "s")} · {_pageCount} pages · newest built {Groups[0].BuiltText}";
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
    public bool HasStyles => Styles.Count > 0;

    /// <summary>The label before the ticks: "Styles to build:" for looks, something else for a product's extras.</summary>
    public string StylesLabel { get; }

    /// <summary>The greens book's 3D green choices; null for every other product.</summary>
    public Green3DChoicesViewModel? Green3D { get; }
    public bool HasGreen3D => Green3D is not null;
    public TeeChoiceViewModel? Tee { get; }
    public bool HasTee => Tee is not null;

    public ProductViewerViewModel(ProductDefinition product, ProductPlace place, Func<Task> build,
        IReadOnlyList<StyleChoiceViewModel>? styles = null, Green3DChoicesViewModel? green3D = null, string stylesLabel = "Styles to build:",
        TeeChoiceViewModel? tee = null)
    {
        Product = product;
        Tee = tee;
        StylesLabel = stylesLabel;
        _build = build;
        Styles = styles ?? [];
        foreach (var s in Styles)
            s.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(StyleChoiceViewModel.IsChecked)) return;
                OnPropertyChanged(nameof(NeedsStyle));
                OnPropertyChanged(nameof(NeedsStyleToRebuild));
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
                Groups.Add(new StyleGroupViewModel(built[i], newest: i == 0 && built.Count > 1, Open, PickPage));
            _pageCount = built.Sum(s => s.Pages.Count);
            LoadThumbnails(Groups.Select(g => g.Cover), CoverWidth);
            // One style built: no gallery to choose from, so straight into its pages ("All styles" still shows the card).
            if (Groups.Count == 1) Open(Groups[0]);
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
        LoadThumbnails(group.Pages, ThumbWidth);
        SelectedPage = Pages.Count == 0 ? null : Pages[Math.Min(at, Pages.Count - 1)];
        RaiseLayout();
    }

    void PickPage(PageItemViewModel page)
    {
        if (Pages.Contains(page)) SelectedPage = page;
    }

    [RelayCommand] private void ShowAllStyles()
    {
        if (!IsGrouped) return;
        OpenGroup = null;
        Pages.Clear();
        SelectedPage = null;
        OtherStyles.Clear();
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
        foreach (var name in new[] { nameof(ShowGallery), nameof(ShowPage), nameof(HasPages), nameof(ManyPages), nameof(ShowNumbers), nameof(ShowOthers),
                     nameof(HasPdf), nameof(OpenPdfLabel), nameof(HasPrevGroup), nameof(HasNextGroup), nameof(PrevGroupLabel), nameof(NextGroupLabel),
                     nameof(Heading), nameof(Summary), nameof(OthersLabel) })
            OnPropertyChanged(name);
    }

    partial void OnSelectedPageChanged(PageItemViewModel? value)
    {
        foreach (var p in Pages) p.IsCurrent = p == value;
        RefreshOthers();
        RaiseLayout();
        if (value is null) return;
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

    /// <summary>A product that comes in styles, with none ticked: there is nothing to build until one is.</summary>
    public bool NeedsStyle => Product.StyleNames.Count > 0 && Styles.Count > 0 && !Styles.Any(s => s.IsChecked);
    public bool NeedsStyleToRebuild => NeedsStyle && Built;
    bool CanBuild => !NeedsStyle;

    [RelayCommand(CanExecute = nameof(CanBuild))] private Task Build() => _build();
}

/// <summary>A gallery card: one built style, its cover (first page), page count and build time.</summary>
public partial class StyleGroupViewModel : ObservableObject
{
    public ProductStyle Style { get; }
    public string Name => Style.Name;
    public bool IsNewest { get; }
    public string BuiltText => Style.Built.ToString("d MMM HH:mm");
    public string Detail => (Style.Pages.Count > 1 ? $"{Style.Pages.Count} pages · " : "") + $"built {BuiltText}";
    public IReadOnlyList<PageItemViewModel> Pages { get; }
    /// <summary>The first page again, decoded larger for the card.</summary>
    public PageItemViewModel Cover { get; }
    public IRelayCommand OpenCommand { get; }

    public StyleGroupViewModel(ProductStyle style, bool newest, Action<StyleGroupViewModel> open, Action<PageItemViewModel> pick)
    {
        Style = style;
        IsNewest = newest;
        Pages = style.Pages.Select(p => new PageItemViewModel(p, pick)).ToList();
        Cover = new PageItemViewModel(style.Pages[0], _ => open(this));
        OpenCommand = new RelayCommand(() => open(this));
    }
}

/// <summary>One thumbnail in the "in other styles" row: clicking it opens that style on the same page.</summary>
public sealed class OtherStyleViewModel(StyleGroupViewModel group, PageItemViewModel page, Action<StyleGroupViewModel> open)
{
    public StyleGroupViewModel Group { get; } = group;
    public PageItemViewModel Page { get; } = page;
    public string Name => Group.Name;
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
    [ObservableProperty] private Bitmap? _thumbnail;
    /// <summary>The page shown large (its page button is filled).</summary>
    [ObservableProperty] private bool _isCurrent;

    /// <summary>True the first time only, so each thumbnail is decoded once.</summary>
    public bool ClaimThumbnail() => Interlocked.Exchange(ref _claimed, 1) == 0;

    [RelayCommand] private void Pick() => pick?.Invoke(this);
}
