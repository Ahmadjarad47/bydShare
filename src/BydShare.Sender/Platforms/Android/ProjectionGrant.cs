using Android.Content;

namespace BydShare.Sender.Cast;

/// <summary>Hands the MediaProjection consent result from the activity to the service (in-process).</summary>
internal static class ProjectionGrant
{
    private static (int ResultCode, Intent Data)? _grant;

    public static void Set(int resultCode, Intent data) => _grant = (resultCode, data);

    /// <summary>The consent token is single-use: it is cleared on read.</summary>
    public static (int ResultCode, Intent Data)? Take()
    {
        var g = _grant;
        _grant = null;
        return g;
    }
}
