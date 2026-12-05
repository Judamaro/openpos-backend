// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>Helpers of the webhook tests: a loopback receiver, webhooks through the API, and the outbox and the delivery worker driven synchronously.</summary>
public abstract class WebhookTestBase(OpenPosFixture fixture) : CheckoutTestBase(fixture)
{
    protected IWebhookDeliveryProcessor Deliveries => Services.GetRequiredService<IWebhookDeliveryProcessor>();

    protected IntegrationsOptions Options => Services.GetRequiredService<IOptionsMonitor<IntegrationsOptions>>().CurrentValue;

    protected static async Task<HttpResponseMessage> CallAsync(HttpClient client, HttpMethod method, string url, object? body = null, string? ifMatch = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return await client.SendAsync(request);
    }

    protected static async Task<JsonNode> BodyOfAsync(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(expected == response.StatusCode, $"{(int)response.StatusCode}: {text}");
        return JsonNode.Parse(text)!;
    }

    /// <summary>Creates a webhook. The probe event type of the tests is not in the catalog, so it is written straight into the row after creating the webhook for every event.</summary>
    protected async Task<JsonNode> CreateWebhookAsync(HttpClient admin, string url, params string[] eventTypes)
    {
        var types = eventTypes.Length == 0 ? ["sale.completed"] : eventTypes;
        var probe = types.Contains("test.happened");
        var created = await BodyOfAsync(await CallAsync(admin, HttpMethod.Post, "/api/v1/webhooks", new { url, description = "test", event_types = probe ? ["*"] : types }), HttpStatusCode.Created);
        if (probe)
        {
            await ExecuteSqlAsync("UPDATE integrations.webhook_subscriptions SET event_types = @types WHERE id = @id", ("types", types), ("id", WebhookId(created)));
        }

        return created;
    }

    protected static Guid WebhookId(JsonNode webhook) => webhook["id"]!.GetValue<Guid>();

    protected static string Secret(JsonNode webhook) => webhook["secret"]!.GetValue<string>();

    protected async Task<string> ProblemAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await BodyOfAsync(response, expected);
        return body["code"]!.GetValue<string>();
    }

    /// <summary>Dispatches the outbox (which fans events out into deliveries) and sends what is due.</summary>
    protected async Task<int> DrainAsync()
    {
        await Services.GetRequiredService<IOutboxProcessor>().ProcessPendingAsync();
        return await Deliveries.ProcessPendingAsync();
    }

    protected async Task<JsonNode> DeliveriesOfAsync(HttpClient admin, Guid webhookId, string query = "") =>
        await BodyOfAsync(await admin.GetAsync($"/api/v1/webhooks/{webhookId}/deliveries{query}"));

    protected async Task<JsonNode> OnlyDeliveryAsync(HttpClient admin, Guid webhookId)
    {
        var page = await DeliveriesOfAsync(admin, webhookId);
        Assert.Single(page["data"]!.AsArray());
        return page["data"]![0]!;
    }

    /// <summary>Queues a delivery straight into the table (to test ordering and leasing without going through events).</summary>
    protected async Task<Guid> InsertDeliveryAsync(Guid webhookId, string entityKey, DateTimeOffset occurredAt, string status = "PENDING", string eventType = "test.happened")
    {
        var id = Guid.CreateVersion7();
        var eventId = Guid.CreateVersion7();
        await ExecuteSqlAsync(
            """
            INSERT INTO integrations.webhook_deliveries (id, subscription_id, event_id, event_type, entity_key, occurred_at, schema_version, payload, status, attempts, next_attempt_at, created_at)
            VALUES (@id, @sub, @event, @type, @key, @occurred, 1, CAST(@payload AS jsonb), @status, 0, @now, @now)
            """,
            ("id", id),
            ("sub", webhookId),
            ("event", eventId),
            ("type", eventType),
            ("key", entityKey),
            ("occurred", occurredAt),
            ("payload", $"{{\"message\":\"{entityKey}\"}}"),
            ("status", status),
            ("now", Clock.UtcNow));
        return id;
    }

    protected Task<string?> StatusOfAsync(Guid deliveryId) =>
        ScalarAsync<string>("SELECT status FROM integrations.webhook_deliveries WHERE id = @id", ("id", deliveryId));

    protected Task PublishTestEventAsync(string message) =>
        WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new PublishAndAuditCommand(message, Fail: false)));

    /// <summary>The signature of the request, recomputed by the receiver as a customer would (HMAC-SHA256 over timestamp, a dot and the body).</summary>
    protected static string ExpectedSignature(string secret, ReceivedWebhook request) =>
        "v1=" + Convert.ToHexStringLower(System.Security.Cryptography.HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret),
            Encoding.UTF8.GetBytes($"{request.Header("X-POS-Timestamp")}.{request.Body}")));

    /// <summary>Changes an option for the duration of a test step; dispose to restore it.</summary>
    protected IDisposable Override(Action<IntegrationsOptions> change, Action<IntegrationsOptions> restore)
    {
        change(Options);
        return new Restore(() => restore(Options));
    }

    private sealed class Restore(Action action) : IDisposable
    {
        public void Dispose() => action();
    }
}
