using BydShare.Protocol;

namespace BydShare.Protocol.Tests;

public class PayloadTests
{
    [Fact]
    public void Hello_RoundTrip()
    {
        var hello = new HelloPayload(1, 1920, 1080, 240, [Codecs.Avc, Codecs.Hevc], true);
        var back = HelloPayload.Parse(hello.Serialize());
        Assert.Equal(hello.ProtocolVersion, back.ProtocolVersion);
        Assert.Equal(1920, back.ScreenWidth);
        Assert.Equal(1080, back.ScreenHeight);
        Assert.Equal(240, back.DensityDpi);
        Assert.Equal(new[] { "video/avc", "video/hevc" }, back.SupportedCodecs);
        Assert.True(back.WantsAudio);
    }

    [Fact]
    public void Hello_EmptyCodecs_RoundTrip()
    {
        var back = HelloPayload.Parse(new HelloPayload(1, 1, 2, 3, [], false).Serialize());
        Assert.Empty(back.SupportedCodecs);
        Assert.False(back.WantsAudio);
    }

    [Fact]
    public void Hello_Truncated_Throws()
    {
        var bytes = new HelloPayload(1, 1920, 1080, 240, [Codecs.Avc], true).Serialize();
        Assert.Throws<InvalidDataException>(() => HelloPayload.Parse(bytes.AsSpan(0, bytes.Length - 3)));
    }

    [Fact]
    public void Config_RoundTrip()
    {
        var back = ConfigPayload.Parse(new ConfigPayload(Codecs.Hevc, 1280, 720, 90).Serialize());
        Assert.Equal(new ConfigPayload(Codecs.Hevc, 1280, 720, 90), back);
    }

    [Theory]
    [InlineData(TouchAction.Down, 0, 0f, 0f)]
    [InlineData(TouchAction.Move, 3, 0.25f, 0.75f)]
    [InlineData(TouchAction.Up, 9, 1f, 1f)]
    [InlineData(TouchAction.Cancel, 1, 0.5f, 0.123f)]
    public void Touch_RoundTrip(TouchAction action, int id, float x, float y)
    {
        var back = TouchPayload.Parse(new TouchPayload(action, id, x, y).Serialize());
        Assert.Equal(new TouchPayload(action, id, x, y), back);
    }

    [Fact]
    public void Touch_TooShort_Throws() =>
        Assert.Throws<InvalidDataException>(() => TouchPayload.Parse(new byte[3]));

    [Theory]
    [InlineData(KeyCode.Back)]
    [InlineData(KeyCode.Home)]
    [InlineData(KeyCode.Recents)]
    public void Key_RoundTrip(KeyCode key) =>
        Assert.Equal(key, KeyPayload.Parse(new KeyPayload(key).Serialize()).Key);

    [Fact]
    public void Header_IsBigEndian_AndRoundTrips()
    {
        var buf = new byte[ProtocolConstants.HeaderSize];
        new PacketHeader(PacketType.Video, PacketFlags.KeyFrame, 0x01020304, 0x0A0B0C0D0E0F1011).WriteTo(buf);
        Assert.Equal(new byte[] { 3, 1, 1, 2, 3, 4, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F, 0x10, 0x11 }, buf);
        var h = PacketHeader.Parse(buf);
        Assert.Equal(PacketType.Video, h.Type);
        Assert.Equal(PacketFlags.KeyFrame, h.Flags);
        Assert.Equal(0x01020304, h.Length);
        Assert.Equal(0x0A0B0C0D0E0F1011, h.PtsUs);
    }
}

