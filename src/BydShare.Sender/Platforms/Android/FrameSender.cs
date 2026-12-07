using System.Buffers;
using System.Diagnostics;
using System.Threading.Channels;
using BydShare.Core;
using BydShare.Protocol;

namespace BydShare.Sender.Cast;

/// <summary>
/// Moves encoded frames from the encoder thread to the socket with simple backpressure: when the writer is
/// behind (more than <see cref="MaxPending"/> frames queued, or one send in flight for too long) non-key frames
/// are dropped; the stream is then "broken" until the next key frame, so a sync frame is requested as soon as
/// the queue has drained. Also exposes link-health samples for the bitrate controller.
/// </summary>
internal sealed class FrameSender : IDisposable
{
    private const int MaxPending = 2;
    private static readonly long SlowSendTicks = Stopwatch.Frequency / 10; // 100 ms

    private readonly PacketWriter _writer;
    private readonly Action _requestKeyFrame;
    private readonly Channel<EncodedFrame> _queue =
        Channel.CreateUnbounded<EncodedFrame>(new UnboundedChannelOptions { SingleReader = false, SingleWriter = true });

    private int _pending;
    private long _inFlightSince; // Stopwatch ticks, 0 = idle
    private long _maxSendTicks;  // longest completed send since the last sample
    private long _dropped;
    private long _droppedAtLastSample;
    private volatile bool _waitingForKey;
    private volatile bool _syncRequested;

    public long DroppedFrames => Interlocked.Read(ref _dropped);

    public FrameSender(PacketWriter writer, Action requestKeyFrame)
    {
        _writer = writer;
        _requestKeyFrame = requestKeyFrame;
    }

    /// <summary>Called from the encoder drain thread. Takes ownership of the frame's pooled buffer.</summary>
    public void Enqueue(EncodedFrame frame)
    {
        if (frame.IsCodecConfig || frame.IsKeyFrame)
        {
            if (frame.IsKeyFrame) { _waitingForKey = false; _syncRequested = false; }
            Push(frame);
            return;
        }

        if (_waitingForKey || IsBehind())
        {
            _waitingForKey = true;
            Interlocked.Increment(ref _dropped);
            ArrayPool<byte>.Shared.Return(frame.Buffer);
            RequestSyncIfCaughtUp();
            return;
        }
        Push(frame);
    }

    /// <summary>Discards everything queued (used when the encoder is replaced after a size change).</summary>
    public void Reset()
    {
        while (_queue.Reader.TryRead(out var frame))
        {
            Interlocked.Decrement(ref _pending);
            ArrayPool<byte>.Shared.Return(frame.Buffer);
        }
        _waitingForKey = false;
        _syncRequested = false;
    }

    /// <summary>Health of the send path since the previous call (about once a second).</summary>
    public LinkSample TakeSample()
    {
        long dropped = DroppedFrames;
        int droppedDelta = (int)(dropped - _droppedAtLastSample);
        _droppedAtLastSample = dropped;

        long worst = Interlocked.Exchange(ref _maxSendTicks, 0);
        long since = Volatile.Read(ref _inFlightSince);
        if (since != 0) worst = Math.Max(worst, Stopwatch.GetTimestamp() - since);
        return new LinkSample(Volatile.Read(ref _pending), droppedDelta, worst * 1000.0 / Stopwatch.Frequency);
    }

    private bool IsBehind()
    {
        if (Volatile.Read(ref _pending) > MaxPending) return true;
        long since = Volatile.Read(ref _inFlightSince);
        return since != 0 && Stopwatch.GetTimestamp() - since > SlowSendTicks;
    }

    private void Push(EncodedFrame frame)
    {
        Interlocked.Increment(ref _pending);
        if (!_queue.Writer.TryWrite(frame))
        {
            Interlocked.Decrement(ref _pending);
            ArrayPool<byte>.Shared.Return(frame.Buffer);
        }
    }

    private void RequestSyncIfCaughtUp()
    {
        if (_syncRequested || Volatile.Read(ref _pending) != 0) return;
        _syncRequested = true;
        _requestKeyFrame();
    }

    public async Task RunAsync(CancellationToken ct)
    {
        await foreach (var frame in _queue.Reader.ReadAllAsync(ct).ConfigureAwait(false))
        {
            long start = Stopwatch.GetTimestamp();
            Volatile.Write(ref _inFlightSince, start);
            try
            {
                await _writer.WriteAsync(PacketType.Video, frame.Flags, frame.PtsUs,
                    frame.Buffer.AsMemory(0, frame.Length), ct).ConfigureAwait(false);
            }
            finally
            {
                long took = Stopwatch.GetTimestamp() - start;
                Volatile.Write(ref _inFlightSince, 0);
                long seen;
                while (took > (seen = Interlocked.Read(ref _maxSendTicks)) &&
                       Interlocked.CompareExchange(ref _maxSendTicks, took, seen) != seen) { }
                ArrayPool<byte>.Shared.Return(frame.Buffer);
                Interlocked.Decrement(ref _pending);
            }
            if (_waitingForKey) RequestSyncIfCaughtUp();
        }
    }

    public void Dispose()
    {
        _queue.Writer.TryComplete();
        Reset();
    }
}
