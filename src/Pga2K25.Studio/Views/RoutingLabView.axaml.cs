using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Pga2K25.Studio.ViewModels;

namespace Pga2K25.Studio.Views;

/// <summary>
/// Routing Lab. Dragging is done with plain pointer events, captured by the page once a press has moved a few pixels:
/// from a row of the sequence, an out-of-play row or a badge on the map, to a place in the sequence (a gold line: the
/// hole moves there and the holes between shift), to a badge on the map (the two swap) or onto a row (an out-of-play
/// hole takes that slot). A dark tag follows the pointer and the drop target is marked in gold; the map redraws on drop.
/// </summary>
public partial class RoutingLabView : UserControl
{
    /// <summary>What is being dragged: a slot of the sequence, or an out-of-play hole by its club number.</summary>
    sealed record Drag(int? Slot, int? HoleId, string Label);

    /// <summary>Where it would land: a line above a sequence row, a sequence row, an out-of-play row or a map badge.</summary>
    sealed record Target(int? Before, int? Slot, int? HoleId, bool OnMap, Rect Mark);

    Drag? _drag;
    Point _start;
    bool _moved;
    readonly Canvas _layer;
    readonly Border _line, _box, _ghost;
    readonly TextBlock _ghostText;
    readonly ScrollViewer _page;
    readonly DispatcherTimer _edgeScroll = new() { Interval = TimeSpan.FromMilliseconds(30) };
    Point _last;

    /// <summary>How near the page's top or bottom edge (px) a drag starts the page scrolling, and its fastest step per tick.</summary>
    public const double EdgeZone = 56, EdgeStep = 24;

    /// <summary>
    /// How far the page scrolls in one tick while a drag is held <paramref name="y"/> px down a page
    /// <paramref name="height"/> px tall: up near the top, down near the bottom, faster the nearer the edge, none between.
    /// </summary>
    public static double EdgeScrollStep(double y, double height)
    {
        if (height <= 2 * EdgeZone) return 0;
        if (y < EdgeZone) return -EdgeStep * (EdgeZone - Math.Max(0, y)) / EdgeZone;
        if (y > height - EdgeZone) return EdgeStep * (Math.Min(height, y) - (height - EdgeZone)) / EdgeZone;
        return 0;
    }

