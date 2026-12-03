// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="RateLimitCounter" /> to <c>platform.rate_limit_counters</c>.</summary>
internal sealed class RateLimitCounterConfiguration : IEntityTypeConfiguration<RateLimitCounter>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<RateLimitCounter> builder)
    {
        builder.ToTable("rate_limit_counters");
        builder.HasKey(counter => new { counter.Partition, counter.WindowStart });
        builder.Property(counter => counter.Partition).IsRequired();
    }
}
