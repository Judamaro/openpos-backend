// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Persistence.Repositories;

/// <summary>Entity Framework Core implementation of <see cref="IOverrideTokenRepository" />.</summary>
/// <param name="db">The Identity context.</param>
internal sealed class OverrideTokenRepository(IdentityDbContext db) : IOverrideTokenRepository
{
    /// <inheritdoc />
    public void Add(OverrideToken token) => db.OverrideTokens.Add(token);
}
