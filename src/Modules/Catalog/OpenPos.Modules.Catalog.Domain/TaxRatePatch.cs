// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>Partial update of a rate. Unset fields stay as they are.</summary>
/// <param name="Name">The new name, or null to keep it.</param>
/// <param name="Type">The new type, or null to keep it.</param>
/// <param name="Rate">The new rate, or null to keep it.</param>
/// <param name="IsCompound">The new compound flag, or null to keep it.</param>
/// <param name="FiscalCode">The new fiscal code.</param>
/// <param name="ValidFrom">The new first valid day.</param>
/// <param name="ValidTo">The new last valid day.</param>
/// <param name="Status">The new status, or null to keep it.</param>
public sealed record TaxRatePatch(
    string? Name = null,
    TaxRateType? Type = null,
    decimal? Rate = null,
    bool? IsCompound = null,
    Patchable<string?> FiscalCode = default,
    Patchable<DateOnly?> ValidFrom = default,
    Patchable<DateOnly?> ValidTo = default,
    TaxStatus? Status = null);
