using System.Text.Json;
using BydShare.Protocol;

namespace BydShare.Protocol.Tests;

/// <summary>
/// Verifies the shared vectors (also used by the TypeScript tests in the web app), so both implementations
/// are proven to produce and parse identical bytes.
/// </summary>
public class CrossCompatTests
{
    private static JsonElement Load() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "protocol-vectors.json"))).RootElement;

    private static string Hex(byte[] b) => Convert.ToHexString(b).ToLowerInvariant();

    public static IEnumerable<object[]> PayloadNames() =>
        Load().GetProperty("payloads").EnumerateArray().Select(p => new object[] { p.GetProperty("name").GetString()! });

    public static IEnumerable<object[]> PacketNames() =>
        Load().GetProperty("packets").EnumerateArray().Select(p => new object[] { p.GetProperty("name").GetString()! });

    [Theory]
    [MemberData(nameof(PayloadNames))]
    public void Payload_Matches_SharedVector(string name)
    {
        var v = Load().GetProperty("payloads").EnumerateArray().First(p => p.GetProperty("name").GetString() == name);
        var value = v.GetProperty("value");
        var expectedHex = v.GetProperty("payloadHex").GetString()!;
        var bytes = Convert.FromHexString(expectedHex);

        switch (v.GetProperty("kind").GetString())
        {
            case "hello":
            {
                var codecs = value.GetProperty("codecs").EnumerateArray().Select(c => c.GetString()!).ToList();
                var hello = new HelloPayload(value.GetProperty("protocolVersion").GetInt32(), value.GetProperty("screenWidth").GetInt32(),
                    value.GetProperty("screenHeight").GetInt32(), value.GetProperty("densityDpi").GetInt32(), codecs,
                    value.GetProperty("wantsAudio").GetBoolean(),
                    value.TryGetProperty("takeover", out var t) && t.GetBoolean());
                Assert.Equal(expectedHex, Hex(hello.Serialize()));
                Assert.Equal(codecs, HelloPayload.Parse(bytes).SupportedCodecs);
                Assert.Equal(hello.Takeover, HelloPayload.Parse(bytes).Takeover);
                break;
            }
            case "config":
            {
                var cfg = new ConfigPayload(value.GetProperty("codecMime").GetString()!, value.GetProperty("width").GetInt32(),
                    value.GetProperty("height").GetInt32(), value.GetProperty("rotation").GetInt32());
                Assert.Equal(expectedHex, Hex(cfg.Serialize()));
                Assert.Equal(cfg, ConfigPayload.Parse(bytes));
                break;
            }
            case "touch":
            {
                var t = new TouchPayload((TouchAction)value.GetProperty("action").GetInt32(), value.GetProperty("pointerId").GetInt32(),
                    value.GetProperty("x").GetSingle(), value.GetProperty("y").GetSingle());
                Assert.Equal(expectedHex, Hex(t.Serialize()));
                Assert.Equal(t, TouchPayload.Parse(bytes));
                break;
            }
            case "key":
            {
                var k = new KeyPayload((KeyCode)value.GetProperty("key").GetInt32());
                Assert.Equal(expectedHex, Hex(k.Serialize()));
                Assert.Equal(k, KeyPayload.Parse(bytes));
                break;
            }
            case "text":
            {
                var t = new TextPayload(value.GetProperty("text").GetString()!);
                Assert.Equal(expectedHex, Hex(t.Serialize()));
                Assert.Equal(t, TextPayload.Parse(bytes));
                break;
            }
            case "launchApp":
            {
                var l = new LaunchAppPayload(value.GetProperty("package").GetString()!);
                Assert.Equal(expectedHex, Hex(l.Serialize()));
                Assert.Equal(l, LaunchAppPayload.Parse(bytes));
                break;
            }
            case "appList":
            {
                var packages = value.GetProperty("packages").EnumerateArray().Select(p => p.GetString()!).ToList();
                Assert.Equal(expectedHex, Hex(new AppListPayload(packages).Serialize()));
                Assert.Equal(packages, AppListPayload.Parse(bytes).Packages);
                break;
            }
            default:
                Assert.Fail("Unknown vector kind");
                break;
        }
    }

    [Theory]
    [MemberData(nameof(PacketNames))]
    public async Task Packet_Matches_SharedVector(string name)
    {
        var v = Load().GetProperty("packets").EnumerateArray().First(p => p.GetProperty("name").GetString() == name);
        var packet = Convert.FromHexString(v.GetProperty("packetHex").GetString()!);
        var payload = Convert.FromHexString(v.GetProperty("payloadHex").GetString()!);

        // C# writer produces exactly the shared bytes...
        var ms = new MemoryStream();
        using var writer = new PacketWriter(ms);
        await writer.WriteAsync((PacketType)v.GetProperty("type").GetInt32(), (PacketFlags)v.GetProperty("flags").GetInt32(),
            v.GetProperty("ptsUs").GetInt64(), payload);
        Assert.Equal(Hex(packet), Hex(ms.ToArray()));

        // ...and the C# reader parses them.
        using var parsed = (await new PacketReader(new MemoryStream(packet)).ReadAsync())!;
        Assert.Equal(v.GetProperty("type").GetInt32(), (int)parsed.Type);
        Assert.Equal(v.GetProperty("ptsUs").GetInt64(), parsed.PtsUs);
        Assert.Equal(Hex(payload), Hex(parsed.Payload.ToArray()));
    }
}
