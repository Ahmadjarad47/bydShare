using BydShare.Core;

namespace BydShare.Core.Tests;

public class LetterboxTests
{
    [Fact]
    public void Fit_WideContainer_PillarBoxes()
    {
        var r = Letterbox.Fit(1920, 1080, 480, 1080);
        Assert.Equal(480, r.Width, 3);
        Assert.Equal(1080, r.Height, 3);
        Assert.Equal(720, r.X, 3);
        Assert.Equal(0, r.Y, 3);
    }

    [Fact]
    public void Fit_TallContainer_LetterBoxes()
    {
        var r = Letterbox.Fit(1000, 1000, 1920, 1080);
        Assert.Equal(1000, r.Width, 3);
        Assert.Equal(562.5, r.Height, 3);
        Assert.Equal(218.75, r.Y, 3);
    }

    [Fact]
    public void Fit_InvalidVideo_ReturnsContainer()
    {
        var r = Letterbox.Fit(800, 600, 0, 0);
        Assert.Equal(new FitRect(0, 0, 800, 600), r);
    }
}

public class TouchMapperTests
{
    [Fact]
    public void Center_MapsToHalf()
    {
        Assert.True(TouchMapper.TryMap(960, 540, 1920, 1080, 480, 1080, out var x, out var y));
        Assert.Equal(0.5f, x, 3);
        Assert.Equal(0.5f, y, 3);
    }

    [Fact]
    public void VideoCorners_MapToUnitSquare()
    {
        // Video occupies x in [720, 1200].
        Assert.True(TouchMapper.TryMap(720, 0, 1920, 1080, 480, 1080, out var x0, out var y0));
        Assert.Equal((0f, 0f), (x0, y0));
        Assert.True(TouchMapper.TryMap(1200, 1080, 1920, 1080, 480, 1080, out var x1, out var y1));
        Assert.Equal((1f, 1f), (x1, y1));
    }

    [Fact]
    public void OutsideVideo_ReturnsFalse_AndClamps()
    {
        Assert.False(TouchMapper.TryMap(100, 540, 1920, 1080, 480, 1080, out var x, out var y));
        Assert.Equal(0f, x);
        Assert.Equal(0.5f, y, 3);
    }

    [Fact]
    public void FullFit_IsIdentity()
    {
        Assert.True(TouchMapper.TryMap(300, 150, 600, 300, 1280, 640, out var x, out var y));
        Assert.Equal(0.5f, x, 3);
        Assert.Equal(0.5f, y, 3);
    }
}

public class MoveThrottleTests
{
    [Fact]
    public void FirstAlwaysAllowed_ThenRateLimited()
    {
        var t = new MoveThrottle(8333);
        Assert.True(t.Allow(0));
        Assert.False(t.Allow(4000));
        Assert.True(t.Allow(8500));
        Assert.False(t.Allow(9000));
    }

    [Fact]
    public void Reset_AllowsImmediately()
    {
        var t = new MoveThrottle(10_000);
        t.Allow(100);
        t.Reset();
        Assert.True(t.Allow(101));
    }
}
