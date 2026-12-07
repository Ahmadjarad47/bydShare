using BydShare.Protocol;

namespace BydShare.Core;

public sealed record GestureOptions(
    float TouchSlopPx = 16,
    int LongPressMs = 500,
    int MinSegmentMs = 10,
    int MaxSegmentMs = 300,
    int MinTapMs = 40,
    int MaxFlingMs = 1000);

/// <summary>One stroke piece for dispatchGesture; coordinates in screen pixels.</summary>
public readonly record struct StrokeSegment(
    int PointerId, float FromX, float FromY, float ToX, float ToY,
    int DurationMs, bool WillContinue, bool ContinuesPrevious);

/// <summary>Strokes dispatched together (simultaneous pointers).</summary>
public sealed record GestureCommand(IReadOnlyList<StrokeSegment> Segments);

/// <summary>
/// Turns a stream of touch events into stroke segments suitable for AccessibilityService.dispatchGesture.
/// Quick press/release becomes a single tap stroke. A move past the slop (or a long hold) starts a continued
/// stroke that is extended by one segment per <see cref="Next"/> call until the pointer is released.
/// When one pointer is dragging, all other pressed pointers join (pinch support).
/// Pure and time-injected so it can be unit-tested.
/// </summary>
public sealed class GestureBuilder
{
    private sealed class Pointer(int id, float x, float y, long downMs)
    {
        public int Id = id;
        public float DownX = x, DownY = y, CurX = x, CurY = y, LastX = x, LastY = y;
        public long DownMs = downMs, ReleasedMs, SegmentAtMs = downMs;
        public bool Started, Released;
    }

    private readonly GestureOptions _o;
    private readonly Dictionary<int, Pointer> _pointers = [];
    private int _width = 1, _height = 1;

    public GestureBuilder(GestureOptions? options = null) => _o = options ?? new GestureOptions();

    public bool HasPointers => _pointers.Count > 0;

    public void SetScreen(int width, int height)
    {
        _width = Math.Max(1, width);
        _height = Math.Max(1, height);
    }

    public void Reset() => _pointers.Clear();

    public void OnTouch(TouchPayload t, long nowMs)
    {
        float px = t.X * _width, py = t.Y * _height;
        switch (t.Action)
        {
            case TouchAction.Down:
                _pointers[t.PointerId] = new Pointer(t.PointerId, px, py, nowMs);
                break;
            case TouchAction.Move:
                if (_pointers.TryGetValue(t.PointerId, out var m) && !m.Released) { m.CurX = px; m.CurY = py; }
                break;
            case TouchAction.Up:
                if (_pointers.TryGetValue(t.PointerId, out var u))
                {
                    u.CurX = px; u.CurY = py;
                    u.Released = true;
                    u.ReleasedMs = nowMs;
                }
                break;
            case TouchAction.Cancel:
                foreach (var p in _pointers.Values.ToList())
                {
                    if (!p.Started) { _pointers.Remove(p.Id); continue; }
                    p.Released = true;
                    p.ReleasedMs = nowMs;
                }
                break;
        }
    }

    /// <summary>The next gesture to dispatch, or null when there is nothing to do yet.</summary>
    public GestureCommand? Next(long nowMs)
    {
        if (_pointers.Count == 0) return null;

        bool anyDragging = _pointers.Values.Any(p => p.Started || (!p.Released && ShouldStart(p, nowMs)));
        var segments = new List<StrokeSegment>();

        foreach (var p in _pointers.Values.OrderBy(p => p.Id).ToList())
        {
            if (p.Started)
            {
                int duration = Clamp(nowMs - p.SegmentAtMs, _o.MinSegmentMs, _o.MaxSegmentMs);
                segments.Add(new StrokeSegment(p.Id, p.LastX, p.LastY, p.CurX, p.CurY, duration,
                    WillContinue: !p.Released, ContinuesPrevious: true));
                p.LastX = p.CurX; p.LastY = p.CurY; p.SegmentAtMs = nowMs;
                if (p.Released) _pointers.Remove(p.Id);
            }
            else if (p.Released)
            {
                bool moved = Distance(p) > _o.TouchSlopPx;
                int duration = Clamp(p.ReleasedMs - p.DownMs, _o.MinTapMs, _o.MaxFlingMs);
                segments.Add(new StrokeSegment(p.Id, p.DownX, p.DownY, moved ? p.CurX : p.DownX, moved ? p.CurY : p.DownY,
                    duration, WillContinue: false, ContinuesPrevious: false));
                _pointers.Remove(p.Id);
            }
            else if (anyDragging)
            {
                int duration = Clamp(nowMs - p.DownMs, _o.MinSegmentMs, _o.MaxSegmentMs);
                segments.Add(new StrokeSegment(p.Id, p.DownX, p.DownY, p.CurX, p.CurY, duration,
                    WillContinue: true, ContinuesPrevious: false));
                p.Started = true;
                p.LastX = p.CurX; p.LastY = p.CurY; p.SegmentAtMs = nowMs;
            }
        }
        return segments.Count == 0 ? null : new GestureCommand(segments);
    }

    private bool ShouldStart(Pointer p, long nowMs) =>
        Distance(p) > _o.TouchSlopPx || nowMs - p.DownMs >= _o.LongPressMs;

    private static float Distance(Pointer p)
    {
        float dx = p.CurX - p.DownX, dy = p.CurY - p.DownY;
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    private static int Clamp(long value, int min, int max) => (int)Math.Clamp(value, min, max);
}
