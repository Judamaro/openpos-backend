// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Persistence;

/// <summary>Units sold of a variant on a UTC day (voided sales subtracted); the rolling 30-day sum behind <see cref="VariantSalesStat"/> is computed from it (CAT-04 RN-3).</summary>
internal sealed class VariantDailySale
{
    public Guid VariantId { get; set; }

    public DateOnly Day { get; set; }

    public decimal Units { get; set; }
}
