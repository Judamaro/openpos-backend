// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Infrastructure;

/// <summary>One request the <see cref="WebhookReceiver"/> got.</summary>
/// <param name="Body">The exact request body.</param>
/// <param name="Headers">The request headers (names in lower case).</param>
public sealed record ReceivedWebhook(string Body, IReadOnlyDictionary<string, string> Headers)
{
    public string Header(string name) => Headers[name.ToLowerInvariant()];

    public JsonNode Json => JsonNode.Parse(Body)!;
}

/// <summary>A minimal Kestrel receiver on a random loopback port that records what it gets and answers what the test scripts.</summary>
public sealed class WebhookReceiver : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly List<ReceivedWebhook> _requests = [];

    private WebhookReceiver(WebApplication app, string url)
    {
        _app = app;
        Url = url;
    }

    /// <summary>Gets the URL of the receiver (<c>http://127.0.0.1:port/hook</c>).</summary>
    public string Url { get; }

    /// <summary>Gets or sets what the receiver answers for each request: status code and body. Runs before the answer is sent.</summary>
    public Func<ReceivedWebhook, (int Status, string Body)> Responder { get; set; } = _ => (200, "ok");

    /// <summary>Gets or sets how long the receiver waits before answering.</summary>
    public TimeSpan Delay { get; set; } = TimeSpan.Zero;

    /// <summary>Gets or sets whether the receiver announces a body, sends part of it and drops the connection (the client then fails while reading the answer).</summary>
    public bool AbortBody { get; set; }

    /// <summary>Gets a snapshot of the requests received so far.</summary>
    public IReadOnlyList<ReceivedWebhook> Requests
    {
        get
        {
            lock (_requests)
            {
                return [.. _requests];
            }
        }
    }

    /// <summary>Always answers with the status code.</summary>
    /// <param name="status">The status code.</param>
    public void AnswerWith(int status) => Responder = _ => (status, "answer " + status);

    /// <summary>Starts a receiver on a random free port.</summary>
    /// <returns>The running receiver.</returns>
    public static async Task<WebhookReceiver> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();
        WebhookReceiver? receiver = null;
        app.Run(async context =>
        {
            using var reader = new StreamReader(context.Request.Body, Encoding.UTF8);
            var body = await reader.ReadToEndAsync();
            var headers = context.Request.Headers.ToDictionary(header => header.Key.ToLowerInvariant(), header => header.Value.ToString());
            var received = new ReceivedWebhook(body, headers);
            lock (receiver!._requests)
            {
                receiver._requests.Add(received);
            }

            if (receiver.Delay > TimeSpan.Zero)
            {
                await Task.Delay(receiver.Delay, context.RequestAborted);
            }

            if (receiver.AbortBody)
            {
                context.Response.StatusCode = 200;
                context.Response.ContentLength = 1000;
                await context.Response.WriteAsync("partial");
                await context.Response.Body.FlushAsync();
                context.Abort();
                return;
            }

            var (status, answer) = receiver.Responder(received);
            context.Response.StatusCode = status;
            await context.Response.WriteAsync(answer);
        });
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        receiver = new WebhookReceiver(app, address.TrimEnd('/') + "/hook");
        return receiver;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
