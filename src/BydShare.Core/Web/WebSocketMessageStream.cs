using System.Buffers;

namespace BydShare.Core.Web;

/// <summary>
/// Server-side WebSocket exposed as a plain Stream so the packet protocol can run unchanged over it:
/// every WriteAsync becomes exactly one binary message, and reads return the concatenated message payloads.
/// Control frames (ping/close) are handled internally.
/// </summary>
public sealed class WebSocketMessageStream : Stream
{
    private const int MaxFramePayload = 4 * 1024 * 1024;

    private readonly Stream _inner;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private byte[] _current = [];
    private int _currentOffset;
    private volatile bool _closed;

    public WebSocketMessageStream(Stream inner) => _inner = inner;

    /// <summary>True once the peer sent a close frame or the connection ended.</summary>
    public bool IsClosed => _closed;

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
    {
        while (true)
        {
            if (_currentOffset < _current.Length)
            {
                int n = Math.Min(buffer.Length, _current.Length - _currentOffset);
                _current.AsMemory(_currentOffset, n).CopyTo(buffer);
                _currentOffset += n;
                return n;
            }
            if (_closed) return 0;

            WsFrame? frame;
            try
            {
                frame = await WebSocketFrame.ReadAsync(_inner, MaxFramePayload, ct).ConfigureAwait(false);
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                _closed = true;
                return 0;
            }
            if (frame is not { } f) { _closed = true; return 0; }

            switch (f.Opcode)
            {
                case WebSocketFrame.Binary:
                case WebSocketFrame.Text:
                case WebSocketFrame.Continuation:
                    _current = f.Payload;
                    _currentOffset = 0;
                    break;
                case WebSocketFrame.Ping:
                    await SendFrameAsync(WebSocketFrame.Pong, f.Payload, ct).ConfigureAwait(false);
                    break;
                case WebSocketFrame.Close:
                    _closed = true;
                    try { await SendFrameAsync(WebSocketFrame.Close, f.Payload.Length >= 2 ? f.Payload[..2] : [], ct).ConfigureAwait(false); }
                    catch (Exception) { /* peer already gone */ }
                    return 0;
            }
        }
    }

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default) =>
        new(SendFrameAsync(WebSocketFrame.Binary, buffer, ct));

    private async Task SendFrameAsync(byte opcode, ReadOnlyMemory<byte> payload, CancellationToken ct)
    {
        await _writeLock.WaitAsync(ct).ConfigureAwait(false);
        var frame = ArrayPool<byte>.Shared.Rent(WebSocketFrame.HeaderSize(payload.Length, masked: false) + payload.Length);
        try
        {
            int length = WebSocketFrame.Encode(frame, opcode, payload.Span);
            await _inner.WriteAsync(frame.AsMemory(0, length), ct).ConfigureAwait(false);
            await _inner.FlushAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(frame);
            _writeLock.Release();
        }
    }

    public override Task FlushAsync(CancellationToken ct) => Task.CompletedTask; // each frame is flushed when written
    public override void Flush() { }
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("Use ReadAsync");
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException("Use WriteAsync");
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _closed = true;
            _writeLock.Dispose();
            _inner.Dispose();
        }
        base.Dispose(disposing);
    }
}
