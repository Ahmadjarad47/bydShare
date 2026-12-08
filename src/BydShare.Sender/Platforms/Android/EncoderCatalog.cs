using Android.Media;

namespace BydShare.Sender.Cast;

internal static class EncoderCatalog
{
    /// <summary>Best video encoder for the mime type (hardware preferred), or null.</summary>
    public static MediaCodecInfo? Find(string mime)
    {
        MediaCodecInfo? software = null;
        foreach (var info in new MediaCodecList(MediaCodecListKind.RegularCodecs).GetCodecInfos() ?? [])
        {
            if (!info.IsEncoder || !info.GetSupportedTypes().Contains(mime, StringComparer.OrdinalIgnoreCase)) continue;
            if (info.IsHardwareAccelerated && !info.IsSoftwareOnly) return info;
            software ??= info;
        }
        return software;
    }

    public static bool CanEncode(string mime) => Find(mime) != null;

    public static bool IsSizeSupported(MediaCodecInfo info, string mime, int width, int height)
    {
        var video = info.GetCapabilitiesForType(mime)?.VideoCapabilities;
        return video == null || video.IsSizeSupported(width, height);
    }

    /// <summary>60 fps when the encoder can sustain it at this size, otherwise 30.</summary>
    public static int PickFrameRate(MediaCodecInfo info, string mime, int width, int height)
    {
        var video = info.GetCapabilitiesForType(mime)?.VideoCapabilities;
        return video == null || video.AreSizeAndRateSupported(width, height, 60) ? 60 : 30;
    }

    /// <summary>The encoder's supported bitrate range in bits per second, or null if unknown.</summary>
    public static (int Min, int Max)? BitrateRange(MediaCodecInfo info, string mime)
    {
        try
        {
            var range = info.GetCapabilitiesForType(mime)?.VideoCapabilities?.BitrateRange;
            if (range?.Lower == null || range.Upper == null) return null;
            int lo = Android.Runtime.Extensions.JavaCast<Java.Lang.Integer>(range.Lower)!.IntValue();
            int hi = Android.Runtime.Extensions.JavaCast<Java.Lang.Integer>(range.Upper)!.IntValue();
            return (lo, hi);
        }
        catch (Exception ex)
        {
            BydLog.W($"Bitrate range unavailable: {ex.Message}");
            return null;
        }
    }

    public static bool SupportsBitrateMode(MediaCodecInfo info, string mime, int mode)
    {
        try { return info.GetCapabilitiesForType(mime)?.EncoderCapabilities?.IsBitrateModeSupported((BitrateMode)mode) == true; }
        catch (Exception) { return false; }
    }

    public static bool SupportsProfile(MediaCodecInfo info, string mime, int profile)
    {
        var levels = info.GetCapabilitiesForType(mime)?.ProfileLevels;
        return levels != null && levels.Any(l => (int)l.Profile == profile);
    }
}
