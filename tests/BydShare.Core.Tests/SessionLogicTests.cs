using BydShare.Core;

namespace BydShare.Core.Tests;

public class DisplayModeTests
{
    [Fact]
    public void Fit_KeepsAspect_Centered()
    {
        var r = Letterbox.Place(DisplayMode.Fit, 1920, 1080, 480, 1080);
        Assert.Equal((720.0, 0.0, 480.0, 1080.0), (r.X, r.Y, r.Width, r.Height));
    }

    [Fact]
    public void Fill_CoversContainer_WithNegativeOffset()
    {
        var r = Letterbox.Place(DisplayMode.Fill, 1920, 1080, 480, 1080);
        Assert.Equal(1920, r.Width, 3);
        Assert.Equal(4320, r.Height, 3);
        Assert.Equal(0, r.X, 3);
        Assert.Equal(-1620, r.Y, 3);
    }

    [Fact]
    public void Stretch_IsContainer()
    {
        var r = Letterbox.Place(DisplayMode.Stretch, 1920, 1080, 480, 1080);
        Assert.Equal(new FitRect(0, 0, 1920, 1080), r);
    }

    [Fact]
    public void TouchMapper_Fill_MapsCropped()
    {
        // Container centre always maps to the video centre; the container top edge maps below video row 0.
        Assert.True(TouchMapper.TryMap(960, 540, 1920, 1080, 480, 1080, DisplayMode.Fill, out var cx, out var cy));
        Assert.Equal((0.5f, 0.5f), (cx, cy));
        Assert.True(TouchMapper.TryMap(960, 0, 1920, 1080, 480, 1080, DisplayMode.Fill, out _, out var ty));
        Assert.Equal(0.375f, ty, 3); // 1620 / 4320
    }

    [Fact]
    public void TouchMapper_Stretch_IsLinear()
    {
        Assert.True(TouchMapper.TryMap(480, 270, 1920, 1080, 480, 1080, DisplayMode.Stretch, out var x, out var y));
        Assert.Equal(0.25f, x, 3);
        Assert.Equal(0.25f, y, 3);
    }

    [Fact]
    public void TouchMapper_Fit_BarsAreOutside()
    {
        Assert.False(TouchMapper.TryMap(100, 540, 1920, 1080, 480, 1080, DisplayMode.Fit, out _, out _));
    }

    [Fact]
    public void TouchMapper_OutsideContainer_IsRejected_InEveryMode()
    {
        foreach (var mode in Enum.GetValues<DisplayMode>())
            Assert.False(TouchMapper.TryMap(-5, 10, 1920, 1080, 1280, 720, mode, out _, out _));
    }
}

public class AppCatalogTests
{
    [Fact]
    public void Resolve_OnlyInstalled_InCatalogOrder()
    {
        var apps = AppCatalog.Resolve(["com.spotify.music", "com.waze", "com.unknown"]);
        Assert.Equal(["Waze", "Spotify"], apps.Select(a => a.Label));
    }

    [Fact]
    public void Resolve_Dialer_PicksWhicheverIsInstalled()
    {
        var apps = AppCatalog.Resolve(["com.samsung.android.dialer"]);
        var dialer = Assert.Single(apps);
        Assert.Equal("com.samsung.android.dialer", dialer.Package);
    }

    [Fact]
    public void Resolve_Nothing_IsEmpty() => Assert.Empty(AppCatalog.Resolve([]));

    [Fact]
    public void AllPackages_CoversEveryCandidate() =>
        Assert.Contains("com.google.android.apps.maps", AppCatalog.AllPackages);
}

public class TextEditingTests
{
    [Theory]
    [InlineData("ab", false, "cd", "abcd")]
    [InlineData(null, false, "x", "x")]
    [InlineData("Search here", true, "x", "x")]
    public void Append_Works(string? existing, bool isHint, string insert, string expected) =>
        Assert.Equal(expected, TextEditing.Append(existing, isHint, insert));
}

public class WakePolicyTests
{
    [Theory]
    [InlineData(true, true, 80, false, true)]
    [InlineData(true, true, 10, false, false)]  // low battery
    [InlineData(true, true, 10, true, true)]    // low but charging
    [InlineData(true, true, -1, false, true)]   // unknown level
    [InlineData(false, true, 80, false, false)] // disabled
    [InlineData(true, false, 80, false, false)] // not streaming
    public void ShouldHold(bool enabled, bool streaming, int pct, bool charging, bool expected) =>
        Assert.Equal(expected, WakePolicy.ShouldHold(enabled, streaming, pct, charging));
}

public class DisconnectWatchdogTests
{
    private static readonly DateTime T0 = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Expires_AfterLimitWithoutClient()
    {
        var w = new DisconnectWatchdog(TimeSpan.FromMinutes(10));
        w.Arm(T0);
        Assert.False(w.IsExpired(T0.AddMinutes(9)));
        Assert.True(w.IsExpired(T0.AddMinutes(10)));
    }

    [Fact]
    public void ConnectedClient_PreventsExpiry_UntilRearmed()
    {
        var w = new DisconnectWatchdog(TimeSpan.FromMinutes(5));
        w.Arm(T0);
        w.ClientConnected();
        Assert.False(w.IsExpired(T0.AddHours(1)));
        w.Arm(T0.AddHours(1)); // receiver left
        Assert.False(w.IsExpired(T0.AddHours(1).AddMinutes(4)));
        Assert.True(w.IsExpired(T0.AddHours(1).AddMinutes(5)));
    }

    [Fact]
    public void ZeroLimit_MeansDisabled()
    {
        var w = new DisconnectWatchdog(TimeSpan.Zero);
        w.Arm(T0);
        Assert.False(w.IsExpired(T0.AddDays(1)));
    }

    [Fact]
    public void NotArmed_NeverExpires()
    {
        var w = new DisconnectWatchdog(TimeSpan.FromMinutes(1));
        Assert.False(w.IsExpired(T0.AddDays(1)));
        w.Arm(T0);
        w.Disarm();
        Assert.False(w.IsExpired(T0.AddDays(1)));
    }
}

public class ExponentialAverageTests
{
    [Fact]
    public void FirstSampleSeeds_ThenSmooths()
    {
        var avg = new ExponentialAverage(0.5);
        Assert.Equal(10, avg.Add(10));
        Assert.Equal(15, avg.Add(20));
        Assert.Equal(15, avg.Value);
    }

    [Fact]
    public void Reset_StartsOver()
    {
        var avg = new ExponentialAverage(0.5);
        avg.Add(100);
        avg.Reset();
        Assert.Equal(0, avg.Value);
        Assert.Equal(4, avg.Add(4));
    }

    [Fact]
    public void ConvergesTowardsConstantInput()
    {
        var avg = new ExponentialAverage(0.2);
        avg.Add(0);
        for (int i = 0; i < 100; i++) avg.Add(8);
        Assert.InRange(avg.Value, 7.99, 8.0);
    }
}

public class BootLaunchPolicyTests
{
    [Theory]
    [InlineData(24, false, false)] // Android 7: background starts are allowed
    [InlineData(28, false, false)]
    [InlineData(29, false, true)]  // Android 10+: blocked without the overlay permission
    [InlineData(36, false, true)]
    [InlineData(29, true, false)]  // overlay permission exempts the app
    [InlineData(36, true, false)]
    public void FallbackNotification_OnlyWhenTheStartMayBeBlocked(int sdk, bool overlay, bool expected) =>
        Assert.Equal(expected, BootLaunchPolicy.ShouldPostFallbackNotification(sdk, overlay));
}
