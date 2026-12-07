using BydShare.Protocol;

namespace BydShare.Core;

public readonly record struct Endpoint(string Host, int Port)
{
    public override string ToString() => Port == ProtocolConstants.DefaultPort ? Host : $"{Host}:{Port}";

    /// <summary>Parses "host" or "host:port"; returns null for blank input.</summary>
    public static Endpoint? Parse(string? text, int defaultPort = ProtocolConstants.DefaultPort)
    {
        var value = (text ?? "").Trim();
        if (value.Length == 0) return null;
        int colon = value.LastIndexOf(':');
        if (colon > 0 && int.TryParse(value[(colon + 1)..], out var port) && port is > 0 and <= 65535)
            return new Endpoint(value[..colon], port);
        return new Endpoint(value, defaultPort);
    }
}

public static class ConnectionTargets
{
    /// <summary>
    /// Auto-connect order: gateway first (the phone when it is the hotspot), then NSD-discovered services,
    /// then the last manually used address. Blank entries and duplicates are removed.
    /// </summary>
    public static IReadOnlyList<Endpoint> Order(Endpoint? gateway, IEnumerable<Endpoint> discovered, Endpoint? lastUsed)
    {
        var result = new List<Endpoint>();
        var seen = new HashSet<(string, int)>();

        void Add(Endpoint? e)
        {
            if (e is not { } ep || string.IsNullOrWhiteSpace(ep.Host)) return;
            if (seen.Add((ep.Host.Trim().ToLowerInvariant(), ep.Port))) result.Add(ep with { Host = ep.Host.Trim() });
        }

        Add(gateway);
        foreach (var d in discovered) Add(d);
        Add(lastUsed);
        return result;
    }
}
