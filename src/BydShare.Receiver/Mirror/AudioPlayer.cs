using System.Buffers;
using Android.Media;
using BydShare.Core;
using BydShare.Protocol;

namespace BydShare.Receiver.Mirror;

/// <summary>
/// Plays the PCM16 48 kHz stereo audio stream with a low-latency AudioTrack fed from a small
/// <see cref="JitterBuffer"/> (about 50 ms target, bounded at 150 ms).
/// </summary>
internal sealed class AudioPlayer : IDisposable
{
    private readonly AudioTrack _track;
    private readonly JitterBuffer _buffer = new(
        ProtocolConstants.AudioBytesPerMs, targetMs: 50, maxMs: 150,
        discard: static b => ArrayPool<byte>.Shared.Return(b));
    private readonly SemaphoreSlim _signal = new(0);
    private readonly Thread _thread;
    private volatile bool _stopping;

    public AudioPlayer()
    {
        var attributes = new AudioAttributes.Builder()
            .SetUsage(AudioUsageKind.Media)!
            .SetContentType(AudioContentType.Music)!
            .Build()!;
        var format = new AudioFormat.Builder()
            .SetEncoding(Encoding.Pcm16bit)!
            .SetSampleRate(ProtocolConstants.AudioSampleRate)!
            .SetChannelMask(ChannelOut.Stereo)!
            .Build()!;
        int minBuffer = AudioTrack.GetMinBufferSize(ProtocolConstants.AudioSampleRate, ChannelOut.Stereo, Encoding.Pcm16bit);

        var builder = new AudioTrack.Builder()
            .SetAudioAttributes(attributes)!
            .SetAudioFormat(format)!
            .SetBufferSizeInBytes(Math.Max(minBuffer, ProtocolConstants.AudioChunkBytes * 4))!
            .SetTransferMode(AudioTrackMode.Stream)!;
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
            builder.SetPerformanceMode(AudioTrackPerformanceMode.LowLatency);

        _track = builder.Build();
        _track.Play();
        _thread = new Thread(PlayLoop) { IsBackground = true, Name = "BydShare.AudioPlay" };
        _thread.Start();
    }

    public int BufferedMs => _buffer.BufferedMs;

    /// <summary>Copies the payload into a pooled chunk and queues it.</summary>
    public void Push(ReadOnlySpan<byte> pcm)
    {
        if (_stopping || pcm.IsEmpty) return;
        var chunk = ArrayPool<byte>.Shared.Rent(pcm.Length);
        pcm.CopyTo(chunk);
        _buffer.Push(chunk, pcm.Length);
        _signal.Release();
    }

    private void PlayLoop()
    {
        try
        {
            while (!_stopping)
            {
                if (_buffer.TryPop(out var data, out var length))
                {
                    _track.Write(data, 0, length);
                    ArrayPool<byte>.Shared.Return(data);
                }
                else
                {
                    _signal.Wait(10);
                }
            }
        }
        catch (Exception ex)
        {
            if (!_stopping) BydLog.E("Audio playback loop failed", ex);
        }
    }

    public void Dispose()
    {
        _stopping = true;
        _signal.Release();
        _thread.Join(1000);
        try { _track.Stop(); } catch (Exception ex) { BydLog.W($"AudioTrack stop failed: {ex.Message}"); }
        _track.Release();
        _track.Dispose();
        _buffer.Clear();
    }
}
