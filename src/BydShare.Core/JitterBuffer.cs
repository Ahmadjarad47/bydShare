namespace BydShare.Core;

/// <summary>
/// Small audio jitter buffer. Playback starts once <c>targetMs</c> is buffered (priming); if more than
/// <c>maxMs</c> accumulates, the oldest chunks are dropped down to the target so latency stays bounded.
/// Takes ownership of pushed arrays; discarded ones are handed to the <c>discard</c> callback.
/// </summary>
public sealed class JitterBuffer
{
    private readonly object _lock = new();
    private readonly Queue<(byte[] Data, int Length)> _queue = new();
    private readonly int _bytesPerMs;
    private readonly int _targetMs;
    private readonly int _maxMs;
    private readonly Action<byte[]>? _discard;
    private int _bytes;
    private bool _primed;

    public JitterBuffer(int bytesPerMs, int targetMs = 50, int maxMs = 150, Action<byte[]>? discard = null)
    {
        if (bytesPerMs <= 0) throw new ArgumentOutOfRangeException(nameof(bytesPerMs));
        if (maxMs < targetMs) throw new ArgumentOutOfRangeException(nameof(maxMs));
        _bytesPerMs = bytesPerMs;
        _targetMs = targetMs;
        _maxMs = maxMs;
        _discard = discard;
    }

    public long DroppedChunks { get; private set; }
    public long Underruns { get; private set; }

    public int BufferedMs
    {
        get { lock (_lock) return _bytes / _bytesPerMs; }
    }

    public void Push(byte[] data, int length)
    {
        lock (_lock)
        {
            _queue.Enqueue((data, length));
            _bytes += length;
            if (_bytes / _bytesPerMs <= _maxMs) return;

            while (_bytes / _bytesPerMs > _targetMs && _queue.Count > 1)
            {
                var old = _queue.Dequeue();
                _bytes -= old.Length;
                DroppedChunks++;
                _discard?.Invoke(old.Data);
            }
        }
    }

    public bool TryPop(out byte[] data, out int length)
    {
        lock (_lock)
        {
            data = [];
            length = 0;
            if (!_primed)
            {
                if (_bytes / _bytesPerMs < _targetMs) return false;
                _primed = true;
            }
            if (_queue.Count == 0)
            {
                _primed = false;
                Underruns++;
                return false;
            }
            (data, length) = _queue.Dequeue();
            _bytes -= length;
            return true;
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            while (_queue.Count > 0) _discard?.Invoke(_queue.Dequeue().Data);
            _bytes = 0;
            _primed = false;
        }
    }
}
