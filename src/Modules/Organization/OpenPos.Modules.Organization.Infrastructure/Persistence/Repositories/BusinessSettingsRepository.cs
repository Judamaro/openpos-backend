// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Persistence.Repositories;

/// <summary>EF Core implementation of <see cref="IBusinessSettingsRepository"/>.</summary>
/// <param name="db">The module DbContext.</param>
internal sealed class BusinessSettingsRepository(OrganizationDbContext db) : IBusinessSettingsRepository
{
    /// <inheritdoc />
    public Task<BusinessSettings?> GetAsync(CancellationToken cancellationToken) => db.BusinessSettings.SingleOrDefaultAsync(cancellationToken);

    /// <inheritdoc />
    public void Add(BusinessSettings settings) => db.BusinessSettings.Add(settings);
}
