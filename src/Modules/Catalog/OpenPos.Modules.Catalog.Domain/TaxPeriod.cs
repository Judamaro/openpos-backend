// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>
/// Validity of a tax rate as business-local calendar dates, both ends inclusive; a null end is open. A rate "valid until 2026-12-31" and
/// another "from 2027-01-01" do not overlap.
/// </summary>
/// <param name="From">The first valid day, or null when open.</param>
/// <param name="To">The last valid day, or null when open.</param>
public readonly record struct TaxPeriod(DateOnly? From, DateOnly? To)
{
    /// <summary>Creates a period, rejecting an inverted one.</summary>
    /// <param name="from">The first valid day, or null when open.</param>
    /// <param name="to">The last valid day, or null when open.</param>
    /// <returns>The period, or the period-inverted error.</returns>
    public static Result<TaxPeriod> Create(DateOnly? from, DateOnly? to) =>
        from is { } start && to is { } end && end < start
            ? TaxRateErrors.PeriodInverted()
            : new TaxPeriod(from, to);

    /// <summary>Tells whether a day is inside the period.</summary>
    /// <param name="date">The business-local date.</param>
    /// <returns>True when the date is inside the period.</returns>
    public bool Contains(DateOnly date) => (From is null || From <= date) && (To is null || date <= To);

    /// <summary>Tells whether two periods share at least one day.</summary>
    /// <param name="other">The other period.</param>
    /// <returns>True when the periods overlap.</returns>
    public bool Overlaps(TaxPeriod other) =>
        (From is null || other.To is null || From <= other.To) && (other.From is null || To is null || other.From <= To);
}
