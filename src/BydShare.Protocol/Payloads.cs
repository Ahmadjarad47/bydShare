using System.Buffers.Binary;
using System.Text;

namespace BydShare.Protocol;

public enum TouchAction : byte { Down = 0, Move = 1, Up = 2, Cancel = 3 }

public enum KeyCode : byte { Back = 1, Home = 2, Recents = 3, VolumeUp = 4, VolumeDown = 5 }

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
    bool WantsAudio,
    bool Takeover = false)
{
    public byte[] Serialize()
    {
        var w = new PayloadWriter();
        w.Int(ProtocolVersion).Int(ScreenWidth).Int(ScreenHeight).Int(DensityDpi).Bool(WantsAudio);
        w.Byte(checked((byte)SupportedCodecs.Count));
        foreach (var c in SupportedCodecs) w.String(c);
        // Optional trailing flag (added after protocol 2 shipped): written only when set, so a plain Hello stays
        // byte-identical to the old one, and old phones ignore the extra byte.
        if (Takeover) w.Bool(true);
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
        bool takeover = r.Remaining > 0 && r.Bool();
        return new HelloPayload(version, width, height, dpi, codecs, audio, takeover);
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

/// <summary>Receiver asks the phone to open an app (Android package name).</summary>
public sealed record LaunchAppPayload(string Package)
{
    public byte[] Serialize() => new PayloadWriter().String(Package).ToArray();

    public static LaunchAppPayload Parse(ReadOnlySpan<byte> data) => new(new PayloadReader(data).String());
}

/// <summary>Packages (from the receiver's known list) that are installed on the phone.</summary>
public sealed record AppListPayload(IReadOnlyList<string> Packages)
{
    public byte[] Serialize()
    {
        var w = new PayloadWriter();
        w.Byte(checked((byte)Packages.Count));
        foreach (var p in Packages) w.String(p);
        return w.ToArray();
    }

    public static AppListPayload Parse(ReadOnlySpan<byte> data)
    {
        var r = new PayloadReader(data);
        int n = r.Byte();
        var list = new List<string>(n);
        for (int i = 0; i < n; i++) list.Add(r.String());
        return new AppListPayload(list);
    }
}

/// <summary>Text typed on the receiver, to be inserted into the phone's focused field.</summary>
public sealed record TextPayload(string Text)
{
    public byte[] Serialize() => new PayloadWriter().Text(Text).ToArray();

    public static TextPayload Parse(ReadOnlySpan<byte> data) => new(new PayloadReader(data).Text());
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

    /// <summary>UTF-8 text with a 4-byte length prefix (for strings that may exceed 255 bytes).</summary>
    public PayloadWriter Text(string s)
    {
        var bytes = Encoding.UTF8.GetBytes(s);
        Int(bytes.Length);
        _ms.Write(bytes);
        return this;
    }

    public byte[] ToArray() => _ms.ToArray();
}

internal ref struct PayloadReader(ReadOnlySpan<byte> data)
{
    private readonly ReadOnlySpan<byte> _data = data;
    private int _pos = 0;

    public readonly int Remaining => _data.Length - _pos;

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

    public string Text()
    {
        int length = Int();
        if (length < 0) throw new InvalidDataException("Negative text length");
        return Encoding.UTF8.GetString(Take(length));
    }
}
