// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="SecuritySettings" /> to the table <c>identity.security_settings</c>.</summary>
internal sealed class SecuritySettingsConfiguration : IEntityTypeConfiguration<SecuritySettings>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SecuritySettings> builder)
    {
        builder.ToTable("security_settings");
        builder.HasKey(securitySettings => securitySettings.Id);
        builder.Ignore(securitySettings => securitySettings.DomainEvents);
        builder.Ignore(securitySettings => securitySettings.LockoutWindow);
        builder.Ignore(securitySettings => securitySettings.LockoutDuration);
    }
}
