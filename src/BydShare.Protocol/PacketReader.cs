using System.Buffers;

namespace BydShare.Protocol;

/// <summary>Reads framed packets from a stream. Single consumer.</summary>
public sealed class PacketReader(Stream stream, int maxPayload = ProtocolConstants.MaxPayloadSize)
{
    private readonly byte[] _header = new byte[ProtocolConstants.HeaderSize];

    /// <summary>Returns null on clean EOF at a packet boundary.</summary>
    public async ValueTask<Packet?> ReadAsync(CancellationToken ct = default)
    {
        if (!await ReadExactAsync(_header, ProtocolConstants.HeaderSize, allowEofAtStart: true, ct).ConfigureAwait(false))
            return null;

        var header = PacketHeader.Parse(_header);
        if (header.Length < 0 || header.Length > maxPayload)
            throw new InvalidDataException($"Payload length {header.Length} exceeds limit {maxPayload}");

        var buffer = ArrayPool<byte>.Shared.Rent(Math.Max(header.Length, 1));
        try
        {
            if (header.Length > 0)
                await ReadExactAsync(buffer, header.Length, allowEofAtStart: false, ct).ConfigureAwait(false);
            return new Packet(header, buffer);
        }
        catch
        {
            ArrayPool<byte>.Shared.Return(buffer);
            throw;
        }
    }

    private async ValueTask<bool> ReadExactAsync(byte[] buffer, int count, bool allowEofAtStart, CancellationToken ct)
    {
        int read = 0;
        while (read < count)
        {
            int n = await stream.ReadAsync(buffer.AsMemory(read, count - read), ct).ConfigureAwait(false);
            if (n == 0)
            {
                if (read == 0 && allowEofAtStart) return false;
                throw new EndOfStreamException("Stream ended mid-packet");
            }
            read += n;
        }
        return true;
    }
}
