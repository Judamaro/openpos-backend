// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Infrastructure.Persistence.Configurations;

/// <summary>Maps <c>fact_projections</c>.</summary>
internal sealed class FactProjectionConfiguration : IEntityTypeConfiguration<FactProjection>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<FactProjection> builder)
    {
        builder.ToTable("fact_projections");
        builder.HasKey(projection => new { projection.SaleId, projection.Kind });
        builder.Property(projection => projection.Kind).HasUpperSnakeConversion(10);
    }
}
