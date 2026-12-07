using Android.Content;
using Android.Net;

namespace BydShare.Receiver.Mirror;

/// <summary>Raises <see cref="WifiChanged"/> whenever a Wi-Fi network appears or its link properties change.</summary>
public sealed class NetworkWatcher : IDisposable
{
    private readonly ConnectivityManager _cm;
    private readonly Callback _callback;

    public event Action? WifiChanged;

    public NetworkWatcher(Context context)
    {
        _cm = (ConnectivityManager)context.GetSystemService(Context.ConnectivityService)!;
        _callback = new Callback(() => WifiChanged?.Invoke());
        var request = new NetworkRequest.Builder().AddTransportType(TransportType.Wifi)!.Build()!;
        _cm.RegisterNetworkCallback(request, _callback);
    }

    public void Dispose()
    {
        try { _cm.UnregisterNetworkCallback(_callback); }
        catch (Exception ex) { BydLog.W($"Unregister network callback failed: {ex.Message}"); }
        _callback.Dispose();
    }

    private sealed class Callback(Action onChange) : ConnectivityManager.NetworkCallback
    {
        public override void OnAvailable(Network network) => onChange();

        public override void OnLinkPropertiesChanged(Network network, LinkProperties linkProperties) => onChange();
    }
}
