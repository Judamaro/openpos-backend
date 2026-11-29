// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Persistence.Repositories;

/// <summary>Entity Framework Core implementation of <see cref="ISecuritySettingsRepository" />.</summary>
/// <param name="db">The Identity context.</param>
internal sealed class SecuritySettingsRepository(IdentityDbContext db) : ISecuritySettingsRepository
{
    /// <inheritdoc />
    public async Task<SecuritySettings> GetAsync(CancellationToken cancellationToken)
    {
        var settings = await db.SecuritySettings.FirstOrDefaultAsync(cancellationToken);
        if (settings is not null)
        {
            return settings;
        }

        settings = SecuritySettings.CreateDefault();
        db.SecuritySettings.Add(settings);
        return settings;
    }
}
