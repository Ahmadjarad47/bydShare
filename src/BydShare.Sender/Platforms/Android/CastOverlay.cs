using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Provider;
using Android.Runtime;
using Android.Views;

namespace BydShare.Sender.Cast;

/// <summary>
/// A 1x1 invisible, non-touchable overlay window. It can force landscape orientation for every app (so they
/// fill the car screen) and keep the screen on. It also counts as a visible window, which helps launching apps
/// from the background. Requires the "display over other apps" permission.
/// </summary>
internal sealed class CastOverlay : IDisposable
{
    private readonly Context _context;
    private IWindowManager? _windowManager;
    private Android.Views.View? _view;

    public CastOverlay(Context context) => _context = context;

    public static bool CanShow(Context context) => Settings.CanDrawOverlays(context);

    public void Show(bool forceLandscape, bool keepScreenOn)
    {
        if (_view != null || !CanShow(_context) || (!forceLandscape && !keepScreenOn)) return;

        var flags = WindowManagerFlags.NotFocusable | WindowManagerFlags.NotTouchable | WindowManagerFlags.LayoutNoLimits;
        if (keepScreenOn) flags |= WindowManagerFlags.KeepScreenOn;

        var parameters = new WindowManagerLayoutParams(1, 1, WindowManagerTypes.ApplicationOverlay, flags, Format.Transparent)
        {
            Gravity = GravityFlags.Top | GravityFlags.Start,
            ScreenOrientation = forceLandscape ? ScreenOrientation.SensorLandscape : ScreenOrientation.Unspecified,
        };

        try
        {
            _windowManager = _context.GetSystemService(Context.WindowService)!.JavaCast<IWindowManager>();
            _view = new Android.Views.View(_context);
            _windowManager.AddView(_view, parameters);
        }
        catch (Exception ex)
        {
            BydLog.E("Overlay failed", ex);
            _view = null;
        }
    }

    public void Dispose()
    {
        var view = _view;
        _view = null;
        if (view == null) return;
        try { _windowManager?.RemoveView(view); }
        catch (Exception ex) { BydLog.W($"Overlay removal failed: {ex.Message}"); }
        view.Dispose();
    }
}
