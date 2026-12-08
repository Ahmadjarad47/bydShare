using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace BydShare.Core.Web;

public readonly record struct WsFrame(bool Fin, byte Opcode, byte[] Payload);

/// <summary>RFC 6455 handshake and frame encoding/decoding (pure, no sockets).</summary>
public static class WebSocketFrame
{
    public const byte Continuation = 0x0;
    public const byte Text = 0x1;
    public const byte Binary = 0x2;
    public const byte Close = 0x8;
    public const byte Ping = 0x9;
    public const byte Pong = 0xA;

    private const string HandshakeGuid = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";

    public static string AcceptKey(string clientKey) =>
        Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(clientKey.Trim() + HandshakeGuid)));

    public static string BuildHandshakeResponse(string clientKey) =>
        "HTTP/1.1 101 Switching Protocols\r\n" +
        "Upgrade: websocket\r\n" +
        "Connection: Upgrade\r\n" +
        $"Sec-WebSocket-Accept: {AcceptKey(clientKey)}\r\n\r\n";

    public static int HeaderSize(int payloadLength, bool masked) =>
        2 + (payloadLength < 126 ? 0 : payloadLength <= ushort.MaxValue ? 2 : 8) + (masked ? 4 : 0);

    /// <summary>Writes one frame into <paramref name="dest"/> and returns its total length.</summary>
    public static int Encode(Span<byte> dest, byte opcode, ReadOnlySpan<byte> payload, bool fin = true, uint? mask = null)
    {
        int pos = 0;
        dest[pos++] = (byte)((fin ? 0x80 : 0) | (opcode & 0x0F));
        byte maskBit = mask.HasValue ? (byte)0x80 : (byte)0;
        if (payload.Length < 126)
        {
            dest[pos++] = (byte)(maskBit | payload.Length);
        }
        else if (payload.Length <= ushort.MaxValue)
        {
            dest[pos++] = (byte)(maskBit | 126);
            BinaryPrimitives.WriteUInt16BigEndian(dest.Slice(pos, 2), (ushort)payload.Length);
            pos += 2;
        }
        else
        {
            dest[pos++] = (byte)(maskBit | 127);
            BinaryPrimitives.WriteUInt64BigEndian(dest.Slice(pos, 8), (ulong)payload.Length);
            pos += 8;
        }

        if (mask is { } m)
        {
            Span<byte> key = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(key, m);
            key.CopyTo(dest.Slice(pos, 4));
            pos += 4;
            for (int i = 0; i < payload.Length; i++) dest[pos + i] = (byte)(payload[i] ^ key[i & 3]);
        }
        else
        {
            payload.CopyTo(dest[pos..]);
        }
        return pos + payload.Length;
    }

    /// <summary>Reads one frame (unmasking it). Returns null on a clean EOF before a frame starts.</summary>
    public static async ValueTask<WsFrame?> ReadAsync(Stream stream, int maxPayload, CancellationToken ct)
    {
        var head = new byte[2];
        if (!await ReadExactAsync(stream, head, allowEofAtStart: true, ct).ConfigureAwait(false)) return null;

        bool fin = (head[0] & 0x80) != 0;
        byte opcode = (byte)(head[0] & 0x0F);
        bool masked = (head[1] & 0x80) != 0;
        long length = head[1] & 0x7F;
        if (length == 126)
        {
            var ext = new byte[2];
            await ReadExactAsync(stream, ext, false, ct).ConfigureAwait(false);
            length = BinaryPrimitives.ReadUInt16BigEndian(ext);
        }
        else if (length == 127)
        {
            var ext = new byte[8];
            await ReadExactAsync(stream, ext, false, ct).ConfigureAwait(false);
            length = (long)BinaryPrimitives.ReadUInt64BigEndian(ext);
        }
        if (length < 0 || length > maxPayload) throw new InvalidDataException($"WebSocket frame too large: {length}");
        if (opcode >= 0x8 && (length > 125 || !fin)) throw new InvalidDataException("Invalid control frame");

        var key = new byte[4];
        if (masked) await ReadExactAsync(stream, key, false, ct).ConfigureAwait(false);

        var payload = new byte[length];
        if (length > 0) await ReadExactAsync(stream, payload, false, ct).ConfigureAwait(false);
        if (masked)
            for (int i = 0; i < payload.Length; i++) payload[i] ^= key[i & 3];
        return new WsFrame(fin, opcode, payload);
    }

    private static async ValueTask<bool> ReadExactAsync(Stream stream, byte[] buffer, bool allowEofAtStart, CancellationToken ct)
    {
        int read = 0;
        while (read < buffer.Length)
        {
            int n = await stream.ReadAsync(buffer.AsMemory(read), ct).ConfigureAwait(false);
            if (n == 0)
            {
                if (read == 0 && allowEofAtStart) return false;
                throw new EndOfStreamException("WebSocket stream ended mid-frame");
            }
            read += n;
        }
        return true;
    }
}
