// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Services;

/// <summary>The outbound HTTP client of the module (<c>integrations-outbound</c>): no redirects, no proxy, a connect callback that refuses blocked addresses.</summary>
internal static class OutboundHttp
{
    /// <summary>Name of the named <see cref="HttpClient"/>.</summary>
    public const string ClientName = "integrations-outbound";

    /// <summary>Builds the primary handler: DNS is resolved here and every address is checked at connect time, which also covers DNS rebinding.</summary>
    /// <param name="policy">The outbound network policy.</param>
    /// <returns>The handler.</returns>
    public static SocketsHttpHandler CreateHandler(OutboundNetworkPolicy policy) =>
        new()
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.None,
            ConnectTimeout = WebhookLimits.RequestTimeout,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            ConnectCallback = async (context, cancellationToken) =>
            {
                var (addresses, reason) = await policy.ResolveAsync(context.DnsEndPoint.Host, cancellationToken);
                if (addresses is null)
                {
                    throw new HttpRequestException($"Blocked outbound connection to '{context.DnsEndPoint.Host}': {reason}");
                }

                Exception? last = null;
                foreach (var address in addresses)
                {
                    var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                    try
                    {
                        await socket.ConnectAsync(new IPEndPoint(address, context.DnsEndPoint.Port), cancellationToken);
                        return new NetworkStream(socket, ownsSocket: true);
                    }
                    catch (Exception exception) when (exception is SocketException)
                    {
                        socket.Dispose();
                        last = exception;
                    }
                }

                throw new HttpRequestException($"Could not connect to '{context.DnsEndPoint.Host}'.", last);
            },
        };
}
