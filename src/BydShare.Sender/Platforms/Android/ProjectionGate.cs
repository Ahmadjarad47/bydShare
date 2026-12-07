using Android.Media.Projection;

namespace BydShare.Sender.Cast;

/// <summary>The live screen-capture objects shared with client sessions.</summary>
internal sealed record ProjectionContext(MediaProjection Projection, VirtualDisplayHost Display);

/// <summary>
/// Lets the server learn when screen-capture consent becomes (un)available, so a receiver that connects
/// before the user approved can simply wait.
/// </summary>
internal sealed class ProjectionGate
{
    private readonly object _lock = new();
    private ProjectionContext? _current;
    private TaskCompletionSource<ProjectionContext> _available = NewSource();

    public ProjectionContext? Current
    {
        get { lock (_lock) return _current; }
    }

    public void Set(ProjectionContext context)
    {
        lock (_lock)
        {
            _current = context;
            _available.TrySetResult(context);
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _current = null;
            if (_available.Task.IsCompleted) _available = NewSource();
        }
    }

    public Task<ProjectionContext> WaitAsync()
    {
        lock (_lock) return _current != null ? Task.FromResult(_current) : _available.Task;
    }

    private static TaskCompletionSource<ProjectionContext> NewSource() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
