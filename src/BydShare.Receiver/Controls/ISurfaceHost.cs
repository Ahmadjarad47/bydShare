using Android.Views;

namespace BydShare.Receiver.Controls;

/// <summary>Something that exposes a native video Surface whose lifetime comes and goes.</summary>
public interface ISurfaceHost
{
    /// <summary>The current valid surface, or null when destroyed.</summary>
    Surface? Surface { get; }

    /// <summary>Raised with the new surface on creation / null on destruction (may fire on any thread).</summary>
    event Action<Surface?>? SurfaceChanged;
}
