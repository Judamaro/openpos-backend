// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Samples.HelloPlugin;

/// <summary>Runs the sample as a service: <c>POS_SIGNING_SECRET</c> is the signing secret the core gave at install, <c>HELLO_PING_DELAY_MS</c> delays the ping, <c>HELLO_EXPOSE_RECEIVED=1</c> maps <c>GET /pos/received</c>, <c>ASPNETCORE_URLS</c> sets the address.</summary>
public static class Entry
{
    /// <summary>Starts the sample.</summary>
    /// <param name="args">Command-line arguments (unused).</param>
    /// <returns>A task that completes when the service stops.</returns>
    public static async Task Main(string[] args)
    {
        var state = new HelloPluginState
        {
            SigningSecret = Environment.GetEnvironmentVariable("POS_SIGNING_SECRET"),
            PingDelay = TimeSpan.FromMilliseconds(int.TryParse(Environment.GetEnvironmentVariable("HELLO_PING_DELAY_MS"), out var delay) ? delay : 0),
            ExposeReceived = Environment.GetEnvironmentVariable("HELLO_EXPOSE_RECEIVED") == "1",
        };
        var builder = WebApplication.CreateBuilder(args);
        var app = builder.Build();
        app.MapHelloPlugin(state);
        await app.RunAsync();
    }
}
