// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.OpenApi;

/// <summary>OpenAPI document configuration of the API (API-01).</summary>
public static class OpenApiSetup
{
    /// <summary>Name of the OpenAPI document.</summary>
    public const string DocumentName = "v1";

    /// <summary>Route that serves the OpenAPI document.</summary>
    public const string DocumentPath = "/api/v1/openapi.json";

    /// <summary>OpenAPI 3.1 document with <c>x-permission</c>, idempotency/If-Match headers and the Problem Details default response (API-01).</summary>
    /// <param name="services">The service collection to register into.</param>
    /// <returns>The same <paramref name="services"/> for chaining.</returns>
    public static IServiceCollection AddOpenPosOpenApi(this IServiceCollection services) =>
        services.AddOpenApi(DocumentName, options =>
        {
            options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_1;
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info = new OpenApiInfo
                {
                    Title = "OpenPOS API",
                    Version = "v1",
                    Description = "REST API of OpenPOS. Errors use application/problem+json (RFC 9457) with a stable `code`.",
                    License = new OpenApiLicense { Name = "AGPL-3.0-or-later", Identifier = "AGPL-3.0-or-later" },
                };
                return Task.CompletedTask;
            });
            options.AddOperationTransformer((operation, context, _) =>
            {
                var metadata = context.Description.ActionDescriptor.EndpointMetadata;
                operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();

                var permission = metadata.OfType<PermissionRequirementMetadata>().FirstOrDefault();
                if (permission is not null)
                {
                    operation.Extensions["x-permission"] = new JsonNodeExtension(JsonValue.Create(permission.Permission));
                }

                operation.Parameters ??= [];
                if (metadata.OfType<IdempotentEndpointMetadata>().Any())
                {
                    operation.Parameters.Add(HeaderParameter("Idempotency-Key", "UUID. Same key and body replays the original response; a different body returns 409 IDEMPOTENCY_CONFLICT."));
                }

                if (metadata.OfType<RequiresIfMatchMetadata>().Any())
                {
                    operation.Parameters.Add(HeaderParameter("If-Match", "Current version of the resource (ETag). Missing returns 428 PRECONDITION_REQUIRED; stale returns 412 VERSION_MISMATCH.", required: true));
                }

                operation.Responses ??= [];
                operation.Responses.TryAdd("default", new OpenApiResponse
                {
                    Description = "Problem Details (RFC 9457) with a stable `code` and optional `errors[]`.",
                });
                return Task.CompletedTask;
            });
        });

    private static OpenApiParameter HeaderParameter(string name, string description, bool required = false) => new()
    {
        Name = name,
        In = ParameterLocation.Header,
        Required = required,
        Description = description,
        Schema = new OpenApiSchema { Type = JsonSchemaType.String },
    };
}
