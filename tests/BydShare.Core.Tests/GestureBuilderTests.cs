using BydShare.Core;
using BydShare.Protocol;

namespace BydShare.Core.Tests;

public class GestureBuilderTests
{
    private static GestureBuilder Create()
    {
        var b = new GestureBuilder();
        b.SetScreen(1000, 2000);
        return b;
    }

    private static TouchPayload T(TouchAction a, int id, float x, float y) => new(a, id, x, y);

    [Fact]
    public void QuickPressRelease_IsSingleTap()
    {
        var b = Create();
        b.OnTouch(T(TouchAction.Down, 0, 0.5f, 0.5f), 0);
        Assert.Null(b.Next(10)); // still pressed, nothing to do yet
        b.OnTouch(T(TouchAction.Up, 0, 0.5f, 0.5f), 80);

        var cmd = b.Next(81)!;
        var s = Assert.Single(cmd.Segments);
        Assert.Equal((500f, 1000f, 500f, 1000f), (s.FromX, s.FromY, s.ToX, s.ToY));
        Assert.Equal(80, s.DurationMs);
        Assert.False(s.WillContinue);
        Assert.False(s.ContinuesPrevious);
        Assert.False(b.HasPointers);
    }

    [Fact]
    public void VeryShortTap_UsesMinimumDuration()
    {
        var b = Create();
        b.OnTouch(T(TouchAction.Down, 0, 0.1f, 0.1f), 0);
        b.OnTouch(T(TouchAction.Up, 0, 0.1f, 0.1f), 5);
        Assert.Equal(40, b.Next(6)!.Segments[0].DurationMs);
    }

    [Fact]
    public void Drag_StartsContinuedStroke_ThenExtends_ThenEnds()
    {
        var b = Create();
        b.OnTouch(T(TouchAction.Down, 0, 0.5f, 0.5f), 0);
        b.OnTouch(T(TouchAction.Move, 0, 0.5f, 0.6f), 20);

        var first = b.Next(30)!.Segments[0];
        Assert.True(first.WillContinue);
        Assert.False(first.ContinuesPrevious);
        Assert.Equal((500f, 1000f, 500f, 1200f), (first.FromX, first.FromY, first.ToX, first.ToY));

        b.OnTouch(T(TouchAction.Move, 0, 0.5f, 0.7f), 50);
        var second = b.Next(60)!.Segments[0];
        Assert.True(second.WillContinue);
        Assert.True(second.ContinuesPrevious);
        Assert.Equal((500f, 1200f, 500f, 1400f), (second.FromX, second.FromY, second.ToX, second.ToY));
        Assert.Equal(30, second.DurationMs);

        b.OnTouch(T(TouchAction.Up, 0, 0.5f, 0.8f), 70);
        var last = b.Next(80)!.Segments[0];
        Assert.False(last.WillContinue);
        Assert.True(last.ContinuesPrevious);
        Assert.Equal(1600f, last.ToY);
        Assert.False(b.HasPointers);
    }

    [Fact]
    public void MoveWithinSlop_DoesNotStartDrag()
    {
        var b = Create();
        b.OnTouch(T(TouchAction.Down, 0, 0.5f, 0.5f), 0);
        b.OnTouch(T(TouchAction.Move, 0, 0.5f, 0.5005f), 10); // 1 px
        Assert.Null(b.Next(20));
    }

    [Fact]
    public void LongHold_StartsContinuedStroke()
    {
        var b = Create();
        b.OnTouch(T(TouchAction.Down, 0, 0.3f, 0.3f), 0);
        Assert.Null(b.Next(499));
        var s = b.Next(500)!.Segments[0];
        Assert.True(s.WillContinue);
        Assert.Equal(300, s.DurationMs); // capped
        Assert.Equal((s.FromX, s.FromY), (s.ToX, s.ToY));
    }

    [Fact]
    public void ReleasedWithoutDispatchAfterBigMove_IsFlingStroke()
    {
        var b = Create();
        b.OnTouch(T(TouchAction.Down, 0, 0.2f, 0.5f), 0);
        b.OnTouch(T(TouchAction.Up, 0, 0.8f, 0.5f), 120);
        var s = b.Next(121)!.Segments[0];
        Assert.False(s.WillContinue);
        Assert.Equal(200f, s.FromX);
        Assert.Equal(800f, s.ToX);
        Assert.Equal(120, s.DurationMs);
    }

    [Fact]
    public void Pinch_BothPointersAreSimultaneousStrokes()
    {
        var b = Create();
        b.OnTouch(T(TouchAction.Down, 0, 0.4f, 0.5f), 0);
        b.OnTouch(T(TouchAction.Down, 1, 0.6f, 0.5f), 5);
        b.OnTouch(T(TouchAction.Move, 0, 0.3f, 0.5f), 30);
        b.OnTouch(T(TouchAction.Move, 1, 0.7f, 0.5f), 30);

        var cmd = b.Next(40)!;
        Assert.Equal(2, cmd.Segments.Count);
        Assert.All(cmd.Segments, s => Assert.True(s.WillContinue));
        Assert.Equal([0, 1], cmd.Segments.Select(s => s.PointerId));

        b.OnTouch(T(TouchAction.Up, 1, 0.7f, 0.5f), 60);
        var next = b.Next(70)!;
        var ended = next.Segments.Single(s => s.PointerId == 1);
        var continuing = next.Segments.Single(s => s.PointerId == 0);
        Assert.False(ended.WillContinue);
        Assert.True(continuing.WillContinue);
        Assert.True(b.HasPointers);
    }

    [Fact]
    public void SecondFingerJoinsRunningDrag()
    {
        var b = Create();
        b.OnTouch(T(TouchAction.Down, 0, 0.4f, 0.5f), 0);
        b.OnTouch(T(TouchAction.Move, 0, 0.4f, 0.6f), 10);
        b.Next(20);
        b.OnTouch(T(TouchAction.Down, 1, 0.6f, 0.5f), 25);

        var cmd = b.Next(30)!;
        var joined = cmd.Segments.Single(s => s.PointerId == 1);
        Assert.False(joined.ContinuesPrevious);
        Assert.True(joined.WillContinue);
    }

    [Fact]
    public void Cancel_EndsStartedStrokes_AndDropsPressedOnes()
    {
        var b = Create();
        b.OnTouch(T(TouchAction.Down, 0, 0.5f, 0.5f), 0);
        b.OnTouch(T(TouchAction.Move, 0, 0.5f, 0.6f), 10);
        b.Next(20);
        b.OnTouch(T(TouchAction.Down, 1, 0.1f, 0.1f), 25);
        b.OnTouch(T(TouchAction.Cancel, 0, 0, 0), 30);

        var cmd = b.Next(31)!;
        var s = Assert.Single(cmd.Segments);
        Assert.Equal(0, s.PointerId);
        Assert.False(s.WillContinue);
        Assert.False(b.HasPointers);
    }

    [Fact]
    public void NoPointers_NextIsNull() => Assert.Null(Create().Next(0));
}
