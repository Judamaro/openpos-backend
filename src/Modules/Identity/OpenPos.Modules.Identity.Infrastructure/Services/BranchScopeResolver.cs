// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Services;

/// <summary>Dapper implementation of <see cref="IBranchScopeResolver" />: reads <c>user_roles</c> joined with <c>role_permissions</c>.</summary>
/// <param name="session">The database session.</param>
internal sealed class BranchScopeResolver(IDbSession session) : IBranchScopeResolver
{
    /// <inheritdoc />
    public async Task<BranchScope> ResolveAsync(Guid userId, string permission, CancellationToken cancellationToken = default)
    {
        var branches = (await session.QueryAsync<Guid?>(
            """
            SELECT DISTINCT ur.branch_id
              FROM identity.user_roles ur JOIN identity.role_permissions rp ON rp.role_id = ur.role_id
             WHERE ur.user_id = @userId AND rp.permission_code = @permission
            """,
            new { userId, permission },
            cancellationToken)).ToList();
        return branches.Any(branch => branch is null)
            ? BranchScope.Everything
            : new BranchScope(false, [.. branches.Select(branch => branch!.Value)]);
    }
}
