using Android.Util;

namespace BydShare.Receiver.Mirror;

internal static class BydLog
{
    private const string Tag = "BydShare";

    public static void D(string message) => Log.Debug(Tag, message);
    public static void W(string message) => Log.Warn(Tag, message);
    public static void E(string message, Exception? ex = null) =>
        Log.Error(Tag, ex == null ? message : $"{message}: {ex}");
}
