using Avalonia.Threading;

namespace Pga2K25.Studio.Services;

/// <summary>Runs a save once typing pauses, so a page needs no Save button and doesn't write on every key.</summary>
public sealed class SaveSoon
{
    readonly DispatcherTimer _timer;
    readonly Action _save;

    public SaveSoon(Action save, double seconds = 0.8)
    {
        _save = save;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        _timer.Tick += (_, _) => Now();
    }

    /// <summary>Something changed: save when nothing more has for a moment.</summary>
    public void Touch() { _timer.Stop(); _timer.Start(); }

    /// <summary>Saves at once if anything is waiting (the page is being left).</summary>
    public void Flush() { if (_timer.IsEnabled) Now(); }

    void Now() { _timer.Stop(); _save(); }
}
