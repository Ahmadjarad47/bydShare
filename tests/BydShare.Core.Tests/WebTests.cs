using System.Net;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using BydShare.Core.Web;

namespace BydShare.Core.Tests;

public class HttpRequestTests
{
    private const string Head = "GET /ws?x=1 HTTP/1.1\r\nHost: 192.168.43.1:27184\r\nUpgrade: websocket\r\nConnection: keep-alive, Upgrade\r\nSec-WebSocket-Key: abc==\r\nAccept-Encoding: gzip, deflate";

    [Fact]
    public void Parses_Line_Query_And_Headers()
    {
        var r = HttpRequest.TryParse(Head)!;
        Assert.Equal("GET", r.Method);
        Assert.Equal("/ws", r.Path);
        Assert.Equal("x=1", r.Query);
        Assert.Equal("192.168.43.1:27184", r.Header("host"));
    }

    [Fact]
    public void Detects_WebSocketUpgrade_And_Gzip()
    {
        var r = HttpRequest.TryParse(Head)!;
        Assert.True(r.IsWebSocketUpgrade);
        Assert.True(r.AcceptsGzip);
    }

    [Fact]
    public void PlainGet_IsNotUpgrade()
    {
        var r = HttpRequest.TryParse("GET / HTTP/1.1\r\nHost: x")!;
        Assert.False(r.IsWebSocketUpgrade);
        Assert.False(r.AcceptsGzip);
        Assert.Equal("", r.Query);
    }

    [Theory]
    [InlineData("")]
    [InlineData("GET /")]
    [InlineData("GET / FTP/1.0")]
    [InlineData("GET nopath HTTP/1.1")]
    [InlineData("GET / HTTP/1.1\r\nbroken header")]
    public void Malformed_ReturnsNull(string head) => Assert.Null(HttpRequest.TryParse(head));

    [Fact]
    public void Method_IsUppercased() => Assert.Equal("POST", HttpRequest.TryParse("post / HTTP/1.1")!.Method);
}

public class WebRoutingTests
{
    [Theory]
    [InlineData("/", "index.html")]
    [InlineData("/main-ABC.js", "main-ABC.js")]
    [InlineData("/assets/logo.svg", "assets/logo.svg")]
    [InlineData("/mirror", "index.html")]          // SPA route
    [InlineData("/a%20b.css", "a b.css")]
    public void ResolveAsset_Maps(string url, string expected) => Assert.Equal(expected, WebRouting.ResolveAsset(url));

    [Theory]
    [InlineData("/../secret.txt")]
    [InlineData("/a/../../b.js")]
    [InlineData("/%2e%2e/x.js")]
    [InlineData("/a\\b.js")]
    public void ResolveAsset_RejectsTraversal(string url) => Assert.Null(WebRouting.ResolveAsset(url));

    [Theory]
    [InlineData("a.html", "text/html; charset=utf-8")]
    [InlineData("a.JS", "text/javascript; charset=utf-8")]
    [InlineData("a.css", "text/css; charset=utf-8")]
    [InlineData("a.svg", "image/svg+xml")]
    [InlineData("a.woff2", "font/woff2")]
    [InlineData("a.unknown", "application/octet-stream")]
    public void MimeType(string file, string expected) => Assert.Equal(expected, WebRouting.MimeType(file));

    [Theory]
    [InlineData("index.html", "no-cache")]
    [InlineData("legacy/index.html", "no-cache")]
    [InlineData("legacy/legacy.js", "no-cache")]
    [InlineData("legacy/jmuxer.min.js", "no-cache")]
    [InlineData("main-GES3C6ZK.js", "public, max-age=3600")]
    [InlineData("fonts/plex.woff2", "public, max-age=3600")]
    public void CacheControl_RevalidatesUnhashedPages(string asset, string expected) =>
        Assert.Equal(expected, WebRouting.CacheControl(asset));

    [Theory]
    [InlineData("text/html; charset=utf-8", true)]
    [InlineData("text/javascript; charset=utf-8", true)]
    [InlineData("application/json; charset=utf-8", true)]
    [InlineData("image/png", false)]
    [InlineData("font/woff2", false)]
    public void Compressible(string mime, bool expected) => Assert.Equal(expected, WebRouting.IsCompressible(mime));
}

public class WebSocketFrameTests
{
    [Fact]
    public void AcceptKey_MatchesRfc6455Example() =>
        Assert.Equal("s3pPLMBiTxaQ9kYGzzhZRbK+xOo=", WebSocketFrame.AcceptKey("dGhlIHNhbXBsZSBub25jZQ=="));

