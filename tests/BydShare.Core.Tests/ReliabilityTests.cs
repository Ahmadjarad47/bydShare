using BydShare.Core;

namespace BydShare.Core.Tests;

public class AsyncGateTests
{
    [Fact]
    public async Task Wait_ReturnsImmediately_WhenValueExists()
    {
        var gate = new AsyncGate<string>();
        gate.Set("x");
        Assert.Equal("x", await gate.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None));
    }

    [Fact]
    public async Task Wait_CompletesWhenValueArrives()
    {
        var gate = new AsyncGate<string>();
        var wait = gate.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        Assert.False(wait.IsCompleted);
        gate.Set("later");
        Assert.Equal("later", await wait);
    }

    [Fact]
    public async Task Wait_TimesOut_WithNull()
    {
        var gate = new AsyncGate<string>();
        Assert.Null(await gate.WaitAsync(TimeSpan.FromMilliseconds(30), CancellationToken.None));
    }

    [Fact]
    public async Task Wait_HonoursCancellation_InsteadOfSpinning()
    {
        var gate = new AsyncGate<string>();
        using var cts = new CancellationTokenSource();
        var wait = gate.WaitAsync(TimeSpan.FromSeconds(30), cts.Token);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wait);
    }

    [Fact]
    public async Task Wait_WithAlreadyCancelledToken_Throws()
    {
        var gate = new AsyncGate<string>();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => gate.WaitAsync(TimeSpan.FromSeconds(1), cts.Token));
    }

    [Fact]
    public async Task Clear_MakesLaterWaitersBlockAgain()
    {
        var gate = new AsyncGate<string>();
        gate.Set("a");
        gate.Clear();
        Assert.Null(gate.Current);
        Assert.Null(await gate.WaitAsync(TimeSpan.FromMilliseconds(30), CancellationToken.None));
        gate.Set("b");
        Assert.Equal("b", await gate.WaitAsync(TimeSpan.FromSeconds(1), CancellationToken.None));
    }

    [Fact]
    public async Task ManyWaiters_AllWake()
    {
        var gate = new AsyncGate<string>();
        var waits = Enumerable.Range(0, 5).Select(_ => gate.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None)).ToArray();
        gate.Set("go");
        Assert.All(await Task.WhenAll(waits), v => Assert.Equal("go", v));
    }
}

public class StalenessTrackerTests
{
    [Fact]
    public void NotStarted_IsNeverStale() => Assert.False(new StalenessTracker(TimeSpan.FromSeconds(6)).IsStale(1_000_000));

    [Fact]
    public void BecomesStale_OnlyAfterTheLimit()
    {
        var t = new StalenessTracker(TimeSpan.FromSeconds(6));
        t.Touch(1000);
        Assert.False(t.IsStale(7000));
        Assert.True(t.IsStale(7001));
    }

    [Fact]
    public void Touch_ResetsTheClock()
    {
        var t = new StalenessTracker(TimeSpan.FromSeconds(6));
        t.Touch(0);
        t.Touch(5000);
        Assert.False(t.IsStale(10_000));
        Assert.True(t.IsStale(11_001));
    }

    [Fact]
    public void Stop_DisablesDetection()
    {
        var t = new StalenessTracker(TimeSpan.FromSeconds(1));
        t.Touch(0);
        t.Stop();
        Assert.False(t.IsStale(99_999));
    }
}

public class KeyFrameGateTests
{
    [Fact]
    public void StartsWaitingForAKeyFrame()
    {
        var g = new KeyFrameGate();
        Assert.False(g.Accept(false));
        Assert.True(g.Accept(true));
        Assert.True(g.Accept(false));
    }

    [Fact]
    public void AfterLoss_SkipsDeltasUntilKeyFrame_AndRequestsOnce()
    {
        var g = new KeyFrameGate();
        g.Accept(true);
        Assert.True(g.MarkLost());
        Assert.False(g.MarkLost()); // already asked for this loss
        Assert.False(g.Accept(false));
        Assert.False(g.Accept(false));
        Assert.True(g.Accept(true));
        Assert.True(g.MarkLost()); // a new loss asks again
    }

    [Fact]
    public void Reset_WaitsForKeyFrameAndAllowsANewRequest()
    {
        var g = new KeyFrameGate();
        g.Accept(true);
        g.MarkLost();
        g.Reset();
        Assert.True(g.WaitingForKeyFrame);
        Assert.True(g.MarkLost());
    }
}

public class EncoderPlanTests
{
    [Fact]
    public void WithProfile_TriesFullThenSaferOptions()
    {
        var plan = EncoderPlan.Attempts(profileSupported: true);
        Assert.Equal([new EncoderAttempt(true, true), new EncoderAttempt(false, true), new EncoderAttempt(false, false)], plan);
    }

    [Fact]
    public void WithoutProfile_SkipsTheProfileAttempt()
    {
        var plan = EncoderPlan.Attempts(profileSupported: false);
        Assert.Equal([new EncoderAttempt(false, true), new EncoderAttempt(false, false)], plan);
    }

    [Fact]
    public void LastAttemptIsTheBareMinimum() =>
        Assert.Equal(new EncoderAttempt(false, false), EncoderPlan.Attempts(true).Last());

    [Theory]
    [InlineData(true, EncoderPlan.BitrateModeCbr)]
    [InlineData(false, EncoderPlan.BitrateModeVbr)]
    public void BitrateMode_FallsBackToVbr(bool cbrSupported, int expected) =>
        Assert.Equal(expected, EncoderPlan.ChooseBitrateMode(cbrSupported));
}
