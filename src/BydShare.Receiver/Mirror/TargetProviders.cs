using Android.Content;
using BydShare.Core;

namespace BydShare.Receiver.Mirror;

/// <summary>Supplies the addresses <see cref="MirrorClient"/> should try, in order, for each attempt.</summary>
public interface ITargetProvider
{
    Task<IReadOnlyList<Endpoint>> GetTargetsAsync(int attempt, CancellationToken ct);

    /// <summary>Called when a stream actually started on this endpoint.</summary>
    void OnConnected(Endpoint endpoint);
}

/// <summary>Manual mode: always the one address the user typed.</summary>
public sealed class FixedTargetProvider(Endpoint endpoint) : ITargetProvider
{
    public Task<IReadOnlyList<Endpoint>> GetTargetsAsync(int attempt, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Endpoint>>([endpoint]);

    public void OnConnected(Endpoint connected) => ReceiverSettings.LastEndpoint = connected;
}

/// <summary>
/// Auto mode. The first attempt only tries the Wi-Fi gateway (instant when the phone is the hotspot).
/// Later attempts add NSD discovery and finally the last used address, ordered by <see cref="ConnectionTargets"/>.
/// </summary>
public sealed class AutoTargetProvider(Context context, NsdDiscovery nsd) : ITargetProvider
{
    private static readonly TimeSpan NsdTimeout = TimeSpan.FromSeconds(2.5);

    public async Task<IReadOnlyList<Endpoint>> GetTargetsAsync(int attempt, CancellationToken ct)
    {
        var gatewayHost = GatewayResolver.Resolve(context);
        Endpoint? gateway = Endpoint.Parse(gatewayHost);
        if (attempt == 0 && gateway != null) return ConnectionTargets.Order(gateway, [], null);

        var discovered = await nsd.DiscoverAsync(NsdTimeout, ct).ConfigureAwait(false);
        return ConnectionTargets.Order(gateway, discovered, ReceiverSettings.LastEndpoint);
    }

    public void OnConnected(Endpoint endpoint) { }
}
