namespace BydShare.Core;

public readonly record struct FitRect(double X, double Y, double Width, double Height);

public static class Letterbox
{
    /// <summary>Largest rect with the video's aspect that fits (centered) in the container.</summary>
    public static FitRect Fit(double containerW, double containerH, int videoW, int videoH)
    {
        if (containerW <= 0 || containerH <= 0 || videoW <= 0 || videoH <= 0)
            return new FitRect(0, 0, Math.Max(containerW, 0), Math.Max(containerH, 0));
        double scale = Math.Min(containerW / videoW, containerH / videoH);
        double w = videoW * scale, h = videoH * scale;
        return new FitRect((containerW - w) / 2, (containerH - h) / 2, w, h);
    }
}

public static class TouchMapper
{
    /// <summary>
    /// Maps a point in container pixels to 0..1 coordinates over the letterboxed video area.
    /// Returns false when the point lies outside the video (outputs are then clamped to the edge).
    /// </summary>
    public static bool TryMap(double px, double py, double containerW, double containerH,
        int videoW, int videoH, out float x, out float y)
    {
        var r = Letterbox.Fit(containerW, containerH, videoW, videoH);
        if (r.Width <= 0 || r.Height <= 0) { x = y = 0; return false; }

        double nx = (px - r.X) / r.Width, ny = (py - r.Y) / r.Height;
        bool inside = nx >= 0 && nx <= 1 && ny >= 0 && ny <= 1;
        x = (float)Math.Clamp(nx, 0, 1);
        y = (float)Math.Clamp(ny, 0, 1);
        return inside;
    }
}

/// <summary>Drops touch-move events that arrive faster than the minimum interval.</summary>
public sealed class MoveThrottle(long minIntervalUs)
{
    private long _lastUs = long.MinValue;

    public bool Allow(long nowUs)
    {
        if (_lastUs != long.MinValue && nowUs - _lastUs < minIntervalUs) return false;
        _lastUs = nowUs;
        return true;
    }

    public void Reset() => _lastUs = long.MinValue;
}
