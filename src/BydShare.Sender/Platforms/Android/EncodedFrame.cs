using BydShare.Protocol;

namespace BydShare.Sender.Cast;

/// <summary>An encoded access unit in a pooled buffer; the final consumer returns it to <c>ArrayPool&lt;byte&gt;.Shared</c>.</summary>
internal readonly record struct EncodedFrame(byte[] Buffer, int Length, long PtsUs, PacketFlags Flags)
{
    public bool IsKeyFrame => (Flags & PacketFlags.KeyFrame) != 0;
    public bool IsCodecConfig => (Flags & PacketFlags.CodecConfig) != 0;
}
