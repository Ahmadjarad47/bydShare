namespace BydShare.Core;

public readonly record struct FitRect(double X, double Y, double Width, double Height);

/// <summary>How the video is placed inside the screen.</summary>
public enum DisplayMode
{
    /// <summary>Whole video visible, black bars where the aspect differs.</summary>
    Fit,
    /// <summary>Video covers the whole screen, edges are cropped.</summary>
    Fill,
    /// <summary>Video is stretched to the screen, ignoring aspect.</summary>
    Stretch,
}

public static class Letterbox
{
    /// <summary>Largest rect with the video's aspect that fits (centered) in the container.</summary>
    public static FitRect Fit(double containerW, double containerH, int videoW, int videoH) =>
        Place(DisplayMode.Fit, containerW, containerH, videoW, videoH);

    /// <summary>The rect the video occupies in container coordinates (may extend past the container for Fill).</summary>
    public static FitRect Place(DisplayMode mode, double containerW, double containerH, int videoW, int videoH)
    {
        var whole = new FitRect(0, 0, Math.Max(containerW, 0), Math.Max(containerH, 0));
        if (containerW <= 0 || containerH <= 0 || videoW <= 0 || videoH <= 0 || mode == DisplayMode.Stretch)
            return whole;

        double sx = containerW / videoW, sy = containerH / videoH;
        double scale = mode == DisplayMode.Fill ? Math.Max(sx, sy) : Math.Min(sx, sy);
        double w = videoW * scale, h = videoH * scale;
        return new FitRect((containerW - w) / 2, (containerH - h) / 2, w, h);
    }
}

public static class TouchMapper
{
    /// <summary>Maps with <see cref="DisplayMode.Fit"/>.</summary>
    public static bool TryMap(double px, double py, double containerW, double containerH,
        int videoW, int videoH, out float x, out float y) =>
        TryMap(px, py, containerW, containerH, videoW, videoH, DisplayMode.Fit, out x, out y);

    /// <summary>
    /// Maps a point in container pixels to 0..1 coordinates over the video, for any display mode.
    /// Returns false when the point is outside the visible video (outputs are then clamped to the edge).
    /// Note: the receiver's SurfaceView is already sized to the video rect, so its own touch coordinates are
    /// view-relative; this function is the container-relative equivalent.
    /// </summary>
    public static bool TryMap(double px, double py, double containerW, double containerH,
        int videoW, int videoH, DisplayMode mode, out float x, out float y)
    {
        var r = Letterbox.Place(mode, containerW, containerH, videoW, videoH);
        if (r.Width <= 0 || r.Height <= 0) { x = y = 0; return false; }

        double nx = (px - r.X) / r.Width, ny = (py - r.Y) / r.Height;
        bool inRect = nx >= 0 && nx <= 1 && ny >= 0 && ny <= 1;
        bool inContainer = px >= 0 && px <= containerW && py >= 0 && py <= containerH;
        x = (float)Math.Clamp(nx, 0, 1);
        y = (float)Math.Clamp(ny, 0, 1);
        return inRect && inContainer;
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
