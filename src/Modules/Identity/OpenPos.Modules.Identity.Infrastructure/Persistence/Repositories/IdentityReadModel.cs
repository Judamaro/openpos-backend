// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Persistence.Repositories;

/// <summary>Dapper read side of users, roles, permissions and cashiers. Reads join the caller's transaction.</summary>
/// <param name="session">The database session.</param>
/// <param name="clock">The clock, used to tell an expired lock from an active one.</param>
internal sealed class IdentityReadModel(IDbSession session, IClock clock) : IIdentityReadModel
{
    /// <summary>The sorts of <c>GET /users</c>: username (default), full name or creation time.</summary>
    public static readonly SortDefinition<UserRow> UserSort = new(
        [
            new("username", "u.username", SortType.Text, row => row.Username),
            new("full_name", "u.full_name", SortType.Text, row => row.FullName),
            new("created_at", "u.created_at", SortType.Timestamp, row => row.CreatedAt),
        ],
        new("id", "u.id", SortType.Guid, row => row.Id),
        "username");

    private const string UserSelect =
        """
        SELECT u.id, u.username, u.full_name, u.email, u.avatar_url, u.status, u.is_service_account, u.must_change_password,
               (u.pin_hash IS NOT NULL) AS has_pin, u.last_login_at, u.locked_until, u.created_at, u.version
          FROM identity.users u
        """;

