// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>API-01: the OpenAPI 3.1 document describes every endpoint with summary, permission, error codes and header support.</summary>
[Collection(ApiCollection.Name)]
public sealed class OpenApiTests(OpenPosFixture fixture) : ApiTestBase(fixture)
{
    private async Task<JsonNode> DocumentAsync()
    {
        await SetSetupCompletedAsync();
        var response = await NewClient().GetAsync("/api/v1/openapi.json");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
    }

    private IEnumerable<RouteEndpoint> ApiEndpoints() =>
        Services.GetServices<EndpointDataSource>().SelectMany(source => source.Endpoints).OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText!.StartsWith("/api/v1/", StringComparison.Ordinal) && !endpoint.RoutePattern.RawText.Contains("/_probe", StringComparison.Ordinal)
                && endpoint.RoutePattern.RawText != "/api/v1/openapi.json");

    [Fact]
    public async Task Document_IsOpenApi31_AndDescribesEveryMappedEndpoint()
    {
        var document = await DocumentAsync();
        Assert.StartsWith("3.1", document["openapi"]!.GetValue<string>());
        var missing = new List<string>();
        foreach (var endpoint in ApiEndpoints())
        {
            var path = System.Text.RegularExpressions.Regex.Replace(endpoint.RoutePattern.RawText!, ":[a-z]+}", "}").TrimEnd('/');
            foreach (var method in endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Where(method => method != "OPTIONS"))
            {
                var operation = document["paths"]?[path]?[method.ToLowerInvariant()];
                if (operation is null)
                {
                    missing.Add($"{method} {path} is not in the document");
                    continue;
                }

                if (string.IsNullOrWhiteSpace(operation["summary"]?.GetValue<string>()))
                {
                    missing.Add($"{method} {path} has no summary");
                }

                if (endpoint.Metadata.GetMetadata<PermissionRequirementMetadata>() is { } permission && operation["x-permission"]?.GetValue<string>() != permission.Permission)
                {
                    missing.Add($"{method} {path} lacks x-permission {permission.Permission}");
                }

                if (operation["x-error-codes"] is not JsonArray { Count: > 0 })
                {
                    missing.Add($"{method} {path} lacks x-error-codes");
                }

                if (operation["x-accepts-idempotency-key"] is null || operation["x-accepts-if-match"] is null)
                {
                    missing.Add($"{method} {path} lacks the idempotency/if-match flags");
                }
            }
        }

        Assert.True(missing.Count == 0, string.Join(Environment.NewLine, missing));
    }

    [Fact]
    public async Task Document_DescribesTheF7Endpoints_WithTheirPermissionsAndErrorCodes()
    {
        var document = await DocumentAsync();

        Assert.Equal("system.backups.manage", document["paths"]!["/api/v1/backups"]!["post"]!["x-permission"]!.GetValue<string>());
        var restore = document["paths"]!["/api/v1/backups/{backupId}/restore"]!["post"]!;
        var codes = restore["x-error-codes"]!.AsArray().Select(code => code!.GetValue<string>()).ToList();
        Assert.All(new[] { "BACKUP_NEWER_THAN_CORE", "BACKUP_CHECKSUM_MISMATCH", "DECRYPTION_FAILED", "BACKUP_IN_PROGRESS", "FORBIDDEN" }, code => Assert.Contains(code, codes));
        Assert.NotNull(restore["responses"]!["409"]);
        Assert.Equal("audit.export", document["paths"]!["/api/v1/audit/export"]!["get"]!["x-permission"]!.GetValue<string>());
        Assert.Equal("system.data.export_all", document["paths"]!["/api/v1/system/export-all"]!["post"]!["x-permission"]!.GetValue<string>());
        Assert.Contains("system.data.export_all", document["paths"]!["/api/v1/exports/{jobId}/download"]!["get"]!["x-permission-alternatives"]!.AsArray().Select(node => node!.GetValue<string>()));
    }

    [Fact]
    public async Task Document_DescribesTheSalesSettingsRead_WithSalesCreateAsAnAlternative()
    {
        var document = await DocumentAsync();

        var operation = OperationOf(document, "GET", "/api/v1/settings/sales");

        Assert.Equal("settings.payments.manage", operation["x-permission"]!.GetValue<string>());
        Assert.Contains("sales.create", operation["x-permission-alternatives"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Null(OperationOf(document, "PATCH", "/api/v1/settings/sales")["x-permission-alternatives"]);
    }

    [Fact]
    public async Task Document_MarksTheEndpointsThatAcceptIdempotencyKeyAndIfMatch()
    {
        var document = await DocumentAsync();
        var checkout = document["paths"]!.AsObject().SelectMany(path => path.Value!.AsObject().Select(operation => operation.Value!)).ToList();

        Assert.Contains(checkout, operation => operation["x-accepts-idempotency-key"]!.GetValue<bool>() && operation["parameters"]!.AsArray().Any(parameter => parameter!["name"]!.GetValue<string>() == "Idempotency-Key"));
        Assert.Contains(checkout, operation => operation["x-accepts-if-match"]!.GetValue<bool>() && operation["parameters"]!.AsArray().Any(parameter => parameter!["name"]!.GetValue<string>() == "If-Match"));
    }

    private static JsonNode OperationOf(JsonNode document, string method, string rawPath)
    {
        var path = System.Text.RegularExpressions.Regex.Replace(rawPath, ":[a-z]+}", "}").TrimEnd('/');
        return document["paths"]?[path]?[method.ToLowerInvariant()] ?? throw new InvalidOperationException($"{method} {path} is not in the document");
    }

    private static bool AcceptsHeader(JsonNode operation, string flag, string header) =>
        operation[flag]!.GetValue<bool>() && operation["parameters"]!.AsArray().Any(parameter => parameter!["name"]!.GetValue<string>() == header);

    [Theory]
    [InlineData("/api/v1/sales/")]
    [InlineData("/api/v1/sales/{id:guid}/complete")]
    [InlineData("/api/v1/sales/{id:guid}/void")]
    [InlineData("/api/v1/cash-sessions/")]
    [InlineData("/api/v1/cash-sessions/{id:guid}/movements")]
    [InlineData("/api/v1/cash-movements/{id:guid}/reverse")]
    [InlineData("/api/v1/stock-adjustments/")]
    [InlineData("/api/v1/stock-adjustments/{id:guid}/post")]
    [InlineData("/api/v1/stock-adjustments/{id:guid}/reverse")]
    [InlineData("/api/v1/imports/initial-stock")]
    public async Task Document_MarksEveryBusinessDocumentPostAsAcceptingIdempotencyKey(string route)
    {
        var document = await DocumentAsync();

        var operation = OperationOf(document, "POST", route.TrimEnd('/'));

        Assert.True(AcceptsHeader(operation, "x-accepts-idempotency-key", "Idempotency-Key"), route);
        Assert.Contains("IDEMPOTENCY_CONFLICT", operation["x-error-codes"]!.AsArray().Select(code => code!.GetValue<string>()));
    }

    [Fact]
    public async Task Document_MarksEveryPutAndPatchAsRequiringIfMatchExceptTheLogoUpload()
    {
        var document = await DocumentAsync();
        var checkedOperations = 0;
        var withoutIfMatch = new List<string>();

        foreach (var endpoint in ApiEndpoints())
        {
            foreach (var method in endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Where(method => method is "PUT" or "PATCH"))
            {
                var operation = OperationOf(document, method, endpoint.RoutePattern.RawText!);
                checkedOperations++;
                if (!AcceptsHeader(operation, "x-accepts-if-match", "If-Match"))
                {
                    withoutIfMatch.Add($"{method} {endpoint.RoutePattern.RawText}");
                }
            }
        }

        Assert.True(checkedOperations >= 20, $"only {checkedOperations} PUT/PATCH operations found");
        // Count lines are recorded by several people in parallel (INV-04): the count row is locked instead of versioned.
        // Supplier products are an upsert collection serialized by per-variant advisory locks (COM-01), not a versioned row.
        // The sales settings are one row of two independent knobs that is created on first use; PATCH sends only what changes and the last writer wins (PAG-03).
        // The loyalty program settings are one row like the sales settings (CLI-03).
        Assert.Equal(["PATCH /api/v1/settings/loyalty", "PATCH /api/v1/settings/sales", "PUT /api/v1/settings/business/logo", "PUT /api/v1/stock-counts/{id:guid}/lines", "PUT /api/v1/suppliers/{id:guid}/products"], withoutIfMatch);
    }

    [Fact]
    public async Task Document_ListsTheHandlerEvaluatedPermissionsAsConditional()
    {
        var document = await DocumentAsync();

        string[] Conditional(string method, string path) => OperationOf(document, method, path)["x-permission-conditional"]!.AsArray().Select(node => node!.GetValue<string>()).ToArray();

        Assert.Equal("sales.create", OperationOf(document, "POST", "/api/v1/sales/{id:guid}/void")["x-permission"]!.GetValue<string>());
        Assert.Contains("sales.void", Conditional("POST", "/api/v1/sales/{id:guid}/void"));
        Assert.Contains("sales.void.closed_session", Conditional("POST", "/api/v1/sales/{id:guid}/void"));
        Assert.Contains("sales.receipt.reprint", Conditional("POST", "/api/v1/sales/{id:guid}/reprint"));
        Assert.Contains("sales.price.override", Conditional("PATCH", "/api/v1/sales/{id:guid}/lines/{lineId:guid}"));
        Assert.Contains("sales.discount.apply_above_limit", Conditional("PUT", "/api/v1/sales/{id:guid}/discount"));
        Assert.Contains("cash.movement.approve", Conditional("POST", "/api/v1/cash-sessions/{id:guid}/movements"));
        Assert.Contains("cash.difference.approve", Conditional("POST", "/api/v1/cash-sessions/{id:guid}/close"));
        Assert.Contains("inventory.adjust.approve", Conditional("POST", "/api/v1/stock-adjustments/{id:guid}/post"));
        Assert.Contains("reports.cash.read", Conditional("GET", "/api/v1/reports/cash-differences"));
        Assert.Null(OperationOf(document, "GET", "/api/v1/sales/{id:guid}")["x-permission-conditional"]);
    }

    [Theory]
    [InlineData("GET", "/api/v1/settings/sync", "settings.branches.manage", new string[0])]
    [InlineData("PATCH", "/api/v1/settings/sync", "settings.branches.manage", new[] { "VALIDATION_FAILED" })]
    public async Task Document_DescribesTheSyncSettingsEndpoints_WithTheirPermissionAndErrorCodes(string method, string route, string permission, string[] errorCodes)
    {
        var document = await DocumentAsync();

        var operation = OperationOf(document, method, route);

        Assert.Equal(permission, operation["x-permission"]!.GetValue<string>());
        var codes = operation["x-error-codes"]?.AsArray().Select(code => code!.GetValue<string>()).ToList() ?? [];
        Assert.All(errorCodes, code => Assert.Contains(code, codes));
    }

    [Theory]
    [InlineData("POST", "/api/v1/terminals/current/ticket-blocks", new[] { "TICKET_BLOCK_LIMIT", "UNAUTHENTICATED" })]
    [InlineData("GET", "/api/v1/terminals/current/offline-bundle", new[] { "SYNC_SIGNING_KEY_NOT_CONFIGURED", "UNAUTHENTICATED" })]
    [InlineData("GET", "/api/v1/sync/bundle-key", new[] { "SYNC_SIGNING_KEY_NOT_CONFIGURED" })]
    [InlineData("POST", "/api/v1/sync/push", new[] { "VALIDATION_FAILED", "TERMINAL_MISMATCH", "UNAUTHENTICATED" })]
    [InlineData("GET", "/api/v1/sync/pull", new[] { "VALIDATION_FAILED", "UNAUTHENTICATED" })]
    [InlineData("GET", "/api/v1/health", new string[0])]
    public async Task Document_DescribesThePublicOfflineEndpoints_WithTheirErrorCodes(string method, string route, string[] errorCodes)
    {
        var document = await DocumentAsync();

        var operation = OperationOf(document, method, route);

        Assert.Null(operation["x-permission"]);
        var codes = operation["x-error-codes"]?.AsArray().Select(code => code!.GetValue<string>()).ToList() ?? [];
        Assert.All(errorCodes, code => Assert.Contains(code, codes));
    }

    [Theory]
    [InlineData("POST", "/api/v1/webhooks", "integrations.webhooks.manage", new[] { "WEBHOOK_URL_INVALID", "UNKNOWN_EVENT_TYPE", "SECRETS_KEY_NOT_CONFIGURED" })]
    [InlineData("PATCH", "/api/v1/webhooks/{id}", "integrations.webhooks.manage", new[] { "WEBHOOK_URL_INVALID", "UNKNOWN_EVENT_TYPE", "PLUGIN_OWNED" })]
    [InlineData("DELETE", "/api/v1/webhooks/{id}", "integrations.webhooks.manage", new[] { "PLUGIN_OWNED" })]
    [InlineData("POST", "/api/v1/webhooks/{id}/rotate-secret", "integrations.webhooks.manage", new[] { "SECRETS_KEY_NOT_CONFIGURED", "PLUGIN_OWNED" })]
    [InlineData("POST", "/api/v1/webhooks/{id}/test", "integrations.webhooks.manage", new[] { "WEBHOOK_NOT_ACTIVE" })]
    [InlineData("POST", "/api/v1/webhook-deliveries/{id}/redeliver", "integrations.webhooks.manage", new[] { "DELIVERY_IN_PROGRESS", "WEBHOOK_NOT_ACTIVE" })]
    [InlineData("GET", "/api/v1/events/types", "integrations.webhooks.manage", new[] { "FORBIDDEN" })]
    [InlineData("POST", "/api/v1/plugins", "plugins.manage", new[] { "PLUGIN_SIGNATURE_INVALID", "PLUGIN_INCOMPATIBLE", "PLUGIN_ALREADY_INSTALLED", "PLUGIN_PERMISSION_DENIED", "WEBHOOK_URL_INVALID", "PROVIDER_UNAVAILABLE" })]
    [InlineData("POST", "/api/v1/plugins/{id}/upgrade", "plugins.manage", new[] { "PLUGIN_SIGNATURE_INVALID", "PLUGIN_INCOMPATIBLE", "PLUGIN_SETTINGS_INVALID", "PLUGIN_PERMISSION_DENIED" })]
    [InlineData("PUT", "/api/v1/plugins/{id}/settings", "plugins.manage", new[] { "PLUGIN_SETTINGS_INVALID", "SECRETS_KEY_NOT_CONFIGURED" })]
    [InlineData("POST", "/api/v1/plugins/{id}/ping", "plugins.manage", new[] { "INVALID_STATE" })]
    [InlineData("GET", "/api/v1/plugins/registry", "plugins.manage", new[] { "PROVIDER_UNAVAILABLE" })]
    [InlineData("POST", "/api/v1/plugins/registry-sources", "plugins.manage", new[] { "WEBHOOK_URL_INVALID" })]
    public async Task Document_DescribesTheIntegrationsEndpoints_WithTheirPermissionAndErrorCodes(string method, string route, string permission, string[] errorCodes)
    {
        var document = await DocumentAsync();

        var operation = OperationOf(document, method, route);

        Assert.Equal(permission, operation["x-permission"]!.GetValue<string>());
        var codes = operation["x-error-codes"]!.AsArray().Select(code => code!.GetValue<string>()).ToList();
        Assert.All(errorCodes, code => Assert.Contains(code, codes));
    }

    [Theory]
    [InlineData("GET", "/api/v1/sync/conflicts", "sync.conflicts.resolve", new[] { "VALIDATION_FAILED" })]
    [InlineData("GET", "/api/v1/sync/conflicts/{id:guid}", "sync.conflicts.resolve", new[] { "NOT_FOUND" })]
    [InlineData("POST", "/api/v1/sync/conflicts/{id:guid}/resolve", "sync.conflicts.resolve", new[] { "VALIDATION_FAILED", "NOT_FOUND", "RESOLUTION_NOT_ALLOWED", "CONFLICT_ALREADY_RESOLVED", "MERGE_NOT_ALLOWED", "PHONE_TAKEN" })]
    [InlineData("GET", "/api/v1/branches/sync-status", "reports.sales.read", new string[0])]
    [InlineData("GET", "/api/v1/reports/sales", "reports.sales.read", new[] { "VALIDATION_FAILED", "FORBIDDEN" })]
    [InlineData("GET", "/api/v1/reports/payments", "reports.sales.read", new[] { "VALIDATION_FAILED", "FORBIDDEN" })]
    [InlineData("GET", "/api/v1/reports/margin", "reports.margin.read", new[] { "VALIDATION_FAILED", "FORBIDDEN" })]
    [InlineData("GET", "/api/v1/reports/inventory-valuation", "reports.inventory.read", new[] { "VALIDATION_FAILED", "FORBIDDEN" })]
    [InlineData("GET", "/api/v1/dashboard", "reports.dashboard.read", new[] { "VALIDATION_FAILED", "FORBIDDEN" })]
    public async Task Document_DescribesTheConflictInboxAndTheConsolidatedReports_WithTheirPermissionAndErrorCodes(string method, string route, string permission, string[] errorCodes)
    {
        var document = await DocumentAsync();

        var operation = OperationOf(document, method, route);

        Assert.Equal(permission, operation["x-permission"]!.GetValue<string>());
        Assert.False(string.IsNullOrWhiteSpace(operation["summary"]?.GetValue<string>()));
        var codes = operation["x-error-codes"]?.AsArray().Select(code => code!.GetValue<string>()).ToList() ?? [];
        Assert.All(errorCodes, code => Assert.Contains(code, codes));
    }

    [Theory]
    [InlineData("/api/v1/reports/sales")]
    [InlineData("/api/v1/reports/payments")]
    [InlineData("/api/v1/reports/margin")]
    [InlineData("/api/v1/reports/inventory-valuation")]
    [InlineData("/api/v1/dashboard")]
    public async Task Document_SaysThatTheReportsTakeARepeatedBranchIdAndAnswerIncomplete(string route)
    {
        var document = await DocumentAsync();

        var summary = OperationOf(document, "GET", route)["summary"]!.GetValue<string>();

        Assert.Contains("branch_id may be repeated or all", summary);
        Assert.Contains("incomplete", summary);
    }

    [Fact]
    public async Task Document_DescribesTheHeartbeatErrors_AndEveryOfflineOperationHasASummary()
    {
        var document = await DocumentAsync();

        var heartbeat = OperationOf(document, "POST", "/api/v1/terminals/current/heartbeat");

        Assert.Contains("UNAUTHENTICATED", heartbeat["x-error-codes"]!.AsArray().Select(code => code!.GetValue<string>()));
        Assert.Contains("clock_skew_ms", heartbeat["summary"]!.GetValue<string>());
        foreach (var (method, route) in new[] { ("GET", "/api/v1/health"), ("POST", "/api/v1/terminals/current/ticket-blocks"), ("GET", "/api/v1/terminals/current/offline-bundle"), ("GET", "/api/v1/sync/bundle-key"), ("POST", "/api/v1/sync/push"), ("GET", "/api/v1/sync/pull") })
        {
            Assert.False(string.IsNullOrWhiteSpace(OperationOf(document, method, route)["summary"]?.GetValue<string>()), $"{method} {route} has no summary");
        }
    }
}
