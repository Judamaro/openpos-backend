// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Catalog.Application.Abstractions;
using OpenPos.Modules.Catalog.Contracts;
using OpenPos.Modules.Catalog.Domain;
using OpenPos.Modules.Organization.Contracts;

namespace OpenPos.Modules.Catalog.Infrastructure.Services;

/// <summary>
/// Effective tax of a product (CFG-05): product, category, ancestors, default; the rates valid on the business-local date of the instant.
/// Implements the public <see cref="ITaxResolver"/> and the application port; joins the caller's transaction through <see cref="IDbSession"/>.
/// </summary>
internal sealed class TaxResolver(IDbSession session, IBusinessSettingsReader settings) : ITaxResolver, ITaxResolutionService
{
    public async Task<ResolvedTaxProfile?> ResolveAsync(Guid variantId, DateTimeOffset instantUtc, CancellationToken cancellationToken = default)
    {
        var productId = await session.ExecuteScalarAsync<Guid?>(
            "SELECT product_id FROM catalog.product_variants WHERE id = @variantId AND deleted_at IS NULL",
            new { variantId },
            cancellationToken);
        return productId is null ? null : (await ResolveForProductAsync(productId.Value, instantUtc, cancellationToken))?.Profile;
    }

    public async Task<EffectiveTaxResult?> ResolveForProductAsync(Guid productId, DateTimeOffset instantUtc, CancellationToken cancellationToken)
    {
        var product = await session.QuerySingleOrDefaultAsync<(Guid? CategoryId, Guid? TaxProfileId)?>(
            "SELECT category_id AS CategoryId, tax_profile_id AS TaxProfileId FROM catalog.products WHERE id = @productId AND deleted_at IS NULL",
            new { productId },
            cancellationToken);
        if (product is null)
        {
            return null;
        }

        var nodes = (await session.QueryAsync<(Guid Id, Guid? ParentId, Guid? TaxProfileId)>(
            "SELECT id AS Id, parent_id AS ParentId, tax_profile_id AS TaxProfileId FROM catalog.categories",
            cancellationToken: cancellationToken)).ToDictionary(n => n.Id, n => new TaxCategoryNode(n.Id, n.ParentId, n.TaxProfileId));
        var defaultId = await session.ExecuteScalarAsync<Guid?>("SELECT id FROM catalog.tax_profiles WHERE is_default LIMIT 1", cancellationToken: cancellationToken);
        var timezone = (await settings.GetAsync(cancellationToken))?.Timezone ?? "UTC";
        var localDate = BusinessCalendar.LocalDate(instantUtc, timezone);

        var resolved = TaxProfileResolution.Resolve(product.Value.TaxProfileId, product.Value.CategoryId, nodes, defaultId);
        if (resolved is null)
        {
            return new EffectiveTaxResult(localDate, null);
        }

        var (profileId, source) = resolved.Value;
        var profileName = await session.ExecuteScalarAsync<string>("SELECT name FROM catalog.tax_profiles WHERE id = @profileId", new { profileId }, cancellationToken) ?? string.Empty;
        var rows = await session.QueryAsync<RateRow>(
            """
            SELECT t.id AS RateId, t.name AS Name, t.type AS Type, t.rate AS Rate, t.is_compound AS IsCompound, t.fiscal_code AS FiscalCode,
                   r.sequence AS Sequence, t.valid_from AS ValidFrom, t.valid_to AS ValidTo
              FROM catalog.tax_profile_rates r JOIN catalog.tax_rates t ON t.id = r.rate_id
             WHERE r.profile_id = @profileId AND t.status = 'ACTIVE'
             ORDER BY r.sequence
            """,
            new { profileId },
            cancellationToken);

        var rates = rows
            .Where(r => new TaxPeriod(ToDate(r.ValidFrom), ToDate(r.ValidTo)).Contains(localDate))
            .Select(r => new ResolvedTaxRate(r.RateId, r.Name, r.Type == "FIXED_PER_UNIT" ? OpenPos.SharedKernel.ValueObjects.TaxRateType.FixedPerUnit : OpenPos.SharedKernel.ValueObjects.TaxRateType.Percent, r.Rate, r.IsCompound, r.FiscalCode, r.Sequence))
            .ToList();
        return new EffectiveTaxResult(localDate, new ResolvedTaxProfile(profileId, profileName, source, rates));
    }

    private static DateOnly? ToDate(DateTime? value) => value is { } v ? DateOnly.FromDateTime(v) : null;

    private sealed class RateRow
    {
        public Guid RateId { get; set; }

        public string Name { get; set; } = string.Empty;

        public string Type { get; set; } = string.Empty;

        public decimal Rate { get; set; }

        public bool IsCompound { get; set; }

        public string? FiscalCode { get; set; }

        public int Sequence { get; set; }

        public DateTime? ValidFrom { get; set; }

        public DateTime? ValidTo { get; set; }
    }
}
