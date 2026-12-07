using System.Buffers;
using Android.Media;
using Android.OS;
using Android.Views;
using BydShare.Protocol;

namespace BydShare.Sender.Cast;

internal sealed record EncoderOptions(
    string Mime, int Width, int Height, int Bitrate = 12_000_000, int FrameRate = 60, int IFrameIntervalSec = 3);

/// <summary>
/// Hardware MediaCodec encoder fed through an input Surface. Output is drained on a dedicated thread and
/// handed to <c>onFrame</c> (called on that thread; keep it fast).
/// </summary>
internal sealed class VideoEncoder : IDisposable
{
    private const int AvcProfileHigh = 8; // MediaCodecInfo.CodecProfileLevel.AVCProfileHigh
    private const int BitrateModeCbr = 2; // MediaCodecInfo.EncoderCapabilities.BITRATE_MODE_CBR

    private readonly EncoderOptions _options;
    private readonly Action<EncodedFrame> _onFrame;
    private MediaCodec? _codec;
    private Thread? _drainThread;
    private volatile bool _stopping;

    public Surface InputSurface { get; private set; } = null!;
    public int FrameRate { get; private set; }

    public VideoEncoder(EncoderOptions options, Action<EncodedFrame> onFrame)
    {
        _options = options;
        _onFrame = onFrame;
    }

    public void Start()
    {
        var info = EncoderCatalog.Find(_options.Mime)
                   ?? throw new InvalidOperationException($"No encoder for {_options.Mime}");
        FrameRate = Math.Min(_options.FrameRate, EncoderCatalog.PickFrameRate(info, _options.Mime, _options.Width, _options.Height));
        BydLog.D($"Encoder {info.Name} {_options.Mime} {_options.Width}x{_options.Height} @{FrameRate} {_options.Bitrate / 1000} kbps");

        var format = BuildFormat(info);
        var codec = MediaCodec.CreateByCodecName(info.Name!)!;
        try
        {
            codec.Configure(format, null, null, MediaCodecConfigFlags.Encode);
            InputSurface = codec.CreateInputSurface()!;
            codec.Start();
        }
        catch
        {
            codec.Release();
            throw;
        }

        _codec = codec;
        _drainThread = new Thread(DrainLoop) { IsBackground = true, Name = "BydShare.EncoderDrain" };
        _drainThread.Start();
    }

    private MediaFormat BuildFormat(MediaCodecInfo info)
    {
        var format = MediaFormat.CreateVideoFormat(_options.Mime, _options.Width, _options.Height);
        format.SetInteger(MediaFormat.KeyColorFormat, (int)MediaCodecCapabilities.Formatsurface);
        format.SetInteger(MediaFormat.KeyBitRate, _options.Bitrate);
        format.SetInteger(MediaFormat.KeyBitrateMode, BitrateModeCbr);
        format.SetInteger(MediaFormat.KeyFrameRate, FrameRate);
        format.SetInteger(MediaFormat.KeyIFrameInterval, _options.IFrameIntervalSec);
        format.SetInteger(MediaFormat.KeyPriority, 0); // real-time
        format.SetLong(MediaFormat.KeyRepeatPreviousFrameAfter, 100_000); // re-emit static screens
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
            format.SetInteger(MediaFormat.KeyLatency, 1);

        if (_options.Mime == Codecs.Avc && EncoderCatalog.SupportsProfile(info, _options.Mime, AvcProfileHigh))
            format.SetInteger(MediaFormat.KeyProfile, (int)AvcProfileHigh);

        return format;
    }

    public void RequestKeyFrame()
    {
        try
        {
            using var b = new Bundle();
            b.PutInt(MediaCodec.ParameterKeyRequestSyncFrame, 0);
            _codec?.SetParameters(b);
        }
        catch (Exception ex) { BydLog.W($"RequestKeyFrame failed: {ex.Message}"); }
    }

    /// <summary>Seam for adaptive bitrate (phase 6).</summary>
    public void SetBitrate(int bitsPerSecond)
    {
        try
        {
            using var b = new Bundle();
            b.PutInt(MediaCodec.ParameterKeyVideoBitrate, bitsPerSecond);
            _codec?.SetParameters(b);
        }
        catch (Exception ex) { BydLog.W($"SetBitrate failed: {ex.Message}"); }
    }

    private void DrainLoop()
    {
        var codec = _codec!;
        using var info = new MediaCodec.BufferInfo();
        try
        {
            while (!_stopping)
            {
                int index = codec.DequeueOutputBuffer(info, 10_000);
                if (index < 0) continue; // try-again / format-changed / buffers-changed: nothing to do

                try
                {
                    if (info.Size > 0) EmitFrame(codec, index, info);
                }
                finally
                {
                    codec.ReleaseOutputBuffer(index, false);
                }

                if ((info.Flags & MediaCodecBufferFlags.EndOfStream) != 0) break;
            }
        }
        catch (Exception ex)
        {
            if (!_stopping) BydLog.E("Encoder drain loop failed", ex);
        }
    }

    private void EmitFrame(MediaCodec codec, int index, MediaCodec.BufferInfo info)
    {
        using var buffer = codec.GetOutputBuffer(index)!;
        var data = ArrayPool<byte>.Shared.Rent(info.Size);
        buffer.Position(info.Offset);
        buffer.Limit(info.Offset + info.Size);
        buffer.Get(data, 0, info.Size);

        var flags = PacketFlags.None;
        if ((info.Flags & MediaCodecBufferFlags.CodecConfig) != 0) flags |= PacketFlags.CodecConfig;
        if ((info.Flags & MediaCodecBufferFlags.KeyFrame) != 0) flags |= PacketFlags.KeyFrame;

        _onFrame(new EncodedFrame(data, info.Size, info.PresentationTimeUs, flags));
    }

    public void Dispose()
    {
        _stopping = true;
        _drainThread?.Join(1000);
        _drainThread = null;

        var codec = _codec;
        _codec = null;
        if (codec != null)
        {
            try { codec.Stop(); } catch (Exception ex) { BydLog.W($"Encoder stop failed: {ex.Message}"); }
            codec.Release();
            codec.Dispose();
        }
        if (InputSurface != null)
        {
            InputSurface.Release();
            InputSurface.Dispose();
        }
    }
}
