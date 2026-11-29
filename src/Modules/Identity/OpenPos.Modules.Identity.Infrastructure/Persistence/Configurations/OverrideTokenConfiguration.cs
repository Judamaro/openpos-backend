// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="OverrideToken" /> to the table <c>identity.override_tokens</c>.</summary>
internal sealed class OverrideTokenConfiguration : IEntityTypeConfiguration<OverrideToken>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<OverrideToken> builder)
    {
        builder.ToTable("override_tokens");
        builder.HasKey(overrideToken => overrideToken.Id);
        builder.Property(overrideToken => overrideToken.TokenHash).IsRequired().HasMaxLength(64);
        builder.Property(overrideToken => overrideToken.Permission).IsRequired().HasMaxLength(100);
        builder.Property(overrideToken => overrideToken.Context).HasColumnType("jsonb");
        builder.HasIndex(overrideToken => overrideToken.TokenHash).IsUnique();
        builder.HasIndex(overrideToken => overrideToken.ExpiresAt);
    }
}
