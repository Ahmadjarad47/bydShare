using Android.Media;
using BydShare.Protocol;

namespace BydShare.Receiver.Mirror;

internal static class DecoderCatalog
{
    /// <summary>Video mime types this device can decode (hevc only when hardware-accelerated).</summary>
    public static IReadOnlyList<string> SupportedMimes()
    {
        var result = new List<string>();
        foreach (var mime in new[] { Codecs.Avc, Codecs.Hevc })
            if (HasDecoder(mime, requireHardware: mime == Codecs.Hevc)) result.Add(mime);
        if (result.Count == 0) result.Add(Codecs.Avc); // assume avc: every Android device has it
        return result;
    }

    private static bool HasDecoder(string mime, bool requireHardware)
    {
        foreach (var info in new MediaCodecList(MediaCodecListKind.RegularCodecs).GetCodecInfos() ?? [])
        {
            if (info.IsEncoder || !info.GetSupportedTypes().Contains(mime, StringComparer.OrdinalIgnoreCase)) continue;
            if (!requireHardware) return true;
            if (!OperatingSystem.IsAndroidVersionAtLeast(29) || (info.IsHardwareAccelerated && !info.IsSoftwareOnly)) return true;
        }
        return false;
    }
}
