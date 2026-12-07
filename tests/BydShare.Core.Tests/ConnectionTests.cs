using BydShare.Core;

namespace BydShare.Core.Tests;

public class BackoffPolicyTests
{
    [Fact]
    public void GrowsAndCaps()
    {
        var b = new BackoffPolicy(TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(4), 2);
        Assert.Equal(500, b.Next().TotalMilliseconds);
        Assert.Equal(1000, b.Next().TotalMilliseconds);
        Assert.Equal(2000, b.Next().TotalMilliseconds);
        Assert.Equal(4000, b.Next().TotalMilliseconds);
        Assert.Equal(4000, b.Next().TotalMilliseconds);
    }

    [Fact]
    public void Reset_RestartsFromInitial()
    {
        var b = new BackoffPolicy(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(8));
        b.Next(); b.Next();
        b.Reset();
        Assert.Equal(1000, b.Next().TotalMilliseconds);
    }

    [Fact]
    public void InvalidArguments_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new BackoffPolicy(TimeSpan.Zero, TimeSpan.FromSeconds(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BackoffPolicy(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(1)));
    }
}

public class ConnectionTargetsTests
{
    [Fact]
    public void Order_GatewayThenDiscoveredThenLast()
    {
        var result = ConnectionTargets.Order(
            new Endpoint("192.168.43.1", 27183),
            [new Endpoint("10.0.0.5", 27183)],
            new Endpoint("192.168.1.9", 27183));
        Assert.Equal(["192.168.43.1", "10.0.0.5", "192.168.1.9"], result.Select(e => e.Host));
    }

    [Fact]
    public void Order_RemovesDuplicatesAndBlanks()
    {
        var result = ConnectionTargets.Order(
            new Endpoint("192.168.43.1", 27183),
            [new Endpoint("192.168.43.1", 27183), new Endpoint(" ", 1), new Endpoint("10.0.0.5", 27183)],
            new Endpoint("10.0.0.5", 27183));
        Assert.Equal(2, result.Count);
    }

    [Fact]
    public void Order_SameHostDifferentPort_AreDistinct()
    {
        var result = ConnectionTargets.Order(new Endpoint("a", 1), [new Endpoint("a", 2)], null);
        Assert.Equal(2, result.Count);
    }

    [Fact]
    public void Order_AllMissing_IsEmpty() =>
        Assert.Empty(ConnectionTargets.Order(null, [], null));

    [Theory]
    [InlineData("192.168.1.2", "192.168.1.2", 27183)]
    [InlineData(" 192.168.1.2:9000 ", "192.168.1.2", 9000)]
    [InlineData("host:notaport", "host:notaport", 27183)]
    public void Parse_HandlesHostAndPort(string text, string host, int port) =>
        Assert.Equal(new Endpoint(host, port), Endpoint.Parse(text));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Parse_Blank_ReturnsNull(string? text) => Assert.Null(Endpoint.Parse(text));
}
