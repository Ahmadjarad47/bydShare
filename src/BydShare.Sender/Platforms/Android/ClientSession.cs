using System.Net.Sockets;
using BydShare.Protocol;

namespace BydShare.Sender.Cast;

/// <summary>One receiver connection: handshake, encoder/audio lifetime, input and ping handling.</summary>
internal sealed class ClientSession
{
    private const int SendBufferBytes = 256 * 1024;

    private readonly Func<ScreenSize> _phoneScreen;
    private readonly IInputInjector _input;
    private readonly Func<bool> _audioEnabled;

    public ClientSession(Func<ScreenSize> phoneScreen, IInputInjector input, Func<bool> audioEnabled)
    {
        _phoneScreen = phoneScreen;
        _input = input;
        _audioEnabled = audioEnabled;
    }

    /// <summary>Reads the receiver's Hello (before any screen-capture consent is needed).</summary>
    public static async Task<(PacketReader Reader, PacketWriter Writer, HelloPayload Hello)> HandshakeAsync(
        TcpClient client, CancellationToken ct)
    {
        client.NoDelay = true;
        client.SendBufferSize = SendBufferBytes;
        var stream = client.GetStream();
        var reader = new PacketReader(stream);
        var writer = new PacketWriter(stream);
        try
        {
            using var packet = await reader.ReadAsync(ct).ConfigureAwait(false)
                               ?? throw new EndOfStreamException("Client closed before Hello");
            if (packet.Type != PacketType.Hello) throw new InvalidDataException($"Expected Hello, got {packet.Type}");
            var hello = HelloPayload.Parse(packet.Payload);
            if (hello.ProtocolVersion != ProtocolConstants.ProtocolVersion)
                throw new InvalidDataException($"Unsupported protocol version {hello.ProtocolVersion}");
            return (reader, writer, hello);
        }
        catch
        {
            writer.Dispose();
            throw;
        }
    }

    public async Task RunAsync(PacketReader reader, PacketWriter writer, HelloPayload hello, ProjectionContext projection, CancellationToken ct)
    {
        BydLog.D($"Hello: {hello.ScreenWidth}x{hello.ScreenHeight}@{hello.DensityDpi} codecs=[{string.Join(",", hello.SupportedCodecs)}] audio={hello.WantsAudio}");

        var phone = _phoneScreen();
        var mime = VideoSizing.ChooseCodec(hello.SupportedCodecs, EncoderCatalog.CanEncode);
        var info = EncoderCatalog.Find(mime) ?? throw new InvalidOperationException($"No encoder for {mime}");
        var (width, height) = VideoSizing.Compute(
            phone.Width, phone.Height, hello.ScreenWidth, hello.ScreenHeight,
            (w, h) => EncoderCatalog.IsSizeSupported(info, mime, w, h));

        // Config first, so the receiver can prepare its decoder before the first frame arrives.
        await writer.WriteAsync(PacketType.Config, new ConfigPayload(mime, width, height, 0).Serialize(), ct).ConfigureAwait(false);

        using var sessionCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        VideoEncoder? encoder = null;
        FrameSender? sender = null;
        AudioStreamer? audio = null;
        try
        {
            VideoEncoder? enc = null;
            sender = new FrameSender(writer, () => enc?.RequestKeyFrame());
            enc = encoder = new VideoEncoder(new EncoderOptions(mime, width, height), sender.Enqueue);
            encoder.Start();
            projection.Display.Attach(width, height, phone.DensityDpi, encoder.InputSurface);

            if (hello.WantsAudio && _audioEnabled())
                audio = AudioStreamer.TryStart(projection.Projection, writer, sessionCts.Token);

            CastStatus.Set(CastState.Streaming,
                $"جارٍ البث {width}x{height} ({(mime == Codecs.Hevc ? "HEVC" : "H.264")}){(audio != null ? " + صوت" : "")}");

            var sendTask = Task.Run(() => sender.RunAsync(sessionCts.Token), CancellationToken.None);
            var readTask = Task.Run(() => ReadLoopAsync(reader, writer, encoder, sessionCts.Token), CancellationToken.None);

            await Task.WhenAny(sendTask, readTask).ConfigureAwait(false);
            sessionCts.Cancel();
            await SwallowAsync(sendTask).ConfigureAwait(false);
            await SwallowAsync(readTask).ConfigureAwait(false);
        }
        finally
        {
            sessionCts.Cancel();
            projection.Display.Detach();
            audio?.Dispose();
            encoder?.Dispose();
            sender?.Dispose();
            BydLog.D($"Session ended (dropped frames: {sender?.DroppedFrames ?? 0})");
        }
    }

    private async Task ReadLoopAsync(PacketReader reader, PacketWriter writer, VideoEncoder encoder, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            using var packet = await reader.ReadAsync(ct).ConfigureAwait(false);
            if (packet == null) return;

            switch (packet.Type)
            {
                case PacketType.RequestKeyframe:
                    encoder.RequestKeyFrame();
                    break;
                case PacketType.Ping:
                    await writer.WriteAsync(PacketType.Pong, PacketFlags.None, packet.PtsUs,
                        packet.Buffer.AsMemory(0, packet.Length), ct).ConfigureAwait(false);
                    break;
                case PacketType.Touch:
                    _input.OnTouch(TouchPayload.Parse(packet.Payload));
                    break;
                case PacketType.Key:
                    _input.OnKey(KeyPayload.Parse(packet.Payload));
                    break;
                case PacketType.Bye:
                    return;
                default:
                    BydLog.W($"Ignoring packet {packet.Type}");
                    break;
            }
        }
    }

    private static async Task SwallowAsync(Task task)
    {
        try { await task.ConfigureAwait(false); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { BydLog.W($"Session task ended: {ex.Message}"); }
    }
}