    [Fact]
    public void HandshakeResponse_ContainsRequiredHeaders()
    {
        var r = WebSocketFrame.BuildHandshakeResponse("dGhlIHNhbXBsZSBub25jZQ==");
        Assert.StartsWith("HTTP/1.1 101", r);
        Assert.Contains("Sec-WebSocket-Accept: s3pPLMBiTxaQ9kYGzzhZRbK+xOo=", r);
        Assert.EndsWith("\r\n\r\n", r);
    }

    [Theory]
    [InlineData(0, false, 2)]
    [InlineData(125, false, 2)]
    [InlineData(126, false, 4)]
    [InlineData(65535, false, 4)]
    [InlineData(65536, false, 10)]
    [InlineData(10, true, 6)]
    public void HeaderSize(int length, bool masked, int expected) =>
        Assert.Equal(expected, WebSocketFrame.HeaderSize(length, masked));

    [Theory]
    [InlineData(0, false)]
    [InlineData(5, false)]
    [InlineData(125, true)]
    [InlineData(126, false)]
    [InlineData(70_000, true)]
    public async Task Encode_Then_Read_RoundTrips(int length, bool masked)
    {
        var payload = Enumerable.Range(0, length).Select(i => (byte)(i * 7)).ToArray();
        var buffer = new byte[WebSocketFrame.HeaderSize(length, masked) + length];
        int written = WebSocketFrame.Encode(buffer, WebSocketFrame.Binary, payload, mask: masked ? 0xA1B2C3D4u : null);
        Assert.Equal(buffer.Length, written);

        var frame = (await WebSocketFrame.ReadAsync(new MemoryStream(buffer), 1 << 20, CancellationToken.None))!.Value;
        Assert.True(frame.Fin);
        Assert.Equal(WebSocketFrame.Binary, frame.Opcode);
        Assert.Equal(payload, frame.Payload);
    }

    [Fact]
    public async Task Read_CleanEof_ReturnsNull() =>
        Assert.Null(await WebSocketFrame.ReadAsync(new MemoryStream([]), 100, CancellationToken.None));

    [Fact]
    public async Task Read_Truncated_Throws()
    {
        var buffer = new byte[10];
        int n = WebSocketFrame.Encode(buffer, WebSocketFrame.Binary, new byte[8]);
        await Assert.ThrowsAsync<EndOfStreamException>(async () =>
            await WebSocketFrame.ReadAsync(new MemoryStream(buffer, 0, n - 3), 100, CancellationToken.None));
    }

    [Fact]
    public async Task Read_TooLarge_Throws()
    {
        var buffer = new byte[WebSocketFrame.HeaderSize(1000, false) + 1000];
        WebSocketFrame.Encode(buffer, WebSocketFrame.Binary, new byte[1000]);
        await Assert.ThrowsAsync<InvalidDataException>(async () =>
            await WebSocketFrame.ReadAsync(new MemoryStream(buffer), 999, CancellationToken.None));
    }

    [Fact]
    public async Task Read_OversizedControlFrame_Throws()
    {
        var buffer = new byte[WebSocketFrame.HeaderSize(200, false) + 200];
        WebSocketFrame.Encode(buffer, WebSocketFrame.Ping, new byte[200]);
        await Assert.ThrowsAsync<InvalidDataException>(async () =>
            await WebSocketFrame.ReadAsync(new MemoryStream(buffer), 1000, CancellationToken.None));
    }

    [Fact]
    public void Encode_FinFlagAndOpcode()
    {
        var buffer = new byte[10];
        WebSocketFrame.Encode(buffer, WebSocketFrame.Text, "hi"u8, fin: false);
        Assert.Equal(0x01, buffer[0]);
        WebSocketFrame.Encode(buffer, WebSocketFrame.Close, [], fin: true);
        Assert.Equal(0x88, buffer[0]);
    }
}

public class WebSocketMessageStreamTests
{
    private static byte[] MaskedClientFrame(byte opcode, byte[] payload)
    {
        var buffer = new byte[WebSocketFrame.HeaderSize(payload.Length, true) + payload.Length];
        WebSocketFrame.Encode(buffer, opcode, payload, mask: 0x01020304);
        return buffer;
    }

