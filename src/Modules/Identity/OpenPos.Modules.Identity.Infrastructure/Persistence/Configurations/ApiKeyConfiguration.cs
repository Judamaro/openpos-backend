// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="ApiKey" /> to the table <c>identity.api_keys</c>.</summary>
internal sealed class ApiKeyConfiguration : IEntityTypeConfiguration<ApiKey>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ApiKey> builder)
    {
        builder.ToTable("api_keys");
        builder.HasKey(apiKey => apiKey.Id);
        builder.Ignore(apiKey => apiKey.DomainEvents);
        builder.Ignore(apiKey => apiKey.IsRevoked);
        builder.Property(apiKey => apiKey.Name).IsRequired().HasMaxLength(100);
        builder.Property(apiKey => apiKey.KeyPrefix).IsRequired().HasMaxLength(20);
        builder.Property(apiKey => apiKey.SecretHash).IsRequired().HasMaxLength(64);
        builder.Property(apiKey => apiKey.Scopes)
            .HasColumnType("text[]")
            .HasConversion(
                scopes => scopes.ToArray(),
                values => values.ToList(),
                new ValueComparer<IReadOnlyList<string>>(
                    (left, right) => left!.SequenceEqual(right!),
                    scopes => scopes.Aggregate(0, (hash, item) => HashCode.Combine(hash, item)),
                    scopes => scopes.ToList()));
        builder.HasIndex(apiKey => apiKey.UserId);
        builder.HasOne<User>().WithMany().HasForeignKey(apiKey => apiKey.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