    // The .NET 8 SDK's Roslyn is too old for Avalonia 12's XAML source generator, so load by hand (as the other views do).
    public RoutingLabView()
    {
        AvaloniaXamlLoader.Load(this);
        _layer = this.FindControl<Canvas>("DragLayer")!;
        _line = this.FindControl<Border>("DropLine")!;
        _box = this.FindControl<Border>("DropBox")!;
        _ghost = this.FindControl<Border>("Ghost")!;
        _ghostText = this.FindControl<TextBlock>("GhostText")!;
        _page = this.FindControl<ScrollViewer>("Page")!;
        // A small window has no room for three columns: the routings and checks go under the map.
        var columns = this.FindControl<Grid>("Columns")!;
        var checks = this.FindControl<StackPanel>("Checks")!;
        SizeChanged += (_, e) =>
        {
            bool narrow = e.NewSize.Width < 980;
            columns.ColumnDefinitions = new ColumnDefinitions(narrow ? "310,*" : "310,*,330");
            Grid.SetColumn(checks, narrow ? 1 : 2);
            Grid.SetRow(checks, narrow ? 1 : 0);
            Grid.SetRowSpan(columns.Children[0], narrow ? 2 : 1);
        };
        _edgeScroll.Tick += (_, _) => ScrollWhileDragging();
        AddHandler(KeyDownEvent, OnKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);   // before the page's ScrollViewer takes the arrow keys
        // While a drag holds the pointer, the wheel still scrolls the page.
        AddHandler(PointerWheelChangedEvent, (_, e) =>
        {
            if (_drag is null || !_moved) return;
            _page.Offset = _page.Offset.WithY(Math.Clamp(_page.Offset.Y - e.Delta.Y * 60, 0, Math.Max(0, _page.Extent.Height - _page.Viewport.Height)));
            Show(TargetAt(_last));
            e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, OnPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, OnMoved, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, OnReleased, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        // Only the page's own capture ending cancels a drag (a child giving up its capture to the page must not).
        AddHandler(PointerCaptureLostEvent, (_, e) => { if (ReferenceEquals(e.Source, this)) End(); }, Avalonia.Interactivity.RoutingStrategies.Bubble);
    }

    RoutingLabViewModel? Lab => DataContext as RoutingLabViewModel;
    Image? MapImageControl => this.FindControl<Image>("MapImage");

    /// <summary>The sequence row or out-of-play row under <paramref name="v"/>, with its control (buttons inside a row don't drag).</summary>
    static (object? Item, Control? Row) RowAt(Visual? v)
    {
        for (var c = v; c is not null; c = c.GetVisualParent())
        {
            if (c is Button) return (null, null);
            if (c is Control { DataContext: SequenceCardViewModel s } se && se.Classes.Contains("slot")) return (s, se);
            if (c is Control { DataContext: PoolRowViewModel p } pe && pe.Classes.Contains("pool")) return (p, pe);
        }
        return (null, null);
    }

    /// <summary>The map badge under a point on the page, and its circle on the page.</summary>
    (Pga2K25.Routing.RoutingMap.BadgeSpot Spot, Rect Mark)? BadgeAt(Point onPage)
    {
        if (MapImageControl is not { } img || Lab is not { } lab || img.Bounds.Width < 1) return null;
        if (this.TranslatePoint(onPage, img) is not { } p) return null;
        double s = Math.Min(img.Bounds.Width / RoutingLabViewModel.MapWidth, img.Bounds.Height / RoutingLabViewModel.MapHeight);
        double ox = (img.Bounds.Width - RoutingLabViewModel.MapWidth * s) / 2, oy = (img.Bounds.Height - RoutingLabViewModel.MapHeight * s) / 2;
        double x = (p.X - ox) / s, y = (p.Y - oy) / s;
        if (x < 0 || y < 0 || x > RoutingLabViewModel.MapWidth || y > RoutingLabViewModel.MapHeight) return null;
        var best = lab.Badges.Select(b => (b, d: Math.Sqrt((b.X - x) * (b.X - x) + (b.Y - y) * (b.Y - y))))
            .Where(t => t.d <= t.b.Radius * 1.8 + 4).OrderBy(t => t.d).Select(t => t.b).FirstOrDefault();
        if (best is null) return null;
        var centre = img.TranslatePoint(new Point(ox + best.X * s, oy + best.Y * s), this) ?? default;
        double r = best.Radius * s + 6;
        return (best, new Rect(centre.X - r, centre.Y - r, 2 * r, 2 * r));
    }

    Rect BoundsOnPage(Control c) => c.TranslatePoint(default, this) is { } at ? new Rect(at, c.Bounds.Size) : default;

    void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        _drag = null;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || Lab is null) return;
        _start = e.GetPosition(this);
        _moved = false;
        var (item, row) = RowAt(e.Source as Visual);
        if (item is SequenceCardViewModel card) { _drag = new Drag(card.Slot, null, $"Slot {card.Slot} · {card.From}"); row!.Focus(NavigationMethod.Pointer); }
        else if (item is PoolRowViewModel hole) _drag = new Drag(null, hole.Id, $"Club {hole.Id} (out of play)");
        else if (e.Source is Visual v && MapImageControl is { } img && (v == img || v.GetVisualAncestors().Contains(img)) && BadgeAt(_start) is { } b)
            _drag = b.Spot.Slot is { } slot ? new Drag(slot, null, $"Slot {slot} · club {b.Spot.HoleId}") : new Drag(null, b.Spot.HoleId, $"Club {b.Spot.HoleId} (out of play)");
    }

    void OnMoved(object? sender, PointerEventArgs e)
    {
        if (_drag is null) return;
        var p = e.GetPosition(this);
        if (!_moved)
        {
            if (Math.Abs(p.X - _start.X) + Math.Abs(p.Y - _start.Y) <= 6) return;
            _moved = true;
            e.Pointer.Capture(this);   // from here on every move and the release come to the page, whatever is under the pointer
            Cursor = new Cursor(StandardCursorType.DragMove);
            _ghostText.Text = _drag.Label;
            _ghost.IsVisible = true;
            _edgeScroll.Start();
        }
        _last = p;
        Canvas.SetLeft(_ghost, p.X + 14); Canvas.SetTop(_ghost, p.Y + 10);
        Show(TargetAt(p));
        e.Handled = true;
    }

