using BydShare.Core;

namespace BydShare.Receiver.Mirror;

public static class ReceiverSettings
{
    private const string LastHostKey = "host";
    private const string AudioKey = "audio";
    private const string DisplayModeKey = "display_mode";

    public static Endpoint? LastEndpoint
    {
        get => Endpoint.Parse(Preferences.Default.Get(LastHostKey, ""));
        set { if (value is { } e) Preferences.Default.Set(LastHostKey, e.ToString()); }
    }

    public static bool AudioEnabled
    {
        get => Preferences.Default.Get(AudioKey, true);
        set => Preferences.Default.Set(AudioKey, value);
    }

    public static DisplayMode DisplayMode
    {
        get => (DisplayMode)Preferences.Default.Get(DisplayModeKey, (int)DisplayMode.Fit);
        set => Preferences.Default.Set(DisplayModeKey, (int)value);
    }
}
