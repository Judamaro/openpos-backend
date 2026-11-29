// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Persistence.Configurations;

/// <summary>jsonb of the tax profile snapshot of a line (CFG-05 RN-5): the rates in application order, exactly as they were applied.</summary>
internal sealed class TaxProfileSnapshotConverter() : ValueConverter<TaxProfileSnapshot, string>(
    value => ToJson(value),
    text => FromJson(text))
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    internal static string ToJson(TaxProfileSnapshot value) =>
        JsonSerializer.Serialize(
            new SnapshotJson(
                value.ProfileId,
                value.ProfileName,
                value.Source,
                [.. value.Rules.Select((rule, index) => new RuleJson(rule.RateId, rule.Name, rule.Type == TaxRateType.FixedPerUnit ? "FIXED_PER_UNIT" : "PERCENT", rule.Rate, rule.IsCompound, rule.FiscalCode, index + 1))]),
            Options);

    internal static TaxProfileSnapshot FromJson(string text)
    {
        var json = JsonSerializer.Deserialize<SnapshotJson>(text, Options)!;
        return new TaxProfileSnapshot(
            json.ProfileId,
            json.ProfileName,
            json.Source,
            [.. json.Rates.OrderBy(rule => rule.Sequence).Select(rule => new TaxRuleInput(rule.RateId, rule.Name, rule.Type == "FIXED_PER_UNIT" ? TaxRateType.FixedPerUnit : TaxRateType.Percent, rule.Rate, rule.IsCompound, rule.FiscalCode))]);
    }

    /// <summary>The snapshot json.</summary>
    /// <param name="ProfileId">The profile identifier.</param>
    /// <param name="ProfileName">The profile name.</param>
    /// <param name="Source">The source.</param>
    /// <param name="Rates">The rates.</param>
    private sealed record SnapshotJson(Guid? ProfileId, string? ProfileName, string? Source, List<RuleJson> Rates);

    /// <summary>The rule json.</summary>
    /// <param name="RateId">The rate identifier.</param>
    /// <param name="Name">The name.</param>
    /// <param name="Type">The type.</param>
    /// <param name="Rate">The rate.</param>
    /// <param name="IsCompound">Whether it is compound.</param>
    /// <param name="FiscalCode">The fiscal code.</param>
    /// <param name="Sequence">The sequence.</param>
    private sealed record RuleJson(Guid RateId, string Name, string Type, decimal Rate, bool IsCompound, string? FiscalCode, int Sequence);
}
