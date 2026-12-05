// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>API-02: the webhook subscriptions, their validation, secrets, audit and the event catalog.</summary>
[Collection(ApiCollection.Name)]
public sealed class WebhookManagementTests(OpenPosFixture fixture) : WebhookTestBase(fixture)
{
    private const string Target = "https://203.0.113.9/hook";

    [Fact]
    public async Task Create_ReturnsTheSecretOnceAndStoresItEncrypted()
    {
        var admin = await CreateAdminClientAsync();

        var response = await CallAsync(admin, HttpMethod.Post, "/api/v1/webhooks", new { url = Target, description = "ERP", event_types = new[] { "sale.completed", "sale.*" } });
        var created = await BodyOfAsync(response, HttpStatusCode.Created);

        Assert.StartsWith("whsec_", Secret(created));
        Assert.Equal("ACTIVE", created["status"]!.GetValue<string>());
        Assert.Equal(0, created["consecutive_failures"]!.GetValue<int>());
        Assert.NotNull(response.Headers.ETag);
        Assert.Equal($"/api/v1/webhooks/{WebhookId(created)}", response.Headers.Location!.OriginalString);

        var read = await BodyOfAsync(await admin.GetAsync($"/api/v1/webhooks/{WebhookId(created)}"));
        Assert.Null(read["secret"]);
        var stored = await ScalarAsync<string>("SELECT secret_encrypted FROM integrations.webhook_subscriptions");
        Assert.DoesNotContain(Secret(created), stored);
        Assert.Equal(Secret(created), Services.GetRequiredService<ISecretProtector>().Unprotect(stored!));
        var audit = await ScalarAsync<string>("SELECT after::text FROM platform.audit_log WHERE action = 'integrations.webhook.created'");
        Assert.NotNull(audit);
        Assert.DoesNotContain("whsec_", audit);
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'webhook.created'"));
    }

    [Fact]
    public async Task Create_WithALoopbackUrlWhenPrivateNetworksAreNotAllowed_Returns422WebhookUrlInvalid()
    {
        var admin = await CreateAdminClientAsync();
        using var _ = Override(options => options.AllowPrivateNetworks = false, options => options.AllowPrivateNetworks = true);

        foreach (var url in new[] { "https://127.0.0.1/hook", "https://10.0.0.8/hook", "https://169.254.169.254/latest", "https://[::1]/hook", "https://[::ffff:192.168.1.1]/hook" })
        {
            var response = await CallAsync(admin, HttpMethod.Post, "/api/v1/webhooks", new { url, event_types = new[] { "sale.completed" } });
            Assert.Equal("WEBHOOK_URL_INVALID", await ProblemAsync(response, HttpStatusCode.UnprocessableEntity));
        }

        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM integrations.webhook_subscriptions"));
    }

    [Theory]
    [InlineData("http://example.com/hook")]
    [InlineData("https://user:secret@example.com/hook")]
    [InlineData("ftp://example.com/hook")]
    [InlineData("not a url")]
    public async Task Create_WithAnUnacceptableUrl_Returns422WebhookUrlInvalid(string url)
    {
        var admin = await CreateAdminClientAsync();
        using var _ = Override(options => options.AllowInsecureHttp = false, options => options.AllowInsecureHttp = true);

        var response = await CallAsync(admin, HttpMethod.Post, "/api/v1/webhooks", new { url, event_types = new[] { "sale.completed" } });

        Assert.Equal("WEBHOOK_URL_INVALID", await ProblemAsync(response, HttpStatusCode.UnprocessableEntity));
    }

    [Fact]
    public async Task Create_WithAnUnknownEventType_Returns422UnknownEventTypeNamingIt()
    {
        var admin = await CreateAdminClientAsync();

        var response = await CallAsync(admin, HttpMethod.Post, "/api/v1/webhooks", new { url = Target, event_types = new[] { "sale.completed", "sale.exploded" } });
        var problem = await BodyOfAsync(response, HttpStatusCode.UnprocessableEntity);

        Assert.Equal("UNKNOWN_EVENT_TYPE", problem["code"]!.GetValue<string>());
        Assert.Equal("sale.exploded", problem["errors"]![0]!["message"]!.GetValue<string>());
        var wildcard = await CallAsync(admin, HttpMethod.Post, "/api/v1/webhooks", new { url = Target, event_types = new[] { "nothing.*" } });
        Assert.Equal("UNKNOWN_EVENT_TYPE", await ProblemAsync(wildcard, HttpStatusCode.UnprocessableEntity));
    }

