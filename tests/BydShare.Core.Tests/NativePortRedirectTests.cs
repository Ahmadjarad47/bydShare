using System.Text;
using BydShare.Core.Web;

namespace BydShare.Core.Tests;

public class NativePortRedirectTests
{
    [Theory]
    [InlineData((byte)'G', true)]
    [InlineData((byte)'H', true)]
    [InlineData((byte)'P', true)]
    [InlineData((byte)1, false)]
    [InlineData((byte)14, false)]
    [InlineData((byte)0, false)]
    public void Detects_Http_By_First_Byte(byte first, bool expected) =>
        Assert.Equal(expected, NativePortRedirect.LooksLikeHttp(first));

    [Theory]
    [InlineData("GET / HTTP/1.1\r\nHost: 192.168.43.1:27183\r\nAccept: */*", "192.168.43.1")]
    [InlineData("GET / HTTP/1.1\r\nhost: phone.local\r\n", "phone.local")]
    [InlineData("GET / HTTP/1.1\r\nHost: [fe80::1]:27183\r\n", "[fe80::1]")]
    public void Extracts_Host_Without_Port(string head, string expected) =>
        Assert.Equal(expected, NativePortRedirect.ExtractHost(head));

    [Theory]
    [InlineData("GET / HTTP/1.1\r\nAccept: */*")]
    [InlineData("GET / HTTP/1.1\r\nHost: a\"><script>:1")]
    [InlineData("GET / HTTP/1.1\r\nHost: ")]
    public void Missing_Or_Unsafe_Host_Is_Null(string head) =>
        Assert.Null(NativePortRedirect.ExtractHost(head));

    [Fact]
    public void Response_Is_302_With_Location_Link_And_Close()
    {
        var text = Encoding.UTF8.GetString(NativePortRedirect.BuildResponse("10.0.0.5", 27184));
        Assert.StartsWith("HTTP/1.1 302 Found\r\n", text);
        Assert.Contains("Location: http://10.0.0.5:27184/\r\n", text);
        Assert.Contains("Connection: close\r\n", text);
        var body = text[(text.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4)..];
        Assert.Contains("<a href=\"http://10.0.0.5:27184/\">", body);
        Assert.Contains($"Content-Length: {Encoding.UTF8.GetByteCount(body)}\r\n", text);
    }
}
