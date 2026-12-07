using Android.Content;
using Android.Hardware.Display;
using Android.OS;
using Android.Views;

namespace BydShare.Sender.Cast;

/// <summary>Raises <see cref="Changed"/> (debounced) when the default display rotates or resizes.</summary>
internal sealed class ScreenChangeWatcher : Java.Lang.Object, DisplayManager.IDisplayListener
{
    private const int DebounceMs = 400;

    private readonly DisplayManager _displays;
    private readonly Handler _handler = new(Looper.MainLooper!);
    private readonly Java.Lang.IRunnable _fire;

    public event Action? Changed;

    public ScreenChangeWatcher(Context context)
    {
        _displays = (DisplayManager)context.GetSystemService(Context.DisplayService)!;
        _fire = new Java.Lang.Runnable(() => Changed?.Invoke());
        _displays.RegisterDisplayListener(this, _handler);
    }

    public void OnDisplayAdded(int displayId) { }

    public void OnDisplayRemoved(int displayId) { }

    public void OnDisplayChanged(int displayId)
    {
        if (displayId != Display.DefaultDisplay) return;
        _handler.RemoveCallbacks(_fire);
        _handler.PostDelayed(_fire, DebounceMs);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _handler.RemoveCallbacks(_fire);
            _displays.UnregisterDisplayListener(this);
        }
        base.Dispose(disposing);
    }
}
