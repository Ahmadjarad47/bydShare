using System.Threading.Channels;
using BydShare.Protocol;

namespace BydShare.Receiver.Mirror;

/// <summary>
/// Sends touch/key packets strictly in order (a single writer loop), so Down/Move/Up can never be reordered
/// by concurrent socket writes.
/// </summary>
internal sealed class InputSender : IDisposable
{
    private readonly Channel<(PacketType Type, byte[] Payload)> _queue =
        Channel.CreateUnbounded<(PacketType, byte[])>(new UnboundedChannelOptions { SingleReader = true });
    private readonly Task _loop;

    public InputSender(PacketWriter writer, CancellationToken ct) =>
        _loop = Task.Run(() => RunAsync(writer, ct), CancellationToken.None);

    public void SendTouch(TouchPayload touch) => _queue.Writer.TryWrite((PacketType.Touch, touch.Serialize()));

    public void SendKey(KeyPayload key) => _queue.Writer.TryWrite((PacketType.Key, key.Serialize()));

    public void SendText(TextPayload text) => _queue.Writer.TryWrite((PacketType.Text, text.Serialize()));

    public void SendLaunchApp(LaunchAppPayload app) => _queue.Writer.TryWrite((PacketType.LaunchApp, app.Serialize()));

    private async Task RunAsync(PacketWriter writer, CancellationToken ct)
    {
        try
        {
            await foreach (var (type, payload) in _queue.Reader.ReadAllAsync(ct).ConfigureAwait(false))
                await writer.WriteAsync(type, payload, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { BydLog.W($"Input sender ended: {ex.Message}"); }
    }

    public void Dispose()
    {
        _queue.Writer.TryComplete();
        try { _loop.Wait(500); } catch (Exception) { /* cancelled */ }
    }
}
