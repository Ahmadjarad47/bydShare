namespace BydShare.Core.Web;

public static class WebRouting
{
    public const string IndexFile = "index.html";

    /// <summary>
    /// Maps a URL path to an asset path inside the web build. "/" and extension-less paths (SPA routes) map to
    /// index.html. Returns null for anything that tries to escape the asset root.
    /// </summary>
    public static string? ResolveAsset(string urlPath)
    {
        var path = Uri.UnescapeDataString(urlPath).TrimStart('/');
        if (path.Contains('\\') || path.Contains('\0')) return null;
        if (path.Split('/').Any(segment => segment == "..")) return null;
        if (path.Length == 0) return IndexFile;
        return Path.HasExtension(path) ? path : IndexFile;
    }

    public static string MimeType(string assetPath) =>
        Path.GetExtension(assetPath).ToLowerInvariant() switch
        {
            ".html" => "text/html; charset=utf-8",
            ".js" or ".mjs" => "text/javascript; charset=utf-8",
            ".css" => "text/css; charset=utf-8",
            ".json" or ".map" => "application/json; charset=utf-8",
            ".svg" => "image/svg+xml",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".ico" => "image/x-icon",
            ".woff2" => "font/woff2",
            ".woff" => "font/woff",
            ".txt" => "text/plain; charset=utf-8",
            ".webmanifest" => "application/manifest+json",
            _ => "application/octet-stream",
        };

    /// <summary>
    /// Pages and the legacy client have fixed (unhashed) names, so browsers must revalidate them or an updated
    /// phone app keeps serving the old page from the car browser's cache. Hashed Angular bundles, fonts and
    /// images may be cached.
    /// </summary>
    public static string CacheControl(string assetPath) =>
        assetPath.EndsWith(".html", StringComparison.OrdinalIgnoreCase) ||
        assetPath.StartsWith("legacy/", StringComparison.OrdinalIgnoreCase)
            ? "no-cache"
            : "public, max-age=3600";

    public static bool IsCompressible(string mimeType) =>
        mimeType.StartsWith("text/", StringComparison.Ordinal) ||
        mimeType.Contains("json", StringComparison.Ordinal) ||
        mimeType.Contains("javascript", StringComparison.Ordinal) ||
        mimeType.Contains("svg", StringComparison.Ordinal);
}
