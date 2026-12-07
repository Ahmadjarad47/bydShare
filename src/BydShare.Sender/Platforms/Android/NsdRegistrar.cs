using Android.Content;
using Android.Net.Nsd;
using BydShare.Protocol;

namespace BydShare.Sender.Cast;

/// <summary>Advertises the stream server as "_bydshare._tcp" so receivers can find the phone without an IP.</summary>
internal sealed class NsdRegistrar : IDisposable
{
    private readonly NsdManager _nsd;
    private RegistrationListener? _listener;

    public NsdRegistrar(Context context) =>
        _nsd = (NsdManager)context.GetSystemService(Context.NsdService)!;

    public void Register(int port)
    {
        var info = new NsdServiceInfo
        {
            ServiceName = "BydShare",
            ServiceType = ProtocolConstants.NsdServiceType,
            Port = port,
        };
        _listener = new RegistrationListener();
        try
        {
            _nsd.RegisterService(info, NsdProtocol.DnsSd, _listener);
        }
        catch (Exception ex)
        {
            BydLog.W($"NSD register failed: {ex.Message}");
            _listener = null;
        }
    }

    public void Dispose()
    {
        var l = _listener;
        _listener = null;
        if (l == null) return;
        try { _nsd.UnregisterService(l); }
        catch (Exception ex) { BydLog.W($"NSD unregister failed: {ex.Message}"); }
    }

    private sealed class RegistrationListener : Java.Lang.Object, NsdManager.IRegistrationListener
    {
        public void OnServiceRegistered(NsdServiceInfo? serviceInfo) => BydLog.D($"NSD registered as {serviceInfo?.ServiceName}");
        public void OnRegistrationFailed(NsdServiceInfo? serviceInfo, NsdFailure errorCode) => BydLog.W($"NSD registration failed: {errorCode}");
        public void OnServiceUnregistered(NsdServiceInfo? serviceInfo) => BydLog.D("NSD unregistered");
        public void OnUnregistrationFailed(NsdServiceInfo? serviceInfo, NsdFailure errorCode) => BydLog.W($"NSD unregistration failed: {errorCode}");
    }
}