    /// <inheritdoc />
    public async Task<UserDto?> GetUserAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await session.QuerySingleOrDefaultAsync<UserRow>(UserSelect + " WHERE u.id = @id", new { id }, cancellationToken);
        return row is null ? null : (await Hydrate([row], cancellationToken))[0];
    }

    /// <inheritdoc />
    public async Task<Result<CursorPage<UserDto>>> SearchUsersAsync(string? query, UserStatus? status, int limit, string? cursor, string? sort, CancellationToken cancellationToken)
    {
        Result<SortPlan<UserRow>> planned = UserSort.Prepare(sort, cursor);
        if (planned.IsFailure)
        {
            return planned.Error;
        }

        var plan = planned.Value;
        var pattern = string.IsNullOrWhiteSpace(query) ? null : "%" + query.Trim().Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
        var statusText = status is null ? null : new UpperSnakeEnumConverter<UserStatus>().ConvertToProvider(status.Value) as string;
        var parameters = new DynamicParameters(new { pattern, status = statusText, take = limit + 1 });
        parameters.AddDynamicParams(plan.Keyset.Parameters);

        var rows = (await session.QueryAsync<UserRow>(
            UserSelect +
            $"""
             WHERE {plan.Keyset.Sql}
               AND (@pattern::text IS NULL OR u.username ILIKE @pattern OR u.full_name ILIKE @pattern)
               AND (@status::text IS NULL OR u.status = @status)
             ORDER BY {plan.OrderBy}
             LIMIT @take
            """,
            parameters,
            cancellationToken)).ToList();

        var hasMore = rows.Count > limit;
        var page = rows.Take(limit).ToList();
        var users = await Hydrate(page, cancellationToken);
        return new CursorPage<UserDto>(users, hasMore ? plan.EncodeCursor(page[^1]) : null);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<CashierDto>> ListCashiersAsync(Guid branchId, CancellationToken cancellationToken) =>
        (await session.QueryAsync<CashierRow>(
            """
            SELECT u.id, u.username, u.full_name, u.avatar_url
              FROM identity.users u
             WHERE u.status <> 'DISABLED' AND NOT u.is_service_account AND u.pin_hash IS NOT NULL
               AND EXISTS (SELECT 1 FROM identity.user_roles ur WHERE ur.user_id = u.id AND (ur.branch_id IS NULL OR ur.branch_id = @branchId))
             ORDER BY u.full_name, u.username
            """,
            new { branchId },
            cancellationToken)).Select(row => new CashierDto(row.Id, row.Username, row.FullName, row.AvatarUrl)).ToList();

    /// <inheritdoc />
    public async Task<RoleDto?> GetRoleAsync(Guid id, CancellationToken cancellationToken) =>
        (await LoadRoles(id, cancellationToken)).FirstOrDefault();

    /// <inheritdoc />
    public Task<IReadOnlyList<RoleDto>> ListRolesAsync(CancellationToken cancellationToken) => LoadRoles(null, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<PermissionDto>> ListPermissionsAsync(CancellationToken cancellationToken) =>
        (await session.QueryAsync<PermissionRow>(
            "SELECT code, module, description, is_sensitive FROM identity.permissions ORDER BY module, code",
            cancellationToken: cancellationToken)).Select(row => new PermissionDto(row.Code, row.Module, row.Description, row.IsSensitive)).ToList();

    private async Task<IReadOnlyList<RoleDto>> LoadRoles(Guid? id, CancellationToken cancellationToken)
    {
        var roles = (await session.QueryAsync<RoleRow>(
            """
            SELECT r.id, r.code, r.name, r.is_system, r.limits::text AS limits, r.version,
                   (SELECT count(DISTINCT ur.user_id)::int FROM identity.user_roles ur WHERE ur.role_id = r.id) AS user_count
              FROM identity.roles r
             WHERE (@id::uuid IS NULL OR r.id = @id)
             ORDER BY r.is_system DESC, r.code
            """,
            new { id },
            cancellationToken)).ToList();
        var permissions = (await session.QueryAsync<RolePermissionRow>(
            "SELECT role_id, permission_code FROM identity.role_permissions WHERE role_id = ANY(@ids) ORDER BY permission_code",
            new { ids = roles.Select(role => role.Id).ToArray() },
            cancellationToken)).ToLookup(row => row.RoleId, row => row.PermissionCode);

        return roles
            .Select(role => new RoleDto(
                role.Id,
                role.Code,
                role.Name,
                role.IsSystem,
                JsonSerializer.Deserialize<RoleLimitValues>(role.Limits) ?? RoleLimitValues.Unlimited,
                permissions[role.Id].ToList(),
                role.UserCount,
                role.Version))
            .ToList();
    }

    private async Task<IReadOnlyList<UserDto>> Hydrate(IReadOnlyList<UserRow> rows, CancellationToken cancellationToken)
    {
        var assignments = (await session.QueryAsync<AssignmentRow>(
            """
            SELECT ur.user_id, ur.role_id, r.code AS role_code, ur.branch_id
              FROM identity.user_roles ur JOIN identity.roles r ON r.id = ur.role_id
             WHERE ur.user_id = ANY(@ids)
             ORDER BY r.code, ur.branch_id NULLS FIRST
            """,
            new { ids = rows.Select(row => row.Id).ToArray() },
            cancellationToken)).ToLookup(assignment => assignment.UserId);

        var now = clock.UtcNow;
        return rows.Select(row =>
        {
            var lockedUntil = row.LockedUntil is { } locked ? new DateTimeOffset(DateTime.SpecifyKind(locked, DateTimeKind.Utc)) : (DateTimeOffset?)null;
            var status = row.Status switch
            {
                "DISABLED" => UserStatus.Disabled,
                "LOCKED" when lockedUntil is { } until && until > now => UserStatus.Locked,
                _ => UserStatus.Active,
            };
            return new UserDto(
                row.Id,
                row.Username,
                row.FullName,
                row.Email,
                row.AvatarUrl,
                status,
                row.IsServiceAccount,
                row.MustChangePassword,
                row.HasPin,
                row.LastLoginAt is { } login ? new DateTimeOffset(DateTime.SpecifyKind(login, DateTimeKind.Utc)) : null,
                status == UserStatus.Locked ? lockedUntil : null,
                assignments[row.Id].Select(assignment => new RoleAssignmentDto(assignment.RoleId, assignment.RoleCode, assignment.BranchId)).ToList(),
                row.Version);
        }).ToList();
    }

    internal sealed class UserRow
    {
        public Guid Id { get; set; }

        public string Username { get; set; } = string.Empty;

        public string FullName { get; set; } = string.Empty;

        public string? Email { get; set; }

        public string? AvatarUrl { get; set; }

        public string Status { get; set; } = string.Empty;

        public bool IsServiceAccount { get; set; }

        public bool MustChangePassword { get; set; }

        public bool HasPin { get; set; }

        public DateTime? LastLoginAt { get; set; }

        public DateTime? LockedUntil { get; set; }

        public DateTime CreatedAt { get; set; }

        public int Version { get; set; }
    }

    private sealed class AssignmentRow
    {
        public Guid UserId { get; set; }

        public Guid RoleId { get; set; }

        public string RoleCode { get; set; } = string.Empty;

        public Guid? BranchId { get; set; }
    }

    private sealed class CashierRow
    {
        public Guid Id { get; set; }

        public string Username { get; set; } = string.Empty;

        public string FullName { get; set; } = string.Empty;

        public string? AvatarUrl { get; set; }
    }

    private sealed class RoleRow
    {
        public Guid Id { get; set; }

        public string Code { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public bool IsSystem { get; set; }

        public string Limits { get; set; } = "{}";

        public int Version { get; set; }

        public int UserCount { get; set; }
    }

    private sealed class RolePermissionRow
    {
        public Guid RoleId { get; set; }

        public string PermissionCode { get; set; } = string.Empty;
    }

    private sealed class PermissionRow
    {
        public string Code { get; set; } = string.Empty;

        public string Module { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        public bool IsSensitive { get; set; }
    }
}
