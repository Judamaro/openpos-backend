// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Persistence.Repositories;

/// <summary>Entity Framework Core implementation of <see cref="IApiKeyRepository" />.</summary>
/// <param name="db">The Identity context.</param>
internal sealed class ApiKeyRepository(IdentityDbContext db) : IApiKeyRepository
{
    /// <inheritdoc />
    public void Add(ApiKey key) => db.ApiKeys.Add(key);

    /// <inheritdoc />
    public Task<ApiKey?> GetAsync(Guid id, CancellationToken cancellationToken) => db.ApiKeys.SingleOrDefaultAsync(key => key.Id == id, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<ApiKey>> ListAsync(Guid? userId, CancellationToken cancellationToken) =>
        await db.ApiKeys.AsNoTracking().Where(key => userId == null || key.UserId == userId).OrderByDescending(key => key.CreatedAt).ToListAsync(cancellationToken);
}
