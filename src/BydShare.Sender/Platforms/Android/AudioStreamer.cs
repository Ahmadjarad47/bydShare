using System.Buffers;
using System.Diagnostics;
using System.Threading.Channels;
using Android;
using Android.Content.PM;
using Android.Media;
using Android.Media.Projection;
using BydShare.Protocol;

namespace BydShare.Sender.Cast;

/// <summary>
/// Captures the phone's playback audio (media / game / unknown usages) as 48 kHz stereo PCM16 in 10 ms chunks
/// and streams them as Audio packets. The send queue is bounded: when the network is behind, the oldest
/// chunks are dropped so audio latency stays bounded.
/// </summary>
internal sealed class AudioStreamer : IDisposable
{
    private const int QueueCapacity = 20; // 200 ms

    private readonly AudioRecord _record;
    private readonly PacketWriter _writer;
    private readonly Channel<AudioChunk> _queue;
    private readonly CancellationTokenSource _cts;
    private readonly Thread _captureThread;
    private readonly Task _sendTask;
    private volatile bool _stopping;

    private readonly record struct AudioChunk(byte[] Buffer, int Length, long PtsUs);

    private AudioStreamer(AudioRecord record, PacketWriter writer, CancellationToken ct)
    {
        _record = record;
        _writer = writer;
        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _queue = Channel.CreateBounded<AudioChunk>(
            new BoundedChannelOptions(QueueCapacity) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true, SingleWriter = true },
            dropped => ArrayPool<byte>.Shared.Return(dropped.Buffer));

        _record.StartRecording();
        _captureThread = new Thread(CaptureLoop) { IsBackground = true, Name = "BydShare.AudioCapture" };
        _captureThread.Start();
        _sendTask = Task.Run(() => SendLoopAsync(_cts.Token), CancellationToken.None);
    }

    /// <summary>Returns null (video-only) when permission is missing or the capture cannot start.</summary>
    public static AudioStreamer? TryStart(MediaProjection projection, PacketWriter writer, CancellationToken ct)
    {
        try
        {
            var context = Android.App.Application.Context;
            if (context.CheckSelfPermission(Manifest.Permission.RecordAudio) != Permission.Granted)
            {
                BydLog.W("RECORD_AUDIO not granted: streaming video only");
                return null;
            }

            var capture = new AudioPlaybackCaptureConfiguration.Builder(projection)
                .AddMatchingUsage(AudioUsageKind.Media)!
                .AddMatchingUsage(AudioUsageKind.Game)!
                .AddMatchingUsage(AudioUsageKind.Unknown)!
                .Build()!;
            var format = new AudioFormat.Builder()
                .SetEncoding(Encoding.Pcm16bit)!
                .SetSampleRate(ProtocolConstants.AudioSampleRate)!
                .SetChannelMask(ChannelOut.Stereo)!
                .Build()!;
            int minBuffer = AudioRecord.GetMinBufferSize(ProtocolConstants.AudioSampleRate, ChannelIn.Stereo, Encoding.Pcm16bit);
            var record = new AudioRecord.Builder()
                .SetAudioPlaybackCaptureConfig(capture)!
                .SetAudioFormat(format)!
                .SetBufferSizeInBytes(Math.Max(minBuffer, ProtocolConstants.AudioChunkBytes * 8))!
                .Build()!;
            return new AudioStreamer(record, writer, ct);
        }
        catch (Exception ex)
        {
            BydLog.E("Audio capture unavailable", ex);
            return null;
        }
    }

    private void CaptureLoop()
    {
        var clock = Stopwatch.StartNew();
        try
        {
            while (!_stopping)
            {
                var buffer = ArrayPool<byte>.Shared.Rent(ProtocolConstants.AudioChunkBytes);
                int read = ReadFully(buffer);
                if (read <= 0)
                {
                    ArrayPool<byte>.Shared.Return(buffer);
                    if (_stopping) break;
                    continue;
                }
                long ptsUs = clock.ElapsedTicks * 1_000_000L / Stopwatch.Frequency;
                if (!_queue.Writer.TryWrite(new AudioChunk(buffer, read, ptsUs)))
                    ArrayPool<byte>.Shared.Return(buffer);
            }
        }
        catch (Exception ex)
        {
            if (!_stopping) BydLog.E("Audio capture loop failed", ex);
        }
    }

    private int ReadFully(byte[] buffer)
    {
        int total = 0;
        while (total < ProtocolConstants.AudioChunkBytes && !_stopping)
        {
            int n = _record.Read(buffer, total, ProtocolConstants.AudioChunkBytes - total);
            if (n < 0) return n;
            total += n;
        }
        return total;
    }

    private async Task SendLoopAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var chunk in _queue.Reader.ReadAllAsync(ct).ConfigureAwait(false))
            {
                try
                {
                    await _writer.WriteAsync(PacketType.Audio, PacketFlags.None, chunk.PtsUs,
                        chunk.Buffer.AsMemory(0, chunk.Length), ct).ConfigureAwait(false);
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(chunk.Buffer);
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { BydLog.W($"Audio send ended: {ex.Message}"); }
    }

    public void Dispose()
    {
        _stopping = true;
        _cts.Cancel();
        try { _record.Stop(); } catch (Exception ex) { BydLog.W($"AudioRecord stop failed: {ex.Message}"); }
        _captureThread.Join(1000);
        _queue.Writer.TryComplete();
        try { _sendTask.Wait(1000); } catch (Exception) { /* cancelled */ }
        while (_queue.Reader.TryRead(out var c)) ArrayPool<byte>.Shared.Return(c.Buffer);
        _record.Release();
        _record.Dispose();
        _cts.Dispose();
    }
}
