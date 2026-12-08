using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace BydShare.Core.Web;

/// <summary>Where the server reads the built web app from (Android assets in the phone app, a dictionary in tests).</summary>
public interface IAssetSource
{
    /// <returns>The file bytes, or null if the asset does not exist.</returns>
    ValueTask<byte[]?> ReadAsync(string assetPath, CancellationToken ct);
}

/// <summary>An upgraded connection; the handler owns it until it finishes (the server then closes the socket).</summary>
public sealed record AcceptedWebSocket(WebSocketMessageStream Stream, TcpClient Client);

/// <summary>
/// Minimal HTTP/1.1 + WebSocket server: static files from an <see cref="IAssetSource"/> (gzip for text assets,
/// cached) and a single <c>/ws</c> endpoint handed to <c>onWebSocket</c>. Written over TcpListener because
/// HttpListener WebSocket support is unreliable on Android.
/// </summary>
public sealed class WebServer
{
    public const string WebSocketPath = "/ws";
    private static readonly TimeSpan HeadTimeout = TimeSpan.FromSeconds(10);

    private readonly IAssetSource _assets;
    private readonly Func<AcceptedWebSocket, Task> _onWebSocket;
    private readonly int _port;
    private readonly ConcurrentDictionary<string, byte[]> _gzipCache = new();
    private readonly Action<string>? _log;
    private readonly X509Certificate? _certificate;
    private TcpListener? _listener;

    /// <param name="certificate">When set, the server speaks HTTPS / wss (TLS) instead of plain HTTP.</param>
    public WebServer(IAssetSource assets, Func<AcceptedWebSocket, Task> onWebSocket, int port, Action<string>? log = null,
        X509Certificate? certificate = null)
    {
        _certificate = certificate;
        _assets = assets;
        _onWebSocket = onWebSocket;
        _port = port;
        _log = log;
    }

    /// <summary>The bound port (useful when constructed with port 0).</summary>
    public int Port => ((IPEndPoint?)_listener?.LocalEndpoint)?.Port ?? _port;

    public async Task RunAsync(CancellationToken ct)
    {
        var listener = new TcpListener(IPAddress.Any, _port);
        listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        listener.Start(8);
        _listener = listener;
        using var registration = ct.Register(listener.Stop);
        _log?.Invoke($"Web server listening on {Port}");

        try
        {
            while (!ct.IsCancellationRequested)
            {
                var client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                _ = Task.Run(() => HandleAsync(client, ct), CancellationToken.None);
            }
        }
        catch (Exception) when (ct.IsCancellationRequested) { }
        finally
        {
            listener.Stop();
        }
    }

    private async Task HandleAsync(TcpClient client, CancellationToken ct)
    {
        try
        {
            client.NoDelay = true;
            Stream stream = client.GetStream();
            if (_certificate != null) stream = await AuthenticateAsync(stream, ct).ConfigureAwait(false);
            var request = await ReadRequestAsync(stream, ct).ConfigureAwait(false);
            if (request == null)
            {
                await WriteSimpleAsync(stream, 400, "Bad Request", "Bad request", ct).ConfigureAwait(false);
                return;
            }

            if (request.Path == WebSocketPath && request.IsWebSocketUpgrade)
            {
                var handshake = Encoding.ASCII.GetBytes(WebSocketFrame.BuildHandshakeResponse(request.Header("Sec-WebSocket-Key")!));
                await stream.WriteAsync(handshake, ct).ConfigureAwait(false);
                await stream.FlushAsync(ct).ConfigureAwait(false);
                await _onWebSocket(new AcceptedWebSocket(new WebSocketMessageStream(stream), client)).ConfigureAwait(false);
                return;
            }

            if (request.Method != "GET")
            {
                await WriteSimpleAsync(stream, 405, "Method Not Allowed", "Only GET is supported", ct).ConfigureAwait(false);
                return;
            }
            await ServeAssetAsync(stream, request, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException or AuthenticationException)
        {
            // client went away
        }
        catch (Exception ex)
        {
            _log?.Invoke($"Web request failed: {ex.Message}");
        }
        finally
        {
            client.Dispose();
        }
    }

    private async Task<Stream> AuthenticateAsync(Stream inner, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(HeadTimeout);
        var ssl = new SslStream(inner, leaveInnerStreamOpen: false);
        await ssl.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
        {
            ServerCertificate = _certificate,
            ClientCertificateRequired = false,
            EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
        }, timeout.Token).ConfigureAwait(false);
        return ssl;
    }

    private static async Task<HttpRequest?> ReadRequestAsync(Stream stream, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(HeadTimeout);

        var buffer = new byte[HttpRequest.MaxHeadBytes];
        int length = 0;
        while (length < buffer.Length)
        {
            int n = await stream.ReadAsync(buffer.AsMemory(length), timeout.Token).ConfigureAwait(false);
            if (n == 0) return null;
            length += n;
            int end = IndexOfHeadEnd(buffer, length);
            if (end >= 0) return HttpRequest.TryParse(Encoding.ASCII.GetString(buffer, 0, end));
        }
        return null; // head too large
    }

    private static int IndexOfHeadEnd(byte[] buffer, int length)
    {
        for (int i = 3; i < length; i++)
            if (buffer[i - 3] == '\r' && buffer[i - 2] == '\n' && buffer[i - 1] == '\r' && buffer[i] == '\n') return i - 3;
        return -1;
    }

    private async Task ServeAssetAsync(Stream stream, HttpRequest request, CancellationToken ct)
    {
        var asset = WebRouting.ResolveAsset(request.Path);
        var body = asset == null ? null : await _assets.ReadAsync(asset, ct).ConfigureAwait(false);
        if (asset == null || body == null)
        {
            await WriteSimpleAsync(stream, 404, "Not Found", "Web app not found (build the web app and rebuild the phone app)", ct).ConfigureAwait(false);
            return;
        }

        var mime = WebRouting.MimeType(asset);
        bool gzip = request.AcceptsGzip && WebRouting.IsCompressible(mime);
        if (gzip) body = _gzipCache.GetOrAdd(asset, _ => Compress(body));

        var cache = asset == WebRouting.IndexFile ? "no-cache" : "public, max-age=3600";
        var head = new StringBuilder()
            .Append("HTTP/1.1 200 OK\r\n")
            .Append($"Content-Type: {mime}\r\n")
            .Append($"Content-Length: {body.Length}\r\n")
            .Append($"Cache-Control: {cache}\r\n")
            .Append(gzip ? "Content-Encoding: gzip\r\nVary: Accept-Encoding\r\n" : "")
            .Append("Connection: close\r\n\r\n");
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head.ToString()), ct).ConfigureAwait(false);
        await stream.WriteAsync(body, ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    private static byte[] Compress(byte[] data)
    {
        using var output = new MemoryStream();
        using (var gz = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true)) gz.Write(data);
        return output.ToArray();
    }

    private static async Task WriteSimpleAsync(Stream stream, int status, string reason, string text, CancellationToken ct)
    {
        var body = Encoding.UTF8.GetBytes(text);
        var head = $"HTTP/1.1 {status} {reason}\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head), ct).ConfigureAwait(false);
        await stream.WriteAsync(body, ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }
}