    [Fact]
    public async Task Read_ConcatenatesMessagePayloads_AndSupportsPartialReads()
    {
        var input = new MemoryStream();
        input.Write(MaskedClientFrame(WebSocketFrame.Binary, [1, 2, 3, 4]));
        input.Write(MaskedClientFrame(WebSocketFrame.Binary, [5, 6]));
        input.Position = 0;
        var ws = new WebSocketMessageStream(new DuplexStream(input, new MemoryStream()));

        var buf = new byte[3];
        Assert.Equal(3, await ws.ReadAsync(buf));
        Assert.Equal([1, 2, 3], buf);
        Assert.Equal(1, await ws.ReadAsync(buf));
        Assert.Equal(4, buf[0]);
        Assert.Equal(2, await ws.ReadAsync(buf));
        Assert.Equal([5, 6], buf[..2]);
        Assert.Equal(0, await ws.ReadAsync(buf));
        Assert.True(ws.IsClosed);
    }

    [Fact]
    public async Task Write_SendsOneUnmaskedBinaryFramePerCall()
    {
        var output = new MemoryStream();
        var ws = new WebSocketMessageStream(new DuplexStream(new MemoryStream(), output));
        await ws.WriteAsync(new byte[] { 9, 8, 7 });
        await ws.WriteAsync(new byte[200]);

        output.Position = 0;
        var f1 = (await WebSocketFrame.ReadAsync(output, 1000, CancellationToken.None))!.Value;
        var f2 = (await WebSocketFrame.ReadAsync(output, 1000, CancellationToken.None))!.Value;
        Assert.Equal(WebSocketFrame.Binary, f1.Opcode);
        Assert.Equal([9, 8, 7], f1.Payload);
        Assert.Equal(200, f2.Payload.Length);
        Assert.Equal(output.Length, output.Position);
    }

    [Fact]
    public async Task Ping_IsAnsweredWithPong_AndNotSurfacedAsData()
    {
        var input = new MemoryStream();
        input.Write(MaskedClientFrame(WebSocketFrame.Ping, [42]));
        input.Write(MaskedClientFrame(WebSocketFrame.Binary, [1]));
        input.Position = 0;
        var output = new MemoryStream();
        var ws = new WebSocketMessageStream(new DuplexStream(input, output));

        var buf = new byte[4];
        Assert.Equal(1, await ws.ReadAsync(buf));
        Assert.Equal(1, buf[0]);

        output.Position = 0;
        var pong = (await WebSocketFrame.ReadAsync(output, 100, CancellationToken.None))!.Value;
        Assert.Equal(WebSocketFrame.Pong, pong.Opcode);
        Assert.Equal([42], pong.Payload);
    }

    [Fact]
    public async Task CloseFrame_EndsStream_AndIsEchoed()
    {
        var input = new MemoryStream(MaskedClientFrame(WebSocketFrame.Close, [0x03, 0xE8]));
        var output = new MemoryStream();
        var ws = new WebSocketMessageStream(new DuplexStream(input, output));

        Assert.Equal(0, await ws.ReadAsync(new byte[4]));
        Assert.True(ws.IsClosed);
        output.Position = 0;
        Assert.Equal(WebSocketFrame.Close, (await WebSocketFrame.ReadAsync(output, 100, CancellationToken.None))!.Value.Opcode);
    }

    [Fact]
    public async Task GarbageInput_ClosesInsteadOfThrowing()
    {
        var ws = new WebSocketMessageStream(new DuplexStream(new MemoryStream([0x82, 0x7F, 0xFF, 0xFF]), new MemoryStream()));
        Assert.Equal(0, await ws.ReadAsync(new byte[4]));
        Assert.True(ws.IsClosed);
    }

    private sealed class DuplexStream(Stream input, Stream output) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => input.Read(buffer, offset, count);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) => input.ReadAsync(buffer, ct);
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default) => output.WriteAsync(buffer, ct);
        public override void Write(byte[] buffer, int offset, int count) => output.Write(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}

public class WebServerIntegrationTests : IAsyncLifetime
{
    private sealed class DictAssets(Dictionary<string, byte[]> files) : IAssetSource
    {
        public ValueTask<byte[]?> ReadAsync(string assetPath, CancellationToken ct) =>
            ValueTask.FromResult(files.TryGetValue(assetPath, out var b) ? b : null);
    }

    private readonly CancellationTokenSource _cts = new();
    private WebServer _server = null!;
    private Task _run = Task.CompletedTask;
    private readonly List<byte[]> _received = [];

