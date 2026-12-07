namespace BydShare.Sender.Cast;

/// <summary>UI-facing seam over the Android cast machinery.</summary>
public interface ICastController
{
    CastState State { get; }
    string StatusMessage { get; }
    event Action? StateChanged;

    /// <summary>Asks for screen-capture consent and starts the cast service.</summary>
    void Start();
    void Stop();

    /// <summary>IPv4 addresses of this phone, e.g. "ap0: 192.168.43.1".</summary>
    IReadOnlyList<string> GetLocalAddresses();
}
