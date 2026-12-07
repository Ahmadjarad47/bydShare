namespace BydShare.Protocol;

/// <summary>Pure helpers to pick the encode resolution.</summary>
public static class VideoSizing
{
    public const int DefaultAlign = 16;

    /// <summary>
    /// Scales (srcW x srcH) down to fit inside (maxW x maxH), keeping aspect and never upscaling,
    /// rounds both sides down to a multiple of <paramref name="align"/>, then shrinks further
    /// until <paramref name="isSizeSupported"/> accepts the result.
    /// </summary>
    public static (int Width, int Height) Compute(
        int srcW, int srcH, int maxW, int maxH,
        Func<int, int, bool>? isSizeSupported = null, int align = DefaultAlign)
    {
        if (srcW <= 0 || srcH <= 0) throw new ArgumentOutOfRangeException(nameof(srcW), "Source size must be positive");

        double scale = 1.0;
        if (maxW > 0 && maxH > 0)
            scale = Math.Min(1.0, Math.Min((double)maxW / srcW, (double)maxH / srcH));

        for (int i = 0; i < 32; i++)
        {
            var (w, h) = Align(srcW * scale, srcH * scale, align);
            if (isSizeSupported == null || isSizeSupported(w, h)) return (w, h);
            scale *= 0.9;
        }
        throw new InvalidOperationException("No supported encode size found");
    }

    private static (int, int) Align(double w, double h, int a) =>
        (Math.Max(a, (int)(w / a) * a), Math.Max(a, (int)(h / a) * a));

    /// <summary>Picks hevc when the receiver can decode it and the sender can encode it; otherwise avc.</summary>
    public static string ChooseCodec(IEnumerable<string> receiverCodecs, Func<string, bool> senderCanEncode)
    {
        var list = receiverCodecs.ToList();
        if (list.Contains(Codecs.Hevc) && senderCanEncode(Codecs.Hevc)) return Codecs.Hevc;
        return Codecs.Avc;
    }
}
