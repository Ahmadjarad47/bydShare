using BydShare.Protocol;

namespace BydShare.Sender.Cast;

/// <summary>
/// Seam for remote input (phase 4: implemented by an AccessibilityService using dispatchGesture
/// and performGlobalAction). Called from the session read loop.
/// </summary>
public interface IInputInjector
{
    void OnTouch(TouchPayload touch);
    void OnKey(KeyPayload key);
}

public sealed class NullInputInjector : IInputInjector
{
    public void OnTouch(TouchPayload touch) { }
    public void OnKey(KeyPayload key) { }
}
