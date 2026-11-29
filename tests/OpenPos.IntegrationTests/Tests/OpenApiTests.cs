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
    public async Task Document_MarksTheEndpointsThatAcceptIdempotencyKeyAndIfMatch()
    {
        var document = await DocumentAsync();
        var checkout = document["paths"]!.AsObject().SelectMany(path => path.Value!.AsObject().Select(operation => operation.Value!)).ToList();

        Assert.Contains(checkout, operation => operation["x-accepts-idempotency-key"]!.GetValue<bool>() && operation["parameters"]!.AsArray().Any(parameter => parameter!["name"]!.GetValue<string>() == "Idempotency-Key"));
        Assert.Contains(checkout, operation => operation["x-accepts-if-match"]!.GetValue<bool>() && operation["parameters"]!.AsArray().Any(parameter => parameter!["name"]!.GetValue<string>() == "If-Match"));
    }
}
