using Android.Content;
using Android.Net;
using Android.Net.Wifi;
using Java.Net;

namespace BydShare.Receiver.Mirror;

/// <summary>Finds the Wi-Fi gateway address, which is the phone when the phone is the hotspot.</summary>
public static class GatewayResolver
{
    public static string? Resolve(Context context)
    {
        try
        {
            return FromConnectivityManager(context) ?? FromDhcpInfo(context);
        }
        catch (Exception ex)
        {
            BydLog.W($"Gateway lookup failed: {ex.Message}");
            return null;
        }
    }

    private static string? FromConnectivityManager(Context context)
    {
        var cm = (ConnectivityManager?)context.GetSystemService(Context.ConnectivityService);
        if (cm == null) return null;

        var networks = new List<Network>();
        if (OperatingSystem.IsAndroidVersionAtLeast(23) && cm.ActiveNetwork is { } active) networks.Add(active);
#pragma warning disable CA1422 // AllNetworks is deprecated but is the only way to see non-default Wi-Fi networks
        networks.AddRange(cm.GetAllNetworks() ?? []);
#pragma warning restore CA1422

        foreach (var network in networks)
        {
            var caps = cm.GetNetworkCapabilities(network);
            if (caps == null || !caps.HasTransport(TransportType.Wifi)) continue;
            var routes = cm.GetLinkProperties(network)?.Routes;
            if (routes == null) continue;

            foreach (var route in routes)
            {
                if (route.IsDefaultRoute && route.Gateway is Inet4Address gw && gw.HostAddress is { } host)
                    return host;
            }
        }
        return null;
    }

    private static string? FromDhcpInfo(Context context)
    {
        var wifi = (WifiManager?)context.ApplicationContext?.GetSystemService(Context.WifiService);
#pragma warning disable CA1422 // DhcpInfo is deprecated; fallback only
        int gateway = wifi?.DhcpInfo?.Gateway ?? 0;
#pragma warning restore CA1422
        if (gateway == 0) return null;
        // DhcpInfo stores the address little-endian.
        return $"{gateway & 0xFF}.{(gateway >> 8) & 0xFF}.{(gateway >> 16) & 0xFF}.{(gateway >> 24) & 0xFF}";
    }
}
