using Java.Net;

namespace BydShare.Sender.Cast;

/// <summary>Lists the phone's non-loopback IPv4 addresses (hotspot interface is typically ap0 / wlan1 / swlan0).</summary>
internal static class LocalAddresses
{
    public static IReadOnlyList<string> Get()
    {
        var result = new List<string>();
        try
        {
            var interfaces = NetworkInterface.NetworkInterfaces;
            if (interfaces == null) return result;

            while (interfaces.HasMoreElements)
            {
                if (interfaces.NextElement() is not NetworkInterface ni || !ni.IsUp || ni.IsLoopback) continue;
                foreach (var addr in ni.InterfaceAddresses ?? [])
                {
                    if (addr.Address is Inet4Address v4 && !v4.IsLoopbackAddress && v4.HostAddress != null)
                        result.Add($"{ni.DisplayName}: {v4.HostAddress}");
                }
            }
        }
        catch (Exception ex)
        {
            BydLog.E("Listing local addresses failed", ex);
        }
        return result;
    }
}
