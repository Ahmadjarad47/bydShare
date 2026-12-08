namespace BydShare.Core.Web;

/// <summary>A parsed HTTP/1.1 request head (no body support: the server only handles GET).</summary>
public sealed record HttpRequest(string Method, string Path, string Query, IReadOnlyDictionary<string, string> Headers)
{
    public const int MaxHeadBytes = 16 * 1024;

    public string? Header(string name) => Headers.TryGetValue(name, out var v) ? v : null;

    public bool IsWebSocketUpgrade =>
        HeaderContains("Upgrade", "websocket") && HeaderContains("Connection", "upgrade") && Header("Sec-WebSocket-Key") != null;

    public bool AcceptsGzip => HeaderContains("Accept-Encoding", "gzip");

    private bool HeaderContains(string name, string token) =>
        Header(name)?.Contains(token, StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Parses the request line and headers (text up to, not including, the blank line). Null if malformed.</summary>
    public static HttpRequest? TryParse(string head)
    {
        var lines = head.Split("\r\n", StringSplitOptions.None);
        var parts = lines[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 3 || !parts[2].StartsWith("HTTP/1.", StringComparison.Ordinal)) return null;

        var target = parts[1];
        if (!target.StartsWith('/')) return null;
        int q = target.IndexOf('?');
        var path = q < 0 ? target : target[..q];
        var query = q < 0 ? "" : target[(q + 1)..];

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i < lines.Length; i++)
        {
            if (lines[i].Length == 0) continue;
            int colon = lines[i].IndexOf(':');
            if (colon <= 0) return null;
            headers[lines[i][..colon].Trim()] = lines[i][(colon + 1)..].Trim();
        }
        return new HttpRequest(parts[0].ToUpperInvariant(), path, query, headers);
    }
}
