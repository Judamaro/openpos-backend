// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Persistence.Configurations;

/// <summary>Maps <c>customer_stats</c>.</summary>
internal sealed class CustomerStatsConfiguration : IEntityTypeConfiguration<CustomerStats>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<CustomerStats> builder)
    {
        builder.ToTable("customer_stats");
        builder.HasKey(stats => stats.CustomerId);
        builder.Property(stats => stats.CustomerId).ValueGeneratedNever();
        builder.Property(stats => stats.TotalSpent).HasColumnType("numeric(19,4)");
        builder.Property(stats => stats.AvgTicket).HasColumnType("numeric(19,4)");
        builder.Property(stats => stats.Currency).HasMaxLength(10);
    }
}
