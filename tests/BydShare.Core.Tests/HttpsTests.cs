using System.Net.Http;
using System.Net.WebSockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using BydShare.Core.Web;

namespace BydShare.Core.Tests;

public class SelfSignedCertificateTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "bydshare-cert-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public void Create_ProducesAUsableServerCertificate()
    {
        var now = DateTimeOffset.UtcNow;
        using var cert = SelfSignedCertificate.Create(now);
        Assert.True(cert.HasPrivateKey);
        Assert.Equal("CN=BydShare", cert.Subject);
        Assert.True(cert.NotBefore.ToUniversalTime() < now.UtcDateTime);
        Assert.True(cert.NotAfter.ToUniversalTime() > now.AddYears(9).UtcDateTime);
        Assert.Contains(cert.Extensions.OfType<X509EnhancedKeyUsageExtension>().Single().EnhancedKeyUsages.Cast<System.Security.Cryptography.Oid>(),
            o => o.Value == "1.3.6.1.5.5.7.3.1");
    }

    [Fact]
    public void LoadOrCreate_PersistsAndReusesTheSameCertificate()
    {
        var path = Path.Combine(_dir, "web.pfx");
        using var first = SelfSignedCertificate.LoadOrCreate(path);
        Assert.True(File.Exists(path));
        using var second = SelfSignedCertificate.LoadOrCreate(path);
        Assert.Equal(first.Thumbprint, second.Thumbprint);
    }

    [Fact]
    public void LoadOrCreate_ReplacesACorruptFile()
    {
        var path = Path.Combine(_dir, "web.pfx");
        Directory.CreateDirectory(_dir);
        File.WriteAllText(path, "not a certificate");
        using var cert = SelfSignedCertificate.LoadOrCreate(path);
        Assert.True(cert.HasPrivateKey);
        using var again = SelfSignedCertificate.LoadOrCreate(path);
        Assert.Equal(cert.Thumbprint, again.Thumbprint);
    }

    [Fact]
    public void LoadOrCreate_RenewsACertificateThatIsAboutToExpire()
    {
        var path = Path.Combine(_dir, "web.pfx");
        using var first = SelfSignedCertificate.LoadOrCreate(path);
        // Ten years from now the stored certificate is (almost) expired and must be replaced.
        using var renewed = SelfSignedCertificate.LoadOrCreate(path, DateTimeOffset.UtcNow.AddYears(10).AddDays(-10));
        Assert.NotEqual(first.Thumbprint, renewed.Thumbprint);
    }
}

public class HttpsWebServerTests : IAsyncLifetime
{
    private sealed class OneAsset : IAssetSource
    {
        public ValueTask<byte[]?> ReadAsync(string assetPath, CancellationToken ct) =>
            ValueTask.FromResult<byte[]?>(assetPath == "index.html" ? Encoding.UTF8.GetBytes("secure hello") : null);
    }

    private readonly CancellationTokenSource _cts = new();
    private X509Certificate2 _cert = null!;
    private WebServer _server = null!;
    private Task _run = Task.CompletedTask;

    public async Task InitializeAsync()
    {
        _cert = SelfSignedCertificate.Create(DateTimeOffset.UtcNow);
        _server = new WebServer(new OneAsset(), Echo, port: 0, certificate: _cert);
        _run = _server.RunAsync(_cts.Token);
        for (int i = 0; i < 100 && _server.Port == 0; i++) await Task.Delay(10);
    }

    public async Task DisposeAsync()
    {
        _cts.Cancel();
        await Task.WhenAny(_run, Task.Delay(1000));
        _cert.Dispose();
    }

    private static async Task Echo(AcceptedWebSocket socket)
    {
        var buffer = new byte[1024];
        int n;
        while ((n = await socket.Stream.ReadAsync(buffer)) > 0) await socket.Stream.WriteAsync(buffer.AsMemory(0, n));
    }

    [Fact]
    public async Task ServesTheAppOverHttps()
    {
        using var handler = new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true };
        using var http = new HttpClient(handler);
        Assert.Equal("secure hello", await http.GetStringAsync($"https://127.0.0.1:{_server.Port}/"));
    }

    [Fact]
    public async Task WebSocketWorksOverTls()
    {
        using var ws = new ClientWebSocket();
        ws.Options.RemoteCertificateValidationCallback = (_, _, _, _) => true;
        await ws.ConnectAsync(new Uri($"wss://127.0.0.1:{_server.Port}/ws"), CancellationToken.None);
        await ws.SendAsync(new byte[] { 1, 2, 3 }, WebSocketMessageType.Binary, true, CancellationToken.None);
        var buf = new byte[16];
        var r = await ws.ReceiveAsync(buf, CancellationToken.None);
        Assert.Equal([1, 2, 3], buf[..r.Count]);
        await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
    }

    [Fact]
    public async Task PlainHttpToTheTlsPort_IsRejectedWithoutCrashingTheServer()
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        await Assert.ThrowsAnyAsync<Exception>(() => http.GetStringAsync($"http://127.0.0.1:{_server.Port}/"));

        using var handler = new HttpClientHandler { ServerCertificateCustomValidationCallback = (_, _, _, _) => true };
        using var secure = new HttpClient(handler);
        Assert.Equal("secure hello", await secure.GetStringAsync($"https://127.0.0.1:{_server.Port}/"));
    }
}
