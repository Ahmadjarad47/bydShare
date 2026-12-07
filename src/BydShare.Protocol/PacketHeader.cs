using System.Buffers.Binary;

namespace BydShare.Protocol;

/// <summary>Frame header: [type:1][flags:1][len:4 BE][pts_us:8 BE].</summary>
public readonly record struct PacketHeader(PacketType Type, PacketFlags Flags, int Length, long PtsUs)
{
    public void WriteTo(Span<byte> dest)
    {
        dest[0] = (byte)Type;
        dest[1] = (byte)Flags;
        BinaryPrimitives.WriteInt32BigEndian(dest.Slice(2, 4), Length);
        BinaryPrimitives.WriteInt64BigEndian(dest.Slice(6, 8), PtsUs);
    }

    public static PacketHeader Parse(ReadOnlySpan<byte> src) => new(
        (PacketType)src[0],
        (PacketFlags)src[1],
        BinaryPrimitives.ReadInt32BigEndian(src.Slice(2, 4)),
        BinaryPrimitives.ReadInt64BigEndian(src.Slice(6, 8)));
}
