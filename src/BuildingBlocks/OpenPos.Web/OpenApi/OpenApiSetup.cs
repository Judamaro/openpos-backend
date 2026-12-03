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
                    Version = AppVersion.Version,
                    Description = "REST API of OpenPOS. Errors use application/problem+json (RFC 9457) with a stable `code`.",
                    License = new OpenApiLicense { Name = "AGPL-3.0-or-later", Identifier = "AGPL-3.0-or-later" },
                };
                return Task.CompletedTask;
            });
            options.AddOperationTransformer((operation, context, _) =>
            {
                var metadata = context.Description.ActionDescriptor.EndpointMetadata;
                operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();
                var codes = new SortedSet<string>(StringComparer.Ordinal) { ErrorCodes.InternalError, ErrorCodes.MaintenanceMode };

                var permission = metadata.OfType<PermissionRequirementMetadata>().FirstOrDefault();
                if (permission is not null)
                {
                    operation.Extensions["x-permission"] = new JsonNodeExtension(JsonValue.Create(permission.Permission));
                    if (permission.Alternatives is { Count: > 0 } alternatives)
                    {
                        operation.Extensions["x-permission-alternatives"] = new JsonNodeExtension(new JsonArray([.. alternatives.Select(alternative => (JsonNode?)JsonValue.Create(alternative))]));
                    }

                    codes.Add(ErrorCodes.Unauthenticated);
                    codes.Add(ErrorCodes.Forbidden);
                    codes.Add(ErrorCodes.OverrideInvalid);
                    codes.Add(ErrorCodes.TokenStale);
                }
                else if (metadata.OfType<AuthenticatedUserMetadata>().Any())
                {
                    codes.Add(ErrorCodes.Unauthenticated);
                }

                var conditional = metadata.OfType<HandlerPermissionMetadata>().SelectMany(declared => declared.Permissions).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
                if (conditional.Count > 0)
                {
                    operation.Extensions["x-permission-conditional"] = new JsonNodeExtension(new JsonArray([.. conditional.Select(item => (JsonNode?)JsonValue.Create(item))]));
                }

                var idempotent = metadata.OfType<IdempotentEndpointMetadata>().Any();
                var ifMatch = metadata.OfType<RequiresIfMatchMetadata>().Any();
                operation.Extensions["x-accepts-idempotency-key"] = new JsonNodeExtension(JsonValue.Create(idempotent));
                operation.Extensions["x-accepts-if-match"] = new JsonNodeExtension(JsonValue.Create(ifMatch));

                operation.Parameters ??= [];
                if (metadata.OfType<SortableEndpointMetadata>().FirstOrDefault() is { } sortable
                    && operation.Parameters.FirstOrDefault(parameter => parameter.Name == "sort") is OpenApiParameter sortParameter)
                {
                    sortParameter.Description = sortable.Description;
                }

                if (idempotent)
                {
                    operation.Parameters.Add(HeaderParameter("Idempotency-Key", "UUID. Same key and body replays the original response; a different body returns 409 IDEMPOTENCY_CONFLICT."));
                    codes.Add(ErrorCodes.IdempotencyConflict);
                }

                if (ifMatch)
                {
                    operation.Parameters.Add(HeaderParameter("If-Match", "Current version of the resource (ETag). Missing returns 428 PRECONDITION_REQUIRED; stale returns 412 VERSION_MISMATCH.", required: true));
                    codes.Add(ErrorCodes.PreconditionRequired);
                    codes.Add(ErrorCodes.VersionMismatch);
                }

                if (operation.Parameters.Count > 0 || context.Description.ParameterDescriptions.Any(parameter => parameter.Source.Id is "Body" or "Query" or "Path"))
                {
                    codes.Add(ErrorCodes.ValidationFailed);
                }

                if (metadata.OfType<EnableRateLimitingAttribute>().Any() || permission is not null)
                {
                    codes.Add(ErrorCodes.RateLimited);
                }

                foreach (var code in metadata.OfType<ErrorCodesMetadata>().SelectMany(declared => declared.Codes))
                {
                    codes.Add(code);
                }

                operation.Extensions["x-error-codes"] = new JsonNodeExtension(new JsonArray([.. codes.Select(code => (JsonNode?)JsonValue.Create(code))]));
                if (metadata.OfType<DeprecatedEndpointMetadata>().Any())
                {
                    operation.Deprecated = true;
                }

                operation.Responses ??= [];
                foreach (var group in codes.GroupBy(code => ErrorTypeMapping.ToStatusCode(ErrorCodes.TypeOf(code))).OrderBy(group => group.Key))
                {
                    operation.Responses.TryAdd(group.Key.ToString(System.Globalization.CultureInfo.InvariantCulture), new OpenApiResponse
                    {
                        Description = "Problem Details (application/problem+json). Codes: " + string.Join(", ", group),
                    });
                }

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
