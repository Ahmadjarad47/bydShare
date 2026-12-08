using Android.Media;
using BydShare.Core;
using BydShare.Protocol;

namespace BydShare.Sender.Cast;

/// <summary>
/// Everything video for one client: Config packet, encoder, virtual-display attachment, frame sender and the
/// adaptive-bitrate loop. <see cref="RestartAsync"/> swaps the encoder when the phone rotates/resizes.
/// </summary>
internal sealed class VideoPipeline : IDisposable
{
    private readonly PacketWriter _writer;
    private readonly ProjectionContext _projection;
    private readonly MediaCodecInfo _info;
    private readonly int _densityDpi;
    private readonly BitrateController _bitrate;
    private VideoEncoder? _encoder;

    public VideoPipeline(PacketWriter writer, ProjectionContext projection, string mime, MediaCodecInfo info,
        int densityDpi, QualityPreset preset, int? bitrateCeilingBps = null, int pixels = 0)
    {
        _writer = writer;
        _projection = projection;
        Mime = mime;
        _info = info;
        _densityDpi = densityDpi;
        _bitrate = new BitrateController(preset, bitrateCeilingBps, pixels);
        if (EncoderCatalog.BitrateRange(info, mime) is { } range) _bitrate.SetEncoderRange(range.Min, range.Max);
        Sender = new FrameSender(writer, RequestKeyFrame);
    }

    public string Mime { get; }
    public FrameSender Sender { get; }
    public int Width { get; private set; }
    public int Height { get; private set; }
    public int Rotation { get; private set; }

    public bool Matches(int width, int height, int rotation) =>
        Width == width && Height == height && Rotation == rotation;

    /// <summary>
    /// Starts a new encoder first (so a failure never leaves the receiver with a Config and no video), then sends
    /// Config, then lets the encoder output flow and points the virtual display at it.
    /// </summary>
    public async Task StartAsync(int width, int height, int rotation, CancellationToken ct)
    {
        var encoder = new VideoEncoder(new EncoderOptions(Mime, width, height, _bitrate.CurrentBps), Sender.Enqueue);
        encoder.Start();
        try
        {
            await _writer.WriteAsync(PacketType.Config, new ConfigPayload(Mime, width, height, rotation).Serialize(), ct).ConfigureAwait(false);
            encoder.BeginDrain();
            _projection.Display.Attach(width, height, _densityDpi, encoder.InputSurface);
        }
        catch
        {
            encoder.Dispose();
            throw;
        }
        _encoder = encoder;
        (Width, Height, Rotation) = (width, height, rotation);
    }

    public async Task RestartAsync(int width, int height, int rotation, CancellationToken ct)
    {
        BydLog.D($"Restarting encoder {Width}x{Height} -> {width}x{height} rot={rotation}");
        StopEncoder();
        Sender.Reset();
        await StartAsync(width, height, rotation, ct).ConfigureAwait(false);
    }

    public void RequestKeyFrame() => _encoder?.RequestKeyFrame();

    /// <summary>Once a second: feed link health to the controller and apply any new bitrate.</summary>
    public async Task AdaptBitrateAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await Task.Delay(1000, ct).ConfigureAwait(false);
            if (_bitrate.Update(Sender.TakeSample()) is { } bps)
            {
                BydLog.D($"Bitrate -> {bps / 1000} kbps");
                _encoder?.SetBitrate(bps);
            }
        }
    }

    private void StopEncoder()
    {
        _projection.Display.Detach();
        var encoder = _encoder;
        _encoder = null;
        encoder?.Dispose();
    }

    public void Dispose()
    {
        StopEncoder();
        Sender.Dispose();
    }
}
