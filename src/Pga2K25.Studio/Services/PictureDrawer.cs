using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Pga2K25.Studio.Services;

/// <summary>
/// Draws one picture on a page away from the screen, so the window never waits for it. A picture asked for while another is
/// being drawn replaces it: only the newest is shown, and the ones between are never drawn.
/// </summary>
public sealed class PictureDrawer(Action<Bitmap> show, Action<Exception>? failed = null)
{
    Func<byte[]>? _next;
    bool _drawing;
    int _asked;

    /// <summary>Asks for a picture, from the screen's own thread. <paramref name="png"/> runs on another, so it takes copies of what it needs.</summary>
    public void Draw(Func<byte[]> png)
    {
        _asked++;
        _next = png;
        if (!_drawing) Start();
    }

    /// <summary>Forgets the picture asked for, when the page shows something else in its place.</summary>
    public void Cancel() { _asked++; _next = null; }

    void Start()
    {
        if (_next is not { } png) return;
        _next = null;
        _drawing = true;
        int asked = _asked;
        Task.Run(() =>
        {
            Bitmap? bitmap = null; Exception? error = null;
            try { bitmap = new Bitmap(new MemoryStream(png())); }
            catch (Exception ex) { error = ex; }
            Dispatcher.UIThread.Post(() =>
            {
                _drawing = false;
                if (asked == _asked) { if (bitmap is not null) show(bitmap); else failed?.Invoke(error!); }
                else bitmap?.Dispose();
                Start();
            });
        });
    }
}