    void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        var drag = _drag;
        bool moved = _moved;
        if (drag is null || !moved)
        {
            // Not a drag: leave the release alone, so a button or tick box under the pointer still gets its click.
            // (A button clicks only while it holds the pointer; releasing the capture here would cancel the click.)
            _drag = null;
            return;
        }
        var target = TargetAt(e.GetPosition(this));
        End();
        e.Pointer.Capture(null);
        if (Lab is not { } lab) return;
        e.Handled = true;
        if (target is null) return;
        Apply(lab, drag, target);
    }

    /// <summary>Where a drag at <paramref name="p"/> would land, or null for nowhere.</summary>
    Target? TargetAt(Point p)
    {
        if (_drag is null) return null;
        if (BadgeAt(p) is { } b)
        {
            // A slot onto a slot swaps; an out-of-play hole onto a slot plays there; a slot onto a grey badge brings that hole in.
            if (b.Spot.Slot is { } to && to != _drag.Slot) return new Target(null, to, null, true, b.Mark);
            if (b.Spot.Slot is null && _drag.Slot is not null) return new Target(null, null, b.Spot.HoleId, true, b.Mark);
            return null;
        }
        var (item, row) = RowAt(this.InputHitTest(p) as Visual);
        if (row is null) return null;
        var box = BoundsOnPage(row);
        if (item is SequenceCardViewModel card)
        {
            if (_drag.HoleId is not null) return new Target(null, card.Slot, null, false, box);   // an out-of-play hole takes this slot
            int before = p.Y < box.Center.Y ? card.Slot : card.Slot + 1;
            if (_drag.Slot is { } from && RoutingLabViewModel.DropSlot(from, before) == from) return null;
            double y = p.Y < box.Center.Y ? box.Top - 3 : box.Bottom + 1;
            return new Target(before, null, null, false, new Rect(box.Left - 4, y, box.Width + 8, 4));
        }
        if (item is PoolRowViewModel hole && _drag.Slot is not null) return new Target(null, null, hole.Id, false, box);
        return null;
    }

    void Show(Target? t)
    {
        _line.IsVisible = t?.Before is not null;
        _box.IsVisible = t is not null && t.Before is null;
        if (t is null) return;
        var mark = t.Before is not null ? _line : _box;
        Canvas.SetLeft(mark, t.Mark.X); Canvas.SetTop(mark, t.Mark.Y);
        mark.Width = t.Mark.Width; mark.Height = t.Mark.Height;
    }

    static void Apply(RoutingLabViewModel lab, Drag d, Target t)
    {
        if (d.Slot is { } from)
        {
            if (t.Before is { } before) lab.MoveSlot(from, RoutingLabViewModel.DropSlot(from, before));
            else if (t.Slot is { } to) lab.SwapSlots(from, to);
            else if (t.HoleId is { } id) lab.SwapIn(id, from);
        }
        else if (d.HoleId is { } id && t.Slot is { } slot) lab.SwapIn(id, slot);
    }

    /// <summary>A drag held near the page's top or bottom scrolls it, and the drop mark follows what is now under the pointer.</summary>
    void ScrollWhileDragging()
    {
        if (_drag is null || !_moved) { _edgeScroll.Stop(); return; }
        if (this.TranslatePoint(_last, _page) is not { } at) return;
        double step = EdgeScrollStep(at.Y, _page.Bounds.Height);
        if (step == 0) return;
        double max = Math.Max(0, _page.Extent.Height - _page.Viewport.Height), y = Math.Clamp(_page.Offset.Y + step, 0, max);
        if (y == _page.Offset.Y) return;
        _page.Offset = _page.Offset.WithY(y);
        Show(TargetAt(_last));
    }

    /// <summary>
    /// Keys on a focused sequence row: Alt+Up / Alt+Down move its hole one place (focus follows it), Up / Down move the
    /// focus to the row above or below.
    /// </summary>
    void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (Lab is not { } lab || e.Key is not (Key.Up or Key.Down)) return;
        if (FocusOf(e.Source) is not { DataContext: SequenceCardViewModel card }) return;
        int to = card.Slot + (e.Key == Key.Up ? -1 : 1);
        if (to < 1 || to > lab.Sequence.Count) { e.Handled = true; return; }
        if (e.KeyModifiers == KeyModifiers.Alt) lab.MoveSlot(card.Slot, to);
        else if (e.KeyModifiers != KeyModifiers.None) return;
        e.Handled = true;
        // The rows are made again after a move: focus the one now at the target slot once they are laid out.
        Dispatcher.UIThread.Post(() => SlotRow(to)?.Focus(NavigationMethod.Directional), DispatcherPriority.Loaded);
    }

    static Control? FocusOf(object? source)
    {
        for (var c = source as Visual; c is not null; c = c.GetVisualParent())
            if (c is Control { DataContext: SequenceCardViewModel } r && r.Classes.Contains("slot")) return r;
        return null;
    }

    Control? SlotRow(int slot) => this.FindControl<ItemsControl>("SequenceList")?.GetVisualDescendants().OfType<Control>()
        .FirstOrDefault(c => c.Classes.Contains("slot") && c.DataContext is SequenceCardViewModel s && s.Slot == slot);

    void End()
    {
        _edgeScroll.Stop();
        _drag = null;
        _moved = false;
        _ghost.IsVisible = _line.IsVisible = _box.IsVisible = false;
        Cursor = Cursor.Default;
    }
}
