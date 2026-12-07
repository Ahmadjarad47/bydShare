namespace BydShare.Receiver.Controls;

public static class AspectFit
{
    /// <summary>Largest size with the video's aspect that fits inside the available area ("Fit" / letterbox).</summary>
    public static (double Width, double Height) Compute(double availW, double availH, int videoW, int videoH)
    {
        if (availW <= 0 || availH <= 0 || videoW <= 0 || videoH <= 0) return (availW, availH);
        double scale = Math.Min(availW / videoW, availH / videoH);
        return (videoW * scale, videoH * scale);
    }
}
