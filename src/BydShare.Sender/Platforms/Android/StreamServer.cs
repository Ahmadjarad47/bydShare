using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Channels;
using BydShare.Core;
using BydShare.Core.Web;
using BydShare.Protocol;

namespace BydShare.Sender.Cast;

/// <summary>A connection whose Hello has been read: ready to be served.</summary>
internal sealed record PendingClient(IClientConnection Connection, PacketReader Reader, PacketWriter Writer, HelloPayload Hello) : IDisposable
{
    public void Dispose()
    {
        Writer.Dispose();
        Connection.Dispose();
    }
}

/// <summary>
/// Accepts receivers on TCP (native app, 27183) and HTTP / HTTPS WebSocket (web app, 27184 / 27185) and serves one
/// at a time with the same <see cref="ClientSession"/>. "Newest wins": a connection that completes its Hello
/// replaces any waiting one and ends the active session, so a receiver that vanished (car switched off, no FIN)
/// can never block its successor. A receiver that connects before screen-capture consent exists is held while
/// <c>onConsentNeeded</c> prompts the user.
/// </summary>
internal sealed class StreamServer
{
    private static readonly TimeSpan ConsentWait = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan HandshakeTimeout = TimeSpan.FromSeconds(5);

    private readonly ClientSession _session;
    private readonly AsyncGate<ProjectionContext> _gate;
    private readonly Action _onConsentNeeded;
    private readonly IAssetSource _webAssets;
    private readonly Func<X509Certificate2?>? _certificateFactory;
    private readonly int _port;
    private readonly int _webPort;
    private readonly int _securePort;
    private readonly Channel<PendingClient> _pending;
    private CancellationTokenSource? _sessionCts;
    private CancellationToken _runToken;

    /// <summary>A receiver is about to be served.</summary>
    public event Action? SessionStarted;

    /// <summary>The receiver left (or the session was aborted).</summary>
    public event Action? SessionEnded;

