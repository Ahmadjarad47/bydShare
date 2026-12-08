using BydShare.Core;

namespace BydShare.Receiver.Mirror;

public static class ReceiverSettings
{
    private const string LastHostKey = "host";
    private const string AudioKey = "audio";
    private const string DisplayModeKey = "display_mode";
    private const string ResolutionKey = "resolution";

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

    /// <summary>The sharpness the phone is asked for (Auto / 720p / 1080p / native).</summary>
    public static ResolutionMode Resolution
    {
        get => ResolutionPolicy.FromStored(Preferences.Default.Get(ResolutionKey, (int)ResolutionMode.Auto));
        set => Preferences.Default.Set(ResolutionKey, (int)value);
    }

    public static DisplayMode DisplayMode
    {
        get => (DisplayMode)Preferences.Default.Get(DisplayModeKey, (int)DisplayMode.Fit);
        set => Preferences.Default.Set(DisplayModeKey, (int)value);
    }
}
