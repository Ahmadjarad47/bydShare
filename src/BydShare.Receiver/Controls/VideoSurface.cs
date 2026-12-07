using Android.Views;
using BydShare.Protocol;

namespace BydShare.Receiver.Controls;

/// <summary>A pointer event in view pixels, plus the view size it was measured against.</summary>
public readonly record struct RawTouch(TouchAction Action, int PointerId, float X, float Y, float ViewWidth, float ViewHeight);

/// <summary>MAUI view backed by a native SurfaceView (see <see cref="VideoSurfaceHandler"/>).</summary>
public class VideoSurface : Microsoft.Maui.Controls.View, ISurfaceHost
{
    private Surface? _surface;

    public Surface? Surface => _surface;

    public event Action<Surface?>? SurfaceChanged;

    /// <summary>Raised for every pointer change on the native view (already rate-limited for moves).</summary>
    public event Action<RawTouch>? TouchReceived;

    internal void SetSurface(Surface? surface)
    {
        _surface = surface;
        SurfaceChanged?.Invoke(surface);
    }

    internal void RaiseTouch(RawTouch touch) => TouchReceived?.Invoke(touch);
}
