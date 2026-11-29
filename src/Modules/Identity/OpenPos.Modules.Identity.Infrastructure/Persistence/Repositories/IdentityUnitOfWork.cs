// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Persistence.Repositories;

/// <summary>Flushes the tracked changes of the Identity context.</summary>
/// <param name="db">The Identity context.</param>
internal sealed class IdentityUnitOfWork(IdentityDbContext db) : IIdentityUnitOfWork
{
    /// <inheritdoc />
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
