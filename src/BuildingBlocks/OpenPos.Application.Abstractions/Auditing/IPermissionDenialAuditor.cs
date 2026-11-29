// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Application.Abstractions.Auditing;

/// <summary>
/// Records every permission-based denial (HTTP 403) in the audit trail as <c>security.permission_denied</c> (spec SEG-01 RN-1,
/// CFG-02). The entry is persisted on its own short transaction, so it survives the rollback of the command that was denied.
/// </summary>
public interface IPermissionDenialAuditor
{
    /// <summary>Records a denial.</summary>
    /// <param name="error">The 403 error that is returned to the caller.</param>
    /// <param name="permission">The permission that was missing, when the caller knows it; otherwise it is derived from the error.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the entry has been committed (failures are logged, never thrown).</returns>
    Task RecordAsync(Error error, string? permission = null, CancellationToken cancellationToken = default);
}
