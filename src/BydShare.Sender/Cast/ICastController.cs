namespace BydShare.Sender.Cast;

/// <summary>UI-facing seam over the Android cast machinery.</summary>
public interface ICastController
{
    CastState State { get; }
    string StatusMessage { get; }
    event Action? StateChanged;

    /// <summary>Asks for the needed permissions and screen-capture consent, then starts casting.</summary>
    void Start();

    /// <summary>Stops casting and the listener.</summary>
    void Stop();

    /// <summary>IPv4 addresses of this phone, e.g. "ap0: 192.168.43.1".</summary>
    IReadOnlyList<string> GetLocalAddresses();

    /// <summary>False when the OS blocks our notifications (the "tap to start casting" prompt would be invisible).</summary>
    bool NotificationsEnabled { get; }
    void OpenNotificationSettings();

    bool IsAccessibilityEnabled { get; }
    void OpenAccessibilitySettings();

    /// <summary>Opens this app's system "App info" page (where "Allow restricted settings" lives for sideloaded apps).</summary>
    void OpenAppInfo();

    /// <summary>The RECORD_AUDIO permission (needed to capture playback audio) is granted.</summary>
    bool AudioPermissionGranted { get; }
    void RequestAudioPermission();

    bool AudioEnabled { get; set; }
    bool ListenOnLaunch { get; set; }

    BydShare.Core.QualityPreset Quality { get; set; }
    bool ForceLandscape { get; set; }
    bool KeepAwake { get; set; }
    int AutoStopMinutes { get; set; }

    /// <summary>"Display over other apps": needed for force-landscape, keep-screen-on and launching apps.</summary>
    bool CanDrawOverlays { get; }
    void OpenOverlaySettings();
}
