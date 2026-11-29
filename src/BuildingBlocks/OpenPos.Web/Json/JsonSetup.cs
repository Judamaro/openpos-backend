// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Json;

/// <summary>JSON serialization conventions shared by the HTTP layer (spec 0.1).</summary>
public static class JsonSetup
{
    /// <summary>snake_case properties, UPPER_SNAKE enum strings (spec 0.1). Money/quantity decimals opt in with <c>MoneyStringAttribute</c>/<c>QuantityStringAttribute</c>.</summary>
    /// <param name="options">The serializer options to configure.</param>
    public static void Configure(JsonSerializerOptions options)
    {
        options.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
        options.DictionaryKeyPolicy = null;
        options.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
        options.NumberHandling = JsonNumberHandling.Strict;
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper));
    }

    /// <summary>Applies <see cref="Configure"/> to the minimal-API JSON options.</summary>
    /// <param name="services">The service collection to register into.</param>
    /// <returns>The same <paramref name="services"/> for chaining.</returns>
    public static IServiceCollection AddOpenPosJson(this IServiceCollection services) =>
        services.Configure<Microsoft.AspNetCore.Http.Json.JsonOptions>(options => Configure(options.SerializerOptions));
}
