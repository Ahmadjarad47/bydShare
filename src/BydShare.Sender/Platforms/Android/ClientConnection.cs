using System.Net.Sockets;
using BydShare.Core.Web;

namespace BydShare.Sender.Cast;

/// <summary>
/// A receiver connection, independent of the transport. Both implementations expose a Stream carrying the
/// same packets, so <see cref="ClientSession"/> is shared: TCP (native receiver) and WebSocket (web receiver).
/// </summary>
internal interface IClientConnection : IDisposable
{
    Stream Stream { get; }
    string Description { get; }

    /// <summary>True for browser clients (H.264 only, lower bitrate ceiling).</summary>
    bool IsWeb { get; }

    /// <summary>True once the peer has closed its side (used while waiting for screen-capture consent).</summary>
    bool IsClosedByPeer();

    /// <summary>Completes when the connection is disposed (lets the WebSocket handler know it may return).</summary>
    Task Closed { get; }
}

internal abstract class ClientConnectionBase : IClientConnection
{
    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public abstract Stream Stream { get; }
    public abstract string Description { get; }
    public abstract bool IsWeb { get; }
    public Task Closed => _closed.Task;

    /// <summary>OS-level keep-alive as a second line of defence behind the application idle timeout.</summary>
    protected static void EnableKeepAlive(TcpClient client)
    {
        try
        {
            var socket = client.Client;
            socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
            socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, 5);
            socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, 2);
            socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveRetryCount, 3);
        }
        catch (Exception) { /* not every stack supports tuning; plain keep-alive is already on */ }
    }

    protected static bool PeerClosed(TcpClient client)
    {
        try { return client.Client.Poll(0, SelectMode.SelectRead) && client.Client.Available == 0; }
        catch (Exception) { return true; }
    }

    public abstract bool IsClosedByPeer();

    public virtual void Dispose() => _closed.TrySetResult();
}

internal sealed class TcpConnection : ClientConnectionBase
{
    private const int SendBufferBytes = 256 * 1024;
    private readonly TcpClient _client;

    public TcpConnection(TcpClient client)
    {
        _client = client;
        client.NoDelay = true;
        client.SendBufferSize = SendBufferBytes;
        EnableKeepAlive(client);
        Stream = client.GetStream();
        Description = $"tcp {client.Client.RemoteEndPoint}";
    }

    public override Stream Stream { get; }
    public override string Description { get; }
    public override bool IsWeb => false;
    public override bool IsClosedByPeer() => PeerClosed(_client);

    public override void Dispose()
    {
        _client.Dispose();
        base.Dispose();
    }
}

internal sealed class WebConnection : ClientConnectionBase
{
    private readonly AcceptedWebSocket _socket;

    public WebConnection(AcceptedWebSocket socket)
    {
        _socket = socket;
        socket.Client.SendBufferSize = 256 * 1024;
        EnableKeepAlive(socket.Client);
        Description = $"web {socket.Client.Client.RemoteEndPoint}";
    }

    public override Stream Stream => _socket.Stream;
    public override string Description { get; }
    public override bool IsWeb => true;
    public override bool IsClosedByPeer() => _socket.Stream.IsClosed || PeerClosed(_socket.Client);

    public override void Dispose()
    {
        _socket.Stream.Dispose();
        base.Dispose();
    }
}
