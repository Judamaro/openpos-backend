// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Services;

/// <summary>Decides whether outbound calls may use a URL or an address, from the module options and the environment.</summary>
/// <param name="options">The module options (read on every call).</param>
/// <param name="environment">The hosting environment.</param>
internal sealed class OutboundNetworkPolicy(IOptionsMonitor<IntegrationsOptions> options, IHostEnvironment environment)
{
    /// <summary>Gets a value indicating whether <c>http://</c> URLs are accepted: only when configured and not in Production.</summary>
    public bool AllowInsecureHttp => options.CurrentValue.AllowInsecureHttp && !environment.IsProduction() && !environment.IsStaging();

    /// <summary>Gets a value indicating whether loopback and private addresses are accepted.</summary>
    public bool AllowPrivateNetworks => options.CurrentValue.AllowPrivateNetworks;

    /// <summary>Whether a resolved address may be connected to.</summary>
    /// <param name="address">The address.</param>
    /// <returns>True unless the address is blocked and private networks are not allowed.</returns>
    public bool IsAllowed(IPAddress address) => AllowPrivateNetworks || !BlockedAddressPolicy.IsBlocked(address);

    /// <summary>Resolves a host and checks every address it points to.</summary>
    /// <param name="host">A host name or an IP literal.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The addresses, or no addresses and the reason the host was refused.</returns>
    public async Task<(IPAddress[]? Addresses, string? Reason)> ResolveAsync(string host, CancellationToken cancellationToken)
    {
        IPAddress[] addresses;
        if (IPAddress.TryParse(host.Trim('[', ']'), out var literal))
        {
            addresses = [literal];
        }
        else
        {
            try
            {
                addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);
            }
            catch (SocketException)
            {
                return (null, "has a host that cannot be resolved");
            }
        }

        if (addresses.Length == 0)
        {
            return (null, "has a host that cannot be resolved");
        }

        return addresses.Any(address => !IsAllowed(address)) ? (null, "points to a blocked address (loopback, private, link-local or reserved)") : (addresses, null);
    }
}
