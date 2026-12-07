using System.Buffers;

namespace BydShare.Protocol;

/// <summary>A received packet. Payload lives in a pooled buffer: dispose to return it.</summary>
public sealed class Packet : IDisposable
{
    private byte[]? _buffer;

    internal Packet(PacketHeader header, byte[] buffer)
    {
        Header = header;
        _buffer = buffer;
    }

    public PacketHeader Header { get; }
    public PacketType Type => Header.Type;
    public PacketFlags Flags => Header.Flags;
    public long PtsUs => Header.PtsUs;
    public int Length => Header.Length;

    public bool IsKeyFrame => (Flags & PacketFlags.KeyFrame) != 0;
    public bool IsCodecConfig => (Flags & PacketFlags.CodecConfig) != 0;

    /// <summary>Pooled backing array; only the first <see cref="Length"/> bytes are valid.</summary>
    public byte[] Buffer => _buffer ?? throw new ObjectDisposedException(nameof(Packet));

    public ReadOnlySpan<byte> Payload => Buffer.AsSpan(0, Length);

    public void Dispose()
    {
        var b = Interlocked.Exchange(ref _buffer, null);
        if (b != null) ArrayPool<byte>.Shared.Return(b);
    }
}
