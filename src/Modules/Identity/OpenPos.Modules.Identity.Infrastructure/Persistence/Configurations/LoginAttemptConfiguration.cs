// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="LoginAttempt" /> to the table <c>identity.login_attempts</c>.</summary>
internal sealed class LoginAttemptConfiguration : IEntityTypeConfiguration<LoginAttempt>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<LoginAttempt> builder)
    {
        builder.ToTable("login_attempts");
        builder.HasKey(loginAttempt => loginAttempt.Id);
        builder.Property(loginAttempt => loginAttempt.Username).IsRequired().HasMaxLength(64);
        builder.Property(loginAttempt => loginAttempt.Ip).IsRequired().HasMaxLength(64);
        builder.HasIndex(loginAttempt => new { loginAttempt.UserId, loginAttempt.AttemptedAt });
        builder.HasIndex(loginAttempt => new { loginAttempt.Ip, loginAttempt.AttemptedAt });
    }
}
