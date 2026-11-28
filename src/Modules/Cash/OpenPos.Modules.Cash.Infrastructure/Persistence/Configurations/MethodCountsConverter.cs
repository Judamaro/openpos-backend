// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Infrastructure.Persistence.Configurations;

/// <summary>JSON text of the method counts declared at closing: <c>[{"method_id": "...", "amount": 1000}]</c>.</summary>
internal sealed class MethodCountsConverter() : ValueConverter<IReadOnlyList<MethodCount>, string>(
    value => JsonSerializer.Serialize(value.Select(item => new MethodCountJson(item.MethodId, item.Amount)).ToList(), (JsonSerializerOptions?)null),
    text => FromJson(text))
{
    private static IReadOnlyList<MethodCount> FromJson(string text) =>
        [.. (JsonSerializer.Deserialize<List<MethodCountJson>>(text) ?? []).Select(item => new MethodCount(item.MethodId, item.Amount))];

    private sealed record MethodCountJson(Guid MethodId, decimal Amount);
}
