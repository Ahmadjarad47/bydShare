using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;
using BydShare.Core.Web;
using BydShare.Protocol;

namespace BydShare.Sender.Cast;

/// <summary>
/// Accepts receivers on TCP (native app, port 27183) and on HTTP/WebSocket (web app, port 27184) and serves
/// them one at a time with the same <see cref="ClientSession"/>. At most one connection waits in the queue
/// (a newer one replaces an older waiting one). A receiver that connects before screen-capture consent
/// exists is held (after its Hello) while <c>onConsentNeeded</c> prompts the user.
/// </summary>
internal sealed class StreamServer
{
    private static readonly TimeSpan ConsentWait = TimeSpan.FromMinutes(2);

    private readonly ClientSession _session;
    private readonly ProjectionGate _gate;
    private readonly Action _onConsentNeeded;
    private readonly IAssetSource _webAssets;
    private readonly int _port;
    private readonly int _webPort;
    private readonly Channel<IClientConnection> _pending;
    private CancellationTokenSource? _sessionCts;

    /// <summary>A receiver finished its Hello (it is connected, even if still waiting for consent).</summary>
    public event Action? SessionStarted;

    /// <summary>The receiver left (or the session was aborted).</summary>
    public event Action? SessionEnded;

    public StreamServer(ClientSession session, ProjectionGate gate, Action onConsentNeeded, IAssetSource webAssets,
        int port = ProtocolConstants.DefaultPort, int webPort = ProtocolConstants.WebPort)
    {
        _session = session;
        _gate = gate;
        _onConsentNeeded = onConsentNeeded;
        _webAssets = webAssets;
        _port = port;
        _webPort = webPort;
        _pending = Channel.CreateBounded<IClientConnection>(
            new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true },
            dropped => dropped.Dispose());
    }

    /// <summary>Ends the current client session (e.g. the projection was stopped).</summary>
    public void AbortSession() => Interlocked.Exchange(ref _sessionCts, null)?.Cancel();

    public async Task RunAsync(CancellationToken ct)
    {
        var tcpTask = Task.Run(() => AcceptTcpAsync(ct), CancellationToken.None);
        var web = new WebServer(_webAssets, OnWebSocketAsync, _webPort, BydLog.D);
        var webTask = Task.Run(() => web.RunAsync(ct), CancellationToken.None);

        try
        {
            while (!ct.IsCancellationRequested)
            {
                PublishIdle();
                var connection = await _pending.Reader.ReadAsync(ct).ConfigureAwait(false);
                BydLog.D($"Client connected: {connection.Description}");
                try
                {
                    await ServeAsync(connection, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested) { /* session aborted */ }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    BydLog.E("Session failed", ex);
                }
                finally
                {
                    connection.Dispose();
                }
            }
        }
        catch (Exception) when (ct.IsCancellationRequested) { }
        finally
        {
            try { await Task.WhenAll(tcpTask, webTask).WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); }
            catch (Exception) { /* listeners stop on cancellation */ }
        }
    }

    private async Task AcceptTcpAsync(CancellationToken ct)
    {
        var listener = new TcpListener(IPAddress.Any, _port);
        listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        listener.Start(2);
        BydLog.D($"Listening on port {_port}");
        using var registration = ct.Register(listener.Stop);
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                await _pending.Writer.WriteAsync(new TcpConnection(client), ct).ConfigureAwait(false);
            }
        }
        catch (Exception) when (ct.IsCancellationRequested) { }
        finally
        {
            listener.Stop();
        }
    }

    /// <summary>Called by the web server for each upgraded socket; returns when the connection is finished.</summary>
    private async Task OnWebSocketAsync(AcceptedWebSocket socket)
    {
        var connection = new WebConnection(socket);
        await _pending.Writer.WriteAsync(connection).ConfigureAwait(false);
        await connection.Closed.ConfigureAwait(false);
    }

    private async Task ServeAsync(IClientConnection connection, CancellationToken ct)
    {
        using var sessionCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _sessionCts = sessionCts;
        try
        {
            var (reader, writer, hello) = await ClientSession.HandshakeAsync(connection.Stream, sessionCts.Token).ConfigureAwait(false);
            using var _ = writer;
            SessionStarted?.Invoke();

            var projection = _gate.Current;
            if (projection == null)
            {
                CastStatus.Set(CastState.Listening, "الشاشة متصلة — اضغط الإشعار لبدء البث");
                _onConsentNeeded();
                projection = await WaitForProjectionAsync(connection, sessionCts.Token).ConfigureAwait(false);
                if (projection == null) return;
            }
            await _session.RunAsync(reader, writer, hello, projection, connection.IsWeb, sessionCts.Token).ConfigureAwait(false);
        }
        finally
        {
            Interlocked.CompareExchange(ref _sessionCts, null, sessionCts);
            SessionEnded?.Invoke();
        }
    }

    private async Task<ProjectionContext?> WaitForProjectionAsync(IClientConnection connection, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + ConsentWait;
        while (DateTime.UtcNow < deadline)
        {
            var available = _gate.WaitAsync();
            await Task.WhenAny(available, Task.Delay(500, ct)).ConfigureAwait(false);
            if (available.IsCompletedSuccessfully) return available.Result;
            if (connection.IsClosedByPeer()) return null;
        }
        return null;
    }

    private void PublishIdle()
    {
        if (_gate.Current != null) CastStatus.Set(CastState.WaitingForClient, "بانتظار اتصال شاشة السيارة…");
        else CastStatus.Set(CastState.Listening, "جاهز — بانتظار الشاشة (أو اضغط ابدأ البث)");
    }
}
