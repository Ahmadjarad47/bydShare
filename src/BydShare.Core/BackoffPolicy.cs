namespace BydShare.Core;

/// <summary>Exponential backoff with a cap; <see cref="Reset"/> after a success.</summary>
public sealed class BackoffPolicy
{
    private readonly TimeSpan _initial;
    private readonly TimeSpan _max;
    private readonly double _factor;
    private TimeSpan _current;

    public BackoffPolicy(TimeSpan initial, TimeSpan max, double factor = 1.6)
    {
        if (initial <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(initial));
        if (max < initial) throw new ArgumentOutOfRangeException(nameof(max));
        if (factor < 1) throw new ArgumentOutOfRangeException(nameof(factor));
        _initial = initial;
        _max = max;
        _factor = factor;
        _current = initial;
    }

    /// <summary>Returns the delay to wait now and grows the next one.</summary>
    public TimeSpan Next()
    {
        var result = _current;
        _current = TimeSpan.FromMilliseconds(Math.Min(_max.TotalMilliseconds, _current.TotalMilliseconds * _factor));
        return result;
    }

    public void Reset() => _current = _initial;
}
