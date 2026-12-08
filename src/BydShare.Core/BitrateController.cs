namespace BydShare.Core;

public enum QualityPreset { Auto, High, Balanced, Saver }

/// <summary>One-second view of the send path health.</summary>
public readonly record struct LinkSample(int PendingFrames, int DroppedSinceLast, double MaxSendMs);

/// <summary>
/// AIMD bitrate controller: cuts the bitrate by 25% as soon as the link is congested (queue growth, drops or a
/// slow send) and raises it by 0.5 Mbps after a run of healthy samples. Bounded by the quality preset, the
/// absolute 2-20 Mbps range and the encoder's supported range. Call <see cref="Update"/> about once a second.
/// </summary>
public sealed class BitrateController
{
    public const int AbsoluteMinBps = 2_000_000;
    public const int AbsoluteMaxBps = 20_000_000;
    private const int HealthySamplesToIncrease = 5;
    private const int IncreaseStepBps = 500_000;
    private const double DecreaseFactor = 0.75;

    private readonly int _presetFloor;
    private readonly int _presetCeiling;
    private int _encoderMin = AbsoluteMinBps;
    private int _encoderMax = AbsoluteMaxBps;
    private int _healthy;

    /// <param name="pixels">Encode width x height; 0 = unknown (uses the 1080p-class defaults).</param>
    public BitrateController(QualityPreset preset, int? ceilingBps = null, int pixels = 0)
    {
        (int start, int ceiling, int floor) = preset switch
        {
            QualityPreset.High => (18_000_000, 20_000_000, 8_000_000),
            QualityPreset.Balanced => (10_000_000, 12_000_000, 4_000_000),
            QualityPreset.Saver => (4_000_000, 6_000_000, 2_000_000),
            _ => (12_000_000, 20_000_000, 2_000_000),
        };
        _presetFloor = Math.Min(floor, ceilingBps ?? floor);
        _presetCeiling = ceilingBps is { } cap ? Math.Min(ceiling, Math.Max(cap, AbsoluteMinBps)) : ceiling;
        CurrentBps = Clamp(pixels > 0 ? StartFor(preset, pixels) : start);
    }

    /// <summary>Initial bitrate for the picture size: about 8 Mbps at 720p-class, 12 at 1080p, 16 above (Auto).</summary>
    public static int StartFor(QualityPreset preset, int pixels)
    {
        bool hd = pixels <= 950_000;      // up to ~720p
        bool fullHd = pixels <= 2_300_000; // up to ~1080p
        return preset switch
        {
            QualityPreset.High => hd ? 12_000_000 : fullHd ? 18_000_000 : 20_000_000,
            QualityPreset.Balanced => hd ? 6_000_000 : fullHd ? 10_000_000 : 12_000_000,
            QualityPreset.Saver => hd ? 3_000_000 : 4_000_000,
            _ => hd ? 8_000_000 : fullHd ? 12_000_000 : 16_000_000,
        };
    }

    public int CurrentBps { get; private set; }

    /// <summary>Limits the result to what the hardware encoder accepts.</summary>
    public void SetEncoderRange(int minBps, int maxBps)
    {
        if (maxBps < minBps) return;
        _encoderMin = minBps;
        _encoderMax = maxBps;
        CurrentBps = Clamp(CurrentBps);
    }

    /// <returns>The new bitrate if it changed, otherwise null.</returns>
    public int? Update(LinkSample s)
    {
        bool congested = s.PendingFrames > 2 || s.DroppedSinceLast > 0 || s.MaxSendMs > 60;
        bool healthy = !congested && s.PendingFrames == 0 && s.MaxSendMs < 25;

        int next = CurrentBps;
        if (congested)
        {
            _healthy = 0;
            next = (int)(CurrentBps * DecreaseFactor);
        }
        else if (healthy)
        {
            if (++_healthy >= HealthySamplesToIncrease)
            {
                _healthy = 0;
                next = CurrentBps + IncreaseStepBps;
            }
        }
        else
        {
            _healthy = 0;
        }

        next = Clamp(next);
        if (next == CurrentBps) return null;
        CurrentBps = next;
        return next;
    }

    private int Clamp(int bps)
    {
        int floor = Math.Max(Math.Max(_presetFloor, AbsoluteMinBps), _encoderMin);
        int ceiling = Math.Min(Math.Min(_presetCeiling, AbsoluteMaxBps), _encoderMax);
        if (ceiling < floor) ceiling = floor;
        return Math.Clamp(bps, floor, ceiling);
    }
}
