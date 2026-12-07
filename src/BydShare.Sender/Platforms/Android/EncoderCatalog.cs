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

    public static bool SupportsProfile(MediaCodecInfo info, string mime, int profile)
    {
        var levels = info.GetCapabilitiesForType(mime)?.ProfileLevels;
        return levels != null && levels.Any(l => (int)l.Profile == profile);
    }
}
