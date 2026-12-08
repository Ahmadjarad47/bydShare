using BydShare.Protocol;

namespace BydShare.Protocol.Tests;

public class BusyTakeoverTests
{
    [Fact]
    public void Busy_HasStableWireValue() => Assert.Equal(14, (byte)PacketType.Busy);

    [Fact]
    public void Hello_WithoutTakeover_IsByteIdenticalToTheOldFormat()
    {
        var plain = new HelloPayload(2, 1280, 720, 160, [Codecs.Avc], false).Serialize();
        var explicitFalse = new HelloPayload(2, 1280, 720, 160, [Codecs.Avc], false, false).Serialize();
        Assert.Equal(plain, explicitFalse);
        Assert.False(HelloPayload.Parse(plain).Takeover);
    }

    [Fact]
    public void Hello_Takeover_RoundTrips()
    {
        var bytes = new HelloPayload(2, 1280, 720, 160, [Codecs.Avc], true, true).Serialize();
        Assert.True(HelloPayload.Parse(bytes).Takeover);
        Assert.Equal(new HelloPayload(2, 1280, 720, 160, [Codecs.Avc], true).Serialize().Length + 1, bytes.Length);
    }

    [Fact]
    public void OldPhone_IgnoresTheTrailingByte_NewPhone_AcceptsOldHello()
    {
        // An old parser reads fields sequentially and stops: simulate by parsing only the old prefix.
        var plain = new HelloPayload(2, 1280, 720, 160, [Codecs.Avc], false).Serialize();
        var withFlag = new HelloPayload(2, 1280, 720, 160, [Codecs.Avc], false, true).Serialize();
        Assert.Equal(plain, withFlag[..^1]);
        Assert.Equal(HelloPayload.Parse(plain).ScreenWidth, HelloPayload.Parse(withFlag).ScreenWidth);
    }
}
