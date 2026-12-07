namespace BydShare.Sender.Cast;

public enum CastState { Idle, WaitingForClient, Streaming }

/// <summary>Process-wide cast status published by the service and observed by the UI.</summary>
public static class CastStatus
{
    public static CastState State { get; private set; } = CastState.Idle;
    public static string Message { get; private set; } = "متوقف";

    public static event Action? Changed;

    public static void Set(CastState state, string message)
    {
        State = state;
        Message = message;
        Changed?.Invoke();
    }
}
