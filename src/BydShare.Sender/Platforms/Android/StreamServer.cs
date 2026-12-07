using System.Net;
using System.Net.Sockets;
using BydShare.Protocol;

namespace BydShare.Sender.Cast;

/// <summary>TCP listener; serves one receiver at a time. Stays alive across client reconnects.</summary>
internal sealed class StreamServer
{
    private readonly ClientSession _session;
    private readonly int _port;

    public StreamServer(ClientSession session, int port = ProtocolConstants.DefaultPort)
    {
        _session = session;
        _port = port;
    }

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
                CastStatus.Set(CastState.WaitingForClient, "بانتظار اتصال شاشة السيارة…");
                using var client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                BydLog.D($"Client connected: {client.Client.RemoteEndPoint}");
                try
                {
                    await _session.RunAsync(client, ct).ConfigureAwait(false);
                }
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
}
