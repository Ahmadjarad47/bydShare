using BydShare.Protocol;

namespace BydShare.Sender.Cast;

/// <summary>
/// Seam for remote input, implemented by an AccessibilityService (dispatchGesture, performGlobalAction,
/// ACTION_SET_TEXT). Called from the session read loop.
/// </summary>
public interface IInputInjector
{
    void OnTouch(TouchPayload touch);
    void OnKey(KeyPayload key);
    void OnText(TextPayload text);
}

public sealed class NullInputInjector : IInputInjector
{
    public void OnTouch(TouchPayload touch) { }
    public void OnKey(KeyPayload key) { }
    public void OnText(TextPayload text) { }
}

/// <summary>Non-input remote commands: launching apps, volume, discovering installed apps.</summary>
public interface IRemoteControl
{
    /// <summary>The subset of <paramref name="candidates"/> that can be launched on this phone.</summary>
    IReadOnlyList<string> InstalledPackages(IEnumerable<string> candidates);

    void LaunchApp(string package);

    void AdjustVolume(bool up);
}