    public async Task InitializeAsync()
    {
        var files = new Dictionary<string, byte[]>
        {
            ["index.html"] = Encoding.UTF8.GetBytes("<html>hello</html>"),
            ["app.js"] = Encoding.UTF8.GetBytes(new string('a', 5000)),
            ["logo.png"] = [1, 2, 3],
        };
        _server = new WebServer(new DictAssets(files), EchoAsync, port: 0);
        _run = _server.RunAsync(_cts.Token);
        for (int i = 0; i < 100 && _server.Port == 0; i++) await Task.Delay(10);
    }

    public async Task DisposeAsync()
    {
        _cts.Cancel();
        await Task.WhenAny(_run, Task.Delay(1000));
    }

    private async Task EchoAsync(AcceptedWebSocket socket)
    {
        // Echo every received chunk back as its own message.
        var buffer = new byte[4096];
        int n;
        while ((n = await socket.Stream.ReadAsync(buffer)) > 0)
        {
            _received.Add(buffer[..n]);
            await socket.Stream.WriteAsync(buffer.AsMemory(0, n));
        }
    }

    private HttpClient NewClient(bool gzip = false)
    {
        var handler = new HttpClientHandler { AutomaticDecompression = gzip ? DecompressionMethods.None : DecompressionMethods.None };
        return new HttpClient(handler) { BaseAddress = new Uri($"http://127.0.0.1:{_server.Port}") };
    }

    [Fact]
    public async Task Root_ServesIndexHtml_WithNoCache()
    {
        using var http = NewClient();
        var r = await http.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("<html>hello</html>", await r.Content.ReadAsStringAsync());
        Assert.Equal("text/html; charset=utf-8", r.Content.Headers.ContentType!.ToString());
        Assert.Contains("no-cache", r.Headers.CacheControl!.ToString());
    }

    [Fact]
    public async Task SpaRoute_FallsBackToIndex()
    {
        using var http = NewClient();
        Assert.Equal("<html>hello</html>", await http.GetStringAsync("/mirror"));
    }

    [Fact]
    public async Task MissingFileWithExtension_Is404()
    {
        using var http = NewClient();
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/nope.js")).StatusCode);
    }

    [Fact]
    public async Task Gzip_IsUsedForTextWhenAccepted_AndNotForBinary()
    {
        using var http = NewClient();
        var js = new HttpRequestMessage(HttpMethod.Get, "/app.js");
        js.Headers.AcceptEncoding.ParseAdd("gzip");
        var r = await http.SendAsync(js);
        Assert.Contains("gzip", r.Content.Headers.ContentEncoding);
        Assert.True(r.Content.Headers.ContentLength < 5000);

        var png = new HttpRequestMessage(HttpMethod.Get, "/logo.png");
        png.Headers.AcceptEncoding.ParseAdd("gzip");
        var p = await http.SendAsync(png);
        Assert.Empty(p.Content.Headers.ContentEncoding);
        Assert.Equal([1, 2, 3], await p.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task PlainText_NotGzipped_WhenNotAccepted()
    {
        using var http = NewClient();
        var r = await http.GetAsync("/app.js");
        Assert.Empty(r.Content.Headers.ContentEncoding);
        Assert.Equal(5000, (await r.Content.ReadAsByteArrayAsync()).Length);
    }

    [Fact]
    public async Task NonGet_Is405()
    {
        using var http = NewClient();
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await http.PostAsync("/", new StringContent("x"))).StatusCode);
    }

    [Fact]
    public async Task Traversal_IsNotServed()
    {
        using var http = NewClient();
        var r = await http.GetAsync("/%2e%2e/secret.txt");
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }

    [Fact]
    public async Task WebSocket_EchoesBinaryMessages()
    {
        using var ws = new ClientWebSocket();
        await ws.ConnectAsync(new Uri($"ws://127.0.0.1:{_server.Port}/ws"), CancellationToken.None);

        var payload = Enumerable.Range(0, 3000).Select(i => (byte)i).ToArray();
        await ws.SendAsync(payload, WebSocketMessageType.Binary, true, CancellationToken.None);

        var received = new List<byte>();
        var buf = new byte[8192];
        while (received.Count < payload.Length)
        {
            var r = await ws.ReceiveAsync(buf, CancellationToken.None);
            received.AddRange(buf.AsSpan(0, r.Count).ToArray());
        }
        Assert.Equal(payload, received.ToArray());

        await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
    }

    [Fact]
    public async Task WebSocketPath_WithoutUpgrade_FallsThroughToApp()
    {
        using var http = NewClient();
        // /ws has no extension -> SPA fallback (index.html), not a crash.
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/ws")).StatusCode);
    }
}