    public StreamServer(ClientSession session, AsyncGate<ProjectionContext> gate, Action onConsentNeeded, IAssetSource webAssets,
        Func<X509Certificate2?>? certificateFactory = null, int port = ProtocolConstants.DefaultPort,
        int webPort = ProtocolConstants.WebPort, int securePort = ProtocolConstants.WebSecurePort)
    {
        _session = session;
        _gate = gate;
        _onConsentNeeded = onConsentNeeded;
        _webAssets = webAssets;
        _certificateFactory = certificateFactory;
        _port = port;
        _webPort = webPort;
        _securePort = securePort;
        _pending = Channel.CreateBounded<PendingClient>(
            new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true },
            dropped => dropped.Dispose());
    }

    /// <summary>Ends the current client session. Safe to call from any thread at any time.</summary>
    public void AbortSession()
    {
        var cts = Interlocked.Exchange(ref _sessionCts, null);
        try { cts?.Cancel(); }
        catch (ObjectDisposedException) { /* the session just finished on its own */ }
    }

    public async Task RunAsync(CancellationToken ct)
    {
        _runToken = ct;
        var listeners = new List<Task>
        {
            Observe(Task.Run(() => AcceptTcpAsync(ct), CancellationToken.None), "TCP listener"),
            Observe(Task.Run(() => new WebServer(_webAssets, OnWebSocketAsync, _webPort, BydLog.D).RunAsync(ct), CancellationToken.None), "web server"),
            Observe(Task.Run(() => RunSecureWebAsync(ct), CancellationToken.None), "secure web server"),
        };

        try
        {
            while (!ct.IsCancellationRequested)
            {
                PublishIdle();
                var client = await _pending.Reader.ReadAsync(ct).ConfigureAwait(false);
                BydLog.D($"Client connected: {client.Connection.Description}");
                try
                {
                    await ServeAsync(client, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { /* session aborted */ }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    BydLog.E("Session failed", ex);
                }
                finally
                {
                    client.Dispose();
                }
            }
        }
        catch (Exception) when (ct.IsCancellationRequested) { }
        finally
        {
            try { await Task.WhenAll(listeners).WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); }
            catch (Exception) { /* listeners stop on cancellation */ }
        }
    }

    private async Task RunSecureWebAsync(CancellationToken ct)
    {
        if (_certificateFactory == null) return;
        X509Certificate2? certificate;
        try
        {
            certificate = _certificateFactory();
        }
        catch (Exception ex)
        {
            BydLog.W($"HTTPS web receiver unavailable (certificate): {ex.Message}");
            return;
        }
        if (certificate == null) return;
        await new WebServer(_webAssets, OnWebSocketAsync, _securePort, BydLog.D, certificate).RunAsync(ct).ConfigureAwait(false);
    }

    private async Task AcceptTcpAsync(CancellationToken ct)
    {
        var listener = new TcpListener(IPAddress.Any, _port);
        listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        listener.Start(4);
        BydLog.D($"Listening on port {_port}");
        using var registration = ct.Register(listener.Stop);
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                _ = OfferAsync(new TcpConnection(client), ct);
            }
        }
        catch (Exception) when (ct.IsCancellationRequested) { }
        finally
        {
            listener.Stop();
        }
    }

    /// <summary>Called by the web servers for each upgraded socket; returns when the connection is finished.</summary>
    private async Task OnWebSocketAsync(AcceptedWebSocket socket)
    {
        var connection = new WebConnection(socket);
        _ = OfferAsync(connection, _runToken);
        await connection.Closed.ConfigureAwait(false);
    }

    /// <summary>
    /// Reads the Hello (5 s limit). On success the connection becomes the newest waiting client and the active
    /// session, if any, is ended ("newest wins"); otherwise the connection is dropped.
    /// </summary>
    private async Task OfferAsync(IClientConnection connection, CancellationToken ct)
    {
        PendingClient? pending = null;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(HandshakeTimeout);
            var (reader, writer, hello) = await ClientSession.HandshakeAsync(connection.Stream, timeout.Token).ConfigureAwait(false);
            pending = new PendingClient(connection, reader, writer, hello);
            await _pending.Writer.WriteAsync(pending, ct).ConfigureAwait(false);
            pending = null; // the queue owns it now
            AbortSession();
        }
        catch (Exception ex)
        {
            BydLog.W($"Handshake failed for {connection.Description}: {ex.Message}");
            if (pending != null) pending.Dispose();
            else connection.Dispose();
        }
    }

    private async Task ServeAsync(PendingClient client, CancellationToken ct)
    {
        using var sessionCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        Volatile.Write(ref _sessionCts, sessionCts);
        SessionStarted?.Invoke();
        try
        {
            var projection = _gate.Current;
            if (projection == null)
            {
                CastStatus.Set(CastState.Listening, "الشاشة متصلة — اضغط الإشعار لبدء البث");
                _onConsentNeeded();
                projection = await WaitForProjectionAsync(client.Connection, sessionCts.Token).ConfigureAwait(false);
                if (projection == null) return;
            }
            await _session.RunAsync(client.Reader, client.Writer, client.Hello, projection, client.Connection.IsWeb, sessionCts.Token)
                .ConfigureAwait(false);
        }
        finally
        {
            Interlocked.CompareExchange(ref _sessionCts, null, sessionCts);
            SessionEnded?.Invoke();
        }
    }

    /// <summary>Waits for the screen-capture grant; ends when the grant arrives, the receiver leaves, time runs out or the session is cancelled.</summary>
    private async Task<ProjectionContext?> WaitForProjectionAsync(IClientConnection connection, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + ConsentWait;
        while (DateTime.UtcNow < deadline)
        {
            var projection = await _gate.WaitAsync(TimeSpan.FromMilliseconds(500), ct).ConfigureAwait(false); // throws when cancelled
            if (projection != null) return projection;
            if (connection.IsClosedByPeer()) return null;
        }
        return null;
    }

    private static Task Observe(Task task, string name) =>
        task.ContinueWith(t => BydLog.E($"{name} stopped unexpectedly", t.Exception?.GetBaseException()),
            CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);

    private void PublishIdle()
    {
        if (_gate.Current != null) CastStatus.Set(CastState.WaitingForClient, "بانتظار اتصال شاشة السيارة…");
        else CastStatus.Set(CastState.Listening, "جاهز — بانتظار الشاشة (أو اضغط ابدأ البث)");
    }
}
