using System.Buffers;
using System.Diagnostics;
using System.Threading.Channels;
using BydShare.Protocol;

namespace BydShare.Sender.Cast;

/// <summary>
/// Moves encoded frames from the encoder thread to the socket with simple backpressure: when the writer is
/// behind (more than <see cref="MaxPending"/> frames queued, or one send in flight for too long) non-key frames
/// are dropped; the stream is then "broken" until the next key frame, so a sync frame is requested as soon as
/// the queue has drained.
/// </summary>
internal sealed class FrameSender : IDisposable
{
    private const int MaxPending = 2;
    private static readonly long SlowSendTicks = Stopwatch.Frequency / 10; // 100 ms

    private readonly PacketWriter _writer;
    private readonly Action _requestKeyFrame;
    private readonly Channel<EncodedFrame> _queue =
        Channel.CreateUnbounded<EncodedFrame>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });

    private int _pending;
    private long _inFlightSince; // Stopwatch ticks, 0 = idle
    private volatile bool _waitingForKey;
    private volatile bool _syncRequested;

    public long DroppedFrames { get; private set; }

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
            DroppedFrames++;
            ArrayPool<byte>.Shared.Return(frame.Buffer);
            RequestSyncIfCaughtUp();
            return;
        }
        Push(frame);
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
            Volatile.Write(ref _inFlightSince, Stopwatch.GetTimestamp());
            try
            {
                await _writer.WriteAsync(PacketType.Video, frame.Flags, frame.PtsUs,
                    frame.Buffer.AsMemory(0, frame.Length), ct).ConfigureAwait(false);
            }
            finally
            {
                Volatile.Write(ref _inFlightSince, 0);
                ArrayPool<byte>.Shared.Return(frame.Buffer);
                Interlocked.Decrement(ref _pending);
            }
            if (_waitingForKey) RequestSyncIfCaughtUp();
        }
    }

    public void Dispose()
    {
        _queue.Writer.TryComplete();
        while (_queue.Reader.TryRead(out var frame))
            ArrayPool<byte>.Shared.Return(frame.Buffer);
    }
}
