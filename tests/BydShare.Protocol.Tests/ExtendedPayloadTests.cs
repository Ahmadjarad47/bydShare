using BydShare.Protocol;

namespace BydShare.Protocol.Tests;

public class ExtendedPayloadTests
{
    [Fact]
    public void ProtocolVersion_IsBumpedForNewPackets() => Assert.Equal(2, ProtocolConstants.ProtocolVersion);

    [Fact]
    public void LaunchApp_RoundTrip() =>
        Assert.Equal("com.waze", LaunchAppPayload.Parse(new LaunchAppPayload("com.waze").Serialize()).Package);

    [Fact]
    public void AppList_RoundTrip_IncludingEmpty()
    {
        var list = new AppListPayload(["com.waze", "com.spotify.music"]);
        Assert.Equal(list.Packages, AppListPayload.Parse(list.Serialize()).Packages);
        Assert.Empty(AppListPayload.Parse(new AppListPayload([]).Serialize()).Packages);
    }

    [Fact]
    public void AppList_Truncated_Throws()
    {
        var bytes = new AppListPayload(["com.waze"]).Serialize();
        Assert.Throws<InvalidDataException>(() => AppListPayload.Parse(bytes.AsSpan(0, bytes.Length - 2)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("مرحبا بالعالم 🚗")]
    public void Text_RoundTrip_Unicode(string text) =>
        Assert.Equal(text, TextPayload.Parse(new TextPayload(text).Serialize()).Text);

    [Fact]
    public void Text_LongerThan255Bytes_RoundTrips()
    {
        var text = new string('x', 5000);
        Assert.Equal(text, TextPayload.Parse(new TextPayload(text).Serialize()).Text);
    }

    [Fact]
    public void Text_DeclaredLengthBeyondData_Throws()
    {
        var bytes = new TextPayload("abc").Serialize();
        Assert.Throws<InvalidDataException>(() => TextPayload.Parse(bytes.AsSpan(0, bytes.Length - 1)));
    }

    [Theory]
    [InlineData(KeyCode.VolumeUp)]
    [InlineData(KeyCode.VolumeDown)]
    public void VolumeKeys_RoundTrip(KeyCode key) =>
        Assert.Equal(key, KeyPayload.Parse(new KeyPayload(key).Serialize()).Key);

    [Fact]
    public async Task NewPacketTypes_FlowThroughFraming()
    {
        var ms = new MemoryStream();
        using var writer = new PacketWriter(ms);
        await writer.WriteAsync(PacketType.AppList, new AppListPayload(["a"]).Serialize());
        await writer.WriteAsync(PacketType.LaunchApp, new LaunchAppPayload("b").Serialize());
        await writer.WriteAsync(PacketType.Text, new TextPayload("c").Serialize());

        ms.Position = 0;
        var reader = new PacketReader(ms);
        using (var p = (await reader.ReadAsync())!) Assert.Equal(PacketType.AppList, p.Type);
        using (var p = (await reader.ReadAsync())!) Assert.Equal("b", LaunchAppPayload.Parse(p.Payload).Package);
        using (var p = (await reader.ReadAsync())!) Assert.Equal("c", TextPayload.Parse(p.Payload).Text);
    }
}
