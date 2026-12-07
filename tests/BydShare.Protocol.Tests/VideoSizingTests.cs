using BydShare.Protocol;

namespace BydShare.Protocol.Tests;

public class VideoSizingTests
{
    [Fact]
    public void PortraitPhone_FitsInsideLandscapeScreen_AlignedTo16()
    {
        var (w, h) = VideoSizing.Compute(1080, 2400, 1920, 1080);
        Assert.True(w <= 1920 && h <= 1080);
        Assert.Equal(0, w % 16);
        Assert.Equal(0, h % 16);
        Assert.True(h >= 1056);
    }

    [Fact]
    public void NeverUpscales()
    {
        var (w, h) = VideoSizing.Compute(720, 1280, 3840, 2160);
        Assert.Equal(720, w);
        Assert.Equal(1280, h);
    }

    [Fact]
    public void UnsupportedSizes_AreShrunk()
    {
        var (w, h) = VideoSizing.Compute(1920, 1080, 1920, 1080, (a, b) => a <= 1280 && b <= 720);
        Assert.True(w <= 1280 && h <= 720);
    }

    [Fact]
    public void NothingSupported_Throws() =>
        Assert.Throws<InvalidOperationException>(() => VideoSizing.Compute(1920, 1080, 1920, 1080, (_, _) => false));

    [Fact]
    public void InvalidReceiverSize_FallsBackToSource()
    {
        var (w, h) = VideoSizing.Compute(1280, 720, 0, 0);
        Assert.Equal((1280, 720), (w, h));
    }

    [Theory]
    [InlineData(true, true, Codecs.Hevc)]
    [InlineData(true, false, Codecs.Avc)]
    [InlineData(false, true, Codecs.Avc)]
    public void ChooseCodec_PrefersHevcOnlyWhenBothSupport(bool receiverHevc, bool senderHevc, string expected)
    {
        var rx = receiverHevc ? new[] { Codecs.Avc, Codecs.Hevc } : new[] { Codecs.Avc };
        Assert.Equal(expected, VideoSizing.ChooseCodec(rx, m => m == Codecs.Avc || senderHevc));
    }
}
