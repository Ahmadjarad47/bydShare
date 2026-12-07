using System.Threading.Channels;
using Android.Content;
using Android.Net.Nsd;
using BydShare.Core;
using BydShare.Protocol;

namespace BydShare.Receiver.Mirror;

/// <summary>Finds phones advertising "_bydshare._tcp" on the local network.</summary>
public sealed class NsdDiscovery(Context context)
{
    private readonly NsdManager _nsd = (NsdManager)context.GetSystemService(Context.NsdService)!;

    /// <summary>Returns as soon as one service is resolved, or after the timeout (possibly empty).</summary>
    public async Task<IReadOnlyList<Endpoint>> DiscoverAsync(TimeSpan timeout, CancellationToken ct)
    {
        var found = Channel.CreateUnbounded<NsdServiceInfo>();
        var listener = new DiscoveryListener(found.Writer);
        var results = new List<Endpoint>();

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try
        {
            _nsd.DiscoverServices(ProtocolConstants.NsdServiceType, NsdProtocol.DnsSd, listener);
            await foreach (var info in found.Reader.ReadAllAsync(cts.Token).ConfigureAwait(false))
            {
                var endpoint = await ResolveAsync(info, cts.Token).ConfigureAwait(false);
                if (endpoint != null) results.Add(endpoint.Value);
                if (results.Count > 0) break;
            }
        }
        catch (OperationCanceledException) { /* timeout (or caller cancel: caller re-checks) */ }
        catch (Exception ex)
        {
            BydLog.W($"NSD discovery failed: {ex.Message}");
        }
        finally
        {
            try { _nsd.StopServiceDiscovery(listener); } catch (Exception) { /* not started / already stopped */ }
        }
        return results;
    }

    private async Task<Endpoint?> ResolveAsync(NsdServiceInfo info, CancellationToken ct)
    {
        var tcs = new TaskCompletionSource<Endpoint?>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var _ = ct.Register(() => tcs.TrySetCanceled(ct));
#pragma warning disable CA1422 // ResolveService is deprecated on API 34 but works on every supported level
        _nsd.ResolveService(info, new ResolveListener(tcs));
#pragma warning restore CA1422
        return await tcs.Task.ConfigureAwait(false);
    }

    private sealed class DiscoveryListener(ChannelWriter<NsdServiceInfo> writer) : Java.Lang.Object, NsdManager.IDiscoveryListener
    {
        public void OnDiscoveryStarted(string? serviceType) => BydLog.D("NSD discovery started");
        public void OnServiceFound(NsdServiceInfo? serviceInfo) { if (serviceInfo != null) writer.TryWrite(serviceInfo); }
        public void OnServiceLost(NsdServiceInfo? serviceInfo) { }
        public void OnDiscoveryStopped(string? serviceType) { writer.TryComplete(); }
        public void OnStartDiscoveryFailed(string? serviceType, NsdFailure errorCode) { BydLog.W($"NSD start failed: {errorCode}"); writer.TryComplete(); }
        public void OnStopDiscoveryFailed(string? serviceType, NsdFailure errorCode) { }
    }

    private sealed class ResolveListener(TaskCompletionSource<Endpoint?> tcs) : Java.Lang.Object, NsdManager.IResolveListener
    {
        public void OnServiceResolved(NsdServiceInfo? serviceInfo)
        {
#pragma warning disable CA1422 // NsdServiceInfo.Host: replaced by HostAddresses on API 34, still valid below
            var host = serviceInfo?.Host?.HostAddress;
#pragma warning restore CA1422
            tcs.TrySetResult(string.IsNullOrEmpty(host) || serviceInfo == null ? null : new Endpoint(host, serviceInfo.Port));
        }

        public void OnResolveFailed(NsdServiceInfo? serviceInfo, NsdFailure errorCode)
        {
            BydLog.W($"NSD resolve failed: {errorCode}");
            tcs.TrySetResult(null);
        }
    }
}
