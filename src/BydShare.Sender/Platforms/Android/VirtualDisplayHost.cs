using Android.Hardware.Display;
using Android.Media.Projection;
using Android.Views;

namespace BydShare.Sender.Cast;

/// <summary>
/// Owns the single VirtualDisplay of a MediaProjection. Android 14+ allows createVirtualDisplay only once per
/// projection token, so the display is created once (without a surface) and re-targeted per client via
/// Resize + SetSurface. Seam for rotation handling (phase 6): call <see cref="Attach"/> again with a new size.
/// </summary>
internal sealed class VirtualDisplayHost : IDisposable
{
    private const DisplayFlags AutoMirrorFlag = (DisplayFlags)16; // VIRTUAL_DISPLAY_FLAG_AUTO_MIRROR

    private VirtualDisplay? _display;

    private VirtualDisplayHost(VirtualDisplay display) => _display = display;

    /// <summary>The caller must have registered a MediaProjection.Callback already (required on Android 14+).</summary>
    public static VirtualDisplayHost Create(MediaProjection projection, ScreenSize initial)
    {
        var display = projection.CreateVirtualDisplay(
            "BydShare", initial.Width, initial.Height, initial.DensityDpi,
            AutoMirrorFlag, null, null, null)
            ?? throw new InvalidOperationException("CreateVirtualDisplay returned null");
        return new VirtualDisplayHost(display);
    }

    public void Attach(int width, int height, int densityDpi, Surface surface)
    {
        var d = _display ?? throw new ObjectDisposedException(nameof(VirtualDisplayHost));
        d.Resize(width, height, densityDpi);
        d.Surface = surface;
    }

    public void Detach()
    {
        try { if (_display != null) _display.Surface = null; }
        catch (Exception ex) { BydLog.W($"Detach failed: {ex.Message}"); }
    }

    public void Dispose()
    {
        var d = _display;
        _display = null;
        try { d?.Release(); }
        catch (Exception ex) { BydLog.W($"VirtualDisplay release failed: {ex.Message}"); }
        d?.Dispose();
    }
}
