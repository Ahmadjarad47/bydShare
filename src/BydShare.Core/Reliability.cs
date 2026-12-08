namespace BydShare.Core;

/// <summary>
/// Holds a value that may or may not exist yet and lets callers wait for it without polling.
/// Used for the screen-capture grant: a receiver that connects first simply awaits it.
/// </summary>
public sealed class AsyncGate<T> where T : class
{
    private readonly object _lock = new();
    private T? _current;
    private TaskCompletionSource<T> _available = NewSource();

    public T? Current
    {
        get { lock (_lock) return _current; }
    }

    public void Set(T value)
    {
        lock (_lock)
        {
            _current = value;
            _available.TrySetResult(value);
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

    /// <returns>The value, or null when <paramref name="timeout"/> elapsed first.</returns>
    /// <exception cref="OperationCanceledException">When <paramref name="ct"/> is cancelled.</exception>
    public async Task<T?> WaitAsync(TimeSpan timeout, CancellationToken ct)
    {
        Task<T> available;
        lock (_lock)
        {
            if (_current != null) return _current;
            available = _available.Task;
        }

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var delay = Task.Delay(timeout, cts.Token);
        var done = await Task.WhenAny(available, delay).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        cts.Cancel(); // stop the timer
        return done == available ? await available.ConfigureAwait(false) : null;
    }

    private static TaskCompletionSource<T> NewSource() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}

/// <summary>Detects a peer that went silent (e.g. a car switched off without closing the socket).</summary>
public sealed class StalenessTracker(TimeSpan limit)
{
    private long _lastMs;
    private bool _started;

    /// <summary>Records that something arrived from the peer (any packet counts).</summary>
    public void Touch(long nowMs)
    {
        _lastMs = nowMs;
        _started = true;
    }

    public bool IsStale(long nowMs) => _started && nowMs - _lastMs > limit.TotalMilliseconds;

    public void Stop() => _started = false;
}

/// <summary>
/// After a dropped frame, non-key frames are useless until the next key frame. This gate skips them and tells
/// the caller to ask for a key frame exactly once per loss.
/// </summary>
public sealed class KeyFrameGate
{
    private bool _needKey = true;
    private bool _requested;

    public bool WaitingForKeyFrame => _needKey;

    /// <summary>A (re)started stream: nothing can be decoded before a key frame.</summary>
    public void Reset()
    {
        _needKey = true;
        _requested = false;
    }

    /// <returns>True if this frame may be decoded.</returns>
    public bool Accept(bool isKeyFrame)
    {
        if (isKeyFrame)
        {
            _needKey = false;
            _requested = false;
            return true;
        }
        return !_needKey;
    }

    /// <summary>A frame was dropped or failed to decode.</summary>
    /// <returns>True when the caller should request a key frame now (once per loss).</returns>
    public bool MarkLost()
    {
        _needKey = true;
        if (_requested) return false;
        _requested = true;
        return true;
    }
}

/// <summary>One way of configuring the encoder; later attempts are progressively safer.</summary>
public readonly record struct EncoderAttempt(bool UseProfile, bool UseLowLatencyExtras);

public static class EncoderPlan
{
    /// <summary>Configure attempts in order: full settings, then without the profile, then bare essentials.</summary>
    public static IReadOnlyList<EncoderAttempt> Attempts(bool profileSupported)
    {
        var plan = new List<EncoderAttempt>();
        if (profileSupported) plan.Add(new EncoderAttempt(true, true));
        plan.Add(new EncoderAttempt(false, true));
        plan.Add(new EncoderAttempt(false, false));
        return plan;
    }

    public const int BitrateModeVbr = 1;
    public const int BitrateModeCbr = 2;

    /// <summary>CBR keeps latency predictable, but only when the encoder supports it.</summary>
    public static int ChooseBitrateMode(bool cbrSupported) => cbrSupported ? BitrateModeCbr : BitrateModeVbr;
}
