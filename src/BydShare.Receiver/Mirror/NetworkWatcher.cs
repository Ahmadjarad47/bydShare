using Android.Content;
using Android.Net;

namespace BydShare.Receiver.Mirror;

/// <summary>
/// Raises <see cref="WifiChanged"/> whenever a Wi-Fi network appears or its link properties change, and binds the
/// process to that network so our sockets use the hotspot even when mobile data is the default network.
/// </summary>
public sealed class NetworkWatcher : IDisposable
{
    private readonly ConnectivityManager _cm;
    private readonly Callback _callback;

    public event Action? WifiChanged;

    public NetworkWatcher(Context context)
    {
        _cm = (ConnectivityManager)context.GetSystemService(Context.ConnectivityService)!;
        _callback = new Callback(_cm, () => WifiChanged?.Invoke());
        var request = new NetworkRequest.Builder().AddTransportType(TransportType.Wifi)!.Build()!;
        _cm.RegisterNetworkCallback(request, _callback);
    }

    public void Dispose()
    {
        try { _cm.UnregisterNetworkCallback(_callback); }
        catch (Exception ex) { BydLog.W($"Unregister network callback failed: {ex.Message}"); }
        _callback.Release();
        _callback.Dispose();
    }

    private sealed class Callback(ConnectivityManager cm, Action onChange) : ConnectivityManager.NetworkCallback
    {
        private Network? _bound;

        public override void OnAvailable(Network network)
        {
            try
            {
                if (OperatingSystem.IsAndroidVersionAtLeast(23) && cm.BindProcessToNetwork(network)) _bound = network;
            }
            catch (Exception ex)
            {
                BydLog.W($"BindProcessToNetwork failed: {ex.Message}");
            }
            onChange();
        }

        public override void OnLost(Network network)
        {
            if (_bound?.Equals(network) == true) Release();
        }

        public override void OnLinkPropertiesChanged(Network network, LinkProperties linkProperties) => onChange();

        /// <summary>Stop forcing traffic onto the hotspot network.</summary>
        public void Release()
        {
            if (_bound == null) return;
            _bound = null;
            try { if (OperatingSystem.IsAndroidVersionAtLeast(23)) cm.BindProcessToNetwork(null); }
            catch (Exception ex) { BydLog.W($"Unbinding network failed: {ex.Message}"); }
        }
    }
}
