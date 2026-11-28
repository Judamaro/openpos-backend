// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Persistence.Repositories;

/// <summary>EF Core implementation of <see cref="ICurrencyRepository"/>.</summary>
/// <param name="db">The module DbContext.</param>
internal sealed class CurrencyRepository(OrganizationDbContext db) : ICurrencyRepository
{
    /// <inheritdoc />
    public Task<bool> ExistsAsync(string code, CancellationToken cancellationToken) =>
        db.Currencies.AnyAsync(currency => currency.Code == code, cancellationToken);
}
