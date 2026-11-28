// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="PinAttempt" /> to the table <c>identity.pin_attempts</c>.</summary>
internal sealed class PinAttemptConfiguration : IEntityTypeConfiguration<PinAttempt>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<PinAttempt> builder)
    {
        builder.ToTable("pin_attempts");
        builder.HasKey(pinAttempt => pinAttempt.Id);
        builder.Property(pinAttempt => pinAttempt.ScopeKey).IsRequired().HasMaxLength(80);
        builder.HasIndex(pinAttempt => new { pinAttempt.ScopeKey, pinAttempt.AttemptedAt });
    }
}
