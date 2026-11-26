// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Modules.Catalog.Domain;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Json;
using OpenPos.SharedKernel.ValueObjects;

namespace OpenPos.Modules.Catalog.Application.Taxes;

public sealed record TaxRateDto(
    Guid Id,
    string Name,
    TaxRateType Type,
    [property: RateString] decimal Rate,
    bool IsCompound,
    string? FiscalCode,
    DateOnly? ValidFrom,
    DateOnly? ValidTo,
    TaxStatus Status,
    int Version) : IVersioned
{
    public static TaxRateDto From(TaxRate r) => new(r.Id, r.Name, r.Type, r.Rate, r.IsCompound, r.FiscalCode, r.ValidFrom, r.ValidTo, r.Status, r.Version);
}

public sealed record TaxProfileRateDto(Guid RateId, string Name, int Sequence, TaxRateType Type, [property: RateString] decimal Rate, bool IsCompound, string? FiscalCode);

public sealed record TaxProfileDto(Guid Id, string Name, bool IsDefault, TaxStatus Status, IReadOnlyList<TaxProfileRateDto> Rates, int Version) : IVersioned
{
    public static TaxProfileDto From(TaxProfile p, IReadOnlyDictionary<Guid, TaxRate> rates) => new(
        p.Id,
        p.Name,
        p.IsDefault,
        p.Status,
        [.. p.Rates.OrderBy(r => r.Sequence).Where(r => rates.ContainsKey(r.RateId)).Select(r =>
        {
            var rate = rates[r.RateId];
            return new TaxProfileRateDto(rate.Id, rate.Name, r.Sequence, rate.Type, rate.Rate, rate.IsCompound, rate.FiscalCode);
        })],
        p.Version);
}

public sealed record TaxTemplateImportDto(string Template, int RatesCreated, int ProfilesCreated, int Skipped, Guid? DefaultProfileId);

public sealed record EffectiveTaxRateDto(Guid RateId, string Name, TaxRateType Type, [property: RateString] decimal Rate, bool IsCompound, string? FiscalCode, int Sequence);

public sealed record EffectiveTaxDto(
    Guid ProductId,
    DateTimeOffset At,
    DateOnly LocalDate,
    Guid? ProfileId,
    string? ProfileName,
    TaxSource? Source,
    IReadOnlyList<EffectiveTaxRateDto> Rates);
