using System.Diagnostics;
using System.Net.Sockets;
using Android.Views;
using BydShare.Protocol;
using BydShare.Receiver.Controls;

namespace BydShare.Receiver.Mirror;

public enum ConnectionState { Idle, Connecting, Streaming, Reconnecting }

public readonly record struct MirrorStats(int RttMs, double Fps, int Width, int Height, string Codec);

/// <summary>
/// Connects to the phone, receives video and renders it on the host's Surface. Reconnects with backoff until
/// cancelled. UI-agnostic on purpose: phase 3 (auto-connect) just calls <see cref="RunAsync"/> with the
/// gateway / NSD address. Events fire on background threads.
/// </summary>
public sealed class MirrorClient : IDisposable
{
    private static readonly TimeSpan InitialBackoff = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);
    private const long KeyFrameRequestMinIntervalMs = 500;

    private readonly ISurfaceHost _surfaceHost;
    private readonly Func<ScreenInfo> _screen;
    private readonly IReadOnlyList<string> _codecs;
    private readonly object _gate = new();

    private VideoDecoder? _decoder;
    private ConfigPayload? _config;
    private byte[]? _csd;
    private PacketWriter? _writer;
    private long _lastKeyFrameRequestTicks;
    private int _rttMs = -1;

    public event Action<ConnectionState, string>? StateChanged;
    public event Action<int, int>? VideoSizeChanged;
    public event Action<MirrorStats>? StatsUpdated;

    public MirrorClient(ISurfaceHost surfaceHost, Func<ScreenInfo> screen)
    {
        _surfaceHost = surfaceHost;
        _screen = screen;
        _codecs = DecoderCatalog.SupportedMimes();
        _surfaceHost.SurfaceChanged += OnSurfaceChanged;
    }

    public async Task RunAsync(string host, int port, CancellationToken ct)
    {
        var backoff = InitialBackoff;
        while (!ct.IsCancellationRequested)
        {
            bool streamed = false;
            try
            {
                SetState(ConnectionState.Connecting, $"جارٍ الاتصال بـ {host}…");
                streamed = await ConnectOnceAsync(host, port, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                BydLog.W($"Connection error: {ex.Message}");
            }

            if (ct.IsCancellationRequested) break;
            backoff = streamed ? InitialBackoff : TimeSpan.FromMilliseconds(Math.Min(backoff.TotalMilliseconds * 1.6, MaxBackoff.TotalMilliseconds));
            SetState(ConnectionState.Reconnecting, "بانتظار الجوال…");
            try { await Task.Delay(backoff, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }
        }
        SetState(ConnectionState.Idle, "غير متصل");
    }

    /// <returns>true if a Config was received (i.e. the stream actually started).</returns>
    private async Task<bool> ConnectOnceAsync(string host, int port, CancellationToken ct)
    {
        using var tcp = new TcpClient { NoDelay = true, ReceiveBufferSize = 512 * 1024 };
        using (var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            connectCts.CancelAfter(ConnectTimeout);
            await tcp.ConnectAsync(host, port, connectCts.Token).ConfigureAwait(false);
        }

        using var stream = tcp.GetStream();
        var reader = new PacketReader(stream);
        using var writer = new PacketWriter(stream);
        _writer = writer;

        var screen = _screen();
        var hello = new HelloPayload(ProtocolConstants.ProtocolVersion, screen.Width, screen.Height, screen.DensityDpi, _codecs, WantsAudio: false);
        await writer.WriteAsync(PacketType.Hello, hello.Serialize(), ct).ConfigureAwait(false);

        using var pingCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var pingTask = Task.Run(() => PingLoopAsync(writer, pingCts.Token), CancellationToken.None);
        bool streamed = false;
        try
        {
            while (true)
            {
                using var packet = await reader.ReadAsync(ct).ConfigureAwait(false);
                if (packet == null) break;
                if (packet.Type == PacketType.Config) streamed = true;
                if (!Handle(packet)) break;
            }
        }
        finally
        {
            pingCts.Cancel();
            try { await pingTask.ConfigureAwait(false); } catch (OperationCanceledException) { }
            catch (Exception ex) { BydLog.W($"Ping loop ended: {ex.Message}"); }

            _writer = null;
            lock (_gate)
            {
                DisposeDecoder();
                _config = null;
                _csd = null;
            }
            if (ct.IsCancellationRequested) await TrySendByeAsync(writer).ConfigureAwait(false);
        }
        return streamed;
    }

    /// <returns>false to end the session.</returns>
    private bool Handle(Packet packet)
    {
        switch (packet.Type)
        {
            case PacketType.Config:
                OnConfig(ConfigPayload.Parse(packet.Payload));
                return true;
            case PacketType.Video:
                OnVideo(packet);
                return true;
            case PacketType.Pong:
                Volatile.Write(ref _rttMs, (int)Math.Max(0, (NowUs() - packet.PtsUs) / 1000));
                return true;
            case PacketType.Bye:
                return false;
            default:
                return true; // Audio etc.: later phases
        }
    }

    private void OnConfig(ConfigPayload config)
    {
        BydLog.D($"Config {config.CodecMime} {config.Width}x{config.Height} rot={config.Rotation}");
        lock (_gate)
        {
            DisposeDecoder();
            _config = config;
            _csd = null;
            if (_surfaceHost.Surface is { IsValid: true } surface) TryCreateDecoder(surface);
        }
        VideoSizeChanged?.Invoke(config.Width, config.Height);
        SetState(ConnectionState.Streaming, "متصل");
    }

    private void OnVideo(Packet packet)
    {
        if (packet.IsCodecConfig)
        {
            lock (_gate)
            {
                _csd = packet.Payload.ToArray(); // once per stream, not a hot path
            }
        }

        bool dropped;
        lock (_gate)
        {
            if (_decoder == null) return; // no surface yet; a key frame is requested when it appears
            dropped = !_decoder.Feed(packet.Buffer, packet.Length, packet.PtsUs, packet.IsCodecConfig, packet.IsKeyFrame);
        }
        if (dropped && !packet.IsCodecConfig) RequestKeyFrame();
    }

    private void OnSurfaceChanged(Surface? surface)
    {
        bool created = false;
        lock (_gate)
        {
            DisposeDecoder();
            if (surface is { IsValid: true }) created = TryCreateDecoder(surface);
        }
        if (created) RequestKeyFrame();
    }

    /// <summary>Must hold <see cref="_gate"/>.</summary>
    private bool TryCreateDecoder(Surface surface)
    {
        var config = _config;
        if (config == null) return false;
        try
        {
            var decoder = new VideoDecoder(config.CodecMime, config.Width, config.Height, surface);
            if (_csd != null) decoder.Feed(_csd, _csd.Length, 0, isCodecConfig: true, isKeyFrame: false);
            _decoder = decoder;
            return true;
        }
        catch (Exception ex)
        {
            BydLog.E("Decoder creation failed", ex);
            return false;
        }
    }

    /// <summary>Must hold <see cref="_gate"/> (or be single-threaded).</summary>
    private void DisposeDecoder()
    {
        var d = _decoder;
        _decoder = null;
        d?.Dispose();
    }

    private void RequestKeyFrame()
    {
        long now = Environment.TickCount64;
        if (now - Interlocked.Read(ref _lastKeyFrameRequestTicks) < KeyFrameRequestMinIntervalMs) return;
        Interlocked.Exchange(ref _lastKeyFrameRequestTicks, now);

        var writer = _writer;
        if (writer == null) return;
        _ = writer.WriteAsync(PacketType.RequestKeyframe).ContinueWith(
            t => BydLog.W($"Keyframe request failed: {t.Exception?.GetBaseException().Message}"),
            TaskContinuationOptions.OnlyOnFaulted);
    }

    private async Task PingLoopAsync(PacketWriter writer, CancellationToken ct)
    {
        long lastFrames = 0;
        long lastTicks = Stopwatch.GetTimestamp();
        for (int tick = 0; !ct.IsCancellationRequested; tick++)
        {
            await Task.Delay(1000, ct).ConfigureAwait(false);
            if (tick % 2 == 0)
                await writer.WriteAsync(PacketType.Ping, PacketFlags.None, NowUs(), ReadOnlyMemory<byte>.Empty, ct).ConfigureAwait(false);

            long frames;
            ConfigPayload? config;
            lock (_gate)
            {
                frames = _decoder?.FramesRendered ?? 0;
                config = _config;
            }
            long nowTicks = Stopwatch.GetTimestamp();
            double seconds = (nowTicks - lastTicks) / (double)Stopwatch.Frequency;
            double fps = frames >= lastFrames && seconds > 0 ? (frames - lastFrames) / seconds : 0;
            lastFrames = frames;
            lastTicks = nowTicks;

            StatsUpdated?.Invoke(new MirrorStats(
                Volatile.Read(ref _rttMs), fps, config?.Width ?? 0, config?.Height ?? 0,
                config?.CodecMime == Codecs.Hevc ? "HEVC" : "H.264"));
        }
    }

    private static async Task TrySendByeAsync(PacketWriter writer)
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
            await writer.WriteAsync(PacketType.Bye, ReadOnlyMemory<byte>.Empty, cts.Token).ConfigureAwait(false);
        }
        catch (Exception) { /* connection already gone */ }
    }

    private static long NowUs() => Stopwatch.GetTimestamp() * 1_000_000L / Stopwatch.Frequency;

    private void SetState(ConnectionState state, string message) => StateChanged?.Invoke(state, message);

    public void Dispose()
    {
        _surfaceHost.SurfaceChanged -= OnSurfaceChanged;
        lock (_gate) DisposeDecoder();
    }
}
