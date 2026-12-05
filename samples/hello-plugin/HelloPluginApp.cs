// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Samples.HelloPlugin;

/// <summary>The endpoints of the sample plugin: <c>/pos/events</c>, <c>/pos/hooks/{contract}/{operation}</c> and <c>/pos/lifecycle</c>, all verifying the signature.</summary>
public static class HelloPluginApp
{
    /// <summary>Maps the endpoints the core calls, plus <c>GET /pos/received</c> (unauthenticated, so only when <see cref="HelloPluginState.ExposeReceived"/> is set).</summary>
    /// <param name="endpoints">The route builder.</param>
    /// <param name="state">The state the endpoints read and write.</param>
    public static void MapHelloPlugin(this IEndpointRouteBuilder endpoints, HelloPluginState state)
    {
        endpoints.MapPost("/pos/events", async (HttpContext context) =>
        {
            var body = await VerifiedBodyAsync(context, state);
            if (body is null)
            {
                return Results.Unauthorized();
            }

            state.Record(new ReceivedRequest("event", context.Request.Headers["X-POS-Event-Type"].ToString(), context.Request.Headers["X-POS-Event-Id"].ToString(), body));
            return Results.Ok();
        });

        endpoints.MapPost("/pos/hooks/{contract}/{operation}", async (string contract, string operation, HttpContext context) =>
        {
            var body = await VerifiedBodyAsync(context, state);
            if (body is null)
            {
                return Results.Unauthorized();
            }

            if (contract != "Diagnostics" || operation != "ping")
            {
                return Results.NotFound(new { error = $"{contract}.{operation} is not implemented" });
            }

            state.Record(new ReceivedRequest("hook", "Diagnostics.ping", context.Request.Headers["X-POS-Event-Id"].ToString(), body));
            if (state.PingDelay > TimeSpan.Zero)
            {
                await Task.Delay(state.PingDelay, context.RequestAborted);
            }

            return Results.Ok(new { pong = true, plugin = "co.openpos.hello", version = "1.0.0", answered_at = DateTimeOffset.UtcNow });
        });

        endpoints.MapPost("/pos/lifecycle", async (HttpContext context) =>
        {
            var body = await VerifiedBodyAsync(context, state);
            if (body is null)
            {
                return Results.Unauthorized();
            }

            var lifecycleEvent = JsonNode.Parse(body)?["event"]?.GetValue<string>() ?? "unknown";
            state.Record(new ReceivedRequest("lifecycle", lifecycleEvent, context.Request.Headers["X-POS-Event-Id"].ToString(), body));
            return Results.Ok();
        });

        if (state.ExposeReceived)
        {
            endpoints.MapGet("/pos/received", () => Results.Ok(new { data = state.Received }));
        }
    }

    /// <summary>Starts the sample on Kestrel (port 0 picks a free one), for tests and for running it by hand.</summary>
    /// <param name="state">The state of the plugin.</param>
    /// <param name="url">The URL to listen on, for example <c>http://127.0.0.1:0</c>.</param>
    /// <returns>The running application; its base URL is <see cref="BaseUrlOf"/>.</returns>
    public static async Task<WebApplication> StartAsync(HelloPluginState state, string url = "http://127.0.0.1:0")
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls(url);
        builder.Logging.ClearProviders();
        var app = builder.Build();
        app.MapHelloPlugin(state);
        await app.StartAsync();
        return app;
    }

    /// <summary>Gets the address a started application listens on.</summary>
    /// <param name="app">The application.</param>
    /// <returns>The base URL, without a trailing slash.</returns>
    public static string BaseUrlOf(WebApplication app) =>
        app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First().TrimEnd('/');

    private static async Task<string?> VerifiedBodyAsync(HttpContext context, HelloPluginState state)
    {
        using var reader = new StreamReader(context.Request.Body, Encoding.UTF8);
        var body = await reader.ReadToEndAsync();
        var secret = state.SigningSecret;
        return secret is not null
            && RequestSignature.IsValid(secret, context.Request.Headers["X-POS-Timestamp"], context.Request.Headers["X-POS-Signature"], body, DateTimeOffset.UtcNow, state.TimestampTolerance)
            ? body
            : null;
    }
}
