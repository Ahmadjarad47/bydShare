namespace BydShare.Core;

public enum AdmitReason
{
    /// <summary>Nobody owned the session.</summary>
    Idle,

    /// <summary>The owner went silent for longer than the stale limit (e.g. a car switched off without a FIN).</summary>
    Stale,

    /// <summary>The newcomer explicitly asked to take over ("اعرض هنا").</summary>
    Takeover,

    /// <summary>A live owner exists and no takeover was requested: the newcomer is refused.</summary>
    Busy,
}

/// <summary>The arbiter's verdict. <see cref="SessionId"/> identifies the new owner when admitted, otherwise 0.</summary>
public readonly record struct Admission(bool Admitted, long SessionId, AdmitReason Reason);

/// <summary>
/// Decides who owns the single streaming session. The old "newest wins" rule made two receivers (two browser
/// windows, a browser plus the app) kick each other forever. Now a newcomer replaces the owner only when there is
/// no owner, the owner is stale (silent for more than <c>staleAfter</c>; receivers ping every 2 s), or the
/// newcomer asked to take over. Otherwise it is refused with Busy. Pure and thread-safe; time is passed in.
/// </summary>
public sealed class SessionArbiter(TimeSpan staleAfter)
{
    /// <summary>Receivers ping every 2 s, so 4 s of silence is two missed pings.</summary>
    public static readonly TimeSpan DefaultStaleAfter = TimeSpan.FromSeconds(4);

    private readonly object _lock = new();
    private long _nextId;
    private long _activeId;
    private long _lastActivityMs;

    public SessionArbiter() : this(DefaultStaleAfter) { }

    /// <summary>The current owner's id, or 0 when there is none.</summary>
    public long ActiveId
    {
        get { lock (_lock) return _activeId; }
    }

    /// <summary>A newcomer completed its Hello. If admitted it becomes the owner immediately (so racing newcomers are ordered).</summary>
    public Admission Admit(bool takeover, long nowMs)
    {
        lock (_lock)
        {
            AdmitReason reason;
            if (_activeId == 0) reason = AdmitReason.Idle;
            else if (nowMs - _lastActivityMs > staleAfter.TotalMilliseconds) reason = AdmitReason.Stale;
            else if (takeover) reason = AdmitReason.Takeover;
            else return new Admission(false, 0, AdmitReason.Busy);

            _activeId = ++_nextId;
            _lastActivityMs = nowMs;
            return new Admission(true, _activeId, reason);
        }
    }

    /// <summary>The owner sent something (any packet counts as liveness). Ignored for a replaced session.</summary>
    public void Touch(long sessionId, long nowMs)
    {
        lock (_lock)
        {
            if (sessionId == _activeId && sessionId != 0) _lastActivityMs = nowMs;
        }
    }

    /// <summary>The session ended. Ignored if it was already replaced (a late release must not evict the successor).</summary>
    public void Release(long sessionId)
    {
        lock (_lock)
        {
            if (sessionId == _activeId) _activeId = 0;
        }
    }
}
