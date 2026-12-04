// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Persistence.Repositories;

/// <summary>Flushes the tracked aggregates and takes the setup lock inside the request transaction.</summary>
/// <param name="db">The module DbContext.</param>
/// <param name="session">The shared database session.</param>
internal sealed class OrganizationUnitOfWork(OrganizationDbContext db, IDbSession session) : IOrganizationUnitOfWork
{
    /// <inheritdoc />
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    /// <inheritdoc />
    public void SetExpectedVersion<TEntity>(TEntity entity, int expectedVersion)
        where TEntity : class, IVersioned =>
        db.SetExpectedVersion(entity, expectedVersion);

    /// <inheritdoc />
    public Task LockSetupAsync(CancellationToken cancellationToken) =>
        session.ExecuteAsync("SELECT pg_advisory_xact_lock(@key)", new { key = SetupLock.Key }, cancellationToken);
}
