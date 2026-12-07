using System.Net;
using System.Net.Sockets;
using BydShare.Protocol;

namespace BydShare.Sender.Cast;

/// <summary>
/// TCP listener; serves one receiver at a time and stays alive across reconnects. A receiver that connects
/// before screen-capture consent exists is held (after its Hello) while <c>onConsentNeeded</c> prompts the user.
/// </summary>
internal sealed class StreamServer
{
    private static readonly TimeSpan ConsentWait = TimeSpan.FromMinutes(2);

    private readonly ClientSession _session;
    private readonly ProjectionGate _gate;
    private readonly Action _onConsentNeeded;
    private readonly int _port;
    private CancellationTokenSource? _sessionCts;

    /// <summary>A receiver finished its Hello (it is connected, even if still waiting for consent).</summary>
    public event Action? SessionStarted;

    /// <summary>The receiver left (or the session was aborted).</summary>
    public event Action? SessionEnded;

    public StreamServer(ClientSession session, ProjectionGate gate, Action onConsentNeeded, int port = ProtocolConstants.DefaultPort)
    {
        _session = session;
        _gate = gate;
        _onConsentNeeded = onConsentNeeded;
        _port = port;
    }

    /// <summary>Ends the current client session (e.g. the projection was stopped).</summary>
    public void AbortSession() => Interlocked.Exchange(ref _sessionCts, null)?.Cancel();

    public async Task RunAsync(CancellationToken ct)
    {
        var listener = new TcpListener(IPAddress.Any, _port);
        listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        listener.Start(1);
        BydLog.D($"Listening on port {_port}");
        using var _ = ct.Register(listener.Stop);

        try
        {
            while (!ct.IsCancellationRequested)
            {
                PublishIdle();
                using var client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                BydLog.D($"Client connected: {client.Client.RemoteEndPoint}");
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
            }
        }
        catch (Exception) when (ct.IsCancellationRequested) { }
        finally
        {
            listener.Stop();
        }
    }

    private async Task ServeAsync(TcpClient client, CancellationToken ct)
    {
        using var sessionCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _sessionCts = sessionCts;
        try
        {
            var (reader, writer, hello) = await ClientSession.HandshakeAsync(client, sessionCts.Token).ConfigureAwait(false);
            using var _ = writer;
            SessionStarted?.Invoke();

            var projection = _gate.Current;
            if (projection == null)
            {
                CastStatus.Set(CastState.Listening, "الشاشة متصلة — اضغط الإشعار لبدء البث");
                _onConsentNeeded();
                projection = await WaitForProjectionAsync(client, sessionCts.Token).ConfigureAwait(false);
                if (projection == null) return;
            }
            await _session.RunAsync(reader, writer, hello, projection, sessionCts.Token).ConfigureAwait(false);
        }
        finally
        {
            Interlocked.CompareExchange(ref _sessionCts, null, sessionCts);
            SessionEnded?.Invoke();
        }
    }

    private async Task<ProjectionContext?> WaitForProjectionAsync(TcpClient client, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + ConsentWait;
        while (DateTime.UtcNow < deadline)
        {
            var available = _gate.WaitAsync();
            await Task.WhenAny(available, Task.Delay(500, ct)).ConfigureAwait(false);
            if (available.IsCompletedSuccessfully) return available.Result;
            if (IsClosedByPeer(client)) return null;
        }
        return null;
    }

    private static bool IsClosedByPeer(TcpClient client)
    {
        try { return client.Client.Poll(0, SelectMode.SelectRead) && client.Client.Available == 0; }
        catch (Exception) { return true; }
    }

    private void PublishIdle()
    {
        if (_gate.Current != null) CastStatus.Set(CastState.WaitingForClient, "بانتظار اتصال شاشة السيارة…");
        else CastStatus.Set(CastState.Listening, "جاهز — بانتظار الشاشة (أو اضغط ابدأ البث)");
    }
}
