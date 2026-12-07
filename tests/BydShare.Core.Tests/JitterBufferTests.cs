using BydShare.Core;

namespace BydShare.Core.Tests;

public class JitterBufferTests
{
    private const int BytesPerMs = 192;
    private static byte[] Chunk(int ms = 10) => new byte[BytesPerMs * ms];

    [Fact]
    public void DoesNotPlayUntilPrimed()
    {
        var jb = new JitterBuffer(BytesPerMs, targetMs: 50);
        for (int i = 0; i < 4; i++) jb.Push(Chunk(), BytesPerMs * 10);
        Assert.False(jb.TryPop(out _, out _)); // 40 ms < 50 ms
        jb.Push(Chunk(), BytesPerMs * 10);
        Assert.True(jb.TryPop(out _, out var len));
        Assert.Equal(BytesPerMs * 10, len);
    }

    [Fact]
    public void KeepsPlayingAfterPriming_UntilEmpty_ThenReprimes()
    {
        var jb = new JitterBuffer(BytesPerMs, targetMs: 20);
        jb.Push(Chunk(), BytesPerMs * 10);
        jb.Push(Chunk(), BytesPerMs * 10);
        Assert.True(jb.TryPop(out _, out _));
        Assert.True(jb.TryPop(out _, out _));
        Assert.False(jb.TryPop(out _, out _)); // underrun
        Assert.Equal(1, jb.Underruns);

        jb.Push(Chunk(), BytesPerMs * 10);
        Assert.False(jb.TryPop(out _, out _)); // needs priming again
    }

    [Fact]
    public void Overflow_DropsOldestDownToTarget_AndReturnsBuffers()
    {
        var discarded = new List<byte[]>();
        var jb = new JitterBuffer(BytesPerMs, targetMs: 50, maxMs: 150, discard: discarded.Add);
        var first = Chunk();
        jb.Push(first, first.Length);
        for (int i = 0; i < 16; i++) jb.Push(Chunk(), BytesPerMs * 10); // 170 ms total

        Assert.True(jb.BufferedMs <= 60); // trimmed to target, then one more chunk
        Assert.True(jb.DroppedChunks > 0);
        Assert.Same(first, discarded[0]); // oldest dropped first
        Assert.Equal(jb.DroppedChunks, discarded.Count);
    }

    [Fact]
    public void Clear_DiscardsEverything()
    {
        var discarded = 0;
        var jb = new JitterBuffer(BytesPerMs, discard: _ => discarded++);
        jb.Push(Chunk(), 100);
        jb.Push(Chunk(), 100);
        jb.Clear();
        Assert.Equal(2, discarded);
        Assert.Equal(0, jb.BufferedMs);
    }
}
