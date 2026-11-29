// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Auditing;

/// <summary>
/// Writes <c>security.permission_denied</c> entries over a dedicated connection and transaction, so the entry is committed even
/// though the denied command's transaction rolls back. The hash chain stays correct because the same advisory lock and
/// predecessor lookup of <see cref="AuditLog"/> are used.
/// </summary>
/// <param name="dataSource">Source of the dedicated connection.</param>
/// <param name="clock">Source of the entry timestamp.</param>
/// <param name="actor">Actor context recorded with the entry.</param>
/// <param name="sensitive">Tells whether the denied permission is sensitive.</param>
/// <param name="logger">The logger.</param>
internal sealed class PermissionDenialAuditor(
    NpgsqlDataSource dataSource,
    IClock clock,
    ICurrentActor actor,
    ISensitivePermissionCatalog sensitive,
    ILogger<PermissionDenialAuditor> logger) : IPermissionDenialAuditor
{
    /// <summary>The audit action of a denied attempt.</summary>
    public const string Action = "security.permission_denied";

    private static readonly IReadOnlyDictionary<string, string> LimitPermissions = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [ErrorCodes.DiscountLimitExceeded] = PermissionCodes.SalesDiscountApplyAboveLimit,
        [ErrorCodes.VoidAmountAboveLimit] = PermissionCodes.SalesVoid,
        [ErrorCodes.SessionClosed] = PermissionCodes.SalesVoidClosedSession,
        [ErrorCodes.AdjustmentApprovalRequired] = PermissionCodes.InventoryAdjustApprove,
        [ErrorCodes.DifferenceApprovalRequired] = PermissionCodes.CashDifferenceApprove,
        [ErrorCodes.CashMovementApprovalRequired] = PermissionCodes.CashMovementApprove,
    };

    /// <inheritdoc />
    public async Task RecordAsync(Error error, string? permission = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(error);
        var resolved = permission ?? Resolve(error);
        var isSensitive = resolved is not null && sensitive.IsSensitive(resolved);
        var route = actor.Route;
        try
        {
            await using var session = new DbSession(dataSource);
            await using var scope = await session.BeginAsync(cancellationToken: CancellationToken.None);
            await session.ExecuteAsync("SET LOCAL lock_timeout = '5s'", cancellationToken: CancellationToken.None);
            var audit = new AuditLog(session, session, clock, actor);
            await audit.RecordAsync(
                new AuditEntry(
                    Action,
                    EntityType: "endpoint",
                    EntityId: route,
                    After: new
                    {
                        permission = resolved,
                        code = error.Code,
                        route,
                        is_sensitive = isSensitive,
                        detail = resolved is null ? error.Detail : null,
                    }),
                CancellationToken.None);
            await scope.CommitAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not audit the denied attempt ({Code}, {Permission}) on {Route}", error.Code, resolved, route);
        }
    }

    private static string? Resolve(Error error)
    {
        if (error.Detail is { } detail && PermissionCodes.All.Contains(detail, StringComparer.Ordinal))
        {
            return detail;
        }

        return LimitPermissions.GetValueOrDefault(error.Code);
    }
}