    [Theory]
    [InlineData("*")]
    [InlineData("sale.*")]
    [InlineData("purchase_order.*")]
    [InlineData("webhook.suspended")]
    public async Task Create_WithAWildcardOrAHandlerlessCatalogType_IsAccepted(string type)
    {
        var admin = await CreateAdminClientAsync();

        await CreateWebhookAsync(admin, Target, type);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task Create_WithTooFewOrTooManyEventTypes_Returns400ValidationFailed(int count)
    {
        var admin = await CreateAdminClientAsync();
        var types = count == 0 ? [] : Enumerable.Repeat("*", 1).Concat(Enumerable.Range(0, count - 1).Select(index => $"sale.completed{index}")).ToArray();

        var response = await CallAsync(admin, HttpMethod.Post, "/api/v1/webhooks", new { url = Target, event_types = types });

        Assert.Equal("VALIDATION_FAILED", await ProblemAsync(response, HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task Create_TheFifty_FirstWebhook_Returns400ValidationFailed()
    {
        var admin = await CreateAdminClientAsync();
        await ExecuteSqlAsync(
            """
            INSERT INTO integrations.webhook_subscriptions (id, url, event_types, secret_encrypted, status, consecutive_failures, created_at, updated_at, version)
            SELECT gen_random_uuid(), 'https://203.0.113.9/h' || n, ARRAY['*'], 'x', 'ACTIVE', 0, now(), now(), 1 FROM generate_series(1, 50) n
            """);

        var response = await CallAsync(admin, HttpMethod.Post, "/api/v1/webhooks", new { url = Target, event_types = new[] { "*" } });

        Assert.Equal("VALIDATION_FAILED", await ProblemAsync(response, HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task Create_WithoutTheSecretsKey_Returns503SecretsKeyNotConfigured()
    {
        var admin = await CreateAdminClientAsync();
        var key = Options.SecretsKey;
        using var _ = Override(options => options.SecretsKey = null, options => options.SecretsKey = key);

        var response = await CallAsync(admin, HttpMethod.Post, "/api/v1/webhooks", new { url = Target, event_types = new[] { "*" } });

        Assert.Equal("SECRETS_KEY_NOT_CONFIGURED", await ProblemAsync(response, HttpStatusCode.ServiceUnavailable));
    }

    [Fact]
    public async Task Webhooks_WithoutThePermission_AreForbidden()
    {
        var cashier = await CreateCashierClientAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.Client.GetAsync("/api/v1/webhooks")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await CallAsync(cashier.Client, HttpMethod.Post, "/api/v1/webhooks", new { url = Target, event_types = new[] { "*" } })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.Client.GetAsync("/api/v1/events/types")).StatusCode);
    }

    [Fact]
    public async Task Patch_RequiresIfMatchAndChangesTheFields()
    {
        var admin = await CreateAdminClientAsync();
        var created = await CreateWebhookAsync(admin, Target, "sale.completed");
        var url = $"/api/v1/webhooks/{WebhookId(created)}";

        Assert.Equal("PRECONDITION_REQUIRED", await ProblemAsync(await CallAsync(admin, HttpMethod.Patch, url, new { description = "x" }), HttpStatusCode.PreconditionRequired));
        var stale = await CallAsync(admin, HttpMethod.Patch, url, new { description = "x" }, "\"99\"");
        Assert.Equal("VERSION_MISMATCH", await ProblemAsync(stale, HttpStatusCode.PreconditionFailed));

        var response = await CallAsync(admin, HttpMethod.Patch, url, new { url = "https://203.0.113.10/new", description = "ERP", event_types = new[] { "customer.*", "sale.voided" } }, "\"1\"");
        var updated = await BodyOfAsync(response);

        Assert.Equal("https://203.0.113.10/new", updated["url"]!.GetValue<string>());
        Assert.Equal("ERP", updated["description"]!.GetValue<string>());
        Assert.Equal(["customer.*", "sale.voided"], updated["event_types"]!.AsArray().Select(type => type!.GetValue<string>()).ToArray());
        Assert.Equal(2, updated["version"]!.GetValue<int>());
        Assert.Equal("\"2\"", response.Headers.ETag!.Tag);
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'integrations.webhook.updated'"));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'webhook.updated'"));
    }

    [Fact]
    public async Task Patch_WithABlockedUrlOrAnUnknownType_IsRejectedAndChangesNothing()
    {
        var admin = await CreateAdminClientAsync();
        var created = await CreateWebhookAsync(admin, Target, "sale.completed");
        var url = $"/api/v1/webhooks/{WebhookId(created)}";
        using var _ = Override(options => options.AllowPrivateNetworks = false, options => options.AllowPrivateNetworks = true);

        var blocked = await CallAsync(admin, HttpMethod.Patch, url, new { url = "https://127.0.0.1/x" }, "\"1\"");
        var unknown = await CallAsync(admin, HttpMethod.Patch, url, new { event_types = new[] { "nope.never" } }, "\"1\"");
        var suspended = await CallAsync(admin, HttpMethod.Patch, url, new { status = "SUSPENDED" }, "\"1\"");

        Assert.Equal("WEBHOOK_URL_INVALID", await ProblemAsync(blocked, HttpStatusCode.UnprocessableEntity));
        Assert.Equal("UNKNOWN_EVENT_TYPE", await ProblemAsync(unknown, HttpStatusCode.UnprocessableEntity));
        Assert.Equal("VALIDATION_FAILED", await ProblemAsync(suspended, HttpStatusCode.BadRequest));
        Assert.Equal(Target, await ScalarAsync<string>("SELECT url FROM integrations.webhook_subscriptions"));
    }

    [Fact]
    public async Task Patch_ReactivatingASuspendedWebhook_ResetsTheCounterAndIsAudited()
    {
        var admin = await CreateAdminClientAsync();
        var created = await CreateWebhookAsync(admin, Target, "sale.completed");
        await ExecuteSqlAsync("UPDATE integrations.webhook_subscriptions SET status = 'SUSPENDED', consecutive_failures = 50");

        var updated = await BodyOfAsync(await CallAsync(admin, HttpMethod.Patch, $"/api/v1/webhooks/{WebhookId(created)}", new { status = "ACTIVE" }, "\"1\""));

        Assert.Equal("ACTIVE", updated["status"]!.GetValue<string>());
        Assert.Equal(0, updated["consecutive_failures"]!.GetValue<int>());
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'integrations.webhook.reactivated'"));
    }

    [Fact]
    public async Task Delete_IsLogicalAndTheWebhookDisappearsFromTheApi()
    {
        var admin = await CreateAdminClientAsync();
        var created = await CreateWebhookAsync(admin, Target, "sale.completed");
        var url = $"/api/v1/webhooks/{WebhookId(created)}";

        var response = await admin.DeleteAsync(url);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(url)).StatusCode);
        Assert.Empty((await BodyOfAsync(await admin.GetAsync("/api/v1/webhooks")))["data"]!.AsArray());
        Assert.NotNull(await ScalarAsync<DateTime?>("SELECT deleted_at FROM integrations.webhook_subscriptions"));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'integrations.webhook.deleted'"));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync(url)).StatusCode);
    }

    [Fact]
    public async Task List_PagesByCursorAndFiltersByStatus()
    {
        var admin = await CreateAdminClientAsync();
        for (var index = 0; index < 3; index++)
        {
            await CreateWebhookAsync(admin, $"https://203.0.113.{index + 1}/hook");
        }

        await ExecuteSqlAsync("UPDATE integrations.webhook_subscriptions SET status = 'DISABLED' WHERE url LIKE '%.1/hook'");

        var first = await BodyOfAsync(await admin.GetAsync("/api/v1/webhooks?limit=2"));
        var second = await BodyOfAsync(await admin.GetAsync($"/api/v1/webhooks?limit=2&cursor={first["next_cursor"]!.GetValue<string>()}"));
        var disabled = await BodyOfAsync(await admin.GetAsync("/api/v1/webhooks?status=DISABLED"));

        Assert.Equal(2, first["data"]!.AsArray().Count);
        Assert.Single(second["data"]!.AsArray());
        Assert.Null(second["next_cursor"]);
        Assert.Single(disabled["data"]!.AsArray());
        Assert.Equal("VALIDATION_FAILED", await ProblemAsync(await admin.GetAsync("/api/v1/webhooks?status=BOGUS"), HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task EventTypes_ListsTheWholeCatalogSortedWithPingAndSchemaVersions()
    {
        var admin = await CreateAdminClientAsync();

        var body = await BodyOfAsync(await admin.GetAsync("/api/v1/events/types"));
        var types = body["data"]!.AsArray().Select(item => item!["type"]!.GetValue<string>()).ToList();

        Assert.Contains("sale.completed", types);
        Assert.Contains("purchase_receipt.posted", types);
        Assert.Contains("webhook.suspended", types); // no handler consumes it, still in the catalog
        Assert.Contains("ping", types);
        Assert.Equal(types.Order(StringComparer.Ordinal).ToList(), types);
        Assert.All(body["data"]!.AsArray(), item => Assert.True(item!["schema_version"]!.GetValue<int>() >= 1));
    }

    [Fact]
    public async Task Catalog_ListsEveryIntegrationEventTypeOfTheContractsAssemblies()
    {
        var catalog = Services.GetRequiredService<IIntegrationEventCatalog>();
        var declared = AppDomain.CurrentDomain.GetAssemblies()
            .Where(assembly => assembly.GetName().Name!.StartsWith("OpenPos.Modules.", StringComparison.Ordinal) && assembly.GetName().Name!.EndsWith(".Contracts", StringComparison.Ordinal))
            .SelectMany(assembly => assembly.GetTypes())
            .Select(type => type.GetCustomAttributes(typeof(IntegrationEventTypeAttribute), false).OfType<IntegrationEventTypeAttribute>().FirstOrDefault())
            .Where(attribute => attribute is not null)
            .Select(attribute => attribute!.Type)
            .ToList();

        Assert.NotEmpty(declared);
        foreach (var type in declared)
        {
            Assert.NotNull(catalog.Find(type));
        }
    }
}
