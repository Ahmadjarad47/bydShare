using Android.Views;

namespace BydShare.Receiver.Controls;

/// <summary>MAUI view backed by a native SurfaceView (see <see cref="VideoSurfaceHandler"/>).</summary>
public class VideoSurface : Microsoft.Maui.Controls.View, ISurfaceHost
{
    private Surface? _surface;

    public Surface? Surface => _surface;

    public event Action<Surface?>? SurfaceChanged;

    internal void SetSurface(Surface? surface)
    {
        _surface = surface;
        SurfaceChanged?.Invoke(surface);
    }
}
