using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.VisualTree;
using Pga2K25.Studio.ViewModels;

namespace Pga2K25.Studio.Views;

/// <summary>
/// Routing Lab. Dragging is done with plain pointer events (press on a sequence card or pool hole, release over a
/// sequence card): no clipboard or drag-and-drop service is involved.
/// </summary>
public partial class RoutingLabView : UserControl
{
    object? _dragging;
    Point _start;
    bool _moved;

    // The .NET 8 SDK's Roslyn is too old for Avalonia 12's XAML source generator, so load by hand (as the other views do).
    public RoutingLabView()
    {
        AvaloniaXamlLoader.Load(this);
        AddHandler(PointerPressedEvent, OnPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, OnMoved, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, OnReleased, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    /// <summary>The sequence card or pool row under <paramref name="v"/>, if any (buttons inside a card don't start a drag).</summary>
    static object? ItemAt(Visual? v)
    {
        for (var c = v; c is not null; c = c.GetVisualParent())
        {
            if (c is Button && c is not null && c.DataContext is not RoutingCardViewModel) return null;
            if (c is StyledElement { DataContext: SequenceCardViewModel s } se && se.Classes.Contains("slot")) return s;
            if (c is StyledElement { DataContext: PoolRowViewModel p } pe && pe.Classes.Contains("pool")) return p;
        }
        return null;
    }

    void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _dragging = ItemAt(e.Source as Visual);
        _start = e.GetPosition(this);
        _moved = false;
    }

    void OnMoved(object? sender, PointerEventArgs e)
    {
        if (_dragging is null) return;
        var p = e.GetPosition(this);
        if (!_moved && Math.Abs(p.X - _start.X) + Math.Abs(p.Y - _start.Y) > 6) { _moved = true; Cursor = new Cursor(StandardCursorType.DragMove); }
    }

    void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        var from = _dragging;
        _dragging = null;
        Cursor = Cursor.Default;
        if (from is null || !_moved || DataContext is not RoutingLabViewModel lab) return;
        var hit = this.InputHitTest(e.GetPosition(this)) as Visual;
        if (ItemAt(hit) is not SequenceCardViewModel target) return;
        if (from is SequenceCardViewModel card) lab.MoveSlot(card.Slot, target.Slot);
        else if (from is PoolRowViewModel hole) lab.SwapIn(hole.Id, target.Slot);
        e.Handled = true;
    }
}
