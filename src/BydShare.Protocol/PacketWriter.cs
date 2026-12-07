using System.Buffers;

namespace BydShare.Protocol;

/// <summary>Thread-safe packet writer: header + payload go out in a single write.</summary>
public sealed class PacketWriter(Stream stream, int maxPayload = ProtocolConstants.MaxPayloadSize) : IDisposable
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private int _pending;

    /// <summary>Number of writes currently queued or in flight (for backpressure decisions).</summary>
    public int PendingWrites => Volatile.Read(ref _pending);

    public Task WriteAsync(PacketType type, PacketFlags flags, long ptsUs, ReadOnlyMemory<byte> payload, CancellationToken ct = default)
        => WriteCoreAsync(type, flags, ptsUs, payload, ct);

    public Task WriteAsync(PacketType type, ReadOnlyMemory<byte> payload = default, CancellationToken ct = default)
        => WriteCoreAsync(type, PacketFlags.None, 0, payload, ct);

    private async Task WriteCoreAsync(PacketType type, PacketFlags flags, long ptsUs, ReadOnlyMemory<byte> payload, CancellationToken ct)
    {
        if (payload.Length > maxPayload)
            throw new ArgumentException($"Payload length {payload.Length} exceeds limit {maxPayload}", nameof(payload));

        Interlocked.Increment(ref _pending);
        try
        {
            await _lock.WaitAsync(ct).ConfigureAwait(false);
            var buffer = ArrayPool<byte>.Shared.Rent(ProtocolConstants.HeaderSize + payload.Length);
            try
            {
                new PacketHeader(type, flags, payload.Length, ptsUs).WriteTo(buffer);
                payload.Span.CopyTo(buffer.AsSpan(ProtocolConstants.HeaderSize));
                await stream.WriteAsync(buffer.AsMemory(0, ProtocolConstants.HeaderSize + payload.Length), ct).ConfigureAwait(false);
                await stream.FlushAsync(ct).ConfigureAwait(false);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
                _lock.Release();
            }
        }
        finally
        {
            Interlocked.Decrement(ref _pending);
        }
    }

    public void Dispose() => _lock.Dispose();
}
