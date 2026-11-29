// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Services;

/// <summary>Dapper implementation of <see cref="IUserDirectory" />.</summary>
/// <param name="session">The database session.</param>
internal sealed class UserDirectory(IDbSession session) : IUserDirectory
{
    /// <inheritdoc />
    public async Task<UserSummary?> GetAsync(Guid userId, CancellationToken cancellationToken = default) =>
        (await GetManyAsync([userId], cancellationToken)).GetValueOrDefault(userId);

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, UserSummary>> GetManyAsync(IEnumerable<Guid> userIds, CancellationToken cancellationToken = default)
    {
        var ids = userIds.Distinct().ToArray();
        if (ids.Length == 0)
        {
            return new Dictionary<Guid, UserSummary>();
        }

        var rows = await session.QueryAsync<Row>(
            "SELECT id, username, full_name, status FROM identity.users WHERE id = ANY(@ids)",
            new { ids },
            cancellationToken);
        return rows.ToDictionary(row => row.Id, row => new UserSummary(row.Id, row.Username, row.FullName, row.Status != "DISABLED"));
    }

    private sealed class Row
    {
        public Guid Id { get; set; }

        public string Username { get; set; } = string.Empty;

        public string FullName { get; set; } = string.Empty;

        public string Status { get; set; } = string.Empty;
    }
}
