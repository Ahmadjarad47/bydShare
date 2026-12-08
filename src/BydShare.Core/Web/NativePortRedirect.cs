using System.Text;

namespace BydShare.Core.Web;

/// <summary>
/// A browser pointed at the native receiver port (27183) sends an HTTP request instead of a Hello packet. This is the
/// pure logic to recognise that and answer with a redirect to the web receiver port, so the user lands on the right page.
/// </summary>
public static class NativePortRedirect
{
    /// <summary>
    /// True when the first byte of a connection can only start an HTTP method (an upper-case letter). Valid packet
    /// types are 1..14, so a native receiver never starts with such a byte.
    /// </summary>
    public static bool LooksLikeHttp(byte firstByte) => firstByte is >= (byte)'A' and <= (byte)'Z';

    /// <summary>Host name from the request's Host header, without its port (IPv6 literals keep their brackets); null if absent or unusable.</summary>
    public static string? ExtractHost(string head)
    {
        foreach (var line in head.Split("\r\n"))
        {
            int colon = line.IndexOf(':');
            if (colon <= 0 || !line[..colon].Trim().Equals("Host", StringComparison.OrdinalIgnoreCase)) continue;
            var value = line[(colon + 1)..].Trim();
            if (value.StartsWith('['))
            {
                int end = value.IndexOf(']');
                return end > 1 && value[1..end].All(c => char.IsAsciiHexDigit(c) || c is ':' or '.' or '%')
                    ? value[..(end + 1)] : null;
            }
            int portColon = value.IndexOf(':');
            if (portColon >= 0) value = value[..portColon];
            return IsSafeHost(value) ? value : null;
        }
        return null;
    }

    /// <summary>The complete HTTP/1.1 302 response (headers and a small HTML body with a link) pointing at the web receiver.</summary>
    public static byte[] BuildResponse(string host, int webPort)
    {
        var url = $"http://{host}:{webPort}/";
        var body = $"<!doctype html><meta charset=\"utf-8\"><title>BydShare</title><p>Open <a href=\"{url}\">{url}</a></p>";
        var bodyBytes = Encoding.UTF8.GetBytes(body);
        var head = $"HTTP/1.1 302 Found\r\nLocation: {url}\r\nContent-Type: text/html; charset=utf-8\r\n" +
                   $"Content-Length: {bodyBytes.Length}\r\nConnection: close\r\n\r\n";
        return [.. Encoding.ASCII.GetBytes(head), .. bodyBytes];
    }

    // Host values are echoed into a header and HTML: allow only host-name / IPv4 characters.
    private static bool IsSafeHost(string host) =>
        host.Length > 0 && host.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');
}