public class FramingTests
{
    /// <summary>Stream that returns at most one byte per read.</summary>
    private sealed class OneByteStream(byte[] data) : Stream
    {
        private int _pos;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => data.Length;
        public override long Position { get => _pos; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_pos >= data.Length || count == 0) return 0;
            buffer[offset] = data[_pos++];
            return 1;
        }
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            if (_pos >= data.Length || buffer.Length == 0) return ValueTask.FromResult(0);
            buffer.Span[0] = data[_pos++];
            return ValueTask.FromResult(1);
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public async Task WriteThenRead_RoundTrips_MultiplePackets()
    {
        var ms = new MemoryStream();
        using var writer = new PacketWriter(ms);
        var video = Enumerable.Range(0, 5000).Select(i => (byte)i).ToArray();
        await writer.WriteAsync(PacketType.Video, PacketFlags.KeyFrame, 123456789L, video);
        await writer.WriteAsync(PacketType.Ping);
        await writer.WriteAsync(PacketType.Config, new ConfigPayload(Codecs.Avc, 1, 2, 0).Serialize());

        ms.Position = 0;
        var reader = new PacketReader(ms);

        using (var p = (await reader.ReadAsync())!)
        {
            Assert.Equal(PacketType.Video, p.Type);
            Assert.True(p.IsKeyFrame);
            Assert.False(p.IsCodecConfig);
            Assert.Equal(123456789L, p.PtsUs);
            Assert.Equal(video, p.Payload.ToArray());
        }
        using (var p = (await reader.ReadAsync())!)
        {
            Assert.Equal(PacketType.Ping, p.Type);
            Assert.Equal(0, p.Length);
        }
        using (var p = (await reader.ReadAsync())!)
        {
            Assert.Equal(PacketType.Config, p.Type);
            Assert.Equal(1, ConfigPayload.Parse(p.Payload).Width);
        }
        Assert.Null(await reader.ReadAsync());
    }

    [Fact]
    public async Task Read_OneByteAtATime_Works()
    {
        var ms = new MemoryStream();
        using var writer = new PacketWriter(ms);
        var payload = new TouchPayload(TouchAction.Move, 2, 0.4f, 0.6f).Serialize();
        await writer.WriteAsync(PacketType.Touch, PacketFlags.None, 42, payload);
        await writer.WriteAsync(PacketType.Bye);

        var reader = new PacketReader(new OneByteStream(ms.ToArray()));
        using (var p = (await reader.ReadAsync())!)
        {
            Assert.Equal(PacketType.Touch, p.Type);
            Assert.Equal(42, p.PtsUs);
            Assert.Equal(new TouchPayload(TouchAction.Move, 2, 0.4f, 0.6f), TouchPayload.Parse(p.Payload));
        }
        using (var p = (await reader.ReadAsync())!)
            Assert.Equal(PacketType.Bye, p.Type);
        Assert.Null(await reader.ReadAsync());
    }

    [Fact]
    public async Task Read_OversizePayload_Throws()
    {
        var buf = new byte[ProtocolConstants.HeaderSize];
        new PacketHeader(PacketType.Video, PacketFlags.None, ProtocolConstants.MaxPayloadSize + 1, 0).WriteTo(buf);
        var reader = new PacketReader(new MemoryStream(buf));
        await Assert.ThrowsAsync<InvalidDataException>(async () => await reader.ReadAsync());
    }

    [Fact]
    public async Task Read_NegativeLength_Throws()
    {
        var buf = new byte[ProtocolConstants.HeaderSize];
        new PacketHeader(PacketType.Video, PacketFlags.None, -1, 0).WriteTo(buf);
        var reader = new PacketReader(new MemoryStream(buf));
        await Assert.ThrowsAsync<InvalidDataException>(async () => await reader.ReadAsync());
    }

    [Fact]
    public async Task Write_OversizePayload_Throws()
    {
        using var writer = new PacketWriter(new MemoryStream(), maxPayload: 16);
        await Assert.ThrowsAsync<ArgumentException>(() => writer.WriteAsync(PacketType.Video, new byte[17]));
    }

    [Fact]
    public async Task Read_TruncatedPayload_ThrowsEndOfStream()
    {
        var ms = new MemoryStream();
        using var writer = new PacketWriter(ms);
        await writer.WriteAsync(PacketType.Video, new byte[100]);
        var truncated = ms.ToArray().AsSpan(0, ProtocolConstants.HeaderSize + 50).ToArray();
        var reader = new PacketReader(new MemoryStream(truncated));
        await Assert.ThrowsAsync<EndOfStreamException>(async () => await reader.ReadAsync());
    }

    [Fact]
    public async Task ConcurrentWrites_DoNotInterleave()
    {
        var ms = new MemoryStream();
        using var writer = new PacketWriter(ms);
        const int n = 200;
        await Task.WhenAll(Enumerable.Range(0, n).Select(i =>
            Task.Run(() => writer.WriteAsync(PacketType.Video, PacketFlags.None, i, new byte[100 + i]))));

        ms.Position = 0;
        var reader = new PacketReader(ms);
        var seen = new HashSet<long>();
        for (int i = 0; i < n; i++)
        {
            using var p = (await reader.ReadAsync())!;
            Assert.Equal(100 + p.PtsUs, p.Length);
            seen.Add(p.PtsUs);
        }
        Assert.Equal(n, seen.Count);
        Assert.Null(await reader.ReadAsync());
    }
}
