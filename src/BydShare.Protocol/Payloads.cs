using System.Buffers.Binary;
using System.Text;

namespace BydShare.Protocol;

public enum TouchAction : byte { Down = 0, Move = 1, Up = 2, Cancel = 3 }

public enum KeyCode : byte { Back = 1, Home = 2, Recents = 3 }

public static class Codecs
{
    public const string Avc = "video/avc";
    public const string Hevc = "video/hevc";
}

public sealed record HelloPayload(
    int ProtocolVersion,
    int ScreenWidth,
    int ScreenHeight,
    int DensityDpi,
    IReadOnlyList<string> SupportedCodecs,
    bool WantsAudio)
{
    public byte[] Serialize()
    {
        var w = new PayloadWriter();
        w.Int(ProtocolVersion).Int(ScreenWidth).Int(ScreenHeight).Int(DensityDpi).Bool(WantsAudio);
        w.Byte(checked((byte)SupportedCodecs.Count));
        foreach (var c in SupportedCodecs) w.String(c);
        return w.ToArray();
    }

    public static HelloPayload Parse(ReadOnlySpan<byte> data)
    {
        var r = new PayloadReader(data);
        int version = r.Int(), width = r.Int(), height = r.Int(), dpi = r.Int();
        bool audio = r.Bool();
        int n = r.Byte();
        var codecs = new List<string>(n);
        for (int i = 0; i < n; i++) codecs.Add(r.String());
        return new HelloPayload(version, width, height, dpi, codecs, audio);
    }
}

public sealed record ConfigPayload(string CodecMime, int Width, int Height, int Rotation)
{
    public byte[] Serialize()
    {
        var w = new PayloadWriter();
        w.Int(Width).Int(Height).Int(Rotation).String(CodecMime);
        return w.ToArray();
    }

    public static ConfigPayload Parse(ReadOnlySpan<byte> data)
    {
        var r = new PayloadReader(data);
        int width = r.Int(), height = r.Int(), rotation = r.Int();
        return new ConfigPayload(r.String(), width, height, rotation);
    }
}

/// <summary>Touch event; X and Y are normalised 0..1 over the video area.</summary>
public sealed record TouchPayload(TouchAction Action, int PointerId, float X, float Y)
{
    public const int Size = 10;

    public byte[] Serialize()
    {
        var buf = new byte[Size];
        buf[0] = (byte)Action;
        buf[1] = checked((byte)PointerId);
        BinaryPrimitives.WriteSingleBigEndian(buf.AsSpan(2, 4), X);
        BinaryPrimitives.WriteSingleBigEndian(buf.AsSpan(6, 4), Y);
        return buf;
    }

    public static TouchPayload Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length < Size) throw new InvalidDataException("Touch payload too short");
        return new TouchPayload(
            (TouchAction)data[0], data[1],
            BinaryPrimitives.ReadSingleBigEndian(data.Slice(2, 4)),
            BinaryPrimitives.ReadSingleBigEndian(data.Slice(6, 4)));
    }
}

public sealed record KeyPayload(KeyCode Key)
{
    public byte[] Serialize() => [(byte)Key];

    public static KeyPayload Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length < 1) throw new InvalidDataException("Key payload too short");
        return new KeyPayload((KeyCode)data[0]);
    }
}

internal sealed class PayloadWriter
{
    private readonly MemoryStream _ms = new();

    public PayloadWriter Byte(byte v) { _ms.WriteByte(v); return this; }
    public PayloadWriter Bool(bool v) => Byte(v ? (byte)1 : (byte)0);

    public PayloadWriter Int(int v)
    {
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(b, v);
        _ms.Write(b);
        return this;
    }

    public PayloadWriter String(string s)
    {
        var bytes = Encoding.UTF8.GetBytes(s);
        Byte(checked((byte)bytes.Length));
        _ms.Write(bytes);
        return this;
    }

    public byte[] ToArray() => _ms.ToArray();
}

internal ref struct PayloadReader(ReadOnlySpan<byte> data)
{
    private readonly ReadOnlySpan<byte> _data = data;
    private int _pos = 0;

    private ReadOnlySpan<byte> Take(int n)
    {
        if (_pos + n > _data.Length) throw new InvalidDataException("Payload truncated");
        var s = _data.Slice(_pos, n);
        _pos += n;
        return s;
    }

    public byte Byte() => Take(1)[0];
    public bool Bool() => Byte() != 0;
    public int Int() => BinaryPrimitives.ReadInt32BigEndian(Take(4));
    public string String() => Encoding.UTF8.GetString(Take(Byte()));
}
